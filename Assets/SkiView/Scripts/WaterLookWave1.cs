// Wave 1 (Colin) — prop-wash & dual-crest wake foam, sun-lit foam/wake glint, tier-scaled cost.
// Publishes _SVW1* globals sampled by the Wave 1 SkiViewWater.shader. When on=0 the shader takes
// the v5 shipping path (bit-exact). Does not edit SkiViewGame, BoatPath, SkierSim, or Kelvin points.
// Stacks behind 6d2n (execution order 10003, after LookFix 10001 / SkinUnify 10002).
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    [DefaultExecutionOrder(10003)]
    public sealed class WaterLookWave1 : MonoBehaviour
    {
        public static bool Parsed;
        public static bool Master = true;
        public static bool Water = true;
        public static bool DualCrest = true;
        public static bool PropWash = true;
        public static bool FoamGlint = true;

        static readonly int ID_On = Shader.PropertyToID("_SVW1On");
        static readonly int ID_Tier = Shader.PropertyToID("_SVW1Tier");
        static readonly int ID_Glint = Shader.PropertyToID("_SVW1FoamGlint");
        static readonly int ID_Dual = Shader.PropertyToID("_SVW1DualCrest");
        static readonly int ID_Wash = Shader.PropertyToID("_SVW1PropWash");

        bool logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Parse();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            Attach();
        }
        static void OnScene(Scene s, LoadSceneMode m) => Attach();

        public static void Parse()
        {
            if (Parsed) return; Parsed = true;
            string env = System.Environment.GetEnvironmentVariable("SKIVIEW_WAVE1") ?? System.Environment.GetEnvironmentVariable("SV_WAVE1");   // fold-in alias
            if (!string.IsNullOrEmpty(env) && (env == "0" || env.ToLowerInvariant() == "off"))
                Master = false;
            var a = System.Environment.GetCommandLineArgs();
            string w1env = System.Environment.GetEnvironmentVariable("SKIVIEW_W1");   // fold-in: same syntax as -svw1, e.g. SKIVIEW_W1=water=0,probe=0
            for (int i = -1; i < a.Length - 1; i++)
            {
                string spec = i < 0 ? w1env : (a[i] == "-svw1" ? a[i + 1] : null);
                if (string.IsNullOrEmpty(spec)) continue;
                foreach (var kv in spec.ToLowerInvariant().Split(','))
                {
                    var p = kv.Split('=');
                    if (p.Length != 2) continue;
                    bool on = p[1] != "0" && p[1] != "off";
                    switch (p[0])
                    {
                        case "on":
                        case "all":
                            Master = on; break;
                        case "water":
                            Water = on; break;
                        case "dualcrest":
                        case "dual":
                            DualCrest = on; break;
                        case "wash":
                        case "propwash":
                            PropWash = on; break;
                        case "foamglint":
                        case "glint":
                            FoamGlint = on; break;
                    }
                }
            }
            Debug.Log($"[SkiView] wave1 water master={Master} water={Water} dual={DualCrest} wash={PropWash} glint={FoamGlint} quality={SkiViewQuality.Current}");
        }

        public static WaterLookWave1 Attach()
        {
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null) return null;
            var c = g.GetComponent<WaterLookWave1>();
            if (c == null) c = g.gameObject.AddComponent<WaterLookWave1>();
            c.hideFlags = HideFlags.DontSave;
            return c;
        }

        void LateUpdate() => Push();

        void OnDisable() => PushOff();

        void Push()
        {
            bool on = Master && Water;
            var q = SkiViewQuality.Current;
            float tier = q == SkiViewQuality.Preset.Low ? 0f : q == SkiViewQuality.Preset.Med ? 1f : 2f;
            // Low keeps dual-crest + wash (cheap path in the shader) and a softer glint; Med/High take the full fetches.
            Shader.SetGlobalFloat(ID_On, on ? 1f : 0f);
            Shader.SetGlobalFloat(ID_Tier, tier);
            Shader.SetGlobalFloat(ID_Dual, on && DualCrest ? 1f : 0f);
            Shader.SetGlobalFloat(ID_Wash, on && PropWash ? 1f : 0f);
            Shader.SetGlobalFloat(ID_Glint, on && FoamGlint ? 1f : 0f);
            if (!logged)
            {
                logged = true;
                Debug.Log($"[SkiView] wave1 water push on={on} tier={tier} dual={DualCrest} wash={PropWash} glint={FoamGlint} (Game still publishes _WakeLambda/_WakeAmp)");
            }
        }

        static void PushOff()
        {
            Shader.SetGlobalFloat(ID_On, 0f);
            Shader.SetGlobalFloat(ID_Dual, 0f);
            Shader.SetGlobalFloat(ID_Wash, 0f);
            Shader.SetGlobalFloat(ID_Glint, 0f);
        }
    }
}
