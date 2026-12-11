using UnityEngine;

namespace SkiView
{
    /// <summary>T6: Low / Med / High graphics presets on top of the platform tier (phone, browser, desktop).
    /// High is the current look on every platform. Med and Low scale the reflection resolution, the far-tree density
    /// and the spray particle rates down from there. Water reflections are a separate on/off switch. Both persist (PlayerPrefs).
    /// Weak GPUs auto-select Low when the player has not set a preset. ?quality=low|high (and med) or ?preset= override for the session.</summary>
    public static class SkiViewQuality
    {
        public enum Preset { Low = 0, Med = 1, High = 2 }
        const string PRESET_PREF = "sv.gfx.preset", REFL_PREF = "sv.gfx.reflections";
        static bool loaded; static Preset preset = Preset.High; static bool reflections = true;
        public static string Source { get; private set; } = "default";

        //                                         Low    Med    High
        static readonly float[] REFL_SCALE  = { 0.5f,  0.75f, 1f };   // x the tier's reflection resolution scale
        static readonly float[] TREE_KEEP   = { 0.5f,  0.75f, 1f };   // x the tier's far-tree keep fraction (trees within nearBand always stay)
        static readonly float[] NEAR_BAND   = { 0.45f, 0.75f, 1f };   // x the band from the water's edge where every tree is kept
        static readonly float[] SPRAY_RATE  = { 0.4f,  0.7f,  1f };   // x spray emission rates and particle caps
        static readonly float[] RENDER_SCALE = { 0.85f, 0.92f, 1.00f };   // r6: Low/Med never below 0.85/0.92 (desktop/WebGL High stays 1.0)
        // Critical: never disable Additional Lights on Mobile — #125 skier rim/fill needs PerPixel light layers

        static void Load()
        {
            if (loaded) return; loaded = true;
            bool prefsSet = PlayerPrefs.HasKey(PRESET_PREF);
            preset = (Preset)Mathf.Clamp(PlayerPrefs.GetInt(PRESET_PREF, (int)Preset.High), 0, 2);
            reflections = PlayerPrefs.GetInt(REFL_PREF, 1) == 1;
            Source = prefsSet ? "prefs" : "default-high";

            // Auto Low on a weak GPU only when the player has not already chosen a preset.
            if (!prefsSet && WeakGpu(out string why))
            {
                preset = Preset.Low;
                Source = "auto-weak-gpu " + why;
            }

            // Session override: ?quality=low|high|med|auto or ?preset=... (URL or -quality / -preset). SV_PRESET in the editor.
            string a = SkiViewArgs.Get("quality") ?? SkiViewArgs.Get("preset") ?? System.Environment.GetEnvironmentVariable("SV_PRESET");
            if (!string.IsNullOrEmpty(a))
            {
                string key = a.Trim().ToLowerInvariant();
                if (key == "auto")
                {
                    if (WeakGpu(out why)) { preset = Preset.Low; Source = "url auto-weak-gpu " + why; }
                    else { preset = Preset.High; Source = "url auto-capable " + why; }
                }
                else
                {
                    preset = ParsePreset(key, preset);
                    Source = "url/cli " + key;
                }
            }
            string r = SkiViewArgs.Get("refl") ?? System.Environment.GetEnvironmentVariable("SV_REFL");
            if (!string.IsNullOrEmpty(r)) reflections = r != "0";

            Debug.Log($"[SkiView] quality preset={preset} source={Source} gpu=\"{SystemInfo.graphicsDeviceName}\" vendor=\"{SystemInfo.graphicsDeviceVendor}\" vramMb={SystemInfo.graphicsMemorySize} shaderLevel={SystemInfo.graphicsShaderLevel}");
        }
        public static Preset Current { get { Load(); return preset; } }
        public static bool Reflections { get { Load(); return reflections; } }
        public static float ReflectionScale => REFL_SCALE[(int)Current];
        public static float TreeKeep => TREE_KEEP[(int)Current];
        public static float NearBand => NEAR_BAND[(int)Current];
        public static float Spray => SPRAY_RATE[(int)Current];
        public static float RenderScale => RENDER_SCALE[(int)Current];

        public static void SetPreset(Preset p) { Load(); preset = p; PlayerPrefs.SetInt(PRESET_PREF, (int)p); PlayerPrefs.Save(); Source = "ui"; Changed?.Invoke(); }
        public static void SetReflections(bool on) { Load(); reflections = on; PlayerPrefs.SetInt(REFL_PREF, on ? 1 : 0); PlayerPrefs.Save(); Changed?.Invoke(); }
        public static event System.Action Changed;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { loaded = false; Source = "default"; Changed = null; }

        static Preset ParsePreset(string a, Preset fallback)
        {
            if (string.IsNullOrEmpty(a)) return fallback;
            if (a.StartsWith("l") || a == "0") return Preset.Low;
            if (a.StartsWith("m") || a == "1") return Preset.Med;
            if (a.StartsWith("h") || a == "2") return Preset.High;
            return fallback;
        }

        /// <summary>Integrated / software / low-VRAM parts default to Low. Named discrete parts stay High unless VRAM is under 2 GB.</summary>
        public static bool WeakGpu(out string why)
        {
            string name = SystemInfo.graphicsDeviceName ?? "";
            string vendor = SystemInfo.graphicsDeviceVendor ?? "";
            string blob = (name + " " + vendor).ToLowerInvariant();
            int vram = SystemInfo.graphicsMemorySize;

            bool capable = blob.Contains("nvidia") || blob.Contains("geforce") || blob.Contains("quadro")
                || blob.Contains("radeon rx") || blob.Contains("intel arc") || blob.Contains("apple m");
            if (capable && (vram <= 0 || vram >= 2048)) { why = "capable " + name; return false; }

            string[] weak = {
                "intel", "uhd", "hd graphics", "iris",
                "swiftshader", "llvmpipe", "softpipe", "microsoft basic", "gdi generic",
                "mali-4", "mali-t", "mali-g31", "mali-g51", "mali-g52",
                "adreno 3", "adreno 4", "adreno 5",
                "powervr", "amd radeon graphics", "radeon vega", "radeon(tm) graphics",
                "apple a8", "apple a9", "apple a10", "apple a11", "apple a12"
            };
            for (int i = 0; i < weak.Length; i++)
            {
                if (blob.Contains(weak[i])) { why = "name=" + name; return true; }
            }
            if (vram > 0 && vram < 2048) { why = "vramMb=" + vram; return true; }
            why = "ok " + name;
            return false;
        }
    }
}
