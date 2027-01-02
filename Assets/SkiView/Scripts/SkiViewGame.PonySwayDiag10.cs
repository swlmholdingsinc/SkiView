#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;
namespace SkiView
{
    // dev10 Diego (Dev/Editor builds only, log-only, no render/sim change): every 30 frames log the hair-cards material floats
    // (_PonySway, _PonyWeightSrc) and the magnitude of the global spring offset _SkiPonySway written by Mh12PonySwayTick.
    public class SkiPonySwayDiag10 : MonoBehaviour
    {
        public static bool Enabled = false;
        static readonly int ID = Shader.PropertyToID("_SkiPonySway");
        int n; float maxMm;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (!Enabled) return; var go = new GameObject("SkiPonySwayDiag10"); go.hideFlags = HideFlags.HideAndDontSave; DontDestroyOnLoad(go); go.AddComponent<SkiPonySwayDiag10>(); }
        void LateUpdate()
        {
            if (!Enabled) return;
            Vector4 v = Shader.GetGlobalVector(ID); float mm = new Vector3(v.x, v.y, v.z).magnitude * 1000f; if (mm > maxMm) maxMm = mm;
            if (++n % 30 != 0) return;
            string mats = "";
            foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.Contains("Hair_Cards") && m.HasProperty("_PonySway"))
                        mats += " " + r.name + ":_PonySway=" + m.GetFloat("_PonySway").ToString("0") + ",_PonyWeightSrc=" + (m.HasProperty("_PonyWeightSrc") ? m.GetFloat("_PonyWeightSrc").ToString("0") : "na");
            }
            Debug.Log("[SkiView] ponydiag10 f=" + n + " disp_mm=" + mm.ToString("0.000") + " max_mm=" + maxMm.ToString("0.000") + mats);
        }
    }
}
#endif
