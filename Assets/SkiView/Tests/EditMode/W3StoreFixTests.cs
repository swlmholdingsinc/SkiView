using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>10c-store-fix-v3 (Karthik / Blake SIGNOFF-v2 28 Nov 2026): J1 world trunk wired to the render, side-slide blend on entry AND exit
    /// (per-frame steps executed at 30/60/120 fps), CompleteSpin yaw error as an executed pure function, rules-only Flip pose classification,
    /// and the poses-need-crest_air ship rule. Switch OFF stays byte-identical (Jump.cs hook still behind W3.JumpPose; slide / CompleteSpin live
    /// only on the W3 deck engine; the config guard can only turn poses OFF; pose classification does not force w3_trick_poses on).
    /// Labels: everything here is DERIVED or executed pure math; the ramp sign is a DESIGN TARGET until TRK-CAP-01.</summary>
    public class W3StoreFixTests
    {
        const float RampSinA_1p80 = 0.2554f;
        static readonly float[] Fps = { 30f, 60f, 120f };
        static string Dir() { string d = Path.Combine(Application.dataPath, "SkiView", "Scripts"); if (!Directory.Exists(d)) Assert.Inconclusive("scripts folder not found"); return d; }
        static string Read(string rel) => File.ReadAllText(Path.Combine(Dir(), rel));
        static float Step(float a, float b) => Mathf.Abs(Mathf.DeltaAngle(a, b));

        // ---------------- (1) J1 ----------------
        [Test] public void J1_ramp_trunk_world_is_41_then_49_and_local_uses_the_design_target_sign()
        {
            Assert.AreEqual(-1, W3Jump.RampLocalFromWorldSign, "spec §3.1 default until TRK-CAP-01 (DESIGN TARGET)");
            Assert.AreEqual(41f, W3Jump.RampTrunkWorldDeg(0f), 1e-4f);
            Assert.AreEqual(41f, W3Jump.RampTrunkWorldDeg(0.3f), 1e-4f);
            Assert.That(W3Jump.RampTrunkWorldDeg(0.67f), Is.InRange(W3Jump.K3TrunkWorldDeg - W3Jump.K3TrunkTolDeg, W3Jump.K3TrunkWorldDeg + W3Jump.K3TrunkTolDeg));
            Assert.AreEqual(49f, W3Jump.RampTrunkWorldDeg(1f), 1e-4f);
            for (float t = 0.67f; t <= 1f; t += 0.02f)
                Assert.That(W3Jump.RampTrunkWorldDeg(t), Is.InRange(W3Jump.K3TrunkWorldDeg - W3Jump.K3TrunkTolDeg, W3Jump.K4TrunkWorldEndDeg + 1e-4f), "K4 tau " + t);
            float local = W3Jump.RampPitchLocalDeg(0.3f, RampSinA_1p80);
            Assert.AreEqual(26.2f, local, 0.15f, "spec §3.1: 41 world ≈ 26.2 local with sign -1");
            Assert.AreEqual(W3Jump.RampTrunkWorldDeg(0.3f) + W3Jump.RampLocalFromWorldSign * W3Jump.RampDeg(RampSinA_1p80), local, 1e-5f);
            Assert.AreEqual(34.2f, W3Jump.RampPitchLocalDeg(1f, RampSinA_1p80), 0.15f, "K4 end 49 world ≈ 34.2 local");
        }

        [Test] public void J1_rendered_ramp_pitch_follows_the_world_target_not_jumpPitch_executed()
        {
            // Executes the same step the game calls every frame (SkiViewGame.W3RampPitch = W3Jump.RampRenderStepDeg).
            foreach (float fps in Fps)
            {
                float dt = 1f / fps, cur = 0f, prevCur = 0f, ramp = 1.0f; int n = Mathf.CeilToInt(ramp / dt);
                for (int i = 1; i <= n; i++)
                {
                    float tau = Mathf.Min(1f, i * dt / ramp), world = W3Jump.RampTrunkWorldDeg(tau);
                    cur = W3Jump.RampRenderStepDeg(cur, world, RampSinA_1p80, dt);
                    float want = world + W3Jump.RampLocalFromWorldSign * W3Jump.RampDeg(RampSinA_1p80);
                    Assert.LessOrEqual(Mathf.Abs(cur - prevCur), W3Jump.BodyRateDegPerS * dt + 1e-3f, "rendered pitch changes at most BodyRateDegPerS x dt per frame " + fps + " fps frame " + i);
                    prevCur = cur;
                    if (i * dt >= 0.2f)
                    {
                        Assert.AreEqual(want, cur, 1e-3f, "settled on LocalFromWorld(RampTrunkWorldDeg)");
                        float renderedWorld = W3Jump.WorldTrunkFromLocalDeg(cur, W3Jump.RampDeg(RampSinA_1p80), W3Jump.RampLocalFromWorldSign);
                        Assert.AreEqual(world, renderedWorld, 1e-3f, "with the in-tree sign being right, the rendered world trunk IS RampTrunkWorldDeg");
                        Assert.That(renderedWorld, Is.InRange(W3Jump.K3TrunkWorldDeg - W3Jump.K3TrunkTolDeg, W3Jump.K4TrunkWorldEndDeg + 1e-3f));
                    }
                }
            }
        }

        [Test, Category("TRK-CAP-01")]
        public void J1_if_the_ramp_sign_is_wrong_the_rendered_trunk_misses_by_two_alpha_DESIGN_TARGET_until_TRKCAP01()
        {
            // [DESIGN TARGET] The sign is NOT measured. This test pins the size of the miss under each hypothesis so a wrong in-tree sign is
            // unmistakable, and names what confirms it: Diego's TRK-CAP-01 device capture of the K3/K4 world trunk with w3_jump_pose ON.
            float a = W3Jump.RampDeg(RampSinA_1p80);
            Assert.AreEqual(14.8f, a, 0.05f);
            // hypothesis A (spec §3.1, in-tree): local = world - alpha. The render lands on the target.
            Assert.AreEqual(0f, W3Jump.RampTrunkMissDeg(0.3f, RampSinA_1p80, -1), 1e-4f, "K3 miss if the spec sign is right");
            Assert.AreEqual(0f, W3Jump.RampTrunkMissDeg(1f, RampSinA_1p80, -1), 1e-4f, "K4 miss if the spec sign is right");
            // hypothesis B (store OFF Jump.cs:644/719): local = world + alpha. The same local pitch lands 2 alpha low.
            float k3 = W3Jump.RampTrunkMissDeg(0.3f, RampSinA_1p80, +1), k4 = W3Jump.RampTrunkMissDeg(1f, RampSinA_1p80, +1);
            Assert.AreEqual(-2f * a, k3, 1e-3f); Assert.AreEqual(-2f * a, k4, 1e-3f);
            Assert.AreEqual(-29.6f, k3, 0.1f, "~30 deg miss at K3");
            Assert.AreEqual(11.4f, 41f + k3, 0.1f, "K3 world trunk would render ~11.4 deg, not 41");
            Assert.AreEqual(19.4f, 49f + k4, 0.1f, "K4 end world trunk would render ~19.4 deg, not 49");
            Assert.That(41f + k3, Is.Not.InRange(W3Jump.K3TrunkWorldDeg - W3Jump.K3TrunkTolDeg, W3Jump.K3TrunkWorldDeg + W3Jump.K3TrunkTolDeg), "outside the closed K3 band: a FAIL if hypothesis B is true");
            // flipping the constant to +1 is exactly the fix if B is true: assumed +1, true +1 -> 0 miss.
            Assert.AreEqual(0f, W3Jump.WorldTrunkFromLocalDeg(W3Jump.LocalFromWorldDeg(41f, a, +1), a, +1) - 41f, 1e-4f);
            Assert.AreEqual(-1, W3Jump.RampLocalFromWorldSign, "if this changes, update this test and the hypothesis labels together");
        }

        [Test] public void J1_Jump_cs_hook_and_the_rendered_trunk_line_are_wired_behind_JumpPose()
        {
            string jump = Read("SkiViewGame.Jump.cs");
            const string hook = "if (W3.JumpPose) { jumpTorsoTarget = SkiView.Wave3.W3Jump.RampTrunkWorldDeg(tau); jumpPitch = W3RampPitch(jumpTorsoTarget, dt); }";
            StringAssert.Contains(hook, jump);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(jump, System.Text.RegularExpressions.Regex.Escape(hook)).Count);
            StringAssert.Contains("[DESIGN TARGET] until TRK-CAP-01", jump);
            StringAssert.Contains("jumpTorsoTarget = torsoW; jumpCrouch = SkierPoses.CrouchForKnee(kneeT); jumpPitch = torsoW + rampDeg; jumpHandleIn = tp.takeoffHandleIn;", jump);
            StringAssert.DoesNotContain("jumpTorsoTarget = jumpPitch - rampDeg", jump);
            // the store rig-param line is untouched; the W3 line follows it, behind W3.JumpPose, Ramp phase only, and reads w3RampPitch
            const string store = "rig.jumpCrouch = j ? jumpCrouch : -1f; rig.jumpPitchDeg = j ? jumpPitch + (float.IsNaN(jumpTorsoTarget) ? 0f : torsoTrim) : 0f; rig.jumpHandleIn = j ? jumpHandleIn : 0f;";
            int s = jump.IndexOf(store); Assert.Greater(s, 0, "store JumpRigParams line unchanged");
            int w = jump.IndexOf("if (j && W3.JumpPose && (jphase == JPhase.Ramp || jphase == JPhase.Flight)) rig.jumpPitchDeg = SkiView.Wave3.W3Jump.RenderedJumpPitchDeg(jumpPitch, jumpTorsoTarget, torsoTrim, jphase == JPhase.Ramp, w3RampPitch);", s);
            Assert.Greater(w, s); Assert.Less(w - s, 400, "the W3 render line directly follows the store line");
            StringAssert.Contains("RenderedJumpPitchDeg(jumpPitch, jumpTorsoTarget, torsoTrim, jphase == JPhase.Ramp, w3RampPitch)", jump);
            string math = Read("Wave3/W3JumpMath.cs");
            StringAssert.Contains("[DESIGN TARGET] until Diego's TRK-CAP-01", math);
            StringAssert.Contains("public const int RampLocalFromWorldSign = -1;", math);
            StringAssert.Contains("LocalFromWorldDeg(RampTrunkWorldDeg(tau), RampDeg(rampSinA))", math);
            StringAssert.Contains("W3Jump.RampRenderStepDeg(w3RampPitch, worldTargetDeg, RampSinA, dt)", Read("SkiViewGame.Wave3Jump.cs"));
        }

        [Test, Category("PLACEHOLDER")]
        public void J1_torsoTrim_is_carried_in_Ramp_and_Flight_so_a_nonzero_trim_does_not_step_at_takeoff_PLACEHOLDER()
        {
            // torsoTrim is a store-only field, not in the box tree. ±5 deg is a PLACEHOLDER so the continuity is pinned
            // until Diego's value is known. Both phases add the same trim (the store rule) when the torso target is set.
            float alpha = W3Jump.RampDeg(RampSinA_1p80);
            float rampLocal = W3Jump.LocalFromWorldDeg(W3Jump.RampTrunkWorldDeg(1f), alpha);   // settled K4-end local
            float flightPitch = 8f;   // Flight uses a different pitch formula (jumpVisualTip + bodyFwd); only the TRIM must be continuous
            foreach (float trim in new[] { 0f, 5f, -5f })   // PLACEHOLDER
            {
                float r0 = W3Jump.RenderedJumpPitchDeg(rampLocal, 49f, 0f, true, rampLocal);
                float rT = W3Jump.RenderedJumpPitchDeg(rampLocal, 49f, trim, true, rampLocal);
                float f0 = W3Jump.RenderedJumpPitchDeg(flightPitch, 20f, 0f, false, rampLocal);
                float fT = W3Jump.RenderedJumpPitchDeg(flightPitch, 20f, trim, false, rampLocal);
                Assert.AreEqual(rampLocal, r0, 1e-4f);
                Assert.AreEqual(flightPitch, f0, 1e-4f);
                Assert.AreEqual(trim, rT - r0, 1e-4f, "Ramp adds the trim");
                Assert.AreEqual(trim, fT - f0, 1e-4f, "Flight adds the same trim");
                Assert.AreEqual(rT - r0, fT - f0, 1e-4f, "Ramp→Flight step from the trim is 0 (both sides add it)");
                // same underlying pitch, same non-NaN target: the rendered values are equal, so there is no takeoff step at all
                Assert.AreEqual(
                    W3Jump.RenderedJumpPitchDeg(rampLocal, 49f, trim, true, rampLocal),
                    W3Jump.RenderedJumpPitchDeg(rampLocal, 49f, trim, false, rampLocal), 1e-4f);
            }
            // a NaN target (Approach / late Landing) adds no trim, in either phase
            Assert.AreEqual(rampLocal, W3Jump.RenderedJumpPitchDeg(rampLocal, float.NaN, 5f, true, rampLocal), 1e-4f);
            Assert.AreEqual(flightPitch, W3Jump.RenderedJumpPitchDeg(flightPitch, float.NaN, 5f, false, rampLocal), 1e-4f);
        }

        // ---------------- (2) side slide: entry AND exit, per-frame steps, 30/60/120 fps ----------------
        struct SlideRun { public List<float> yaw; public int frames, entryFrame, exitTriggerFrame, doneFrame; public float dt; }
        static SlideRun RunSlide(float fps, float startYaw, int dir, bool facingBack)
        {
            float dt = 1f / fps, hold = dir >= 0 ? 90f : -90f, exitTo = facingBack ? 180f : 0f;
            var s = W3Trick.SideSlide.Begin(startYaw, hold, exitTo);
            var r = new SlideRun { yaw = new List<float> { startYaw }, dt = dt, entryFrame = -1, exitTriggerFrame = -1, doneFrame = -1 };
            for (int i = 1; i <= (int)(3f * fps); i++)
            {
                float y = s.Step(dt); r.yaw.Add(y);
                if (r.entryFrame < 0 && Step(y, hold) < 1e-3f) r.entryFrame = i;
                if (r.exitTriggerFrame < 0 && s.exiting) r.exitTriggerFrame = i;
                if (s.done) { r.doneFrame = i; break; }
            }
            r.frames = r.yaw.Count - 1; return r;
        }

        [Test] public void Side_slide_blend_is_whole_frames_and_never_longer_than_025s()
        {
            Assert.AreEqual(0.25f, W3Trick.SideSlideBlendS, 1e-6f);
            Assert.AreEqual(7f / 30f, W3Trick.WholeFrameBlendS(1f / 30f), 1e-5f, "30 fps: 7 whole frames = 0.2333 s (v1's 8 frames = 0.2667 s was over)");
            Assert.AreEqual(0.25f, W3Trick.WholeFrameBlendS(1f / 60f), 1e-4f);
            Assert.AreEqual(0.25f, W3Trick.WholeFrameBlendS(1f / 120f), 1e-4f);
            foreach (float fps in new[] { 24f, 30f, 45f, 60f, 90f, 120f, 144f, 240f })
                Assert.LessOrEqual(W3Trick.WholeFrameBlendS(1f / fps), 0.25f + W3Trick.SlideBlendTolS, fps + " fps");
            // the pure blend: first sample stays at the start, last is the exact target (180 -> -90 ends at -90, not 270)
            Assert.AreEqual(0f, W3Trick.SlideYaw(0f, 90f, 0f, 0.25f), 1e-4f);
            Assert.AreEqual(90f, W3Trick.SlideYaw(0f, 90f, 0.25f, 0.25f), 1e-4f);
            Assert.AreEqual(-90f, W3Trick.SlideYaw(180f, -90f, 0.25f, 0.25f), 1e-4f);
            float mid = W3Trick.SlideYaw(0f, 90f, 0.12f, 0.25f); Assert.That(mid, Is.GreaterThan(0.5f).And.LessThan(89.5f));
        }

        [Test] public void Side_slide_entry_and_exit_per_frame_steps_at_30_60_120_fps()
        {
            int runs = 0;
            foreach (float fps in Fps)
                foreach (float start in new[] { 0f, 180f })
                    foreach (int dir in new[] { 1, -1 })
                        foreach (bool back in new[] { false, true })
                        {
                            var r = RunSlide(fps, start, dir, back); runs++;
                            string tag = $"{fps} fps start {start} dir {dir} exit-back {back}";
                            float dt = r.dt, hold = dir >= 0 ? 90f : -90f, exitTo = back ? 180f : 0f, cap = W3Trick.SlideMaxStepDegPerS * dt + 1e-3f;
                            Assert.Greater(r.doneFrame, 0, tag + ": the slide finishes");
                            // ---- every frame step, entry through exit, including the last one into the exit yaw ----
                            float worst = 0f; int worstAt = 0;
                            for (int i = 1; i < r.yaw.Count; i++) { float st = Step(r.yaw[i - 1], r.yaw[i]); if (st > worst) { worst = st; worstAt = i; } }
                            Assert.LessOrEqual(worst, cap, $"{tag}: largest per-frame step {worst:0.00} deg at frame {worstAt} (cap {cap:0.00})");
                            Assert.Less(worst, 0.25f * 90f, tag + ": nowhere near a one-frame 90 deg snap");
                            // ---- entry ----
                            Assert.Greater(r.entryFrame, 1, tag + ": entry is not a snap on the first frame");
                            Assert.LessOrEqual(r.entryFrame * dt, W3Trick.SideSlideBlendS + W3Trick.SlideBlendTolS, $"{tag}: entry lands on ±90 at {r.entryFrame * dt:0.0000} s");
                            Assert.Less(Step(r.yaw[1], start), cap, tag + ": first entry frame is a small step");
                            for (int i = r.entryFrame; i < r.exitTriggerFrame; i++) Assert.Less(Step(r.yaw[i], hold), 1e-3f, tag + ": holds ±90 exactly between the blends");
                            // ---- exit: from the last frame on the hold yaw to the exit yaw, <= 0.25 s and no 90 deg frame ----
                            Assert.Greater(r.exitTriggerFrame, r.entryFrame, tag);
                            float exitSpan = (r.doneFrame - r.exitTriggerFrame) * dt;
                            Assert.LessOrEqual(exitSpan, W3Trick.SideSlideBlendS + W3Trick.SlideBlendTolS, $"{tag}: exit blend {exitSpan:0.0000} s");
                            Assert.Greater(r.doneFrame - r.exitTriggerFrame, 1, tag + ": exit spans several frames");
                            float exitWorst = 0f; for (int i = r.exitTriggerFrame + 1; i <= r.doneFrame; i++) exitWorst = Mathf.Max(exitWorst, Step(r.yaw[i - 1], r.yaw[i]));
                            Assert.LessOrEqual(exitWorst, cap, $"{tag}: exit largest step {exitWorst:0.00}");
                            Assert.Less(Step(r.yaw[r.doneFrame - 1], exitTo), cap, tag + ": the final step INTO the exit yaw is not a 90 deg snap");
                            // ---- FinishSideSlide's own `trickYaw = facing` is a zero step because the blend already landed there ----
                            Assert.Less(Step(r.yaw[r.doneFrame], exitTo), 1e-4f, tag + ": exit lands exactly on 0 / 180");
                            // ---- timing: the slide still ends at the main 0.85 s (within one frame) ----
                            Assert.That(r.doneFrame * dt, Is.InRange(W3Trick.SideSlideTotalS - W3Trick.SlideBlendTolS, W3Trick.SideSlideTotalS + dt + W3Trick.SlideBlendTolS), tag);
                        }
            Assert.AreEqual(3 * 2 * 2 * 2, runs);
        }

        [Test] public void Side_slide_steps_stay_capped_with_frame_time_jitter_and_the_final_snap_is_zero()
        {
            // Emulates the engine loop: Step, countdown, FinishSideSlide only once the exit blend is done (v3).
            // v2 finished when trickSlideT hit 0, which cut the exit short in ~12% of jittered slides and snapped up to 4.4°.
            var rnd = new System.Random(12345); int slides = 0, wouldHaveCut = 0; float worstV2snap = 0f, worstFinish = 0f;
            for (int k = 0; k < 400; k++)
            {
                float start = (k & 1) == 0 ? 0f : 180f; int dir = (k & 2) == 0 ? 1 : -1; bool back = (k & 4) != 0;
                float exitTo = back ? 180f : 0f;
                var sl = W3Trick.SideSlide.Begin(start, dir * 90f, exitTo);
                float prev = start, clock = W3Trick.SideSlideTotalS, t = 0f, lastDt = 0f;
                bool v2WouldFinish = false; float v2Snap = 0f;
                for (int i = 0; i < 4000 && !sl.done; i++)
                {
                    float dt = 1f / 120f + (float)rnd.NextDouble() * (1f / 30f - 1f / 120f); lastDt = dt; t += dt;
                    float y = sl.Step(dt);
                    Assert.LessOrEqual(Step(prev, y), W3Trick.SlideMaxStepDegPerS * dt + 1e-3f, $"jitter run {k} frame {i} dt {dt:0.0000}");
                    clock -= dt;
                    // v2 rule (not used to finish): countdown hit 0 while the exit was still running
                    if (!v2WouldFinish && clock <= 0f && !sl.done) { v2WouldFinish = true; v2Snap = Step(y, exitTo); }
                    if (W3Trick.SideSlideMayFinish(sl.done, clock))
                    {   // the same predicate the engine uses; a mutant that also finishes on countdown <= 0 fails the snap==0 assert
                        prev = y; break;
                    }
                    prev = y;
                }
                Assert.IsTrue(sl.done, "run " + k + ": the slide ends only once the exit blend completes");
                Assert.IsTrue(W3Trick.SideSlideMayFinish(sl.done, clock), "engine predicate agrees");
                float finishSnap = Step(prev, exitTo);   // FinishSideSlide's trickYaw = facing
                Assert.AreEqual(0f, finishSnap, 1e-4f, $"jitter run {k}: final snap is 0 (the blend already landed); last dt {lastDt:0.0000}");
                Assert.LessOrEqual(finishSnap, W3Trick.SlideMaxStepDegPerS * lastDt + 1e-3f, "and certainly <= the per-frame cap");
                if (v2WouldFinish) { wouldHaveCut++; worstV2snap = Mathf.Max(worstV2snap, v2Snap); }
                worstFinish = Mathf.Max(worstFinish, t); slides++;
            }
            Assert.AreEqual(400, slides);
            Assert.Greater(wouldHaveCut, 0, "the seed must include countdown-cuts so this test would have failed under the v2 finish rule");
            Assert.Greater(worstV2snap, 1e-3f, "those cuts left a residual snap under v2");
        }

        [Test] public void Side_slide_engine_uses_the_blend_in_and_out_source_wiring()
        {
            string eng = Read("SkiViewGame.Wave3DeckEngine.cs");
            StringAssert.DoesNotContain("trickYaw = dir >= 0 ? 90f : -90f;", eng, "no entry snap");
            StringAssert.Contains("w3Slide = W3Trick.SideSlide.Begin(trickYaw, dir >= 0 ? 90f : -90f, trickFacingBack ? 180f : 0f);", eng);
            StringAssert.Contains("trickYaw = w3Slide.Step(dt);", eng);
            StringAssert.Contains("if (w3Slide.started && !w3Slide.done)", eng);
            StringAssert.Contains("if (!W3Trick.SideSlideMayFinish(w3Slide.done, trickSlideT)) trickSlideT = Mathf.Max(trickSlideT, 1e-4f);", eng);
            StringAssert.Contains("else { trickSlideT = 0f; FinishSideSlide(); }", eng);
            StringAssert.DoesNotContain("if (trickSlideT <= 0f) FinishSideSlide();", eng, "v2 countdown finish is gone");
            StringAssert.DoesNotContain("Mathf.Abs(Mathf.DeltaAngle(trickYaw, 90f)) < 20f", eng, "main's keep-~90 snap is gone");
            int fin = eng.IndexOf("void FinishSideSlide()"); Assert.Greater(fin, 0);
            string body = eng.Substring(fin, 520);
            StringAssert.Contains("already there: the exit blend", body);
        }

        // ---------------- (3) yaw error before the snap: pure function, executed ----------------
        [Test] public void CompleteYaw_reports_the_pre_snap_error_on_unclamped_engine_shaped_yaw_including_misses_beyond_rate_dt()
        {
            // No test-local remainder clamp. Yaw is accumulated as yaw += sign * rate * dt for a chosen step count, which can over- or
            // under-rotate by more than rate×dt. CompleteYaw must report that miss (so a snap-first / always-0 mutant fails).
            // |err| ≤ rate×dt is asserted only when the accumulated miss is within the bound; when the miss is larger, the test asserts
            // the bound is violated and the function reports it. The engine-produced error (AdvanceTrickSpin's own clamp, run in-engine)
            // is still UNVERIFIED until a device or engine run.
            int cases = 0, within = 0, beyond = 0;
            foreach (float fps in Fps)
            {
                float dt = 1f / fps;
                foreach (float rate in new[] { W3AirSpin.SurfaceRateDegS, 600f, W3AirSpin.MaxRateDegS(dt) })
                    foreach (bool startBack in new[] { false, true })
                        foreach (float target in new[] { 180f, 360f, 540f, 720f })
                            foreach (float sgn in new[] { 1f, -1f })
                            {
                                float step = sgn * rate * dt; int nExact = Mathf.Max(1, Mathf.RoundToInt(target / (rate * dt)));
                                bool endBack = startBack ^ ((Mathf.RoundToInt(target / 180f) & 1) == 1);
                                foreach (int extra in new[] { -4, -2, -1, 0, 1, 2, 4 })   // frames relative to a near-complete rotation
                                {
                                    int n = Mathf.Max(0, nExact + extra);
                                    float yaw = startBack ? 180f : 0f;
                                    for (int i = 0; i < n; i++) yaw += step;   // UNCLAMPED: no "if (|step| > |remain|) step = remain"
                                    var yc = W3Trick.CompleteYaw(yaw, endBack); cases++;
                                    string tag = $"{fps} fps rate {rate:0} start back {startBack} {sgn * target} extra {extra} n {n}";
                                    float miss = Step(yaw, yc.snapYaw);
                                    Assert.AreEqual(endBack ? 180f : 0f, yc.snapYaw, tag);
                                    Assert.AreEqual(miss, yc.err, 1e-3f, tag + ": reports the pre-snap miss (a snap-first mutant returns 0)");
                                    Assert.AreEqual(miss > 45f, yc.falls, tag);
                                    Assert.AreEqual(miss <= 25f, yc.rotationOk, tag);
                                    if (miss <= rate * dt + 1e-3f) { Assert.LessOrEqual(yc.err, rate * dt + 1e-3f, tag + ": |err| <= rate x dt"); within++; }
                                    else { Assert.Greater(yc.err, rate * dt, tag + ": miss > rate x dt is reported, so this assert can fail"); beyond++; }
                                }
                            }
            }
            Assert.Greater(cases, 0); Assert.Greater(within, 0); Assert.Greater(beyond, 0, "must include over- and under-rotation by more than rate x dt");
        }

        [Test] public void CompleteYaw_reports_real_under_rotation_main_gates_unchanged_45_fall_25_credit()
        {
            // an under-rotation of exactly one step (rate x dt) is the bound: err == rate x dt, credited iff <= 25, falls iff > 45
            foreach (float fps in Fps)
            {
                float dt = 1f / fps;
                foreach (float rate in new[] { W3AirSpin.SurfaceRateDegS, W3AirSpin.MaxRateDegS(dt) })
                {
                    float miss = rate * dt; var yc = W3Trick.CompleteYaw(180f - miss, true);
                    Assert.AreEqual(miss, yc.err, 1e-3f); Assert.LessOrEqual(yc.err, rate * dt + 1e-3f);
                    Assert.AreEqual(miss <= 25f, yc.rotationOk, $"{fps} fps rate {rate:0}: credit iff err {miss:0.0} <= 25");
                    Assert.AreEqual(miss > 45f, yc.falls, $"{fps} fps rate {rate:0}: fall iff err {miss:0.0} > 45");
                }
            }
            Assert.AreEqual(10f, W3Trick.CompleteYaw(170f, true).err, 1e-3f, "old snap-first code would report 0");
            Assert.AreEqual(180f, W3Trick.CompleteYaw(0f, true).err, 1e-3f);
            Assert.IsFalse(W3Trick.CompleteYaw(45f, false).falls); Assert.IsTrue(W3Trick.CompleteYaw(45.01f, false).falls);
            Assert.IsTrue(W3Trick.CompleteYaw(25f, false).rotationOk); Assert.IsFalse(W3Trick.CompleteYaw(25.01f, false).rotationOk);
            Assert.AreEqual(0f, W3Trick.CompleteYaw(360f, false).err, 1e-3f, "wraps");
        }

        [Test] public void CompleteSpin_calls_the_pure_function_before_the_snap_source_order()
        {
            string eng = Read("SkiViewGame.Wave3DeckEngine.cs");
            int cs = eng.IndexOf("void CompleteSpin()"); Assert.Greater(cs, 0);
            int call = eng.IndexOf("W3Trick.CompleteYaw(trickYaw, trickFacingBack)", cs), fall = eng.IndexOf("if (yc.falls)", cs);
            int snap = eng.IndexOf("trickYaw = yc.snapYaw;", cs), credit = eng.IndexOf("W3DeckCredit(code, rev, wake, ok);", cs);
            Assert.Greater(call, cs); Assert.Less(call, fall); Assert.Less(fall, snap); Assert.Less(snap, credit);
            StringAssert.DoesNotContain("trickYaw = trickFacingBack ? 180f : 0f;   // snap after", eng.Substring(cs, 2500));
        }

        // ---------------- (4) rules-only Flip pose classification + the poses-need-crest_air ship rule ----------------
        [Test] public void Rules_only_flips_get_Flip_pose_not_SurfaceSpin_and_poses_are_not_forced_on()
        {
            foreach (string c in new[] { "BFL", "FFL", "BFLB", "BFLO", "FFLB" })
            {
                Assert.AreEqual(TrickPoseMode.Flip, W3TrickRules.Table[W3TrickRules.IndexOf(c)].pose, c);
                Assert.AreEqual(TrickPoseMode.Flip, W3Trick.PoseMode(-1, TrickPoseMode.None, false, true, 180f, c), c);
            }
            Assert.AreEqual(TrickPoseMode.SurfaceSpin, W3Trick.PoseMode(-1, TrickPoseMode.None, false, true, 180f, "B"));
            Assert.AreEqual(TrickPoseMode.HandleWrap, W3Trick.PoseMode(-1, TrickPoseMode.None, false, true, 360f, "O"));
            Assert.AreEqual(TrickPoseMode.ToeHold, W3Trick.PoseMode(-1, TrickPoseMode.None, true, true, 180f, "BFL"));
            Assert.AreEqual(TrickPoseMode.SurfaceSpin, W3Trick.PoseMode(-1, TrickPoseMode.None, false, true, 180f, null));
            Assert.AreEqual(TrickPoseMode.HandleWrap, W3Trick.PoseMode(-1, TrickPoseMode.None, false, true, 360f, null));
            Assert.AreEqual(TrickPoseMode.None, W3Trick.PoseMode(-1, TrickPoseMode.None, false, false, 0f, null));
            string rig = Read("SkiViewGame.Wave3Trick.cs");
            StringAssert.Contains("bool on = W3.TrickPoses && trickMode && mode == Mode.Trick", rig);
            StringAssert.Contains("W3Trick.PoseMode(w3ForceRow, W3KeysPose(), trickToeHandsFree, TrickSpinning, W3SpinTargetDeg, running)", rig);
        }

        [Test] public void Poses_need_crest_air_when_the_deck_has_flips_truth_table_executed()
        {
            foreach (bool poses in new[] { false, true })
                foreach (bool crest in new[] { false, true })
                    foreach (bool flips in new[] { false, true })
                    {
                        bool eff = W3Trick.PosesAllowed(poses, crest, flips);
                        string tag = $"poses {poses} crest_air {crest} deckFlips {flips}";
                        Assert.IsTrue(!eff || poses, tag + ": never turns poses ON");
                        Assert.AreEqual(poses && (crest || !flips), eff, tag);
                    }
            Assert.IsFalse(W3Trick.PosesAllowed(true, false, true), "poses + deck flips without crest_air is rejected (held OFF)");
            Assert.IsTrue(W3Trick.PosesAllowed(true, true, true), "w3_all (crest_air ON) is untouched");
            Assert.IsFalse(W3Trick.PosesAllowed(false, true, true), "poses OFF stays OFF");
            Assert.IsFalse(W3Trick.PosesAllowed(false, false, false), "all OFF stays OFF (byte-identical)");
        }

        [Test] public void Config_guard_sits_in_W3DeckGate_before_the_pinned_return_and_never_sets_a_switch_ON()
        {
            string bridge = Read("SkiViewGame.Wave3DeckBridge.cs");
            int g = bridge.IndexOf("f.TrickPoses = SkiView.Wave3.W3Trick.PosesAllowed(f.TrickPoses, f.TrickCrestAir, W3TrickDeckPorted);"), ret = bridge.IndexOf("if (W3TrickDeckPorted || over) { w3DeckNote =");
            int gate = bridge.IndexOf("static W3Flags W3DeckGate(W3Flags f)");
            Assert.Greater(g, gate); Assert.Less(g, ret, "guard runs before the ported pass-through return");
            StringAssert.Contains("if (W3TrickDeckPorted || over) { w3DeckNote = \"trick_deck=\" + (W3TrickDeckPorted ? \"ported\" : \"bridge-override\"); return f; }", bridge);
            StringAssert.Contains("f.TrickCrestAir = false; f.TrickPoses = false; f.TrickRules = false; f.TrickKeys = false;", bridge);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(bridge + Read("SkiViewGame.Wave3DeckEngine.cs"), @"f\.Trick\w+\s*=\s*true"), "no path turns a w3_trick_* switch ON");
            StringAssert.Contains("poses_guard=OFF", bridge);
        }
    }
}
