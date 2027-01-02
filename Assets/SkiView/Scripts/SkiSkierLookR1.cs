// skier-realism-r1 (Colin, Dec 11 2026, CT): skin micro-roughness / micro-normal / warm wrap / spray-band wetness on SkiView/HumanSkin,
// matte neoprene on the URP Lit vests. Look only: never touches SkierSim, BoatPath, wake, scoring or SkiViewQuality.Spray.
// Kill switch: env SKIVIEW_SKIERLOOK_R1=0 (or CLI -skierlook_r1 0) -> this component is never added, _R1On stays at its shader default 0
// and the vests keep their ApplyVest6h values = exact dev16 output. One load-time log line: "[SkiView] skierlook-r1 ...".
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    [DefaultExecutionOrder(10010)]   // after SkinUnify6d2n (10002), which rewrites _Wetness every LateUpdate; we never write _Wetness
    public sealed class SkiSkierLookR1 : MonoBehaviour
    {
        // ---- tuned values (CPU port: analysis/skin_port_r1.out) ----------------------------------------------------------------------
        public const float RoughDry = 0.56f, SpecGain = 0.70f, MicroScale = 620f, MicroStr = 0.10f, FaceMicroStr = 0.05f, TermGain = 0.22f;
        public static readonly Vector4 Wrap = new Vector4(0.00f, 0.14f, 0.22f, 0f);
        public const float BodyIdleWetScale = 0.15f, FaceIdleWetScale = 0.10f, BandWet = 0.75f, BandTopM = 0.42f, BandFadeM = 0.30f;
        public const float VestSmoothSlider = 0.78f;   // x Nora MaskMS.A (p50 0.26 -> 0.20, p95 0.38 -> 0.30)
        public const float VestFSmooth = 0.22f;        // F vest: M MaskMS on F UVs is a mismatch -> constant, mask off
        public const float VestBump = 1.0f;            // ApplyVest6h 0.5 halved the neoprene grain

        static int on = -1;
        public static bool On
        {
            get
            {
                if (on >= 0) return on == 1;
                string v = System.Environment.GetEnvironmentVariable("SKIVIEW_SKIERLOOK_R1");
                var args = System.Environment.GetCommandLineArgs();
                for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-skierlook_r1") v = args[i + 1];
                on = (v == "0" || v == "off" || v == "false") ? 0 : 1;
                return on == 1;
            }
        }

        static readonly int P_R1On = Shader.PropertyToID("_R1On"), P_RoughDry = Shader.PropertyToID("_R1RoughDry"), P_SpecGain = Shader.PropertyToID("_R1SpecGain"),
            P_MicroScale = Shader.PropertyToID("_R1MicroScale"), P_MicroStr = Shader.PropertyToID("_R1MicroStr"), P_Wrap = Shader.PropertyToID("_R1Wrap"),
            P_TermGain = Shader.PropertyToID("_R1TermGain"), P_BodyWetScale = Shader.PropertyToID("_R1BodyWetScale"), P_BandWet = Shader.PropertyToID("_R1BandWet"),
            P_WetTopM = Shader.PropertyToID("_R1WetTopM"), P_WetFadeM = Shader.PropertyToID("_R1WetFadeM"), P_WaterY = Shader.PropertyToID("_R1WaterY"),
            P_Smoothness = Shader.PropertyToID("_Smoothness"), P_Metallic = Shader.PropertyToID("_Metallic"), P_BumpScale = Shader.PropertyToID("_BumpScale");

        readonly HashSet<int> done = new HashSet<int>();
        readonly HashSet<int> skinMatIds = new HashSet<int>();
        readonly List<Renderer> bodyR = new List<Renderer>();
        readonly List<Renderer> scanR = new List<Renderer>(64);
        readonly List<Material> scanM = new List<Material>(8);
        float nextScan, waterY; bool haveY, logged;
        int nSkin, nFace, nVestM, nVestF; bool vestFMask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!On) { Debug.Log("[SkiView] skierlook-r1 OFF (SKIVIEW_SKIERLOOK_R1=0): dev16 skin + vest"); return; }
            SceneManager.sceneLoaded += (s, m) => Attach();
            Attach();
        }

        static void Attach()
        {
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null || g.GetComponent<SkiSkierLookR1>() != null) return;
            var c = g.gameObject.AddComponent<SkiSkierLookR1>();
            c.hideFlags = HideFlags.DontSave;
        }

        void LateUpdate()
        {
            var g = GetComponent<SkiViewGame>();
            if (g == null || g.skier == null) return;
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; Scan(g); }
            // Water line under the skier = lowest point of the skin renderers (the feet sit in the bindings at the water surface).
            float y = float.MaxValue;
            for (int i = 0; i < bodyR.Count; i++) { var r = bodyR[i]; if (r != null && r.enabled && r.gameObject.activeInHierarchy) y = Mathf.Min(y, r.bounds.min.y); }
            if (y < float.MaxValue) { waterY = haveY ? Mathf.Lerp(waterY, y, 1f - Mathf.Exp(-Time.deltaTime * 6f)) : y; haveY = true; }
            Shader.SetGlobalFloat(P_WaterY, haveY ? waterY : -1000f);
        }

        void Scan(SkiViewGame g)
        {
            bodyR.Clear();
            bool vestFound = false;
            scanR.Clear();
            g.skier.GetComponentsInChildren(true, scanR);
            for (int ri = 0; ri < scanR.Count; ri++)
            {
                var r = scanR[ri];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                scanM.Clear(); r.GetSharedMaterials(scanM);
                bool skinHere = false;
                for (int i = 0; i < scanM.Count; i++)
                {
                    var m = scanM[i]; if (m == null || m.shader == null) continue;
                    int mid = m.GetInstanceID();
                    if (skinMatIds.Contains(mid)) { skinHere = true; continue; }
                    if (done.Contains(mid)) { vestFound = true; continue; }
                    if (IsHumanSkin(m)) { skinHere = true; Skin(m); }
                    else if (m.name.StartsWith("M_125_Vest")) { vestFound = true; Vest(m); }
                }
                if (skinHere) bodyR.Add(r);
            }
            if (!vestFound)
            {
                scanR.Clear();
                if (g.skier != null) g.skier.GetComponentsInChildren(true, scanR);
                for (int ri = 0; ri < scanR.Count; ri++)
                {
                    var r = scanR[ri] as SkinnedMeshRenderer; if (r == null) continue;
                    scanM.Clear(); r.GetSharedMaterials(scanM);
                    for (int i = 0; i < scanM.Count; i++) if (scanM[i] != null && scanM[i].name.StartsWith("M_125_Vest")) Vest(scanM[i]);
                }
            }
            if (!logged && nSkin > 0)
            {
                logged = true;
                Debug.Log("[SkiView] skierlook-r1 ON (SKIVIEW_SKIERLOOK_R1) skin=" + nSkin + " face=" + nFace + " roughDry=" + RoughDry.ToString("0.00", Inv) + " specGain=" + SpecGain.ToString("0.00", Inv)
                    + " micro=" + MicroScale.ToString("0", Inv) + "x" + MicroStr.ToString("0.00", Inv) + "/face " + FaceMicroStr.ToString("0.00", Inv) + " termAbs=" + Wrap.x.ToString("0.00", Inv) + "/" + Wrap.y.ToString("0.00", Inv) + "/" + Wrap.z.ToString("0.00", Inv)
                    + " term=" + TermGain.ToString("0.00", Inv) + " band=" + BandTopM.ToString("0.00", Inv) + "+" + BandFadeM.ToString("0.00", Inv) + "m wet=" + BandWet.ToString("0.00", Inv)
                    + " idle body x" + BodyIdleWetScale.ToString("0.00", Inv) + " face x" + FaceIdleWetScale.ToString("0.00", Inv)
                    + " | vestM=" + nVestM + " smooth=" + VestSmoothSlider.ToString("0.00", Inv) + "xMaskMS.A bump=" + VestBump.ToString("0.0", Inv) + " vestF=" + nVestF + (vestFMask ? " smooth=" + VestSmoothSlider.ToString("0.00", Inv) + "xF-MaskMS.A (dedicated map)" : " smooth=" + VestFSmooth.ToString("0.00", Inv) + " (mask off)")
                    + " waterY=" + (haveY ? waterY.ToString("0.00", Inv) : "pending"));
            }
        }

        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        static Shader humanSkinSh;
        static bool IsHumanSkin(Material m)
        {
            if (m == null || m.shader == null) return false;
            if (humanSkinSh == null) humanSkinSh = Shader.Find("SkiView/HumanSkin");
            return humanSkinSh != null ? m.shader == humanSkinSh : m.shader.name == "SkiView/HumanSkin";
        }

        void Skin(Material m)
        {
            if (!m.HasProperty(P_R1On) || !done.Add(m.GetInstanceID())) return;
            bool face = m.name.IndexOf("OSPREY_Skin", System.StringComparison.OrdinalIgnoreCase) >= 0 || m.name.StartsWith("MH_") || m.name.IndexOf("Face", System.StringComparison.OrdinalIgnoreCase) >= 0 || m.name.IndexOf("Head", System.StringComparison.OrdinalIgnoreCase) >= 0;
            m.SetFloat(P_R1On, 1f); m.SetFloat(P_RoughDry, RoughDry); m.SetFloat(P_SpecGain, SpecGain); m.SetFloat(P_MicroScale, MicroScale); m.SetFloat(P_MicroStr, face ? FaceMicroStr : MicroStr);   // face/head (MH_*, OSPREY, Face/Head) 0.05, body 0.10
            m.SetVector(P_Wrap, Wrap); m.SetFloat(P_TermGain, TermGain); m.SetFloat(P_BodyWetScale, face ? FaceIdleWetScale : BodyIdleWetScale);
            m.SetFloat(P_BandWet, BandWet); m.SetFloat(P_WetTopM, BandTopM); m.SetFloat(P_WetFadeM, BandFadeM);
            skinMatIds.Add(m.GetInstanceID());
            nSkin++; if (face) nFace++;
        }

        void Vest(Material m)
        {
            if (!done.Add(m.GetInstanceID())) return;
            var fMask = m.name.StartsWith("M_125_Vest_F") ? m.GetTexture("_MetallicGlossMap") : null;
            if (fMask != null && fMask.name.IndexOf("Vest_F_MaskMS", System.StringComparison.Ordinal) >= 0)
            {   // dev17 (Diego, per Nora DIEGO-APPLY-gear step 3 / COORD item 6): dedicated F MaskMS f9def5ec is bound by BuildVestF8 -> same slider as M, temporary 0.22 constant dropped
                if (m.HasProperty(P_Smoothness)) m.SetFloat(P_Smoothness, VestSmoothSlider);
                nVestF++; vestFMask = true;
            }
            else if (m.name.StartsWith("M_125_Vest_F"))
            {
                m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetTexture("_MetallicGlossMap", null);
                if (m.HasProperty(P_Metallic)) m.SetFloat(P_Metallic, 0f);
                if (m.HasProperty(P_Smoothness)) m.SetFloat(P_Smoothness, VestFSmooth);
                nVestF++;
            }
            else
            {
                if (m.HasProperty(P_Smoothness)) m.SetFloat(P_Smoothness, VestSmoothSlider);
                nVestM++;
            }
            if (m.HasProperty(P_BumpScale) && m.GetTexture("_BumpMap") != null) m.SetFloat(P_BumpScale, VestBump);
        }
    }
}
