using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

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
        // v3 Low / Phone-L GPU fix pack: Phone-L = Android + preset Low (level MobileLow, scale 0.60 -> 0.50, MSAA off). PC-L and Phone-L also get camera SMAA Low, once per camera instance.
        // v3.1 lowaa fix: the camera watch never gives up. aaPending = check on the next Update (set on Start / preset change / sceneLoaded); otherwise a watched run checks every AA_POLL frames, so a camera that shows up late
        // (boot scene, slow lake load, menu) or is swapped inside the same scene still gets SMAA Low. Steady state on the same camera: 1 Camera.main + 1 GetInstanceID per AA_POLL frames, no GetComponent, no allocation.
        bool android, phoneLow, smaaFlag = true, aaWant, aaPending, aaWatch, aaHave; int phoneLowExplicit = -1, aaPoll, lastAppliedCamId; UniversalAdditionalCameraData aaData; AntialiasingMode aaSavedMode; AntialiasingQuality aaSavedQuality;
        const int AA_POLL = 20;   // frames between camera checks while watching (15-30)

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
            desktop = !mobile && !webgl; inst = this; android = Application.platform == RuntimePlatform.Android;
            pcLowExplicit = SkiPcLowCore.ParseExplicit(System.Environment.GetEnvironmentVariable("SKIVIEW_PCLOW"), SkiViewArgs.Get("pclow"));
            phoneLowExplicit = SkiPcLowCore.ParseExplicit(System.Environment.GetEnvironmentVariable("SKIVIEW_PHONELOW"), SkiViewArgs.Get("phonelow"));
            smaaFlag = SkiPcLowCore.ParseSmaa(System.Environment.GetEnvironmentVariable("SKIVIEW_LOWAA"), SkiViewArgs.Get("lowaa"));
            pcLow = WantPcLow();   // false unless: desktop, preset Low, master on, SKIVIEW_PCLOW not 0, and the PCLow quality level exists
            phoneLow = WantPhoneLow();   // false unless: Android, preset Low, master on, SKIVIEW_PHONELOW not 0, and the MobileLow quality level exists
            steps = pcLow ? SkiPcLowCore.StepsPcLow : (phoneLow ? SkiPcLowCore.StepsPhoneLow : (mobile ? STEPS_MOBILE : STEPS_DESKTOP));
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            Texture.SetGlobalAnisotropicFilteringLimits(mobile ? 4 : 8, 16);
            // r6 High default = 1.0; Low/Med floors on desktop browsers 0.85 / 0.92
            float rs = 1f;
            var preset = SkiViewQuality.Current;
            if (preset == SkiViewQuality.Preset.Med) rs = mobile ? 0.92f : 0.92f;
            else if (preset == SkiViewQuality.Preset.Low) rs = mobile ? (phoneLow ? SkiPcLowCore.PhoneLowStartScale : 0.85f) : (pcLow ? SkiPcLowCore.PcLowStartScale : 0.85f);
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
            if (android && phoneLow)
            {
                SelectLevel(SkiPcLowCore.LevelMobileLow);   // clone of Mobile: same lodBias / skinWeights / vsync / terrain fields; own pipeline asset (MSAA 0, shadows 80 m / 1024)
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;   // SetQualityLevel resets it to the level's Enable; the r11 phone path kept ForceEnable
                if (QualitySettings.renderPipeline == null)   // the MobileLow level has no pipeline asset (asset diff half-applied): back to r11 Mobile
                {
                    phoneLow = false; SelectLevel(SkiPcLowCore.LevelMobile); QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable; steps = STEPS_MOBILE;
                    if (rsOverride < 0f) rs = SkiPcLowCore.PresetScale((int)preset, false);
                    Debug.LogWarning("[SkiView] phonelow: level MobileLow has no render pipeline asset, using Mobile (r11)");
                }
            }
            Apply(rs, SkiPcLowCore.Msaa(mobile, pcLow, phoneLow));
            step = SkiPcLowCore.StartStep(steps, rs, pcLow || phoneLow);   // r6 fix: the fallback only ever steps DOWN from where it started (PC-L; every tier only if AlignFallbackAllTiers)
            SkiViewQuality.Changed -= OnQualityChanged; SkiViewQuality.Changed += OnQualityChanged;
            SceneManager.sceneLoaded -= OnSceneLoaded; SceneManager.sceneLoaded += OnSceneLoaded;
            SetAaWanted();
            SkiViewQualityTierApplier.ApplyRank3LodBones();
            SkiViewQuality.Changed -= SkiViewQualityTierApplier.ApplyRank3LodBones;
            SkiViewQuality.Changed += SkiViewQualityTierApplier.ApplyRank3LodBones;
            Debug.Log($"[SkiView] r6 resolution: renderScale={rs:0.00} msaa={SkiPcLowCore.Msaa(mobile, pcLow, phoneLow)} aniso=ForceEnable dynamicFallback={dynamic} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} preset={preset} pcLow={(pcLow ? 1 : 0)} phoneLow={(phoneLow ? 1 : 0)} lowAa={(aaWant ? "smaaLow" : "scene")}");
        }

        // ---- r12 pclow --------------------------------------------------------------------------------------------------------------------------------
        bool WantPcLow()
        {
            if (!desktop) return false;
            return SkiPcLowCore.IsPcLow(SkiR12Defaults.Master, SkiPcLowCore.PC, (int)SkiViewQuality.Current, pcLowExplicit) && HasLevel(SkiPcLowCore.LevelPcLow);
        }
        bool WantPhoneLow()
        {
            if (!android) return false;
            return SkiPcLowCore.IsPhoneLow(SkiR12Defaults.Master, SkiPcLowCore.Android, (int)SkiViewQuality.Current, phoneLowExplicit) && HasLevel(SkiPcLowCore.LevelMobileLow);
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
            if (QualitySettings.names == null) return;
            if (android) { ReconcilePhone(); return; }
            if (!desktop) return;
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
            SetAaWanted();
        }
        /// <summary>Phone twin of Reconcile: acts ONLY on a Phone-L transition (Low <-> Med/High on Android); a Med <-> High change does nothing, as in r11. iOS / WebGL never get here.</summary>
        void ReconcilePhone()
        {
            string cur = QualitySettings.names[QualitySettings.GetQualityLevel()];
            if (cur != SkiPcLowCore.LevelMobile && cur != SkiPcLowCore.LevelMobileLow) return;
            bool want = WantPhoneLow();
            if (want == phoneLow && cur == SkiPcLowCore.LevelNameMobile(want)) return;
            phoneLow = want;
            SelectLevel(SkiPcLowCore.LevelNameMobile(phoneLow));
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            SkiViewQualityTierApplier.ApplyRank3LodBones();   // SetQualityLevel resets the bone and LOD settings this call re-applies
            float rs = rsOverride >= 0f ? rsOverride : SkiPcLowCore.PresetScale((int)SkiViewQuality.Current, false, phoneLow);
            steps = phoneLow ? SkiPcLowCore.StepsPhoneLow : STEPS_MOBILE; step = SkiPcLowCore.StartStep(steps, rs, phoneLow); lowFor = 0f;
            Apply(rs, SkiPcLowCore.Msaa(true, false, phoneLow));
            Debug.Log($"[SkiView] phonelow reconcile: level={QualitySettings.names[QualitySettings.GetQualityLevel()]} renderScale={rs:0.00} msaa={SkiPcLowCore.Msaa(true, false, phoneLow)} phoneLow={(phoneLow ? 1 : 0)}");
            SetAaWanted();
        }

        // ---- v3 camera post-AA: MSAA is off on PC-L / Phone-L, so the main camera gets SMAA Low (the scene ships FXAA + AA quality High). Set once per camera; restored if the run leaves Low. ----
        void SetAaWanted()
        {
            aaWant = SkiPcLowCore.WantSmaa(pcLow, phoneLow, smaaFlag);
            aaWatch = aaWant || aaHave; if (aaWatch) aaPending = true;
        }
        void OnSceneLoaded(Scene s, LoadSceneMode m)   // a new lake scene brings a new camera with the scene's own FXAA: forget the old one and check the new camera right now
        {
            lastAppliedCamId = 0;   // aaData / aaHave are kept: if the same camera survives the load, its saved scene values stay the restore target; a different camera clears them in TryAa (aaData != d)
            if (!aaWant) { aaWatch = false; return; }
            aaWatch = true; aaPending = true; TryAa();
        }
        void OnDestroy() { SceneManager.sceneLoaded -= OnSceneLoaded; }
        void TryAa()
        {
            var cam = Camera.main; if (cam == null) return;   // no tagged main camera yet (boot scene): keep watching, never give up
            int id = cam.GetInstanceID();
            if (aaWant && id == lastAppliedCamId) { aaPending = false; return; }   // this camera instance already has SMAA Low: no GetComponent, no write, no log
            var d = cam.GetComponent<UniversalAdditionalCameraData>(); if (d == null) return;   // component added later: a later check picks it up
            aaPending = false;
            if (aaData != d) { aaData = d; aaHave = false; }
            if (aaWant)
            {
                if (!aaHave) { aaSavedMode = d.antialiasing; aaSavedQuality = d.antialiasingQuality; aaHave = true; }
                d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; d.antialiasingQuality = AntialiasingQuality.Low; lastAppliedCamId = id;
                Debug.Log("[SkiView] lowaa: camera " + cam.name + " SMAA Low (was " + aaSavedMode + "/" + aaSavedQuality + ")");
            }
            else if (aaHave)
            {
                d.antialiasing = aaSavedMode; d.antialiasingQuality = aaSavedQuality; aaHave = false; aaWatch = false; lastAppliedCamId = 0;
                Debug.Log("[SkiView] lowaa: camera " + cam.name + " restored to " + d.antialiasing + "/" + d.antialiasingQuality);
            }
            else aaWatch = false;   // not wanted and nothing saved to restore (e.g. left Low and the scene changed): stop watching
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
            if (aaWatch) { if (aaPending) TryAa(); else if (++aaPoll >= AA_POLL) { aaPoll = 0; TryAa(); } }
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
