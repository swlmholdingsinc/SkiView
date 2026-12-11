// ART-1 rev2 (Colin, Dec 5 2026; Justin: APPROVED as the default on every tier, conditional on Diego's recapture).
// NEW FILE, additive. Cut spray / foam had constant alpha (0.55 / 0.70) for their whole life, no size curve and rotation 0:
// they popped in at full alpha as the solid core of spray_drop (the "cotton ball"), axis-aligned.
// This gives them a fade-in / hold / fade-out alpha curve, a near-unity size curve, and a random start rotation.
// Rates, caps, start sizes, lifetimes, speeds, emission, timing, side, the W1CUT drive, SkiViewQuality.Spray: all unchanged.
// Default ON on every tier (not gated by quality). Kill switch (the off state for Justin's side-by-side, same frame):
//   -w1cutsoft 0   /  ?w1cutsoft=0   /  SKIVIEW_W1CUT_SOFT=0   (also off/false). House style: env < CLI / URL (CLI wins).
// Alpha curve is retuned so the integrated alpha over life is within 10% of the old constant (rev1's SkiSpray-copied curve was -40%).
using UnityEngine;

namespace SkiView
{
    public static class W1CutSoftLife
    {
        static bool read, on = true, logged;

        static bool IsOff(string v)
        {
            if (string.IsNullOrEmpty(v)) return false;
            v = v.Trim().ToLowerInvariant();
            return v == "0" || v == "off" || v == "false";
        }

        public static bool Enabled
        {
            get
            {
                if (read) return on;
                read = true;
                // House order: env, then CLI / URL (SkiViewArgs) wins if present.
                string v = System.Environment.GetEnvironmentVariable("SKIVIEW_W1CUT_SOFT");
                string arg = SkiViewArgs.Get("w1cutsoft");
                if (arg != null) v = arg;
                on = !IsOff(v);
                return on;
            }
        }

        static void LogOnce()
        {
            if (logged) return;
            logged = true;
            Debug.Log("[SkiView] w1cut soft-life " + (Enabled ? "ON (default every tier)" : "OFF (kill: -w1cutsoft 0 / SKIVIEW_W1CUT_SOFT=0)"));
        }

        /// <summary>
        /// Alpha keys: 0 @0, 1 @0.05, 1 @0.90, 0 @1 (linear). Integral of the colour-over-lifetime multiplier = 0.925
        /// (7.5% under a constant 1). Times startColor.a (0.55 spray / 0.70 foam) that is the integrated alpha over life.
        /// Size: EaseInOut from sizeStart to sizeEnd, both near 1 so coverage (integral of COL * size^2) stays within 10%.
        /// </summary>
        public static void Apply(ParticleSystem ps, float sizeStart, float sizeEnd)
        {
            if (ps == null) return;
            LogOnce();
            if (!Enabled) return;
            var main = ps.main; main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.93f, 0.97f, 1f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(1f, 0.90f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, sizeStart, 1f, sizeEnd));
        }
    }
}
