using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// 211 morning fog ToD (Colin, 19 Nov 2026). Cedar Bend's normal look: a foggy early morning
    /// (lakeId == "cedarbend"). Home Ski View and every other lake are never touched.
    /// Cedar's authored daytime (venue + scene RenderSettings + Volume.asset) is the baseline this blends from;
    /// -svfogm off shows it. SkiViewWeather's default on Cedar Bend writes water only, so the two do not overlap;
    /// an explicit -weather kind owns sun, sky and fog, so this stands down for it unless -svfogm force=1.
    ///
    /// Cheap stock URP path only: RenderSettings Exponential fog (same family as
    /// SunsetLook211) plus a runtime grade Volume. No heavy URP volumetrics, no custom
    /// fog shader, no writes to venue.json / Volume.asset / SkiViewLake_cedarbend.unity.
    /// Backdrop _HazeColor is retinted by property block (never the shared .mat).
    ///
    /// CLI: -svfogm off | -svfogm force=1,key=1,grade=1,fog=1,den=0.002,el=11,az=113.1,sat=8,postex=0.1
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

        public static bool Enabled = true, KeyOn = true, GradeOn = true, FogOn = true, ForceOn = false;   // Cedar Bend ships as the foggy early-morning lake. -svfogm off restores the old daytime.
        public static float GradeSaturation = 8f, GradePostExposure = 0.10f, GradeContrast = 8f;

        public static MorningFogLook211 Instance { get; private set; }
        public bool IsOn => active;
        public float Weight => w;

        SkiViewGame game;
        bool active, baselineTaken;
        float w;
        Volume vol; VolumeProfile prof;
        MaterialPropertyBlock mpb; Renderer[] hazeR;

        Quaternion bSunRot; Color bSunCol; float bSunI, bSunShadow;
        AmbientMode bAmbMode; Color bSky, bEq, bGr; float bAmbI;
        bool bFog; FogMode bFogMode; Color bFogCol; float bFogDen;
        Color[] bHaze; float[] bHazeDen;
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

        /// <summary>Cedar Bend only. Safe to call repeatedly. Returns null on every other lake, including home skiview.</summary>
        public static MorningFogLook211 Attach()
        {
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null || g.lakeId != "cedarbend") return null;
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
            Instance = this;
            if (!baselineTaken) TakeBaseline();
            if (vol == null)
            {
                prof = ScriptableObject.CreateInstance<VolumeProfile>(); prof.name = "MorningFog211Grade (runtime)";
                var ca = prof.Add<ColorAdjustments>(true);
                ca.saturation.Override(GradeSaturation); ca.contrast.Override(GradeContrast); ca.postExposure.Override(GradePostExposure);
                ca.colorFilter.Override(Color.white);   // was warm (1, 0.98, 0.96): it worked against the cool morning sun
                var bl = prof.Add<Bloom>(true);
                bl.threshold.Override(1.2f); bl.intensity.Override(0.14f); bl.scatter.Override(0.65f);
                bl.tint.Override(Color.white);
                bl.highQualityFiltering.Override(false); bl.downscale.Override(BloomDownscaleMode.Quarter); bl.maxIterations.Override(4);
                var tm = prof.Add<Tonemapping>(true);
                tm.mode.Override(TonemappingMode.Neutral);
                var go = new GameObject("MorningFog211Grade") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                vol = go.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 100f; vol.weight = 0f; vol.sharedProfile = prof;
            }
            Debug.Log($"[MorningFog211] attached lake={game.lakeId} haze={(hazeR != null ? hazeR.Length : 0)} tonemap=Neutral enabled={Enabled}");
        }

        void TakeBaseline()
        {
            var sun = RenderSettings.sun;
            if (sun != null) { bSunRot = sun.transform.rotation; bSunCol = sun.color; bSunI = sun.intensity; bSunShadow = sun.shadowStrength; }
            bAmbMode = RenderSettings.ambientMode; bSky = RenderSettings.ambientSkyColor; bEq = RenderSettings.ambientEquatorColor; bGr = RenderSettings.ambientGroundColor; bAmbI = RenderSettings.ambientIntensity;
            bFog = RenderSettings.fog; bFogMode = RenderSettings.fogMode; bFogCol = RenderSettings.fogColor; bFogDen = RenderSettings.fogDensity;
            var hz = new System.Collections.Generic.List<Renderer>(); var hc = new System.Collections.Generic.List<Color>(); var hd = new System.Collections.Generic.List<float>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m != null && m.HasProperty("_HazeColor")) { hz.Add(r); hc.Add(m.GetColor("_HazeColor")); hd.Add(m.HasProperty("_FogDensity") ? m.GetFloat("_FogDensity") : 0f); }
            }
            hazeR = hz.ToArray(); bHaze = hc.ToArray(); bHazeDen = hd.ToArray();
            baselineTaken = true;
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            if (!baselineTaken || (!active && w <= 0f)) return;   // never ran: do not overwrite another writer with the baseline
            active = false; w = 0f; Apply(force: true);
        }

        void OnDestroy()
        {
            if (vol != null) Object.DestroyImmediate(vol.gameObject);
            if (prof != null) Object.DestroyImmediate(prof);
        }

        string Reason()
        {
            if (!Enabled) return null;
            if (ForceOn) return "force";
            if (SkiViewWeather.ExplicitKindActive) return null;
            return "cedar-morning";   // one foggy early-morning lake
        }

        void LateUpdate()
        {
            if (game == null || !Application.isPlaying) return;
            string why = Reason();
            bool want = why != null;
            if (want != active)
            {
                active = want;
                Debug.Log($"[MorningFog211] {(active ? "ON" : "OFF")} reason={(why ?? "off")} t={Time.time:0.00}");
            }
            float dt = Time.unscaledDeltaTime;
            float target = active ? 1f : 0f;
            float nw = Mathf.MoveTowards(w, target, dt / Mathf.Max(0.01f, BlendTime));
            if (nw != w || active) { w = nw; Apply(force: false); }
        }

        public void Snap(bool on)
        {
            if (!baselineTaken) TakeBaseline();
            Enabled = on; ForceOn = on; active = on; w = on ? 1f : 0f;
            Debug.Log($"[MorningFog211] {(on ? "ON" : "OFF")} reason=snap");
            Apply(force: true);
        }

        void Apply(bool force)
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

            if (hazeR != null)
                for (int i = 0; i < hazeR.Length; i++)
                {
                    if (hazeR[i] == null) continue;
                    if (f <= 0f) { hazeR[i].SetPropertyBlock(null); continue; }
                    mpb ??= new MaterialPropertyBlock(); hazeR[i].GetPropertyBlock(mpb); mpb.SetColor("_HazeColor", Color.Lerp(bHaze[i], FogColor, f)); if (bHazeDen[i] > 0f) mpb.SetFloat("_FogDensity", Mathf.Lerp(bHazeDen[i], Mathf.Max(bHazeDen[i], HazeDensityOn), f)); hazeR[i].SetPropertyBlock(mpb);
                }

            if (vol != null) vol.weight = GradeOn ? w : 0f;
        }
    }
}
