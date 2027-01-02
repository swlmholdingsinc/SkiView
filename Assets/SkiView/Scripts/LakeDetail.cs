using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkiView
{
    /// <summary>
    /// Pass 17: plant density / LOD scaling for the dense lake forests (Cedar Bend has ~93k terrain tree instances).
    /// Tier 0 = desktop (everything), 1 = desktop browser (WebGL), 2 = phone. On tiers 1-2 a runtime copy of the TerrainData
    /// keeps every tree near the water (inside the lake bounds + nearBand), thins the far forest to farKeep (survivors are
    /// scaled up a little so the canopy stays closed from the boat), drops small plants (ferns / grass / reeds / brambles)
    /// further than plantBand from the water, and lowers the tree draw distance and LOD bias. The reflection camera renders
    /// at an extra-low LOD bias on phones. The source asset is never modified.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public class LakeDetail : MonoBehaviour
    {
        public Terrain terrain;
        public Vector4 lakeBounds;                 // xmin, xmax, zmin, zmax (world)
        public int[] plantPrototypes = new int[0];  // small plants (culled first)
        public Renderer[] smallObjects = new Renderer[0];   // pass 18: decorative meshes dropped on phones (Spanish moss)
        public float nearBand = 140f;
        [Header("Tier 1 (WebGL desktop)")] public float webFarKeep = 0.6f, webPlantBand = 90f, webTreeDistance = 2000f, webLodBias = 0.8f;
        [Header("Tier 2 (phone)")] public float mobileFarKeep = 0.3f, mobilePlantBand = 40f, mobileTreeDistance = 1300f, mobileLodBias = 0.55f, mobileReflLodBias = 0.3f, mobileShadowDistance = 95f;
        public int mobileShadowCascades = 2;
        public bool foliageA2C;                   // T2: alpha-to-coverage foliage edges (SkiView/VegWind) on this lake, desktop + browser tiers only
        public GameObject[] phonePrototypes = new GameObject[0];   // T2: per tree prototype, the non-cross-fade prefab the phone tier swaps in (null = keep)
        [Tooltip("r12 (Scott 8:39 PM Dec 10): mirror the terrain trees/foliage in the planar water reflection. -1 = per-lake default (false on cedarbend, true elsewhere), 0 = off, 1 = on. Dev: -reflecttrees 0|1 overrides.")]
        public int reflectTrees = -1;
        static readonly string[] NoTreeReflectLakes = { "cedarbend", "harrowpond", "gulfwind", "calderacove", "heronmarsh", "villaserena" };   // w3dev4: + calderacove/heronmarsh/villaserena (Mateo w3rel3 perf; nightfire + glaciermirror keep reflecttrees=1)   // w3dev2: Mateo w2rel5 perf (3060 Ti < 30 fps) - same per-lake default as cedarbend   // r12: per-lake default reflectTrees=false
        static readonly string[] ThinTreeLakes = { "cedarbend" };        // dev5 (Justin PASS, High close+wide): far-tree keep capped at 0.75 on these lakes
        const float ThinTreeKeep = 0.75f;
        public int forceTier = -1;                 // captures / perf stats: -1 = auto
        public static int LastKept, LastTotal;
        float savedLod = -1f, savedShadowDist = -1f; int savedCascades = -1;

        public static int AutoTier => Application.isMobilePlatform ? 2 : (Application.platform == RuntimePlatform.WebGLPlayer ? 1 : 0);
        public int Tier => forceTier >= 0 ? forceTier : AutoTier;

        void Awake() { if (Application.isPlaying) { Apply(Tier); ApplyReflect(); } }

        /// <summary>dev5: per-lake default far-tree keep. Cedarbend = min(tier TreeKeep, 0.75) (High 1.0 -> 0.75; Med 0.75 and Low 0.5 unchanged, so Low is never made heavier).
        /// Dev -treekeep <f> still overrides it on every lake (perfTreeKeep). Render-only; no sim, physics or scoring path.</summary>
        float LakeTreeKeepDefault()
        {
            float k = SkiViewQuality.TreeKeep;
            string s = (gameObject.scene.name + " " + name).ToLowerInvariant();
            foreach (var l in ThinTreeLakes) if (s.Contains(l)) return Mathf.Min(k, ThinTreeKeep);
            return k;
        }

        bool LakeReflectTreesDefault()
        {
            string s = (gameObject.scene.name + " " + name).ToLowerInvariant();
            foreach (var l in NoTreeReflectLakes) if (s.Contains(l)) return false;
            return true;
        }
        /// <summary>r12: per-lake tree reflection + Dev overrides -reflecttrees 0|1 and -reflect 0 (also =form). Render-only.</summary>
        void ApplyReflect()
        {
            bool trees = reflectTrees >= 0 ? reflectTrees != 0 : LakeReflectTreesDefault();
            bool off = false; string ovT = "none", ovR = "none";
#if DEVELOPMENT_BUILD
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                string s = a[i].ToLowerInvariant(), v = null; bool isT = s.StartsWith("-reflecttrees"), isR = !isT && (s == "-reflect" || s.StartsWith("-reflect="));
                if (!isT && !isR) continue;
                int e = s.IndexOf('='); if (e > 0) v = s.Substring(e + 1); else if (i + 1 < a.Length) v = a[i + 1];
                if (v == null) continue;
                if (isT && (v == "0" || v == "1")) { trees = v == "1"; ovT = v; }
                if (isR && (v == "0" || v == "1")) { off = v == "0"; ovR = v; }
            }
#endif
            PlanarReflection.ReflectTrees = trees; PlanarReflection.ForceOff = off;
            Debug.Log($"[perf] reflect={(off ? 0 : 1)} reflecttrees={(trees ? 1 : 0)} lake={gameObject.scene.name} (lake default reflecttrees={(LakeReflectTreesDefault() ? 1 : 0)}, override reflecttrees={ovT} reflect={ovR})");
        }

        // r12 perf (Dev builds only): -treekeep <f> overrides SkiViewQuality.TreeKeep (far-tree keep fraction, every tier);
        // -treedist <m> overrides terrain.treeBillboardDistance. Also accepts -treekeep=<f> / -treedist=<m>. No effect when absent.
        static bool perfParsed; static float perfTreeKeep = -1f, perfTreeDist = -1f;
        static void PerfFlags()
        {
            if (perfParsed) return; perfParsed = true;
#if DEVELOPMENT_BUILD
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                string s = a[i].ToLowerInvariant(), v = null, k = null;
                if (s.StartsWith("-treekeep") || s.StartsWith("-treedist"))
                {
                    k = s.Substring(1, 8); int e = s.IndexOf('=');
                    if (e > 0) v = s.Substring(e + 1); else if (s.Length == 9 && i + 1 < a.Length) v = a[i + 1];
                }
                if (k == null || v == null) continue;
                if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f))
                { if (k == "treekeep") perfTreeKeep = Mathf.Clamp(f, 0.01f, 1f); else perfTreeDist = Mathf.Max(0f, f); }
            }
            if (perfTreeKeep >= 0f || perfTreeDist >= 0f)
                Debug.Log($"[perf] treekeep={(perfTreeKeep >= 0f ? perfTreeKeep.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "default")} treedist={(perfTreeDist >= 0f ? perfTreeDist.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "default")}");
