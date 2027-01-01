using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Cedarbend perf (Colin, PROPOSAL, Dec 10 2026). Visual-side only: touches tree prototype renderers' shadow mode and,
    /// opt-in, the planar reflection camera's tree draw distance. Never touches TerrainCollider, heights, SkierSim, BoatPath,
    /// wake or scoring.
    ///
    /// Cause: Cedarbend's terrain carries 91,662 tree instances; 77,936 of them use the older Environment prefabs
    /// (DouglasFir/_B, WesternRedCedar/_B, CanopyFill, RedAlder, BigleafMaple, ...) whose LODGroups cast shadows on EVERY LOD,
    /// with LOD1 kept down to 0.15% screen height. Every other lake uses the vegetation-pack prefabs (LOD2/LOD3 shadow OFF;
    /// harrowpond 45 such instances, villaserena/saltwhite/gulfwind 0). Tree distance 2400 m covers the whole 1600 m terrain,
    /// and on PC High nothing is thinned (LakeDetail returns early on tier 0 High), so the far forest goes through
    /// shadow-caster culling for 4 cascades on the main camera AND again for the planar reflection camera (renderShadows on PC).
    ///
    /// Fix A (default ON where it applies): on terrains with at least MinInstances instances on "shadow-on-every-LOD" prototypes,
    /// swap each such prototype for a hidden runtime clone whose LOD index >= FirstTrimLod renderers do not cast shadows
    /// (same rule the vegetation pack already ships with). LOD0 shadows, meshes, materials, positions and colours are unchanged.
    /// On every other lake the trigger is not met and nothing changes. Kill switch: -treeshadowtrim 0 or SKIVIEW_TREESHADOWTRIM=0.
    ///
    /// Fix B (default OFF, needs Justin's look call): -refltreedist &lt;m&gt; caps terrain.treeDistance only while the
    /// PlanarReflectionCamera renders (restored right after), so the mirror stops culling the far forest.
    ///
    /// Timing: -treecostlog 1 logs main-thread ms (ProfilerRecorder, works in Release players) averaged over 5 s windows.
    /// All logs are developer logs only; nothing is player-visible.
    /// </summary>
    public static class LakeTreeShadowTrim
    {
        public const int DefaultMinInstances = 20000, DefaultFirstTrimLod = 1;
        static bool hooked; static Transform cloneRoot;
        static readonly Dictionary<GameObject, GameObject> clones = new Dictionary<GameObject, GameObject>();
        static float reflTreeDist; static Terrain reflTerrain; static float savedTreeDist = -1f;

        public static bool Enabled
        {
            get
            {
                string a = SkiViewArgs.Get("treeshadowtrim") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_TREESHADOWTRIM");
                return a == null || !(a == "0" || a == "off" || a == "false" || a == "no");
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { hooked = false; cloneRoot = null; clones.Clear(); reflTerrain = null; savedTreeDist = -1f; reflTreeDist = 0f; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (hooked) return; hooked = true;
            SceneManager.sceneLoaded += (s, m) => ApplyAll(s.name);
            ApplyAll(SceneManager.GetActiveScene().name);   // the first scene loads before this hook exists
            reflTreeDist = SkiViewArgs.F("refltreedist", 0f);
            if (reflTreeDist > 0f)
            {
                RenderPipelineManager.beginCameraRendering += BeginCam; RenderPipelineManager.endCameraRendering += EndCam;
                Debug.Log($"[SkiView] refltreedist ON: planar reflection tree distance capped at {reflTreeDist:0} m (main camera unchanged)");
            }
            if (SkiViewArgs.On("treecostlog")) new GameObject("TreeCostLog") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<LakeTreeCostLog>();
        }

        static void ApplyAll(string scene)
        {
            var terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
            if (terrains.Length == 0) return;
            if (!Enabled) { Debug.Log($"[SkiView] treeshadowtrim OFF (kill switch) scene={scene}"); return; }
            int minN = SkiViewArgs.I("treeshadowtrimmin", DefaultMinInstances), firstLod = Mathf.Max(1, SkiViewArgs.I("treeshadowtrimlod", DefaultFirstTrimLod));
            foreach (var t in terrains) Apply(t, scene, minN, firstLod);
        }

        /// <summary>Pure rule, unit-testable: a prototype qualifies when it has 2+ LODs and every LOD casts shadows.</summary>
        public static bool ShadowOnEveryLod(int lodCount, bool[] lodCastsShadow)
        {
            if (lodCount < 2 || lodCastsShadow == null || lodCastsShadow.Length < lodCount) return false;
            for (int i = 0; i < lodCount; i++) if (!lodCastsShadow[i]) return false;
            return true;
        }

        static bool[] LodShadowFlags(LODGroup g, out int lodCount)
        {
            var lods = g.GetLODs(); lodCount = lods.Length; var f = new bool[lodCount];
            for (int i = 0; i < lodCount; i++)
                foreach (var r in lods[i].renderers) if (r != null && r.shadowCastingMode != ShadowCastingMode.Off) { f[i] = true; break; }
            return f;
        }

        static void Apply(Terrain terrain, string scene, int minN, int firstLod)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var td = terrain.terrainData; if (td == null) return;
            var protos = td.treePrototypes; if (protos == null || protos.Length == 0) return;
            var qualifies = new bool[protos.Length];
            for (int i = 0; i < protos.Length; i++)
            {
                var p = protos[i].prefab; if (p == null) continue;
                var g = p.GetComponent<LODGroup>(); if (g == null) continue;
                qualifies[i] = ShadowOnEveryLod(g.lodCount, LodShadowFlags(g, out _));
            }
            var counts = new int[protos.Length]; int total = td.treeInstanceCount, hit = 0;
            var inst = td.treeInstances;
            for (int i = 0; i < inst.Length; i++) { int k = inst[i].prototypeIndex; if (k >= 0 && k < counts.Length) counts[k]++; }
            for (int i = 0; i < protos.Length; i++) if (qualifies[i]) hit += counts[i];
            if (hit < minN)
            {
                Debug.Log($"[SkiView] treeshadowtrim skip scene={scene} trees={total} shadowEveryLod={hit} (< {minN}): unchanged");
                return;
            }
#if UNITY_EDITOR
            // never write the source asset in play mode: work on a runtime copy (same pattern as LakeDetail.Apply). Collider untouched.
            if (!td.name.Contains("(runtime)") && !td.name.Contains("(tier")) { var c = Object.Instantiate(td); c.name = td.name + " (runtime)"; terrain.terrainData = td = c; protos = td.treePrototypes; }
#endif
            if (cloneRoot == null)
            {
                var root = new GameObject("TreeShadowTrimProtos") { hideFlags = HideFlags.HideAndDontSave };
                root.SetActive(false);   // clones are prototypes only; an inactive parent keeps them from drawing at the origin
                Object.DontDestroyOnLoad(root); cloneRoot = root.transform;
            }
            int swapped = 0, renderersOff = 0;
            for (int i = 0; i < protos.Length; i++)
            {
                if (!qualifies[i] || counts[i] == 0) continue;
                var src = protos[i].prefab;
                if (!clones.TryGetValue(src, out var cl) || cl == null)
                {
                    cl = Object.Instantiate(src, cloneRoot, false); cl.name = src.name; clones[src] = cl;
                    var lods = cl.GetComponent<LODGroup>().GetLODs();
                    for (int l = firstLod; l < lods.Length; l++)
                        foreach (var r in lods[l].renderers) if (r != null && r.shadowCastingMode != ShadowCastingMode.Off) { r.shadowCastingMode = ShadowCastingMode.Off; renderersOff++; }
                }
                protos[i].prefab = cl; swapped++;
            }
            td.treePrototypes = protos; td.RefreshPrototypes(); terrain.Flush();
            sw.Stop();
            Debug.Log($"[SkiView] treeshadowtrim ON scene={scene} trees={total} shadowEveryLod={hit} protosSwapped={swapped} renderersShadowOff={renderersOff} lod>={firstLod} applyMs={sw.Elapsed.TotalMilliseconds:0.0} (LOD0 shadows kept; collider/heights untouched)");
        }

        static void BeginCam(ScriptableRenderContext c, Camera cam)
        {
            if (cam == null || cam.name != "PlanarReflectionCamera") return;
            if (reflTerrain == null) reflTerrain = Terrain.activeTerrain;
            if (reflTerrain == null || savedTreeDist >= 0f) return;
            savedTreeDist = reflTerrain.treeDistance; reflTerrain.treeDistance = Mathf.Min(savedTreeDist, reflTreeDist);
        }
        static void EndCam(ScriptableRenderContext c, Camera cam)
        {
            if (savedTreeDist < 0f) return;
            if (reflTerrain != null) reflTerrain.treeDistance = savedTreeDist;
            savedTreeDist = -1f;
        }
    }

    /// <summary>-treecostlog 1: main-thread / render-thread ms over 5 s windows (Release-safe ProfilerRecorder). Log only.</summary>
    public class LakeTreeCostLog : MonoBehaviour
    {
        ProfilerRecorder main, render, gc; float t0; int frames; double mainSum, renderSum; long gcSum;
        void OnEnable()
        {
            main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            render = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 15);
            gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 15);
            t0 = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject);
        }
        void OnDisable() { main.Dispose(); render.Dispose(); gc.Dispose(); }
        void Update()
        {
            if (main.Valid) mainSum += main.LastValue * 1e-6; if (render.Valid) renderSum += render.LastValue * 1e-6; if (gc.Valid) gcSum += gc.LastValue; frames++;
            float t = Time.realtimeSinceStartup; if (t - t0 < 5f || frames == 0) return;
            var tr = Terrain.activeTerrain;
            Debug.Log($"[SkiView] treecost scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} trim={(LakeTreeShadowTrim.Enabled ? 1 : 0)} frames={frames} fps={frames / (t - t0):0.0} mainMs={(main.Valid ? (mainSum / frames).ToString("0.00") : "n/a")} renderMs={(render.Valid ? (renderSum / frames).ToString("0.00") : "n/a")} gcBytesPerFrame={(gc.Valid ? (gcSum / frames).ToString() : "n/a")} trees={(tr != null && tr.terrainData != null ? tr.terrainData.treeInstanceCount : 0)}");
            t0 = t; frames = 0; mainSum = renderSum = 0; gcSum = 0;
        }
    }
}
