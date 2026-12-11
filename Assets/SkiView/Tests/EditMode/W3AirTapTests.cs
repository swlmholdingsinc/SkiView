using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>v3.1 late-tap rule for w3_trick_crest_air (Karthik 27 Nov 2026) and Blake's regrade criteria.
    /// A chain tap whose +180 would need more than the [DERIVED] clamp to finish >= 1 frame before predicted landing is REJECTED: no extra
    /// rotation, no chain count, a 'too late' cue (W3AirTapGate.Rejected) fires once, the committed trick lands and is credited.
    /// The frame loop mirrors TrickStep and the W3KeyTap hook exactly, using the REAL W3Chain, W3AirTapGate, W3AirSpin and W3Trick.AirStep:
    ///   W3AirStep(dt) -> ReadTrickInput (tap: WouldExtend -> gate -> Tap + extend) -> AdvanceTrickSpin(dt) -> CompleteSpin on the water.
    /// Blake criteria -> tests:
    ///   (1) rejection frame == no-tap frame (yaw rate, rig-pose inputs)   Rejected_tap_frame_is_bit_identical_to_the_frame_with_no_tap
    ///   (2) committed trick >= 1 frame before contact, no yaw snap        Committed_trick_finishes_one_frame_before_contact_and_yaw_never_snaps
    ///   (3) cue once per rejected tap, no credit for it                   Cue_fires_exactly_once_per_rejected_tap_and_a_rejected_tap_earns_no_credit
    ///   (4) switch off byte-identical                                     Switch_off_is_byte_identical_*
    /// plus Late_tap_over_the_clamp_is_rejected_..., A_tap_within_the_clamp_is_accepted, and the 4-tap sweep.
    /// v3.4 (Karthik 27 Nov 2026, FINAL for the trick-air add-on this cycle; Blake S-5): the same gate on the CONTACT frame (airborne already cleared, committed trick not credited yet): S5_* tests.
    /// v3.3 (Karthik 27 Nov 2026, ruling S-4 = A): while a trick is committed EVERY fresh mid-air start is rejected whatever the clamp says: S4_* tests, see the v3.3 section below.
    /// v3.2 (Karthik 27 Nov 2026, 11:08 PM): the same rule for a FRESH spin start while airborne (BeginSpin, W3KeyTap Begin, R reverse): Fresh_* tests,
    /// same four criteria:  (1) Fresh_rejected_frame_is_bit_identical_to_the_frame_with_no_tap  (2) Fresh_start_runs_finish_one_frame_before_contact_and_yaw_never_snaps
    ///   (3) Fresh_start_cue_fires_once_per_rejection_and_a_rejected_start_earns_no_credit  (4) Fresh_start_switch_off_is_byte_identical_*  and the extended sweep.</summary>
    public class W3AirTapTests
    {
        static readonly int[] Fps = { 30, 60, 120 };
        static readonly float[] Spacing = { 0.05f, 0.10f, 0.15f };

        struct Fr { public int f; public float yaw, remain, target, rate, dYaw; public bool airborne; public int n; public float lastT; public W3KeyMods mods; public bool spinning; }

        sealed class Run
        {
            public List<Fr> fr = new List<Fr>(); public int contact = -1, complete = -1, credits, accepted, outside;
            public List<int> rejFrames = new List<int>(), cueFrames = new List<int>(); public List<W3TapRejection> cues = new List<W3TapRejection>();
            public int finalComplete = -1, freshRejected, freshAccepted, freshBusy, freshAcceptedGround; public float freshYawAtBegin, expectedYaw;
            public int surfaceBeginFrame = -1, credit2Frame = -1, credit2N = -1; public float credit2Snap, landed2Yaw; public bool Fell => credits > 0 && creditSnap > 45f; public float landedYaw, creditSnap, committedTarget; public int committedN; public bool saturated; public int creditN = -1; public int creditFrame = -1;
            public W3AirTapGate gate = new W3AirTapGate();
        }

        static uint Bits(float v) => (uint)BitConverter.SingleToInt32Bits(v);

        /// <summary>Launch at frame 0 (y = 0, vy = vy0) with `launchDeg` committed (chain n = launchDeg / 180); `tapFrames` are chain taps (same direction).
        /// crestAir=false is the switch-off path: no trajectory, surface rate for `offFrames` frames.</summary>
        static Run Go(float vy0, float dt, int[] tapFrames, float launchDeg = 180f, bool crestAir = true, int offFrames = 150, bool gateOn = true, float freshDeg = 180f, int afterCredit = 0)
        {
            var r = new Run(); var chain = new W3Chain(); int tapIdx = 0;
            float y = 0f, vy = vy0, yaw = 0f, remain = launchDeg, target = launchDeg; bool air = crestAir; bool credited = false;
            if (launchDeg > 0f) chain.Tap(0f, 1, W3KeyMods.None, false, false);                      // Begin (tap 1); launchDeg 0 = airborne with NO trick committed (v3.3 uncommitted case)
            for (int k = 1; k < (int)(launchDeg / 180f); k++) chain.Tap(0f, 1, W3KeyMods.None, false, false);   // launch-requested n x 180 (same instant)
            int fmax = crestAir ? 100000 : offFrames;
            for (int f = 0; f < fmax; f++)
            {
                if (f > 0 && air && W3Trick.AirStep(ref y, ref vy, dt)) { air = false; r.contact = f; }
                if (!crestAir || f > 0)
                {
                    // ReadTrickInput (taps)
                    while (tapIdx < tapFrames.Length && tapFrames[tapIdx] == f)
                    {
                        tapIdx++;
                        float now = f * dt;
                        if (!chain.WouldExtend(now, 1))
                        {
                            // v3.2: not a chain extension. Busy -> the chain Ignores it. Otherwise it is a FRESH spin start (BeginSpin / Begin / R reverse of freshDeg).
                            bool busyNow = Mathf.Abs(remain) >= 0.5f;
                            if (busyNow) { r.outside++; r.freshBusy++; continue; }
                            if (!chain.WouldBegin(now, 1, W3KeyMods.None, busyNow)) { r.outside++; continue; }
                            bool okS = !gateOn || r.gate.TryAcceptStart(crestAir, air, chain.active && !credited, target, freshDeg, y, vy, dt, f == r.contact);   // v3.3: committed == a trick is committed in this air (game: trickSpinCode != null; credited on the contact frame)
                            if (!okS) { r.rejFrames.Add(f); r.freshRejected++; continue; }
                            chain.Tap(now, 1, W3KeyMods.None, false, false);          // Begin: chain reset to n = 1 (the live behaviour; the old spin is replaced)
                            r.freshAccepted++; if (!air) r.freshAcceptedGround++; r.freshYawAtBegin = yaw; if (!air && credited) { credited = false; r.surfaceBeginFrame = f; } remain = freshDeg; target = freshDeg; chain.n = Mathf.Max(1, (int)(freshDeg / 180f)); continue;   // R reverse: the whole chain at once (n = rotation / 180)
                        }
                        bool ok = !gateOn || r.gate.TryAccept(crestAir, air, chain.n + 1, remain, target, 180f, y, vy, dt, f == r.contact, chain.active && !credited);
                        if (!ok) { r.rejFrames.Add(f); continue; }
                        chain.Tap(now, 1, W3KeyMods.None, false, false); target += 180f; remain += 180f; r.accepted++;
                    }
                }
                float rate = 0f, dYaw = 0f; bool spinning = Mathf.Abs(remain) >= 0.5f;
                if (spinning)
                {
                    rate = W3AirSpin.EffectiveRate(crestAir, air, W3AirSpin.SurfaceRateDegS, remain, y, vy, dt, out bool sat); r.saturated |= sat;
                    float step = Mathf.Sign(remain) * rate * dt; if (Mathf.Abs(step) > Mathf.Abs(remain)) step = remain;
                    remain -= step; yaw += step; dYaw = step;
                    if (Mathf.Abs(remain) < 0.5f) { if (r.complete < 0) r.complete = f; r.finalComplete = f; }
                }
                else
                {
                    if (r.complete < 0) { r.complete = f; r.finalComplete = f; }
                    if (!air && !credited && crestAir && chain.active)      // CompleteSpin: credit only once back on the water (IWWF 9.15)
                    {
                        credited = true; r.credits++;
                        if (r.credits >= 2) { float w2 = Mathf.Repeat(r.freshYawAtBegin + freshDeg, 360f); r.credit2Frame = f; r.credit2N = chain.n; r.credit2Snap = Mathf.Abs(Mathf.DeltaAngle(yaw, w2)); r.landed2Yaw = yaw; yaw = w2; }   // the normal surface spin after the landing
                        else {
                        r.creditFrame = f; r.creditN = chain.n;
                        float want = (chain.n % 2 == 1) ? 180f : 0f; float err = Mathf.Abs(Mathf.DeltaAngle(yaw, want));
                        r.creditSnap = err; r.landedYaw = yaw; yaw = want; }
                    }
                }
                r.fr.Add(new Fr { f = f, yaw = yaw, remain = remain, target = target, rate = rate, dYaw = dYaw, airborne = air, n = chain.n, lastT = chain.lastT, mods = chain.mods, spinning = spinning });
                if (crestAir && ((credited && (afterCredit == 0 || r.credits >= 2 || f >= r.creditFrame + afterCredit)) || (!air && !chain.active && afterCredit == 0))) break;
            }
            r.committedTarget = target; r.committedN = chain.n; r.cues = r.gate.HasLast ? new List<W3TapRejection> { r.gate.Last } : r.cues;
            r.expectedYaw = r.freshAccepted > 0 ? r.freshYawAtBegin + target : target;   // fresh start replaces the old spin; yaw keeps accumulating (live: trickYaw is not reset)
            return r;
        }

        static IEnumerable<float> LaunchRange(bool flip) { for (int i = 0; i <= 20; i++) yield return W3Trick.LaunchVy(i / 20f, flip); }

        static int[] TapsAt(float spacing, int fps, int count) { var l = new List<int>(); for (int k = 1; k <= count; k++) l.Add(Mathf.RoundToInt(spacing * fps * k)); return l.ToArray(); }

        /// <summary>Chain of 4: taps 1 (launch), 2 and 3 early (frames 1, 2: accepted), then tap 4 (the +180 that makes 720) at frame f. Only the last tap
        /// can exceed the clamp (a single +180 on top of a 180 needs about half the clamp), so this is the late-tap scenario.</summary>
        static int[] Chain4(int f, params int[] more) { var l = new List<int> { 1, 2, f }; l.AddRange(more); return l.ToArray(); }

        /// <summary>First tap-4 frame at 60 fps (low-range wake launch, load 0.25: vy 2.85, hang 0.58 s) that the gate accepts / rejects. At the minimum launch even an
        /// immediate tap 4 is rejected: 720 deg only fits in the shortest hang when it is requested AT launch, which is the derivation of the clamp.</summary>
        static float MidVy => W3Trick.LaunchVy(0.25f, false);

        static void FindFrames(out int accepted, out int rejected)
        {
            accepted = -1; rejected = -1; float dt = 1f / 60f; float vy = MidVy;
            for (int f = 3; f <= 19; f++)
            {
                Run r = Go(vy, dt, Chain4(f));
                if (r.outside > 0) continue;
                if (r.rejFrames.Count == 0 && accepted < 0) accepted = f;
                if (r.rejFrames.Count == 1 && r.accepted == 2 && rejected < 0) rejected = f;
            }
            Assert.GreaterOrEqual(accepted, 3, "an early tap 4 is within the clamp"); Assert.GreaterOrEqual(rejected, 3, "a late tap 4 in the 0.30 s window is over the clamp");
            Assert.Less(accepted, rejected);
        }

        // ---------------- late tap over the clamp: rejected, committed total, credit, cue once ----------------

        [Test] public void Late_tap_over_the_clamp_is_rejected_rotation_equals_committed_total_and_landing_credit_is_granted()
        {
            FindFrames(out _, out int rf); float dt = 1f / 60f; float vy = MidVy;
            Run r = Go(vy, dt, Chain4(rf));
            Assert.AreEqual(1, r.rejFrames.Count); Assert.AreEqual(rf, r.rejFrames[0]);
            Assert.AreEqual(2, r.accepted, "taps 2 and 3 were accepted; the late tap 4 added no rotation");
            Assert.AreEqual(540f, r.committedTarget, "committed total is 540 (3 taps), not 720");
            Assert.AreEqual(3, r.committedN, "the chain did not count the rejected tap");
            Assert.AreEqual(540f, r.landedYaw, 0.01f, "landed yaw == committed total (no snap)");
            Assert.AreEqual(1, r.credits, "landing credit is granted"); Assert.AreEqual(3, r.creditN, "credit is for the committed 540, not the refused 720");
            Assert.AreEqual(1, r.gate.RejectedCount, "the cue fired once"); Assert.AreEqual(4, r.gate.Last.tapIndex, "it was tap 4");
            Assert.Greater(r.gate.Last.needDegS, r.gate.Last.clampDegS, "the need was over the clamp");
            Assert.IsFalse(r.saturated, "the clamp never cut the committed rotation");
            Assert.LessOrEqual(r.complete, r.contact - W3AirSpin.LandingMarginFrames);
            Assert.Less(r.creditSnap, 0.01f);
        }

        [Test] public void A_tap_within_the_clamp_is_accepted()
        {
            FindFrames(out int af, out _); float dt = 1f / 60f; float vy = MidVy;
            Run r = Go(vy, dt, Chain4(af));
            Assert.AreEqual(0, r.rejFrames.Count); Assert.AreEqual(3, r.accepted); Assert.AreEqual(0, r.gate.RejectedCount, "no cue for an accepted tap");
            Assert.AreEqual(720f, r.committedTarget); Assert.AreEqual(4, r.committedN); Assert.AreEqual(720f, r.landedYaw, 0.01f);
            Assert.AreEqual(1, r.credits); Assert.IsFalse(r.saturated); Assert.LessOrEqual(r.complete, r.contact - W3AirSpin.LandingMarginFrames);
            // the boundary itself: exactly at the clamp is accepted, over it is rejected (pure gate)
            float cap = W3AirSpin.MaxRateDegS(dt); float y = 0f, v = vy; int u = W3AirSpin.UsableUpdates(y, v, dt);
            float addAtCap = cap * u * dt;
            Assert.IsTrue(W3AirSpin.ExtendWithinClamp(addAtCap - 180f, 180f, y, v, dt, out _));
            Assert.IsFalse(W3AirSpin.ExtendWithinClamp(addAtCap + 1f - 180f, 180f, y, v, dt, out _));
        }

        // ---------------- criterion 1 ----------------

        [Test] public void Rejected_tap_frame_is_bit_identical_to_the_frame_with_no_tap()
        {
            int compared = 0, rejected = 0;
            foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip))
            {
                float dt = 1f / fps;
                for (int f = 3; f <= 2 + Mathf.RoundToInt(0.29f * fps); f++)
                {
                    Run withTap = Go(vy, dt, new[] { 1, 2, f }); if (withTap.rejFrames.Count != 1) continue; rejected++;
                    Run noTap = Go(vy, dt, new[] { 1, 2 });   // identical early taps, only the rejected one removed
                    Assert.AreEqual(noTap.fr.Count, withTap.fr.Count, $"{fps}fps vy {vy:0.00} f{f}");
                    for (int i = 0; i < noTap.fr.Count; i++)
                    {
                        Fr a = withTap.fr[i], b = noTap.fr[i]; string tag = $"{fps}fps vy {vy:0.00} tap@{f} frame {i}";
                        Assert.AreEqual(Bits(b.rate), Bits(a.rate), tag + " yaw RATE");
                        Assert.AreEqual(Bits(b.dYaw), Bits(a.dYaw), tag + " yaw step");
                        Assert.AreEqual(Bits(b.yaw), Bits(a.yaw), tag + " yaw");
                        Assert.AreEqual(Bits(b.remain), Bits(a.remain), tag + " remain");
                        Assert.AreEqual(Bits(b.target), Bits(a.target), tag + " target");
                        Assert.AreEqual(b.n, a.n, tag + " chain count (rig pose input)"); Assert.AreEqual(b.mods, a.mods, tag + " chord mods (W3KeysPose input)");
                        Assert.AreEqual(Bits(b.lastT), Bits(a.lastT), tag + " chain window"); Assert.AreEqual(b.spinning, a.spinning, tag + " TrickSpinning");
                        compared++;
                    }
                    Assert.AreEqual(0, withTap.gate.RejectedCount - 1, "exactly one cue (the tap itself)");
                }
            }
            Assert.Greater(rejected, 50, "the sweep must actually exercise rejections"); TestContext.Out.WriteLine($"criterion 1: {rejected} rejected-tap runs, {compared} frames bit-compared against the same run with no tap");
        }

        // ---------------- criterion 2 and the no-snap rule ----------------

        static void AssertNoSnapAndFinishedEarly(Run r, float dt, string tag)
        {
            Assert.GreaterOrEqual(r.contact, 1, tag); Assert.IsFalse(r.saturated, tag + ": clamp engaged");
            Assert.GreaterOrEqual(r.finalComplete, 0, tag + " never completed");
            Assert.LessOrEqual(r.finalComplete, r.contact - W3AirSpin.LandingMarginFrames, tag + ": must finish >= 1 frame before K7 contact");
            Assert.AreEqual(1, r.credits, tag + ": landing credit"); Assert.AreEqual(r.committedN, r.creditN, tag);
            Assert.AreEqual(r.expectedYaw, r.landedYaw, 0.01f, tag + ": landed yaw == committed total (float accumulation over the hang, <= 0.01 deg)");
            float cap = W3AirSpin.MaxRateDegS(dt);
            for (int i = 0; i < r.fr.Count; i++)
            {
                Fr a = r.fr[i];
                Assert.LessOrEqual(Mathf.Abs(a.dYaw), a.rate * dt + 1e-4f, tag + $" frame {i}: per-step yaw change must be <= rate x dt (incl. the contact frame)");
                Assert.LessOrEqual(a.rate, cap + 1e-3f, tag + $" frame {i}");
                if (i == r.contact) Assert.AreEqual(0f, a.dYaw, 1e-4f, tag + ": no yaw motion on the contact frame");
            }
            if (r.freshAccepted == 0) Assert.Less(r.creditSnap, 0.01f, tag + ": the landing credit snap to 0 / 180 is rounding only");   // accepted fresh start: live yaw bookkeeping, not the clamp (README S-4)
        }

        [Test] public void Committed_trick_finishes_one_frame_before_contact_and_yaw_never_snaps()
        {
            int accepted = 0, rejected = 0, launchReq = 0;
            foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip))
            {
                float dt = 1f / fps;
                // (a) launch-requested spins: every chart rotation requested at launch
                foreach (float deg in new[] { 180f, 360f, 540f, 720f })
                { Run r = Go(vy, dt, new int[0], deg); AssertNoSnapAndFinishedEarly(r, dt, $"launch {deg} vy {vy:0.00} {fps}fps"); launchReq++; }
                // (b)/(c) taps 2 and 3 early, then tap 4 at every frame of its 0.30 s window: accepted ones and rejected ones
                for (int f = 3; f <= 2 + Mathf.RoundToInt(0.29f * fps); f++)
                {
                    Run r = Go(vy, dt, new[] { 1, 2, f }); if (r.outside > 0) continue;
                    AssertNoSnapAndFinishedEarly(r, dt, $"tap@{f} vy {vy:0.00} {fps}fps {(r.rejFrames.Count > 0 ? "REJECTED" : "accepted")}");
                    if (r.rejFrames.Count > 0) rejected++; else accepted++;
                }
            }
            Assert.Greater(accepted, 50); Assert.Greater(rejected, 50);
            TestContext.Out.WriteLine($"criterion 2: no-snap / >=1-frame-early on {launchReq} launch-requested, {accepted} accepted-late-tap and {rejected} rejected-late-tap runs");
        }

        // ---------------- criterion 3 ----------------

        [Test] public void Cue_fires_exactly_once_per_rejected_tap_and_a_rejected_tap_earns_no_credit()
        {
            // tap 2 and 3 and 4 all late on the shortest hang: every rejected tap fires one cue; the committed 180 is credited once
            float dt = 1f / 60f; float vy = MidVy;
            FindFrames(out _, out int rf);
            var taps = Chain4(rf, rf + 1);
            Run r = Go(vy, dt, taps);
            Assert.AreEqual(r.rejFrames.Count, r.gate.RejectedCount, "one cue per rejected tap");
            Assert.AreEqual(taps.Length - r.accepted - r.outside, r.rejFrames.Count);
            Assert.Greater(r.rejFrames.Count, 1, "several late taps, several cues");
            Assert.AreEqual(1, r.credits, "a rejected tap earns no credit: exactly one landing credit");
            Assert.AreEqual(r.committedN, r.creditN, "credited code is the committed total, never the refused one");
            Assert.AreEqual(r.contact, r.creditFrame, "the only credit is the landing credit, on the contact frame; no tap frame earned one");
            // the event itself: subscribe, reject once, assert exactly one invocation with the payload
            float y = 0f, v = W3Trick.LaunchVy(0f, false); int count = 0; W3TapRejection got = default;
            var gate = new W3AirTapGate(); gate.Rejected += e => { count++; got = e; };
            float tinyDt = dt; float remainBig = 700f;
            Assert.IsFalse(gate.TryAccept(true, true, 3, remainBig, 540f, 180f, y, v, tinyDt), "700 + 180 in the shortest hang cannot finish");
            Assert.AreEqual(1, count); Assert.AreEqual(1, gate.RejectedCount); Assert.AreEqual(3, got.tapIndex); Assert.AreEqual(540f, got.committedDeg); Assert.AreEqual(180f, got.requestedDeg);
            Assert.Greater(got.needDegS, got.clampDegS); Assert.AreEqual(W3AirSpin.MaxRateDegS(tinyDt), got.clampDegS, 1e-3f);
            // an accepted tap fires nothing
            count = 0; Assert.IsTrue(gate.TryAccept(true, true, 2, 0f, 180f, 180f, 0f, W3Trick.LaunchVy(1f, false), tinyDt)); Assert.AreEqual(0, count);
        }

        // ---------------- criterion 4 ----------------

        [Test] public void Switch_off_is_byte_identical_gate_rate_and_frame_trace()
        {
            // gate: crest-air off, or on the water -> always accepts, touches nothing, fires nothing
            var gate = new W3AirTapGate(); int fired = 0; gate.Rejected += _ => fired++;
            foreach (bool air in new[] { false, true }) foreach (float vy in new[] { 0f, 2.4f, 5f }) foreach (float rem in new[] { 180f, 720f, -540f, 5000f })
            {
                Assert.IsTrue(gate.TryAccept(false, air, 2, rem, rem, 180f, 0.1f, vy, 1f / 60f), "switch off");
                Assert.IsTrue(gate.TryAccept(true, false, 2, rem, rem, 180f, 0f, vy, 1f / 60f), "on the water");
            }
            Assert.AreEqual(0, fired); Assert.AreEqual(0, gate.RejectedCount); Assert.IsFalse(gate.HasLast);
            // frame trace: the live loop (pre-v3 code, written out) vs the engine with crestAir=false, bit for bit, taps included
            foreach (int fps in Fps)
            {
                float dt = 1f / fps; int[] taps = TapsAt(0.10f, fps, 3);
                Run on = Go(0f, dt, taps, 180f, false, 3 * fps);
                float yaw = 0f, remain = 180f; var chain = new W3Chain(); chain.Tap(0f, 1, W3KeyMods.None, false, false);
                for (int f = 0; f < on.fr.Count; f++)
                {
                    foreach (int t in taps) if (t == f && chain.WouldExtend(f * dt, 1)) { chain.Tap(f * dt, 1, W3KeyMods.None, false, false); remain += 180f; }
                    if (Mathf.Abs(remain) >= 0.5f) { float step = Mathf.Sign(remain) * 420f * dt; if (Mathf.Abs(step) > Mathf.Abs(remain)) step = remain; remain -= step; yaw += step; }
                    Assert.AreEqual(Bits(yaw), Bits(on.fr[f].yaw), $"{fps}fps frame {f} yaw"); Assert.AreEqual(Bits(remain), Bits(on.fr[f].remain), $"{fps}fps frame {f} remain");
                }
                Assert.AreEqual(0, on.gate.RejectedCount); Assert.AreEqual(0, on.rejFrames.Count);
            }
            Assert.AreEqual(Bits(777f), Bits(W3AirSpin.EffectiveRate(false, true, 777f, 720f, 0f, 3f, 1f / 60f, out _)));
        }

        [Test] public void Switch_off_is_byte_identical_source_hooks_are_guarded()
        {
            string dir = Path.Combine(Application.dataPath, "SkiView", "Scripts"); if (!Directory.Exists(dir)) Assert.Inconclusive("scripts folder not found");
            string keys = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3Keys.cs"));
            const string hook = "if (W3.TrickCrestAir && W3AirOrTouchdown && w3KeyActive && w3Chain.WouldExtend(Time.time, dir) && W3AirTapRejected(dir)) return;";
            const string hookB = "if (W3.TrickCrestAir && W3AirOrTouchdown && w3Chain.WouldBegin(Time.time, dir, mods, busy) && W3AirStartRejected(180f)) return;";
            StringAssert.Contains(hook, keys); StringAssert.Contains(hookB, keys);
            int tapSwitch = keys.IndexOf("switch (w3Chain.Tap(Time.time, dir, mods, trickFacingBack, busy))");
            Assert.Less(keys.IndexOf(hook), tapSwitch, "the chain-tap gate runs before the chain is touched"); Assert.Less(keys.IndexOf(hookB), tapSwitch, "the fresh-start gate runs before the chain is touched");
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(keys, "W3AirTapRejected\\(").Count, "one call site");
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(keys, "W3AirStartRejected\\(").Count, "one call site in W3KeyTap");
            // store port 10c-store: main's spin pipeline (BeginSpin / ReadTrickInput) lives in the deck engine partial; the store Trick.cs carries no gate
            StringAssert.DoesNotContain("W3AirStartRejected(", File.ReadAllText(Path.Combine(dir, "SkiViewGame.Trick.cs")), "store Trick.cs: no gate (only guarded engine hooks)");
            string trick = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3DeckEngine.cs"));
            const string hookSpin = "if (W3.TrickCrestAir && W3AirOrTouchdown && W3AirStartRejected(degrees)) return;";
            int bs = trick.IndexOf("void BeginSpin(float degrees, float dirSign, bool wake, bool asReverse = false)"); Assert.Greater(bs, 0);
            Assert.AreEqual(bs + trick.Substring(bs).IndexOf(hookSpin), trick.IndexOf(hookSpin), "the gate is inside BeginSpin"); Assert.Less(trick.IndexOf(hookSpin), trick.IndexOf("StartTrickClock(\"spin\")", bs), "the gate is BeginSpin's first statement, before any side effect");
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(trick, "W3AirStartRejected\\(").Count);
            int rt = trick.IndexOf("void ReadTrickInput(float dt)"); StringAssert.Contains("w3AirDt = dt;", trick.Substring(rt, 260));
            string rev = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3KeysV2.cs"));
            StringAssert.Contains("if (W3.TrickCrestAir && W3AirOrTouchdown && W3AirStartRejected(180f * row.n)) return true;", rev);
            Assert.Less(rev.IndexOf("W3AirStartRejected("), rev.IndexOf("w3Chain.Reset();"), "the reverse gate runs before the chain is touched");
            string part = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3AirSpin.cs"));
            StringAssert.Contains("public event System.Action<W3TapRejection> OnW3TapRejected", part);
            StringAssert.Contains("w3AirTapGate.TryAccept(W3.TrickCrestAir, w3Airborne,", part);
            StringAssert.Contains("w3AirTapGate.TryAcceptStart(W3.TrickCrestAir, w3Airborne,", part);
            foreach (string f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                string n = Path.GetFileName(f); if (f.Contains("Tests")) continue; string txt = File.ReadAllText(f);
                if (n != "SkiViewGame.Wave3AirSpin.cs" && n != "SkiViewGame.Wave3Keys.cs") StringAssert.DoesNotContain("W3AirTapRejected(", txt, n);
                if (n != "SkiViewGame.Wave3AirSpin.cs" && n != "SkiViewGame.Wave3Keys.cs" && n != "SkiViewGame.Wave3DeckEngine.cs" && n != "SkiViewGame.Wave3KeysV2.cs") StringAssert.DoesNotContain("W3AirStartRejected(", txt, n);
            }
            string logic = File.ReadAllText(Path.Combine(dir, "Wave3", "W3AirSpin.cs"));
            StringAssert.Contains("if (!crestAirOn) return true;", logic); StringAssert.Contains("if (!airborne && !(contactFrame && trickCommitted)) return true;", logic);
            StringAssert.Contains("bool W3AirOrTouchdown => w3Airborne || w3TouchT == 0f;", part);   // v3.4: only evaluated after W3.TrickCrestAir (short-circuit), w3TouchT is exactly 0 on the contact frame only
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(logic, "Rejected\\?\\.Invoke\\(").Count, "v3.3: one cue invoke site (private Reject), shared by the chain-tap and fresh-start rules");
            StringAssert.Contains("if (!trickCommitted && within) return true;", logic); StringAssert.Contains("bool committed = trickSpinCode != null;", part); StringAssert.Contains("TryAcceptStart(W3.TrickCrestAir, w3Airborne, committed,", part);
            StringAssert.DoesNotContain("KeyCode", part + logic, "no key reference in v3.2 (bindings stay data-driven)");
        }

        // ---------------- 4-tap sweep ----------------

        [Test] public void Four_tap_chain_sweep_has_zero_landing_failures_from_the_clamp()
        {
            int runs = 0, taps = 0, acc = 0, rej = 0, outside = 0, saturated = 0, failures = 0, fAcc = 0, fRej = 0, ground = 0; var perSpacing = new Dictionary<float, int[]>();
            foreach (float sp in Spacing) perSpacing[sp] = new int[3];     // runs, tap2.. accepted, rejected
            foreach (float sp in Spacing) foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip))
            {
                float dt = 1f / fps; int[] tf = TapsAt(sp, fps, 3);
                Run r = Go(vy, dt, tf);
                runs++; perSpacing[sp][0]++;
                int onGround = 0; foreach (int t in tf) if (r.contact >= 0 && t > r.contact) onGround++;   // v3.4: a tap ON the contact frame is no longer excluded (it is gated)
                taps += 3 - onGround; acc += r.accepted; rej += r.rejFrames.Count - r.freshRejected; fAcc += r.freshAccepted - r.freshAcceptedGround; fRej += r.freshRejected; outside += r.outside - onGround; perSpacing[sp][1] += r.accepted; perSpacing[sp][2] += r.rejFrames.Count - r.freshRejected;
                if (r.saturated) saturated++;
                bool fine = !LandingFailure(r);   // v3.4: contact-frame taps are included, no exemption
                foreach (int t in tf) if (r.contact >= 0 && t == r.contact) ground++;
                if (!fine) { failures++; TestContext.Out.WriteLine($"FAIL sp {sp} {fps}fps flip={flip} vy {vy:0.00}"); }
                Assert.AreEqual(r.rejFrames.Count, r.gate.RejectedCount, "one cue per rejected tap");
            }
            TestContext.Out.WriteLine($"4-tap sweep: {runs} runs (3 spacings x 3 fps x wake/flip x 21 launches), taps 2-4 in the air {taps}: chain taps accepted {acc}, REJECTED {rej}; taps outside the 0.30 s window that were FRESH spin starts: accepted {fAcc}, REJECTED {fRej}; ignored while busy {outside}; taps exactly on the contact frame (now gated, included) {ground}; clamp saturations {saturated}, landing failures {failures}");
            foreach (float sp in Spacing) TestContext.Out.WriteLine($"  spacing {sp:0.00} s: {perSpacing[sp][0]} runs, accepted {perSpacing[sp][1]}, rejected {perSpacing[sp][2]}");
            // control: the same sweep WITHOUT the gate does hit the clamp, so the zero above is the gate's doing
            int ungated = 0; foreach (float sp in Spacing) foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip))
                if (Go(vy, 1f / fps, TapsAt(sp, fps, 3), 180f, true, 150, false).saturated) ungated++;
            TestContext.Out.WriteLine($"  control (gate disabled): {ungated} of {runs} runs saturate the clamp");
            int ungatedFail = 0; foreach (float sp in Spacing) foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip))
            { Run c = Go(vy, 1f / fps, TapsAt(sp, fps, 3), 180f, true, 150, false); if (LandingFailure(c)) ungatedFail++; }
            TestContext.Out.WriteLine($"  control (gate disabled): {ungatedFail} landing failures of any kind");
            Assert.Greater(ungated, 0, "control: without the gate the sweep saturates"); Assert.Greater(ungatedFail, 0, "control: without the gate the sweep has landing failures");
            Assert.AreEqual(0, saturated, "the clamp never cut a committed rotation"); Assert.AreEqual(0, failures, "zero landing failures from the clamp"); Assert.Greater(rej, 0);
        }

        // ================= v3.2: fresh mid-air spin starts =================
        static readonly float[] FreshDegs = { 180f, 360f, 540f, 720f };      // BeginSpin 180 / legacy 360, R reverse of 2..4 taps
        static readonly float[] BaseDegs = { 180f, 360f };                   // the committed (already finished) trick before the fresh start

        static int FreshFirstFrame(int fps) => Mathf.RoundToInt(0.30f * fps) + 1;   // first frame outside the 0.30 s chain window (launch tap at t = 0)

        /// <summary>First frame in [window end, contact - 1] whose fresh start the gate accepts / rejects (-1 if none).</summary>
        static void FindFresh(float vy, float dt, int fps, float baseDeg, float freshDeg, out int accepted, out int rejected)
        {
            accepted = -1; rejected = -1; int contact = Go(vy, dt, new int[0], baseDeg).contact;
            for (int f = FreshFirstFrame(fps); f < contact; f++)
            {
                Run r = Go(vy, dt, new[] { f }, baseDeg, true, 150, true, freshDeg);
                if (r.freshRejected == 1 && rejected < 0) rejected = f;
                if (r.freshAccepted == 1 && accepted < 0) accepted = f;
            }
        }

        [Test] public void Fresh_late_spin_start_is_rejected_committed_trick_lands_credited_cue_once_and_no_extra_rotation()
        {
            float dt = 1f / 60f; float vy = W3Trick.LaunchVy(0f, false);              // shortest hang (0.489 s)
            FindFresh(vy, dt, 60, 180f, 180f, out _, out int rf); Assert.GreaterOrEqual(rf, 1, "a fresh 180 begun in the last frames is over the clamp");
            Run r = Go(vy, dt, new[] { rf }, 180f, true, 150, true, 180f);
            Assert.AreEqual(1, r.freshRejected); Assert.AreEqual(0, r.freshAccepted, "no rotation was added"); Assert.AreEqual(0, r.accepted);
            Assert.AreEqual(180f, r.committedTarget, "the committed trick is untouched"); Assert.AreEqual(1, r.committedN, "the chain was not reset");
            Assert.AreEqual(180f, r.landedYaw, 0.01f, "landed yaw == committed total (no snap)");
            Assert.AreEqual(1, r.credits, "the committed trick is credited"); Assert.AreEqual(1, r.creditN);
            Assert.AreEqual(1, r.gate.RejectedCount, "the cue fired once"); Assert.AreEqual(1, r.gate.Last.tapIndex); Assert.AreEqual(180f, r.gate.Last.requestedDeg); Assert.AreEqual(180f, r.gate.Last.committedDeg);
            Assert.AreEqual(W3TapRejectReason.TrickCommitted, r.gate.Last.reason, "v3.3: rejected because a trick is committed, not because of the clamp"); Assert.IsFalse(r.saturated);
            Assert.LessOrEqual(r.finalComplete, r.contact - W3AirSpin.LandingMarginFrames); Assert.Less(r.creditSnap, 0.01f);
            // R reverse (whole 720 chain at once): rejected at the first frame the skier is free to press it
            FindFresh(vy, dt, 60, 180f, 720f, out _, out int rr); Assert.GreaterOrEqual(rr, 1);
            Run q = Go(vy, dt, new[] { rr }, 180f, true, 150, true, 720f);
            Assert.AreEqual(1, q.freshRejected); Assert.AreEqual(720f, q.gate.Last.requestedDeg); Assert.AreEqual(1, q.credits); Assert.AreEqual(180f, q.landedYaw, 0.01f);
        }

        [Test] public void Uncommitted_airborne_start_follows_the_clamp_rule()
        {
            // v3.3 (S-4 = A) rejects every fresh start while a trick is COMMITTED. Airborne with nothing committed (no launch spin) the v3.2 clamp rule is unchanged:
            // an early start is accepted (yaw starts at 0, so it lands aligned and credited), a start too late for the clamp is rejected with the OverClamp reason.
            float dt = 1f / 60f; float vy = W3Trick.LaunchVy(0f, true);
            int af = -1, rf = -1;
            for (int f = 1; f < 200; f++)
            {
                Run q = Go(vy, dt, new[] { f }, 0f, true, 150, true, 180f); if (q.contact >= 0 && f >= q.contact) break;
                if (q.freshAccepted == 1 && af < 0) af = f; if (q.freshRejected == 1 && rf < 0) rf = f;
            }
            Assert.GreaterOrEqual(af, 1, "an early fresh 180 with nothing committed is within the clamp"); Assert.GreaterOrEqual(rf, 1, "a late one is over the clamp"); Assert.Less(af, rf);
            Run r = Go(vy, dt, new[] { af }, 0f, true, 150, true, 180f);
            Assert.AreEqual(1, r.freshAccepted); Assert.AreEqual(0, r.freshRejected); Assert.AreEqual(0, r.gate.RejectedCount, "no cue for an accepted start");
            Assert.IsFalse(r.saturated); Assert.LessOrEqual(r.finalComplete, r.contact - W3AirSpin.LandingMarginFrames, "the new spin finishes >= 1 frame before contact");
            Assert.AreEqual(1, r.credits); Assert.AreEqual(180f, r.landedYaw, 0.01f); Assert.Less(r.creditSnap, 0.01f); Assert.IsFalse(r.Fell);
            Run l = Go(vy, dt, new[] { rf }, 0f, true, 150, true, 180f);
            Assert.AreEqual(1, l.freshRejected); Assert.AreEqual(1, l.gate.RejectedCount); Assert.AreEqual(W3TapRejectReason.OverClamp, l.gate.Last.reason); Assert.Greater(l.gate.Last.needDegS, l.gate.Last.clampDegS);
            Assert.AreEqual(0, l.credits, "nothing was committed, nothing is credited"); Assert.IsFalse(l.Fell); Assert.IsFalse(l.saturated);
            // boundary (pure gate): exactly at the clamp is accepted, over it is rejected, when nothing is committed
            float cap = W3AirSpin.MaxRateDegS(dt); float v = W3Trick.LaunchVy(0f, false); int u = W3AirSpin.UsableUpdates(0f, v, dt);
            var g = new W3AirTapGate();
            Assert.IsTrue(g.TryAcceptStart(true, true, false, 0f, cap * u * dt, 0f, v, dt)); Assert.IsFalse(g.TryAcceptStart(true, true, false, 0f, cap * u * dt + 1f, 0f, v, dt)); Assert.AreEqual(1, g.RejectedCount);
        }

        [Test] public void Fresh_rejected_frame_is_bit_identical_to_the_frame_with_no_tap()
        {
            int compared = 0, rejected = 0;
            foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip)) foreach (float bd in BaseDegs) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; Run baseRun = Go(vy, dt, new int[0], bd, true, 150, true, fd);
                for (int f = FreshFirstFrame(fps); f <= baseRun.contact; f++)
                {
                    Run withTap = Go(vy, dt, new[] { f }, bd, true, 150, true, fd); if (withTap.freshRejected != 1) continue; rejected++;
                    Assert.AreEqual(baseRun.fr.Count, withTap.fr.Count, $"{fps}fps vy {vy:0.00} base {bd} fresh {fd} f{f}");
                    for (int i = 0; i < baseRun.fr.Count; i++)
                    {
                        Fr a = withTap.fr[i], b = baseRun.fr[i]; string tag = $"{fps}fps vy {vy:0.00} base {bd} fresh {fd} tap@{f} frame {i}";
                        Assert.AreEqual(Bits(b.rate), Bits(a.rate), tag + " yaw RATE"); Assert.AreEqual(Bits(b.dYaw), Bits(a.dYaw), tag + " yaw step"); Assert.AreEqual(Bits(b.yaw), Bits(a.yaw), tag + " yaw");
                        Assert.AreEqual(Bits(b.remain), Bits(a.remain), tag + " remain"); Assert.AreEqual(Bits(b.target), Bits(a.target), tag + " target");
                        Assert.AreEqual(b.n, a.n, tag + " chain count"); Assert.AreEqual(b.mods, a.mods, tag + " chord mods (W3KeysPose input)"); Assert.AreEqual(Bits(b.lastT), Bits(a.lastT), tag + " chain window");
                        Assert.AreEqual(b.spinning, a.spinning, tag + " TrickSpinning"); compared++;
                    }
                    Assert.AreEqual(1, withTap.gate.RejectedCount, "exactly one cue (the start itself)");
                }
            }
            Assert.Greater(rejected, 50, "the sweep must actually exercise fresh rejections");
            TestContext.Out.WriteLine($"fresh criterion 1: {rejected} rejected-start runs, {compared} frames bit-compared against the same run with no tap");
        }

        [Test] public void Fresh_start_runs_finish_one_frame_before_contact_and_yaw_never_snaps()
        {
            int rejected = 0, accepted = 0, busy = 0;
            foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip)) foreach (float bd in BaseDegs) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; int contact = Go(vy, dt, new int[0], bd).contact;
                for (int f = FreshFirstFrame(fps); f <= contact; f++)
                {
                    Run r = Go(vy, dt, new[] { f }, bd, true, 150, true, fd);
                    if (r.freshBusy > 0) { busy++; continue; }
                    string tag = $"fresh {fd} after {bd} tap@{f} vy {vy:0.00} {fps}fps {(r.freshRejected > 0 ? "REJECTED" : "accepted")}";
                    AssertNoSnapAndFinishedEarly(r, dt, tag);
                    if (r.freshRejected > 0) { rejected++; Assert.AreEqual(r.expectedYaw, r.committedTarget, tag); Assert.Less(r.creditSnap, 0.01f, tag); } else accepted++;   // v3.3: with a committed trick no fresh start is ever accepted
                }
            }
            Assert.Greater(rejected, 50); Assert.AreEqual(0, accepted, "v3.3 (S-4 = A): no fresh start is accepted while a trick is committed");
            TestContext.Out.WriteLine($"fresh criterion 2: no-snap / >=1-frame-early on {rejected} rejected and {accepted} accepted fresh starts ({busy} taps ignored while busy)");
        }

        [Test] public void Fresh_start_cue_fires_once_per_rejection_and_a_rejected_start_earns_no_credit()
        {
            float dt = 1f / 60f; float vy = W3Trick.LaunchVy(0f, false);
            FindFresh(vy, dt, 60, 180f, 180f, out _, out int rf);
            Run r = Go(vy, dt, new[] { rf, rf + 1 }, 180f, true, 150, true, 180f);          // two late starts in a row: two cues, still one landing credit
            Assert.AreEqual(2, r.freshRejected); Assert.AreEqual(2, r.gate.RejectedCount, "one cue per rejected start"); Assert.AreEqual(0, r.freshAccepted);
            Assert.AreEqual(1, r.credits, "no credit for a rejected start: exactly the one landing credit"); Assert.AreEqual(1, r.creditN, "credited code is the committed trick");
            Assert.AreEqual(r.contact, r.creditFrame, "the only credit is the landing credit, on the contact frame");
            // one start -> one invocation with the payload; an accepted start fires nothing
            int count = 0; W3TapRejection got = default; var gate = new W3AirTapGate(); gate.Rejected += e => { count++; got = e; };
            float v = W3Trick.LaunchVy(0f, false); int u = W3AirSpin.UsableUpdates(0f, v, dt); float over = W3AirSpin.MaxRateDegS(dt) * u * dt + 10f;
            Assert.IsFalse(gate.TryAcceptStart(true, true, false, 360f, over, 0f, v, dt));
            Assert.AreEqual(1, count); Assert.AreEqual(1, gate.RejectedCount); Assert.AreEqual(1, got.tapIndex); Assert.AreEqual(360f, got.committedDeg); Assert.AreEqual(over, got.requestedDeg);
            Assert.Greater(got.needDegS, got.clampDegS); Assert.AreEqual(W3AirSpin.MaxRateDegS(dt), got.clampDegS, 1e-3f);
            count = 0; Assert.IsTrue(gate.TryAcceptStart(true, true, false, 360f, 180f, 0f, W3Trick.LaunchVy(1f, false), dt)); Assert.AreEqual(0, count);
        }

        [Test] public void Fresh_start_switch_off_is_byte_identical_gate_and_frame_trace()
        {
            var gate = new W3AirTapGate(); int fired = 0; gate.Rejected += _ => fired++;
            foreach (bool air in new[] { false, true }) foreach (float vy in new[] { 0f, 2.4f, 5f }) foreach (float deg in new[] { 180f, 720f, 5000f })
            {
                Assert.IsTrue(gate.TryAcceptStart(false, air, true, 180f, deg, 0.1f, vy, 1f / 60f), "switch off");
                Assert.IsTrue(gate.TryAcceptStart(true, false, true, 180f, deg, 0f, vy, 1f / 60f), "on the water");
            }
            Assert.AreEqual(0, fired); Assert.AreEqual(0, gate.RejectedCount); Assert.IsFalse(gate.HasLast);
            foreach (int fps in Fps) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; int[] taps = { Mathf.RoundToInt(0.10f * fps), fps, Mathf.RoundToInt(2.8f * fps) };     // a chain tap, then two fresh starts (window long gone, previous spin finished)
                Run on = Go(0f, dt, taps, 180f, false, 3 * fps, true, fd);
                float yaw = 0f, remain = 180f; var chain = new W3Chain(); chain.Tap(0f, 1, W3KeyMods.None, false, false); int begins = 0;
                for (int f = 0; f < on.fr.Count; f++)
                {
                    foreach (int t in taps) if (t == f)
                    {
                        bool busy = Mathf.Abs(remain) >= 0.5f;
                        if (chain.WouldExtend(f * dt, 1)) { chain.Tap(f * dt, 1, W3KeyMods.None, false, false); remain += 180f; }
                        else if (!busy && chain.WouldBegin(f * dt, 1, W3KeyMods.None, busy)) { chain.Tap(f * dt, 1, W3KeyMods.None, false, false); remain = fd; begins++; }
                    }
                    if (Mathf.Abs(remain) >= 0.5f) { float step = Mathf.Sign(remain) * 420f * dt; if (Mathf.Abs(step) > Mathf.Abs(remain)) step = remain; remain -= step; yaw += step; }
                    Assert.AreEqual(Bits(yaw), Bits(on.fr[f].yaw), $"{fps}fps fresh {fd} frame {f} yaw"); Assert.AreEqual(Bits(remain), Bits(on.fr[f].remain), $"{fps}fps fresh {fd} frame {f} remain");
                }
                Assert.AreEqual(2, begins, "both fresh starts ran, at the live surface rate"); Assert.AreEqual(0, on.gate.RejectedCount); Assert.AreEqual(0, on.rejFrames.Count);
            }
        }

        // ================= v3.3: ruling S-4 = (A) =================
        // While a trick is committed in the air (the game: trickSpinCode != null, which stays set until the landing credit on the contact frame) EVERY fresh mid-air
        // spin start is rejected whatever the clamp says: no rotation, OnW3TapRejected fires once, no credit for it, and the committed trick lands and is credited.
        // Launch-time requests are not gated (the launching BeginSpin sees w3Airborne == false). Blake's S-4 close condition ("after both odd AND even committed spins,
        // the result lands aligned, is credited, and doesn't snap") maps to:
        //   odd  (180, 540): S4_committed_odd_180_540_fresh_start_rejected_lands_aligned_credited_no_fell_no_snap
        //   even (360, 720): S4_committed_even_360_720_fresh_start_rejected_lands_aligned_credited_no_fell_no_snap
        // and the four criteria for the S-4 case: (1) S4_rejected_frame_is_bit_identical_to_the_frame_with_no_tap, (2) the two tests above (finish >= 1 frame before
        // contact, per-step dYaw <= rate x dt incl. the contact frame), (3) S4_cue_fires_once_per_rejected_start_and_no_credit_for_it, (4) S4_switch_off_is_byte_identical_with_a_committed_trick.
        // 540 / 720 cannot finish inside the SPEC hang (max 1.07 s, flip, load 1) at the 420 deg/s floor, so a fresh tap after the chain window is simply ignored while busy
        // (nothing is accepted either); to exercise the rejection itself for them the S-4 tests add two launch speeds ABOVE the spec range (vy 8.6 / 9.5 m/s, hang 1.75 / 1.94 s),
        // labelled synthetic: they only prove the rule, they are not a spec number.
        static readonly float[] S4Committed = { 180f, 360f, 540f, 720f };
        static readonly float[] S4Synthetic = { 8.6f, 9.5f };
        static IEnumerable<float> S4Vys(bool flip) { foreach (float v in LaunchRange(flip)) yield return v; if (!flip) foreach (float v in S4Synthetic) yield return v; }
        static string S4Tag(int fps, float vy, float committed, float fresh, int f) => $"{fps}fps vy {vy:0.00} committed {committed:0} fresh {fresh:0} tap@{f}";

        static void S4Case(float[] committedDegs, string label)
        {
            int rejected = 0, busy = 0; var byDeg = new Dictionary<float, int>(); foreach (float c in committedDegs) byDeg[c] = 0;
            foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in S4Vys(flip)) foreach (float cd in committedDegs) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; int contact = Go(vy, dt, new int[0], cd).contact;
                for (int f = FreshFirstFrame(fps); f <= contact; f++)
                {
                    Run r = Go(vy, dt, new[] { f }, cd, true, 150, true, fd); string tag = S4Tag(fps, vy, cd, fd, f);
                    Assert.AreEqual(0, r.freshAccepted, tag + ": no fresh start is ever accepted while a trick is committed");
                    if (r.freshBusy > 0) { busy++; Assert.AreEqual(0, r.gate.RejectedCount, tag + ": ignored by the chain's busy rule, gate not reached"); }
                    else
                    {
                        rejected++; byDeg[cd]++;
                        Assert.AreEqual(1, r.freshRejected, tag); Assert.AreEqual(1, r.gate.RejectedCount, tag + ": cue once");
                        Assert.AreEqual(W3TapRejectReason.TrickCommitted, r.gate.Last.reason, tag); Assert.AreEqual(cd, r.gate.Last.committedDeg, tag); Assert.AreEqual(fd, r.gate.Last.requestedDeg, tag);
                    }
                    // landing: aligned, credited once as the committed trick, nothing logs Fell, no snap, finished >= 1 frame before contact
                    AssertNoSnapAndFinishedEarly(r, dt, tag);
                    Assert.AreEqual(cd, r.committedTarget, tag + ": the committed trick is untouched"); Assert.AreEqual((int)(cd / 180f), r.creditN, tag + ": credited as the committed trick");
                    Assert.AreEqual(cd, r.landedYaw, 0.01f, tag + ": landed yaw == committed total (aligned)"); Assert.AreEqual(r.contact, r.creditFrame, tag + ": the one credit is the landing credit");
                    Assert.Less(r.creditSnap, 0.01f, tag + ": snap to 0 / 180 is rounding only"); Assert.IsFalse(r.Fell, tag + ": nothing logs Fell"); Assert.AreEqual(0, r.freshAcceptedGround, tag);
                }
            }
            foreach (float c in committedDegs) Assert.Greater(byDeg[c], 20, $"committed {c:0}: the sweep must actually exercise rejections");
            TestContext.Out.WriteLine($"S-4 {label}: committed {string.Join("/", committedDegs)} x fresh 180/360/540/720 x 30/60/120 fps x wake/flip x 21 launches (+ vy 8.6, 9.5 outside the spec range) x every frame from the end of the 0.30 s window THROUGH the contact frame: " +
                $"REJECTED with cue {rejected} (" + string.Join(", ", System.Linq.Enumerable.Select(committedDegs, c => $"{c:0}: {byDeg[c]}")) + $"), ignored while busy {busy}, accepted 0, Fell 0, snaps 0");
        }

        [Test] public void S4_committed_odd_180_540_fresh_start_rejected_lands_aligned_credited_no_fell_no_snap() => S4Case(new[] { 180f, 540f }, "ODD");
        [Test] public void S4_committed_even_360_720_fresh_start_rejected_lands_aligned_credited_no_fell_no_snap() => S4Case(new[] { 360f, 720f }, "EVEN");

        [Test] public void S4_rejected_frame_is_bit_identical_to_the_frame_with_no_tap()
        {
            int compared = 0, rejected = 0;
            foreach (int fps in new[] { 30, 60, 120 }) foreach (bool flip in new[] { false, true }) foreach (float vy in S4Vys(flip)) foreach (float cd in S4Committed) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; Run baseRun = Go(vy, dt, new int[0], cd, true, 150, true, fd);
                for (int f = FreshFirstFrame(fps); f <= baseRun.contact; f++)
                {
                    Run withTap = Go(vy, dt, new[] { f }, cd, true, 150, true, fd); if (withTap.freshRejected != 1) continue; rejected++;
                    Assert.AreEqual(baseRun.fr.Count, withTap.fr.Count, S4Tag(fps, vy, cd, fd, f));
                    for (int i = 0; i < baseRun.fr.Count; i++)
                    {
                        Fr a = withTap.fr[i], b = baseRun.fr[i]; string tag = S4Tag(fps, vy, cd, fd, f) + $" frame {i}";
                        Assert.AreEqual(Bits(b.rate), Bits(a.rate), tag + " yaw RATE"); Assert.AreEqual(Bits(b.dYaw), Bits(a.dYaw), tag + " yaw step"); Assert.AreEqual(Bits(b.yaw), Bits(a.yaw), tag + " yaw");
                        Assert.AreEqual(Bits(b.remain), Bits(a.remain), tag + " remain"); Assert.AreEqual(Bits(b.target), Bits(a.target), tag + " target");
                        Assert.AreEqual(b.n, a.n, tag + " chain count"); Assert.AreEqual(b.mods, a.mods, tag + " chord mods (W3KeysPose input)"); Assert.AreEqual(Bits(b.lastT), Bits(a.lastT), tag + " chain window");
                        Assert.AreEqual(b.spinning, a.spinning, tag + " TrickSpinning"); Assert.AreEqual(b.airborne, a.airborne, tag + " airborne"); compared++;
                    }
                    Assert.AreEqual(baseRun.creditN, withTap.creditN); Assert.AreEqual(baseRun.creditFrame, withTap.creditFrame); Assert.AreEqual(1, withTap.gate.RejectedCount, "exactly one cue (the start itself)");
                }
            }
            Assert.Greater(rejected, 200, "the sweep must actually exercise S-4 rejections");
            TestContext.Out.WriteLine($"S-4 criterion 1: {rejected} rejected-start runs (committed 180/360/540/720), {compared} frames bit-compared against the same run with no tap");
        }

        [Test] public void S4_cue_fires_once_per_rejected_start_and_no_credit_for_it()
        {
            // engine: two fresh starts in a row after the committed trick finished -> two cues, still exactly one credit (the committed trick, on the contact frame), for every committed trick
            foreach (float cd in S4Committed)
            {
                float dt = 1f / 60f; float vy = cd >= 540f ? S4Synthetic[1] : W3Trick.LaunchVy(0f, false);
                Run probe = Go(vy, dt, new int[0], cd); int first = -1;
                for (int f = FreshFirstFrame(60); f < probe.contact - 1; f++) { Run t = Go(vy, dt, new[] { f }, cd); if (t.freshRejected == 1) { first = f; break; } }
                if (first < 0) { Assert.GreaterOrEqual(cd, 360f, "committed 180 must have a free frame; 360 at the shortest hang is busy to the end"); vy = S4Synthetic[1]; probe = Go(vy, dt, new int[0], cd); for (int f = FreshFirstFrame(60); f < probe.contact - 1; f++) { Run t = Go(vy, dt, new[] { f }, cd); if (t.freshRejected == 1) { first = f; break; } } }
                Assert.GreaterOrEqual(first, 1, $"committed {cd:0}");
                Run r = Go(vy, dt, new[] { first, first + 1 }, cd);
                Assert.AreEqual(2, r.freshRejected); Assert.AreEqual(2, r.gate.RejectedCount, "one cue per rejected start"); Assert.AreEqual(0, r.freshAccepted);
                Assert.AreEqual(1, r.credits, "no credit for a rejected start: exactly the one landing credit"); Assert.AreEqual((int)(cd / 180f), r.creditN, "credited code is the committed trick"); Assert.AreEqual(r.contact, r.creditFrame);
                Assert.IsFalse(r.Fell);
            }
            // pure gate: committed -> rejected whatever the clamp says (also for an easily-within-clamp start), exactly one invocation with the payload; uncommitted & within the clamp -> silent accept
            float d = 1f / 60f; float v = W3Trick.LaunchVy(1f, true);
            foreach (float cd in S4Committed) foreach (float fd in FreshDegs)
            {
                int count = 0; W3TapRejection got = default; var gate = new W3AirTapGate(); gate.Rejected += e => { count++; got = e; };
                Assert.IsTrue(W3AirSpin.ExtendWithinClamp(0f, fd, 0f, v, d, out _) || fd >= 540f, "the long-hang start is within the clamp (so the rejection below is the committed rule, not the clamp)");
                Assert.IsFalse(gate.TryAcceptStart(true, true, true, cd, fd, 0f, v, d), $"committed {cd:0} fresh {fd:0}");
                Assert.AreEqual(1, count); Assert.AreEqual(1, gate.RejectedCount); Assert.AreEqual(1, got.tapIndex); Assert.AreEqual(cd, got.committedDeg); Assert.AreEqual(fd, got.requestedDeg); Assert.AreEqual(W3TapRejectReason.TrickCommitted, got.reason);
                count = 0; Assert.IsTrue(gate.TryAcceptStart(true, true, false, 0f, 180f, 0f, v, d), "nothing committed, within the clamp"); Assert.AreEqual(0, count);
                Assert.IsTrue(gate.TryAcceptStart(true, false, true, cd, fd, 0f, v, d), "on the water / launch-time request: never gated, even with a trick committed"); Assert.AreEqual(0, count);
            }
        }

        [Test] public void S4_switch_off_is_byte_identical_with_a_committed_trick()
        {
            var gate = new W3AirTapGate(); int fired = 0; gate.Rejected += _ => fired++;
            foreach (bool air in new[] { false, true }) foreach (float vy in new[] { 0f, 2.4f, 5f }) foreach (float cd in S4Committed) foreach (float fd in FreshDegs)
                Assert.IsTrue(gate.TryAcceptStart(false, air, true, cd, fd, 0.1f, vy, 1f / 60f), "switch off: always accepts");
            Assert.AreEqual(0, fired); Assert.AreEqual(0, gate.RejectedCount); Assert.IsFalse(gate.HasLast);
            // frame trace with the gate present but crestAir off == the trace with the gate removed, bit for bit, committed trick + fresh taps (spaced so the earlier spin is finished)
            foreach (int fps in Fps) foreach (float cd in S4Committed) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; int[] taps = { Mathf.RoundToInt(1.4f * fps), Mathf.RoundToInt(2.8f * fps) };
                Run withGate = Go(0f, dt, taps, cd, false, 4 * fps, true, fd), noGate = Go(0f, dt, taps, cd, false, 4 * fps, false, fd);
                Assert.AreEqual(noGate.fr.Count, withGate.fr.Count);
                for (int i = 0; i < noGate.fr.Count; i++)
                {
                    Fr a = withGate.fr[i], b = noGate.fr[i]; string tag = $"{fps}fps committed {cd:0} fresh {fd:0} frame {i}";
                    Assert.AreEqual(Bits(b.yaw), Bits(a.yaw), tag); Assert.AreEqual(Bits(b.remain), Bits(a.remain), tag); Assert.AreEqual(Bits(b.rate), Bits(a.rate), tag); Assert.AreEqual(b.n, a.n, tag);
                }
                Assert.AreEqual(0, withGate.gate.RejectedCount); Assert.AreEqual(0, withGate.rejFrames.Count); Assert.IsTrue(withGate.freshAccepted > 0, "the fresh starts ran, at the live surface rate");
            }
        }

        // ================= v3.4: S-5, the contact-frame tap =================
        // Karthik 27 Nov 2026 (final change of the trick-air add-on this cycle): on the contact frame W3AirStep has cleared w3Airborne (w3TouchT == 0) but ReadTrickInput runs
        // BEFORE AdvanceTrickSpin credits the committed trick, so v3.3 let a fresh BeginSpin there replace it (Fell in 504 of 1008). v3.4 gates that frame on trickSpinCode != null
        // too: rejected (reason TrickCommitted), no rotation, cue once, no credit, the committed trick lands and is credited. Nothing committed => normal surface start;
        // the frame AFTER the credit => normal surface start. Blake's S-5 close condition -> tests:
        //   committed trick kept and credited, cue exactly once, 0 Fell, no snap   S5_contact_frame_tap_is_rejected_committed_trick_kept_credited_cue_once_no_fell_no_snap
        //   (+ chain-extend variant of the same frame)                               S5_contact_frame_chain_extend_tap_is_rejected_too
        //   criterion 1 rejected frame == no-tap frame                               S5_contact_frame_rejected_frame_is_bit_identical_to_the_frame_with_no_tap
        //   criterion 3 cue once per rejection, no credit for it                     S5_contact_frame_cue_fires_once_per_rejected_tap_and_no_credit_for_it
        //   criterion 4 switch OFF byte-identical                                    S5_contact_frame_switch_off_is_byte_identical
        //   gate does not block too much                                             S5_no_committed_trick_contact_frame_tap_starts_a_normal_surface_spin_at_420_no_cue
        //                                                                            S5_tap_on_the_frame_after_the_credit_is_a_normal_surface_spin_at_420_no_cue
        struct S5Case { public int fps; public bool flip; public float vy, cd, fd; public override string ToString() => $"{fps}fps flip={flip} vy {vy:0.00} committed {cd:0} fresh {fd:0}"; }

        /// <summary>The 1008 cases of the S-4 diagnostic: 30/60/120 fps x wake/flip x 21 launches x committed 180/360 x fresh 180/360/540/720, plus (extended, 96) the synthetic vy 8.6 / 9.5
        /// (above the spec range) x committed 180/360/540/720 x fresh 180/360/540/720 so committed 540 / 720 are covered too.</summary>
        static List<S5Case> S5Cases(bool extended)
        {
            var l = new List<S5Case>();
            foreach (int fps in Fps) foreach (float fd in FreshDegs)
            {
                if (!extended) { foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip)) foreach (float cd in BaseDegs) l.Add(new S5Case { fps = fps, flip = flip, vy = vy, cd = cd, fd = fd }); }
                else foreach (float vy in S4Synthetic) foreach (float cd in S4Committed) l.Add(new S5Case { fps = fps, flip = false, vy = vy, cd = cd, fd = fd });
            }
            return l;
        }

        [Test] public void S5_contact_frame_tap_is_rejected_committed_trick_kept_credited_cue_once_no_fell_no_snap()
        {
            int cases = 0, rejected = 0, cues = 0, kept = 0, fell = 0, snaps = 0, busy = 0, accepted = 0; float maxStep = 0f;
            foreach (bool ext in new[] { false, true }) foreach (S5Case c in S5Cases(ext))
            {
                float dt = 1f / c.fps; int contact = Go(c.vy, dt, new int[0], c.cd).contact; string tag = c.ToString() + $" tap@{contact} (contact frame)";
                Run r = Go(c.vy, dt, new[] { contact }, c.cd, true, 150, true, c.fd); cases++;
                if (r.freshBusy > 0) busy++;
                Assert.AreEqual(0, r.freshBusy, tag + ": the committed trick finished >= 1 frame before contact, the chain is not busy");
                Assert.AreEqual(0, r.freshAccepted, tag + ": nothing accepted"); Assert.AreEqual(0, r.freshAcceptedGround, tag + ": no surface start replaces the committed trick");
                Assert.AreEqual(1, r.freshRejected, tag); rejected += r.freshRejected; Assert.AreEqual(1, r.rejFrames.Count); Assert.AreEqual(contact, r.rejFrames[0], tag + ": the rejection IS the contact-frame tap");
                Assert.AreEqual(1, r.gate.RejectedCount, tag + ": cue exactly once"); cues += r.gate.RejectedCount;
                Assert.AreEqual(W3TapRejectReason.TrickCommitted, r.gate.Last.reason, tag); Assert.AreEqual(1, r.gate.Last.tapIndex, tag); Assert.AreEqual(c.cd, r.gate.Last.committedDeg, tag); Assert.AreEqual(c.fd, r.gate.Last.requestedDeg, tag);
                AssertNoSnapAndFinishedEarly(r, dt, tag);
                Assert.AreEqual(1, r.credits, tag + ": exactly the landing credit, nothing for the rejected tap"); Assert.AreEqual(contact, r.creditFrame, tag + ": credited on the contact frame");
                Assert.AreEqual((int)(c.cd / 180f), r.creditN, tag + ": credited as the committed trick"); Assert.AreEqual(c.cd, r.committedTarget, tag + ": committed trick untouched");
                Assert.AreEqual(c.cd, r.landedYaw, 0.01f, tag + ": landed aligned"); kept++;
                Assert.IsFalse(r.Fell, tag + ": nothing logs Fell"); if (r.Fell) fell++; if (r.creditSnap >= 0.01f) snaps++; Assert.Less(r.creditSnap, 0.01f, tag + ": no snap");
                foreach (Fr f in r.fr) maxStep = Mathf.Max(maxStep, Mathf.Abs(f.dYaw) - f.rate * dt);
            }
            Assert.AreEqual(1008 + 96, cases);
            TestContext.Out.WriteLine($"S-5 contact-frame sweep: {cases} cases (1008 = 30/60/120 fps x wake/flip x 21 launches x committed 180/360 x fresh 180/360/540/720, + 96 extended = vy 8.6/9.5 above spec x committed 180/360/540/720 x fresh 4): " +
                $"taps on the contact frame {cases}, REJECTED {rejected}, accepted {accepted}, ignored while busy {busy}, cues fired {cues} (exactly once each), committed trick kept and credited {kept}, Fell {fell}, snaps {snaps}, max per-step yaw excess over rate x dt {maxStep:0.0000}");
        }

        [Test] public void S5_contact_frame_rejected_frame_is_bit_identical_to_the_frame_with_no_tap()
        {
            int compared = 0, rejected = 0;
            foreach (bool ext in new[] { false, true }) foreach (S5Case c in S5Cases(ext))
            {
                float dt = 1f / c.fps; Run baseRun = Go(c.vy, dt, new int[0], c.cd, true, 150, true, c.fd); int contact = baseRun.contact;
                Run withTap = Go(c.vy, dt, new[] { contact }, c.cd, true, 150, true, c.fd); Assert.AreEqual(1, withTap.freshRejected, c.ToString()); rejected++;
                Assert.AreEqual(baseRun.fr.Count, withTap.fr.Count, c.ToString());
                for (int i = 0; i < baseRun.fr.Count; i++)
                {
                    Fr a = withTap.fr[i], b = baseRun.fr[i]; string tag = c.ToString() + $" frame {i}";
                    Assert.AreEqual(Bits(b.rate), Bits(a.rate), tag + " yaw RATE"); Assert.AreEqual(Bits(b.dYaw), Bits(a.dYaw), tag + " yaw step"); Assert.AreEqual(Bits(b.yaw), Bits(a.yaw), tag + " yaw");
                    Assert.AreEqual(Bits(b.remain), Bits(a.remain), tag + " remain"); Assert.AreEqual(Bits(b.target), Bits(a.target), tag + " target");
                    Assert.AreEqual(b.n, a.n, tag + " chain count"); Assert.AreEqual(b.mods, a.mods, tag + " chord mods (W3KeysPose input)"); Assert.AreEqual(Bits(b.lastT), Bits(a.lastT), tag + " chain window");
                    Assert.AreEqual(b.spinning, a.spinning, tag + " TrickSpinning"); Assert.AreEqual(b.airborne, a.airborne, tag + " airborne"); compared++;
                }
                Assert.AreEqual(baseRun.creditN, withTap.creditN); Assert.AreEqual(baseRun.creditFrame, withTap.creditFrame); Assert.AreEqual(Bits(baseRun.landedYaw), Bits(withTap.landedYaw)); Assert.AreEqual(1, withTap.gate.RejectedCount);
            }
            TestContext.Out.WriteLine($"S-5 criterion 1: {rejected} contact-frame rejected-tap runs, {compared} frames (incl. the contact frame itself) bit-compared against the same run with no tap");
        }

        [Test] public void S5_contact_frame_cue_fires_once_per_rejected_tap_and_no_credit_for_it()
        {
            int pairs = 0;
            foreach (S5Case c in S5Cases(false))
            {
                float dt = 1f / c.fps; int contact = Go(c.vy, dt, new int[0], c.cd).contact;
                Run r = Go(c.vy, dt, new[] { contact, contact }, c.cd, true, 150, true, c.fd);       // two taps on the contact frame
                Assert.AreEqual(2, r.freshRejected, c.ToString()); Assert.AreEqual(2, r.gate.RejectedCount, c.ToString() + ": one cue per rejected tap"); Assert.AreEqual(0, r.freshAccepted);
                Assert.AreEqual(1, r.credits, c.ToString() + ": no credit for a rejected tap, exactly the landing credit"); Assert.AreEqual((int)(c.cd / 180f), r.creditN); Assert.AreEqual(contact, r.creditFrame); Assert.IsFalse(r.Fell); pairs++;
            }
            // pure gates: the contact-frame payload, one invocation each; nothing committed / water => silent accept
            float d = 1f / 60f; float vy = W3Trick.LaunchVy(0.5f, false);
            foreach (float cd in S4Committed) foreach (float fd in FreshDegs)
            {
                int count = 0; W3TapRejection got = default; var gate = new W3AirTapGate(); gate.Rejected += e => { count++; got = e; };
                Assert.IsFalse(gate.TryAcceptStart(true, false, true, cd, fd, 0f, -vy, d, true), $"start: committed {cd:0} fresh {fd:0}");
                Assert.AreEqual(1, count); Assert.AreEqual(1, gate.RejectedCount); Assert.AreEqual(1, got.tapIndex); Assert.AreEqual(cd, got.committedDeg); Assert.AreEqual(fd, got.requestedDeg); Assert.AreEqual(W3TapRejectReason.TrickCommitted, got.reason);
                count = 0; Assert.IsFalse(gate.TryAccept(true, false, 3, 0f, cd, 180f, 0f, -vy, d, true, true), "chain tap on the contact frame, committed"); Assert.AreEqual(1, count); Assert.AreEqual(3, got.tapIndex); Assert.AreEqual(W3TapRejectReason.TrickCommitted, got.reason);
                count = 0;
                Assert.IsTrue(gate.TryAcceptStart(true, false, false, 0f, fd, 0f, -vy, d, true), "contact frame, nothing committed"); Assert.IsTrue(gate.TryAcceptStart(true, false, true, cd, fd, 0f, -vy, d, false), "water, not the contact frame");
                Assert.IsTrue(gate.TryAccept(true, false, 3, 0f, cd, 180f, 0f, -vy, d, true, false), "chain tap, contact frame, nothing committed"); Assert.IsTrue(gate.TryAccept(true, false, 3, 0f, cd, 180f, 0f, -vy, d, false, true), "chain tap on the water");
                Assert.AreEqual(0, count);
            }
            TestContext.Out.WriteLine($"S-5 criterion 3: {pairs} double-tap contact frames: 2 cues each, exactly 1 credit (the landing credit on the contact frame), 0 Fell");
        }

        [Test] public void S5_contact_frame_chain_extend_tap_is_rejected_too()
        {
            // The same frame for a CHAIN tap: taps at 0.20 s and 0.40 s extend the chain (window 0.30 s), so a tap on the contact frame (0.49-0.7 s) is still inside the window
            // and WOULD extend. Under v3.4 it is rejected like any other contact-frame tap: the committed (already extended) trick lands and is credited.
            int cases = 0, extendRejected = 0, totalRej = 0, fell = 0;
            foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip))
            {
                float dt = 1f / fps; int contact = Go(vy, dt, new int[0]).contact; int t1 = Mathf.RoundToInt(0.20f * fps), t2 = Mathf.RoundToInt(0.40f * fps);
                if (contact <= t2) continue;
                Run r = Go(vy, dt, new[] { t1, t2, contact }); cases++; string tag = $"{fps}fps flip={flip} vy {vy:0.00}";
                Assert.AreEqual(r.rejFrames.Count, r.gate.RejectedCount, tag); Assert.AreEqual(1, System.Linq.Enumerable.Count(r.rejFrames, x => x == contact), tag + ": the contact-frame tap is rejected once");
                Assert.AreEqual(0, r.freshAccepted, tag); Assert.AreEqual(0, r.freshAcceptedGround, tag); totalRej += r.rejFrames.Count;
                if (r.gate.Last.tapIndex > 1) extendRejected++;
                Assert.AreEqual(W3TapRejectReason.TrickCommitted, r.gate.Last.reason, tag + ": the last rejection is the contact-frame one");
                AssertNoSnapAndFinishedEarly(r, dt, tag); Assert.AreEqual(1, r.credits, tag); Assert.AreEqual(contact, r.creditFrame, tag); Assert.IsFalse(r.Fell, tag); if (r.Fell) fell++; Assert.Less(r.creditSnap, 0.01f, tag);
            }
            Assert.Greater(extendRejected, 10, "the sweep must actually exercise chain-extend taps on the contact frame");
            TestContext.Out.WriteLine($"S-5 chain-extend variant: {cases} runs (30/60/120 fps x wake/flip x launches with the contact frame inside the chain window), contact-frame chain taps rejected {extendRejected} (all cases rejected once), rejections in total {totalRej}, Fell {fell}");
        }

        [Test] public void S5_contact_frame_switch_off_is_byte_identical()
        {
            var gate = new W3AirTapGate(); int fired = 0; gate.Rejected += _ => fired++;
            foreach (bool air in new[] { false, true }) foreach (bool contact in new[] { false, true }) foreach (float cd in S4Committed) foreach (float fd in FreshDegs)
            {
                Assert.IsTrue(gate.TryAcceptStart(false, air, true, cd, fd, 0f, -3f, 1f / 60f, contact), "switch off: always accepts");
                Assert.IsTrue(gate.TryAccept(false, air, 3, 0f, cd, 180f, 0f, -3f, 1f / 60f, contact, true), "switch off: always accepts (chain tap)");
            }
            Assert.AreEqual(0, fired); Assert.AreEqual(0, gate.RejectedCount); Assert.IsFalse(gate.HasLast);
            // frame trace with taps across the would-be contact frames: gate present but crestAir off == gate removed, bit for bit
            int traces = 0;
            foreach (int fps in Fps) foreach (float cd in S4Committed) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; int[] taps = { Mathf.RoundToInt(0.49f * fps), Mathf.RoundToInt(0.5f * fps), Mathf.RoundToInt(1.4f * fps), Mathf.RoundToInt(2.8f * fps) };
                Run withGate = Go(0f, dt, taps, cd, false, 4 * fps, true, fd), noGate = Go(0f, dt, taps, cd, false, 4 * fps, false, fd);
                Assert.AreEqual(noGate.fr.Count, withGate.fr.Count);
                for (int i = 0; i < noGate.fr.Count; i++)
                {
                    Fr a = withGate.fr[i], b = noGate.fr[i]; string tag = $"{fps}fps committed {cd:0} fresh {fd:0} frame {i}";
                    Assert.AreEqual(Bits(b.yaw), Bits(a.yaw), tag); Assert.AreEqual(Bits(b.remain), Bits(a.remain), tag); Assert.AreEqual(Bits(b.rate), Bits(a.rate), tag); Assert.AreEqual(b.n, a.n, tag);
                }
                Assert.AreEqual(0, withGate.gate.RejectedCount); Assert.AreEqual(0, withGate.rejFrames.Count); traces++;
            }
            // source: the touchdown test is only ever evaluated AFTER W3.TrickCrestAir (short-circuit), at all four hook sites
            string dir = Path.Combine(Application.dataPath, "SkiView", "Scripts"); if (!Directory.Exists(dir)) Assert.Inconclusive("scripts folder not found");
            int sites = 0; foreach (string f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                if (f.Contains("Tests")) continue; string txt = File.ReadAllText(f);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(txt, "W3AirOrTouchdown")) { if (Path.GetFileName(f) == "SkiViewGame.Wave3AirSpin.cs") continue; sites++; Assert.AreEqual("W3.TrickCrestAir && ", txt.Substring(m.Index - 20, 20), Path.GetFileName(f) + ": guarded by the switch first"); }
            }
            Assert.AreEqual(4, sites, "BeginSpin, W3KeyTap x2, R reverse");
            TestContext.Out.WriteLine($"S-5 criterion 4: switch off byte-identical: gate accepts/touches/fires nothing (contact frame or not), {traces} frame traces bit-equal, 4 hook sites switch-guarded");
        }

        [Test] public void S5_no_committed_trick_contact_frame_tap_starts_a_normal_surface_spin_at_420_no_cue()
        {
            int cases = 0, spinFrames = 0;
            foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in LaunchRange(flip)) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; int contact = Go(vy, dt, new int[0], 0f).contact; Assert.GreaterOrEqual(contact, 1); string tag = $"{fps}fps flip={flip} vy {vy:0.00} fresh {fd:0} tap@{contact}";
                Run r = Go(vy, dt, new[] { contact }, 0f, true, 150, true, fd); cases++;
                Assert.AreEqual(1, r.freshAcceptedGround, tag + ": a normal surface start"); Assert.AreEqual(0, r.freshRejected, tag); Assert.AreEqual(0, r.gate.RejectedCount, tag + ": no cue"); Assert.AreEqual(0, r.rejFrames.Count, tag);
                Assert.IsTrue(r.fr[contact].spinning, tag + ": the spin starts on the contact frame");
                for (int i = contact; i < r.fr.Count; i++) if (r.fr[i].spinning) { Assert.AreEqual(Bits(W3AirSpin.SurfaceRateDegS), Bits(r.fr[i].rate), tag + $" frame {i}: surface rate"); Assert.LessOrEqual(Mathf.Abs(r.fr[i].dYaw), W3AirSpin.SurfaceRateDegS * dt + 1e-4f, tag); spinFrames++; }
                Assert.AreEqual(420f, W3AirSpin.SurfaceRateDegS); Assert.AreEqual(1, r.credits, tag); Assert.AreEqual((int)(fd / 180f), r.creditN, tag); Assert.AreEqual(fd, r.landedYaw, 0.01f, tag); Assert.Less(r.creditSnap, 0.01f, tag); Assert.IsFalse(r.Fell, tag);
            }
            TestContext.Out.WriteLine($"S-5 no over-blocking (1): {cases} contact-frame taps with NO committed trick: all started a normal surface spin, {spinFrames} spinning frames all at exactly 420 deg/s, 0 cues, all landed credited, 0 Fell");
        }

        [Test] public void S5_tap_on_the_frame_after_the_credit_is_a_normal_surface_spin_at_420_no_cue()
        {
            int cases = 0, spinFrames = 0;
            foreach (bool ext in new[] { false, true }) foreach (S5Case c in S5Cases(ext))
            {
                float dt = 1f / c.fps; int contact = Go(c.vy, dt, new int[0], c.cd).contact; string tag = c.ToString() + $" tap@{contact + 1} (frame after the credit)";
                Run r = Go(c.vy, dt, new[] { contact + 1 }, c.cd, true, 600, true, c.fd, 300); cases++;
                Assert.AreEqual(contact, r.creditFrame, tag + ": the committed trick was credited on the contact frame"); Assert.AreEqual((int)(c.cd / 180f), r.creditN, tag); Assert.Less(r.creditSnap, 0.01f, tag); Assert.IsFalse(r.Fell, tag);
                Assert.AreEqual(1, r.freshAcceptedGround, tag + ": accepted as a normal surface spin"); Assert.AreEqual(0, r.freshRejected, tag); Assert.AreEqual(0, r.gate.RejectedCount, tag + ": no cue"); Assert.AreEqual(contact + 1, r.surfaceBeginFrame, tag);
                Assert.IsTrue(r.fr[contact + 1].spinning, tag + ": spinning from the very next frame");
                for (int i = contact + 1; i < r.fr.Count; i++) if (r.fr[i].spinning) { Assert.AreEqual(Bits(W3AirSpin.SurfaceRateDegS), Bits(r.fr[i].rate), tag + $" frame {i}: surface rate 420"); spinFrames++; }
                Assert.AreEqual(2, r.credits, tag + ": the new spin lands and is credited as well"); Assert.AreEqual((int)(c.fd / 180f), r.credit2N, tag); Assert.AreEqual(r.freshYawAtBegin + c.fd, r.landed2Yaw, 0.01f, tag); Assert.Less(r.credit2Snap, 0.01f, tag);
            }
            TestContext.Out.WriteLine($"S-5 no over-blocking (2): {cases} taps on the frame right after the landing credit: all accepted as a normal surface spin, {spinFrames} spinning frames all at exactly 420 deg/s, 0 cues, both landings credited, 0 Fell");
        }

        // ---------------- sweeps ----------------

        /// <summary>Everything that can go wrong on the spin / fresh-start paths for one finished run: clamp saturation, late finish, no / double credit, yaw not landing on the committed total,
        /// credit snap (the Fell condition is > 45 deg), a fresh start accepted in the air. A tap on the contact frame (surface start) is excluded by the caller.</summary>
        static bool LandingFailure(Run r) => r.saturated || !(r.finalComplete >= 0 && r.finalComplete <= r.contact - W3AirSpin.LandingMarginFrames) || r.credits != 1 || Mathf.Abs(r.landedYaw - r.expectedYaw) >= 0.01f
            || r.creditN != r.committedN || r.creditSnap >= 0.01f || r.Fell || r.freshAccepted > 0;

        [Test] public void Sweep_with_fresh_starts_has_zero_clamp_saturations_and_zero_landing_failures()
        {
            int runs = 0, busy = 0, rej = 0, acc = 0, saturated = 0, failures = 0, fell = 0; var byFd = new Dictionary<float, int[]>(); foreach (float fd in FreshDegs) byFd[fd] = new int[2];
            int ungatedRuns = 0, ungatedFail = 0, ungatedFell = 0, ungatedSat = 0;
            foreach (int fps in Fps) foreach (bool flip in new[] { false, true }) foreach (float vy in S4Vys(flip)) foreach (float cd in S4Committed) foreach (float fd in FreshDegs)
            {
                float dt = 1f / fps; int contact = Go(vy, dt, new int[0], cd).contact;
                for (int f = FreshFirstFrame(fps); f <= contact; f++)
                {
                    Run r = Go(vy, dt, new[] { f }, cd, true, 150, true, fd); runs++;
                    if (r.freshBusy > 0) busy++;
                    if (r.saturated) saturated++; if (r.Fell) fell++;
                    if (LandingFailure(r)) { failures++; TestContext.Out.WriteLine($"FAIL {S4Tag(fps, vy, cd, fd, f)}"); }
                    if (r.freshRejected > 0) { rej++; byFd[fd][1]++; } if (r.freshAccepted > 0) { acc++; byFd[fd][0]++; }
                    Assert.AreEqual(r.rejFrames.Count, r.gate.RejectedCount, "one cue per rejected start");
                    ungatedRuns++; Run c = Go(vy, dt, new[] { f }, cd, true, 150, false, fd); if (LandingFailure(c)) ungatedFail++; if (c.Fell) ungatedFell++; if (c.saturated) ungatedSat++;
                }
            }
            TestContext.Out.WriteLine($"fresh sweep (v3.4, contact-frame taps included): {runs} runs (30/60/120 fps x wake/flip x 21 launches + vy 8.6/9.5 outside the spec range x committed 180/360/540/720 x fresh 180/360/540/720 x every frame from the end of the 0.30 s window THROUGH the contact frame); ignored while busy {busy}; fresh starts accepted {acc}, REJECTED {rej}; clamp saturations {saturated}, Fell {fell}, landing failures of any kind {failures}");
            foreach (float fd in FreshDegs) TestContext.Out.WriteLine($"  fresh {fd:0} deg: accepted {byFd[fd][0]}, rejected {byFd[fd][1]}");
            TestContext.Out.WriteLine($"  control (gate disabled, same {ungatedRuns} runs): {ungatedFail} landing failures of any kind, of which {ungatedFell} Fell and {ungatedSat} clamp saturations");
            Assert.Greater(ungatedFail, 0, "control: without the gate the fresh sweep has landing failures");
            Assert.AreEqual(0, acc, "no fresh start accepted while a trick is committed"); Assert.AreEqual(0, saturated, "the clamp never cut a rotation"); Assert.AreEqual(0, fell); Assert.AreEqual(0, failures, "zero landing failures of any kind"); Assert.Greater(rej, 1000);
        }
    }
}
