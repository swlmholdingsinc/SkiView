using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>Blake 03 jump gates (PM-JMP-01/02, JPhase gate rows 1-4, Band H) as pure-math EditMode tests, plus the spec
    /// curves they constrain. Test names carry the gate id. Fixed 1/60 s frames (Blake determinism contract).</summary>
    public class W3JumpGateTests
    {
        const float F = 1f / 60f;
        const float RampSinA_1p80 = 0.2554f;   // sin(14.8 deg) - the 1.80 m ramp angle quoted in the spec

        // ---------------- PM-JMP-01 envelope (closed bands) ----------------
        [Test] public void PMJMP01_ramp_compressed_below_062_for_tau_lt_067()
        {
            for (float tau = 0f; tau < 0.67f; tau += 0.01f) Assert.That(LiveMirror.RampCrouch(tau), Is.LessThanOrEqualTo(0.62f), "tau " + tau);
        }

        [Test] public void PMJMP01_ramp_extended_at_least_090_as_tau_to_1()
        {
            Assert.That(W3Jump.FlightCrouch(0f, 0f), Is.GreaterThanOrEqualTo(0.90f), "W3 flight starts extended (K4 lip)");   // W3 first: the store OFF mirror below is PoseTbl (Inconclusive on the box)
            Assert.That(LiveMirror.RampCrouch(1f), Is.GreaterThanOrEqualTo(0.90f));
        }

        [Test] public void PMJMP01_flight_upright_pitch_at_most_36([Values(0f, 0.5f, 1f)] float land, [Values(-4f, 1.9f, 7f)] float landPitchWant)
        {
            for (float jp = 0f; jp <= 1f; jp += 0.05f) Assert.That(LiveMirror.FlightPitch(jp, land, landPitchWant), Is.LessThanOrEqualTo(36f));
        }

        [Test] public void PMJMP01_landing_dip_at_most_060_W3_all_sink_speeds()
        {
            for (float vz = 0f; vz <= 14f; vz += 0.25f)
            {
                // per-frame clock at several phase offsets: the peak-straddling frame must hit the dip exactly
                foreach (float phase in new[] { 0f, 0.25f, 0.5f, 0.75f })
                {
                    float min = 1f, prev = -1f;
                    for (float t = phase * F; t <= W3Jump.LandingToRideOutS; t += F)
                    { min = Mathf.Min(min, W3Jump.LandingCrouchFrame(prev, t, vz)); prev = t; }
                    Assert.That(min, Is.LessThanOrEqualTo(W3Jump.BlakeLandingDipMax), "vz " + vz + " phase " + phase);
                }
            }
        }

        [Test] public void PMJMP01_landing_dip_at_most_060_legacy_switch_off()
        {
            float min = 1f; for (float t = 0f; t <= 0.6f; t += F) min = Mathf.Min(min, LiveMirror.LandingCrouch(t));
            Assert.That(min, Is.LessThanOrEqualTo(0.60f));
        }

        // ---------------- Gate row 2 (Ramp): no lip pop jitter ----------------
        [Test] public void Gate2_ramp_pitch_never_snaps_more_than_4deg_per_frame()
        {
            float cur = 0f;   // approach pitch (Jump.cs:343)
            for (float tau = 0f; tau <= 1f; tau += 0.02f)
            {
                float next = W3Jump.StepBodyDeg(cur, W3Jump.RampPitchLocalDeg(tau, RampSinA_1p80), F);
                Assert.That(Mathf.Abs(next - cur), Is.LessThanOrEqualTo(4f + 1e-4f));
                cur = next;
            }
        }

        // ---------------- Gate row 3 (Flight) ----------------
        [Test] public void Gate3_flight_never_flat_and_vyaw_never_snaps()
        {
            float prev = 0f;
            for (int i = 0; i <= 120; i++)
            {
                float jPost = Mathf.Clamp01((i * F - 0.12f) * 2.5f), land = Mathf.Clamp01((i - 60) / 60f);   // live posture rate 2.5/s
                float v = W3Jump.FlightVYawDeg(jPost, land);
                Assert.That(Mathf.Abs(v - prev), Is.LessThanOrEqualTo(W3Jump.FlightVHalfDeg * (2.5f * F + 1f / 60f) + 1e-4f), "frame " + i);
                prev = v;
            }
            Assert.AreEqual(0f, W3Jump.FlightVYawDeg(1f, 1f), "V closed at touchdown");
            // store OFF flight pitch (PoseTbl FlightPose, Jump.cs:716-719): every W3 assertion above has run; the mirror is Inconclusive on the box
            for (int i = 0; i <= 120; i++)
            {
                float jPost = Mathf.Clamp01((i * F - 0.12f) * 2.5f), land = Mathf.Clamp01((i - 60) / 60f);
                Assert.That(LiveMirror.FlightPitch(jPost, land, 7f), Is.LessThanOrEqualTo(55f));
            }
        }

        [Test] public void Gate3_K6_no_precrouch_before_touchdown()
        {
            for (float land = 0f; land <= 1f; land += 0.1f)
                for (float jp = 0f; jp <= 1f; jp += 0.1f)
                    Assert.That(W3Jump.FlightCrouch(jp, land), Is.GreaterThanOrEqualTo(W3Jump.K7ContactCrouch - 1e-4f));
        }

        // ---------------- Gate row 4 (Landing -> RideOut) ----------------
        [Test] public void Gate4_legacy_absorb_peaks_at_025s_switch_off()
        {
            Assert.AreEqual(1f, W3Jump.AbsorbLegacy(0.25f), 1e-5f);
        }

        [Test] public void Gate4_W3_absorb_peak_and_span_inside_measured_K8_K9_bands()
        {
            float peakT = 0f, peak = -1f, upright = -1f;
            for (float t = 0f; t <= 1f; t += 0.001f)
            {
                float a = W3Jump.Absorb(t);
                if (a > peak) { peak = a; peakT = t; }
                if (t > W3Jump.AbsorbPeakS && upright < 0f && a <= 1e-4f) upright = t;
            }
            Assert.AreEqual(1f, peak, 1e-4f, "visible full absorb (no rigid landing)");
            Assert.That(peakT, Is.InRange(W3Jump.AbsorbPeakMinS, W3Jump.AbsorbPeakMaxS));
            Assert.That(upright, Is.InRange(W3Jump.AbsorbSpanMinS, W3Jump.AbsorbSpanMaxS));
            Assert.That(upright, Is.InRange(0.20f, 0.65f), "spec: < 0.20 s stiff, > 0.65 s sluggish");
        }

        [Test] public void Gate4_no_premature_rideout_and_continuous_crouch()
        {
            Assert.That(W3Jump.LandingToRideOutS, Is.GreaterThanOrEqualTo(W3Jump.AbsorbUprightS));
            for (float vz = 2f; vz <= 12f; vz += 1f)
            {
                Assert.AreEqual(W3Jump.K7ContactCrouch, W3Jump.LandingCrouch(0f, vz), 1e-5f, "K7 starts nearly straight");
                Assert.AreEqual(W3Jump.RideOutCrouch, W3Jump.LandingCrouch(W3Jump.LandingToRideOutS, vz), 1e-5f, "hands over to live ride-out 0.80");
                float prev = W3Jump.LandingCrouch(0f, vz);
                for (float t = F; t <= 0.5f; t += F)
                {
                    float c = W3Jump.LandingCrouch(t, vz);
                    // continuity: never steeper than the spec SmoothStep's peak slope (1.5 x range / segment time) - no 1-frame snap
                    float bound = 1.5f * (W3Jump.K7ContactCrouch - W3Jump.MinCrouchHeavy) * F / W3Jump.AbsorbPeakS + 1e-4f;
                    Assert.That(Mathf.Abs(c - prev), Is.LessThanOrEqualTo(bound), "vz " + vz + " t " + t);
                    prev = c;
                }
            }
        }

        [Test] public void Gate4_K8_hips_stay_above_knees()
        {
            foreach (float ratio in new[] { 0.9f, 1f, 1.1f })   // thigh:shin spread around the Remy rig
                for (float vz = 0f; vz <= 14f; vz += 0.5f)
                    Assert.That(W3Jump.HipAboveKneeM(W3Jump.LandingMinCrouch(vz), 0.45f * ratio, 0.45f), Is.GreaterThan(0f));
        }

        // ---------------- PM-JMP-02 Band H natural crash dispatch ----------------
        [Test] public void PMJMP02_late_pop_is_out_the_front([Values(0f, 5f, 7f, 9f, 12f)] float vz, [Values(false, true)] bool corners)
        {
            float pitch = LiveMirror.PopPitch(1.02f);
            Assert.That(pitch, Is.LessThan(2f));
            Assert.AreEqual(W3Jump.Tier.OutTheFront, W3Jump.ReleaseTier(pitch, vz, corners));
            Assert.AreEqual("OUT THE FRONT", W3Jump.FallWhy(W3Jump.ReleaseTier(pitch, vz, corners)));
        }

        [Test] public void PMJMP02_early_pop_is_fell_back([Values(0f, 5f, 7f, 9f, 12f)] float vz, [Values(false, true)] bool corners)
        {
            float pitch = LiveMirror.PopPitch(0.50f);
            Assert.That(pitch, Is.GreaterThan(16f));
            Assert.AreEqual("FELL BACK", W3Jump.FallWhy(W3Jump.ReleaseTier(pitch, vz, corners)));
        }

        [Test] public void PMJMP02_no_pop_rides_out([Values(0f, 5f, 7f, 8.5f, 9f, 12f)] float vz, [Values(false, true)] bool corners)
        {
            float pitch = LiveMirror.PopPitch(-1f);
            Assert.That(pitch, Is.InRange(2f, 16f));
            Assert.IsFalse(W3Jump.IsFall(W3Jump.ReleaseTier(pitch, vz, corners)));
        }

        [Test] public void PMJMP02_BandH_2_to_16_never_falls_with_corners_off()
        {
            for (float p = -10f; p <= 30f; p += 0.25f)
                for (float vz = 0f; vz <= 14f; vz += 0.5f)
                    Assert.AreEqual(LiveMirror.Crash(p), W3Jump.IsFall(W3Jump.ReleaseTier(p, vz, false)), $"pitch {p} vz {vz}: w3_jump_release must keep the live fall decision");
        }

        // ---------------- spec curves (Raymond spec; Blake grades the visuals) ----------------
        [Test] public void Spec_K3_is_41_world_26_local_and_K4_ends_49()
        {
            Assert.AreEqual(41f, W3Jump.RampTrunkWorldDeg(0.3f), 1e-4f);
            Assert.AreEqual(26.2f, W3Jump.RampPitchLocalDeg(0.3f, RampSinA_1p80), 0.15f);
            Assert.AreEqual(49f, W3Jump.RampTrunkWorldDeg(1f), 1e-4f);
            Assert.That(W3Jump.RampTrunkWorldDeg(0.67f), Is.InRange(W3Jump.K3TrunkWorldDeg - W3Jump.K3TrunkTolDeg, W3Jump.K3TrunkWorldDeg + W3Jump.K3TrunkTolDeg));
        }

        [Test] public void Spec_K5_V_is_30_total_inside_30_40_band()
        {
            float total = 2f * W3Jump.FlightVYawDeg(1f, 0f);
            Assert.That(total, Is.InRange(30f, 40f));
        }

        [Test] public void Spec_release_tiers_match_matrix()
        {
            Assert.AreEqual(W3Jump.Tier.CleanRideOut, W3Jump.ReleaseTier(7f, 6.5f, false));
            Assert.AreEqual(W3Jump.Tier.HeavySlamRideOut, W3Jump.ReleaseTier(7f, 7.5f, false));
            Assert.AreEqual(W3Jump.Tier.HeavySlamRideOut, W3Jump.ReleaseTier(3f, 6f, false), "edge pitch 2-4 at low vz");
            Assert.AreEqual(W3Jump.Tier.HeavySlamRideOut, W3Jump.ReleaseTier(15f, 9f, false), "corners off");
            Assert.AreEqual(W3Jump.Tier.FellBack, W3Jump.ReleaseTier(15f, 9f, true), "[DESIGN TARGET] corner");
            Assert.AreEqual(W3Jump.Tier.OutTheFront, W3Jump.ReleaseTier(3f, 9f, true), "[DESIGN TARGET] corner");
        }

        [Test] public void Spec_ski_release_schedule()
        {
            var clean = W3Jump.SkiRelease(W3Jump.Tier.CleanRideOut, 9f); Assert.Less(clean.delayA, 0f); Assert.Less(clean.delayB, 0f);
            var heavy = W3Jump.SkiRelease(W3Jump.Tier.HeavySlamRideOut, 9f); Assert.Less(heavy.delayA, 0f); Assert.Less(heavy.delayB, 0f);
            var back = W3Jump.SkiRelease(W3Jump.Tier.FellBack, 7f); Assert.AreEqual(0.08f, back.delayA, 1e-6f); Assert.Less(back.delayB, 0f);
            var back2 = W3Jump.SkiRelease(W3Jump.Tier.FellBack, 8f); Assert.AreEqual(0.35f, back2.delayB, 1e-6f);
            var otfSlow = W3Jump.SkiRelease(W3Jump.Tier.OutTheFront, 5f); Assert.AreEqual(0.15f, otfSlow.delayA, 1e-6f); Assert.AreEqual(1.4f, otfSlow.hopA, 1e-6f);
            var otfFast = W3Jump.SkiRelease(W3Jump.Tier.OutTheFront, 14f); Assert.AreEqual(0.04f, otfFast.delayA, 1e-6f);
            Assert.That(otfFast.hopA, Is.InRange(1.4f, 2.0f));
            Assert.AreEqual(2.0f, otfFast.hopA, 1e-6f, "vz 14 -> 1.4 x 2 clamped to 2.0");
        }

        [Test] public void Spec_shock_scale_and_bursts()
        {
            Assert.AreEqual(1f, W3Jump.Shock(6.5f), 1e-6f);
            Assert.AreEqual(0.6f, W3Jump.Shock(0f), 1e-6f);
            Assert.AreEqual(1.8f, W3Jump.Shock(20f), 1e-6f);
            Assert.AreEqual(LiveMirror.SheetN, W3Jump.BurstCount(W3Jump.LiveSheetN, 1f));
            // Q-RAY-J2: spec 5 scales the LIVE counts (store Jump.cs:749-752: 110 / 290 / 38, ring 0.85); a typical landing (6.5 m/s) = store OFF exactly
            Assert.AreEqual(LiveMirror.SheetN, W3Jump.BurstCount(W3Jump.LiveSheetN, W3Jump.Shock(6.5f)), "typical landing = live counts (sheet)");
            Assert.AreEqual(LiveMirror.DropsN, W3Jump.BurstCount(W3Jump.LiveDropsN, W3Jump.Shock(6.5f)), "typical landing = live counts (drops)");
            Assert.AreEqual(LiveMirror.MistN, W3Jump.BurstCount(W3Jump.LiveMistN, W3Jump.Shock(6.5f)), "typical landing = live counts (mist)");
            Assert.AreEqual(LiveMirror.RingW, W3Jump.SplashWeight(W3Jump.Shock(6.5f)), 1e-6f, "typical landing = live splash weight");
            Assert.AreEqual(Mathf.RoundToInt(110 * 0.6f), W3Jump.BurstCount(W3Jump.LiveSheetN, W3Jump.Shock(0f)), "soft floor 0.6 x live");
            Assert.AreEqual(Mathf.RoundToInt(290 * 1.8f), W3Jump.BurstCount(W3Jump.LiveDropsN, W3Jump.Shock(20f)), "hard cap 1.8 x live");
        }

        [Test] public void Spec_camera_shock_bounded_damped_and_vertical_only()
        {
            for (float s = 0.6f; s <= 1.8f; s += 0.1f)
            {
                Assert.That(-W3Jump.CamShakeY(0f, s), Is.InRange(0.06f - 1e-5f, 0.14f + 1e-5f));
                Assert.AreEqual(0f, W3Jump.CamShakeY(0.25f, s));
                Assert.AreEqual(0f, W3Jump.CamFovPunch(0.35f, s));
                Assert.AreEqual(2f * s, W3Jump.CamFovPunch(0f, s), 1e-5f);
                float prev = W3Jump.CamShakeY(0f, s);
                for (float t = F; t < 0.3f; t += F) { float y = W3Jump.CamShakeY(t, s); Assert.That(y, Is.GreaterThanOrEqualTo(prev - 1e-6f), "monotone decay"); prev = y; }
            }
        }
    }
}
