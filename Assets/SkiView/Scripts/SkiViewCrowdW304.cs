using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>w3dev3 (Diego): places Holly's W3-04 tournament crowd around w3crowd_cluster_* anchors and nf_crowd_anchor_* empties.
    /// Kill switch: -crowd 0 / SKIVIEW_CROWD=0. Phone-L: the crowd root is disabled (brief).</summary>
    [DefaultExecutionOrder(10050)]
    public class SkiViewCrowdW304 : MonoBehaviour
    {
        static SkiViewCrowdW304 live;
        readonly List<Object> owned = new List<Object>();
        Material mat; int n; readonly Dictionary<Mesh, float> scales = new Dictionary<Mesh, float>();
        public static bool Enabled
        {
            get
            {
                string a = SkiViewArgs.Get("crowd") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_CROWD");
                return a == null || !(a == "0" || a == "off" || a == "false" || a == "no");
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { live = null; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init() { SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene; OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
        static void OnScene(Scene s, LoadSceneMode m)
        {
            if (SkiViewWave2Lakes.LakeOf(s.name) == null) return;   // lake scenes only (not the boot scene)
            if (!Enabled) { Debug.Log("[SkiView] crowd OFF lake=" + SkiViewWave2Lakes.LakeOf(s.name)); return; }
            if (live != null) return;
            if (Application.isMobilePlatform && SkiViewQuality.Current == SkiViewQuality.Preset.Low) { Debug.Log("[SkiView] crowd Phone-L culled"); return; }
            var go = new GameObject("SkiViewCrowdW304") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, s);
            var c = go.AddComponent<SkiViewCrowdW304>(); live = c; c.Build(s);
        }
        static readonly string[] Spec = { "W3_04_Spec_Standing_Relaxed_M", "W3_04_Spec_Standing_Cheering_F", "W3_04_Spec_Standing_Cheering_M", "W3_04_Spec_SeatedChair_M", "W3_04_Spec_SeatedChair_F", "W3_04_Spec_DockSeated_Clapping" };
        static readonly Color[] Tints = {
            new Color(1f,1f,1f), new Color(0.92f,0.95f,1f), new Color(1f,0.92f,0.85f), new Color(0.85f,0.95f,0.9f),
            new Color(1f,0.85f,0.85f), new Color(0.9f,0.9f,1f), new Color(1f,1f,0.88f), new Color(0.88f,1f,0.95f)
        };
        void Build(Scene s)
        {
            mat = Resources.Load<Material>("SkiViewCrowd/M_W3_04_CrowdAtlas");
            if (mat == null) { Debug.LogWarning("[SkiView] crowd: missing M_W3_04_CrowdAtlas"); return; }
            var models = new Dictionary<string, Mesh[]>(); scales.Clear();
            foreach (var id in Spec)
            {
                var go = Resources.Load<GameObject>("SkiViewCrowd/" + id); if (go == null) { Debug.LogWarning("[SkiView] crowd missing " + id); continue; }
                var lod = new Mesh[3];
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    for (int i = 0; i < 3; i++) if (mf.name.EndsWith("_LOD" + i) && mf.sharedMesh != null) lod[i] = mf.sharedMesh;
                if (lod[0] != null) { models[id] = lod; float sc = 1f; foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (mf.name.EndsWith("_LOD0")) { sc = mf.transform.lossyScale.x; break; } scales[lod[0]] = sc; }
            }
            if (models.Count == 0) { Debug.LogWarning("[SkiView] crowd: 0 models"); return; }
            var anchors = new List<Transform>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t != null && t.gameObject.scene == s && (t.name.StartsWith("w3crowd_cluster_") || t.name.StartsWith("nf_crowd_anchor_"))) anchors.Add(t);
            anchors.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            int seed = 211 + s.name.GetHashCode();
            foreach (var a in anchors)
            {
                bool row = a.name.StartsWith("nf_crowd_anchor_");
                int count = row ? 5 : 10;
                for (int i = 0; i < count; i++)
                {
                    float u = (i - (count - 1) * 0.5f) * (row ? 0.85f : 1.05f);
                    float v = row ? 0f : ((i % 2) - 0.5f) * 0.9f;
                    Vector3 pos = a.position + a.right * u + a.forward * v;
                    float yaw = a.eulerAngles.y + Hash(seed + i * 17 + a.GetInstanceID()) * 40f - 20f;
                    int pick = Mathf.Abs(HashI(seed + i * 31 + a.GetInstanceID())) % Spec.Length;
                    if (!row && pick == Spec.Length - 1) pick = Mathf.Abs(HashI(seed + i * 59 + a.GetInstanceID())) % (Spec.Length - 1);   // w3dev4 (Justin): no DockSeated on flat shore/lawn clusters (legs sank into grass) -> standing or lawn-chair
                    string id = Spec[pick];
                    if (!models.TryGetValue(id, out var lod)) continue;
                    Spawn(s, lod, pos, yaw, Tints[Mathf.Abs(HashI(seed + i * 47)) % Tints.Length], Hash(seed + i * 13 + a.GetInstanceID()) * 6.28f);
                }
            }
            // tournament judges / starter when those kits are in the scene
            PlaceOne(s, models, "tour_judges_tower", new Vector3(0.6f, 0.45f, 1.4f), "W3_04_Judge_Seated_Clipboard", 0f);
            PlaceOne(s, models, "tour_judges_tower", new Vector3(-0.7f, 0f, 1.2f), "W3_04_Judge_Standing_Binoculars", 8f);
            PlaceOne(s, models, "tour_start_dock", new Vector3(0.5f, 0f, 1.0f), "W3_04_Official_Dock_FlagStarter", 0f);
            Debug.Log("[SkiView] crowd ON lake=" + SkiViewWave2Lakes.LakeOf(s.name) + " instances=" + n + " anchors=" + anchors.Count + " models=" + models.Count + " meshScale=" + (scales.Count > 0 ? string.Join(",", new List<float>(scales.Values).ConvertAll(x => x.ToString("0.###"))) : "-") + " draws~=" + (n > 0 ? Spec.Length : 0));
            enabled = false;
        }
        void PlaceOne(Scene s, Dictionary<string, Mesh[]> models, string marker, Vector3 local, string id, float yawOff)
        {
            Transform m = null;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t != null && t.gameObject.scene == s && t.name.Contains(marker)) { m = t; break; }
            if (m == null || !models.TryGetValue(id, out var lod)) return;
            Vector3 pos = m.TransformPoint(local); float yaw = m.eulerAngles.y + yawOff;
            Spawn(s, lod, pos, yaw, Color.white, 0.7f);
        }
        void Spawn(Scene s, Mesh[] lod, Vector3 pos, float yaw, Color tint, float phase)
        {
            var go = new GameObject("CrowdFig"); SceneManager.MoveGameObjectToScene(go, s); owned.Add(go);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f)); if (lod[0] != null && scales.TryGetValue(lod[0], out var gs) && gs > 0f) go.transform.localScale = Vector3.one * gs;
            var rs = new List<Renderer>[3]; for (int i = 0; i < 3; i++) rs[i] = new List<Renderer>();
            for (int i = 0; i < 3; i++)
            {
                if (lod[i] == null) continue;
                var c = new GameObject("LOD" + i); c.transform.SetParent(go.transform, false);
                c.AddComponent<MeshFilter>().sharedMesh = lod[i];
                var r = c.AddComponent<MeshRenderer>(); r.shadowCastingMode = i == 2 ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                int phBucket = Mathf.Clamp(Mathf.FloorToInt(phase * 8f), 0, 7); float bPhase = (phBucket + 0.5f) / 8f;
                r.sharedMaterial = SrpVariantMaterialCache.GetOrCreate(mat, "crowd_" + SrpVariantMaterialCache.ColorKey(tint) + "_" + phBucket, m => { if (m.HasProperty("_CrowdTint")) m.SetColor("_CrowdTint", tint); if (m.HasProperty("_CrowdPhase")) m.SetFloat("_CrowdPhase", bPhase); });
                rs[i].Add(r);
            }
            var lg = go.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.25f, rs[0].ToArray()), new LOD(0.08f, rs[1].ToArray()), new LOD(0.015f, rs[2].ToArray()) });
            lg.RecalculateBounds(); n++;
        }
        static float Hash(int x) { unchecked { uint u = (uint)x; u ^= u >> 16; u *= 0x7feb352du; u ^= u >> 15; u *= 0x846ca68bu; u ^= u >> 16; return (u & 0xffffff) / 16777215f; } }
        static int HashI(int x) { unchecked { uint u = (uint)x; u ^= u >> 16; u *= 0x7feb352du; u ^= u >> 15; return (int)u; } }
        void OnDestroy() { if (live == this) live = null; foreach (var o in owned) if (o != null) Destroy(o); owned.Clear(); }
    }
}
