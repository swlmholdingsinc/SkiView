using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SkiView
{
    /// <summary>r6 native-resolution guard. Root cause of the r5b blocky WebGL frames: WebGL + iPhone default to the "Mobile"
    /// quality level (QualitySettings m_PerPlatformDefaultQuality WebGL: 0 / iPhone: 0) whose Mobile_RPAsset had
    /// m_RenderScale 0.8, and the WebGL template clamped devicePixelRatio to 1.5. This forces renderScale 1.0 + MSAA +
    /// anisotropic filtering at boot on every platform, and only drops resolution if FPS stays below 28 for more than 4 s
    /// (never during boot / the first 12 s, never in batchmode/headless). ?rs=0.5..1 overrides; ?dynres=0 disables the fallback.</summary>
    public class SkiViewResolution : MonoBehaviour
    {
        const float MIN_FPS = 28f, SUSTAIN = 4f, WARMUP = 12f;
        // r6: desktop/WebGL never drops below 0.85; mobile may step 1.0 -> 0.85 -> 0.75
        static readonly float[] STEPS_DESKTOP = { 1.0f, 0.92f, 0.85f };
        static readonly float[] STEPS_MOBILE = { 1.0f, 0.85f, 0.75f };
        float[] steps = STEPS_DESKTOP;
        int step; float lowFor, smoothDt = 1f / 60f; bool dynamic = true;
        // r12 pclow (Justin JUSTIN-PCLOW-IGPU-LOOK-RULING.md 7f75055a): PC-L = desktop + preset Low. Everything else = r11 exactly. Decisions live in SkiPcLowCore.
        static SkiViewResolution inst; bool desktop, pcLow; int pcLowExplicit = -1; float rsOverride = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<SkiViewResolution>() != null) return;
            var go = new GameObject("SkiViewResolution"); DontDestroyOnLoad(go); go.AddComponent<SkiViewResolution>();
        }

        void Start()
        {
            bool mobile = Application.isMobilePlatform;
            bool webgl = Application.platform == RuntimePlatform.WebGLPlayer;
            desktop = !mobile && !webgl; inst = this;
            pcLowExplicit = SkiPcLowCore.ParseExplicit(System.Environment.GetEnvironmentVariable("SKIVIEW_PCLOW"), SkiViewArgs.Get("pclow"));
            pcLow = WantPcLow();   // false unless: desktop, preset Low, master on, SKIVIEW_PCLOW not 0, and the PCLow quality level exists
            steps = pcLow ? SkiPcLowCore.StepsPcLow : (mobile ? STEPS_MOBILE : STEPS_DESKTOP);
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            Texture.SetGlobalAnisotropicFilteringLimits(mobile ? 4 : 8, 16);
            // r6 High default = 1.0; Low/Med floors on desktop browsers 0.85 / 0.92
            float rs = 1f;
            var preset = SkiViewQuality.Current;
            if (preset == SkiViewQuality.Preset.Med) rs = mobile ? 0.92f : 0.92f;
            else if (preset == SkiViewQuality.Preset.Low) rs = mobile ? 0.85f : (pcLow ? SkiPcLowCore.PcLowStartScale : 0.85f);
            string a = SkiViewArgs.Get("rs");
            if (!string.IsNullOrEmpty(a) && float.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) { rs = Mathf.Clamp(v, 0.5f, 1f); dynamic = false; rsOverride = rs; }
            if (SkiViewArgs.Get("dynres") == "0" || Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) dynamic = false;
            // Prefer PC quality + MSAA 4 on desktop High; Mobile MSAA 2.
            // Rank #3 (RANK3-POLICY.md 9be051b9): WebGL is not PC. Do not call SetQualityLevel("PC")
            // for WebGL (that inherited FourBones) and do not keep the 1.2 lodBias floor on WebGL.
            // MSAA / aniso / renderScale / dynres are unchanged.
            if (!mobile && !webgl && QualitySettings.names != null)
            {
                SelectLevel(SkiPcLowCore.LevelName(pcLow));
                if (pcLow && QualitySettings.renderPipeline == null)   // the PCLow level has no pipeline asset (asset diff half-applied): back to r11 PC
                {
                    pcLow = false; SelectLevel(SkiPcLowCore.LevelPc); steps = STEPS_DESKTOP;
                    if (rsOverride < 0f) rs = SkiPcLowCore.PresetScale((int)preset, false);
                    Debug.LogWarning("[SkiView] pclow: level PCLow has no render pipeline asset, using PC (r11)");
                }
                QualitySettings.lodBias = Mathf.Max(QualitySettings.lodBias, 1.2f);   // desktop only; WebGL no longer gets this floor
            }
            Apply(rs, mobile ? 2 : SkiPcLowCore.Msaa(false, pcLow));
            step = SkiPcLowCore.StartStep(steps, rs, pcLow);   // r6 fix: the fallback only ever steps DOWN from where it started (PC-L; every tier only if AlignFallbackAllTiers)
            SkiViewQuality.Changed -= OnQualityChanged; SkiViewQuality.Changed += OnQualityChanged;
            SkiViewQualityTierApplier.ApplyRank3LodBones();
            SkiViewQuality.Changed -= SkiViewQualityTierApplier.ApplyRank3LodBones;
            SkiViewQuality.Changed += SkiViewQualityTierApplier.ApplyRank3LodBones;
            Debug.Log($"[SkiView] r6 resolution: renderScale={rs:0.00} msaa={(mobile ? 2 : SkiPcLowCore.Msaa(false, pcLow))} aniso=ForceEnable dynamicFallback={dynamic} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} preset={preset} pcLow={(pcLow ? 1 : 0)}");
        }

        // ---- r12 pclow --------------------------------------------------------------------------------------------------------------------------------
        bool WantPcLow()
        {
            if (!desktop) return false;
            return SkiPcLowCore.IsPcLow(SkiR12Defaults.Master, SkiPcLowCore.PC, (int)SkiViewQuality.Current, pcLowExplicit) && HasLevel(SkiPcLowCore.LevelPcLow);
        }
        static bool HasLevel(string name)
        {
            var n = QualitySettings.names; if (n == null) return false;
            for (int i = 0; i < n.Length; i++) if (n[i] == name) return true;
            return false;
        }
        static void SelectLevel(string name)
        {
            var n = QualitySettings.names; if (n == null) return;
            for (int i = 0; i < n.Length; i++) if (n[i] == name) { QualitySettings.SetQualityLevel(i, true); return; }
        }
        void OnQualityChanged() { Reconcile(); }
        /// <summary>The preset can change at runtime (UI). Keep level, scale, MSAA and the fallback table in step ONLY for PC-L transitions; a High <-> Med change does nothing, as in r11.</summary>
        void Reconcile()
        {
            if (!desktop || QualitySettings.names == null) return;
            string cur = QualitySettings.names[QualitySettings.GetQualityLevel()];
            if (cur != SkiPcLowCore.LevelPc && cur != SkiPcLowCore.LevelPcLow) return;   // a hand-picked Mobile level (editor) is left alone
            bool want = WantPcLow();
            if (want == pcLow && cur == SkiPcLowCore.LevelName(want)) return;
            pcLow = want;
            SelectLevel(SkiPcLowCore.LevelName(pcLow));
            QualitySettings.lodBias = Mathf.Max(QualitySettings.lodBias, 1.2f);
            SkiViewQualityTierApplier.ApplyRank3LodBones();   // SetQualityLevel resets the bone and LOD settings this call re-applies
            float rs = rsOverride >= 0f ? rsOverride : SkiPcLowCore.PresetScale((int)SkiViewQuality.Current, pcLow);
            steps = pcLow ? SkiPcLowCore.StepsPcLow : STEPS_DESKTOP; step = SkiPcLowCore.StartStep(steps, rs, pcLow); lowFor = 0f;
            Apply(rs, SkiPcLowCore.Msaa(false, pcLow));
            Debug.Log($"[SkiView] pclow reconcile: level={QualitySettings.names[QualitySettings.GetQualityLevel()]} renderScale={rs:0.00} msaa={SkiPcLowCore.Msaa(false, pcLow)} pcLow={(pcLow ? 1 : 0)}");
        }
        /// <summary>For the quality-level control in the UI (optional hook): after SetQualityLevel, put a High/Med run back on PC and a Low run on PCLow.</summary>
        public static void ReassertLevel() { if (inst != null) inst.Reconcile(); }

        static void Apply(float rs, int msaa = -1)
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = rs;
                urp.upscalingFilter = UpscalingFilterSelection.Linear;
                if (msaa > 0) urp.msaaSampleCount = msaa;
            }
        }

        void Update()
        {
            if (!dynamic) return;
            float dt = Time.unscaledDeltaTime; if (dt <= 0f || dt > 0.5f) return;   // ignore load hitches / tab switches
            smoothDt = Mathf.Lerp(smoothDt, dt, 0.1f);
            if (Time.realtimeSinceStartup < WARMUP) return;
            if (1f / smoothDt < MIN_FPS) lowFor += dt; else lowFor = 0f;
            if (lowFor > SUSTAIN && step < steps.Length - 1)
            {
                step++; lowFor = 0f; Apply(steps[step]);
                Debug.Log($"[SkiView] r6 dynamic fallback: sustained <{MIN_FPS} fps, renderScale -> {steps[step]:0.00}");
            }
        }
    }
}
