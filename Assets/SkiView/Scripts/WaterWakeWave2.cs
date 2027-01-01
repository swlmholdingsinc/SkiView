// Wave 2 Pillar 1 (Colin, water-wake-r1, Dec 11 2026): water & wake realism + spray / rooster-tail lighting. RENDER-ONLY.
// Publishes the _SVW2* shader globals read by the Wave-2 SkiViewWater.shader and SkiViewSprayParticle.shader. Nothing else:
//  - never reads or writes SkiViewGame wake points, _WakePts/_SkiPts/_WakeLambda/_WakeAmp, BoatPath, SkierSim, scoring, Random,
//    any material, any particle system, emission rate or SkiViewQuality.Spray (spray rates stay exactly as Game / ART-1 set them);
//  - no per-frame work: one push at boot, on each lake load and when the player changes the graphics preset.
// Kill switch (restores pre-Wave-2 output: every global 0 = the shaders' untouched path, DXIL-proven in proof/DXC-water-r1.txt):
//   -wave2water 0   or   SKIVIEW_WAVE2_WATER=0        (arg wins over env)
// Partial: -wave2water surf=0,wake=0,spray=0  ;  cedarsurf=1 also lets the surface terms run on Cedarbend while LakeWindyLook is live
// (default 0: Justin's approved windy surface is kept exactly; Cedarbend still gets the wake and spray upgrades).
// Developer log only; nothing is player-visible.
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    public static class WaterWakeWave2
    {
        public struct Cfg { public bool master, surf, wake, spray, cedarSurf; public string src; }

        static readonly int ID_On = Shader.PropertyToID("_SVW2On");
        static readonly int ID_Surf = Shader.PropertyToID("_SVW2Surf");
        static readonly int ID_Wake = Shader.PropertyToID("_SVW2Wake");
        static readonly int ID_Tier = Shader.PropertyToID("_SVW2Tier");
        static readonly int ID_Absorb = Shader.PropertyToID("_SVW2Absorb");
        static readonly int ID_WakeK = Shader.PropertyToID("_SVW2WakeK");
        static readonly int ID_WindDir = Shader.PropertyToID("_SVW2WindDir");
        static readonly int ID_Spray = Shader.PropertyToID("_SVW2Spray");
        static readonly int ID_SprayTier = Shader.PropertyToID("_SVW2SprayTier");
        static readonly int ID_SprayK = Shader.PropertyToID("_SVW2SprayK");
        static readonly int ID_SVWind = Shader.PropertyToID("_SVWind");

        /// <summary>Per-channel extinction multipliers on 1/_DepthFade (luminance-weighted mean 1.017, so each lake keeps its authored depth scale)
        /// and the shallow in-scatter gain. Shared by all lakes: per-lake colour stays in each lake's own _ShallowColor / _DeepColor.</summary>
        public static readonly Vector4 Absorb = new Vector4(1.35f, 0.94f, 0.80f, 0.08f);
        /// <summary>x curl lip, y turquoise aerated trail, z froth crest, w turbulent wash.</summary>
        public static readonly Vector4 WakeK = new Vector4(1.0f, 1.0f, 1.0f, 1.0f);
        /// <summary>x HG forward g, y rim single-scatter gain, z edge erosion, w glint gain.</summary>
        public static readonly Vector4 SprayK = new Vector4(0.62f, 1.0f, 0.35f, 0.6f);

        static Cfg cfg; static bool parsed, booted, loggedBoot; static string lastLake;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { parsed = false; booted = false; loggedBoot = false; lastLake = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (booted) return; booted = true;
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            SkiViewQuality.Changed -= OnQuality; SkiViewQuality.Changed += OnQuality;
            Push(SceneManager.GetActiveScene().name);
        }
        static void OnScene(Scene s, LoadSceneMode m) { Push(s.name); }
        static void OnQuality() { Push(SceneManager.GetActiveScene().name); }

        /// <summary>Pure parser (unit-testable): env first, then the -wave2water arg (arg wins). "0"/"off" = master off.</summary>
        public static Cfg Parse(string env, string arg)
        {
            var c = new Cfg { master = true, surf = true, wake = true, spray = true, cedarSurf = false, src = "default" };
            Apply(ref c, env, "env"); Apply(ref c, arg, "arg");
            return c;
        }
        static void Apply(ref Cfg c, string spec, string src)
        {
            if (string.IsNullOrEmpty(spec)) return;
            c.src = src;
            foreach (var raw in spec.ToLowerInvariant().Split(','))
            {
                string kv = raw.Trim(); if (kv.Length == 0) continue;
                int e = kv.IndexOf('=');
                string k = e < 0 ? "on" : kv.Substring(0, e), v = e < 0 ? kv : kv.Substring(e + 1);
                bool on = !(v == "0" || v == "off" || v == "false" || v == "no");
                switch (k)
                {
                    case "on": case "all": case "master": c.master = on; break;
                    case "surf": case "surface": c.surf = on; break;
                    case "wake": c.wake = on; break;
                    case "spray": case "rooster": c.spray = on; break;
                    case "cedarsurf": c.cedarSurf = on; break;
                }
            }
        }

        /// <summary>True when LakeWindyLook will own Cedarbend's water surface (same rule as LakeWindyLook.OnScene).</summary>
        public static bool WindyOwnsSurface(string sceneName)
        {
            string id = LakeWindyLook.LakeOf(sceneName);
            if (id == null || !LakeWindyLook.Lakes.ContainsKey(id) || !LakeWindyLook.Enabled) return false;
            string w = SkiViewArgs.Get("weather");
            return string.IsNullOrEmpty(w) || w == "off";
        }

        public static float TierOf(SkiViewQuality.Preset q) => q == SkiViewQuality.Preset.Low ? 0f : q == SkiViewQuality.Preset.Med ? 1f : 2f;

        static void Push(string sceneName)
        {
            if (!parsed) { parsed = true; cfg = Parse(System.Environment.GetEnvironmentVariable("SKIVIEW_WAVE2_WATER"), SkiViewArgs.Get("wave2water")); }
            string lake = LakeWindyLook.LakeOf(sceneName);
            bool windy = WindyOwnsSurface(sceneName);
            bool on = cfg.master;
            bool surf = on && cfg.surf && (!windy || cfg.cedarSurf);
            bool wake = on && cfg.wake, spray = on && cfg.spray;
            float tier = TierOf(SkiViewQuality.Current);
            Vector4 w = Shader.GetGlobalVector(ID_SVWind);
            Vector2 wd = new Vector2(w.x, w.y);
            wd = wd.sqrMagnitude > 1e-6f ? wd.normalized : new Vector2(0.8f, 0.6f);

            Shader.SetGlobalFloat(ID_On, on ? 1f : 0f);
            Shader.SetGlobalFloat(ID_Surf, surf ? 1f : 0f);
            Shader.SetGlobalFloat(ID_Wake, wake ? 1f : 0f);
            Shader.SetGlobalFloat(ID_Tier, tier);
            Shader.SetGlobalVector(ID_Absorb, on ? Absorb : Vector4.zero);
            Shader.SetGlobalVector(ID_WakeK, on ? WakeK : Vector4.zero);
            Shader.SetGlobalVector(ID_WindDir, new Vector4(wd.x, wd.y, 0f, 0f));
            Shader.SetGlobalFloat(ID_Spray, spray ? 1f : 0f);
            Shader.SetGlobalFloat(ID_SprayTier, tier);
            Shader.SetGlobalVector(ID_SprayK, on ? SprayK : Vector4.zero);

            if (!loggedBoot)
            {
                loggedBoot = true;
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "[SkiView] wave2-water {0} surf={1} wake={2} spray={3} tier={4} lake={5} cedarWindyKeepsSurface={6} src={7} (render-only; sim/BoatPath/Kelvin/scoring untouched; kill: -wave2water 0 | SKIVIEW_WAVE2_WATER=0)",
                    on ? "ON" : "OFF", surf ? 1 : 0, wake ? 1 : 0, spray ? 1 : 0, SkiViewQuality.Current, lake ?? "-", windy ? 1 : 0, cfg.src));
            }
            else if (lake != null && lake != lastLake)
                Debug.Log($"[SkiView] wave2-water lake={lake} surf={(surf ? 1 : 0)}{(windy && !cfg.cedarSurf ? " (cedarwindy keeps the approved surface)" : "")}");
            if (lake != null) lastLake = lake;
        }
    }
}
