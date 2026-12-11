using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Wave 2 / Wave 3 fold-in switches. Defaults are ON so the fold-in ships the new feel; each one is a kill switch.
    /// Override order (last wins): compiled default, PlayerPrefs int "skiview.&lt;key&gt;" (0/1), URL / CLI arg ?&lt;key&gt;=0|1.
    /// Keys: w2carve (asymmetric short-line curve), w2buffer (80 ms apex + trick-pop buffer, two-thumb resolve),
    /// w2beats (clean-buoy / max-edge diegetic beats), w3audio (Miles Wave 3 clips, PA, crowd swells, buoy pitch climb),
    /// w3snap (script-fader snapshots Normal / Jump-Air / Crash-Duck / Results + PA duck; replaces the legacy event ducks).
    /// Read once per Refresh() (scene load / settings change); the per-frame reads are plain static bools (zero alloc).
    /// </summary>
    public static class SkiFeatureFlags
    {
        public static bool W2CarveCurve = true, W2TouchBuffer = true, W2BuoyBeats = true, W3Audio = true, W3Snapshots = true;
        /// <summary>Fold-in: w1cam = Sol Wave 1 camera feel (CloseChase 0.07 s turn / 0.08 s follow, DynamicFovBonus, interpolated reach);
        /// a6loops = audio-6d2n continuous loops (rooster roar, rope tension, distant V8). Both default ON.</summary>
        public static bool W1CamFeel = true, A6Loops = true;
        static bool loaded;

        public static void EnsureLoaded() { if (!loaded) Refresh(); }

        public static void Refresh()
        {
            loaded = true;
            W2CarveCurve = Read("w2carve", true); W2TouchBuffer = Read("w2buffer", true); W2BuoyBeats = Read("w2beats", true);
            W3Audio = Read("w3audio", true); W3Snapshots = Read("w3snap", true);
            W1CamFeel = Read("w1cam", true); A6Loops = Read("a6loops", true);
            Debug.Log("[SkiView] foldin flags w2carve=" + (W2CarveCurve ? 1 : 0) + " w2buffer=" + (W2TouchBuffer ? 1 : 0) + " w2beats=" + (W2BuoyBeats ? 1 : 0)
                      + " w3audio=" + (W3Audio ? 1 : 0) + " w3snap=" + (W3Snapshots ? 1 : 0) + " w1cam=" + (W1CamFeel ? 1 : 0) + " a6loops=" + (A6Loops ? 1 : 0)
                      + " (PlayerPrefs skiview.<key> < env SKIVIEW_<KEY> < ?<key>=)");
        }

        static bool Read(string key, bool def)
        {
            bool v = def;
            string pk = "skiview." + key;
            if (PlayerPrefs.HasKey(pk)) v = PlayerPrefs.GetInt(pk, def ? 1 : 0) != 0;
            string ev = System.Environment.GetEnvironmentVariable("SKIVIEW_" + key.ToUpperInvariant());   // fold-in: SKIVIEW_W2CARVE=0 etc.
            if (!string.IsNullOrEmpty(ev)) v = !(ev == "0" || ev == "off" || ev == "false");
            if (SkiViewArgs.Has(key)) { string a = SkiViewArgs.Get(key); v = !(a == "0" || a == "off" || a == "false"); }
            return v;
        }

        // ---- r12 tier / platform defaults (Sol r12-defaults, STAGED; Karthik-authorised diff). Table and rules: SkiR12Defaults.cs.
        // Resolved once before the first scene loads, so our readers (SkiR12Defaults.Resolve) and the env-only readers (injected env) agree.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void R12Boot()
        {
            SkiR12Defaults.Boot(R12Platform(), (int)SkiViewQuality.Current, k => SkiViewArgs.Has(k) ? SkiViewArgs.Get(k) : null);
            Debug.Log("[SkiView] " + SkiR12Defaults.Describe());
        }
        static int R12Platform()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.Android: return SkiR12Defaults.Android;
                case RuntimePlatform.IPhonePlayer: return SkiR12Defaults.IOS;
                case RuntimePlatform.WebGLPlayer: return SkiR12Defaults.WebGL;
                default: return Application.isMobilePlatform ? SkiR12Defaults.Unknown : SkiR12Defaults.PC;   // unlisted mobile = legacy defaults
            }
        }
    }
}
