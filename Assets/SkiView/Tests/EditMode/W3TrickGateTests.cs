using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>Blake 02 trick gates (TRK-TOE-01..04, TRK-FLP-01..04, TRK-EVT-01/02, PM-TRK-01..03) as pure-math tests, plus the
    /// spec crest / air / pose curves. Fixed 1/60 s frames.</summary>
    public class W3TrickGateTests
    {
        const float F = 1f / 60f;
        const float Upper = 0.28f, Fore = 0.26f;   // test arm (any positive pair works: the clamp is geometric)

        // ---------------- TRK-TOE-01 / PM-TRK-01 elbow band + elbow-plane flip ----------------
        [Test] public void TRKTOE01_PMTRK01_clamped_reach_keeps_elbow_120_175()
        {
            for (float d = 0f; d <= 2f * (Upper + Fore); d += 0.005f)
                Assert.That(W3Trick.ElbowDeg(Upper, Fore, W3Trick.ClampReach(Upper, Fore, d)), Is.InRange(120f - 0.01f, 175f + 0.01f), "dist " + d);
            Assert.That(W3Trick.ElbowDeg(Upper, Fore, W3Trick.FreeArmReach(Upper, Fore)), Is.InRange(120f, 175f), "toe-hold free arms");
        }

        [Test] public void TRKTOE01_PMTRK01_elbow_plane_never_flips_more_than_20deg_per_frame()
        {
            var rnd = new System.Random(7); float cur = 0f;
            for (int i = 0; i < 2000; i++)
            {
                float want = (float)rnd.NextDouble() * 360f - 180f;
                float next = W3Trick.ElbowPlaneStep(cur, want, F);
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(cur, next)), Is.LessThanOrEqualTo(20f + 1e-3f));
                cur = next;
            }
        }

        // ---------------- TRK-TOE-02 / PM-TRK-01 handle on ToeLoopAnchorWorld ----------------
        [Test] public void TRKTOE02_PMTRK01_handle_gap_zero_through_toe_hold_window()
        {
            const float handsToToe = 1.2f;   // any hands->toe distance
            for (float t = W3Trick.ToeStrapInS; t <= W3Trick.ToeStrapInS + 5f; t += F)
                Assert.That((1f - W3Trick.ToeHandleTransfer(t)) * handsToToe, Is.LessThanOrEqualTo(0.03f), "t " + t);
            Assert.AreEqual(1f, W3Trick.ToeFootLift(W3Trick.ToeStrapInS), 1e-6f, "foot arrives with the handle");
        }

        // ---------------- TRK-TOE-03 standing leg ----------------
        [Test] public void TRKTOE03_standing_leg_straighter_than_surface_and_hips_above_knee()
        {
            Assert.That(W3Trick.ToeStandCrouch, Is.GreaterThan(W3Trick.SurfaceCrouch));
            Assert.That(W3Jump.HipAboveKneeM(W3Trick.ToeStandCrouch, 0.45f, 0.45f), Is.GreaterThan(0f));
        }

        // ---------------- TRK-TOE-04 entry / release blend ----------------
        [Test] public void TRKTOE04_blend_at_most_025s_and_no_one_frame_teleport()
        {
            float start = -1f, end = -1f, prev = 0f, worst = 0f;
            for (float t = 0f; t <= 1f; t += F)
            {
                float w = W3Trick.ToeHandleTransfer(t);
                if (start < 0f && w > 1e-4f) start = t - F;
                if (end < 0f && w >= 1f - 1e-4f) end = t;
                worst = Mathf.Max(worst, w - prev); prev = w;
            }
            Assert.That(end - start, Is.LessThanOrEqualTo(W3Trick.RegrabBlendS + F + 1e-4f), "entry blend");
            Assert.That(worst, Is.LessThan(0.5f), "no teleport: the handle never covers half the hands-toe gap in one frame");
            prev = 1f; worst = 0f;
            for (float t = 0f; t <= 0.5f; t += F) { float w = W3Trick.ToeHandleRelease(t); worst = Mathf.Max(worst, prev - w); prev = w; }
            Assert.AreEqual(0f, W3Trick.ToeHandleRelease(W3Trick.RegrabBlendS), 1e-6f, "re-grab done in 0.25 s");
            Assert.That(worst, Is.LessThan(0.5f));
        }

        // ---------------- TRK-FLP-01 / PM-TRK-02 worldUpBlend ----------------
        [Test] public void TRKFLP01_PMTRK02_world_up_blend_tapers_from_45_and_is_zero_past_90()
        {
            for (float p = -180f; p <= 180f; p += 0.5f)
            {
                float a = Mathf.Abs(p), w = W3Trick.WorldUpBlend(p);
                if (a <= 45f) Assert.AreEqual(1f, w, 1e-6f, "upright p " + p);
                if (a > 90f) Assert.That(w, Is.LessThanOrEqualTo(0.05f), "inverted p " + p);
                Assert.AreEqual(w, W3Trick.WorldUpBlend(p + 360f), 1e-5f, "wraps, no zenith snap");
            }
        }

        [Test] public void TRKFLP01_world_up_blend_has_no_snap_along_a_flip()
        {
            float vy = W3Trick.LaunchVy(W3Trick.EdgeLoadMin, true), hang = W3Trick.HangTime(vy);
            float prev = 1f, lipschitz = 1.5f / 45f;   // SmoothStep peak slope over the 45 -> 90 deg fade
            float prevP = 0f;
            for (float t = 0f; t <= hang; t += F)
            {
                float p = W3Trick.FlipPitchDeg(t / hang, -1f), w = W3Trick.WorldUpBlend(p);
                Assert.That(Mathf.Abs(w - prev), Is.LessThanOrEqualTo(lipschitz * Mathf.Abs(Mathf.DeltaAngle(prevP, p)) + 1e-4f));
                prev = w; prevP = p;
            }
            Assert.AreEqual(1f, W3Trick.WorldUpBlend(W3Trick.FlipPitchDeg(1f, -1f)), 1e-5f, "blends back to 1 for the landing");
        }

        // ---------------- TRK-FLP-02 / PM-TRK-02 hand-floor gating ----------------
        [Test] public void TRKFLP02_PMTRK02_hand_floor_off_in_flip_and_smooth_after_touchdown()
        {
            Assert.AreEqual(0f, W3Trick.HandFloorWeight(true, 0f));
            Assert.AreEqual(0f, W3Trick.HandFloorWeight(true, 3f));
            Assert.AreEqual(0f, W3Trick.HandFloorWeight(false, 0f), "re-enables only after touchdown");
            Assert.AreEqual(1f, W3Trick.HandFloorWeight(false, W3Trick.RegrabBlendS), 1e-6f);
            float prev = 0f;
            for (float t = 0f; t <= 0.3f; t += F) { float w = W3Trick.HandFloorWeight(false, t); Assert.That(w, Is.GreaterThanOrEqualTo(prev - 1e-6f)); prev = w; }
        }

        // ---------------- PM-TRK-02 pelvis frame-to-frame rotation < 25 deg ----------------
        [Test] public void PMTRK02_flip_root_rotation_under_25deg_per_frame_weakest_legal_launch()
        {
            float vy = W3Trick.LaunchVy(W3Trick.EdgeLoadMin, true);   // weakest launch the crest window allows = fastest rotation
            Assert.That(W3Trick.MaxFlipFrameDeltaDeg(vy, 0f), Is.LessThan(W3Trick.PelvisDeltaMaxDeg));
        }

        // ---------------- TRK-FLP-03 handle stays in the hands ----------------
        [Test] public void TRKFLP03_at_least_one_hand_on_the_handle_through_the_wrap()
        {
            for (float y = 0f; y <= 360f; y += 1f)
            {
                float w = W3Trick.WrapPhase(y);
                Assert.That(W3Trick.WrapLeadGrip(w) + W3Trick.WrapTrailGrip(w), Is.GreaterThanOrEqualTo(1f - 1e-5f), "yaw " + y);
            }
            Assert.AreEqual(1f, W3Trick.WrapLeadGrip(W3Trick.WrapPhase(0f)), "no wrap before 90 deg");
            Assert.AreEqual(0f, W3Trick.WrapHandleBack(0f)); Assert.AreEqual(1f, W3Trick.WrapHandleBack(0.5f)); Assert.AreEqual(0f, W3Trick.WrapHandleBack(1f), 1e-6f);
        }

        // ---------------- TRK-FLP-04 landing absorption ----------------
        [Test] public void TRKFLP04_landing_absorbs_then_recovers_and_spot_opens_before_contact()
        {
            Assert.That(W3Trick.AirCrouch(true, -1f, 0f, 0f), Is.LessThan(W3Trick.SurfaceCrouch));
            Assert.That(W3Trick.AirCrouch(false, -1f, 0f, 0f), Is.LessThan(W3Trick.SurfaceCrouch));
            Assert.AreEqual(W3Trick.SurfaceCrouch, W3Trick.AirCrouch(true, -1f, 0f, W3Trick.FlipLandS), "recovers (no instant idle snap: rig smooths)");
            Assert.That(W3Trick.AirCrouch(true, 0.5f, 0.7f, -1f), Is.GreaterThan(W3Trick.AirCrouch(true, 0.3f, 0.4f, -1f)), "spot open > tuck");
            Assert.AreEqual(360f, Mathf.Abs(W3Trick.FlipPitchDeg(W3Trick.FlipSpotTo, 1f)), 1e-3f, "rotation complete by end of spot");
        }

        // ---------------- TRK-EVT-01 / TRK-EVT-02 / PM-TRK-03 ----------------
        [Test] public void TRKEVT01_two_passes_then_round_over()
        {
            Assert.AreEqual(2, W3TrickRules.NextPassAfter(1, false));
            Assert.AreEqual(0, W3TrickRules.NextPassAfter(2, false));
        }

        [Test] public void TRKEVT02_PMTRK03_fall_zeros_the_trick_in_progress_and_score_is_unchanged()
        {
            var rules = new W3TrickRules(); rules.BeginRound(); rules.BeginPass(1);
            var v = rules.Judge(new TrickAttempt { row = W3TrickRules.IndexOf("B"), rotationOk = true, airPeakM = float.PositiveInfinity, clockAtFinish = 3f });
            Assert.IsTrue(v.credited);
            var pend = new W3PendingCredit(); pend.Start(v);
            Assert.AreEqual(W3PendingCredit.Outcome.Waiting, pend.Step(0.2f, false));
            Assert.AreEqual(W3PendingCredit.Outcome.Zeroed, pend.Step(F, true), "fell inside the 9.17 window");
            Assert.IsFalse(rules.BasicInRound(v.row), "zeroed verdict never committed");
            Assert.AreEqual(2, W3TrickRules.NextPassAfter(1, true), "IWWF 9.08: Pass 2 still skied");
            Assert.AreEqual(0, W3TrickRules.NextPassAfterLegacy(1, true), "switch off: live round-over");
        }

        // ---------------- spec crest / air ----------------
        [Test] public void Spec_crest_theta_044_at_125m_and_clamped()
        {
            Assert.AreEqual(0.44f, W3Trick.CrestTheta(12.5f), 0.005f);
            for (float L = 11.5f; L <= 13.5f; L += 0.5f) Assert.That(W3Trick.CrestTheta(L), Is.InRange(Mathf.Asin(0.15f), Mathf.Asin(0.75f)));
        }

        [Test] public void Spec_window_needs_crest_inward_and_load()
        {
            float c = W3Trick.CrestTheta(12.5f);
            Assert.IsTrue(W3Trick.CrestWindowOpens(c + 0.05f, -0.5f, c, 0.5f));
            Assert.IsTrue(W3Trick.CrestWindowOpens(-c - 0.05f, 0.5f, c, 0.5f), "other wake");
            Assert.IsFalse(W3Trick.CrestWindowOpens(c + 0.05f, 0.5f, c, 0.5f), "moving outward");
            Assert.IsFalse(W3Trick.CrestWindowOpens(c + 0.09f, -0.5f, c, 0.5f), "off the crest");
            Assert.IsFalse(W3Trick.CrestWindowOpens(c, -0.5f, c, 0.34f), "edge load < 0.35");
            float load = 1f; for (int i = 0; i < 30; i++) load = W3Trick.EdgeLoadStep(load, false, F);
            Assert.AreEqual(Mathf.Exp(-4f * 0.5f), load, 1e-3f, "flattening out decays exp(-4 dt)");
        }

        [Test] public void Spec_launch_hang_times_and_legal_launch_clears_denial_height([Values(false, true)] bool flip)
        {
            Assert.AreEqual(0.49f, W3Trick.HangTime(W3Trick.LaunchVy(0f, false)), 0.005f);
            Assert.AreEqual(0.86f, W3Trick.HangTime(W3Trick.LaunchVy(1f, false)), 0.005f);
            float y = 0f, vy = W3Trick.LaunchVy(W3Trick.EdgeLoadMin, flip), peak = 0f; int n = 0;
            while (!W3Trick.AirStep(ref y, ref vy, F) && n < 600) { peak = Mathf.Max(peak, y); n++; }
            Assert.Less(n, 600, "lands");
            Assert.That(peak, Is.GreaterThanOrEqualTo(W3Trick.AirMinM(flip)), "a legal crest launch is never denied 'No wake lift'");
            Assert.AreEqual(0f, y); Assert.AreEqual(0f, vy);
        }
    }
}
