using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>C-J2 closed-band gate (Blake, RULING-C-J2-landing-absorb.md, 27 Nov 2026, with gate 03 row 4), under w3_jump_pose.
    /// The band limits below are Blake's numbers, written here independently of the production constants so a drifting constant
    /// cannot move its own test: K8 peak jT 0.12-0.20 s; upright 0.44 +-0.08 s; span 0.36-0.40 +-0.08 s (FAIL under 0.20 s or over
    /// 0.65 s); dip &lt;= 0.60 (C-J3); hips above knees. The live sine peaks at 0.25 s: a parity pin with the switch off, NOT a pass.</summary>
    public class W3JumpBandTests
    {
        const float PeakLo = 0.12f, PeakHi = 0.20f, UprightNom = 0.44f, UprightTol = 0.08f, SpanLo = 0.36f - 0.08f, SpanHi = 0.40f + 0.08f, SpanFailLo = 0.20f, SpanFailHi = 0.65f, DipMax = 0.60f;
        const float F = 1f / 60f;

        // Absorb(t) sampled the way the game does it: per frame at a given phase offset
        static void Scan(float step, float phase, out float peakT, out float peak, out float uprightT)
        {
            peakT = 0f; peak = -1f; uprightT = -1f;
            for (float t = phase; t <= 1f; t += step)
            {
                float a = W3Jump.Absorb(t);
                if (a > peak + 1e-6f) { peak = a; peakT = t; }
                if (peak > 0.99f && uprightT < 0f && t > peakT && a <= 1e-3f) uprightT = t;
            }
        }

        [Test] public void CJ2_peak_is_inside_the_closed_band_at_1ms_and_at_every_60fps_phase()
        {
            Scan(0.001f, 0f, out float pt, out float p, out _);
            Assert.That(pt, Is.InRange(PeakLo, PeakHi), "1 ms scan"); Assert.AreEqual(1f, p, 1e-4f);
            for (int k = 0; k < 8; k++)
            {
                Scan(F, k * F / 8f, out float ft, out float fp, out _);
                Assert.That(ft, Is.InRange(PeakLo - 0.5f * F, PeakHi + 0.5f * F), "frame phase " + k);   // a frame sample may sit half a frame off the true peak
                Assert.That(fp, Is.GreaterThan(0.97f), "a 60 fps sample still reads the peak: no rigid landing");
            }
        }

        [Test] public void CJ2_upright_is_044_plus_minus_008_and_span_is_inside_the_FAIL_limits()
        {
            Scan(0.001f, 0f, out _, out _, out float up);
            Assert.That(up, Is.InRange(UprightNom - UprightTol, UprightNom + UprightTol), "upright");
            Assert.That(up, Is.InRange(SpanLo, SpanHi), "span 0.36-0.40 +-0.08 s");
            Assert.That(up, Is.GreaterThan(SpanFailLo), "FAIL if span < 0.20 s (stiff)");
            Assert.That(up, Is.LessThan(SpanFailHi), "FAIL if span > 0.65 s (sluggish)");
        }

        [Test] public void CJ2_production_constants_sit_inside_the_ruling_bands()
        {
            Assert.That(W3Jump.AbsorbPeakS, Is.InRange(PeakLo, PeakHi));
            Assert.That(W3Jump.AbsorbUprightS, Is.InRange(UprightNom - UprightTol, UprightNom + UprightTol));
            Assert.That(W3Jump.AbsorbPeakMinS, Is.EqualTo(PeakLo)); Assert.That(W3Jump.AbsorbPeakMaxS, Is.EqualTo(PeakHi));
            Assert.That(W3Jump.AbsorbSpanMinS, Is.EqualTo(SpanLo).Within(1e-6f)); Assert.That(W3Jump.AbsorbSpanMaxS, Is.EqualTo(SpanHi).Within(1e-6f));
            Assert.That(W3Jump.LandingToRideOutS, Is.GreaterThanOrEqualTo(W3Jump.AbsorbUprightS), "ride-out only once upright");
        }

        [Test] public void CJ2_crouch_dip_at_most_060_hips_above_knees_and_the_dip_lands_in_the_peak_band()
        {
            for (float vz = 0f; vz <= 14f; vz += 0.5f)
            {
                float min = 9f, minT = 0f;
                for (float t = 0f; t <= W3Jump.LandingToRideOutS; t += 0.001f) { float c = W3Jump.LandingCrouch(t, vz); if (c < min) { min = c; minT = t; } }
                Assert.That(min, Is.LessThanOrEqualTo(DipMax), "dip vz " + vz);
                Assert.That(minT, Is.InRange(PeakLo, PeakHi), "deepest crouch time vz " + vz);
                foreach (float ratio in new[] { 0.9f, 1f, 1.1f })
                    Assert.That(W3Jump.HipAboveKneeM(W3Jump.LandingMinCrouch(vz), 0.45f * ratio, 0.45f), Is.GreaterThan(0f), "hips above knees vz " + vz);
            }
        }

        [Test] public void CJ2_legacy_sine_peaks_at_025_outside_the_band_so_it_is_a_parity_pin_not_a_pass()
        {
            float peakT = 0f, peak = -1f;
            for (float t = 0f; t <= 0.6f; t += 0.001f) { float a = W3Jump.AbsorbLegacy(t); if (a > peak) { peak = a; peakT = t; } }
            Assert.AreEqual(0.25f, peakT, 0.002f, "legacy parity pin (switch off)");
            Assert.That(peakT, Is.GreaterThan(PeakHi), "retired as a W3 target: the 0.25 s peak is outside the measured band");
            Assert.AreEqual(1f, LiveMirror.AbsorbAt(peakT), 1e-3f);
        }
    }
}