#endif
        }

        // pass 19: global wind for the vegetation shader (dir xz, sway m at R = 1, flutter m); phones skip it (SV_WIND_OFF)
        public Vector4 wind = new Vector4(0.8f, 0.6f, 0.3f, 0.035f);
        public Vector4 foliageRim;                // lake P1: SkiView/VegWind warm fresnel rim on sun-facing foliage (rgb, strength); 0 = off
        void OnEnable() { RenderPipelineManager.beginCameraRendering += BeginCam; RenderPipelineManager.endCameraRendering += EndCam; Shader.SetGlobalVector("_SVWind", wind); Shader.DisableKeyword("SV_WIND_OFF"); Shader.SetGlobalFloat("_SV_A2C", foliageA2C && Tier < 2 ? 1f : 0f); Shader.SetGlobalVector("_SV_FoliageRim", foliageRim); }
        void OnDestroy()
        {
            PlanarReflection.ReflectTrees = true;   // r12: per-lake setting does not leak into the next lake
            var urp = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (urp != null && savedShadowDist >= 0f) { urp.shadowDistance = savedShadowDist; urp.shadowCascadeCount = savedCascades; savedShadowDist = -1f; }
        }
        void OnDisable() { Shader.SetGlobalFloat("_SV_A2C", 0f); Shader.SetGlobalVector("_SV_FoliageRim", Vector4.zero); RenderPipelineManager.beginCameraRendering -= BeginCam; RenderPipelineManager.endCameraRendering -= EndCam; }
        void BeginCam(ScriptableRenderContext c, Camera cam)
        {
            if (Tier < 2 || cam.name != "PlanarReflectionCamera") return;
            savedLod = QualitySettings.lodBias; QualitySettings.lodBias = mobileReflLodBias;
        }
        void EndCam(ScriptableRenderContext c, Camera cam) { if (savedLod >= 0f) { QualitySettings.lodBias = savedLod; savedLod = -1f; } }

        /// <summary>Apply a tier (0 restores nothing: call on a fresh scene). Works on a runtime copy of the TerrainData.</summary>
        public void Apply(int tier)
        {
            if (terrain == null) terrain = GetComponentInChildren<Terrain>();
            PerfFlags();
            if (terrain != null && perfTreeDist >= 0f) { terrain.treeBillboardDistance = perfTreeDist; Debug.Log($"[perf] {name}: treeBillboardDistance={terrain.treeBillboardDistance:0.#} treeDistance={terrain.treeDistance:0}"); }
            float densT6 = perfTreeKeep >= 0f ? perfTreeKeep : LakeTreeKeepDefault();
            if (terrain != null && perfTreeKeep < 0f && densT6 < 0.999f) Debug.Log($"[perf] treekeep={densT6.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} source=lake-default lake={gameObject.scene.name} tier={tier}");   // w2m2: per-lake default (cedarbend 0.75, Justin PASS) logged in Release too   // T6: Low/Med thin the far trees further (High = the tier as before)
            if (terrain == null || (tier <= 0 && densT6 >= 0.999f)) return;
            if (smallObjects != null) foreach (var r in smallObjects) if (r != null) r.enabled = tier < 2;
            float farKeep = (tier <= 0 ? 1f : tier == 1 ? webFarKeep : mobileFarKeep) * densT6, plantBand = tier <= 0 ? float.MaxValue : tier == 1 ? webPlantBand : mobilePlantBand;
            var src = terrain.terrainData;
            var td = Instantiate(src); td.name = src.name + " (tier " + tier + ")";
            Vector3 tp = terrain.transform.position, size = td.size;
            var plants = new HashSet<int>(plantPrototypes);
            var all = td.treeInstances; var keep = new List<TreeInstance>(all.Length);
            float grow = 1f / Mathf.Sqrt(Mathf.Max(0.2f, farKeep));   // survivors cover the same canopy area
            grow = Mathf.Min(grow, 1.35f);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                float x = tp.x + t.position.x * size.x, z = tp.z + t.position.z * size.z;
                float dx = Mathf.Max(0f, Mathf.Max(lakeBounds.x - x, x - lakeBounds.y)), dz = Mathf.Max(0f, Mathf.Max(lakeBounds.z - z, z - lakeBounds.w));
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (plants.Contains(t.prototypeIndex)) { if (d > plantBand) continue; keep.Add(t); continue; }
                if (d <= nearBand * SkiViewQuality.NearBand) { keep.Add(t); continue; }   // T6: Low/Med narrow the keep-all shore band
                uint h = (uint)(i * 2654435761u); h ^= h >> 15; float r = (h & 0xFFFF) / 65535f;
                float k = Mathf.Lerp(1f, farKeep, Mathf.Clamp01((d - nearBand * SkiViewQuality.NearBand) / 120f));   // fade the thinning in over 120 m
                if (r > k) continue;
                if (k < 0.999f) { float g = Mathf.Lerp(1f, grow, 1f - k); t.heightScale *= Mathf.Lerp(1f, g, 0.5f); t.widthScale *= g; }
                keep.Add(t);
            }
            td.SetTreeInstances(keep.ToArray(), false);
            if (tier >= 2 && phonePrototypes != null && phonePrototypes.Length > 0)   // T2: phones keep plain LOD switching (no cross-fade double draw)
            {
                var pp = td.treePrototypes;
                for (int k = 0; k < pp.Length && k < phonePrototypes.Length; k++) if (phonePrototypes[k] != null) pp[k].prefab = phonePrototypes[k];
                td.treePrototypes = pp; td.RefreshPrototypes();
            }
            terrain.terrainData = td;
            var col = terrain.GetComponent<TerrainCollider>(); if (col != null) col.terrainData = td;
            if (tier <= 0) { LastKept = keep.Count; LastTotal = all.Length; if (perfTreeKeep >= 0f || densT6 < 0.999f) Debug.Log($"[perf] {name}: tier 0 trees kept {keep.Count}/{all.Length} (far keep {farKeep:0.00})"); return; }   // T6: desktop Low/Med only thin; draw distance and LOD stay
            var instTreesLd = terrain.GetComponent<SkiViewInstancedTreesColin>(); if (instTreesLd == null || !instTreesLd.enabled) terrain.treeDistance = tier == 1 ? webTreeDistance : mobileTreeDistance;
            terrain.treeLODBiasMultiplier = tier == 1 ? webLodBias : mobileLodBias;
            if (tier == 2) Shader.EnableKeyword("SV_WIND_OFF");
            if (tier == 2)
            {
                var urp = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                float sd; int sc;
                if (SkiViewQuality.Current == SkiViewQuality.Preset.Low) { sd = 55f; sc = 1; }
                else if (SkiViewQuality.Current == SkiViewQuality.Preset.Med) { sd = 75f; sc = 2; }
                else { sd = 95f; sc = 2; }
                if (urp != null && savedShadowDist < 0f) { savedShadowDist = urp.shadowDistance; savedCascades = urp.shadowCascadeCount; urp.shadowDistance = sd; urp.shadowCascadeCount = sc; }
                var probes = transform.Find("LakeReflectionProbes");
                if (probes != null)
                {
                    foreach (Transform c in probes)
                    {
                        bool on = SkiViewQuality.Current == SkiViewQuality.Preset.High
                            || (SkiViewQuality.Current == SkiViewQuality.Preset.Med && c.name.StartsWith("CourseProbe"));
                        c.gameObject.SetActive(on);
                    }
                }
            }
            LastKept = keep.Count; LastTotal = all.Length;
            Debug.Log($"[SkiView] lake detail tier {tier}: {keep.Count}/{all.Length} plant instances kept (far keep {farKeep:0.00}, plants within {plantBand:0} m)");
        }
    }
}
