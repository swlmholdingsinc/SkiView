using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Wave 2 buildings r1 (Colin, PROPOSAL, Dec 11 2026; Scott 8:30 PM CT via Karthik: "upgrade all the buildings on every lake").
    /// Regional PBR look for every building / dock structure on all 9 regional lakes + the home lake, stock URP Lit + C# only
    /// (no Shader Graph, no custom shader, no new assets in the build except two tiny variant-keep materials, see DIEGO-APPLY.md).
    ///  - Every building material is mapped to a surface role by its (builder-given) name: kit atlas body, window glass, wood / stucco siding,
    ///    metal wall, shingle roof, standing-seam metal roof, painted trim, stone / concrete, deck wood, pilings, metal trim, porch lamp.
    ///  - Each role gets the lake biome's palette (home, PNW, marsh, Gulf, Mediterranean, desert): albedo grade, _Smoothness, _Metallic,
    ///    and (not on cedarbend) a shared procedural weathering occlusion map, plus a subtle procedural weathering normal on flat
    ///    (untextured) builder materials. Maps are 256x256, generated ONCE per process, cached statically, made non-readable.
    ///  - Glass: deep cool interior tint, _Smoothness 0.85-0.90, _Metallic 0.05-0.12 so the sky / lake probes read on the panes.
    ///  - Warm window + porch glow (2850 K tungsten, _EMISSION/_EmissionColor only, ZERO Light components) for -timeofday golden / morning,
    ///    or a late-day sun (elevation below 12 deg) with the default preset. Off in daylight.
    /// Perf: ZERO new GameObjects with renderers, lights or shadow casters. Each source material is replaced 1:1 by ONE cached clone
    /// (key = source material), so batch keys / draw counts are unchanged (drawsDelta = 0). Wave2Shore (SkiViewWave2Lakes) runtime
    /// materials are edited in place (they are runtime instances, never assets). Work runs once on lake load (frames 1 and 3),
    /// then the component disables itself: zero per-frame CPU, zero per-frame allocations.
    /// Never touches SkierSim, BoatPath, Kelvin wake, scoring, water, spray, skier layers 29/31, Grime decals or LOD2 impostors.
    /// Kill switch: -wave2buildings 0 / SKIVIEW_WAVE2_BUILDINGS=0 => no object, no write (bit-exact pre-buildings).
    /// Partial: -wave2buildings noglow,nomaps,nohome (comma list). Logs are developer-only; nothing here is player-visible.
    /// </summary>
    [DefaultExecutionOrder(10033)]
    public class SkiViewWave2Buildings : MonoBehaviour
    {
        public enum Role { Skip, KitBody, Glass, Siding, MetalWall, RoofShingle, RoofMetal, Trim, Stone, Deck, Piling, MetalTrim, PorchLamp }
        public enum Biome { Home, Pnw, Marsh, Gulf, Med, Desert }

        public struct Palette
        {
            public Color tint, glassAbs, glassMul, deckTint;
            public float body, siding, shingle, roofMetal, roofSmooth, trim, stone, glassSmooth, glassMetal, ao, glowGain;
        }

        // Artist values on paper (UNTUNED in engine; Justin grades the A/B plates). Ranges per brief: siding 0.14-0.28, metal roof
        // metallic 0.75-0.85 / smoothness 0.22-0.45, glass smoothness 0.85-0.90 / metallic 0.05-0.12.
        public static Palette For(Biome b)
        {
            switch (b)
            {
                case Biome.Pnw: return new Palette { tint = new Color(0.97f, 0.99f, 0.98f), body = 0.20f, siding = 0.18f, shingle = 0.24f, roofMetal = 0.78f, roofSmooth = 0.36f, trim = 0.30f, stone = 0.14f,
                    glassAbs = new Color(0.07f, 0.09f, 0.11f), glassMul = new Color(0.70f, 0.78f, 0.86f), glassSmooth = 0.88f, glassMetal = 0.08f, deckTint = new Color(0.86f, 0.80f, 0.74f), ao = 0.50f, glowGain = 1.00f };
                case Biome.Marsh: return new Palette { tint = new Color(0.98f, 0.99f, 0.96f), body = 0.22f, siding = 0.20f, shingle = 0.24f, roofMetal = 0.78f, roofSmooth = 0.38f, trim = 0.30f, stone = 0.14f,
                    glassAbs = new Color(0.08f, 0.10f, 0.11f), glassMul = new Color(0.72f, 0.80f, 0.84f), glassSmooth = 0.88f, glassMetal = 0.08f, deckTint = new Color(0.88f, 0.84f, 0.78f), ao = 0.45f, glowGain = 1.00f };
                case Biome.Gulf: return new Palette { tint = new Color(1.01f, 1.00f, 0.98f), body = 0.24f, siding = 0.24f, shingle = 0.22f, roofMetal = 0.80f, roofSmooth = 0.40f, trim = 0.32f, stone = 0.16f,
                    glassAbs = new Color(0.08f, 0.11f, 0.13f), glassMul = new Color(0.70f, 0.82f, 0.88f), glassSmooth = 0.90f, glassMetal = 0.10f, deckTint = new Color(0.96f, 0.94f, 0.90f), ao = 0.30f, glowGain = 0.95f };
                case Biome.Med: return new Palette { tint = new Color(1.02f, 1.00f, 0.96f), body = 0.18f, siding = 0.18f, shingle = 0.22f, roofMetal = 0.75f, roofSmooth = 0.34f, trim = 0.28f, stone = 0.14f,
                    glassAbs = new Color(0.09f, 0.10f, 0.12f), glassMul = new Color(0.76f, 0.80f, 0.86f), glassSmooth = 0.88f, glassMetal = 0.08f, deckTint = new Color(0.94f, 0.90f, 0.84f), ao = 0.35f, glowGain = 1.05f };
                case Biome.Desert: return new Palette { tint = new Color(1.03f, 0.99f, 0.94f), body = 0.14f, siding = 0.14f, shingle = 0.22f, roofMetal = 0.82f, roofSmooth = 0.30f, trim = 0.26f, stone = 0.14f,
                    glassAbs = new Color(0.10f, 0.10f, 0.11f), glassMul = new Color(0.78f, 0.80f, 0.84f), glassSmooth = 0.85f, glassMetal = 0.12f, deckTint = new Color(1.00f, 0.94f, 0.86f), ao = 0.30f, glowGain = 1.10f };
                default: return new Palette { tint = Color.white, body = -1f, siding = -1f, shingle = -1f, roofMetal = -1f, roofSmooth = -1f, trim = -1f, stone = -1f,   // home: glass + glow only (home bodies are the bar)
                    glassAbs = new Color(0.10f, 0.12f, 0.15f), glassMul = new Color(0.74f, 0.80f, 0.88f), glassSmooth = 0.88f, glassMetal = 0.08f, deckTint = Color.white, ao = 0f, glowGain = 1.00f };
            }
        }

        public static Biome BiomeOf(string lake)
        {
            switch (lake)
            {
                case "cedarbend": case "harrowpond": case "tallpine": return Biome.Pnw;
                case "heronmarsh": return Biome.Marsh;
                case "gulfwind": case "saltwhite": return Biome.Gulf;
                case "marrowind": case "villaserena": return Biome.Med;
                case "saguaro": return Biome.Desert;
                default: return Biome.Home;
            }
        }

        /// <summary>Surface role from the material name the builders give (SkiViewBuilderP19Lakes KitMat, SkiViewBuilderLakes LakeFlat/LakeMat,
        /// SkiViewBuilderEnv DockMaterials, SkiViewWave2Lakes W2_*, SkiViewBuilderHouses hv2_lotNN_*). Unknown names are skipped.</summary>
        public static Role RoleOf(string n)
        {
            if (string.IsNullOrEmpty(n)) return Role.Skip;
            if (n.EndsWith("_impostor")) return Role.Skip;
            if (n.StartsWith("kit_"))
            {   // current kits: _body (atlas) / _glass. Nora's rebuilt pieces (NORA-BUILDINGS-LIST.md) add role slots with these suffixes.
                if (n.EndsWith("_body")) return Role.KitBody;
                if (n.EndsWith("_glass")) return Role.Glass;
                if (n.EndsWith("_siding") || n.EndsWith("_stucco")) return Role.Siding;
                if (n.EndsWith("_stone")) return Role.Stone;
                if (n.EndsWith("_roofshingle") || n.EndsWith("_rooftile")) return Role.RoofShingle;
                if (n.EndsWith("_roofmetal")) return Role.RoofMetal;
                if (n.EndsWith("_trim")) return Role.Trim;
                if (n.EndsWith("_deck")) return Role.Deck;
                if (n.EndsWith("_piling")) return Role.Piling;
                if (n.EndsWith("_metal")) return Role.MetalTrim;
                if (n.EndsWith("_lamp")) return Role.PorchLamp;
                return Role.Skip;
            }
            if (n.StartsWith("hv2_lot")) return n.EndsWith("_glass") ? Role.Glass : Role.Skip;
            switch (n)
            {
                case "WindowGlass": case "W2_Glass": return Role.Glass;
                case "FarmhouseSiding": case "ShedSiding": case "W2_TowerPanel": case "TowerPanelWhite": case "SpireWhite": return Role.Siding;
                case "BarnMetalWall": case "BarnWainscot": case "ShedWainscot": return Role.MetalWall;
                case "FarmhouseShingle": return Role.RoofShingle;
                case "BarnMetalRoofBlue": case "ShedMetalRoof": case "CoverRoofWhite": case "DockCoverWhite": case "TowerRoofGrey": case "StandRoof": case "W2_TowerRoof": case "SpireCap": return Role.RoofMetal;
                case "TrimWhite": case "SashOffWhite": case "ShedTrim": case "BarnTrimBlue": case "DoorGreen": case "RollUpDoor": case "PorchCeilingBlue": case "SoffitBeige": case "EntryDoorWood": case "GarageDoorWhite": return Role.Trim;
                case "Foundation": case "BridgeConcrete": case "ChimneyBrick": case "FlueTile": return Role.Stone;
                case "DockPlanks": case "W2_DockDeck": case "CoverPost": return Role.Deck;
                case "DockPile": case "W2_DockPile": return Role.Piling;
                case "GutterAlu": case "LiftAluminium": case "StandSteel": case "TowerSteelGrey": case "AluminiumWhite": case "W2_TowerSteel": return Role.MetalTrim;
                case "LampBlack": return Role.PorchLamp;
            }
            return Role.Skip;
        }

        public const string CedarBend = "cedarbend";
        public const float LateDaySunEl = 12f;
        static readonly Color Tungsten = new Color(1.00f, 0.69f, 0.40f);   // ~2850 K (2700-3000 K tungsten), sRGB
        static readonly int SkierLayers = (1 << 29) | (1 << 31);
        static readonly int idBaseColor = Shader.PropertyToID("_BaseColor"), idSmooth = Shader.PropertyToID("_Smoothness"), idMetal = Shader.PropertyToID("_Metallic"),
            idBaseMap = Shader.PropertyToID("_BaseMap"), idBump = Shader.PropertyToID("_BumpMap"), idBumpScale = Shader.PropertyToID("_BumpScale"),
            idOcc = Shader.PropertyToID("_OcclusionMap"), idOccStr = Shader.PropertyToID("_OcclusionStrength"),
            idEmis = Shader.PropertyToID("_EmissionColor"), idEmisMap = Shader.PropertyToID("_EmissionMap"), idMask = Shader.PropertyToID("_MetallicGlossMap");

        static SkiViewWave2Buildings live;
        static Texture2D aoTex, nrmTex;   // shared procedural weathering maps, built once per process

        string lake; Biome biome; Palette pal; bool maps, glowAllowed, home; int frames;
        int renderers, cloned, inPlace, glassN, lampN, skippedSkier;
        string glowState = "off";
        readonly Dictionary<Material, Material> clones = new Dictionary<Material, Material>();
        readonly List<Material> glowMats = new List<Material>();   // glass + porch lamps (clones or Wave2Shore instances)
        readonly List<Material> owned = new List<Material>();

        public static bool Enabled { get { var a = Arg(); return a == null || !(a == "0" || a == "off" || a == "false" || a == "no"); } }
        static string Arg() { var a = SkiViewArgs.Get("wave2buildings") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_WAVE2_BUILDINGS"); return a?.Trim().ToLowerInvariant(); }
        static bool Has(string a, string flag) { if (a == null) return false; foreach (var p in a.Split(',')) if (p.Trim() == flag) return true; return false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { live = null; aoTex = null; nrmTex = null; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init() { SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene; OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
        static void OnScene(Scene s, LoadSceneMode m)
        {
            string id = SkiViewWave2Lakes.LakeOf(s.name); if (id == null) return;
            string a = Arg();
            if (!Enabled) { Debug.Log("[SkiView] wave2-buildings OFF (kill switch -wave2buildings 0 / SKIVIEW_WAVE2_BUILDINGS=0) lake=" + id); return; }
            if (id == "skiview" && Has(a, "nohome")) { Debug.Log("[SkiView] wave2-buildings OFF lake=skiview (nohome)"); return; }
            if (live != null) return;
            var go = new GameObject("SkiViewWave2Buildings") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, s);
            var c = go.AddComponent<SkiViewWave2Buildings>(); c.lake = id; live = c;
            c.biome = BiomeOf(id); c.pal = For(c.biome); c.home = c.biome == Biome.Home;
            c.maps = id != CedarBend && !c.home && !Has(a, "nomaps");   // cedarbend perf guard: params + glow only, no extra texture samples
            c.glowAllowed = !Has(a, "noglow");
        }

        void LateUpdate()
        {
            frames++;
            if (frames == 1) { Apply(); if (SkiViewTimeOfDay.Current == SkiViewTimeOfDay.Preset.Default) SkiViewWave2Lakes.RefreshProbe(); }   // a preset refreshes the probe itself on frame 2
            else if (frames == 3)
            {
                if (glowState == "off" && glowAllowed && SkiViewTimeOfDay.Current == SkiViewTimeOfDay.Preset.Default && SunElevation() < LateDaySunEl)
                { SetGlow(0.80f, 0.70f); glowState = "lateday-sun x0.8"; SkiViewWave2Lakes.RefreshProbe(); }
                Log(); enabled = false;   // done: zero per-frame work from here on
            }
        }

        void OnDestroy()
        {
            foreach (var m in owned) if (m != null) Destroy(m);
            owned.Clear(); clones.Clear(); glowMats.Clear(); if (live == this) live = null;
        }

        static float SunElevation()
        {
            var sun = RenderSettings.sun;
            if (sun == null) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l != null && l.type == LightType.Directional) { sun = l; break; }
            if (sun == null) return 90f;
            return Mathf.Asin(Mathf.Clamp(-sun.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        static bool UnderBuildingRoot(Transform t)
        {
            for (int d = 0; t != null && d < 8; d++, t = t.parent)
            {
                string n = t.name;
                if (n == "KitBuildings" || n == "Buildings" || n == "Wave2Shore" || n == "StartDock" || n == "Docks" || n.StartsWith("Dock_") || n.StartsWith("lot-")) return true;
            }
            return false;
        }

        void Apply()
        {
            var scene = gameObject.scene;
            if (maps) EnsureMaps();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r == null || r.gameObject.scene != scene) continue;
                if (((1 << r.gameObject.layer) & SkierLayers) != 0) { skippedSkier++; continue; }
                var sm = r.sharedMaterials; bool any = false, mine = false;
                for (int i = 0; i < sm.Length; i++)
                {
                    var src = sm[i]; if (src == null) continue;
                    var role = RoleOf(src.name);
                    if (role == Role.Skip) continue;
                    if (!mine) { mine = src.name.StartsWith("kit_") || src.name.StartsWith("hv2_lot") || UnderBuildingRoot(r.transform); if (!mine) break; }
                    if (home && role != Role.Glass) continue;
                    if (src.name.StartsWith("W2_"))
                    {   // SkiViewWave2Lakes runtime instance (DontSave, never an asset): edit in place, once
                        if (!clones.ContainsKey(src)) { clones[src] = src; Grade(src, role); inPlace++; }
                        continue;
                    }
                    if (!clones.TryGetValue(src, out var c))
                    {
                        c = new Material(src) { name = src.name + " (w2b)", hideFlags = HideFlags.DontSave };
                        Grade(c, role); clones[src] = c; owned.Add(c); cloned++;
                    }
                    sm[i] = c; any = true;
                }
                if (any) { r.sharedMaterials = sm; renderers++; }
            }
            var p = SkiViewTimeOfDay.Current;
            if (glowAllowed && p == SkiViewTimeOfDay.Preset.GoldenHour) { SetGlow(1.10f, 0.85f); glowState = "golden x1.1"; }
            else if (glowAllowed && p == SkiViewTimeOfDay.Preset.MorningGlass) { SetGlow(0.55f, 0.50f); glowState = "morning x0.55"; }
        }

        void Grade(Material m, Role role)
        {
            bool flat = !HasTex(m, idBaseMap) && !HasTex(m, idBump);
            if (role != Role.Glass && role != Role.PorchLamp && HasTex(m, idMask))
            {   // MaskMS authored (R = metallic, A = smoothness; G/B ignored): the map carries final values, so only the biome grade + AO apply
                if (role != Role.Deck && role != Role.Piling) Tint(m);
                role = Role.Skip;
            }
            switch (role)
            {
                case Role.Glass:
                    Col(m, HasTex(m, idBaseMap) ? pal.glassMul : pal.glassAbs); F(m, idSmooth, pal.glassSmooth); F(m, idMetal, pal.glassMetal);
                    glowMats.Add(m); glassN++; return;
                case Role.PorchLamp: glowMats.Add(m); lampN++; return;
                case Role.KitBody: Tint(m); F(m, idSmooth, pal.body); F(m, idMetal, 0f); break;
                case Role.Siding: Tint(m); F(m, idSmooth, pal.siding); F(m, idMetal, 0f); break;
                case Role.MetalWall: Tint(m); F(m, idSmooth, 0.30f); F(m, idMetal, 0.50f); break;
                case Role.RoofShingle: Tint(m); F(m, idSmooth, pal.shingle); F(m, idMetal, 0f); break;
                case Role.RoofMetal: F(m, idSmooth, pal.roofSmooth); F(m, idMetal, pal.roofMetal); break;
                case Role.Trim: F(m, idSmooth, pal.trim); F(m, idMetal, 0f); break;
                case Role.Stone: Tint(m); F(m, idSmooth, pal.stone); F(m, idMetal, 0f); break;
                case Role.Deck: Mul(m, pal.deckTint); F(m, idSmooth, 0.16f); F(m, idMetal, 0f); break;
                case Role.Piling: Mul(m, new Color(0.90f, 0.90f, 0.90f)); F(m, idSmooth, 0.12f); F(m, idMetal, 0f); break;
                case Role.MetalTrim: F(m, idSmooth, 0.42f); F(m, idMetal, 0.85f); break;
            }
            if (!maps) return;
            if (m.HasProperty(idOcc) && !HasTex(m, idOcc))
            {
                m.SetTexture(idOcc, aoTex); F(m, idOccStr, role == Role.Stone || role == Role.Piling ? Mathf.Min(1f, pal.ao + 0.15f) : pal.ao); m.EnableKeyword("_OCCLUSIONMAP");
            }
            if (flat && m.HasProperty(idBump) && role != Role.MetalTrim)
            {   // subtle weathering relief baked into the map amplitude, so _BumpScale stays 1.0 (mobile URP ignores _BumpScale)
                m.SetTexture(idBump, nrmTex); F(m, idBumpScale, 1f); m.EnableKeyword("_NORMALMAP");
            }
        }

        /// <summary>Warm tungsten emission on glass + porch lamps. Per-material deterministic hash: some windows dark, the rest at 55-100 %.</summary>
        void SetGlow(float gain, float litFraction)
        {
            foreach (var m in glowMats)
            {
                if (m == null || !m.HasProperty(idEmis)) continue;
                uint h = Fnv(m.name);
                bool lamp = RoleOf(m.name.Replace(" (w2b)", "")) == Role.PorchLamp;
                if (!lamp && (h % 1000) / 1000f >= litFraction) continue;
                float k = gain * pal.glowGain * (lamp ? 1.6f : 0.55f + 0.45f * ((h >> 10) % 1000) / 1000f);
                if (!lamp && !HasTex(m, idEmisMap) && HasTex(m, idBaseMap) && m.HasProperty(idEmisMap)) m.SetTexture(idEmisMap, m.GetTexture(idBaseMap));   // authored lit-window mask wins; else glow follows the interior-depth gradient
                m.SetColor(idEmis, Tungsten * k); m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
        }

        /// <summary>Future hook: a runtime time-of-day change can call this (no per-frame polling).</summary>
        public static void RefreshGlow(SkiViewTimeOfDay.Preset p)
        {
            if (live == null || !live.glowAllowed) return;
            foreach (var m in live.glowMats) if (m != null && m.HasProperty(idEmis)) { m.SetColor(idEmis, Color.black); m.DisableKeyword("_EMISSION"); }
            live.glowState = "off";
            if (p == SkiViewTimeOfDay.Preset.GoldenHour) { live.SetGlow(1.10f, 0.85f); live.glowState = "golden x1.1"; }
            else if (p == SkiViewTimeOfDay.Preset.MorningGlass) { live.SetGlow(0.55f, 0.50f); live.glowState = "morning x0.55"; }
        }

        void Log()
        {
            Debug.Log("[SkiView] wave2-buildings ON lake=" + lake + " biome=" + biome + " renderers=" + renderers + " matsCloned=" + cloned + " inPlace=" + inPlace +
                      " glass=" + glassN + " lamps=" + lampN + " glow=" + glowState + " maps=" + (maps ? "ao+nrm 256px (shared)" : lake == CedarBend ? "off (cedarbend guard)" : "off") +
                      " newRenderers=0 lights=0 shadowCasters=+0 drawsDelta=0 skierSkipped=" + skippedSkier + " (render-only; sim/BoatPath/Kelvin/scoring untouched)");
        }

        // ------------------------------------------------------------------ helpers
        static bool HasTex(Material m, int id) => m.HasProperty(id) && m.GetTexture(id) != null;
        static void F(Material m, int id, float v) { if (v >= 0f && m.HasProperty(id)) m.SetFloat(id, v); }
        void Tint(Material m) => Mul(m, pal.tint);
        static void Mul(Material m, Color k) { if (m.HasProperty(idBaseColor)) { var c = m.GetColor(idBaseColor); m.SetColor(idBaseColor, new Color(c.r * k.r, c.g * k.g, c.b * k.b, c.a)); } }
        static void Col(Material m, Color c) { if (m.HasProperty(idBaseColor)) m.SetColor(idBaseColor, new Color(c.r, c.g, c.b, 1f)); }
        static uint Fnv(string s) { uint h = 2166136261; for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619; } return h; }

        const int N = 256;
        static void EnsureMaps()
        {
            if (aoTex != null && nrmTex != null) return;
            var hgt = new float[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) hgt[y * N + x] = Fbm(x, y);
            var ao = new Color32[N * N]; var nr = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float h = hgt[y * N + x];
                byte o = (byte)Mathf.RoundToInt(255f * Mathf.Lerp(0.74f, 1f, Mathf.SmoothStep(0.25f, 0.75f, h)));   // weathering blotches, 0.74..1
                ao[y * N + x] = new Color32(o, o, o, 255);
                float dx = hgt[y * N + ((x + 1) & (N - 1))] - hgt[y * N + ((x + N - 1) & (N - 1))];
                float dy = hgt[((y + 1) & (N - 1)) * N + x] - hgt[((y + N - 1) & (N - 1)) * N + x];
                var n = new Vector3(-dx * 1.6f, -dy * 1.6f, 1f).normalized;   // low amplitude relief
                byte nx = (byte)Mathf.RoundToInt(255f * (n.x * 0.5f + 0.5f)), ny = (byte)Mathf.RoundToInt(255f * (n.y * 0.5f + 0.5f)), nz = (byte)Mathf.RoundToInt(255f * (n.z * 0.5f + 0.5f));
                nr[y * N + x] = new Color32(nx, ny, nz, 255);   // R=x G=y B=z A=1: decodes identically through UnpackNormalRGB and UnpackNormalmapRGorAG
            }
            aoTex = Make("SkiViewW2B_WeatherAO", ao); nrmTex = Make("SkiViewW2B_WeatherNrm", nr);
        }
        static Texture2D Make(string n, Color32[] px)
        {
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = n, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 2, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(px); t.Apply(true, true); return t;   // non-readable: frees the CPU copy
        }
        static float Fbm(int x, int y) { float v = 0f, a = 0.5f, s = 0f; for (int o = 0, f = 8; o < 4; o++, f *= 2, a *= 0.5f) { v += a * Value(x, y, f, o); s += a; } return v / s; }
        static float Value(int x, int y, int cells, int oct)
        {   // tileable value noise on a cells x cells lattice
            float fx = x * cells / (float)N, fy = y * cells / (float)N; int ix = (int)fx, iy = (int)fy; float tx = fx - ix, ty = fy - iy;
            tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
            float a = H(ix, iy, cells, oct), b = H(ix + 1, iy, cells, oct), c = H(ix, iy + 1, cells, oct), d = H(ix + 1, iy + 1, cells, oct);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }
        static float H(int x, int y, int cells, int oct) { x %= cells; y %= cells; uint h = (uint)(x * 374761393 + y * 668265263 + oct * 2246822519u + 20261211); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; }
    }
}
