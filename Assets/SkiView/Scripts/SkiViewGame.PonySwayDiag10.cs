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
        SkinnedMeshRenderer[] smrs;
        readonly System.Collections.Generic.List<Material> matBuf = new System.Collections.Generic.List<Material>(8);
        readonly System.Text.StringBuilder mats = new System.Text.StringBuilder(256);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (!Enabled) return; var go = new GameObject("SkiPonySwayDiag10"); go.hideFlags = HideFlags.HideAndDontSave; DontDestroyOnLoad(go); go.AddComponent<SkiPonySwayDiag10>(); }
        void LateUpdate()
        {
            if (!Enabled) return;
            Vector4 v = Shader.GetGlobalVector(ID); float mm = new Vector3(v.x, v.y, v.z).magnitude * 1000f; if (mm > maxMm) maxMm = mm;
            if (++n % 30 != 0) return;
            if (smrs == null) smrs = FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None);
            mats.Length = 0;
            for (int ri = 0; ri < smrs.Length; ri++)
            {
                var r = smrs[ri];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                matBuf.Clear();
                r.GetSharedMaterials(matBuf);
                for (int mi = 0; mi < matBuf.Count; mi++)
                {
                    var m = matBuf[mi];
                    if (m != null && m.name.Contains("Hair_Cards") && m.HasProperty("_PonySway"))
                    {
                        mats.Append(' ').Append(r.name).Append(":_PonySway=").Append(m.GetFloat("_PonySway").ToString("0")).Append(",_PonyWeightSrc=");
                        if (m.HasProperty("_PonyWeightSrc")) mats.Append(m.GetFloat("_PonyWeightSrc").ToString("0")); else mats.Append("na");
                    }
                }
            }
#if UNITY_EDITOR
            Debug.Log("[SkiView] ponydiag10 f=" + n + " disp_mm=" + mm.ToString("0.000") + " max_mm=" + maxMm.ToString("0.000") + mats);
#endif
        }
    }
}
#endif
