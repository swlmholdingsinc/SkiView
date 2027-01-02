// Wave 1 (Colin) — tow-boat gelcoat / chrome / glass clear-coat, local boat reflection probe,
// and a waterline contact-darkening band. Stock URP Lit + C# only (no ShaderGraph, no custom
// hull shader). Does not mutate shared material assets (runtime instances + MPB). Leaves
// BoatPalette _BaseColor / accent metallic alone. Does not touch BoatPath, SkierSim, or Kelvin.
// Probe cadence shares Wave1ProbeGate with LookFix6d2n (no two RenderProbe calls in one frame).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkiView
{
    [DefaultExecutionOrder(10005)]
    public sealed class BoatLookWave1 : MonoBehaviour
    {
        public static bool Parsed;
        public static bool Master = true;
        public static bool BoatLook = true;
        public static bool Probe = true;
        public static bool Waterline = true;

        SkiViewGame game;
        ReflectionProbe probe;
        Transform probeFollow;
        GameObject bandGo;
        Mesh bandMesh;
        Material bandMat;
        Texture2D bandRamp;
        readonly List<Renderer> boatRs = new List<Renderer>();
        readonly HashSet<Material> instanced = new HashSet<Material>();
        MaterialPropertyBlock mpb;   // 6d2n7b: lazy (a field-initializer MPB throws UnityException in Dev: "not allowed to be called from a MonoBehaviour constructor")
        void Awake() { if (mpb == null) mpb = new MaterialPropertyBlock(); }
        int probeRes, probeEvery, probeFrame = -100;
        Vector3 lastProbePos;
        bool logged, classified, matsApplied;
        enum Slot { Skip, Gelcoat, Chrome, Glass, Interior }
        readonly Dictionary<int, Slot> slots = new Dictionary<int, Slot>(); // renderer.GetInstanceID()*64 + submesh

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Parse();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            Attach();
        }
        static void OnScene(Scene s, LoadSceneMode m) => Attach();

        public static void Parse()
        {
            if (Parsed) return; Parsed = true;
            string env = System.Environment.GetEnvironmentVariable("SKIVIEW_WAVE1") ?? System.Environment.GetEnvironmentVariable("SV_WAVE1");   // fold-in alias
            if (!string.IsNullOrEmpty(env) && (env == "0" || env.ToLowerInvariant() == "off"))
                Master = false;
            var a = System.Environment.GetCommandLineArgs();
            string w1env = System.Environment.GetEnvironmentVariable("SKIVIEW_W1");   // fold-in: same syntax as -svw1, e.g. SKIVIEW_W1=water=0,probe=0
            for (int i = -1; i < a.Length - 1; i++)
            {
                string spec = i < 0 ? w1env : (a[i] == "-svw1" ? a[i + 1] : null);
                if (string.IsNullOrEmpty(spec)) continue;
                foreach (var kv in spec.ToLowerInvariant().Split(','))
                {
                    var p = kv.Split('=');
                    if (p.Length != 2) continue;
                    bool on = p[1] != "0" && p[1] != "off";
                    switch (p[0])
                    {
                        case "on":
                        case "all":
                            Master = on; break;
                        case "boatlook":
                        case "boat":
                            BoatLook = on; break;
                        case "probe":
                        case "boatprobe":
                            Probe = on; break;
                        case "waterline":
                        case "band":
                            Waterline = on; break;
                    }
                }
            }
            Debug.Log($"[SkiView] wave1 boatlook master={Master} look={BoatLook} probe={Probe} waterline={Waterline} quality={SkiViewQuality.Current}");
        }

        public static BoatLookWave1 Attach()
        {
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null) return null;
            var c = g.GetComponent<BoatLookWave1>();
            if (c == null) c = g.gameObject.AddComponent<BoatLookWave1>();
            c.hideFlags = HideFlags.DontSave;
            c.game = g;
            return c;
        }

        void LateUpdate()
        {
            if (game == null) { game = FindFirstObjectByType<SkiViewGame>(); if (game == null) return; }
            if (game.boat == null) return;
            bool on = Master && BoatLook;
            if (!on)
            {
                if (probe != null) probe.enabled = false;
                if (bandGo != null) bandGo.SetActive(false);
                return;
            }
            Classify();
            ApplyMats();
            if (Probe && SkiViewQuality.Reflections) TickProbe();
            else if (probe != null) probe.enabled = false;
            if (Waterline) TickBand();
            else if (bandGo != null) bandGo.SetActive(false);
            if (!logged)
            {
                logged = true;
                Debug.Log($"[SkiView] wave1 boatlook renderers={boatRs.Count} probe={(probe != null ? $"res={probeRes} every={probeEvery}" : "off")} band={bandGo != null} quality={SkiViewQuality.Current} refl={SkiViewQuality.Reflections}");
            }
        }

        void Classify()
        {
            if (classified) return;
            if (game == null || game.boat == null) return;   // 6d2n7b: null guard (Dev NRE at Classify); retried next frame, classified stays false
            if (mpb == null) mpb = new MaterialPropertyBlock();
            classified = true;
            boatRs.Clear();
            slots.Clear();
            foreach (var r in game.boat.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer) continue;
                boatRs.Add(r);
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var s = ClassifyMat(mats[i], r.name);
                    slots[Key(r, i)] = s;
                }
            }
        }

        static int Key(Renderer r, int sub) => r.GetInstanceID() * 64 + sub;

        static Slot ClassifyMat(Material m, string rendererName)
        {
            string n = ((m != null ? m.name : "") + " " + rendererName).ToLowerInvariant();
            if (n.Contains("cockpithw") || n.Contains("atlas") || n.Contains("shared") || n.Contains("interior") || n.Contains("seat") || n.Contains("carpet") || n.Contains("upholster")
                || n.Contains("vinyl") || n.Contains("teak") || n.Contains("seadek") || n.Contains("dash") || n.Contains("liner"))   // skis-r1 BOATLOOK (Nora W2, liner confirmed 8:46 PM): M_Vinyl A0.32 / M_Teak+SeaDek A0.18 / M_Dash / M_Liner keep their own finish
                return Slot.Interior;
            if (n.Contains("windshield") || n.Contains("windscreen") || n.Contains("glass") || n.Contains("canopy"))
                return Slot.Glass;
            if (n.Contains("chrome") || n.Contains("pylon") || n.Contains("stainless") || n.Contains("towball") || n.Contains("tow_ball"))
                return Slot.Chrome;
            if (n.Contains("gelcoat") || n.Contains("hull") || n.Contains("livery") || n.Contains("stripe")
                || n.Contains("deck") || n.Contains("band") || n.Contains("accent") || n.StartsWith("m_gelcoat")
                || n.Contains("hullwhite") || n.Contains("hullblue"))
                return Slot.Gelcoat;
            // URP Lit on the boat with no obvious name: treat as gelcoat (safer than skipping a hull panel).
            if (m != null && m.shader != null && m.shader.name.Contains("Lit") && !n.Contains("spray") && !n.Contains("water"))
                return Slot.Gelcoat;
            return Slot.Skip;
        }

        void ApplyMats()
        {
            if (matsApplied) return;
            matsApplied = true;
            int nGel = 0, nChr = 0, nGl = 0;
            for (int r = 0; r < boatRs.Count; r++)
            {
                var rend = boatRs[r];
                if (rend == null) continue;
                // Enable probe sampling if SunsetLook211 skyprobe=rt turned it Off (same lesson as SkinUnify6d2n).
                if (rend.reflectionProbeUsage == ReflectionProbeUsage.Off)
                    rend.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;   // fold-in: ReflectionProbeUsage has no Blend (CS0117); outdoor = probes + skybox
                else if (rend.reflectionProbeUsage == ReflectionProbeUsage.Simple)
                    rend.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
                var shared = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Slot s;
                    if (!slots.TryGetValue(Key(rend, i), out s) || s == Slot.Skip || s == Slot.Interior) continue;
                    if (shared[i] == null) continue;
                    var vm = SrpVariantMaterialCache.GetOrCreate(shared[i], "blw1_" + s, m =>
                    {
                        EnableClearCoat(m);
                        ApplySlot(m, s);
                    });
                    if (!ReferenceEquals(shared[i], vm)) { shared[i] = vm; changed = true; }
                    if (s == Slot.Gelcoat) nGel++;
                    else if (s == Slot.Chrome) nChr++;
                    else if (s == Slot.Glass) nGl++;
                }
                if (changed) rend.sharedMaterials = shared;
            }
            Debug.Log($"[SkiView] wave1 boatlook clearcoat gelcoat={nGel} chrome={nChr} glass={nGl} (SRP cached variant; BoatPalette _BaseColor untouched)");
        }

        static void EnableClearCoat(Material mat)
        {
            // Keyword must live on the runtime instance, not the shared asset, so we never dirty Chrome.mat / HullWhite.mat.
            mat.EnableKeyword("_CLEARCOAT");
            if (mat.HasProperty("_ClearCoat")) mat.SetFloat("_ClearCoat", 1f);
        }

        static void ApplySlot(Material mat, Slot s)
        {
            // Do not write _BaseColor (BoatPalette owns gelcoat tints) or accent _Metallic already set by palette.
            switch (s)
            {
                case Slot.Gelcoat:
                    mat.SetFloat("_Smoothness", GelcoatSmoothness(mat));   // skis-r1 BOATLOOK: was a forced 0.90
                    mat.SetFloat("_ClearCoatMask", 1.00f);
                    mat.SetFloat("_ClearCoatSmoothness", 0.88f);
                    break;
                case Slot.Chrome:
                    mat.SetFloat("_Metallic", 1.00f);
                    mat.SetFloat("_Smoothness", 0.96f);
                    mat.SetFloat("_ClearCoatMask", 0.35f);
                    mat.SetFloat("_ClearCoatSmoothness", 0.95f);
                    break;
                case Slot.Glass:
                    mat.SetFloat("_Metallic", 0.04f);
                    mat.SetFloat("_Smoothness", 0.97f);
                    mat.SetFloat("_ClearCoatMask", 1.00f);
                    mat.SetFloat("_ClearCoatSmoothness", 0.98f);
                    break;
            }
        }

        /// <summary>skis-r1 BOATLOOK (Nora W2 gelcoat MaskMS 0.78-0.84): a MaskMS-driven URP Lit gelcoat (_MetallicGlossMap set: alpha = smoothness,
        /// _Smoothness = its scale) keeps the material's own scale; a flat gelcoat keeps its own _Smoothness clamped into 0.78-0.84 (was 0.90 on every slot).</summary>
        public const float GelcoatMinA = 0.78f, GelcoatMaxA = 0.84f;
        static float GelcoatSmoothness(Material m)
        {
            if (m != null && m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap") != null)
                return m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 1f;
            float s = m != null && m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : GelcoatMaxA;
            return Mathf.Clamp(s, GelcoatMinA, GelcoatMaxA);
        }

        void TickProbe()
        {
            var q = SkiViewQuality.Current;
            // Low: no extra realtime cubemap — boat samples the existing scene / corridor probe only.
            if (q == SkiViewQuality.Preset.Low)
            {
                if (probe != null) probe.enabled = false;
                return;
            }
            if (probe == null) SetupProbe();
            if (probe == null) return;
            probe.enabled = true;
            Vector3 p = game.boat.position + Vector3.up * 1.05f;
            probeFollow.position = p;
            probeFollow.rotation = Quaternion.identity;
            bool moved = (p - lastProbePos).sqrMagnitude > 0.64f; // 0.8 m, slower than the skier 0.2 m gate
            bool due = Time.frameCount - probeFrame >= probeEvery
                       && (Time.frameCount % probeEvery) == 1;
            if (!(moved || due)) return;
            if (!Wave1ProbeGate.BeginBoat()) return; // skier probe already claimed this frame
            lastProbePos = p;
            probeFrame = Time.frameCount;
            probe.RenderProbe();
        }

        void SetupProbe()
        {
            var go = new GameObject("BoatFollowProbeWave1") { hideFlags = HideFlags.DontSave };
            probeFollow = go.transform;
            probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.boxProjection = true;
            probe.hdr = true;
            probe.intensity = 1f;
            probe.importance = 6;                 // corridor 2, skier 8 — local wins on the hull, not on the athlete
            probe.blendDistance = 1.6f;
            probe.size = new Vector3(8.0f, 4.2f, 10.0f);
            probe.center = new Vector3(0f, 0.15f, 0.2f);
            probe.nearClipPlane = 0.15f;
            probe.farClipPlane = 80f;
            probe.shadowDistance = 0f;
            // Include the lake and shore (hull should see water and sunset sky). No extra layer surgery.
            var q = SkiViewQuality.Current;
            if (q == SkiViewQuality.Preset.Med) { probeRes = 64; probeEvery = 10; }
            else { probeRes = 128; probeEvery = 6; }
            if (Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer)
            { probeRes = Mathf.Min(probeRes, 32); probeEvery = Mathf.Max(probeEvery, 12); }
            probe.resolution = probeRes;
            probe.enabled = true;
            Debug.Log($"[SkiView] wave1 boat probe res={probeRes} every={probeEvery} frames quality={q} box={probe.size} importance={probe.importance}");
        }

        void TickBand()
        {
            if (bandGo == null) BuildBand();
            if (bandGo == null) return;
            bandGo.SetActive(true);
            // Sit on the lake (y=0), follow boat yaw only so the contact band does not pitch with the hull.
            Vector3 p = game.boat.position;
            p.y = 0.02f;
            Vector3 fwd = game.boat.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            bandGo.transform.SetPositionAndRotation(p, Quaternion.LookRotation(fwd.normalized, Vector3.up));
        }

        void BuildBand()
        {
            Bounds b = new Bounds(Vector3.zero, new Vector3(2.2f, 1f, 6.4f));
            bool have = false;
            foreach (var r in boatRs)
            {
                if (r == null) continue;
                if (!have) { b = r.bounds; have = true; }
                else b.Encapsulate(r.bounds);
            }
            float len = have ? Mathf.Clamp(b.size.z * 1.05f, 4.5f, 9.0f) : 6.4f;
            float wid = have ? Mathf.Clamp(b.size.x * 1.10f, 1.6f, 3.2f) : 2.2f;
            bandMesh = OvalRing(len * 0.5f, wid * 0.5f, 0.38f, 0.10f, 32);
            bandRamp = new Texture2D(64, 1, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, name = "BoatWaterlineRampWave1" };
            for (int i = 0; i < 64; i++)
            {
                float u = i / 63f;
                // dark at the hull (u=0), fade to 0 at the outer lip
                float a = Mathf.SmoothStep(0f, 1f, 1f - u) * 0.62f;
                bandRamp.SetPixel(i, 0, new Color(0.03f, 0.04f, 0.045f, a));
            }
            bandRamp.Apply(false, true);
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            // W2M4 Fix 2 (Diego, Dec 12 2026): URP/Unlit is not in the player build, so this fell back to Sprites/Default, which ignores _BaseColor /
            // _BaseMap and drew the band as an opaque-white 7.5 x 3.2 m oval ring around the hull (the "white ring"). No fallback: no URP Unlit = no band.
            if (sh == null || !sh.isSupported) { Waterline = false; Debug.Log("[SkiView] wave1 waterline band OFF (URP/Unlit not in build; Sprites/Default fallback removed, w2m4)"); return; }
            bandMat = new Material(sh) { name = "BoatWaterlineBandWave1", hideFlags = HideFlags.HideAndDontSave };
            if (bandMat.HasProperty("_BaseColor")) bandMat.SetColor("_BaseColor", new Color(0.03f, 0.04f, 0.045f, 0.62f));
            if (bandMat.HasProperty("_BaseMap")) bandMat.SetTexture("_BaseMap", bandRamp);
            if (bandMat.HasProperty("_Surface")) bandMat.SetFloat("_Surface", 1f);
            if (bandMat.HasProperty("_Blend")) bandMat.SetFloat("_Blend", 0f);
            if (bandMat.HasProperty("_SrcBlend")) bandMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (bandMat.HasProperty("_DstBlend")) bandMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (bandMat.HasProperty("_ZWrite")) bandMat.SetFloat("_ZWrite", 0f);
            bandMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            bandMat.DisableKeyword("_ALPHATEST_ON");
            bandMat.renderQueue = 3000;
            bandMat.SetOverrideTag("RenderType", "Transparent");
            bandGo = new GameObject("BoatWaterlineBandWave1") { hideFlags = HideFlags.DontSave };
            var mf = bandGo.AddComponent<MeshFilter>(); mf.sharedMesh = bandMesh;
            var mr = bandGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = bandMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Debug.Log($"[SkiView] wave1 waterline band len={len:0.00} wid={wid:0.00} shader={sh.name}");
        }

        static Mesh OvalRing(float zR, float xR, float lip, float height, int seg)
        {
            var mesh = new Mesh { name = "BoatWaterlineBandWave1", hideFlags = HideFlags.HideAndDontSave };
            int n = seg;
            var v = new Vector3[n * 2];
            var uv = new Vector2[n * 2];
            var t = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = (i / (float)n) * Mathf.PI * 2f;
                float cx = Mathf.Sin(a), cz = Mathf.Cos(a);
                v[i] = new Vector3(cx * xR, height * 0.5f, cz * zR);
                v[i + n] = new Vector3(cx * (xR + lip), height * 0.15f, cz * (zR + lip));
                uv[i] = new Vector2(0f, i / (float)n);
                uv[i + n] = new Vector2(1f, i / (float)n);
            }
            int ti = 0;
            for (int i = 0; i < n; i++)
            {
                int i0 = i, i1 = (i + 1) % n, o0 = i + n, o1 = (i + 1) % n + n;
                t[ti++] = i0; t[ti++] = i1; t[ti++] = o1;
                t[ti++] = i0; t[ti++] = o1; t[ti++] = o0;
            }
            mesh.vertices = v; mesh.uv = uv; mesh.triangles = t;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        void OnDisable()
        {
            if (probe != null) probe.enabled = false;
            if (bandGo != null) bandGo.SetActive(false);
        }
    }
}
