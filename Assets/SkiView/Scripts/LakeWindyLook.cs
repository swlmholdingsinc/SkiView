using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Cedarbend windy look r1 (Colin, PROPOSAL, Dec 10 2026; Scott via Karthik 8:39 PM CT: "Make it windy at that lake").
    /// Per-lake table (only cedarbend has an entry). Visual only:
    ///  - Water: a runtime instance of each SkiView/Water material with ABSOLUTE windy values (chop, ripples, breeze patches,
    ///    darker body and reflection tint, wider glitter). Never touches _Wake*, _WakeHeight, _SVW1*, _SunSpec, _SVTime or any
    ///    global the wake or sim uses. SkierSim / BoatPath / Kelvin wake / scoring never read water material values (checked: no
    ///    C# reads _Wave*/_Ripple*/Gerstner; sim wake crossings are analytic). The Gerstner waves only move the drawn mesh.
    ///  - Trees: raises the global _SVWind sway / flutter that SkiView/VegWind already reads (set by LakeDetail on load). One
    ///    SetGlobalVector at load, no per-frame CPU. Old Environment card trees use stock URP Lit (no vertex wind) and stay still.
    ///    Phones keep SV_WIND_OFF (not re-enabled).
    /// Stacks after r1.6 weather (order 10007) and Diego's reflectTrees: applied in Start (order 10030) and re-asserted for
    /// 120 frames if another script swaps the water material afterwards; then the component disables itself.
    /// Explicit -weather &lt;kind other than off&gt; wins (windy skipped, logged). Kill switch: -cedarwindy 0 or SKIVIEW_CEDARWINDY=0.
    /// Logs are developer-only; nothing is player-visible.
    /// </summary>
    [DefaultExecutionOrder(10030)]
    public class LakeWindyLook : MonoBehaviour
    {
        public struct Windy
        {
            public float glassyRipple, rippleStrength, breezeScale, reflDistort, sunSharpness, bodyMul; public Vector4 steep;   // absolute Gerstner steepness A..D
            public Color reflTint; public Vector4 wind;
        }
        /// <summary>Per-lake config. Authored cedarbend Water.mat: glassyRipple 0.12, rippleStrength 0.08, breezeScale 0.010,
        /// reflDistort 0.22, sunSharpness 1400, reflTint (0.90,0.92,0.94), waves steep 0.010/0.008/0.006/0.005. LakeDetail wind (0.8,0.6,0.3,0.035).</summary>
        public static readonly Dictionary<string, Windy> Lakes = new Dictionary<string, Windy>
        {
            { "cedarbend", new Windy { glassyRipple = 0.85f, rippleStrength = 0.20f, breezeScale = 0.022f, reflDistort = 0.55f, sunSharpness = 600f,
                                       steep = new Vector4(0.022f, 0.018f, 0.014f, 0.011f), bodyMul = 0.82f, reflTint = new Color(0.62f, 0.66f, 0.68f, 1f), wind = new Vector4(0.8f, 0.6f, 0.75f, 0.08f) } },
        };
        static readonly string[] WaveProps = { "_WaveA", "_WaveB", "_WaveC", "_WaveD" };

        static LakeWindyLook live;
        string lake; Windy cfg; int frames; Vector4 savedWind; bool windSet, logged;
        readonly List<(Renderer r, Material src, Material inst)> swaps = new List<(Renderer, Material, Material)>();

        public static bool Enabled
        {
            get
            {
                string a = SkiViewArgs.Get("cedarwindy") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_CEDARWINDY");
                return a == null || !(a == "0" || a == "off" || a == "false" || a == "no");
            }
        }
        public static string LakeOf(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return null;
            int u = sceneName.LastIndexOf('_');
            return sceneName.StartsWith("SkiViewLake") ? (u > 0 ? sceneName.Substring(u + 1).ToLowerInvariant() : "skiview") : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { live = null; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init() { SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene; OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
        static void OnScene(Scene s, LoadSceneMode m)
        {
            string id = LakeOf(s.name); if (id == null || !Lakes.ContainsKey(id)) return;
            if (!Enabled) { Debug.Log($"[SkiView] cedarwindy OFF (kill switch) lake={id}"); return; }
            string w = SkiViewArgs.Get("weather");
            if (!string.IsNullOrEmpty(w) && w != "off") { Debug.Log($"[SkiView] cedarwindy skipped lake={id}: explicit -weather {w} wins"); return; }
            if (live != null) return;   // FindObjectsByType skips HideAndDontSave objects, so keep a static
            var go = new GameObject("LakeWindyLook") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, s);   // dies with the lake scene, OnDestroy restores
            var c = go.AddComponent<LakeWindyLook>(); c.lake = id; c.cfg = Lakes[id]; live = c;
        }

        void Start() { ApplyWater(); ApplyWind(); }

        void LateUpdate()
        {
            if (++frames > 120) { enabled = false; return; }
            foreach (var s in swaps) if (s.r != null && s.r.sharedMaterial != s.inst) { ApplyWater(); break; }   // someone swapped after us
        }

        void ApplyWater()
        {
            RestoreWater();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var mat = r != null ? r.sharedMaterial : null;
                if (mat == null || mat.shader == null || mat.shader.name != "SkiView/Water") continue;
                var inst = new Material(mat) { name = mat.name + " (windy)", hideFlags = HideFlags.DontSave };
                Set(inst, "_GlassyRipple", cfg.glassyRipple); Set(inst, "_RippleStrength", cfg.rippleStrength); Set(inst, "_BreezeScale", cfg.breezeScale);
                Set(inst, "_ReflDistort", cfg.reflDistort); Set(inst, "_SunSharpness", cfg.sunSharpness);
                if (inst.HasProperty("_ReflTint")) inst.SetColor("_ReflTint", cfg.reflTint);
                if (inst.HasProperty("_DeepColor")) inst.SetColor("_DeepColor", Mul(mat.GetColor("_DeepColor"), cfg.bodyMul));
                if (inst.HasProperty("_ShallowColor")) inst.SetColor("_ShallowColor", Mul(mat.GetColor("_ShallowColor"), cfg.bodyMul));
                // ABSOLUTE steepness (authored x2.2): never stacks on the weather glassy scale. Direction and length stay as authored.
                for (int i = 0; i < WaveProps.Length; i++) if (inst.HasProperty(WaveProps[i])) { var v = inst.GetVector(WaveProps[i]); v.z = cfg.steep[i]; inst.SetVector(WaveProps[i], v); }
                swaps.Add((r, mat, inst)); r.sharedMaterial = inst;
            }
            if (!logged)
            {
                logged = true;
                Debug.Log($"[SkiView] cedarwindy ON lake={lake} water renderers={swaps.Count} glassyRipple={cfg.glassyRipple} rippleStrength={cfg.rippleStrength} breeze={cfg.breezeScale} reflDistort={cfg.reflDistort} steep=({cfg.steep.x},{cfg.steep.y},{cfg.steep.z},{cfg.steep.w}) body x{cfg.bodyMul} reflTint=({cfg.reflTint.r:0.##},{cfg.reflTint.g:0.##},{cfg.reflTint.b:0.##}) wind=({cfg.wind.x},{cfg.wind.y},{cfg.wind.z},{cfg.wind.w}) quality={SkiViewQuality.Current} (render-only; sim/wake/scoring untouched)");
            }
        }
        void ApplyWind()
        {
            if (Shader.IsKeywordEnabled("SV_WIND_OFF")) return;   // phone tier keeps wind off
            savedWind = Shader.GetGlobalVector("_SVWind"); Shader.SetGlobalVector("_SVWind", cfg.wind); windSet = true;
        }
        static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
        static Color Mul(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

        void RestoreWater()
        {
            foreach (var s in swaps) { if (s.r != null && s.r.sharedMaterial == s.inst) s.r.sharedMaterial = s.src; if (s.inst != null) Destroy(s.inst); }
            swaps.Clear();
        }
        void OnDestroy() { if (live == this) live = null; RestoreWater(); if (windSet) Shader.SetGlobalVector("_SVWind", savedWind); }
    }
}
