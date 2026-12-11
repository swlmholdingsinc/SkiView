using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>w3_trick_crest_air hang-synced airborne spin (W3AirSpin): every airborne chart trick finishes its rotation before touchdown
    /// across the whole spec launch range at 30 / 60 / 120 fps, the DERIVED clamp never cuts a launch-time request, the surface rate is
    /// unchanged, and the switch-off path is the live 420. The frame loop below mirrors TrickStep order exactly:
    /// W3AirStep(dt) (parabola) THEN AdvanceTrickSpin(dt) (yaw), and BeginSpin launches inside ReadTrickInput, i.e. after that frame's AirStep.</summary>
    public class W3AirSpinTests
    {
        static readonly int[] Fps = { 30, 60, 120 };

        struct Result { public int completeFrame, contactFrame; public bool saturated; public float remainAtContact; public float peakRate; }

        /// <summary>Launch at frame 0 (y = 0, vy = vy0) with `deg` requested; extraTapFrames add +180 (same direction) at those frames.</summary>
        static Result Sim(float vy0, float dt, float deg, int[] extraTapFrames = null)
        {
            float y = 0f, vy = vy0, remain = deg; var r = new Result { completeFrame = -1, contactFrame = -1 };
            for (int f = 0; f < 100000; f++)
            {
                if (f > 0 && W3Trick.AirStep(ref y, ref vy, dt)) { r.contactFrame = f; r.remainAtContact = Mathf.Abs(remain); return r; }
                if (extraTapFrames != null) foreach (int t in extraTapFrames) if (t == f) remain += 180f;     // ReadTrickInput runs before AdvanceTrickSpin
                if (Mathf.Abs(remain) >= 0.5f)
                {
                    float rate = W3AirSpin.EffectiveRate(true, true, W3AirSpin.SurfaceRateDegS, remain, y, vy, dt, out bool sat);
                    r.saturated |= sat; r.peakRate = Mathf.Max(r.peakRate, rate);
                    float step = Mathf.Sign(remain) * rate * dt; if (Mathf.Abs(step) > Mathf.Abs(remain)) step = remain;
                    remain -= step;
                    if (Mathf.Abs(remain) < 0.5f && r.completeFrame < 0) r.completeFrame = f;
                }
                else if (r.completeFrame < 0) r.completeFrame = f;
            }
            throw new Exception("never landed");
        }

        // every airborne row of the chart with the rotation its trick requests (starters WB / WF 180; the 13 from the key table; store-deck rows from IWWF 9.22)
        static IEnumerable<(string code, bool flip, float deg)> AirborneChart()
        {
            for (int i = 0; i < W3TrickRules.Table.Length; i++)
            {
                TrickRow t = W3TrickRules.Table[i]; if (!t.Airborne) continue;
                float deg = 180f;
                foreach (var k in W3TrickKeys.Rows) if (k.code == t.code) deg = k.Degrees;
                // 10c-store-rules: store-deck airborne codes use the rotation in their IWWF 9.22 description (Pag. 45-46)
                if (t.code == "WO" || t.code == "WBB" || t.code == "TWO" || t.code == "TWBB") deg = 360f;
                if (t.code == "W5B") deg = 540f;
                if (t.code == "BFL" || t.code == "FFL") deg = 0f;   // Backward / Forward Somersault: no yaw
                if (t.code == "BFLB") deg = 180f;                   // 180 Wake Flip Half Twist F-B
                yield return (t.code, t.flip, deg);
            }
        }

        static IEnumerable<float> LaunchRange(bool flip)
        {
            for (int i = 0; i <= 20; i++) yield return W3Trick.LaunchVy(i / 20f, flip);   // full spec edge-load range 0..1
        }

        [Test] public void Chart_coverage_is_the_two_wake_starters_the_13_keyed_codes_and_the_store_deck_airborne_rows()
        {
            // 10c-store-rules retarget (same strength): the previous 15 (WB/WF + 13 keyed), plus the 10 sourced store-deck airborne rows
            var codes = new List<string>(); foreach (var c in AirborneChart()) codes.Add(c.code);
            Assert.AreEqual(25, codes.Count);
            CollectionAssert.IsSupersetOf(codes, new[] { "WB", "WF", "W7B", "TWLF", "SL7F", "BFLO", "BFL5B", "FFL5F", "FFLSL5F" });
            CollectionAssert.IsSupersetOf(codes, new[] { "WO", "WBB", "W5B", "TWB", "TWF", "TWO", "TWBB", "BFL", "FFL", "BFLB" });
            float max = 0f; foreach (var c in AirborneChart()) max = Mathf.Max(max, c.deg);
            Assert.AreEqual(720f, max); Assert.AreEqual(720f, W3AirSpin.MaxChartDeg, "no chart code needs 900");
        }

        [Test] public void Every_airborne_chart_trick_finishes_before_touchdown_across_the_full_launch_range_at_30_60_120_fps()
        {
            int cases = 0;
            foreach (var c in AirborneChart())
                foreach (float vy in LaunchRange(c.flip))
                    foreach (int fps in Fps)
                    {
                        float dt = 1f / fps; Result r = Sim(vy, dt, c.deg); cases++;
                        string tag = $"{c.code} vy={vy:0.00} {fps}fps";
                        Assert.IsFalse(r.saturated, tag + " clamp engaged");
                        Assert.GreaterOrEqual(r.completeFrame, 0, tag + " never completed");
                        Assert.LessOrEqual(r.completeFrame, r.contactFrame - W3AirSpin.LandingMarginFrames, tag + ": rotation must finish >= 1 frame before contact");
                        Assert.AreEqual(0f, r.remainAtContact, 0.5f, tag);
                    }
            Assert.AreEqual(25 * 21 * 3, cases);   // 10c-store-rules: 15 previous airborne + 10 sourced store-deck airborne rows
        }

        [Test] public void Predicted_airtime_is_the_integrator_count_and_stays_within_one_frame_of_2vy_over_g()
        {
            foreach (int fps in Fps) foreach (float vy in LaunchRange(false))
            {
                float dt = 1f / fps; int n = W3AirSpin.AirStepsToTouchdown(0f, vy, dt);
                Assert.That(Mathf.Abs(n * dt - W3Trick.HangTime(vy)), Is.LessThanOrEqualTo(dt + 1e-4f), $"vy {vy} {fps}fps");
                Assert.AreEqual(n, Sim(vy, dt, 0f).contactFrame, "the loop in AirStepsToTouchdown is the game's integrator");
            }
            Assert.AreEqual(0, W3AirSpin.AirStepsToTouchdown(0f, 3f, 0f));
        }

        [Test] public void Derived_clamp_formula_value_and_it_never_cuts_a_request_made_at_launch()
        {
            Assert.AreEqual(720f, W3AirSpin.MaxChartDeg);
            Assert.That(W3AirSpin.ShortestHangS, Is.EqualTo(0.489f).Within(0.002f), "spec hang floor 0.49 s");
            foreach (int fps in Fps)
            {
                float dt = 1f / fps, cap = W3AirSpin.MaxRateDegS(dt);
                Assert.AreEqual(720f / (2f * 2.4f / 9.81f - dt), cap, 0.01f, fps + "fps formula");
                Assert.Greater(cap, W3AirSpin.SurfaceRateDegS);
                float worst = 0f;
                foreach (var c in AirborneChart()) foreach (float vy in LaunchRange(c.flip))
                {
                    float need = c.deg / (W3AirSpin.UsableUpdates(0f, vy, dt) * dt); worst = Mathf.Max(worst, need);
                    Assert.LessOrEqual(need, cap + 1e-3f, $"{c.code} vy {vy} {fps}fps: demand {need:0} > clamp {cap:0}");
                }
                Assert.That(worst, Is.GreaterThan(0.97f * cap), fps + "fps: the clamp is the tight bound (W7B / SL7F off the minimum launch), not an arbitrary ceiling");
            }
        }

        [Test] public void Without_the_v31_gate_a_late_chain_tap_is_flagged_never_silently_cut__this_is_why_the_gate_exists()
        {
            // 0.10 s between taps; W7B / SL7F (4 taps) and 3-tap codes; wake and flip launches over the full range
            int sat = 0, done = 0;
            foreach (var c in AirborneChart()) foreach (float vy in LaunchRange(c.flip)) foreach (int fps in Fps)
            {
                int taps = (int)(c.deg / 180f); if (taps < 2) continue;
                var tf = new List<int>(); for (int k = 1; k < taps; k++) tf.Add(Mathf.RoundToInt(0.10f * fps * k));
                Result r = Sim(vy, 1f / fps, 180f, tf.ToArray());
                bool finished = r.completeFrame >= 0 && r.completeFrame <= r.contactFrame - W3AirSpin.LandingMarginFrames;
                Assert.IsTrue(finished || r.saturated, $"{c.code} vy {vy:0.00} {fps}fps: incomplete with no saturation flag");
                if (finished) done++; else sat++;
            }
            Assert.Greater(done, 0); TestContext.Out.WriteLine($"chain 0.10 s: finished {done}, flagged-incomplete {sat}");
        }

        [Test] public void A_request_made_inside_the_hang_is_never_slower_than_the_surface_rate_and_180_keeps_the_live_floor()
        {
            float y = 0f, vy = W3Trick.LaunchVy(1f, false);
            float r180 = W3AirSpin.AirRate(180f, y, vy, 1f / 60f, out bool sat);
            Assert.IsFalse(sat); Assert.AreEqual(420f, r180, 1e-3f, "180 over a long hang: the floor is the live rate");
            Assert.Greater(W3AirSpin.AirRate(720f, 0f, W3Trick.LaunchVy(0f, false), 1f / 60f, out sat), 420f);
            Assert.AreEqual(W3AirSpin.AirRate(-540f, 0f, 3f, 1f / 60f, out _), W3AirSpin.AirRate(540f, 0f, 3f, 1f / 60f, out _), 1e-3f, "direction symmetric");
        }

        [Test] public void Surface_rate_is_unchanged_and_switch_off_is_exactly_the_live_rate()
        {
            foreach (bool air in new[] { false, true }) foreach (float vy in new[] { 0f, 2.4f, 5f }) foreach (float rem in new[] { 180f, 720f, -540f })
            {
                Assert.AreEqual(420f, W3AirSpin.EffectiveRate(false, air, 420f, rem, 0.1f, vy, 1f / 60f, out bool s1), "switch off");
                Assert.IsFalse(s1);
                Assert.AreEqual(420f, W3AirSpin.EffectiveRate(true, false, 420f, rem, 0f, vy, 1f / 60f, out bool s2), "on the water");
                Assert.IsFalse(s2);
            }
            Assert.AreEqual(420f, W3AirSpin.SurfaceRateDegS);
            Assert.AreEqual(777f, W3AirSpin.EffectiveRate(false, true, 777f, 720f, 0f, 3f, 1f / 60f, out _), "the caller's trickSpinSpeed is returned untouched");
        }

        static string ScriptsDir()
        {
            string p = Path.Combine(Application.dataPath, "SkiView", "Scripts");
            if (!Directory.Exists(p)) Assert.Inconclusive("scripts folder not found: " + p);
            return p;
        }

        [Test] public void Hook_is_guarded_ordered_and_labelled()
        {
            string dir = ScriptsDir();
            // store port 10c-store: the 420 surface rate is the bridge field, the rate line is in the deck engine's AdvanceTrickSpin, and the store
            // TrickStep runs the air step before input, the yaw step, the confirm window and the clock (main's order, W3AirTapTests.Go)
            StringAssert.Contains("float trickSpinSpeed = 420f;", File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3DeckBridge.cs")));
            string eng = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3DeckEngine.cs"));
            StringAssert.Contains("float step = Mathf.Sign(trickSpinRemain) * (W3.TrickCrestAir && w3Airborne ? W3AirSpinRate(dt) : trickSpinSpeed) * dt;", eng);
            Assert.Less(eng.IndexOf("W3CrestStep(dt);"), eng.IndexOf("W3AirStep(dt);"), "crest detector before the parabola");
            Assert.Less(eng.IndexOf("void W3DeckAdvance(float dt)"), eng.IndexOf("AdvanceTrickSpin(dt);"), "the yaw step runs inside W3DeckAdvance");
            string trick = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Trick.cs"));
            string[] order = { "if (W3.TrickCrestAir) W3DeckAirStep(dt); else", "if (W3DeckEngine) ReadTrickInput(dt);", "if (W3DeckEngine) W3DeckAdvance(dt);", "if (W3.TrickRules) W3PendingStep(dt);", "trickClock -= dt;" };
            int ts = trick.IndexOf("void TrickStep(float dt)"); Assert.Greater(ts, 0);
            for (int i = 0; i < order.Length; i++) Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(trick, System.Text.RegularExpressions.Regex.Escape(order[i])).Count, order[i]);
            for (int i = 1; i < order.Length; i++) Assert.Less(trick.IndexOf(order[i - 1], ts), trick.IndexOf(order[i], ts), "AirStep must run before the yaw step (the sim order): " + order[i - 1] + " < " + order[i]);
            string part = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3AirSpin.cs"));
            StringAssert.Contains("W3AirSpin.EffectiveRate(true, true, trickSpinSpeed, trickSpinRemain, w3AirY, w3AirVy, dt, out bool sat)", part);
            StringAssert.Contains("PENDING HD-footage refinement", part);
            StringAssert.Contains("DERIVED", part);
            string logic = File.ReadAllText(Path.Combine(dir, "Wave3", "W3AirSpin.cs"));
            StringAssert.Contains("[DERIVED] clamp", logic);
            StringAssert.Contains("MaxChartDeg / (ShortestHangS - LandingMarginFrames * Mathf.Max(0f, dt))", logic);
            foreach (string f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
                if (Path.GetFileName(f) != "SkiViewGame.Wave3AirSpin.cs" && Path.GetFileName(f) != "SkiViewGame.Wave3DeckEngine.cs" && !f.Contains("Tests"))
                    StringAssert.DoesNotContain("W3AirSpinRate(", File.ReadAllText(f), Path.GetFileName(f));
        }
    }
}
