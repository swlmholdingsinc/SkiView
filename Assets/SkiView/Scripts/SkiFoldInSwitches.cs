using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Fold-in W1-W3 (Diego): switches owned by the fold-in glue, plus ONE boot log line with the effective state of every fold-in
    /// switch (6e, audio-6d2n, Wave 1, Wave 2/3, handle) so a capture log proves what ran. Environment "0" = off unless noted.
    ///   SKIVIEW_W1TIERS=1   opt-in Mateo quality-tier applier (default OFF until the 6d2n 60 fps/LOD QA)
    ///   SKIVIEW_W1PREWARM=0 Mateo shader pre-warm (default ON; no-op without a ShaderVariantCollection)
    ///   SKIVIEW_W1SOAK=1    Mateo soak telemetry (default OFF; same as ?soak=1)
    /// The other packs keep their own switches; this class only reads them for the log.
    /// </summary>
    public static class SkiFoldInSwitches
    {
        public const string FOLDIN_ID = "foldin-w123 (6d2n5 base + 6e + audio-6d2n + W1 + W2/3 + W3 jump/trick + trick-keys)";
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k);
        static bool On(string k) => Env(k) != "0";          // default ON
        static bool OptIn(string k) => Env(k) == "1";       // default OFF

        public static bool W1Tiers => OptIn("SKIVIEW_W1TIERS");
        public static bool W1Prewarm => On("SKIVIEW_W1PREWARM");
        public static bool W1Soak => OptIn("SKIVIEW_W1SOAK");
        /// <summary>Default OFF. When on, W3 toe-hold handle IK uses Raymond's spec foot (rF) instead of the 6d2n ToeLoopAnchorWorld125.</summary>
        public static bool W3ToeSpecAnchor => SkiViewArgs.On("w3_toe_spec_anchor") || OptIn("SKIVIEW_W3_TOE_SPEC");
        /// <summary>Raw env/args for w3_trick_keys (default OFF, not in w3_all). The effective shipped state is SkiViewGame.W3.TrickKeys: ON only if Unity tests pass AND Blake signs off (clear=w3_trick_keys).</summary>
        public static bool W3TrickKeys => SkiViewArgs.On("w3_trick_keys") || OptIn("SKIVIEW_W3_TRICK_KEYS");

        static string B(bool v) => v ? "1" : "0";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LogAll()
        {
            SkiFeatureFlags.EnsureLoaded();
            string w1 = Env("SKIVIEW_WAVE1") ?? Env("SV_WAVE1");
            bool w1On = string.IsNullOrEmpty(w1) || !(w1 == "0" || w1.ToLowerInvariant() == "off");
            Debug.Log("[SkiView] foldin switches " + FOLDIN_ID
                + " | 6e motion6e=" + B(On("SKIVIEW_MOTION6E")) + " j1=" + B(On("SKIVIEW_J1_CHAIN6E")) + " j2=" + B(On("SKIVIEW_J2_TRIANGLE6E"))
                + " j3=" + B(On("SKIVIEW_J3_REGRAB6E")) + " j4=" + B(On("SKIVIEW_J4_KNEES6E")) + " lodweightfix=" + B(OptIn("SKIVIEW_LODWEIGHTFIX6E"))
                + " face125lod2trim=" + B(OptIn("SKIVIEW_FACE125LOD2TRIM6E"))
                + " | audio a6loops=" + B(SkiFeatureFlags.A6Loops)
                + " | w1 wave1=" + B(w1On) + " w1spec=\"" + (Env("SKIVIEW_W1") ?? "") + "\" w1cam=" + B(SkiFeatureFlags.W1CamFeel)
                + " w1haptics=" + B(SkiHaptics.Enabled) + " w1handle=" + B(OptIn("SKIVIEW_W1HANDLE")) + " w1ropecolor=" + B(On("SKIVIEW_W1ROPECOLOR"))
                + " w1tiers=" + B(W1Tiers) + " w1prewarm=" + B(W1Prewarm) + " w1soak=" + B(W1Soak)
                + " | w2carve=" + B(SkiFeatureFlags.W2CarveCurve) + " w2buffer=" + B(SkiFeatureFlags.W2TouchBuffer) + " w2beats=" + B(SkiFeatureFlags.W2BuoyBeats)
                + " w3audio=" + B(SkiFeatureFlags.W3Audio) + " w3snap=" + B(SkiFeatureFlags.W3Snapshots)
                    + " | " + SkiViewGame.W3Summary());
        }
    }
}
