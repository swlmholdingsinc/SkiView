// SOL next-wave #3: Customization UI & Persistence, pure C# core (no UnityEngine). STAGED. Compiled only with SKIVIEW_CUSTOMIZE.
// Data (cold, built once at boot): <= 3 x MaxPerSlot items, each id/name/style/texture strings + two packed 0xRRGGBB colours + finish byte.
// Hot data: CustomizeState holds three short indices (committed + preview). Every per-frame/per-input call is index math only: 0 B allocated.
// State machine (CustomizeState): Closed --Open--> Editing(preview = committed) --Preview/Step/Reset--> Editing
//   Editing --Done--> Closed(committed = preview, Dirty = changed) ; Editing --Cancel--> Closed(preview = committed).
//   Invariant (always): 0 <= idx[s] < catalog.Count(s) for both committed and preview; Count(s) >= 1 (stock item is never removable).
// Never touches SkierSim / SkierRig / scoring / rope colours (IWWF). No network: files are read/written only at the paths the caller passes.
#if SKIVIEW_CUSTOMIZE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SkiView
{
    public enum CustomizeSlot : byte { Ski = 0, Vest = 1, Boat = 2 }
    public enum CustomizeFinish : byte { Matte = 0, Gloss = 1, Metallic = 2, Carbon = 3 }

    public sealed class CustomizeItem
    {
        public string Id, DisplayName, StyleId, TextureKey;   // TextureKey "" = none
        public CustomizeSlot Slot;
        public uint Primary, Accent;                          // sRGB 0xRRGGBB
        public CustomizeFinish Finish;
        public string Source;                                 // "default" or the manifest label (diagnostics only)
        public bool IsStock => StyleId == SkiCustomizeCore.StockStyle;
    }

    public sealed class CustomizeCatalog
    {
        public const int MaxPerSlot = 48;
        readonly List<CustomizeItem>[] items = { new List<CustomizeItem>(MaxPerSlot), new List<CustomizeItem>(MaxPerSlot), new List<CustomizeItem>(MaxPerSlot) };
        public readonly List<string> Rejected = new List<string>();   // "<source>: <reason>" per skipped item / manifest
        public int Count(CustomizeSlot s) => items[(int)s].Count;
        public CustomizeItem Get(CustomizeSlot s, int i) => items[(int)s][i];
        public int IndexOf(CustomizeSlot s, string id)
        {
            if (id == null) return -1;
            var l = items[(int)s];
            for (int i = 0; i < l.Count; i++) if (string.Equals(l[i].Id, id, StringComparison.Ordinal)) return i;
            return -1;
        }
        /// <summary>Index 0 of every slot is the stock item (identity: the applier writes nothing).</summary>
        public int DefaultIndex(CustomizeSlot s) => 0;

        /// <summary>Same id = replace in place (order kept); new id = append. Stock items keep slot 0 and cannot be replaced by a non-stock style.</summary>
        internal bool Upsert(CustomizeItem it, out string why)
        {
            var l = items[(int)it.Slot]; int at = IndexOf(it.Slot, it.Id); why = null;
            if (at >= 0)
            {
                if (l[at].IsStock && !it.IsStock) { why = "id '" + it.Id + "' is a stock item; only a stock style may replace it"; return false; }
                if (!l[at].IsStock && it.IsStock) { why = "styleId 'stock' is reserved for the slot's stock item"; return false; }
                l[at] = it; return true;
            }
            if (it.IsStock && l.Count > 0) { why = "styleId 'stock' is reserved for the slot's stock item"; return false; }
            if (l.Count >= MaxPerSlot) { why = "slot " + SkiCustomizeCore.SlotName(it.Slot) + " is full (" + MaxPerSlot + ")"; return false; }
            l.Add(it); return true;
        }
    }

    /// <summary>Selection by catalog index (hot). Ids exist only at the persistence boundary.</summary>
    public struct CustomizeSel
    {
        public short Ski, Vest, Boat;
        public int this[CustomizeSlot s]
        {
            get { return s == CustomizeSlot.Ski ? Ski : s == CustomizeSlot.Vest ? Vest : Boat; }
            set { short v = (short)value; if (s == CustomizeSlot.Ski) Ski = v; else if (s == CustomizeSlot.Vest) Vest = v; else Boat = v; }
        }
        public bool Same(CustomizeSel o) => Ski == o.Ski && Vest == o.Vest && Boat == o.Boat;
    }

    /// <summary>The picker's state machine. All methods are allocation-free.</summary>
    public sealed class CustomizeState
    {
        public readonly CustomizeCatalog Catalog;
        public CustomizeSel Committed, Preview;
        public bool Open { get; private set; }
        public bool Dirty;   // committed changed since last save (caller clears after a successful write)
        public CustomizeState(CustomizeCatalog cat, CustomizeSel start) { Catalog = cat; Committed = SkiCustomizeCore.Sanitize(start, cat); Preview = Committed; }
        public void BeginEdit() { Preview = Committed; Open = true; }
        /// <summary>Set the preview index for a slot (clamped). Returns true when the preview changed.</summary>
        public bool Select(CustomizeSlot s, int idx)
        {
            int n = Catalog.Count(s); if (idx < 0) idx = 0; else if (idx >= n) idx = n - 1;
            if (Preview[s] == idx) return false;
            Preview[s] = idx; return true;
        }
        /// <summary>Gamepad / arrow-key step with wrap.</summary>
        public bool Step(CustomizeSlot s, int delta)
        {
            int n = Catalog.Count(s); int i = ((Preview[s] + delta) % n + n) % n;
            return Select(s, i);
        }
        public void ResetToDefault() { Preview = default(CustomizeSel); }   // index 0 = stock on every slot
        public void Done() { if (!Committed.Same(Preview)) { Committed = Preview; Dirty = true; } Open = false; }
        public void Cancel() { Preview = Committed; Open = false; }
        /// <summary>What the applier should show right now.</summary>
        public CustomizeSel Live => Open ? Preview : Committed;
    }

    public static class SkiCustomizeCore
    {
        public const string Schema = "skiview.customize/1";
        public const string CatalogSchema = "skiview.customize.catalog/1";
        public const string StockStyle = "stock";
        public const string FileName = "customization.json";
        public const string ManifestName = "nora-variants.json";
        public const int MaxJsonChars = 256 * 1024;

        // Curated Pro Tour set. Ski liveries mirror Nora's wave2 pro_skis_liveries.json (SL/JP/TR ids, hex, finish); vests use the roster
        // vest families; boats start from BoatPalette's own defaults (band #1C3F9E, accent #B9C0C9). Index 0 per slot = stock (writes nothing).
        public const string DefaultCatalogJson = @"{ ""schema"": ""skiview.customize.catalog/1"", ""items"": [
 { ""id"": ""ski.stock"",          ""displayName"": ""Stock"",            ""category"": ""ski"",  ""styleId"": ""stock"", ""primaryHex"": ""#3C7A3E"", ""accentHex"": ""#D8DCE0"", ""finish"": ""gloss"" },
 { ""id"": ""ski.carbon_stealth"", ""displayName"": ""Carbon Stealth"",   ""category"": ""ski"",  ""styleId"": ""SL-01"", ""primaryHex"": ""#26282C"", ""accentHex"": ""#C82828"", ""finish"": ""carbon"" },
 { ""id"": ""ski.glacier_alpine"", ""displayName"": ""Glacier Alpine"",   ""category"": ""ski"",  ""styleId"": ""SL-02"", ""primaryHex"": ""#DCE0E5"", ""accentHex"": ""#1E3252"", ""finish"": ""gloss"" },
 { ""id"": ""ski.olympia_sunset"", ""displayName"": ""Olympia Sunset"",   ""category"": ""ski"",  ""styleId"": ""SL-03"", ""primaryHex"": ""#25466E"", ""accentHex"": ""#DF642A"", ""finish"": ""gloss"" },
 { ""id"": ""ski.ramp_signal"",    ""displayName"": ""Ramp Signal"",      ""category"": ""ski"",  ""styleId"": ""JP-02"", ""primaryHex"": ""#E2BE2A"", ""accentHex"": ""#2A2D32"", ""finish"": ""gloss"" },
 { ""id"": ""ski.pacific_cobalt"", ""displayName"": ""Pacific Cobalt"",   ""category"": ""ski"",  ""styleId"": ""JP-03"", ""primaryHex"": ""#214C82"", ""accentHex"": ""#DCDFE4"", ""finish"": ""gloss"" },
 { ""id"": ""ski.graphite_edge"",  ""displayName"": ""Graphite Edge"",    ""category"": ""ski"",  ""styleId"": ""TR-01"", ""primaryHex"": ""#282B30"", ""accentHex"": ""#22999E"", ""finish"": ""matte"" },
 { ""id"": ""ski.midnight_gold"",  ""displayName"": ""Midnight Gold"",    ""category"": ""ski"",  ""styleId"": ""TR-03"", ""primaryHex"": ""#24262A"", ""accentHex"": ""#C89832"", ""finish"": ""metallic"" },
 { ""id"": ""vest.stock"",         ""displayName"": ""Stock"",            ""category"": ""vest"", ""styleId"": ""stock"", ""primaryHex"": ""#1A1C20"", ""accentHex"": ""#5A5F66"", ""finish"": ""matte"" },
 { ""id"": ""vest.tour_navy"",     ""displayName"": ""Tour Navy"",        ""category"": ""vest"", ""styleId"": ""vest.base"", ""primaryHex"": ""#1C2F5E"", ""accentHex"": ""#F4F5F2"", ""finish"": ""matte"" },
 { ""id"": ""vest.signal_red"",    ""displayName"": ""Signal Red"",       ""category"": ""vest"", ""styleId"": ""vest.base"", ""primaryHex"": ""#B3262A"", ""accentHex"": ""#1A1C20"", ""finish"": ""matte"" },
 { ""id"": ""vest.ice_white"",     ""displayName"": ""Ice White"",        ""category"": ""vest"", ""styleId"": ""vest.base"", ""primaryHex"": ""#E6E9EC"", ""accentHex"": ""#25466E"", ""finish"": ""gloss"" },
 { ""id"": ""vest.safety_orange"", ""displayName"": ""Safety Orange"",    ""category"": ""vest"", ""styleId"": ""vest.base"", ""primaryHex"": ""#E0641E"", ""accentHex"": ""#26282C"", ""finish"": ""matte"" },
 { ""id"": ""vest.lagoon_teal"",   ""displayName"": ""Lagoon Teal"",      ""category"": ""vest"", ""styleId"": ""vest.base"", ""primaryHex"": ""#1F8A8C"", ""accentHex"": ""#F4F5F2"", ""finish"": ""matte"" },
 { ""id"": ""vest.carbon_black"",  ""displayName"": ""Carbon Black"",     ""category"": ""vest"", ""styleId"": ""vest.base"", ""primaryHex"": ""#2A2C30"", ""accentHex"": ""#C82828"", ""finish"": ""carbon"" },
 { ""id"": ""boat.stock"",         ""displayName"": ""Lake Default"",     ""category"": ""boat"", ""styleId"": ""stock"", ""primaryHex"": ""#1C3F9E"", ""accentHex"": ""#B9C0C9"", ""finish"": ""gloss"" },
 { ""id"": ""boat.classic_blue"",  ""displayName"": ""Classic Blue"",     ""category"": ""boat"", ""styleId"": ""boat.gelcoat"", ""primaryHex"": ""#1C3F9E"", ""accentHex"": ""#B9C0C9"", ""finish"": ""gloss"" },
 { ""id"": ""boat.tour_red"",      ""displayName"": ""Tour Red"",         ""category"": ""boat"", ""styleId"": ""boat.gelcoat"", ""primaryHex"": ""#A4161A"", ""accentHex"": ""#C9CDD2"", ""finish"": ""metallic"" },
 { ""id"": ""boat.graphite"",      ""displayName"": ""Graphite"",         ""category"": ""boat"", ""styleId"": ""boat.gelcoat"", ""primaryHex"": ""#33363B"", ""accentHex"": ""#E0641E"", ""finish"": ""gloss"" },
 { ""id"": ""boat.sunset_orange"", ""displayName"": ""Sunset Orange"",    ""category"": ""boat"", ""styleId"": ""boat.gelcoat"", ""primaryHex"": ""#DF642A"", ""accentHex"": ""#26282C"", ""finish"": ""gloss"" },
 { ""id"": ""boat.lagoon"",        ""displayName"": ""Lagoon"",           ""category"": ""boat"", ""styleId"": ""boat.gelcoat"", ""primaryHex"": ""#1F8A8C"", ""accentHex"": ""#DCDFE4"", ""finish"": ""gloss"" },
 { ""id"": ""boat.midnight"",      ""displayName"": ""Midnight"",         ""category"": ""boat"", ""styleId"": ""boat.gelcoat"", ""primaryHex"": ""#141A2A"", ""accentHex"": ""#C89832"", ""finish"": ""metallic"" }
] }";

        public static string SlotName(CustomizeSlot s) => s == CustomizeSlot.Ski ? "ski" : s == CustomizeSlot.Vest ? "vest" : "boat";
        static readonly string[] FinishNames = { "matte", "gloss", "metallic", "carbon" };
        public static string FinishName(CustomizeFinish f) => FinishNames[(int)f];
        // smoothness, metallic per finish (applied only where the material has no mask map; see applier)
        static readonly float[] FinishSmooth = { 0.25f, 0.85f, 0.70f, 0.60f }, FinishMetal = { 0.00f, 0.00f, 0.80f, 0.10f }, FinishAccentMetal = { 0.10f, 0.35f, 0.80f, 0.20f };
        public static float Smoothness(CustomizeFinish f) => FinishSmooth[(int)f];
        public static float Metallic(CustomizeFinish f) => FinishMetal[(int)f];
        /// <summary>BoatPalette.accentMetallic for the boat accent band. Gloss = BoatPalette's own default 0.35.</summary>
        public static float AccentMetallic(CustomizeFinish f) => FinishAccentMetal[(int)f];

        /// <summary>Strict "#RRGGBB" (hex digits any case). Nothing else.</summary>
        public static bool TryParseHex(string s, out uint rgb)
        {
            rgb = 0;
            if (s == null || s.Length != 7 || s[0] != '#') return false;
            for (int i = 1; i < 7; i++)
            {
                int c = s[i], v = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
                if (v < 0) { rgb = 0; return false; }
                rgb = (rgb << 4) | (uint)v;
            }
            return true;
        }
        public static string ToHex(uint rgb) => "#" + (rgb & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);

        static bool IdChar(char c, bool upperOk) => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.' || (upperOk && c >= 'A' && c <= 'Z');
        static bool ValidKey(string s, int max, bool upperOk, bool emptyOk)
        {
            if (s == null) return emptyOk;
            if (s.Length == 0) return emptyOk;
            if (s.Length > max) return false;
            for (int i = 0; i < s.Length; i++) if (!IdChar(s[i], upperOk)) return false;
            return true;
        }
        static bool ValidName(string s)
        {
            if (s == null || s.Length == 0 || s.Length > 32 || s.Trim().Length != s.Length) return false;
            for (int i = 0; i < s.Length; i++) if (s[i] < 0x20 || s[i] > 0x7E) return false;   // English, printable ASCII
            return true;
        }
        static bool ParseSlot(string s, out CustomizeSlot slot)
        {
            slot = CustomizeSlot.Ski;
            if (s == "ski") return true;
            if (s == "vest") { slot = CustomizeSlot.Vest; return true; }
            if (s == "boat") { slot = CustomizeSlot.Boat; return true; }
            return false;
        }
        static bool ParseFinish(string s, out CustomizeFinish f)
        {
            f = CustomizeFinish.Matte;
            for (int i = 0; i < FinishNames.Length; i++) if (s == FinishNames[i]) { f = (CustomizeFinish)i; return true; }
            return false;
        }

        /// <summary>Validate one manifest item. Unknown keys are an error (typos must not silently drop a field).</summary>
        public static CustomizeItem ValidateItem(object o, string source, out string why)
        {
            why = null;
            var d = o as Dictionary<string, object>;
            if (d == null) { why = "item is not an object"; return null; }
            foreach (var k in d.Keys)
                if (k != "id" && k != "displayName" && k != "category" && k != "styleId" && k != "primaryHex" && k != "accentHex" && k != "finish" && k != "textureKey")
                { why = "unknown key '" + k + "'"; return null; }
            string id = d.TryGetValue("id", out var v0) ? v0 as string : null;
            if (!ValidKey(id, 48, false, false)) { why = "bad id"; return null; }
            string name = d.TryGetValue("displayName", out var v1) ? v1 as string : null;
            if (!ValidName(name)) { why = id + ": bad displayName (1-32 printable ASCII, no edge spaces)"; return null; }
            if (!ParseSlot(d.TryGetValue("category", out var v2) ? v2 as string : null, out var slot)) { why = id + ": category must be ski|vest|boat"; return null; }
            string style = d.TryGetValue("styleId", out var v3) ? v3 as string : null;
            if (!ValidKey(style, 64, true, false)) { why = id + ": bad styleId"; return null; }
            if (!TryParseHex(d.TryGetValue("primaryHex", out var v4) ? v4 as string : null, out uint p)) { why = id + ": primaryHex must be #RRGGBB"; return null; }
            if (!TryParseHex(d.TryGetValue("accentHex", out var v5) ? v5 as string : null, out uint a)) { why = id + ": accentHex must be #RRGGBB"; return null; }
            if (!ParseFinish(d.TryGetValue("finish", out var v6) ? v6 as string : null, out var fin)) { why = id + ": finish must be matte|gloss|metallic|carbon"; return null; }
            object tk = null; d.TryGetValue("textureKey", out tk);
            if (tk != null && !(tk is string)) { why = id + ": textureKey must be a string"; return null; }
            string tex = tk as string ?? "";
            if (!ValidKey(tex, 96, true, true)) { why = id + ": bad textureKey"; return null; }
            if (!id.StartsWith(SlotName(slot) + ".", StringComparison.Ordinal)) { why = id + ": id must start with '" + SlotName(slot) + ".'"; return null; }
            return new CustomizeItem { Id = id, DisplayName = name, Slot = slot, StyleId = style, Primary = p, Accent = a, Finish = fin, TextureKey = tex, Source = source };
        }

        /// <summary>Merge one manifest into the catalog. Returns items accepted, or -1 when the whole manifest is rejected (bad JSON / schema / size).
        /// A bad item is skipped and recorded in catalog.Rejected; the rest still merge.</summary>
        public static int MergeManifest(CustomizeCatalog cat, string json, string source)
        {
            if (json == null) return -1;
            if (json.Length > MaxJsonChars) { cat.Rejected.Add(source + ": larger than " + MaxJsonChars + " chars"); return -1; }
            object root; string err;
            if (!MiniJson.TryParse(json, out root, out err)) { cat.Rejected.Add(source + ": " + err); return -1; }
            var d = root as Dictionary<string, object>;
            if (d == null || !(d.TryGetValue("schema", out var sc) && sc as string == CatalogSchema)) { cat.Rejected.Add(source + ": schema must be \"" + CatalogSchema + "\""); return -1; }
            var list = d.TryGetValue("items", out var it) ? it as List<object> : null;
            if (list == null) { cat.Rejected.Add(source + ": items must be an array"); return -1; }
            int ok = 0;
            foreach (var o in list)
            {
                var item = ValidateItem(o, source, out string why);
                if (item == null) { cat.Rejected.Add(source + ": " + why); continue; }
                if (!cat.Upsert(item, out why)) { cat.Rejected.Add(source + ": " + why); continue; }
                ok++;
            }
            return ok;
        }

        /// <summary>Curated defaults, then each override text in order (null / empty entries are skipped: no file = no override).</summary>
        public static CustomizeCatalog BuildCatalog(params string[] overrides)
        {
            var cat = new CustomizeCatalog();
            int n = MergeManifest(cat, DefaultCatalogJson, "default");
            if (n <= 0 || cat.Count(CustomizeSlot.Ski) == 0 || cat.Count(CustomizeSlot.Vest) == 0 || cat.Count(CustomizeSlot.Boat) == 0)
                throw new InvalidOperationException("built-in customize catalog is invalid: " + string.Join("; ", cat.Rejected));
            if (overrides != null)
                for (int i = 0; i < overrides.Length; i++)
                    if (!string.IsNullOrEmpty(overrides[i])) MergeManifest(cat, overrides[i], "override" + i);
            return cat;
        }

        public static CustomizeSel Sanitize(CustomizeSel s, CustomizeCatalog cat)
        {
            for (int k = 0; k < 3; k++) { var slot = (CustomizeSlot)k; if (s[slot] < 0 || s[slot] >= cat.Count(slot)) s[slot] = cat.DefaultIndex(slot); }
            return s;
        }

        public static string SerializeSelection(CustomizeSel s, CustomizeCatalog cat)
        {
            s = Sanitize(s, cat);
            var sb = new StringBuilder(160);
            sb.Append("{\"schema\":\"").Append(Schema).Append('"');
            for (int k = 0; k < 3; k++) { var slot = (CustomizeSlot)k; sb.Append(",\"").Append(SlotName(slot)).Append("\":\"").Append(cat.Get(slot, s[slot]).Id).Append('"'); }
            return sb.Append("}\n").ToString();
        }

        /// <summary>Parse a saved selection. Corrupt / wrong schema = all defaults (ok=false). Unknown or missing id = that slot's default (ok stays true).</summary>
        public static CustomizeSel ParseSelection(string json, CustomizeCatalog cat, out bool ok)
        {
            var sel = default(CustomizeSel); ok = false;
            if (json == null || json.Length > MaxJsonChars) return sel;
            if (!MiniJson.TryParse(json, out object root, out _)) return sel;
            var d = root as Dictionary<string, object>;
            if (d == null || !(d.TryGetValue("schema", out var sc) && sc as string == Schema)) return sel;
            for (int k = 0; k < 3; k++)
            {
                var slot = (CustomizeSlot)k;
                int i = cat.IndexOf(slot, d.TryGetValue(SlotName(slot), out var v) ? v as string : null);
                sel[slot] = i >= 0 ? i : cat.DefaultIndex(slot);
            }
            ok = true;
            return sel;
        }

        /// <summary>Atomic write: text -> path.tmp (flushed), then replace path keeping the previous good file as path.bak.
        /// A crash at any point leaves path or path.bak holding a complete older file. Returns false (and leaves path untouched) on I/O failure.</summary>
        public static bool WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp", bak = path + ".bak";
            try
            {
                var bytes = new UTF8Encoding(false).GetBytes(text);
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path)) File.Replace(tmp, path, bak, true);
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { /* defensive: tmp cleanup only */ }
                return false;
            }
        }

        /// <summary>Read path; if missing/unreadable/not a valid selection, try path.bak. Returns null when neither is usable.</summary>
        public static string ReadWithBackup(string path, CustomizeCatalog cat)
        {
            string[] tries = { path, path + ".bak" };
            for (int i = 0; i < tries.Length; i++)
            {
                string t = null;
                try { if (File.Exists(tries[i])) t = File.ReadAllText(tries[i], Encoding.UTF8); } catch (Exception) { t = null; }
                if (t == null) continue;
                ParseSelection(t, cat, out bool ok);
                if (ok) return t;
            }
            return null;
        }

        // ---- slot classification (bind time only; exact rules documented in NORA-VARIANT-CONTRACT.md) -------------------------------
        public const byte RoleNone = 0, RoleSkiPrimary = 1, RoleSkiAccent = 2, RoleVest = 3;
        static readonly string[] SkiHardware = { "fin", "bind", "boot", "strap", "hardware", "plate", "alumin", "liner", "spray", "foam", "mist", "drop", "wing", "bolt" };
        static readonly string[] SkiAccent = { "sidewall", "accent", "graphic", "livery", "base" };
        static readonly string[] SkiPrimary = { "top", "hull", "body", "skin", "ski" };
        static bool AnyIn(string s, string[] keys) { for (int i = 0; i < keys.Length; i++) if (s.IndexOf(keys[i], StringComparison.Ordinal) >= 0) return true; return false; }
        /// <summary>Normalise a runtime material name: drop " (Instance)" (any count) and the "_coat" suffix ApplyJumpSkis adds; lower-case.</summary>
        public static string MatKey(string matName)
        {
            if (matName == null) return "";
            string s = matName;
            for (;;) { int k = s.LastIndexOf(" (Instance)", StringComparison.Ordinal); if (k < 0 || k != s.Length - 11) break; s = s.Substring(0, k); }
            if (s.EndsWith("_coat", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 5);
            return s.ToLowerInvariant();
        }
        /// <summary>Renderer under the ski / jump-ski roots: hardware (fin, binding, boot, plates, spray) is never tinted.</summary>
        public static byte ClassifySki(string rendererName, string matName)
        {
            string rn = (rendererName ?? "").ToLowerInvariant(), m = MatKey(matName);
            if (m.Length == 0 || AnyIn(rn, SkiHardware) || AnyIn(m, SkiHardware)) return RoleNone;
            if (AnyIn(m, SkiAccent)) return RoleSkiAccent;
            if (AnyIn(m, SkiPrimary)) return RoleSkiPrimary;
            return RoleNone;
        }
        /// <summary>Vest slots under the skier: the #125 runtime vests (+ G125 wet clones) and the legacy v2 vest. Never shorts, gloves, skin, hair, heads.</summary>
        public static byte ClassifyVest(string matName)
        {
            string m = MatKey(matName);
            if (m.StartsWith("m_125_vest", StringComparison.Ordinal) || m.StartsWith("m_125_jumpvest", StringComparison.Ordinal) || m.StartsWith("internal_only_mat_vest", StringComparison.Ordinal)) return RoleVest;
            return RoleNone;
        }

        /// <summary>Runtime switch for a SKIVIEW_CUSTOMIZE build. Arg ?customize= wins over env SKIVIEW_CUSTOMIZE; "0"/"off"/"false" = off; default on.</summary>
        public static bool RuntimeOn(string env, string arg)
        {
            string v = arg ?? env;
            if (v == null) return true;
            v = v.Trim().ToLowerInvariant();
            return !(v == "0" || v == "off" || v == "false" || v == "no");
        }
    }

    /// <summary>Strict RFC 8259 JSON reader (objects, arrays, strings with escapes, numbers, true/false/null). Depth <= 16. No trailing garbage.
    /// Boot-time only (catalog + save file); never called per frame.</summary>
    public static class MiniJson
    {
        public static bool TryParse(string s, out object value, out string error)
        {
            value = null; error = null; int i = 0;
            try
            {
                value = Val(s, ref i, 0); Ws(s, ref i);
                if (i != s.Length) throw new FormatException("trailing characters at " + i);
                return true;
            }
            catch (FormatException e) { value = null; error = "json: " + e.Message; return false; }
        }
        static void Ws(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++; }
        static FormatException Bad(string what, int i) => new FormatException(what + " at " + i);
        static object Val(string s, ref int i, int depth)
        {
            if (depth >= 16) throw Bad("nesting deeper than 16", i);
            Ws(s, ref i);
            if (i >= s.Length) throw Bad("unexpected end", i);
            char c = s[i];
            if (c == '{') return Obj(s, ref i, depth);
            if (c == '[') return Arr(s, ref i, depth);
            if (c == '"') return Str(s, ref i);
            if (Lit(s, ref i, "true")) return true;
            if (Lit(s, ref i, "false")) return false;
            if (Lit(s, ref i, "null")) return null;
            return Num(s, ref i);
        }
        static bool Lit(string s, ref int i, string w) { if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false; i += w.Length; return true; }
        static Dictionary<string, object> Obj(string s, ref int i, int depth)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal); i++; Ws(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return d; }
            for (;;)
            {
                Ws(s, ref i);
                if (i >= s.Length || s[i] != '"') throw Bad("expected key", i);
                string k = Str(s, ref i); Ws(s, ref i);
                if (i >= s.Length || s[i] != ':') throw Bad("expected ':'", i);
                i++;
                if (d.ContainsKey(k)) throw Bad("duplicate key '" + k + "'", i);
                d[k] = Val(s, ref i, depth + 1); Ws(s, ref i);
                if (i >= s.Length) throw Bad("unexpected end", i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return d; }
                throw Bad("expected ',' or '}'", i);
            }
        }
        static List<object> Arr(string s, ref int i, int depth)
        {
            var l = new List<object>(); i++; Ws(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return l; }
            for (;;)
            {
                l.Add(Val(s, ref i, depth + 1)); Ws(s, ref i);
                if (i >= s.Length) throw Bad("unexpected end", i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return l; }
                throw Bad("expected ',' or ']'", i);
            }
        }
        static string Str(string s, ref int i)
        {
            var sb = new StringBuilder(); i++;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c < 0x20) throw Bad("control character in string", i - 1);
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break; case '\\': sb.Append('\\'); break; case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break; case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break; case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int u)) throw Bad("bad \\u escape", i);
                        sb.Append((char)u); i += 4; break;
                    default: throw Bad("bad escape", i - 1);
                }
            }
            throw Bad("unterminated string", i);
        }
        static double Num(string s, ref int i)
        {
            int st = i;
            if (i < s.Length && s[i] == '-') i++;
            if (i >= s.Length || s[i] < '0' || s[i] > '9') throw Bad("unexpected character", st);
            if (s[i] == '0') i++; else while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            if (i < s.Length && s[i] == '.') { i++; int f = i; while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++; if (i == f) throw Bad("bad fraction", i); }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                i++; if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                int x = i; while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++; if (i == x) throw Bad("bad exponent", i);
            }
            return double.Parse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
#endif
