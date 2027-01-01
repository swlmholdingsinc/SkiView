// STAGED, NOT APPLIED. r12 MetaHuman head roll-out, PURE half (no UnityEngine): roster, role table, manifest checks, tier / kill-switch / WebGL policy,
// LOD policy and the budget gate. Sol Park, Fri Dec 4 2026 (Karthik 9:24 PM CT: support Holly's MetaHuman head roll-out; Holly spec 9:25 PM CT).
// Every rule cites its source in MHHEADS.md (file:line). A name that is not in a handoff yet is NULL here, never invented: an athlete without a
// complete manifest resolves to its LEGACY head (fail closed). Pure functions + small static tables; nothing here runs per frame except
// HeadForceLod(), which is branch-only and allocation-free.
//
// Resolution (once per athlete at boot / SetAthlete / crew bind; never per frame):
//   build define (UNITY_WEBGL or SKIVIEW_MHHEADS_LEGACY)  -> LEGACY, no override possible (licence: WebGL stays on the legacy heads)
//   SkiR12Defaults master off (SKIVIEW_R12DEFAULTS=0)     -> LEGACY (pre-r12 behaviour)
//   platform WebGL / unknown, or preset unknown           -> LEGACY
//   MHHEAD cell (table) < env SKIVIEW_MHHEAD < URL/CLI ?mhhead= / -mhhead   ("0"/"off"/"false" = off, any other explicit value = on; boolean flag)
//   per-athlete kill list: env SKIVIEW_MHHEAD_OFF < URL/CLI ?mhhead_off= / -mhhead_off   (comma list: linnet,kestrel,harrier,driver,spotter, all)
//   then the asset gates, each fail-closed to LEGACY: manifest present and valid, required roles named, rig = mixamorig, 32-vert neck ring on
//   mixamorig:Neck, LOD tags 0..2 only, triangle budget per LOD, 1k textures on phones, no Face125 material left visible after the swap.
using System;

namespace SkiView
{
    public static class SkiMhHeadCore
    {
        // ---- build define: WebGL ALWAYS legacy (Justin bar ac1bec7d l.22 + l.37 (Spencer log 53a3724c): "WebGL on the legacy heads") ----------------------
#if UNITY_WEBGL || SKIVIEW_MHHEADS_LEGACY
        public static readonly bool BuildForcesLegacy = true;    // readonly, not const: no unreachable-code warning under -warnaserror+
#else
        public static readonly bool BuildForcesLegacy = false;
#endif
        public const int Android = 0, IOS = 1, PC = 2, WebGL = 3, Unknown = -1;   // = SkiR12Defaults
        public const int Low = 0, Med = 1, High = 2;                              // = (int)SkiViewQuality.Preset
        public const string Env = "SKIVIEW_MHHEAD", Arg = "mhhead", OffEnv = "SKIVIEW_MHHEAD_OFF", OffArg = "mhhead_off";

        // ---- roster (Holly 9:25 PM CT: "Head 1 is the female default athlete (SkierV5_F_r5c_211, folder LINNET). Then the other female, the second
        // male, the driver and the spotter"). Athlete names = SkiViewGame.Athletes.cs:11-14 (RosterAthletes); crew seats = Crew12.cs:5-6.
        // KESTREL = "the other female" and HARRIER = "the second male" (OSPREY already has its MetaHuman head, OspreyMH211.cs:1-3) are MY READING of
        // the spec: HOLLY-CHECKLIST item A1 asks her to confirm. OSPREY is not in this table, so OSPREY keeps the 6d2i MetaHuman head untouched.
        public const int A_LINNET = 0, A_KESTREL = 1, A_HARRIER = 2, A_DRIVER = 3, A_SPOTTER = 4, AthleteCount = 5;
        public static readonly string[] AthleteKey = { "LINNET", "KESTREL", "HARRIER", "DRIVER", "SPOTTER" };
        public static readonly string[] KillToken = { "linnet", "kestrel", "harrier", "driver", "spotter" };
        public static readonly bool[] IsCrew = { false, false, false, true, true };
        /// <summary>Handoff folder under holly/r12-mh-roster/&lt;NAME&gt;/unity_handoff/ (Holly 10:06 PM CT: all five names). Resources/MHHeads12/&lt;NAME&gt;/ once Diego imports.
        /// Never bind from _work/ (Holly 10:06 PM CT).</summary>
        public static readonly string[] HandoffFolder = { "LINNET", "KESTREL", "HARRIER", "DRIVER", "SPOTTER" };
        public const string HandoffLeaf = "unity_handoff";
        /// <summary>Relative roster path: LINNET/unity_handoff. Never contains _work.</summary>
        public static string HandoffRelPath(int athlete) { return athlete < 0 || athlete >= AthleteCount ? null : HandoffFolder[athlete] + "/" + HandoffLeaf; }
        /// <summary>True if a path is under Holly's WIP _work/ tree (must never be used as a bind / Resources / materials.json path).</summary>
        public static bool PathIsWork(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            int i = p.IndexOf("_work", StringComparison.Ordinal);
            if (i < 0) return false;
            int after = i + 5; bool beforeOk = i == 0 || p[i - 1] == '/' || p[i - 1] == '\\';
            bool afterOk = after == p.Length || p[after] == '/' || p[after] == '\\';
            return beforeOk && afterOk;
        }
        /// <summary>Skier athlete name (SkiViewGame.Athletes[idx].name, exact) -> roster index; -1 = not a display-name match.
        /// Bind uses AthleteOfBody, not this: CurrentAthletes names (HANNAH BROOKS, ...) are not keys and must not silently skip.</summary>
        public static int AthleteOfName(string athleteName)
        {
            if (athleteName == null) return -1;
            for (int i = 0; i < A_DRIVER; i++) if (string.Equals(athleteName, AthleteKey[i], StringComparison.Ordinal)) return i;
            return -1;
        }

