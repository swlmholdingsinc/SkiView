using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Wave 2 lakes r1 (Colin, PROPOSAL, Dec 11 2026; Scott "do it all" 7:05 PM CT via Karthik). Brings the 9 regional lakes toward the home-lake bar
    /// with runtime C# only (stock URP Lit, no Shader Graph, no new assets):
    ///  1. Shoreline dressing where the lake has none: judges' tower, starting dock, private docks. Geometry is a runtime port of the lake builder's
    ///     own recipes (SkiViewBuilderGulfKit "tower" and "pier"/"commdock": legs, deck, glazed cab, roof, stair; plank deck, piles, head).
    ///     Positions come from SkiViewWave2LakeTable (generated offline by analysis/lake_audit_place.py; every footprint point clears the boat path
    ///     by >= 45 m, the extended course line by >= 45 m, ramp lip / jump aerial by >= 60 m, existing buildings by >= 14 m).
    ///     Colliders are removed with DestroyImmediate before the first physics step: nothing here can touch SkierSim, BoatPath, Kelvin or scoring.
    ///     One root, StaticBatchingUtility.Combine, 6 shared materials => about 6 batched draws per lake.
    ///  2. Shoreline tree gap fill on the three thin lakes (marrowind, saguaro, tallpine): extra TreeInstances, each a copy of the NEAREST existing
    ///     tree's prototype / scale / colour (biome-correct by construction), positions from the table (>= 45 m path / course clearance).
    ///     Never on cedarbend. Editor play mode works on a terrainData clone so the asset is never dirtied.
    ///  3. One realtime lake reflection probe (rendered once after the time-of-day preset, ViaScripting, 128 px), PC Med/High only.
    ///     Never on cedarbend (no extra reflection-camera tree cost), phones or WebGL.
    /// Cedarbend guard: shadows OFF on its props, 0 trees, 0 probes; LakeWindyLook, reflecttrees=0, bootcamidle, treekeep and treeshadowtrim untouched.
    /// Kill switch: -wave2lakes 0 or SKIVIEW_WAVE2_LAKES=0 => no object, no write (bit-exact pre-Wave-2). Logs are developer-only; no player text.
    /// </summary>
    [DefaultExecutionOrder(10031)]
    public class SkiViewWave2Lakes : MonoBehaviour
    {
        public const string CedarBend = "cedarbend";
        static readonly string[] Regional = { "cedarbend", "gulfwind", "harrowpond", "heronmarsh", "marrowind", "saguaro", "saltwhite", "tallpine", "villaserena" };
        static readonly int SkierLayers = (1 << 29) | (1 << 31);
        public static readonly int ProbeRes = 128;
        static SkiViewWave2Lakes live;
        string lake; Transform root; ReflectionProbe probe; bool probeWanted;
        TerrainData origTd; Terrain treeTerrain;
#if UNITY_EDITOR
        TerrainData cloneTd;
#endif
        TreeInstance[] origTrees; int treesAdded;
        readonly List<Material> mats = new List<Material>();

        public static bool Enabled
        {
            get
            {
                string a = SkiViewArgs.Get("wave2lakes") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_WAVE2_LAKES");
                return a == null || !(a == "0" || a == "off" || a == "false" || a == "no");
            }
        }
        public static string LakeOf(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName) || !sceneName.StartsWith("SkiViewLake")) return null;
            int u = sceneName.LastIndexOf('_');
            return u > 0 ? sceneName.Substring(u + 1).ToLowerInvariant() : "skiview";
        }
        public static bool IsRegional(string id) { foreach (var r in Regional) if (r == id) return true; return false; }
        public static bool ProbeAllowed(string id, bool mobile, bool webgl, SkiViewQuality.Preset q) => id != CedarBend && !mobile && !webgl && q != SkiViewQuality.Preset.Low;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { live = null; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init() { SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene; OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
        static void OnScene(Scene s, LoadSceneMode m)
        {
            string id = LakeOf(s.name); if (id == null || !IsRegional(id)) return;
            if (!Enabled) { Debug.Log("[SkiView] wave2-lakes OFF (kill switch -wave2lakes 0 / SKIVIEW_WAVE2_LAKES=0) lake=" + id); return; }
            if (live != null) return;
            var go = new GameObject("SkiViewWave2Lakes") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, s);
            var c = go.AddComponent<SkiViewWave2Lakes>(); c.lake = id; live = c;
            c.Build();
        }

        void Build()
        {
            bool cb = lake == CedarBend;
            int nTower = 0, nStart = 0, nDock = 0;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            float[] t;
            if (lit != null && SkiViewWave2LakeTable.Props.TryGetValue(lake, out t) && t.Length >= 5)
            {
                root = new GameObject("Wave2Shore").transform;
                SceneManager.MoveGameObjectToScene(root.gameObject, gameObject.scene);
                var steel = Mat(lit, "W2_TowerSteel", new Color(0.55f, 0.57f, 0.58f), 0.4f, 0.5f);
                var panel = Mat(lit, "W2_TowerPanel", new Color(0.93f, 0.93f, 0.91f), 0.35f, 0f);
                var roof = Mat(lit, "W2_TowerRoof", new Color(0.30f, 0.31f, 0.33f), 0.3f, 0.2f);
                var glass = Mat(lit, "W2_Glass", new Color(0.16f, 0.20f, 0.23f), 0.92f, 0f);
                var deck = Mat(lit, "W2_DockDeck", WoodFor(lake), 0.18f, 0f);
                var pile = Mat(lit, "W2_DockPile", new Color(0.24f, 0.21f, 0.18f), 0.12f, 0f);
                for (int i = 0; i + 4 < t.Length; i += 5)
                {
                    int kind = (int)t[i]; var p = new Vector3(t[i + 1], 0f, t[i + 2]); float yaw = t[i + 3], len = t[i + 4];
                    var go = new GameObject(kind == 0 ? "W2_JudgesTower" : kind == 1 ? "W2_StartDock" : "W2_Dock").transform;
                    go.SetParent(root, false);
                    if (kind == 0) { p.y = GroundY(p); nTower++; }
                    else if (kind == 1) nStart++; else nDock++;
                    go.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
                    if (kind == 0) Tower(go, steel, panel, roof, glass, deck);
                    else Pier(go, len, kind == 1, deck, pile, steel);
                }
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.shadowCastingMode = cb ? ShadowCastingMode.Off : ShadowCastingMode.On;   // cedarbend perf guard: zero extra shadow casters
                    r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
                    r.lightProbeUsage = LightProbeUsage.BlendProbes;
                }
                StaticBatchingUtility.Combine(root.gameObject);
            }
            if (!cb) GapFillTrees();
            probeWanted = ProbeAllowed(lake, Application.isMobilePlatform, Application.platform == RuntimePlatform.WebGLPlayer, SkiViewQuality.Current);
            if (probeWanted) MakeProbe();
            int draws = mats.Count;   // static batch: one draw per shared material (lit pass), shadow pass same count when casting
            Debug.Log("[SkiView] wave2-lakes ON lake=" + lake + " tower=" + nTower + " startdock=" + nStart + " docks=" + nDock + " trees=+" + treesAdded +
                      " probe=" + (probeWanted ? "1 (realtime once, " + ProbeRes + "px)" : "0") + " shadows=" + (cb ? "off (cedarbend guard)" : "on") +
                      " drawsEst=" + draws + " colliders=0 quality=" + SkiViewQuality.Current + " (render-only; sim/BoatPath/Kelvin/scoring untouched)" + (lit == null ? " WARN URP Lit not found: props skipped" : ""));
        }

        static Color WoodFor(string id)
        {
            if (id == "saguaro") return new Color(0.62f, 0.52f, 0.40f);                                   // sun-bleached desert timber
            if (id == "gulfwind" || id == "saltwhite" || id == "marrowind" || id == "villaserena") return new Color(0.70f, 0.66f, 0.58f);   // grey composite / weathered gulf deck
            return new Color(0.45f, 0.35f, 0.26f);                                                       // PNW stained cedar
        }
        Material Mat(Shader lit, string n, Color c, float smooth, float metal)
        {
            var m = new Material(lit) { name = n, hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            mats.Add(m); return m;
        }
        static float GroundY(Vector3 p)
        {
            foreach (var tr in Terrain.activeTerrains)
            {
                if (tr == null || tr.terrainData == null) continue;
                var o = tr.GetPosition(); var s = tr.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return Mathf.Max(0.2f, tr.SampleHeight(p) + o.y);
            }
            return 0.5f;
        }
        static Transform Prim(PrimitiveType pt, string n, Transform parent, Vector3 lp, Vector3 size, Material m, Vector3? euler = null)
        {
            var go = GameObject.CreatePrimitive(pt); go.name = n;
            var col = go.GetComponent<Collider>(); if (col != null) Object.DestroyImmediate(col);   // never a physics object
            go.transform.SetParent(parent, false); go.transform.localPosition = lp; go.transform.localScale = size;
            if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go.transform;
        }
        static Transform Box(string n, Transform p, Vector3 lp, Vector3 size, Material m, Vector3? e = null) => Prim(PrimitiveType.Cube, n, p, lp, size, m, e);

        /// <summary>Runtime port of the builder's two-storey judges' tower (GulfKit "tower", w = d = 3.6 m, deck at 3.2 m).</summary>
        static void Tower(Transform go, Material steel, Material panel, Material roofM, Material glass, Material deckM)
        {
            float w = 3.6f, d = 3.6f, deck = 3.2f;
            foreach (float sx in new[] { -1f, 1f }) foreach (float sz in new[] { -1f, 1f }) Box("Leg", go, new Vector3(sx * (w / 2 - 0.1f), deck / 2, sz * (d / 2 - 0.1f)), new Vector3(0.22f, deck, 0.22f), steel);
            Box("Brace", go, new Vector3(0, deck / 2, -d / 2 + 0.1f), new Vector3(0.08f, 0.08f, Mathf.Sqrt(w * w + deck * deck)), steel, new Vector3(0, 90, Mathf.Atan2(deck, w) * Mathf.Rad2Deg));
            Box("Deck", go, new Vector3(0, deck, 0.6f), new Vector3(w + 0.6f, 0.25f, d + 1.8f), panel);
            Box("CabLower", go, new Vector3(0, deck + 0.6f, 0), new Vector3(w, 1.0f, d), panel);
            Box("CabGlass", go, new Vector3(0, deck + 1.8f, 0), new Vector3(w - 0.1f, 1.4f, d - 0.1f), glass);
            foreach (float sx in new[] { -1f, 1f }) foreach (float sz in new[] { -1f, 1f }) Box("Mullion", go, new Vector3(sx * w / 2, deck + 1.8f, sz * d / 2), new Vector3(0.12f, 1.4f, 0.12f), panel);
            Box("CabHeader", go, new Vector3(0, deck + 2.65f, 0), new Vector3(w, 0.3f, d), panel);
            Box("Roof", go, new Vector3(0, deck + 2.9f, 0), new Vector3(w + 1.0f, 0.2f, d + 1.0f), roofM);
            for (int i = 0; i < 5; i++) Box("RailPost", go, new Vector3(-w / 2 - 0.2f + i * (w + 0.4f) / 4, deck + 0.55f, d / 2 + 1.45f), new Vector3(0.06f, 1.0f, 0.06f), steel);
            Box("Rail", go, new Vector3(0, deck + 1.05f, d / 2 + 1.45f), new Vector3(w + 0.5f, 0.06f, 0.06f), steel);
            float sl = deck / Mathf.Sin(40f * Mathf.Deg2Rad);
            Box("Stair", go, new Vector3(w / 2 + 0.7f, deck / 2, -0.4f), new Vector3(1.0f, 0.12f, sl), deckM, new Vector3(-40f, 0, 0));
            Box("StairRail", go, new Vector3(w / 2 + 1.2f, deck / 2 + 0.9f, -0.4f), new Vector3(0.05f, 0.05f, sl), steel, new Vector3(-40f, 0, 0));
        }
        /// <summary>Runtime port of the builder's pier / commdock (deck 0.45 m above water, piles every 2.4 m, wider head). The starting dock gets the
        /// community-dock head (7 x 3.2 m) and a skier start step; private docks the 4.6 x 2.4 m head.</summary>
        static void Pier(Transform go, float L, bool start, Material deckM, Material pileM, Material steel)
        {
            float Wd = start ? 2.4f : 1.8f, yd = 0.45f, th = start ? 7f : 4.6f, tdp = start ? 3.2f : 2.4f;
            Box("Deck", go, new Vector3(0, yd, (L - 2f) / 2), new Vector3(Wd, 0.14f, L + 2f), deckM);
            Box("Head", go, new Vector3(0, yd, L + tdp / 2 - 0.2f), new Vector3(th, 0.14f, tdp), deckM);
            for (float z = 0f; z <= L; z += 2.4f) foreach (float sx in new[] { -1f, 1f }) Prim(PrimitiveType.Cylinder, "Pile", go, new Vector3(sx * (Wd / 2 - 0.1f), -0.25f, z), new Vector3(0.2f, 0.85f, 0.2f), pileM);
            foreach (float sx in new[] { -1f, 1f }) foreach (float sz in new[] { 0f, 1f }) Prim(PrimitiveType.Cylinder, "PileH", go, new Vector3(sx * (th / 2 - 0.1f), -0.25f, L - 0.2f + sz * tdp), new Vector3(0.2f, 0.95f, 0.2f), pileM);
            if (start)
            {
                Box("SkierStep", go, new Vector3(0, yd - 0.22f, L + tdp + 0.35f), new Vector3(2.4f, 0.10f, 0.7f), deckM);
                for (int i = 0; i < 3; i++) Box("LadderRung", go, new Vector3(-th / 2 - 0.05f, yd - 0.3f * i, L + 0.3f), new Vector3(0.05f, 0.04f, 0.5f), steel);
                Box("Cleat", go, new Vector3(th / 2 - 0.3f, yd + 0.12f, L + tdp - 0.5f), new Vector3(0.12f, 0.1f, 0.4f), steel);
            }
        }

        void GapFillTrees()
        {
            int[] xz; if (!SkiViewWave2LakeTable.Trees.TryGetValue(lake, out xz) || xz.Length < 2) return;
            Terrain tr = null; foreach (var a in Terrain.activeTerrains) if (a != null && a.terrainData != null && a.terrainData.treeInstanceCount > 0) { tr = a; break; }
            if (tr == null) return;
            origTd = tr.terrainData; treeTerrain = tr;
#if UNITY_EDITOR
            cloneTd = Object.Instantiate(origTd); cloneTd.hideFlags = HideFlags.DontSave; tr.terrainData = cloneTd;   // never dirty the asset in play mode
            var tc = tr.GetComponent<TerrainCollider>(); if (tc != null) tc.terrainData = cloneTd;
#endif
            var td = tr.terrainData; var src = td.treeInstances; origTrees = src;
            Vector3 o = tr.GetPosition(), s = td.size;
            // 16 m grid of existing trees for nearest-prototype lookup (O(n) build, once at load)
            const float G = 16f; var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < src.Length; i++)
            {
                long k = Key(Mathf.FloorToInt((o.x + src[i].position.x * s.x) / G), Mathf.FloorToInt((o.z + src[i].position.z * s.z) / G));
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(); l.Add(i);
            }
            var add = new List<TreeInstance>(src.Length + xz.Length / 2); add.AddRange(src);
            for (int n = 0; n + 1 < xz.Length; n += 2)
            {
                float x = xz[n] * 0.1f, z = xz[n + 1] * 0.1f; int best = -1; float bd = float.MaxValue;
                int gx = Mathf.FloorToInt(x / G), gz = Mathf.FloorToInt(z / G);
                for (int r = 0; r <= 8 && best < 0; r++)
                    for (int dx = -r; dx <= r; dx++) for (int dz = -r; dz <= r; dz++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dz) != r) continue;
                        if (!grid.TryGetValue(Key(gx + dx, gz + dz), out var l)) continue;
                        foreach (int i in l) { float ex = o.x + src[i].position.x * s.x - x, ez = o.z + src[i].position.z * s.z - z, d2 = ex * ex + ez * ez; if (d2 < bd) { bd = d2; best = i; } }
                    }
                if (best < 0) continue;
                var ti = src[best];
                float h01 = Mathf.InverseLerp(0f, s.y, td.GetInterpolatedHeight((x - o.x) / s.x, (z - o.z) / s.z));
                ti.position = new Vector3((x - o.x) / s.x, h01, (z - o.z) / s.z);
                float j = 0.88f + 0.24f * Frac(n * 0.6180339f); ti.widthScale *= j; ti.heightScale *= j; ti.rotation = Frac(n * 0.414f) * 6.2831853f;
                add.Add(ti); treesAdded++;
            }
            td.treeInstances = add.ToArray(); tr.Flush();
        }
        static long Key(int a, int b) => ((long)a << 32) ^ (uint)b;
        static float Frac(float v) => v - Mathf.Floor(v);

        void MakeProbe()
        {
            var bp = Object.FindFirstObjectByType<BoatPath>();
            Bounds b = new Bounds(Vector3.zero, new Vector3(400f, 60f, 700f));
            if (bp != null && bp.xs != null && bp.zs != null && bp.xs.Length > 0)
            {
                b = new Bounds(new Vector3(bp.xs[0], 10f, bp.zs[0]), Vector3.zero);
                for (int i = 0; i < bp.xs.Length && i < bp.zs.Length; i++) b.Encapsulate(new Vector3(bp.xs[i], 10f, bp.zs[i]));
                b.Expand(new Vector3(160f, 60f, 160f));
            }
            var go = new GameObject("W2_LakeProbe"); SceneManager.MoveGameObjectToScene(go, gameObject.scene); go.transform.position = new Vector3(b.center.x, 3f, b.center.z);
            probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting; probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution = ProbeRes; probe.hdr = true; probe.boxProjection = false; probe.size = b.size; probe.center = new Vector3(0f, b.center.y - 3f, 0f);
            probe.clearFlags = ReflectionProbeClearFlags.Skybox; probe.importance = 0; probe.intensity = 1f; probe.farClipPlane = 2500f;
            probe.cullingMask = ~(SkierLayers | (1 << 4));   // no skier, no water self-reflection
            StartCoroutine(RenderProbeLate());
        }
        IEnumerator RenderProbeLate() { for (int i = 0; i < 4; i++) yield return null; RefreshProbe(); }   // after weather (10007), windy (10030) and time of day (frame 2)
        /// <summary>Called by SkiViewTimeOfDay after a preset write so the probe sees the new sky.</summary>
        public static void RefreshProbe() { if (live != null && live.probe != null) live.probe.RenderProbe(); }

        void OnDestroy()
        {
            if (live == this) live = null;
            if (treeTerrain != null)
            {
#if UNITY_EDITOR
                if (origTd != null) { treeTerrain.terrainData = origTd; var tc = treeTerrain.GetComponent<TerrainCollider>(); if (tc != null) tc.terrainData = origTd; }
                if (cloneTd != null) Destroy(cloneTd);
#else
                if (origTrees != null && treeTerrain.terrainData != null) treeTerrain.terrainData.treeInstances = origTrees;
#endif
            }
            foreach (var m in mats) if (m != null) Destroy(m);
            mats.Clear();
        }
    }
}
