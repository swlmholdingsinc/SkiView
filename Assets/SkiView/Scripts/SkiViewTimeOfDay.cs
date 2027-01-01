using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Wave 2 atmosphere r1 (Colin, PROPOSAL, Dec 11 2026): two artist presets that work on all 10 lakes, stock URP Lit + C# only.
    ///   Morning Glass: low dawn sun (6.5 deg) warm-cool key, glassy mirror water, low mist + horizon haze, soft cool sky fill, cool-gold skier rim.
    ///   Golden Hour:   low amber sun (12 deg) long warm key, broad golden glitter path, warm sky/horizon, deep cool shadow fill, warm skier rim.
    /// Select: -timeofday morning|golden|default  or  SKIVIEW_TIMEOFDAY=... (arg wins). Unset / default / off / 0 = no object, no write (bit-exact).
    /// Order: after r1.6 weather (10007), LakeWindyLook (10030) and wave2-lakes (10031); writes on the 2nd LateUpdate of the lake scene.
    ///  - r1.6 default (water-only glassy) path: this preset owns sun / sky / ambient / fog / Volume / haze; the r1.6 water instance stays unless Morning Glass replaces it.
    ///  - Explicit -weather &lt;kind&gt; / SV_WEATHER &lt;kind&gt; WINS: preset skipped, logged.
    ///  - Cedarbend (LakeWindyLook active): water is never touched, so it stays windy / no tree mirror under both presets; sun, sky, fog still follow the preset.
    /// Sun azimuth stays each lake's own (Justin r1.1 rule); only elevation, colour, intensity and shadows change. Never _Wake*, _SVW1*, _SVWind, _SunSpec, SkierSim,
    /// BoatPath, Kelvin or scoring. Shared Sky.mat / Volume.asset / water .mat are never dirtied (runtime copies, restored in OnDestroy).
    /// Player-facing names come only from DisplayName ("Morning Glass", "Golden Hour", "Lake Default"); internal ids are log-only.
    /// </summary>
    [DefaultExecutionOrder(10035)]
    public class SkiViewTimeOfDay : MonoBehaviour
    {
        public enum Preset { Default, MorningGlass, GoldenHour }
        public struct Spec
        {
            public float sunEl, sunIntensity, shadowStrength, skyExposure, fogDensity, postExposure, contrast, saturation, temperature, tint, rimIntensity, rimEl;
            public Color sunColor, skyTint, ambSky, ambEq, ambGround, fogColor, rimColor;
            public bool glassWater; public float sunSharpness; public Color reflTint;
        }
        /// <summary>Player-facing label. Clean English only.</summary>
        public static string DisplayName(Preset p) => p == Preset.MorningGlass ? "Morning Glass" : p == Preset.GoldenHour ? "Golden Hour" : "Lake Default";
        static string Id(Preset p) => p == Preset.MorningGlass ? "morning" : p == Preset.GoldenHour ? "golden" : "default";

        public static readonly Spec Morning = new Spec
        {
            sunEl = 6.5f, sunColor = new Color(1.00f, 0.84f, 0.68f), sunIntensity = 1.05f, shadowStrength = 0.55f,
            skyExposure = 0.92f, skyTint = new Color(0.47f, 0.49f, 0.54f),
            ambSky = new Color(0.46f, 0.54f, 0.68f), ambEq = new Color(0.58f, 0.57f, 0.58f), ambGround = new Color(0.17f, 0.17f, 0.18f),
            fogColor = new Color(0.70f, 0.73f, 0.78f), fogDensity = 0.00095f,   // w2dev2 (Justin): -40% density + deeper cool mist to keep PNW far-shore silhouettes crisp and remove milky water seam
            postExposure = 0.15f, contrast = 6f, saturation = -6f, temperature = -5f, tint = 2f,
            rimColor = new Color(0.90f, 0.86f, 0.74f), rimIntensity = 0.55f, rimEl = 18f,
            glassWater = true, sunSharpness = 2200f, reflTint = new Color(0.94f, 0.95f, 0.97f)
        };
        public static readonly Spec Golden = new Spec
        {
            sunEl = 12f, sunColor = new Color(1.00f, 0.70f, 0.40f), sunIntensity = 1.35f, shadowStrength = 0.72f,
            skyExposure = 1.00f, skyTint = new Color(0.56f, 0.50f, 0.43f),
            ambSky = new Color(0.36f, 0.42f, 0.58f), ambEq = new Color(0.62f, 0.50f, 0.40f), ambGround = new Color(0.16f, 0.13f, 0.11f),
            fogColor = new Color(0.86f, 0.70f, 0.52f), fogDensity = 0.0007f,
            postExposure = 0.05f, contrast = 12f, saturation = 6f, temperature = 14f, tint = 3f,
            rimColor = new Color(1.00f, 0.68f, 0.38f), rimIntensity = 0.85f, rimEl = 16f,
            glassWater = false, sunSharpness = 900f, reflTint = new Color(1.00f, 0.90f, 0.76f)
        };
        /// <summary>Biome fog multiplier (desert dry air, gulf humid, PNW valley mist). Everything else is shared so all lakes read as one game.</summary>
        public static float FogMul(string lake)
        {
            switch (lake)
            {
                case "saguaro": return 0.6f;
                case "gulfwind": case "saltwhite": case "marrowind": case "villaserena": return 0.85f;
                case "cedarbend": case "harrowpond": case "heronmarsh": case "tallpine": return 1.25f;
                default: return 1f;   // skiview home
            }
        }
        public static Spec For(Preset p, string lake)
        {
            var s = p == Preset.GoldenHour ? Golden : Morning;
            s.fogDensity *= FogMul(lake);
            return s;
        }

        public static Preset Parse(string arg, string env, out string src)
        {
            string raw = arg ?? env; src = arg != null ? "arg -timeofday" : env != null ? "env SKIVIEW_TIMEOFDAY" : "unset";
            string v = (raw ?? "").Trim().ToLowerInvariant().Replace("-", "").Replace("_", "");
            if (v == "morning" || v == "morningglass" || v == "glass" || v == "dawn") return Preset.MorningGlass;
            if (v == "golden" || v == "goldenhour" || v == "gold") return Preset.GoldenHour;
            return Preset.Default;
        }
        public static bool ExplicitWeather(string arg, string env)
        {
            string w = (arg ?? env ?? "").Trim().ToLowerInvariant();
            if (w.Length == 0 || w == "0" || w == "off" || w == "none" || w == "false") return false;
            foreach (var part in w.Split(',')) { var t = part.Trim(); int e = t.IndexOf('='); if (e >= 0) { string k = t.Substring(0, e); if (k != "state" && k != "weather") continue; t = t.Substring(e + 1); } if (t == "glassy" || t == "evening" || t == "overcast" || t == "rain") return true; }
            return false;
        }

        public static Preset Current { get; private set; }
        static SkiViewTimeOfDay live; static bool logged;
        string lake; Spec spec; int frames; bool applied;
        // saved authored state
        Light sun; Quaternion sunRot; Color sunCol; float sunInt, sunShadow, sunBias, sunNBias; LightShadows sunShadows;
        Material skySrc, skyInst; Color aSky, aEq, aGround; AmbientMode aMode; bool fogOn; FogMode fogMode; float fogDen; Color fogCol;
        Volume vol; VolumeProfile volAsset; Light rim;
        readonly List<(Renderer r, Material src, Material inst)> waterSwaps = new List<(Renderer, Material, Material)>();
        MaterialPropertyBlock mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { live = null; logged = false; Current = Preset.Default; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            string src; var p = Parse(SkiViewArgs.Get("timeofday"), System.Environment.GetEnvironmentVariable("SKIVIEW_TIMEOFDAY"), out src);
            Current = p;
            if (!logged) { logged = true; Debug.Log("[SkiView] wave2-atmo preset=" + Id(p) + " label=\"" + DisplayName(p) + "\" src=" + src + (p == Preset.Default ? " (no writes; bit-exact)" : "")); }
            if (p == Preset.Default) return;
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene; OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }
        static void OnScene(Scene s, LoadSceneMode m)
        {
            string id = SkiViewWave2Lakes.LakeOf(s.name); if (id == null || Current == Preset.Default) return;
            if (ExplicitWeather(SkiViewArgs.Get("weather"), System.Environment.GetEnvironmentVariable("SV_WEATHER")))
            { Debug.Log("[SkiView] wave2-atmo skipped lake=" + id + ": explicit -weather / SV_WEATHER wins"); return; }
            if (live != null) return;
            var go = new GameObject("SkiViewTimeOfDay") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, s);
            var c = go.AddComponent<SkiViewTimeOfDay>(); c.lake = id; c.spec = For(Current, id); live = c;
        }

        void LateUpdate()
        {
            frames++;
            if (frames == 2 && !applied) { Apply(); applied = true; SkiViewWave2Lakes.RefreshProbe(); }
            else if (applied && frames < 120) { foreach (var w in waterSwaps) if (w.r != null && w.r.sharedMaterial != w.inst) { ApplyWater(); break; } }
            else if (frames >= 120) enabled = false;
        }

        static bool Windy(string id) => LakeWindyLook.Lakes.ContainsKey(id) && LakeWindyLook.Enabled;

        void Apply()
        {
            sun = RenderSettings.sun;
            if (sun == null) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l != null && l.type == LightType.Directional) { sun = l; break; }
            float ownAz = 0f;
            if (sun != null)
            {
                sunRot = sun.transform.rotation; sunCol = sun.color; sunInt = sun.intensity; sunShadow = sun.shadowStrength; sunBias = sun.shadowBias; sunNBias = sun.shadowNormalBias; sunShadows = sun.shadows;
                Vector3 f = sun.transform.forward; if (f.x * f.x + f.z * f.z > 1e-6f) ownAz = Mathf.Repeat(Mathf.Atan2(-f.x, -f.z) * Mathf.Rad2Deg, 360f);
                sun.transform.rotation = Quaternion.LookRotation(-ToDir(spec.sunEl, ownAz), Vector3.up);
                sun.color = spec.sunColor; sun.intensity = spec.sunIntensity; sun.shadowStrength = spec.shadowStrength;
                sun.shadowBias = 0.03f; sun.shadowNormalBias = 0.28f;   // low sun (same as r1.6 for el <= 15)
            }
            skySrc = RenderSettings.skybox;
            if (skySrc != null)
            {
                skyInst = new Material(skySrc) { name = skySrc.name + " (wave2-atmo)", hideFlags = HideFlags.DontSave };
                if (skyInst.HasProperty("_Exposure")) skyInst.SetFloat("_Exposure", spec.skyExposure);
                if (skyInst.HasProperty("_Tint")) skyInst.SetColor("_Tint", spec.skyTint);
                RenderSettings.skybox = skyInst;
            }
            aMode = RenderSettings.ambientMode; aSky = RenderSettings.ambientSkyColor; aEq = RenderSettings.ambientEquatorColor; aGround = RenderSettings.ambientGroundColor;
            if (RenderSettings.ambientMode != AmbientMode.Skybox) RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = spec.ambSky; RenderSettings.ambientEquatorColor = spec.ambEq; RenderSettings.ambientGroundColor = spec.ambGround;
            fogOn = RenderSettings.fog; fogMode = RenderSettings.fogMode; fogDen = RenderSettings.fogDensity; fogCol = RenderSettings.fogColor;
            Color authoredFog = fogCol;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = spec.fogDensity; RenderSettings.fogColor = spec.fogColor;
            ApplyVolume(); ApplyHaze(ToDir(spec.sunEl, ownAz), authoredFog); ApplyRim(ownAz);
            bool windy = Windy(lake);
            if (!windy) ApplyWater();
            Debug.Log("[SkiView] wave2-atmo APPLY preset=" + Id(Current) + " lake=" + lake + " sunEl=" + F(spec.sunEl) + " sunAz=own " + F(ownAz) + " sunRGB=" + C(spec.sunColor) + " int=" + F(spec.sunIntensity) +
                      " amb=" + C(spec.ambSky) + "/" + C(spec.ambEq) + "/" + C(spec.ambGround) + " fog=" + spec.fogDensity.ToString("0.#####", CultureInfo.InvariantCulture) + " fogRGB=" + C(spec.fogColor) +
                      " exp=" + F(spec.postExposure) + " wb=" + F(spec.temperature) + " rim=" + (rim != null ? F(spec.rimIntensity) : "off") + " water=" + (windy ? "windy kept (no write)" : spec.glassWater ? "glass" : "golden-path") +
                      " volume=" + (vol != null ? vol.name : "none") + " (render-only; sim/wake/scoring untouched)");
        }
        static Vector3 ToDir(float el, float az) { el *= Mathf.Deg2Rad; az *= Mathf.Deg2Rad; return new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az)); }
        static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string C(Color c) => F(c.r) + "," + F(c.g) + "," + F(c.b);

        void ApplyVolume()
        {
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v == null || !v.isGlobal || v.priority >= 999f) continue;   // never LookFix prio-999
                if (vol == null || v.name == "PostVolume" || (vol.name != "PostVolume" && v.priority < vol.priority)) vol = v;
            }
            if (vol == null) return;
            volAsset = vol.sharedProfile; var prof = vol.profile; if (prof == null) return;   // .profile = runtime clone; asset untouched
            if (!prof.TryGet(out ColorAdjustments ca)) ca = prof.Add<ColorAdjustments>(true);
            ca.postExposure.Override(spec.postExposure); ca.contrast.Override(spec.contrast); ca.saturation.Override(spec.saturation);
            if (!prof.TryGet(out WhiteBalance wb)) wb = prof.Add<WhiteBalance>(true);
            wb.temperature.Override(spec.temperature); wb.tint.Override(spec.tint);
        }
        void ApplyHaze(Vector3 toSun, Color authoredFog)
        {
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var mat = r != null ? r.sharedMaterial : null;
                if (mat == null || mat.shader == null || mat.shader.name != "SkiView/BackdropHaze") continue;
                r.GetPropertyBlock(mpb);
                if (mat.HasProperty("_HazeColor")) mpb.SetColor("_HazeColor", SkiViewWeather.HazeM2(spec.fogColor, mat.GetColor("_HazeColor"), authoredFog));
                if (mat.HasProperty("_SunDir")) mpb.SetVector("_SunDir", new Vector4(toSun.x, toSun.y, toSun.z, 0f));
                r.SetPropertyBlock(mpb);
            }
        }
        void ApplyRim(float ownAz)
        {
            // Skier layers only (29/31), no shadows, PC Med/High only: one extra per-pixel light on the skier, nothing else.
            if (Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer || SkiViewQuality.Current == SkiViewQuality.Preset.Low) return;
            var go = new GameObject("W2_RimLight"); SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            rim = go.AddComponent<Light>(); rim.type = LightType.Directional; rim.shadows = LightShadows.None; rim.color = spec.rimColor; rim.intensity = spec.rimIntensity;
            rim.cullingMask = (1 << 29) | (1 << 31);
            go.transform.rotation = Quaternion.LookRotation(-ToDir(spec.rimEl, ownAz + 180f), Vector3.up);   // back edge opposite the key
        }
        void ApplyWater()
        {
            RestoreWater();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var mat = r != null ? r.sharedMaterial : null;
                if (mat == null || mat.shader == null || mat.shader.name != "SkiView/Water") continue;
                var inst = new Material(mat) { name = mat.name + " (wave2-atmo)", hideFlags = HideFlags.DontSave };
                if (spec.glassWater)
                {
                    Set(inst, "_GlassyRipple", 0.03f); Set(inst, "_RippleStrength", 0.03f);
                    if (inst.HasProperty("_ReflDistort")) inst.SetFloat("_ReflDistort", mat.GetFloat("_ReflDistort") * 0.4f);
                    foreach (var w in WaveProps) if (inst.HasProperty(w)) { var v = mat.GetVector(w); v.z *= 0.35f; inst.SetVector(w, v); }
                }
                Set(inst, "_SunSharpness", spec.sunSharpness);
                if (inst.HasProperty("_ReflTint")) { var t = mat.GetColor("_ReflTint"); inst.SetColor("_ReflTint", new Color(t.r * spec.reflTint.r, t.g * spec.reflTint.g, t.b * spec.reflTint.b, t.a)); }
                waterSwaps.Add((r, mat, inst)); r.sharedMaterial = inst;
            }
        }
        static readonly string[] WaveProps = { "_WaveA", "_WaveB", "_WaveC", "_WaveD" };
        static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
        void RestoreWater()
        {
            foreach (var w in waterSwaps) { if (w.r != null && w.r.sharedMaterial == w.inst) w.r.sharedMaterial = w.src; if (w.inst != null) Destroy(w.inst); }
            waterSwaps.Clear();
        }
        void OnDestroy()
        {
            if (live == this) live = null;
            if (!applied) return;
            RestoreWater();
            if (sun != null) { sun.transform.rotation = sunRot; sun.color = sunCol; sun.intensity = sunInt; sun.shadowStrength = sunShadow; sun.shadowBias = sunBias; sun.shadowNormalBias = sunNBias; sun.shadows = sunShadows; }
            if (skyInst != null) { if (RenderSettings.skybox == skyInst) RenderSettings.skybox = skySrc; Destroy(skyInst); }
            RenderSettings.ambientMode = aMode; RenderSettings.ambientSkyColor = aSky; RenderSettings.ambientEquatorColor = aEq; RenderSettings.ambientGroundColor = aGround;
            RenderSettings.fog = fogOn; RenderSettings.fogMode = fogMode; RenderSettings.fogDensity = fogDen; RenderSettings.fogColor = fogCol;
            if (vol != null && volAsset != null && vol.sharedProfile != volAsset) vol.sharedProfile = volAsset;
            if (rim != null) Destroy(rim.gameObject);
        }
    }
}