        // Bind is by athlete NAME (Holly 1:41 AM CT, holly/r12-mh-roster/LEGACY-HEAD-MAP.md), not by the body key.
        // Both READY heads (LINNET, KESTREL) declare body SkierV5_F_r5c_211: a body-key map cannot tell them apart and must not silently send both people to one head.
        // REAL table: HANNAH BROOKS -> LINNET (matches Diego's r4a log), SOFIA / SOFIA LIND -> KESTREL. Roster display names LINNET / KESTREL -> the same head.
        // V5_F is therefore NOT in AthleteOfBody. Unique roster body ids (LINNET, KESTREL, RosterBody_*) stay in that table as a secondary key.
        // Lineup-order fallback (1st V5_F -> LINNET, 2nd -> KESTREL, 3rd+ -> none) is ONLY for an unknown V5_F display name and is logged PROVISIONAL.
        // SKIVIEW_MHHEAD_<ATHLETE>=<display> or SKIVIEW_MHHEAD_<DISPLAY_TOKEN>=<ATHLETE> overrides the table (bind-time only).
        // Holly 1:40: "AthleteKey/HandoffFolder for this slot is n". The slot has been KESTREL since r1 (AthleteKey / HandoffFolder / check_handoff / KillToken); no rename was needed.
        // Static tables, bind-time only (SetAthlete / crew), no per-frame lookup.
        public const string BodyV5F = "SkierV5_F_r5c_211", BodyV5M = "SkierV5_M_r5b_211";
        public const string BodyV5FRes = "SkierV5/INTERNAL_ONLY_skierBase_F_r5c_v5";
        public const string BodyRosterLinnet = "LINNET", BodyRosterLinnetGo = "RosterBody_LINNET";
        public const string BodyRosterKestrel = "KESTREL", BodyRosterKestrelGo = "RosterBody_KESTREL";
        public const bool LinnetBodyUnspecifiedInManifest = false;   // both READY manifests now carry body (same V5_F key) and top-level _N6Wet: 1
        public const bool SharedBodyV5F = true;   // flag for Justin / Holly: two heads, one body key; bind is by name
        public const int LineupCurrent = 0, LineupRoster = 1;
        static readonly string[] BodyKey = {
            "LINNET", "RosterBody_LINNET",
            "KESTREL", "RosterBody_KESTREL"
        };
        static readonly byte[] BodyAthlete = { 0, 0, 1, 1 };   // unique roster ids only; V5_F is ambiguous
        public static int AthleteOfBody(string bodyKey)
        {
            if (string.IsNullOrEmpty(bodyKey)) return -1;
            for (int i = 0; i < BodyKey.Length; i++) if (bodyKey == BodyKey[i]) return BodyAthlete[i];
            return -1;
        }
        public static bool BodyIsV5F(string bodyKey)
        {
            return bodyKey == BodyV5F || bodyKey == BodyV5FRes || bodyKey == "INTERNAL_ONLY_skierBase_F_r5c_v5";
        }
        // REAL name table (Holly 1:41 AM CT). Tokens are compared after NormalizeBindName (upper, spaces -> _).
        public static readonly string[] BindName = { "HANNAH BROOKS", "SOFIA LIND", "SOFIA", "LINNET", "KESTREL" };
        public static readonly byte[] BindAthlete = { 0, 1, 1, 0, 1 };   // LINNET, KESTREL, KESTREL, LINNET, KESTREL
        public const string BindEnvPrefix = "SKIVIEW_MHHEAD_";   // not SKIVIEW_MHHEAD / _OFF / _FORCELOD
        public static string NormalizeBindName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            var c = n.Trim().ToUpperInvariant().ToCharArray();
            for (int i = 0; i < c.Length; i++) if (c[i] == ' ' || c[i] == '-' || c[i] == '.') c[i] = '_';
            return new string(c);
        }
        public static int AthleteOfDisplay(string display)
        {
            if (string.IsNullOrEmpty(display)) return -1;
            string t = NormalizeBindName(display);
            for (int i = 0; i < BindName.Length; i++) if (NormalizeBindName(BindName[i]) == t) return BindAthlete[i];
            return -1;
        }
        public static bool SameBindName(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if (NormalizeBindName(a) == NormalizeBindName(b)) return true;
            int ia = AthleteOfDisplay(a), ib = AthleteOfDisplay(b);
            return ia >= 0 && ia == ib && AthleteOfKey(a) < 0 && AthleteOfKey(b) < 0;   // aliases of the same person (SOFIA / SOFIA LIND), not LINNET vs HANNAH BROOKS (same head, different people)
        }
        /// <summary>CurrentAthletes sexed slots: M F M F. RosterAthletes: F F M M (KESTREL, LINNET, OSPREY, HARRIER).</summary>
        static readonly bool[] CurrentIsFemale = { false, true, false, true };
        static readonly bool[] RosterIsFemale = { true, true, false, false };
        public static int FemaleOrdinal(int lineup, int idx)
        {
            var f = lineup == LineupRoster ? RosterIsFemale : CurrentIsFemale;
            if (idx < 0 || idx >= f.Length || !f[idx]) return -1;
            int n = 0; for (int i = 0; i < idx; i++) if (f[i]) n++;
            return n;
        }
        public static int FallbackV5F(int ordinal) { return ordinal == 0 ? A_LINNET : (ordinal == 1 ? A_KESTREL : -1); }
        public static int AthleteOfKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            for (int i = 0; i < AthleteCount; i++) if (string.Equals(key, AthleteKey[i], StringComparison.Ordinal)) return i;
            return -1;
        }
        /// <summary>Parse a bind-env spec (glue concatenates SKIVIEW_MHHEAD_&lt;KEY&gt;=&lt;val&gt; pairs with ';'). Returns the head for this display, or -1.
        /// conflict = two heads named this display, or one env entry names this display and another assigns them a different head. Never silently binds both heads to one athlete.</summary>
        public static int AthleteOfEnv(string display, string envSpec, out bool conflict)
        {
            conflict = false; if (string.IsNullOrEmpty(display) || string.IsNullOrEmpty(envSpec)) return -1;
            int found = -1;
            int start = 0;
            while (start < envSpec.Length)
            {
                int sep = envSpec.IndexOf(';', start); if (sep < 0) sep = envSpec.Length;
                int eq = envSpec.IndexOf('=', start);
                if (eq > start && eq < sep)
                {
                    string lhs = envSpec.Substring(start, eq - start).Trim();
                    string rhs = envSpec.Substring(eq + 1, sep - eq - 1).Trim();
                    if (lhs.StartsWith(BindEnvPrefix, StringComparison.Ordinal)) lhs = lhs.Substring(BindEnvPrefix.Length);
                    int lhsHead = AthleteOfKey(lhs); if (lhsHead < 0) lhsHead = AthleteOfDisplay(lhs);
                    int rhsHead = AthleteOfKey(rhs); if (rhsHead < 0) { for (int i = 0; i < AthleteCount; i++) if (NormalizeBindName(AthleteKey[i]) == NormalizeBindName(rhs)) { rhsHead = i; break; } }
                    bool namesUs = SameBindName(rhs, display) || NormalizeBindName(rhs) == NormalizeBindName(display);
                    bool lhsIsUs = NormalizeBindName(lhs) == NormalizeBindName(display) || SameBindName(lhs, display);
                    int hit = -1;
                    if (lhsHead >= 0 && namesUs) hit = lhsHead;                 // SKIVIEW_MHHEAD_LINNET=HANNAH BROOKS
                    else if (rhsHead >= 0 && lhsIsUs) hit = rhsHead;            // SKIVIEW_MHHEAD_HANNAH_BROOKS=LINNET
                    if (hit >= 0)
                    {
                        if (found >= 0 && found != hit) { conflict = true; return -1; }
                        found = hit;
                    }
                }
                start = sep + 1;
            }
            return found;
        }
        /// <summary>Resolve which MH head a lineup slot binds. envSpec may be null. femaleOrdinal &lt; 0 means derive from lineup+idx.
        /// source is name / env / body / fallback / env-conflict / none. provisional is true only for the lineup-order fallback.</summary>
        public static int ResolveBind(string display, string body, int lineup, int idx, bool female, string envSpec, int femaleOrdinal, out bool provisional, out string source, out bool conflict)
        {
            provisional = false; conflict = false; source = "none";
            int envA = AthleteOfEnv(display, envSpec, out conflict);
            if (conflict) { source = "env-conflict"; return -1; }
            if (envA >= 0) { source = "env"; return envA; }
            int nameA = AthleteOfDisplay(display);
            if (nameA >= 0) { source = "name"; return nameA; }
            int bodyA = AthleteOfBody(body);
            if (bodyA >= 0) { source = "body"; return bodyA; }
            if (BodyIsV5F(body) || (female && string.IsNullOrEmpty(body)))
            {
                int ord = femaleOrdinal >= 0 ? femaleOrdinal : FemaleOrdinal(lineup, idx);
                provisional = true; source = "fallback";
                return FallbackV5F(ord);
            }
            return -1;
        }
        public static int ResolveBind(string display, string body, int lineup, int idx, bool female, string envSpec, out bool provisional, out string source, out bool conflict)
        {
            return ResolveBind(display, body, lineup, idx, female, envSpec, -1, out provisional, out source, out conflict);
        }
        /// <summary>The display name a manifest declares this head is for (Holly: a `bind` field, or `athlete` when it is a display name rather than the roster key). Null = no declaration (today's athlete=LINNET/KESTREL is the head id, not a bind).</summary>
        public static string ManifestDeclaredDisplay(Manifest m)
        {
            if (m == null) return null;
            if (!string.IsNullOrEmpty(m.display_name)) return m.display_name;   // r4: display_name is the athlete match; `athlete` is the folder key
            if (!string.IsNullOrEmpty(m.bind)) return m.bind;
            if (!string.IsNullOrEmpty(m.athlete) && AthleteOfKey(m.athlete) < 0) return m.athlete;
            return null;
        }
        /// <summary>True if the manifest's declared bind disagrees with the (display, athlete) we resolved. Table / env wins; the caller logs loudly. Agree (or no declaration) = false.</summary>
        /// <summary>True if manifest display_name and bind are both set and name different heads / people.</summary>
        public static bool ManifestDisplayBindConflict(Manifest m)
        {
            if (m == null || string.IsNullOrEmpty(m.display_name) || string.IsNullOrEmpty(m.bind)) return false;
            if (SameBindName(m.display_name, m.bind)) return false;
            int a = AthleteOfDisplay(m.display_name), b = AthleteOfDisplay(m.bind);
            return !(a >= 0 && a == b);
        }

        /// <summary>True if manifest `athlete` is not the folder key it was loaded from (check_handoff:79, ValidateManifest). Caller logs loudly.</summary>
        public static bool ManifestAthleteFolderMismatch(Manifest m, int athlete)
        {
            if (m == null || athlete < 0 || athlete >= AthleteCount) return false;
            return !string.Equals(m.athlete, HandoffFolder[athlete], StringComparison.Ordinal);
        }

        public static bool BindManifestDisagree(string display, int athlete, Manifest m, out string detail)
        {
            detail = null;
            if (ManifestDisplayBindConflict(m)) { detail = "manifest display_name='" + m.display_name + "' and bind='" + m.bind + "' disagree (display_name used, table wins)"; return true; }
            string dec = ManifestDeclaredDisplay(m); if (dec == null) return false;
            int decHead = AthleteOfKey(dec); if (decHead < 0) decHead = AthleteOfDisplay(dec);
            if (decHead >= 0 && decHead == athlete && (SameBindName(dec, display) || AthleteOfKey(dec) == athlete)) return false;   // named this head, or named this person who maps to it
            if (SameBindName(dec, display) && (decHead < 0 || decHead == athlete)) return false;
            string want = athlete >= 0 && athlete < AthleteCount ? AthleteKey[athlete] : "LEGACY";
            detail = "manifest bind='" + dec + "' disagrees with " + (display ?? "?") + " -> " + want + " (table wins)";
            return true;
        }
        public static string BindConflictLine(string display, int athlete, string detail)
        {
            return "mhheads12 " + (display ?? "?") + " BIND ERROR " + (detail ?? "conflict") + (athlete >= 0 && athlete < AthleteCount ? " (bound " + AthleteKey[athlete] + ")" : "");
        }
        public static string EnvConflictLine(string display)
        {
            return "mhheads12 " + (display ?? "?") + " BIND ERROR env assigns more than one head to this athlete (no bind; never both heads on one athlete)";
        }
        public static string DeclaredN6Line(string key, int declared)
        {
            return "mhheads12 " + (key ?? "?") + " declared _N6Wet=" + declared + " (pair-gated on a real wet mask + WET4E behind R12DEFAULTS; not an opt-in)";
        }
        /// <summary>Body id for a lineup slot. Current = V5 sexed body; Roster = RosterIds (KESTREL, LINNET, OSPREY, HARRIER).</summary>
        public static string BodyKeyOfLineup(int lineup, int idx, bool female)
        {
            if (lineup == LineupRoster)
            {
                if (idx == 0) return "KESTREL"; if (idx == 1) return "LINNET"; if (idx == 2) return "OSPREY"; if (idx == 3) return "HARRIER";
                return null;
            }
            return female ? BodyV5F : BodyV5M;
        }
        /// <summary>Stable bind log (one line per athlete at bind, never silent). reason is "not in map" when the body is unmapped.</summary>
        public static string BindLogLine(string displayName, string bodyKey, int athlete, byte reason)
        {
            return BindLogLine(displayName, bodyKey, athlete, reason, false, null);
        }
        public static string BindLogLine(string displayName, string bodyKey, int athlete, byte reason, bool provisional, string source)
        {
            string dest = (athlete >= 0 && athlete < AthleteCount && reason == OK) ? AthleteKey[athlete] : "LEGACY";
            string why = athlete < 0 ? (source == "env-conflict" ? "env-conflict" : "not in map") : ReasonName[reason];
            string line = "mhheads12 " + (displayName ?? "?") + " body=" + (bodyKey ?? "") + " -> " + dest + " reason=" + why;
            if (!string.IsNullOrEmpty(source) && source != "none") line += " source=" + source;
            if (provisional) line += " PROVISIONAL (V5_F lineup-order fallback, flagged for Justin / Holly)";
            return line;
        }
        /// <summary>One-time forced-shot log (Mateo 12:13). Greppable; req != eff is INVALID. shot is face or chase.</summary>
        public static string ForceLodLogLine(string athlete, string shot, string tier, int req, int eff, int maxLod)
        {
            return "mhlod " + (athlete ?? "?") + " shot=" + shot + " tier=" + tier + " req=" + req + " eff=" + eff + " maxLOD=" + maxLod;
        }

        // ---- fixed names (Holly 10:06 PM CT): MH_<NAME>_Head / MH_<NAME>_Hair, MH_<NAME>_<Role>, MH_<NAME>_Head_LOD0/1/2 and _Hair_LOD0/1/2.
        public static string PrefabHead(int a) { return a < 0 || a >= AthleteCount ? null : "MH_" + AthleteKey[a] + "_Head"; }
        public static string PrefabHair(int a) { return a < 0 || a >= AthleteCount ? null : "MH_" + AthleteKey[a] + "_Hair"; }
        public static string MaterialPattern(int a, string role) { return a < 0 || a >= AthleteCount || role == null ? null : "MH_" + AthleteKey[a] + "_" + role; }
        public static string LodRendererName(int a, bool hair, int lod) { return a < 0 || a >= AthleteCount || lod < 0 || lod > 2 ? null : "MH_" + AthleteKey[a] + (hair ? "_Hair_LOD" : "_Head_LOD") + lod; }
        static bool TokenEqRange(string s, int a, int b, string t)
        {
            if (s == null || t == null || b - a != t.Length) return false;
            for (int i = 0; i < t.Length; i++) if (s[a + i] != t[i]) return false;
            return true;
        }
        /// <summary>Prefab must be exactly MH_&lt;NAME&gt;_Head (or _Hair).</summary>
        public static bool NameMatchesPrefab(int a, string n, bool hair) { return n != null && n == (hair ? PrefabHair(a) : PrefabHead(a)); }
        /// <summary>Material: exactly MH_&lt;NAME&gt;_&lt;Role&gt;. Hair may add a single underscore suffix (MH_LINNET_Hair_Cards / _Cap / _Wisps / _Fringe) for sub-slots.</summary>
        public static bool NameMatchesMaterial(int a, int role, string n)
        {
            if (n == null || a < 0 || a >= AthleteCount || role < 0 || role >= RoleCount) return false;
            string prefix = "MH_" + AthleteKey[a] + "_"; if (!n.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string rest = n.Substring(prefix.Length); string roleKey = RoleKey[role];
            if (rest == roleKey) return true;
            if (role != R_Hair || rest.Length <= roleKey.Length + 1 || !rest.StartsWith(roleKey + "_", StringComparison.Ordinal)) return false;
            for (int i = roleKey.Length + 1; i < rest.Length; i++) { char c = rest[i]; if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) return false; }
            return rest.Length > roleKey.Length + 1;
        }
        /// <summary>Renderer: exactly MH_&lt;NAME&gt;_Head_LOD0/1/2 or MH_&lt;NAME&gt;_Hair_LOD0/1/2.</summary>
        public static bool NameMatchesRenderer(int a, string n)
        {
            int lod; bool hair; return NameMatchesRenderer(a, n, out hair, out lod);
        }
        public static bool NameMatchesRenderer(int a, string n, out bool hair, out int lod)
        {
            hair = false; lod = -1;
            if (n == null || a < 0 || a >= AthleteCount) return false;
            string prefix = "MH_" + AthleteKey[a] + "_"; if (!n.StartsWith(prefix, StringComparison.Ordinal)) return false;
            int at = prefix.Length;
            if (TokenEqRange(n, at, at + 5, "Head_")) { hair = false; at += 5; }
            else if (TokenEqRange(n, at, at + 5, "Hair_")) { hair = true; at += 5; }
            else return false;
            if (!TokenEqRange(n, at, at + 3, "LOD") || at + 4 != n.Length) return false;
            char c = n[at + 3]; if (c < '0' || c > '2') return false;
            lod = c - '0'; return true;
        }
        /// <summary>Skin bones of a head or hair mesh must include mixamorig:Neck and mixamorig:Head (Holly 10:06 PM CT).</summary>
        public static bool BonesIncludeNeckAndHead(string[] names, int count)
        {
            if (names == null) return false;
            bool neck = false, head = false;
            for (int i = 0; i < count && i < names.Length; i++)
            {
                if (names[i] == NeckBone) neck = true;
                else if (names[i] == HeadBone) head = true;
            }
            return neck && head;
        }
        /// <summary>32 distinct vertex ids (Holly 10:06 PM CT). Repeated ids (e.g. Holly's WIP ring of 31 entries / 29 distinct) fail.</summary>
        public static bool RingIdsDistinct32(int[] ids)
        {
            if (ids == null || ids.Length != NeckRingVerts) return false;
            for (int i = 0; i < ids.Length; i++)
                for (int j = i + 1; j < ids.Length; j++) if (ids[i] == ids[j]) return false;
            return true;
        }

        // ---- tier gate: ONE LINE (12 cells: Android L M H | iOS L M H | PC L M H | WebGL L M H) -------------------------------------------------------
        // Justin bar 9edd6347 l.48 (10:05 PM CT): "MetaHuman heads on every native tier (PC-H/M/L, Phone-H/M/L). No legacy fallback on phones.
        // Only WebGL stays on legacy heads (licence)." Holly 10:06 PM CT: no tier-based legacy fallback. Legacy = WebGL, kill switch, or a missing / failed handoff.
        static readonly byte[] Table =
        {
        //  Android   iOS       PC        WebGL
        //  L  M  H   L  M  H   L  M  H   L  M  H
            1, 1, 1,  1, 1, 1,  1, 1, 1,  0, 0, 0,   // MHHEAD
        };
        // LOD floor = the finest LOD the AUTOMATIC (screen-size) path may pick. ForceLOD(0) on face cam / close-chase is NOT raised by the floor
        // (Justin 10:05 PM CT: "Close-chase stays ForceLOD(0)" / "everywhere").
        // Holly 9:25 PM CT, quoted: "Phone-H uses LOD1 with 1k textures as its floor" — Phone-H only, not every phone.
        // Justin bar 9edd6347 l.27 still says "Phone-H tops out at LOD1"; l.49 requires LOD2 reachable on Phone-L (no visible pop at the LOD1 to LOD2 switch).
        // Reading (flagged in MHHEADS.md): Phone-H floor 1 (auto only); Phone-M and Phone-L floor 0 so LOD2 is reachable. Phone-M was not named; same as Phone-L
        // so a LOD1 to LOD2 switch can exist there too. 1k textures are used on every phone tier (Holly 10:06 PM CT).
        static readonly byte[] Floor =
        {
            0, 0, 1,  0, 0, 1,  0, 0, 0,  0, 0, 0,
        };
        public static int Cell(int platform, int preset) { return platform < Android || platform > WebGL || preset < Low || preset > High ? 0 : Table[platform * 3 + preset]; }
        public static int LodFloor(int platform, int preset) { return platform < Android || platform > WebGL || preset < Low || preset > High ? 0 : Floor[platform * 3 + preset]; }
        public static bool NeedsTex1k(int platform) { return platform == Android || platform == IOS; }   // Phone-H, Phone-M and Phone-L share the 1k set (Holly 10:06 / Justin 10:05)

        // ---- roles (Holly 9:25 PM CT item 3: "Skin, Eye, EyeWet/Cornea, Lashes, Brows, Hair, Teeth/Mouth") -----------------------------------------------
        // Cornea is its OWN role (not an alias of EyeWet): Holly's LINNET build (_work/LINNET/build/build_head_stats.json, 21:39 CT) splits the eye into
        // Eye / Cornea / EyeWet slots, so a manifest may list both. Both re-arm the same 5b eye class (HasProperty gated).
        public const int R_Skin = 0, R_Eye = 1, R_EyeWet = 2, R_Lashes = 3, R_Brows = 4, R_Hair = 5, R_TeethMouth = 6, R_Cornea = 7, RoleCount = 8;
        public static readonly string[] RoleKey = { "Skin", "Eye", "EyeWet", "Lashes", "Brows", "Hair", "TeethMouth", "Cornea" };
        /// <summary>Required for a head to go live. Skin, Eye and Hair: Justin bar l.32-34 (skin, hair strands, eyes). EyeWet / Lashes / Brows / Teeth are
        /// optional per head (a head may bake them into another slot); a missing optional role is logged, not fatal.</summary>
        public static readonly bool[] RoleRequired = { true, true, false, false, false, true, false, false };
        // What each role re-arms. Tier applier r3 class (SkiTierLookTable.C_*; 0 = none) and wet-4e r2 driver kind (WetnessDriver.RoleSkin / RoleHair; 0 = none).
        // Skin -> the "skin without 4c" class (C_Face125Skin write set: R4 only, never 4c; R4 is in Justin's SkinHold, so 0 writes today).
        // Eye / EyeWet / Cornea -> the 5b eye class (writes _R5Eye / _R5EYE_ON only where the shader declares them; HasProperty gated in the applier).
        // Hair -> the hair class (statics FULLY LEGACY in r3: 0 writes) + the wet driver hair kind (_Wetness, and _HairClump only when armed, LOD0 only).
        public const int Tier_None = 0, Tier_Skin = 3, Tier_Eye = 4, Tier_Hair = 5;          // = SkiTierLookTable.C_Face125Skin / C_Face125Eye / C_Hair (asserted in the tests)
        public const byte Wet_None = 0, Wet_Skin = 1, Wet_Hair = 3;                            // = WetnessDriver.RoleSkin (KHead) / RoleHair (KHair) (asserted in the tests)
        public static readonly int[] RoleTierClass = { Tier_Skin, Tier_Eye, Tier_Eye, Tier_None, Tier_None, Tier_Hair, Tier_None, Tier_Eye };
        public static readonly byte[] RoleWetKind = { Wet_Skin, Wet_None, Wet_None, Wet_None, Wet_None, Wet_Hair, Wet_None, Wet_None };
        public static int RoleOfKey(string key)
        {
            if (key == null) return -1;
            for (int i = 0; i < RoleCount; i++) if (string.Equals(key, RoleKey[i], StringComparison.Ordinal)) return i;
            if (key == "Teeth" || key == "Mouth") return R_TeethMouth;
            return -1;
        }

        // ---- budgets ----------------------------------------------------------------------------------------------------------------------------------
        // LOD0 / LOD1: Justin bar ac1bec7d l.27 "head + hair <= 41,590 tris at LOD0 and <= 7,996 at LOD1 (current Face125 numbers)".
        // LOD2 3,260: Mateo munoz/rank3/RANK3-INVENTORY.md l.89 (measured OSPREY head spawn LOD2). Justin accepted and owns this cap at 10:05 PM CT
        // (bar 9edd6347 l.49): "The silhouette must read as hair and a real head, with no visible pop at the LOD1 to LOD2 switch on Phone-L."
        // LOD2 hair must be more than the cap (Holly is adding an alpha fringe or card stubs within budget).
        public static readonly int[] TriBudget = { 41590, 7996, 3260 };
        public const int NeckRingVerts = 32;                              // Holly 9:25 PM CT "welds on the 32-vert neck ring"; Crew12.cs:9,17 CREW12_RING_VERTS = 32
        public const string RigName = "mixamorig", NeckBone = "mixamorig:Neck", HeadBone = "mixamorig:Head", Spine2Bone = "mixamorig:Spine2";
        public const float CrewRingAboveSeat = 0.70f;                     // Crew12.cs:56 rh top 0.70 (weld ring, 100 % Neck, :59)
        public const float CrewNeckAboveSeat = 0.62f, CrewHeadAboveSeat = 0.72f;   // Crew12.cs:48 by = 0.10+0.10+0.12+0.14+0.16 (Neck) +0.10 (Head)
        // Legacy GPU value of _N6ScatterTint: the HumanSkin125 proto stores (1, 0.45, 0.32) through SetColor; the GPU sees about (1, 0.171, 0.084)
        // (Holly 9:14 PM CT; r3 TIERAPPLIER.md section 0 H2). The head glue never writes the tint: it inherits the proto's raw vector bit-exact.
        public const float LegacyScatterTintGpuR = 1f, LegacyScatterTintGpuG = 0.171f, LegacyScatterTintGpuB = 0.084f;

        // ---- reasons ------------------------------------------------------------------------------------------------------------------------------------
        public const byte OK = 0, BuildLegacy = 1, MasterOff = 2, PlatformUnknown = 3, TierOff = 4, GlobalOff = 5, AthleteOff = 6, NotInRoster = 7,
            ManifestMissing = 8, RoleMissing = 9, NameInvalid = 10, BudgetLod0 = 11, BudgetLod1 = 12, BudgetLod2 = 13, LodTag = 14, RigMismatch = 15,
            NeckRing = 16, Tex1kMissing = 17, Face125Left = 18, SlotUnmapped = 19, PrefabMissing = 20, JumpMode = 21, RosterHead = 22, PropForbidden = 23,
            AssetMissing = 24, ReasonCount = 25;
        public static readonly string[] ReasonName = { "OK", "build-define WebGL/legacy", "r12 master off", "platform/preset unknown", "tier cell 0",
            "mhhead=0", "athlete in mhhead_off", "not in the r12 roster", "manifest missing", "required role missing", "invalid material name",
            "LOD0 over budget", "LOD1 over budget", "LOD2 over budget", "renderer LOD tag not 0..2", "rig not mixamorig", "neck ring not 32 verts on mixamorig:Neck",
            "1k textures missing (phone)", "Face125 material still visible", "FBX slot not in any role", "prefab missing",
            "jump mode (helmet; same rule as OSPREY MH)", "roster body has a built-in head", "property held / owned elsewhere", "texture / proto / shader not found" };

        // ---- explicit inputs (read ONCE at boot) ----------------------------------------------------------------------------------------------------------
        public static bool IsOff(string s) { return s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase); }
        /// <summary>URL / CLI beats env; bare "?mhhead" = on (same order as SkiR12Defaults.Pick). -1 = nothing explicit, 0 = off, 1 = on.</summary>
        public static int ParseExplicit(string env, string arg)
        {
            string v = arg != null ? (arg.Length == 0 ? "1" : arg) : env;
            if (string.IsNullOrEmpty(v)) return -1;
            return IsOff(v) ? 0 : 1;
        }
        /// <summary>Kill list -> bitmask over the roster (bit i = athlete i forced legacy). URL / CLI list REPLACES the env list (the same "beats" rule).
        /// Tokens: comma separated, trimmed, case-insensitive; "all" or "*" = every athlete. Unknown tokens are ignored. No allocation.</summary>
        public static int ParseKillMask(string env, string arg)
        {
            string s = arg ?? env; if (string.IsNullOrEmpty(s)) return 0;
            int mask = 0, i = 0, n = s.Length;
            while (i < n)
            {
                int j = i; while (j < n && s[j] != ',') j++;
                int a = i, b = j; while (a < b && s[a] == ' ') a++; while (b > a && s[b - 1] == ' ') b--;
                if (TokenEq(s, a, b, "all") || TokenEq(s, a, b, "*")) mask = (1 << AthleteCount) - 1;
                else for (int k = 0; k < AthleteCount; k++) if (TokenEq(s, a, b, KillToken[k])) mask |= 1 << k;
                i = j + 1;
            }
            return mask;
        }
        static bool TokenEq(string s, int a, int b, string t)
        {
            if (b - a != t.Length) return false;
            for (int i = 0; i < t.Length; i++) if (char.ToLowerInvariant(s[a + i]) != t[i]) return false;
            return true;
        }

        /// <summary>Policy half (no assets): does this athlete WANT the MetaHuman head on this platform / preset? OK = yes; otherwise the reason it is legacy.</summary>
        public static byte Policy(int athlete, int platform, int preset, bool master, int explicitGlobal, int killMask, bool buildForcesLegacy)
        { return Policy(athlete, platform, preset, master, explicitGlobal, killMask, buildForcesLegacy, false, false); }
        /// <summary>Full policy. O6 (Justin 12:12 AM CT): rosterHeadOn does not block a READY MH handoff (parameter kept for call-site compatibility). Jump mode still returns JumpMode for non-crew (flagged). Crew never jump.</summary>
        public static byte Policy(int athlete, int platform, int preset, bool master, int explicitGlobal, int killMask, bool buildForcesLegacy, bool jumpMode, bool rosterHeadOn)
        {
            if (buildForcesLegacy) return BuildLegacy;
            if (athlete < 0 || athlete >= AthleteCount) return NotInRoster;
            if (!master) return MasterOff;
            if (platform == WebGL) return BuildLegacy;                         // licence: only WebGL is a tier-level legacy (Justin bar 9edd6347 l.48)
            if (platform < Android || platform > WebGL || preset < Low || preset > High) return PlatformUnknown;
            int v = Cell(platform, preset); if (explicitGlobal >= 0) v = explicitGlobal;
            if (v == 0) return explicitGlobal == 0 ? GlobalOff : TierOff;      // native cells are all 1; TierOff is unreachable on a known native cell
            if ((killMask & (1 << athlete)) != 0) return AthleteOff;
            // O6 resolved (Justin 12:12 AM CT): a READY MH handoff for this body wins over RosterHead. rosterHeadOn no longer blocks.
            // RosterHead remains the visual fallback in glue when there is no handoff, a failed handoff, the kill switch, or WebGL.
            // Jump mode is unchanged (still JumpMode for non-crew; flagged).
            if (!IsCrew[athlete] && jumpMode) return JumpMode;
            return OK;
        }

        // ---- manifest (materials.json, JsonUtility-compatible field names; schema proposed in HOLLY-CHECKLIST.md) -----------------------------------
        [Serializable] public sealed class Tex { public string prop; public string path; }
        [Serializable] public sealed class Num { public string prop; public float value; }
        [Serializable] public sealed class Vec { public string prop; public float x, y, z, w; }
        [Serializable] public sealed class Render { public string surface; public int queue; public string[] keywords_on; public string[] keywords_off; public string alpha_to_mask; }   // Holly r3 render_state. alpha_to_mask is informational only (Hair A2C request, desktop only); r4d does not set _AlphaToMask / alpha-to-coverage
        [Serializable] public sealed class Role { public string role; public string[] materials; public string shader; public string proto; public Tex[] textures; public Tex[] textures_1k; public Num[] floats; public Vec[] vectors; public Render render_state; }   // r4c: optional per-role render state (Holly r3 key "render_state"). Absent = null / queue 0 = "not declared"; JsonUtility ignores unknown keys
        [Serializable] public sealed class Manifest
        {
            public string athlete; public string prefab; public string hair_prefab; public string rig; public int neck_ring_verts; public string neck_ring_bone;
            public int[] lod_tris; public int[] neck_ring_distinct; public int[] neck_ring_ids0, neck_ring_ids1, neck_ring_ids2; public Role[] roles;
            public bool legacy_ponytail125;   // LINNET r2: false — ponytail is cards inside MH_*_Hair_LOD0/1/2; Mh12CollectHide still turns ponytail125 off
            public string ponytail;
            public string body;             // documentation; LINNET and KESTREL both declare SkierV5_F_r5c_211 — not a unique bind key
            public int _N6Wet;              // documentation (Holly top-level _N6Wet: 1). NEVER an opt-in: _N6 still runs only via Mh12PairOn.
            public string mask_ms_R;        // documentation only
            public string bind;             // optional (Holly: next drop). Display name this head is for. Wins over the table only when they agree; a disagreement is logged and the table wins.
            public string display_name;     // Holly LINNET r4: lineup display name ("HANNAH BROOKS"). Used for athlete matching. `athlete` stays the head / folder key.
        }

        /// <summary>A material name that must never be registered for a new head: empty, Face125, the OSPREY / body / legacy-hair names the tier applier and
        /// the wet driver already own, or an Unreal export placeholder (M_GrayTexture_*, M_Hide*, seen in holly/r12-mh-roster/_work/LINNET/ue/*.fbx).</summary>
        public static bool NameForbidden(string n)
        {
            if (string.IsNullOrEmpty(n) || n.Trim().Length != n.Length) return true;
            if (n.StartsWith("M_Face125_", StringComparison.Ordinal)) return true;
            if (n.StartsWith("M_OSPREY_", StringComparison.Ordinal) || n.StartsWith("INTERNAL_ONLY_mat_skierBase_", StringComparison.Ordinal)) return true;
            if (n.StartsWith("M_GrayTexture", StringComparison.Ordinal) || n.StartsWith("M_Hide", StringComparison.Ordinal)) return true;
            if (n.EndsWith(" (Instance)", StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Properties a materials.json may NOT set (they keep the proto / legacy value): Justin's skin hold (R4 + 4c legacy on every tier, 9:13 PM CT;
        /// tier applier r3 SkinHold), the hair statics and clump (fully legacy in r12, Justin option B 9:13 PM CT + Holly 9:14 PM CT; the wet driver owns
        /// _HairClump), and the wet driver's dynamic _WetAge. Everything else is set only where the shader has it (HasProperty).</summary>
        public static readonly string[] HeldProps = { "_N6ScatterTint", "_N6ScatterGain", "_R4SSS", "_R4SSSMix", "_R4SSSShadowTint", "_R5Eye",
            "_HairWetDarken", "_HairWetSpecExpGain", "_HairClump", "_WetAge" };
        public static bool PropHeld(string prop) { if (prop == null) return true; for (int i = 0; i < HeldProps.Length; i++) if (prop == HeldProps[i]) return true; return false; }

        /// <summary>Static manifest check (boot / rebuild only; may allocate the detail string). OK or the first failing reason.</summary>
        public static bool ManifestAthleteOk(Manifest m, int athlete)
        {
            if (m == null || athlete < 0 || athlete >= AthleteCount) return false;
            if (string.Equals(m.athlete, AthleteKey[athlete], StringComparison.Ordinal)) return true;
            return AthleteOfDisplay(m.athlete) == athlete;   // next drop may put the display name in `athlete`
        }

        public static byte ValidateManifest(Manifest m, int athlete, int platform, out string detail)
        {
            detail = null;
            if (m == null) { detail = "no materials.json"; return ManifestMissing; }
            if (athlete < 0 || athlete >= AthleteCount || !ManifestAthleteOk(m, athlete)) { detail = "athlete '" + m.athlete + "'"; return ManifestMissing; }
            if (string.IsNullOrEmpty(m.prefab)) { detail = "prefab"; return PrefabMissing; }
            if (!NameMatchesPrefab(athlete, m.prefab, false)) { detail = "prefab '" + m.prefab + "' (want " + PrefabHead(athlete) + ")"; return NameInvalid; }
            if (!string.IsNullOrEmpty(m.hair_prefab) && !NameMatchesPrefab(athlete, m.hair_prefab, true)) { detail = "hair_prefab '" + m.hair_prefab + "' (want " + PrefabHair(athlete) + ")"; return NameInvalid; }
            if (PathIsWork(m.prefab) || PathIsWork(m.hair_prefab)) { detail = "_work path"; return NameInvalid; }
            if (!string.Equals(m.rig, RigName, StringComparison.Ordinal)) { detail = "rig '" + m.rig + "'"; return RigMismatch; }
            if (m.neck_ring_verts != NeckRingVerts || !string.Equals(m.neck_ring_bone, NeckBone, StringComparison.Ordinal)) { detail = "ring " + m.neck_ring_verts + " on '" + m.neck_ring_bone + "'"; return NeckRing; }
            if (m.neck_ring_distinct == null || m.neck_ring_distinct.Length != 3 || m.neck_ring_distinct[0] != NeckRingVerts || m.neck_ring_distinct[1] != NeckRingVerts || m.neck_ring_distinct[2] != NeckRingVerts)
            { detail = "neck_ring_distinct must be [32,32,32] (one per LOD)"; return NeckRing; }
            if ((m.neck_ring_ids0 != null && !RingIdsDistinct32(m.neck_ring_ids0)) || (m.neck_ring_ids1 != null && !RingIdsDistinct32(m.neck_ring_ids1)) || (m.neck_ring_ids2 != null && !RingIdsDistinct32(m.neck_ring_ids2)))
            { detail = "neck ring ids not 32 distinct on every LOD"; return NeckRing; }
            if (m.lod_tris == null || m.lod_tris.Length != 3) { detail = "lod_tris must list LOD0..LOD2"; return LodTag; }
            byte b = CheckBudget(m.lod_tris[0], m.lod_tris[1], m.lod_tris[2]); if (b != OK) { detail = "declared lod_tris " + m.lod_tris[0] + "/" + m.lod_tris[1] + "/" + m.lod_tris[2]; return b; }
            if (m.roles == null) { detail = "roles"; return RoleMissing; }
            int seen = 0;
            for (int i = 0; i < m.roles.Length; i++)
            {
                var r = m.roles[i]; int k = r != null ? RoleOfKey(r.role) : -1;
                if (k < 0) { detail = "unknown role '" + (r != null ? r.role : null) + "'"; return RoleMissing; }
                if ((seen & (1 << k)) != 0) { detail = "role listed twice: " + RoleKey[k]; return RoleMissing; }
                if (r.materials == null || r.materials.Length == 0) { if (RoleRequired[k]) { detail = "no material for " + RoleKey[k]; return RoleMissing; } continue; }
                for (int j = 0; j < r.materials.Length; j++)
                {
                    if (NameForbidden(r.materials[j]) || !NameMatchesMaterial(athlete, k, r.materials[j]) || PathIsWork(r.materials[j])) { detail = RoleKey[k] + " '" + r.materials[j] + "'"; return NameInvalid; }
                    for (int i2 = 0; i2 <= i; i2++)
                    {
                        var o = m.roles[i2]; if (o == null || o.materials == null) continue;
                        int lim = i2 == i ? j : o.materials.Length;
                        for (int j2 = 0; j2 < lim; j2++) if (string.Equals(o.materials[j2], r.materials[j], StringComparison.Ordinal)) { detail = "duplicate material '" + r.materials[j] + "'"; return NameInvalid; }
                    }
                }
                if (string.IsNullOrEmpty(r.proto) && string.IsNullOrEmpty(r.shader)) { detail = RoleKey[k] + " has neither proto nor shader"; return RoleMissing; }
                if (r.floats != null) for (int q = 0; q < r.floats.Length; q++) if (r.floats[q] == null || PropHeld(r.floats[q].prop)) { detail = RoleKey[k] + " float " + (r.floats[q] != null ? r.floats[q].prop : null); return PropForbidden; }
                if (r.vectors != null) for (int q = 0; q < r.vectors.Length; q++) if (r.vectors[q] == null || PropHeld(r.vectors[q].prop)) { detail = RoleKey[k] + " vector " + (r.vectors[q] != null ? r.vectors[q].prop : null); return PropForbidden; }
                if (TexPathWork(r.textures) || TexPathWork(r.textures_1k)) { detail = RoleKey[k] + " texture path under _work"; return NameInvalid; }
                if (NeedsTex1k(platform) && HasTextures(r.textures) && !HasTextures(r.textures_1k)) { detail = RoleKey[k] + " textures_1k"; return Tex1kMissing; }
                seen |= 1 << k;
            }
            for (int k = 0; k < RoleCount; k++) if (RoleRequired[k] && (seen & (1 << k)) == 0) { detail = "required role " + RoleKey[k]; return RoleMissing; }
            return OK;
        }
        static bool HasTextures(Tex[] t) { if (t == null) return false; for (int i = 0; i < t.Length; i++) if (t[i] != null && !string.IsNullOrEmpty(t[i].path)) return true; return false; }
        static bool TexPathWork(Tex[] t) { if (t == null) return false; for (int i = 0; i < t.Length; i++) if (t[i] != null && PathIsWork(t[i].path)) return true; return false; }

        /// <summary>Role of an imported FBX slot material name under this manifest; -1 = not listed (the head then stays legacy: SlotUnmapped).</summary>
        public static int RoleOfMaterial(Manifest m, string slotName)
        {
            if (m == null || m.roles == null || slotName == null) return -1;
            for (int i = 0; i < m.roles.Length; i++)
            {
                var r = m.roles[i]; if (r == null || r.materials == null) continue;
                for (int j = 0; j < r.materials.Length; j++) if (string.Equals(r.materials[j], slotName, StringComparison.Ordinal)) return RoleOfKey(r.role);
            }
            return -1;
        }

        // ---- LOD ------------------------------------------------------------------------------------------------------------------------------------------
        /// <summary>Renderer name -> LOD 0..2 from its "_LOD0/1/2" tag. -1 = no tag or a tag above 2 (LOD3+: MetaHuman exports carry LOD0..LOD7; only 3 levels ship).</summary>
        public static int LodOfName(string n)
        {
            if (n == null) return -1;
            int at = -1, found = -1;
            while ((at = n.IndexOf("LOD", at + 1, StringComparison.Ordinal)) >= 0)
            {
                if (at + 3 >= n.Length) break;
                char c = n[at + 3]; if (c < '0' || c > '9') continue;
                if (at + 4 < n.Length && n[at + 4] >= '0' && n[at + 4] <= '9') return -1;   // LOD10+
                if (found >= 0) return -1;                                                     // two tags: ambiguous
                found = c - '0';
            }
            return found >= 0 && found <= 2 ? found : -1;
        }
        public static byte CheckBudget(int t0, int t1, int t2)
        {
            if (t0 < 0 || t0 > TriBudget[0]) return BudgetLod0;
            if (t1 < 0 || t1 > TriBudget[1]) return BudgetLod1;
            if (t2 < 0 || t2 > TriBudget[2]) return BudgetLod2;
            return OK;
        }
        /// <summary>Kept for tests and any caller that still asks: identity unless a floor is applied to the AUTO path.
        /// Slot substitution is no longer used at runtime: ForceLOD(0) on close-chase / face cam must show the real LOD0 meshes (Justin 10:05 PM CT).</summary>
        public static int SourceLevel(int level, int floor) { return level < 0 ? 0 : (level > 2 ? 2 : level); }
        /// <summary>Default LOD0 / LOD1 / LOD2 screen-relative transition heights = OspreyMH211.cs:31 MH_ROOT_LOD_H. Holly did not give other values.
        /// LOD0 at 0.99 is effectively ForceLOD-only. LOD1 = 0.30, LOD2 = 0.01. Per-tier table below; overridable via the r12 resolver.</summary>
        public static readonly float[] LodH = { 0.99f, 0.30f, 0.01f };
        public const string LodH0Env = "SKIVIEW_MHLOD_H0", LodH0Arg = "mhlod_h0";
        public const string LodH1Env = "SKIVIEW_MHLOD_H1", LodH1Arg = "mhlod_h1";
        public const string LodH2Env = "SKIVIEW_MHLOD_H2", LodH2Arg = "mhlod_h2";
        // 12 cells x 3 heights (Android L M H, iOS L M H, PC L M H, WebGL L M H), defaults all equal to LodH. Indexed (platform * 3 + preset) * 3 + level.
        static readonly float[] LodHTable =
        {
            0.99f, 0.30f, 0.01f,  0.99f, 0.30f, 0.01f,  0.99f, 0.30f, 0.01f,
            0.99f, 0.30f, 0.01f,  0.99f, 0.30f, 0.01f,  0.99f, 0.30f, 0.01f,
            0.99f, 0.30f, 0.01f,  0.99f, 0.30f, 0.01f,  0.99f, 0.30f, 0.01f,
            0.99f, 0.30f, 0.01f,  0.99f, 0.30f, 0.01f,  0.99f, 0.30f, 0.01f,
        };
        public static void TableLodH(int platform, int preset, float[] dst)
        {
            int cell = platform < Android || platform > WebGL || preset < Low || preset > High ? -1 : platform * 3 + preset;
            int b = cell < 0 ? 0 : cell * 3;
            if (dst != null && dst.Length >= 3) { dst[0] = LodHTable[b]; dst[1] = LodHTable[b + 1]; dst[2] = LodHTable[b + 2]; }
        }
        /// <summary>Parse a height override (arg beats env). Returns NaN when missing / empty / not a number.</summary>
        public static float ParseHeight(string env, string arg)
        {
            string v = arg ?? env; if (string.IsNullOrEmpty(v)) return float.NaN;
            float x; return float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x) ? x : float.NaN;
        }
        /// <summary>Boot / rebuild only (SetLODs allocates; never per frame). Starts from the cell's table row, applies explicit overrides (NaN = none),
        /// clamps each value to the open interval (0, 1), and requires a strict descent dst[0] &gt; dst[1] &gt; dst[2]. On any failure writes the table
        /// row (already valid) and returns false.</summary>
        public static bool ResolveLodH(int platform, int preset, float ex0, float ex1, float ex2, float[] dst)
        {
            if (dst == null || dst.Length < 3) return false;
            TableLodH(platform, preset, dst);
            float t0 = dst[0], t1 = dst[1], t2 = dst[2];
            if (!float.IsNaN(ex0)) dst[0] = ex0; if (!float.IsNaN(ex1)) dst[1] = ex1; if (!float.IsNaN(ex2)) dst[2] = ex2;
            for (int i = 0; i < 3; i++) if (!(dst[i] > 0f && dst[i] < 1f)) { dst[0] = t0; dst[1] = t1; dst[2] = t2; return false; }
            if (!(dst[0] > dst[1] && dst[1] > dst[2])) { dst[0] = t0; dst[1] = t1; dst[2] = t2; return false; }
            return true;
        }

        // ---- fade mode (Holly 10:06 PM CT): Phone-L wants CrossFade (dither) IF the tier supports it. Default = hard cut (None) everywhere else.
        // Evidence (read-only):
        //   Mobile_RPAsset.asset (/workspace/SkiView/Assets/Settings, md5 c4ad3fe6) l.33 m_EnableLODCrossFade: 1, l.34 m_LODCrossFadeDitheringType: 1
        //     (= Unity URP LODCrossFadeDitheringType.BlueNoise; 0 = BayerMatrix).
        //   URP Lit ships the variant (diego/nextver-1a/urp-17.3-src/universal/Shaders/Lit.shader:166 #pragma multi_compile _ LOD_FADE_CROSSFADE);
        //   SkiViewVegWind.shader:53 already has the same pragma.
        //   SkiView/HumanSkin and SkiView/AnisoHair do NOT: fold-in-w123 tree SkiViewHumanSkin.shader ForwardLit pragmas at :92-94 are fog / shadows /
        //   soft shadows only (same at diego/r11/stage :93-95); AnisoHair.shader ForwardLit :38-40 (r11 :40-42). No LOD_FADE_CROSSFADE, no LODDitheringTransition.
        // Until Holly adds that pragma to HumanSkin and AnisoHair, FadeModeOf returns None even on Phone-L (a CrossFade group would draw both LODs fully
        // and z-fight). Flip MhShadersCompileLodFadeCrossFade when the shaders ship the variant. Note for Mateo: a real CrossFade draws both LODs
        // during the transition, which costs frame time on Phone-L.
        public const int FadeNone = 0, FadeCross = 1;   // = LODFadeMode.None / CrossFade
        public const bool UrpMobileLodCrossFadeEnabled = true;            // Mobile_RPAsset.asset:33
        public const int UrpMobileLodCrossFadeDitherType = 1;             // Mobile_RPAsset.asset:34 BlueNoise
        public const bool MhShadersCompileLodFadeCrossFade = true;        // HumanSkin + AnisoHair: no pragma (see above)
        public static bool LodCrossFadeSupported { get { return UrpMobileLodCrossFadeEnabled && MhShadersCompileLodFadeCrossFade; } }
        static readonly byte[] FadeWant =
        {
        //  Android   iOS       PC        WebGL
        //  L  M  H   L  M  H   L  M  H   L  M  H
            1, 0, 0,  1, 0, 0,  0, 0, 0,  0, 0, 0,   // Phone-L wants CrossFade; gated by LodCrossFadeSupported
        };
        public static int FadeWanted(int platform, int preset) { return platform < Android || platform > WebGL || preset < Low || preset > High ? FadeNone : FadeWant[platform * 3 + preset]; }
        public static int FadeModeOf(int platform, int preset) { return LodCrossFadeSupported ? FadeWanted(platform, preset) : FadeNone; }

        // Phone-L LOD1->LOD2 cross-fade, gated per shader (Thu Dec 10 2026). The MH head and hair renderers share the skier ROOT LODGroup with the
        // body, so fadeMode is one setting for all of them. CrossFade is used only when EVERY shader on those renderers declares LOD_FADE_CROSSFADE
        // (keywordSpace, read once at bind / rebuild and cached). A renderer whose shader lacks the variant ignores unity_LODFade and draws both
        // LODs fully during the transition (z-fight), so one missing shader keeps the whole group at None. Holly's shaders are not edited.
        /// <summary>Pure decision: wanted mode for the tier, only if the URP cross-fade is on and every bound shader declares the keyword.</summary>
        public static int FadeModeForShaders(int platform, int preset, bool allDeclare) { return UrpMobileLodCrossFadeEnabled && allDeclare ? FadeWanted(platform, preset) : FadeNone; }

        public const int Cam_Other = 0, Cam_CloseChase = 1, Cam_CloseChaseHero = 2, Cam_Face = 3;
        /// <summary>Close-chase ForceLOD level per tier. Justin 12:07 AM CT interim: Phone-M and Phone-L = 1 until a device measures LOD0; every other cell stays 0. Face cam is fixed at 0 and is not in this table.
        /// If Mateo's Phone-M/L close-chase frame time is over budget, flip the Phone-M/L cells to 1 (or set SKIVIEW_MHLOD_CHASE / mhlod_chase);
        /// face cam stays 0. r12 resolver: table &lt; env SKIVIEW_MHLOD_CHASE &lt; URL/CLI mhlod_chase. Resolve at boot / rebuild only (the per-frame path
        /// only reads the already-parsed override). Values outside 0..2 are ignored (table wins). F2 ForceLOD(0) on every tier is ACCEPTED and
        /// supersedes the old "Phone-H tops out at LOD1"; F1 Phone-M floor 0 is also ACCEPTED.</summary>
        public const string ChaseLodEnv = "SKIVIEW_MHLOD_CHASE", ChaseLodArg = "mhlod_chase";
        public const int ChaseLodUnset = -1;
        static readonly byte[] ChaseLodTable =
        {
        //  Android   iOS       PC        WebGL
        //  L  M  H   L  M  H   L  M  H   L  M  H
            1, 1, 0,  1, 1, 0,  0, 0, 0,  0, 0, 0,   // CHASELOD: Justin 12:07 AM CT interim: Phone-M/L close-chase = 1 until a device measures LOD0; all other cells 0
        };
        public static int ChaseLodOf(int platform, int preset)
        {
            return platform < Android || platform > WebGL || preset < Low || preset > High ? 0 : ChaseLodTable[platform * 3 + preset];
        }
        /// <summary>Parse a close-chase ForceLOD override (arg beats env). Returns ChaseLodUnset (-1) when missing, empty, or not an integer in 0..2.</summary>
        public static int ParseChaseLod(string env, string arg)
        {
            string v = arg ?? env; if (string.IsNullOrEmpty(v)) return ChaseLodUnset;
            int x; return (int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out x) && x >= 0 && x <= 2) ? x : ChaseLodUnset;
        }
        /// <summary>Boot / rebuild only. Starts from the cell's table value; a 0..2 override replaces it. Unset / invalid keeps the table. Clamped to 0..2.</summary>
        public static int ResolveChaseLod(int platform, int preset, int over)
        {
            int t = ChaseLodOf(platform, preset);
            if (over >= 0 && over <= 2) t = over;
            return t < 0 ? 0 : (t > 2 ? 2 : t);
        }
        public static readonly string[] PlatformName = { "Android", "iOS", "PC", "WebGL" };
        public static readonly string[] PresetName = { "Low", "Med", "High" };
        /// <summary>What Diego's Athletes.cs:320 and OspreyMH211.cs:243 do: Mathf.Max(requested, maximumLODLevel).
        /// On rank3 that would turn a face-cam 0 into 1 (Phone-M) or 2 (Phone-L), and a Phone-L close-chase 1 into 2.</summary>
        public static int ScriptClampedLod(int requested, int maximumLODLevel)
        {
            if (requested < 0) return -1;
            int f = requested;
            if (maximumLODLevel > f) f = maximumLODLevel;
            return f > 2 ? 2 : f;
        }
        /// <summary>The LOD we actually show. maximumLODLevel must not raise a forced shot (Justin 12:07 AM CT:
        /// face cam LOD0 on Phone-M/L; Phone-L close-chase LOD1, not LOD2). When requested is finer than maximumLODLevel,
        /// the glue bypasses the LODGroup (enable the requested LOD's renderers, group disabled) so a script or engine
        /// clamp cannot win. QualitySettings is never written.</summary>
        public static int EffectiveForcedLod(int requested, int maximumLODLevel)
        {
            if (requested < 0) return -1;
            return requested > 2 ? 2 : requested;
        }
        public static bool NeedsLodBypass(int requested, int maximumLODLevel) { return requested >= 0 && maximumLODLevel > requested; }

        /// <summary>PER FRAME, allocation-free. -1 = automatic (screen-size, may not pick LOD0 because the default H0 is 0.99).
        /// Face cam is always ForceLOD(0) on every platform / preset (Justin 11:42 / 12:07 AM CT; not raised by the floor, maxLOD, or the chase table).
        /// Close-chase (including hero) uses ResolveChaseLod (table: Phone-M/L = 1, every other cell 0; overridable in dev or via CP1 hook).
        /// Neither is raised by the Phone-H floor or by QualitySettings.maximumLODLevel. A diag pin (&gt;= 0) still wins and is only clamped to 0..2.
        /// The 6-arg overload uses no override (table only). Pass a pre-parsed override (never parse env/args here).</summary>
        public static int HeadForceLod(int camCode, int platform, int preset, int floor, int maxLodLevel, int diagPin)
        {
            return HeadForceLod(camCode, platform, preset, floor, maxLodLevel, diagPin, ChaseLodUnset);
        }
        public static int HeadForceLod(int camCode, int platform, int preset, int floor, int maxLodLevel, int diagPin, int chaseOver)
        {
            int f = -1;
            if (camCode == Cam_Face) f = 0;
            else if (camCode == Cam_CloseChase || camCode == Cam_CloseChaseHero) f = ResolveChaseLod(platform, preset, chaseOver);
            if (diagPin >= 0) f = diagPin;
            if (f < 0) return -1;
            return f > 2 ? 2 : f;
        }

        // ---- swap check -----------------------------------------------------------------------------------------------------------------------------------
        /// <summary>Count Face125 materials among the VISIBLE renderers' material names of a swapped athlete (Athletes.cs:45 "M_Face125_" + tag, :67 M_Face125_Eye,
        /// :83 M_Face125_Ponytail). Anything above 0 sends the athlete back to legacy (Face125Left).</summary>
        public static int CountFace125(string[] names, int count)
        {
            int c = 0; if (names == null) return 0;
            for (int i = 0; i < count && i < names.Length; i++) if (names[i] != null && names[i].StartsWith("M_Face125_", StringComparison.Ordinal)) c++;
            return c;
        }

        /// <summary>Legacy renderer to switch OFF while a MetaHuman head shows: everything under Face125 male / female, the Face125 ponytail and Hair125
        /// (OSPREY hides the first three, OspreyMH211.cs:228-231; the ponytail is added because it carries M_Face125_Ponytail, Athletes.cs:83), and any
        /// other renderer still drawing a Face125 material. GameObjects stay ACTIVE (HeadHide211 / V5 eye hiding / Gaze keep their inputs, OspreyMH211.cs:4).</summary>
        public static bool HideLegacy(bool underLegacyHeadOrHair, string[] matNames, int count) { return underLegacyHeadOrHair || CountFace125(matNames, count) > 0; }

        // ---- neck ring (authoring check; the runtime meshes are not readable) ------------------------------------------------------------------------------
        /// <summary>Boundary loops of a triangle mesh after welding coincident positions (1e-5 m, exact quantised key); fills sizes / meanY in discovery order. Editor / box only.</summary>
        public static int BoundaryLoops(float[] xyz, int[] tris, int[] sizes, float[] meanY)
        {
            int nv = xyz.Length / 3; var weld = new int[nv]; var key = new System.Collections.Generic.Dictionary<(long, long, long), int>();   // exact quantised key (a hashed long merged mirrored verts: box test I1)
            for (int i = 0; i < nv; i++)
            {
                long kx = (long)Math.Round(xyz[i * 3] * 1e5), ky = (long)Math.Round(xyz[i * 3 + 1] * 1e5), kz = (long)Math.Round(xyz[i * 3 + 2] * 1e5);
                var k = (kx, ky, kz); int w;
                if (key.TryGetValue(k, out w)) weld[i] = w; else { key[k] = i; weld[i] = i; }
            }
            var edges = new System.Collections.Generic.Dictionary<long, int>();
            for (int t = 0; t + 2 < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = weld[tris[t + e]], b = weld[tris[t + (e + 1) % 3]]; if (a == b) continue;
                    long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; int c; edges.TryGetValue(k, out c); edges[k] = c + 1;
                }
            var adj = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<int>>();
            foreach (var kv in edges)
            {
                if (kv.Value != 1) continue; int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff);
                if (!adj.ContainsKey(a)) adj[a] = new System.Collections.Generic.List<int>(); if (!adj.ContainsKey(b)) adj[b] = new System.Collections.Generic.List<int>();
                adj[a].Add(b); adj[b].Add(a);
            }
            var seen = new System.Collections.Generic.HashSet<int>(); int nl = 0;
            foreach (var s in adj.Keys)
            {
                if (seen.Contains(s)) continue; var st = new System.Collections.Generic.Stack<int>(); st.Push(s); int cnt = 0; double y = 0;
                while (st.Count > 0) { int v = st.Pop(); if (!seen.Add(v)) continue; cnt++; y += xyz[v * 3 + 1]; foreach (var u in adj[v]) if (!seen.Contains(u)) st.Push(u); }
                if (nl < sizes.Length) { sizes[nl] = cnt; meanY[nl] = (float)(y / cnt); }
                nl++;
            }
            return nl;
        }
        // ---- r4c (Justin 12:53 AM CT, parent 12:56): loud manifest failure + one boot summary per head. NO material / opacity / keyword / sorting fix lives here. ----
        /// <summary>A handoff Holly DELIVERED (check_handoff READY) for this athlete. A missing / invalid / half-bound manifest for one of these is a MANIFEST ERROR and a
        /// visible legacy fallback; an athlete with no handoff (HARRIER, crew today) gets one quiet line. Flip a cell when a handoff lands (one-line change).
        /// A materials.json that exists on disk counts as delivered even if this cell says false.</summary>
        public static readonly bool[] HandoffReady = { true /* LINNET, READY */, true /* KESTREL, READY 1:30 AM CST */, false, false, false };
        public static bool IsReady(int a, bool manifestFileExists) { return manifestFileExists || (a >= 0 && a < AthleteCount && HandoffReady[a]); }
        public static string ErrorLine(string key, string what, string detail)
        {
            return "mhheads12 " + key + " MANIFEST ERROR " + what + ": " + detail + " -> LEGACY (head not bound; no half-bound MH head)";
        }
        public static string NoHandoffLine(string key) { return "mhheads12 " + key + " no handoff (not built yet, expected) -> LEGACY"; }
        /// <summary>The line for a failed manifest / bind-time check. isError = true -> Debug.LogError (loud), false -> a quiet Debug.Log.</summary>
        public static string MissLine(int a, bool manifestFileExists, string what, string detail, out bool isError)
        {
            string key = a >= 0 && a < AthleteCount ? AthleteKey[a] : "?";
            isError = IsReady(a, manifestFileExists);
            return isError ? ErrorLine(key, what, detail) : NoHandoffLine(key);
        }
        /// <summary>Bound check after the head is built (rebuild only). matNames = distinct runtime material names found on the built head renderers;
        /// texDeclared[i] / texBound[i] = textures the role lists for that material vs textures whose property exists on the shader AND holds a texture.
        /// Every material the manifest lists must be on the head (a READY head with a missing Cornea / EyeWet / Lashes / Brows must not bind half), and every declared texture bound.
        /// OK, RoleMissing (detail = role + material), or AssetMissing (detail = material + bound/declared).</summary>
        public static byte CheckBound(Manifest m, string[] matNames, int[] texDeclared, int[] texBound, int n, out string detail)
        {
            detail = null; if (m == null || m.roles == null) { detail = "no roles"; return RoleMissing; }
            for (int k = 0; k < RoleCount; k++)
            {
                Role r = null; for (int i = 0; i < m.roles.Length && r == null; i++) if (m.roles[i] != null && string.Equals(m.roles[i].role, RoleKey[k], StringComparison.Ordinal)) r = m.roles[i];
                if (r == null || r.materials == null) continue;
                for (int j = 0; j < r.materials.Length; j++)
                {
                    bool found = false; for (int i = 0; i < n && !found; i++) found = string.Equals(matNames[i], r.materials[j], StringComparison.Ordinal);
                    if (!found) { detail = "role " + RoleKey[k] + " material '" + r.materials[j] + "' is on no renderer of the built head"; return RoleMissing; }
                }
            }
            for (int i = 0; i < n; i++) if (texBound[i] < texDeclared[i]) { detail = "material '" + matNames[i] + "' textures bound " + texBound[i] + "/" + texDeclared[i] + " (property missing on the shader or texture null)"; return AssetMissing; }
            return OK;
        }
        public static readonly string[] KeywordKey = { "_ALPHATEST_ON", "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON" };
        static readonly string[] KeywordShort = { "ALPHATEST", "TRANSP", "PREMUL" };
        public static string KeywordFlags(bool[] on)
        {
            string s = null; for (int i = 0; i < KeywordShort.Length && on != null && i < on.Length; i++) if (on[i]) s = s == null ? KeywordShort[i] : s + "," + KeywordShort[i];
            return s ?? "-";
        }
        /// <summary>Holly's surface text -> URP _Surface: starts with "Transparent" = 1, starts with "Opaque" (incl. "Opaque alpha-test") = 0, anything else / empty = -1 (not compared).</summary>
        public static int SurfaceOf(string s)
        {
            if (string.IsNullOrEmpty(s)) return -1;
            if (s.StartsWith("Transparent", StringComparison.OrdinalIgnoreCase)) return 1;
            if (s.StartsWith("Opaque", StringComparison.OrdinalIgnoreCase)) return 0;
            return -1;
        }
        static bool Listed(string[] a, string k) { if (a != null) for (int j = 0; j < a.Length; j++) if (string.Equals(a[j], k, StringComparison.Ordinal)) return true; return false; }
        /// <summary>Declared (manifest render_state) vs actual: true = a declaration exists (queue > 0) and its queue differs, its surface (when stated) differs, a keywords_on entry is not enabled or a keywords_off entry is enabled.
        /// Keywords the block does not list are not compared. No declaration = false (harmless). Informational only: never fails a bind.</summary>
        public static bool RenderMismatch(Render d, int surface, int queue, bool[] on)
        {
            if (d == null || d.queue <= 0) return false;
            int ds = SurfaceOf(d.surface); if (ds >= 0 && ds != surface) return true;
            if (d.queue != queue) return true;
            for (int i = 0; i < KeywordKey.Length; i++)
            {
                bool isOn = on != null && i < on.Length && on[i];
                if (Listed(d.keywords_on, KeywordKey[i]) && !isOn) return true;
                if (Listed(d.keywords_off, KeywordKey[i]) && isOn) return true;
            }
            return false;
        }
        /// <summary>One role entry of the boot summary: Role=Mat tex=bound/declared shader surf q kw [decl=none|match|MISMATCH].</summary>
        public static string SummaryRole(string role, string mat, int texBound, int texDeclared, string shader, int surface, int queue, bool[] on, Render d)
        {
            string decl = d == null || d.queue <= 0 ? "none" : (RenderMismatch(d, surface, queue, on) ? "MISMATCH(want " + (d.surface ?? "?") + " q=" + d.queue + ")" : "match");
            string line = role + "=" + mat + " tex=" + texBound + "/" + texDeclared + " shader=" + (shader ?? "?") + " surf=" + (surface < 0 ? "-" : surface.ToString()) + " q=" + queue + " kw=" + KeywordFlags(on) + " decl=" + decl;
            if (d != null && !string.IsNullOrEmpty(d.alpha_to_mask)) line += " a2c=" + d.alpha_to_mask;   // informational only; never applied
            return line;
        }
        /// <summary>One boot summary line per head: mhheads12 LINNET summary roles=8/8 <entries joined by " | ">.</summary>
        public static string SummaryLine(string key, int rolesBound, int rolesDeclared, string joined) { return "mhheads12 " + key + " summary roles=" + rolesBound + "/" + rolesDeclared + " " + joined; }

        public const string UseEyeTexProp = "_UseEyeTex";
        /// <summary>r4c mhtex layer (Diego r12r4c pixels): one line per missing required slot, greppable. Counts toward NOT READY. Does not drop the head.</summary>
        public static string TexMissingLine(string role, string prop) { return "mhtex MISSING " + (role ?? "?") + "." + (prop ?? "?"); }
        public static string TexSummaryLine(string key, int missing, int checkedN)
        {
            return "mhtex " + (key ?? "?") + " missing=" + missing + "/" + checkedN + (missing == 0 ? " OK" : " NOT READY");
        }
        /// <summary>True when the Eye material will sample _EyeTex (shader: if (_UseEyeTex &gt; 0.5)). A bound atlas with the flag off draws the grey procedural iris (EyeParams _IrisColor 0.87).</summary>
        public static bool UseEyeTexOn(float useEyeTex) { return useEyeTex > 0.5f; }
        /// <summary>Walk one live material: append TexMissingLine entries for each declared texture that is unbound, and for Eye._UseEyeTex when the flag is off. missing / checked incremented. No allocation besides the list the caller owns (bind-time).</summary>
        public static void CheckLiveMat(string role, string[] texProps, int texN, bool[] texPresent, bool isEye, bool hasUseEyeProp, float useEyeTex, string[] outLines, ref int outN, ref int missing, ref int checkedN)
        {
            if (texProps != null) for (int i = 0; i < texN && i < texProps.Length; i++)
            {
                if (string.IsNullOrEmpty(texProps[i])) continue;
                checkedN++;
                if (texPresent == null || i >= texPresent.Length || !texPresent[i])
                {
                    missing++; if (outLines != null && outN < outLines.Length) outLines[outN++] = TexMissingLine(role, texProps[i]);
                }
            }
            if (isEye)
            {
                checkedN++;
                if (!hasUseEyeProp || !UseEyeTexOn(useEyeTex))
                {
                    missing++; if (outLines != null && outN < outLines.Length) outLines[outN++] = TexMissingLine(role, UseEyeTexProp);
                }
            }
        }

    }
}
