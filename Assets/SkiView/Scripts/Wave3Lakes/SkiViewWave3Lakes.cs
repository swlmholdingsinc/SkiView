using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Wave 3 living lakes r1 (Colin, PROPOSAL, Dec 11 2026; Scott via Karthik 9:25 PM CT). W3-05 windsocks / course flags / pennant strings
    /// and W3-12 buoyant water motion, moored boats, soaring birds and sky polish on all 10 lakes. RENDER-ONLY.
    /// OFF BY DEFAULT: nothing happens unless -wave3lakes 1 or SKIVIEW_WAVE3_LAKES=1 (arg wins over env). Off = one log line, no subscription,
    /// no object, no global, no material write (bit-exact control).
    /// Sub-switches (comma list, any order): flags= buoys= boats= birds= sky=  e.g. -wave3lakes 1,birds=0  or  -wave3lakes sky=0
    /// (a spec with only sub-switches turns the master on; a bare 0/off anywhere turns it off).
    ///  - flags: GPU cloth (SkiView/W3WindCloth). One combined cloth mesh + one combined pole mesh per lake (2 draws). Mounted on judges' towers,
    ///    start docks, tents / arches / boathouses / piers found by name, else on generated shore sites (SkiViewWave3LakeTable). Every mount is
    ///    re-checked here against the shipped boat-path polyline, the extended course line and the ramp / aerial keep-out.
    ///    Wind = own global _SVW3Wind (dir from the lake's _SVWind, strength from its sway, x preset: Morning Glass calm, Golden Hour breezy;
    ///    Cedarbend windy => strongest). _SVWind itself (VegWind trees) is only READ. Gusts are evaluated on the GPU: zero per-frame CPU.
    ///  - buoys: visual-only bob + boat-pass ripple on the _vis course balls, JB_* jump balls and trick entry balls (the Game's own visual copies;
    ///    scoring uses its marker transforms / analytic gates, never these). Gloss unified to the slalom orange 0.72 (Raymond v1.0 #2); trick balls
    ///    get the shared BuoyTournamentOrange material (Raymond #4). Moves Y only; respects the Game's own wash-bob writes.
    ///  - boats: up to 3 moored boats (LOD2 mesh of the lake's ski boat, shared materials, no shadows) on kit *_boat_slip markers, bobbing + pass rock.
    ///  - birds: one mesh per lake, all flight on the GPU (SkiView/W3Bird), biome species colours/sizes, >= 120 m from the path. 1 draw.
    ///  - sky: skybox tint / atmosphere for the active preset, a low Morning Glass water mist sheet and a horizon band (SkiView/W3Atmos). 2 draws.
    /// Zero Light components, zero shadow casters (every renderer created here has shadows off), zero colliders, never touches SkierSim, the
    /// boat path object, wake physics, scoring or the spray quality scale. Developer logs only; nothing player-visible.
    /// </summary>
    [DefaultExecutionOrder(10040)]
    public class SkiViewWave3Lakes : MonoBehaviour
    {
        public struct Cfg { public bool master, flags, buoys, boats, birds, sky; public string src; }

        public static Cfg Parse(string env, string arg)
        {
            var c = new Cfg { master = false, flags = true, buoys = true, boats = true, birds = true, sky = true, src = "default" };
            Apply(ref c, env, "env SKIVIEW_WAVE3_LAKES"); Apply(ref c, arg, "arg -wave3lakes");
            return c;
        }
        static void Apply(ref Cfg c, string spec, string src)
        {
            if (spec == null) return;
            spec = spec.Trim().ToLowerInvariant(); if (spec.Length == 0) return;
            c.src = src; bool bare = false;
            foreach (var raw in spec.Split(','))
            {
                string kv = raw.Trim(); if (kv.Length == 0) continue;
                int e = kv.IndexOf('=');
                string k = e < 0 ? "on" : kv.Substring(0, e).Trim(), v = e < 0 ? kv : kv.Substring(e + 1).Trim();
                bool on = !(v == "0" || v == "off" || v == "false" || v == "no");
                switch (k)
                {
                    case "on": case "all": case "master": c.master = on; bare = true; break;
                    case "flags": case "flag": case "wind": c.flags = on; break;
                    case "buoys": case "buoy": c.buoys = on; break;
                    case "boats": case "boat": c.boats = on; break;
                    case "birds": case "bird": c.birds = on; break;
                    case "sky": case "atmo": c.sky = on; break;
                }
            }
            if (!bare) c.master = true;
        }

        static Cfg cfg; static bool logged; static SkiViewWave3Lakes live;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { logged = false; live = null; cfg = default(Cfg); }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            cfg = Parse(System.Environment.GetEnvironmentVariable("SKIVIEW_WAVE3_LAKES"), SkiViewArgs.Get("wave3lakes"));
            if (!logged)
            {
                logged = true;
                Debug.Log(cfg.master
                    ? "[SkiView] wave3-lakes ON src=" + cfg.src + " flags=" + B(cfg.flags) + " buoys=" + B(cfg.buoys) + " boats=" + B(cfg.boats) + " birds=" + B(cfg.birds) + " sky=" + B(cfg.sky) + " tier=" + SkiViewQuality.Current + " (render-only)"
                    : "[SkiView] wave3-lakes OFF (default; enable with -wave3lakes 1 / SKIVIEW_WAVE3_LAKES=1) src=" + cfg.src + " (no writes; bit-exact)");
            }
            if (!cfg.master) return;
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }
        static string B(bool b) => b ? "1" : "0";
        static void OnScene(Scene s, LoadSceneMode m)
        {
            string id = SkiViewWave2Lakes.LakeOf(s.name); if (id == null || live != null) return;
            var go = new GameObject("SkiViewWave3Lakes") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, s);
            var c = go.AddComponent<SkiViewWave3Lakes>(); c.lake = id; live = c;
        }

        // ---------------- per-lake look tables ----------------
        public const string CedarBend = "cedarbend";
        static readonly int ID_W3Wind = Shader.PropertyToID("_SVW3Wind");
        static readonly int ID_W3Anim = Shader.PropertyToID("_SVW3Anim");
        static readonly int ID_SVWind = Shader.PropertyToID("_SVWind");
        public const float BuoyGloss = 0.72f;   // Raymond v1.0 #2: one semi-gloss value for every course ball = slalom orange
        /// <summary>Wind multiplier per preset: Morning Glass is the calmest, Golden Hour a light evening breeze, lake default as authored.</summary>
        public static float PresetWind(SkiViewTimeOfDay.Preset p) => p == SkiViewTimeOfDay.Preset.MorningGlass ? 0.35f : p == SkiViewTimeOfDay.Preset.GoldenHour ? 0.8f : 1f;
        /// <summary>_SVWind.z is the VegWind sway (0.3 authored, 0.75 Cedarbend windy): 0.75 => full cloth strength.</summary>
        public static Vector4 WindFor(Vector4 svWind, SkiViewTimeOfDay.Preset p, string lake)
        {
            Vector2 d = new Vector2(svWind.x, svWind.y); d = d.sqrMagnitude > 1e-6f ? d.normalized : new Vector2(0.8f, 0.6f);
            float sway = svWind.z > 0f ? svWind.z : 0.3f;
            float s = Mathf.Clamp01(Mathf.Clamp01(sway / 0.75f) * PresetWind(p));
            if (lake == CedarBend) s = Mathf.Max(s, p == SkiViewTimeOfDay.Preset.MorningGlass ? 0.45f : 0.9f);   // strongest lake in every preset
            float gust = lake == CedarBend ? 0.5f : 0.35f;
            return new Vector4(d.x, d.y, s, gust);
        }
        /// <summary>Biome bird: upper colour, pale colour, wingspan (m), body length (m). Species are a look reference only (silhouette at 120 m+).</summary>
        public struct BirdLook { public Color upper, pale; public float span, len; public string species; }
        public static BirdLook BirdFor(string lake)
        {
            switch (lake)
            {
                case "heronmarsh": return new BirdLook { species = "great blue heron", upper = new Color(0.36f, 0.40f, 0.46f), pale = new Color(0.62f, 0.64f, 0.66f), span = 1.8f, len = 1.0f };
                case "gulfwind": case "saltwhite": return new BirdLook { species = "brown pelican / laughing gull", upper = new Color(0.30f, 0.28f, 0.26f), pale = new Color(0.82f, 0.81f, 0.78f), span = 2.0f, len = 1.1f };
                case "marrowind": case "villaserena": return new BirdLook { species = "yellow-legged gull", upper = new Color(0.62f, 0.64f, 0.66f), pale = new Color(0.94f, 0.94f, 0.92f), span = 1.4f, len = 0.6f };
                case "saguaro": return new BirdLook { species = "red-tailed hawk / turkey vulture", upper = new Color(0.17f, 0.13f, 0.11f), pale = new Color(0.52f, 0.40f, 0.30f), span = 1.8f, len = 0.7f };
                case "cedarbend": case "harrowpond": case "tallpine": return new BirdLook { species = "osprey / bald eagle", upper = new Color(0.20f, 0.16f, 0.13f), pale = new Color(0.86f, 0.85f, 0.82f), span = 1.9f, len = 0.65f };
                default: return new BirdLook { species = "osprey", upper = new Color(0.22f, 0.18f, 0.15f), pale = new Color(0.88f, 0.87f, 0.84f), span = 1.6f, len = 0.6f };
            }
        }
        public static int BirdCount(string lake, SkiViewQuality.Preset q, int table)
        {
            int n = q == SkiViewQuality.Preset.High ? table : q == SkiViewQuality.Preset.Med ? 4 : 2;
            if (lake == CedarBend) n = q == SkiViewQuality.Preset.High ? 3 : q == SkiViewQuality.Preset.Med ? 2 : 1;
            return Mathf.Min(n, table);
        }
        public static int BoatCap(string lake, SkiViewQuality.Preset q) => lake == CedarBend || q == SkiViewQuality.Preset.Low ? 0 : q == SkiViewQuality.Preset.Med ? 2 : 3;
        public const int MaxSocks = 3, MaxFlags = 4, MaxStrings = 2;

        // ---------------- clearance guards (shipped table) ----------------
        /// <summary>Metres from (x,z) to the boat-path polyline, the extended course line and the nearest ramp / aerial keep-out point.</summary>
        public static void Clearance(string lake, float x, float z, out float path, out float course, out float keep)
        {
            path = 9999f; course = 9999f; keep = 9999f;
            int[] p; if (SkiViewWave3LakeTable.Path.TryGetValue(lake, out p))
                for (int i = 0; i + 3 < p.Length; i += 2) path = Mathf.Min(path, Seg(x, z, p[i] * 0.1f, p[i + 1] * 0.1f, p[i + 2] * 0.1f, p[i + 3] * 0.1f));
            float[] c; if (SkiViewWave3LakeTable.Course.TryGetValue(lake, out c) && c.Length == 4) course = Seg(x, z, c[0], c[1], c[2], c[3]);
            float[] k; if (SkiViewWave3LakeTable.KeepOut.TryGetValue(lake, out k)) for (int i = 0; i + 1 < k.Length; i += 2) keep = Mathf.Min(keep, Mathf.Sqrt((x - k[i]) * (x - k[i]) + (z - k[i + 1]) * (z - k[i + 1])));
        }
        static float Seg(float px, float pz, float ax, float az, float bx, float bz)
        {
            float vx = bx - ax, vz = bz - az, L = vx * vx + vz * vz;
            float t = L <= 0f ? 0f : Mathf.Clamp01(((px - ax) * vx + (pz - az) * vz) / L);
            float dx = px - ax - t * vx, dz = pz - az - t * vz; return Mathf.Sqrt(dx * dx + dz * dz);
        }
        /// <summary>Structure-mounted (tower roof / dock / tent): the structure already stands there; still >= 20 m from path and course, >= 60 m ramp.
        /// Free-standing shore mounts: >= 45 m path and course, >= 60 m ramp (Wave 2 rule).</summary>
        public static bool Legal(string lake, Vector3 p, bool mounted)
        {
            float a, b, k; Clearance(lake, p.x, p.z, out a, out b, out k);
            return mounted ? a >= 20f && b >= 20f && k >= 60f : a >= 45f && b >= 45f && k >= 60f;
        }

        // ---------------- instance ----------------
        string lake; int frames; bool built; SkiViewQuality.Preset tier; SkiViewTimeOfDay.Preset preset;
        Transform root;
        readonly List<Object> owned = new List<Object>();
        int nSock, nFlag, nString, nBirds, nBoats, nBuoys, nMist, nBand; string skyNote = "off";
        Material skyMat, skyOwn, skySrc; readonly List<(string p, Vector4 v)> skySaved = new List<(string, Vector4)>();

        class Floater { public Transform t; public float baseY, lastY, phase, imp, impT, amb, impAmp, roll; public Quaternion baseRot; public bool boat; }
        readonly List<Floater> floaters = new List<Floater>();
        readonly List<Transform> scratch = new List<Transform>();
        readonly Dictionary<Material, Material> glossClones = new Dictionary<Material, Material>();
        readonly List<(Renderer r, Material m)> matSaved = new List<(Renderer, Material)>();
        Material sharedOrange; Transform boatVis; Vector3 boatPrev; bool boatPrevOk;

        void LateUpdate()
        {
            frames++;
            if (frames == 3 && !built) { built = true; Build(); }
            if (!built) return;
            if (cfg.buoys && frames % 60 == 3) ScanBuoys();
            if (floaters.Count > 0) TickFloat(Time.deltaTime);
            else if (frames > 600 || !(cfg.buoys || cfg.boats)) enabled = false;   // nothing to float: stop the per-frame hook
        }

        void Build()
        {
            tier = SkiViewQuality.Current; preset = SkiViewTimeOfDay.Current;
            root = new GameObject("Wave3Lake").transform; SceneManager.MoveGameObjectToScene(root.gameObject, gameObject.scene); owned.Add(root.gameObject);
            PushWind(); SkiViewQuality.Changed -= PushWind; SkiViewQuality.Changed += PushWind;
            if (cfg.flags) BuildFlags();
            if (cfg.birds) BuildBirds();
            if (cfg.boats) BuildBoats();
            if (cfg.buoys) ScanBuoys();
            if (cfg.sky) BuildSky();
            Vector4 w = Shader.GetGlobalVector(ID_W3Wind);
            Debug.Log("[SkiView] wave3-lakes APPLY lake=" + lake + " preset=" + preset + " tier=" + tier + " wind=" + F(w.z) + " gust=" + F(w.w) + " anim=" + F(Shader.GetGlobalFloat(ID_W3Anim)) +
                      " socks=" + nSock + " flags=" + nFlag + " strings=" + nString + " birds=" + nBirds + " (" + BirdFor(lake).species + ") boats=" + nBoats + " buoys=" + nBuoys +
                      " sky=" + skyNote + " mist=" + nMist + " band=" + nBand + " lights=0 shadowCasters=0 (render-only; sim/path/wake/scoring untouched)");
        }

        void PushWind()
        {
            var q = SkiViewQuality.Current;
            Shader.SetGlobalVector(ID_W3Wind, WindFor(Shader.GetGlobalVector(ID_SVWind), SkiViewTimeOfDay.Current, lake));
            Shader.SetGlobalFloat(ID_W3Anim, q == SkiViewQuality.Preset.Low ? 0f : 1f);   // Phone-L / Low: static wind-aligned pose
        }

        static Material LoadMat(string res, string shader)
        {
            var m = Resources.Load<Material>("SkiViewW3/" + res);
            if (m != null) return new Material(m) { hideFlags = HideFlags.DontSave };
            var s = Shader.Find(shader); return s != null ? new Material(s) { hideFlags = HideFlags.DontSave } : null;
        }
        MeshRenderer MakeRenderer(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion; r.allowOcclusionWhenDynamic = false;
            owned.Add(mesh); return r;
        }

        // ---------------- W3-05 flags ----------------
        readonly List<Vector3> cv = new List<Vector3>(), cn = new List<Vector3>(); readonly List<Color> cc = new List<Color>(); readonly List<Vector4> ca = new List<Vector4>(); readonly List<int> ci = new List<int>();
        readonly List<Vector3> pv = new List<Vector3>(), pn = new List<Vector3>(); readonly List<int> pi = new List<int>();

        void BuildFlags()
        {
            var clothMat = LoadMat("W3_WindCloth", "SkiView/W3WindCloth");
            var poleMat = LoadMat("W3_Pole", "Universal Render Pipeline/Lit");
            if (clothMat == null || poleMat == null) { Debug.Log("[SkiView] wave3-lakes flags skipped: material missing"); return; }
            owned.Add(clothMat); owned.Add(poleMat);
            var sc = gameObject.scene; var roots = sc.GetRootGameObjects();
            foreach (var g in roots) foreach (var t in g.GetComponentsInChildren<Transform>(true))
            {
                if (!t.gameObject.activeInHierarchy) continue;
                string n = t.name;
                bool tower = n == "tour_judges_tower" || n == "W2_JudgesTower";
                bool sdock = n == "tour_start_dock" || n == "StartDock" || n == "W2_StartDock";
                bool tent = n == "tour_tent" || n == "tour_arch" || n == "tour_boathouse" || n == "Bldg_pier";
                if (!tower && !sdock && !tent) continue;
                Bounds b; if (!BoundsOf(t, out b)) continue;
                if (tower && nSock < MaxSocks)
                {
                    var top = new Vector3(b.center.x + 0.3f * b.extents.x, b.max.y, b.center.z + 0.3f * b.extents.z);
                    if (Legal(lake, top, true)) { Windsock(top, 2.4f); nSock++; }
                }
                else if (sdock && nSock < MaxSocks)
                {
                    Vector3 best = b.center; float bd = -1f;
                    for (int i = 0; i < 4; i++)
                    {
                        var p = new Vector3(i < 2 ? b.min.x + 0.8f : b.max.x - 0.8f, b.max.y, (i & 1) == 0 ? b.min.z + 0.8f : b.max.z - 0.8f);
                        float a, c, k; Clearance(lake, p.x, p.z, out a, out c, out k); if (a > bd) { bd = a; best = p; }   // landward end, away from the boat lane
                    }
                    if (Legal(lake, best, true)) { Windsock(best, 3.0f); nSock++; }
                }
                else if (tent && nFlag < MaxFlags)
                {
                    var p = new Vector3(b.max.x + 1.2f, b.min.y, b.max.z + 1.2f);
                    if (Legal(lake, p, true)) { Flag(p, 5.5f); nFlag++; }
                }
            }
            float[] s; if (SkiViewWave3LakeTable.Sites.TryGetValue(lake, out s))
                for (int i = 0; i + 4 < s.Length; i += 5)
                {
                    int kind = (int)s[i]; var p = Ground(s[i + 1], s[i + 2]); if (p.y < 0.3f || !Legal(lake, p, false)) continue;
                    if (kind == 0 && nSock < MaxSocks) { Windsock(p + Vector3.up * 0f, 0f); nSock++; }
                    else if (kind == 1 && nFlag < MaxFlags) { Flag(p, 5.5f); nFlag++; }
                    else if (kind == 2 && nString < MaxStrings)
                    {
                        var q = Ground(s[i + 3], s[i + 4]); if (q.y < 0.3f || !Legal(lake, q, false)) continue;
                        PennantString(p, q); nString++;
                    }
                }
            if (cv.Count > 0)
            {
                var m = new Mesh { name = "W3_Cloth", indexFormat = cv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(cv); m.SetNormals(cn); m.SetColors(cc); m.SetUVs(1, ca); m.SetTriangles(ci, 0); m.RecalculateBounds();
                var bb = m.bounds; bb.Expand(8f); m.bounds = bb;   // GPU motion stays inside
                MakeRenderer("W3_Cloth", m, clothMat);
            }
            if (pv.Count > 0)
            {
                var m = new Mesh { name = "W3_Poles" }; m.SetVertices(pv); m.SetNormals(pn); m.SetTriangles(pi, 0); m.RecalculateBounds();
                MakeRenderer("W3_Poles", m, poleMat);
            }
        }
        static bool BoundsOf(Transform t, out Bounds b)
        {
            b = default(Bounds); bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>(false)) { if (r is ParticleSystemRenderer) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            return any && b.size.y < 40f && b.size.x < 120f && b.size.z < 120f;
        }
        static Vector3 Ground(float x, float z)
        {
            var tr = Terrain.activeTerrain; float y = 0f;
            if (tr != null) y = tr.SampleHeight(new Vector3(x, 0f, z)) + tr.transform.position.y;
            return new Vector3(x, y, z);
        }
        void Pole(Vector3 a, float h, float r)
        {
            int b = pv.Count; const int N = 6;
            for (int i = 0; i <= N; i++)
            {
                float u = i * Mathf.PI * 2f / N; var d = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u));
                pv.Add(a + d * r); pn.Add(d); pv.Add(a + d * r * 0.8f + Vector3.up * h); pn.Add(d);
            }
            for (int i = 0; i < N; i++) { int k = b + i * 2; pi.Add(k); pi.Add(k + 1); pi.Add(k + 2); pi.Add(k + 2); pi.Add(k + 1); pi.Add(k + 3); }
        }
        /// <summary>Galvanised mast + orange/white striped sock (5 bands), built along +X from the anchor; the shader yaws it into the wind.</summary>
        void Windsock(Vector3 foot, float mastH)
        {
            if (mastH <= 0f) mastH = 5.0f;
            Pole(foot, mastH, 0.04f);
            var anchor = foot + Vector3.up * (mastH - 0.15f);
            const int R = 10, L = 10; const float len = 2.4f, r0 = 0.30f, r1 = 0.12f;
            int b = cv.Count;
            for (int j = 0; j <= L; j++)
            {
                float f = (float)j / L, x = f * len, r = Mathf.Lerp(r0, r1, f); float band = Mathf.Floor(f * 5f - 1e-4f);
                for (int i = 0; i <= R; i++)
                {
                    float u = i * Mathf.PI * 2f / R; var n = new Vector3(0.12f, Mathf.Cos(u), Mathf.Sin(u)).normalized;
                    cv.Add(anchor + new Vector3(x, Mathf.Cos(u) * r, Mathf.Sin(u) * r)); cn.Add(n);
                    cc.Add(new Color(f, ((int)band & 1) == 1 ? 1f : 0f, 0f, 1f)); ca.Add(new Vector4(anchor.x, anchor.y, anchor.z, 0f));
                }
            }
            for (int j = 0; j < L; j++) for (int i = 0; i < R; i++) { int k = b + j * (R + 1) + i, k2 = k + R + 1; ci.Add(k); ci.Add(k2); ci.Add(k + 1); ci.Add(k + 1); ci.Add(k2); ci.Add(k2 + 1); }
        }
        /// <summary>Course flag 1.5 x 1.0 m on a 5.5 m pole: navy field (accent) with a white centre stripe (secondary).</summary>
        void Flag(Vector3 foot, float poleH)
        {
            Pole(foot, poleH, 0.035f);
            var anchor = foot + Vector3.up * (poleH - 0.1f);
            const int X = 10, Y = 5; const float w = 1.5f, h = 1.0f; int b = cv.Count;
            for (int j = 0; j <= Y; j++) for (int i = 0; i <= X; i++)
            {
                float fx = (float)i / X, fy = (float)j / Y;
                cv.Add(anchor + new Vector3(fx * w, -fy * h, 0f)); cn.Add(Vector3.forward);
                bool stripe = fy > 0.36f && fy < 0.64f;
                cc.Add(new Color(fx, stripe ? 1f : 0f, stripe ? 0f : 1f, 1f)); ca.Add(new Vector4(anchor.x, anchor.y, anchor.z, 1f));
            }
            for (int j = 0; j < Y; j++) for (int i = 0; i < X; i++) { int k = b + j * (X + 1) + i, k2 = k + X + 1; ci.Add(k); ci.Add(k2); ci.Add(k + 1); ci.Add(k + 1); ci.Add(k2); ci.Add(k2 + 1); }
        }
        /// <summary>Tournament pennant string between two 3.2 m poles: sagging line of 0.30 x 0.40 m triangles, orange / white / navy.</summary>
        void PennantString(Vector3 a, Vector3 c)
        {
            const float H = 3.2f; Pole(a, H, 0.035f); Pole(c, H, 0.035f);
            Vector3 p0 = a + Vector3.up * (H - 0.1f), p1 = c + Vector3.up * (H - 0.1f);
            float L = Vector3.Distance(p0, p1); int n = Mathf.Clamp((int)(L / 0.55f), 2, 40);
            Vector3 along = (p1 - p0) / n; var side = Vector3.Cross(Vector3.up, along.normalized);
            for (int i = 0; i < n; i++)
            {
                float f0 = (float)i / n, f1 = (i + 0.55f) / n, fm = (i + 0.275f) / n;
                Vector3 s0 = Vector3.Lerp(p0, p1, f0) + Vector3.down * Sag(f0, L), s1 = Vector3.Lerp(p0, p1, f1) + Vector3.down * Sag(f1, L);
                Vector3 tip = Vector3.Lerp(p0, p1, fm) + Vector3.down * (Sag(fm, L) + 0.40f);
                var anchor = Vector3.Lerp(s0, s1, 0.5f); int col = i % 3;
                Color top = new Color(0f, col == 1 ? 1f : 0f, col == 2 ? 1f : 0f, 1f), bot = new Color(1f, top.g, top.b, 1f);
                int b = cv.Count; cv.Add(s0); cv.Add(s1); cv.Add(tip); cn.Add(side); cn.Add(side); cn.Add(side);
                cc.Add(top); cc.Add(top); cc.Add(bot); var an = new Vector4(anchor.x, anchor.y, anchor.z, 2f); ca.Add(an); ca.Add(an); ca.Add(an);
                ci.Add(b); ci.Add(b + 1); ci.Add(b + 2);
            }
        }
        static float Sag(float f, float L) => 4f * f * (1f - f) * Mathf.Min(0.35f, 0.02f * L);

        // ---------------- W3-12 birds ----------------
        void BuildBirds()
        {
            float[] t; if (!SkiViewWave3LakeTable.Birds.TryGetValue(lake, out t) || t.Length < 6) return;
            int n = BirdCount(lake, tier, t.Length / 6); if (n <= 0) return;
            var mat = LoadMat("W3_Bird", "SkiView/W3Bird"); if (mat == null) { Debug.Log("[SkiView] wave3-lakes birds skipped: material missing"); return; }
            owned.Add(mat); var look = BirdFor(lake); mat.SetColor("_BaseColor", look.upper); mat.SetColor("_ColorB", look.pale);
            var v = new List<Vector3>(); var c = new List<Color>(); var o = new List<Vector4>(); var f = new List<Vector4>(); var idx = new List<int>();
            float half = look.span * 0.5f, L = look.len;
            for (int k = 0; k < n; k++)
            {
                int j = k * 6; var orbit = new Vector4(t[j], t[j + 2], t[j + 1], t[j + 3]); var fly = new Vector4(t[j + 4], t[j + 5], k * 1.7f, 1f);
                int b = v.Count;
                // body (nose, tail, left/right shoulder), inner wings, outer wings (R = wing weight, G = pale underside/patch)
                Vector3[] P = { new Vector3(0, 0, L * 0.55f), new Vector3(0, 0, -L * 0.45f), new Vector3(-0.08f, 0, 0.05f), new Vector3(0.08f, 0, 0.05f),
                                new Vector3(-half * 0.5f, 0, 0.10f), new Vector3(-half * 0.5f, 0, -0.16f), new Vector3(half * 0.5f, 0, 0.10f), new Vector3(half * 0.5f, 0, -0.16f),
                                new Vector3(-half, 0, -0.05f), new Vector3(half, 0, -0.05f), new Vector3(-0.08f, 0, -0.12f), new Vector3(0.08f, 0, -0.12f) };
                float[] W = { 0, 0, 0, 0, 0.5f, 0.5f, 0.5f, 0.5f, 1, 1, 0, 0 };
                for (int q = 0; q < P.Length; q++) { v.Add(P[q]); c.Add(new Color(W[q], q == 1 || q == 5 || q == 7 ? 0.6f : 0f, 0f, 1f)); o.Add(orbit); f.Add(fly); }
                int[] T = { 0, 2, 3, 2, 1, 3, 2, 4, 10, 4, 5, 10, 3, 11, 6, 6, 11, 7, 4, 8, 5, 6, 7, 9 };
                foreach (var q in T) idx.Add(b + q);
            }
            var m = new Mesh { name = "W3_Birds" }; m.SetVertices(v); m.SetColors(c); m.SetUVs(1, o); m.SetUVs(2, f); m.SetTriangles(idx, 0);
            m.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 400f, 4000f));   // flight is on the GPU
            MakeRenderer("W3_Birds", m, mat); nBirds = n;
        }

        // ---------------- W3-12 moored boats ----------------
        void BuildBoats()
        {
            int cap = BoatCap(lake, tier); if (cap <= 0) return;
            MeshFilter src = null; var roots = gameObject.scene.GetRootGameObjects();
            foreach (var g in roots) { foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true)) if (mf.name == "SkiBoat_LOD2" && mf.sharedMesh != null) { src = mf; break; } if (src != null) break; }
            if (src == null) return;
            var srcR = src.GetComponent<MeshRenderer>(); if (srcR == null) return;
            float lift = src.transform.position.y;   // the ski boat's own floating height at rest
            foreach (var g in roots) foreach (var t in g.GetComponentsInChildren<Transform>(false))
            {
                if (nBoats >= cap) break;
                if (!t.name.EndsWith("_boat_slip")) continue;
                var p = new Vector3(t.position.x, lift, t.position.z); if (!Legal(lake, p, false)) continue;
                var go = new GameObject("W3_MooredBoat"); go.transform.SetParent(root, false);
                go.transform.position = p; go.transform.rotation = Quaternion.Euler(0f, t.eulerAngles.y, 0f); go.transform.localScale = src.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = src.sharedMesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = srcR.sharedMaterials;
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                floaters.Add(new Floater { t = go.transform, baseY = p.y, lastY = p.y, phase = nBoats * 2.1f + p.x * 0.05f, amb = 0.03f, impAmp = 0.10f, roll = 1.5f, baseRot = go.transform.rotation, boat = true });
                nBoats++;
            }
        }

        // ---------------- W3-12 buoys ----------------
        void ScanBuoys()
        {
            var sc = GameObject.Find("SlalomCourse");
            if (sc != null) { sc.GetComponentsInChildren(true, scratch); foreach (var t in scratch) if (t.name.EndsWith("_vis")) AddBuoy(t, 0.012f, 0.05f); }
            var jc = GameObject.Find("JumpCourse_v1");
            if (jc != null) { jc.GetComponentsInChildren(true, scratch); foreach (var t in scratch) if (t.name.StartsWith("JB_")) AddBuoy(t, 0.012f, 0.05f); }
            var tl = GameObject.Find("TrickEntryBuoyL"); if (tl != null) AddBuoy(tl.transform, 0.015f, 0.06f);
            var tr = GameObject.Find("TrickEntryBuoyR"); if (tr != null) AddBuoy(tr.transform, 0.015f, 0.06f);
        }
        void AddBuoy(Transform t, float amb, float imp)
        {
            for (int i = 0; i < floaters.Count; i++) if (floaters[i].t == t) return;
            var r = t.GetComponent<Renderer>();
            if (r != null)
            {
                var m = r.sharedMaterial;
                if (m != null && m.name.StartsWith("BuoyTournamentOrange")) sharedOrange = m;
                bool trick = t.name.StartsWith("TrickEntryBuoy");
                bool tournament = m != null && (m.name.StartsWith("BuoyTournamentOrange") || m.name.StartsWith("BuoyTurn") || m.name.StartsWith("BuoyGate"));
                if (trick && sharedOrange != null && m != sharedOrange) { matSaved.Add((r, m)); r.sharedMaterial = sharedOrange; }
                else if (!tournament && m != null && m.HasProperty("_Smoothness") && Mathf.Abs(m.GetFloat("_Smoothness") - BuoyGloss) > 1e-3f)
                {
                    Material g; if (!glossClones.TryGetValue(m, out g)) { g = new Material(m) { name = m.name + " (w3gloss)", hideFlags = HideFlags.DontSave }; g.SetFloat("_Smoothness", BuoyGloss); glossClones[m] = g; owned.Add(g); }
                    matSaved.Add((r, m)); r.sharedMaterial = g;
                }
            }
            float y = t.position.y;
            floaters.Add(new Floater { t = t, baseY = y, lastY = y, phase = t.position.x * 0.31f + t.position.z * 0.17f, amb = amb, impAmp = imp });
            nBuoys++;
        }

        void TickFloat(float dt)
        {
            if (dt <= 0f) return;
            if (boatVis == null && frames % 30 == 3)
                foreach (var g in gameObject.scene.GetRootGameObjects()) { var mf = g.GetComponentInChildren<MeshFilter>(false); var x = FindNamed(g.transform, "SkiBoat_LOD0"); if (x != null) { boatVis = x; break; } }
            float speed = 0f; Vector3 bp = Vector3.zero; bool haveBoat = boatVis != null && boatVis.gameObject.activeInHierarchy;
            if (haveBoat)
            {
                bp = boatVis.position;
                if (boatPrevOk) { float dx = bp.x - boatPrev.x, dz = bp.z - boatPrev.z; speed = Mathf.Sqrt(dx * dx + dz * dz) / dt; if (speed > 40f) speed = 0f; }   // teleports (pass reset) are not passes
                boatPrev = bp; boatPrevOk = true;
            }
            float tm = Time.time;
            for (int i = floaters.Count - 1; i >= 0; i--)
            {
                var f = floaters[i]; if (f.t == null) { floaters.RemoveAt(i); continue; }
                if (!f.t.gameObject.activeInHierarchy) continue;
                Vector3 p = f.t.position;
                if (Mathf.Abs(p.y - f.lastY) > 1e-5f) f.baseY = p.y;   // the Game moved it (wash bob, rescale, re-place): follow its value
                if (haveBoat && speed > 3f)
                {
                    float dx = p.x - bp.x, dz = p.z - bp.z, d = Mathf.Sqrt(dx * dx + dz * dz), R = f.boat ? 60f : 25f;
                    if (d < R) { float a = Mathf.Min(1f, speed / 15f) * (1f - d / R); if (a > f.imp + 0.05f) { f.imp = a; f.impT = 0f; } }
                }
                f.imp *= Mathf.Exp(-dt * 0.9f); f.impT += dt;
                float dy = f.amb * Mathf.Sin(tm * 2.1f + f.phase) + f.impAmp * f.imp * Mathf.Sin(f.impT * 2f * Mathf.PI * (f.boat ? 0.7f : 1.4f));
                p.y = f.baseY + dy; f.t.position = p; f.lastY = p.y;
                if (f.boat) f.t.rotation = f.baseRot * Quaternion.Euler(f.roll * 0.4f * Mathf.Sin(tm * 1.3f + f.phase), 0f, f.roll * Mathf.Sin(tm * 0.9f + f.phase) + 6f * f.imp * Mathf.Sin(f.impT * 4.4f));
            }
        }
        static Transform FindNamed(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindNamed(t.GetChild(i), n); if (r != null) return r; }
            return null;
        }

        // ---------------- W3-12 sky polish ----------------
        void BuildSky()
        {
            bool morning = preset == SkiViewTimeOfDay.Preset.MorningGlass, golden = preset == SkiViewTimeOfDay.Preset.GoldenHour;
            skySrc = RenderSettings.skybox;
            if (skySrc != null)
            {
                bool runtime = skySrc.name.EndsWith("(wave2-atmo)");
                if (runtime) skyMat = skySrc; else { skyOwn = new Material(skySrc) { name = skySrc.name + " (wave3)", hideFlags = HideFlags.DontSave }; skyMat = skyOwn; RenderSettings.skybox = skyOwn; }
                if (morning) { SkyC("_SkyTint", new Color(0.60f, 0.65f, 0.74f)); SkyF("_AtmosphereThickness", 1.12f); SkyC("_GroundColor", new Color(0.55f, 0.57f, 0.60f)); SkyF("_SunSize", 0.035f); }
                else if (golden) { SkyC("_SkyTint", new Color(0.60f, 0.50f, 0.42f)); SkyF("_AtmosphereThickness", 1.38f); SkyC("_GroundColor", new Color(0.46f, 0.38f, 0.31f)); SkyF("_SunSize", 0.05f); }
                else if (skyMat.HasProperty("_AtmosphereThickness")) SkyF("_AtmosphereThickness", skyMat.GetFloat("_AtmosphereThickness") * 1.06f);
                skyNote = (morning ? "morning" : golden ? "golden" : "default") + (skySaved.Count > 0 ? "" : " (no procedural sky props)");
                SkiViewWave2Lakes.RefreshProbe();
            }
            if (!(morning || golden)) return;
            var cam = Camera.main; float far = cam != null ? cam.farClipPlane : 1500f;
            if (tier != SkiViewQuality.Preset.Low)
            {
                var band = LoadMat("W3_Atmos", "SkiView/W3Atmos");
                if (band != null)
                {
                    owned.Add(band);
                    band.SetColor("_BaseColor", morning ? new Color(0.80f, 0.83f, 0.88f, 0.45f) : new Color(1.00f, 0.72f, 0.45f, 0.40f));
                    band.SetFloat("_Follow", 1f); band.SetFloat("_Radius", Mathf.Min(1100f, far * 0.85f)); band.SetFloat("_NearClear", 0f); band.SetFloat("_NearRamp", 1f); band.SetFloat("_FarFade", 5000f); band.SetFloat("_Breakup", 0.2f);
                    MakeRenderer("W3_HorizonBand", BandMesh(), band); nBand = 1;
                }
            }
            if (morning && tier != SkiViewQuality.Preset.Low)
            {
                var mist = LoadMat("W3_Atmos", "SkiView/W3Atmos");
                if (mist != null)
                {
                    owned.Add(mist);
                    Color fc = RenderSettings.fogColor; var mc = Color.Lerp(fc, Color.white, 0.35f); mc.a = lake == CedarBend ? 0.22f : 0.30f;
                    mist.SetColor("_BaseColor", mc); mist.SetFloat("_Follow", 0f); mist.SetFloat("_NearClear", 70f); mist.SetFloat("_NearRamp", 180f); mist.SetFloat("_FarFade", Mathf.Min(1400f, far * 0.8f)); mist.SetFloat("_Breakup", 0.35f);
                    var r = MakeRenderer("W3_MorningMist", MistMesh(), mist); r.transform.position = new Vector3(0f, 0.9f, 0f); nMist = 1;
                }
            }
        }
        void SkyC(string p, Color c) { if (!skyMat.HasProperty(p)) return; skySaved.Add((p, (Vector4)skyMat.GetColor(p))); skyMat.SetColor(p, c); }
        void SkyF(string p, float v) { if (!skyMat.HasProperty(p)) return; skySaved.Add((p, new Vector4(skyMat.GetFloat(p), 0, 0, -1))); skyMat.SetFloat(p, v); }
        static Mesh BandMesh()
        {
            const int N = 48; var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (int i = 0; i <= N; i++) { float u = i * Mathf.PI * 2f / N; float x = Mathf.Cos(u), z = Mathf.Sin(u); v.Add(new Vector3(x, -2f, z)); c.Add(new Color(1, 1, 1, 1)); v.Add(new Vector3(x, 55f, z)); c.Add(new Color(1, 1, 1, 0)); }
            for (int i = 0; i < N; i++) { int k = i * 2; t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k + 2); t.Add(k + 1); t.Add(k + 3); }
            var m = new Mesh { name = "W3_Band" }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.bounds = new Bounds(Vector3.zero, new Vector3(1e5f, 200f, 1e5f)); return m;
        }
        static Mesh MistMesh()
        {
            const int N = 40, R = 6; var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (int j = 0; j <= R; j++) for (int i = 0; i <= N; i++)
            {
                float r = 40f + 860f * j / R, u = i * Mathf.PI * 2f / N; v.Add(new Vector3(Mathf.Cos(u) * r, 0f, Mathf.Sin(u) * r)); c.Add(new Color(1, 1, 1, j == R ? 0f : 1f));
            }
            for (int j = 0; j < R; j++) for (int i = 0; i < N; i++) { int k = j * (N + 1) + i, k2 = k + N + 1; t.Add(k); t.Add(k2); t.Add(k + 1); t.Add(k + 1); t.Add(k2); t.Add(k2 + 1); }
            var m = new Mesh { name = "W3_Mist" }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds(); return m;
        }

        static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        static bool quitting;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetQuitFlag() { quitting = false; }
        void OnApplicationQuit() { quitting = true; }

        void OnDestroy()
        {
            if (live == this) live = null;
            SkiViewQuality.Changed -= PushWind;
            if (quitting || !gameObject.scene.isLoaded)
            {
                floaters.Clear();
                matSaved.Clear();
                skySaved.Clear();
                owned.Clear();
                return;
            }
            foreach (var f in floaters) if (f.t != null && Mathf.Abs(f.t.position.y - f.lastY) < 1e-5f) { var p = f.t.position; p.y = f.baseY; f.t.position = p; if (f.boat) f.t.rotation = f.baseRot; }
            foreach (var s in matSaved) if (s.r != null) s.r.sharedMaterial = s.m;
            if (skyMat != null) for (int i = skySaved.Count - 1; i >= 0; i--) { var s = skySaved[i]; if (s.v.w < 0f) skyMat.SetFloat(s.p, s.v.x); else skyMat.SetColor(s.p, (Color)s.v); }
            if (skyOwn != null && RenderSettings.skybox == skyOwn) RenderSettings.skybox = skySrc;
            if (skyOwn != null) Destroy(skyOwn);
            foreach (var o in owned) if (o != null) Destroy(o);
        }
    }
}
