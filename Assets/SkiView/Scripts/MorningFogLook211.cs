using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// 211 morning fog ToD (Colin, 19 Nov 2026): "Early morning fog", a time-of-day preset the player picks in Run Setup on
    /// Cedar Bend (UI/SkiViewUI.TimeOfDay.cs, saved as SkiView_CedarMorning). Off by default: the lake's own daytime is the normal look.
    /// The lakes that offer it are listed in TimeOfDayPresets; every other lake, known or not, is never touched.
    /// The lake's own sun, ambient, fog and haze are read when the preset switches on and written back exactly when it switches off;
    /// the skybox, reflection cube and lake Volume are never written. The change shows at once, no scene reload.
    /// Order of precedence: -svfogm off, -svfogm on / force=1, an explicit -weather kind (it owns sun, sky and fog), the player's preset.
    ///
    /// Cheap stock URP path only: RenderSettings Exponential fog (same family as
    /// SunsetLook211) plus a runtime grade Volume. No heavy URP volumetrics, no custom
    /// fog shader, no writes to venue.json / Volume.asset / SkiViewLake_cedarbend.unity.
    /// Backdrop _HazeColor is retinted by property block (never the shared .mat).
    ///
    /// CLI: -svfogm off | -svfogm on | -svfogm force=1,key=1,grade=1,fog=1,den=0.002,el=11,az=113.1,sat=8,postex=0.1
    /// Logs [MorningFog211] attached / ON / OFF.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class MorningFogLook211 : MonoBehaviour
    {
        // ---------------------------------------------------------------- tunables (ballpark; A/B from CLI / first caps)
        // Sun: venue az 113.1 already ESE (morning). Drop elev 48.3 → 11°; ~4200 K, softer than sunset 1.8 / 2700 K.
        public static float ElevDeg = 11f, SunAz = 113.1f, SunIntensity = 1.25f, ShadowStrength = 0.55f, BlendTime = 0.7f;
        public static Color SunColor = new Color(0.90f, 0.93f, 1f).gamma;   // cool early-morning sun; the old 4200 K key put an orange cast on the whole frame
        public static Color AmbSky = new Color(0.50f, 0.58f, 0.74f);
        public static Color AmbEquator = new Color(0.62f, 0.66f, 0.70f);     // cool mist horizon, not a warm sunset band
        public static Color AmbGround = new Color(0.22f, 0.24f, 0.20f);
        // Fog: cool morning mist, not sunset peach (0.85, 0.55, 0.35). Exp 0.002 ≈ 3 % at 15 m, 45 % at 300 m.
        public static Color FogColor = new Color(0.80f, 0.81f, 0.85f);
        public static float FogDensity = 0.002f;
        public static FogMode FogModeOn = FogMode.Exponential;

        public static bool Enabled = true, KeyOn = true, GradeOn = true, FogOn = true, ForceOn = false;   // Enabled = the preset is available (-svfogm off removes it); ForceOn = on whatever the player picked
        public static float GradeSaturation = 8f, GradePostExposure = 0.10f, GradeContrast = 8f;

        public static MorningFogLook211 Instance { get; private set; }
        public bool IsOn => active;
        int hazeStepApplied = -1;
        static readonly string[] mfogKeys = {
            "mfog_0","mfog_1","mfog_2","mfog_3","mfog_4","mfog_5","mfog_6","mfog_7","mfog_8","mfog_9","mfog_10",
            "mfog_11","mfog_12","mfog_13","mfog_14","mfog_15","mfog_16","mfog_17","mfog_18","mfog_19","mfog_20"
        };

        static int presetCache = -1;
        /// <summary>The player's choice, saved. False (the lake's normal look) until they pick the fog.</summary>
        public static bool PresetOn
        {
            get { if (presetCache < 0) presetCache = PlayerPrefs.GetInt(TimeOfDayPresets.MorningFogPref, 0) != 0 ? 1 : 0; return presetCache == 1; }
            set { presetCache = value ? 1 : 0; PlayerPrefs.SetInt(TimeOfDayPresets.MorningFogPref, presetCache); PlayerPrefs.Save(); }
        }
        public float Weight => w;

        SkiViewGame game;
        bool active, baselineTaken, started;
        float w;
        Volume vol; VolumeProfile prof;
        Renderer[] hazeR;

        Quaternion bSunRot; Color bSunCol; float bSunI, bSunShadow;
        AmbientMode bAmbMode; Color bSky, bEq, bGr; float bAmbI;
        bool bFog; FogMode bFogMode; Color bFogCol; float bFogDen;
        Color[] bHaze; float[] bHazeDen; Material[] bHazeMat;
        // BackdropHaze has its own exp2 density. Left at the lake's clear-day value the hills (from 860 m) stay sharper than the fogged trees in front of them.
        const float HazeDensityOn = 0.0015f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            ParseArgs();
            SceneManager.sceneLoaded -= OnSceneLoaded; SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }
        static void OnSceneLoaded(Scene s, LoadSceneMode m) => Attach();

        /// <summary>Lakes that offer the preset only (TimeOfDayPresets). Safe to call repeatedly. Returns null on every other lake.</summary>
        public static MorningFogLook211 Attach()
        {
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null || !TimeOfDayPresets.HasMorningFog(g.lakeId)) return null;
            var c = g.GetComponent<MorningFogLook211>();
            if (c == null) c = g.gameObject.AddComponent<MorningFogLook211>();
            c.hideFlags = HideFlags.DontSave;
            c.game = g; c.Setup();
            return c;
        }

        static void ParseArgs()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] != "-svfogm") continue;
                string v = a[i + 1].ToLowerInvariant();
                if (v == "off") { Enabled = false; ForceOn = false; continue; }
                if (v == "on") { Enabled = true; ForceOn = true; continue; }
                foreach (var kv in v.Split(','))
                {
                    var p = kv.Split('='); if (p.Length != 2) continue;
                    float f; bool isFloat = float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f);
                    bool on = p[1] != "0";
                    switch (p[0])
                    {
                        case "key": KeyOn = on; break;
                        case "grade": GradeOn = on; break;
                        case "fog": FogOn = on; break;
                        case "force": ForceOn = on; if (on) Enabled = true; break;
                        case "on": Enabled = on; if (on) ForceOn = true; break;
                        case "den": case "density": if (isFloat) FogDensity = f; break;
                        case "el": if (isFloat) ElevDeg = f; break;
                        case "az": if (isFloat) SunAz = f; break;
                        case "int": if (isFloat) SunIntensity = f; break;
                        case "sat": if (isFloat) GradeSaturation = f; break;
                        case "postex": if (isFloat) GradePostExposure = f; break;
                        case "contrast": if (isFloat) GradeContrast = f; break;
                    }
                }
            }
            Debug.Log($"[MorningFog211] switches enabled={Enabled} key={KeyOn} grade={GradeOn} fog={FogOn} force={ForceOn} den={FogDensity} el={ElevDeg} az={SunAz} sat={GradeSaturation} postex={GradePostExposure} contrast={GradeContrast}");
        }

        void Setup()
        {
            Instance = this; presetCache = -1;
            Debug.Log($"[MorningFog211] attached lake={game.lakeId} available={Enabled} preset={PresetOn} force={ForceOn}");
        }

        void MakeVolume()
        {
            if (vol == null)
            {
                prof = ScriptableObject.CreateInstance<VolumeProfile>(); prof.name = "MorningFog211Grade (runtime)";
                var ca = prof.Add<ColorAdjustments>(true);
                ca.saturation.Override(GradeSaturation); ca.contrast.Override(GradeContrast); ca.postExposure.Override(GradePostExposure);
                ca.colorFilter.Override(Color.white);   // was warm (1, 0.98, 0.96): it worked against the cool morning sun
                var bl = prof.Add<Bloom>(false);
                bl.threshold.Override(1.2f); bl.intensity.Override(0.14f); bl.scatter.Override(0.65f);
                bl.tint.Override(Color.white);
                bl.highQualityFiltering.Override(false); bl.downscale.Override(BloomDownscaleMode.Quarter); bl.maxIterations.Override(4);
                var tm = prof.Add<Tonemapping>(true);
                tm.mode.Override(TonemappingMode.Neutral);
                var go = new GameObject("MorningFog211Grade") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                vol = go.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 100f; vol.weight = 0f; vol.sharedProfile = prof;
            }
        }

        void TakeBaseline()
        {
            var sun = RenderSettings.sun;
            if (sun != null) { bSunRot = sun.transform.rotation; bSunCol = sun.color; bSunI = sun.intensity; bSunShadow = sun.shadowStrength; }
            bAmbMode = RenderSettings.ambientMode; bSky = RenderSettings.ambientSkyColor; bEq = RenderSettings.ambientEquatorColor; bGr = RenderSettings.ambientGroundColor; bAmbI = RenderSettings.ambientIntensity;
            bFog = RenderSettings.fog; bFogMode = RenderSettings.fogMode; bFogCol = RenderSettings.fogColor; bFogDen = RenderSettings.fogDensity;
            var hz = new System.Collections.Generic.List<Renderer>(); var hc = new System.Collections.Generic.List<Color>(); var hd = new System.Collections.Generic.List<float>(); var hm = new System.Collections.Generic.List<Material>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m = SrpVariantMaterialCache.ResolveBase(r.sharedMaterial);
                if (m == null || !m.HasProperty("_HazeColor")) continue;
                hz.Add(r); hm.Add(m);
                hc.Add(m.GetColor("_HazeColor"));
                hd.Add(m.HasProperty("_FogDensity") ? m.GetFloat("_FogDensity") : 0f);
            }
            hazeR = hz.ToArray(); bHaze = hc.ToArray(); bHazeDen = hd.ToArray(); bHazeMat = hm.ToArray();
            baselineTaken = true;
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            if (!gameObject.scene.isLoaded || !baselineTaken || w <= 0f) return;   // scene going away (the next lake's RenderSettings are not ours to write), or nothing to undo
            active = false; w = 0f; Apply();
        }

        void OnDestroy()
        {
            if (vol != null) Object.DestroyImmediate(vol.gameObject);
            if (prof != null) Object.DestroyImmediate(prof);
        }

        string Reason() => TimeOfDayPresets.MorningFogReason(Enabled, ForceOn, SkiViewWeather.ExplicitKindActive, PresetOn);

        void LateUpdate()
        {
            if (game == null || !Application.isPlaying) return;
            string why = Reason();
            bool want = why != null;
            if (want != active)
            {
                active = want;
                if (want && w <= 0f) { TakeBaseline(); MakeVolume(); }   // read now, not at load, so switching off gives back exactly what was showing
                Debug.Log($"[MorningFog211] {(active ? "ON" : "OFF")} reason={(why ?? "off")} t={Time.time:0.00}");
            }
            float dt = Time.unscaledDeltaTime;
            float target = active ? 1f : 0f;
            float nw = Mathf.MoveTowards(w, target, dt / Mathf.Max(0.01f, BlendTime));
            if (!started) { started = true; nw = target; }   // the lake opens in the chosen look, no blend on the first frame
            if (nw != w || (active && hazeStepApplied < 0)) { w = nw; Apply(); }
            else if (active) ApplyLightsOnly();
        }

        void Apply()
        {
            var sun = RenderSettings.sun;
            float k = KeyOn ? w : 0f;
            if (sun != null)
            {
                if (KeyOn && k > 0f)
                {
                    // Project convention (SKIVIEW-UNITY-LAKE-LIGHTING-PASS): pitch = sunEl, yaw = sunAz+180.
                    var morningRot = Quaternion.Euler(ElevDeg, SunAz + 180f, 0f);
                    sun.transform.rotation = Quaternion.Slerp(bSunRot, morningRot, k);
                }
                else sun.transform.rotation = bSunRot;
                sun.color = Color.Lerp(bSunCol, SunColor, k);
                sun.intensity = Mathf.Lerp(bSunI, SunIntensity, k);
                sun.shadowStrength = Mathf.Lerp(bSunShadow, ShadowStrength, k);
            }
            RenderSettings.ambientMode = bAmbMode == AmbientMode.Skybox && k > 0f ? AmbientMode.Trilight : bAmbMode;
            RenderSettings.ambientSkyColor = Color.Lerp(bSky, AmbSky, k);
            RenderSettings.ambientEquatorColor = Color.Lerp(bEq, AmbEquator, k);
            RenderSettings.ambientGroundColor = Color.Lerp(bGr, AmbGround, k);
            RenderSettings.ambientIntensity = Mathf.Lerp(bAmbI, 1f, k);

            float f = FogOn ? w : 0f;
            RenderSettings.fog = bFog || f > 0f;
            RenderSettings.fogColor = Color.Lerp(bFogCol, FogColor, f);
            if (f >= 0.5f) { RenderSettings.fogMode = FogModeOn; RenderSettings.fogDensity = Mathf.Lerp(FogDensity * 0.5f, FogDensity, (f - 0.5f) * 2f); }
            else { RenderSettings.fogMode = bFogMode; RenderSettings.fogDensity = bFogDen; RenderSettings.fog = bFog; }

            ApplyHaze(f);
            if (vol != null) { vol.weight = GradeOn ? w : 0f; vol.enabled = vol.weight > 0f; }
        }

        void ApplyLightsOnly()
        {
            var sun = RenderSettings.sun;
            float k = KeyOn ? w : 0f;
            if (sun != null)
            {
                if (KeyOn && k > 0f)
                {
                    var morningRot = Quaternion.Euler(ElevDeg, SunAz + 180f, 0f);
                    sun.transform.rotation = Quaternion.Slerp(bSunRot, morningRot, k);
                }
                else sun.transform.rotation = bSunRot;
                sun.color = Color.Lerp(bSunCol, SunColor, k);
                sun.intensity = Mathf.Lerp(bSunI, SunIntensity, k);
                sun.shadowStrength = Mathf.Lerp(bSunShadow, ShadowStrength, k);
            }
            RenderSettings.ambientMode = bAmbMode == AmbientMode.Skybox && k > 0f ? AmbientMode.Trilight : bAmbMode;
            RenderSettings.ambientSkyColor = Color.Lerp(bSky, AmbSky, k);
            RenderSettings.ambientEquatorColor = Color.Lerp(bEq, AmbEquator, k);
            RenderSettings.ambientGroundColor = Color.Lerp(bGr, AmbGround, k);
            RenderSettings.ambientIntensity = Mathf.Lerp(bAmbI, 1f, k);
            float f = FogOn ? w : 0f;
            RenderSettings.fog = bFog || f > 0f;
            RenderSettings.fogColor = Color.Lerp(bFogCol, FogColor, f);
            if (f >= 0.5f) { RenderSettings.fogMode = FogModeOn; RenderSettings.fogDensity = Mathf.Lerp(FogDensity * 0.5f, FogDensity, (f - 0.5f) * 2f); }
            else { RenderSettings.fogMode = bFogMode; RenderSettings.fogDensity = bFogDen; RenderSettings.fog = bFog; }
            ApplyHaze(f);
            if (vol != null) { vol.weight = GradeOn ? w : 0f; vol.enabled = vol.weight > 0f; }
        }

        void ApplyHaze(float f)
        {
            if (hazeR == null) return;
            int step = Mathf.RoundToInt(Mathf.Clamp01(f) * 20f);
            if (step == hazeStepApplied) return;
            hazeStepApplied = step;
            for (int i = 0; i < hazeR.Length; i++)
            {
                if (hazeR[i] == null) continue;
                if (step <= 0) { hazeR[i].sharedMaterial = bHazeMat[i]; continue; }
                float fq = step / 20f; Color hcCol = Color.Lerp(bHaze[i], FogColor, fq); float fd = bHazeDen[i] > 0f ? Mathf.Lerp(bHazeDen[i], Mathf.Max(bHazeDen[i], HazeDensityOn), fq) : 0f;
                hazeR[i].sharedMaterial = SrpVariantMaterialCache.GetOrCreate(bHazeMat[i], mfogKeys[step], m => { m.SetColor("_HazeColor", hcCol); if (fd > 0f && m.HasProperty("_FogDensity")) m.SetFloat("_FogDensity", fd); });
            }
        }
    }
}
