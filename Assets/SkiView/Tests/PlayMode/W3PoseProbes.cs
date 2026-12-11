using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SkiView.Wave3.Probes
{
    /// <summary>Blake 03 section 2 Play Mode angle probes for the Wave 3 jump / trick rows (PM-JMP-01/02, PM-TRK-01..03) plus
    /// scene-only checks from 02 (TRK-EVT-01, TRK-EVT-03). STUBS: written against the IW3PoseProbe contract, not yet run in
    /// Unity (no Unity on the box or SWLMHOLDINGSINC). First run: confirm ProbeScene loads a lake with SkiViewGame, tune
    /// MaxSimSeconds, then wire the CSV line into Blake's report. PM-SLM-01..06 (slalom) are out of Wave 3 scope.
    /// Run: Unity -batchmode -runTests -testPlatform PlayMode -testCategory W3Probe -testResults w3-probes.xml</summary>
    [Category("W3Probe")]
    [Timeout(600000)]   // 6d2n7b: per-test 10 min (UTF default 180 s)
    public class W3PoseProbes
    {
        public const string ProbeScenePath = "Assets/SkiView/Scenes/SkiViewLake.unity";   // SkiViewBuilder.SCENE
        const string ProbeScene = "SkiViewLake";   // in EditorBuildSettings (index 1); ramp-equipped for jump probes
        const float MaxSimSeconds = 90f;

        IW3PoseProbe probe;

        [UnitySetUp]
        public IEnumerator Boot()
        {
            Time.fixedDeltaTime = 1f / 60f; Random.InitState(1234);   // Blake determinism contract
#if UNITY_EDITOR
            // 6d2n7: SkiViewLake is not in the store player build profile, so load it BY PATH in the editor (test-only; build profile untouched).
            if (!System.IO.File.Exists(ProbeScenePath)) Assert.Fail("probe scene missing: " + ProbeScenePath);
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ProbeScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            Debug.Log("[W3PROBE] SCENE loaded by path " + ProbeScenePath + " active=" + SceneManager.GetActiveScene().name);
#else
            yield return SceneManager.LoadSceneAsync(ProbeScene, LoadSceneMode.Single);
#endif
            yield return null;
            probe = null;
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (mb is IW3PoseProbe p) { probe = p; break; }
            if (probe == null) Assert.Fail("no IW3PoseProbe (SkiViewGame) in " + ProbeScene);   // 6d2n7: a scene problem is a FAIL, not Inconclusive
        }

        static void Csv(string id, string ev, string metric, float v, float lo, float hi)
            => Debug.Log($"[W3PROBE] {id},{ev},{metric},{v:0.###},{lo:0.###},{hi:0.###},{(v >= lo && v <= hi ? "PASS" : "FAIL")}");

        IEnumerator RunJump(float popTau, System.Action<W3ProbeSample> each)
        {
            Assert.IsTrue(probe.W3Drive("w3:all"));
            if (!probe.W3Drive("setup:jump")) Assert.Inconclusive("lake has no ramp");
            probe.W3Drive("jump:pop=" + popTau.ToString(System.Globalization.CultureInfo.InvariantCulture));
            float t = 0f; bool seenJump = false;
            while (t < MaxSimSeconds)
            {
                ProbeUnpause.Run("PM jump");   // 6d2n7b test-only: probe scene opens a SkiViewUI menu (timeScale 0)
                var s = probe.W3Sample(); each(s);
                if (s.jphase != 0) seenJump = true; else if (seenJump) yield break;   // JPhase.None again: run over
                t += Time.deltaTime; yield return null;
            }
            Assert.Fail("jump run did not finish in " + MaxSimSeconds + " s");
        }

        [UnityTest] public IEnumerator PMJMP01_ramp_to_landing_envelope()
        {
            float rampLoMax = 0f, rampHiMax = 0f, flightPitchMax = 0f, landMin = 1f;
            float peakT = -1f, peakAbs = -1f, uprightT = -1f, lastLandJT = -1f;
            yield return RunJump(0.86f, s =>
            {
                if (s.jphase == 2 && s.rampTau < 0.67f) rampLoMax = Mathf.Max(rampLoMax, s.jumpCrouch);
                if (s.jphase == 2 && s.rampTau > 0.98f) rampHiMax = Mathf.Max(rampHiMax, s.jumpCrouch);
                if (s.jphase == 3) flightPitchMax = Mathf.Max(flightPitchMax, s.jumpPitch);
                if (s.jphase == 4)
                {
                    lastLandJT = s.jT;
                    landMin = Mathf.Min(landMin, s.jumpCrouch);
                    float a = s.absorb;
                    if (a > peakAbs) { peakAbs = a; peakT = s.jT; }
                    if (peakT >= 0f && uprightT < 0f && s.jT > peakT && a <= 1e-4f) uprightT = s.jT;
                }
                else if (lastLandJT >= 0f && uprightT < 0f && peakT >= 0f) uprightT = lastLandJT;
            });
            Csv("PM-JMP-01", "Jump", "ramp_crouch_tau_lt_0.67", rampLoMax, 0f, 0.62f);
            Csv("PM-JMP-01", "Jump", "ramp_crouch_tau_to_1", rampHiMax, 0.90f, 1f);
            Csv("PM-JMP-01", "Jump", "flight_pitch", flightPitchMax, 0f, 36f);
            Csv("PM-JMP-01", "Jump", "landing_dip", landMin, 0f, 0.60f);
            Csv("PM-JMP-01", "Jump", "absorb_peak_s", peakT, 0.12f, 0.20f);          // C-J2 RULED closed band
            Csv("PM-JMP-01", "Jump", "upright_s", uprightT, 0.36f, 0.52f);           // 0.44 ±0.08
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[W3PROBE] PM-JMP-01 C-J2 RULED peak_s={0:0.###} upright_s={1:0.###} dip={2:0.###} band=0.12-0.20 upright=0.44±0.08 dip<=0.60 hips_above_knees=EditMode:Gate4",
                peakT, uprightT, landMin));
            Assert.That(rampLoMax, Is.LessThanOrEqualTo(0.62f)); Assert.That(rampHiMax, Is.GreaterThanOrEqualTo(0.90f));
            Assert.That(flightPitchMax, Is.LessThanOrEqualTo(36f)); Assert.That(landMin, Is.LessThanOrEqualTo(0.60f));
            Assert.That(peakT, Is.InRange(0.12f, 0.20f), "C-J2 RULED absorb peak 0.12-0.20 s");
            Assert.That(uprightT, Is.InRange(0.36f, 0.52f), "C-J2 RULED upright 0.44±0.08 s");
        }

        [UnityTest] public IEnumerator PMJMP02_late_pop_out_the_front() { yield return BandH(1.02f, "OUT THE FRONT"); }
        [UnityTest] public IEnumerator PMJMP02_early_pop_fell_back() { yield return BandH(0.50f, "FELL BACK"); }
        [UnityTest] public IEnumerator PMJMP02_no_pop_rides_out() { yield return BandH(-1f, "SCORED"); }

        IEnumerator BandH(float tau, string want)
        {
            string last = ""; float pitchAtTd = float.NaN; int prevPhase = 0;
            yield return RunJump(tau, s =>
            {
                if (prevPhase == 3 && s.jphase != 3) pitchAtTd = s.skiPitchFly;
                prevPhase = s.jphase; if (!string.IsNullOrEmpty(s.jumpResult)) last = s.jumpResult;
            });
            Debug.Log($"[W3PROBE] PM-JMP-02,Jump,tau={tau},skiPitchFly={pitchAtTd:0.0},result={last},fallPresent=PENDING-WAVE2");
            Assert.AreEqual(want, last);
            // FallPresentMode (OtfTipdig / EdgeBack) arrives with Wave 2 (Blake 01); assert it here at fold-in.
        }

        IEnumerator RunTrick(string force, float seconds, System.Action<W3ProbeSample> each)
        {
            Assert.IsTrue(probe.W3Drive("w3:all"));
            Assert.IsTrue(probe.W3Drive("setup:trick"));
            float t = 0f;
            while (t < MaxSimSeconds && probe.W3Sample().mode != 6) { ProbeUnpause.Run("PM trick"); t += Time.deltaTime; yield return null; }   // Mode.Trick
            if (probe.W3Sample().mode != 6) Assert.Fail("never reached Mode.Trick");
            Assert.IsTrue(probe.W3Drive("trick:" + force), force);
            for (float u = 0f; u < seconds; u += Time.deltaTime) { ProbeUnpause.Run("PM trick"); each(probe.W3Sample()); yield return null; }
            probe.W3Drive("trick:none");
        }

        [UnityTest] public IEnumerator PMTRK01_toe_handle_anchor_and_arm_length()
        {
            float gapMax = 0f, elbowMin = 180f, elbowMax = 0f, flipMax = 0f; float t0 = Time.time;
            var series = new List<float>();
            yield return RunTrick("TWLF", 2f, s =>
            {
                if (Time.time - t0 < 0.5f) return;   // after the 0.45 s strap-in (TWLF window)
                float d = s.toeAnchorGap6d2n;        // always vs 6d2n ToeLoopAnchorWorld (an 8 cm spec-foot gap FAILs)
                series.Add(d);
                gapMax = Mathf.Max(gapMax, d);
                elbowMin = Mathf.Min(elbowMin, Mathf.Min(s.elbowL, s.elbowR)); elbowMax = Mathf.Max(elbowMax, Mathf.Max(s.elbowL, s.elbowR));
                flipMax = Mathf.Max(flipMax, Mathf.Max(s.elbowPlaneDeltaL, s.elbowPlaneDeltaR));
            });
            float min = series.Count > 0 ? series[0] : 0f, sum = 0f;
            foreach (var d in series) { if (d < min) min = d; sum += d; }
            float mean = series.Count > 0 ? sum / series.Count : 0f;
            int pass = (series.Count > 0 && gapMax <= 0.03f) ? 1 : 0;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var parts = new string[series.Count];
            for (int i = 0; i < series.Count; i++) parts[i] = series[i].ToString("0.###", inv);
            Debug.Log("[W3PROBE] PM-TRK-01 TWLF dist(handle,ToeLoopAnchorWorld) n=" + series.Count
                + " min=" + min.ToString("0.###", inv) + " max=" + gapMax.ToString("0.###", inv)
                + " mean=" + mean.ToString("0.###", inv) + " pass=" + pass
                + " series=" + string.Join(",", parts));
            Debug.Log("[W3PROBE] PM-TRK-01 elbow min=" + elbowMin.ToString("0.#", inv) + " max=" + elbowMax.ToString("0.#", inv)
                + " band=120-175 max_per_frame_swivel_deg=" + flipMax.ToString("0.#", inv) + " limit=20"
                + " elbow_pass=" + ((elbowMin >= 120f && elbowMax <= 175f) ? 1 : 0)
                + " swivel_pass=" + ((flipMax <= 20f) ? 1 : 0));
            Csv("PM-TRK-01", "Trick", "toe_anchor_gap_m", gapMax, 0f, 0.03f);
            Csv("PM-TRK-01", "Trick", "elbow_min", elbowMin, 120f, 175f); Csv("PM-TRK-01", "Trick", "elbow_max", elbowMax, 120f, 175f);
            Csv("PM-TRK-01", "Trick", "elbow_plane_delta", flipMax, 0f, 20f);
            Assert.That(gapMax, Is.LessThanOrEqualTo(0.03f), "toe-hold must be within 0.03 m of 6d2n ToeLoopAnchorWorld");
            Assert.That(elbowMin, Is.GreaterThanOrEqualTo(120f)); Assert.That(elbowMax, Is.LessThanOrEqualTo(175f));
            Assert.That(flipMax, Is.LessThanOrEqualTo(20f));
        }

        [UnityTest] public IEnumerator PMTRK02_flip_world_up_and_hand_floor_gate()
        {
            float upWorst = 0f, handWorst = 0f, rollDeltaMax = 0f, prevRoll = float.NaN;
            yield return RunTrick("BFLO", 1.6f, s =>
            {
                if (Mathf.Abs(Mathf.DeltaAngle(0f, s.trickFlipPitch)) > 90f) upWorst = Mathf.Max(upWorst, s.worldUpBlend);
                if (s.trickAirborne) handWorst = Mathf.Max(handWorst, s.handFloorW);
                if (!float.IsNaN(prevRoll)) rollDeltaMax = Mathf.Max(rollDeltaMax, Mathf.Abs(Mathf.DeltaAngle(prevRoll, s.pelvisRollDeg)));
                prevRoll = s.pelvisRollDeg;
            });
            Csv("PM-TRK-02", "Trick", "worldUpBlend_inverted", upWorst, 0f, 0.05f);
            Csv("PM-TRK-02", "Trick", "handFloor_airborne", handWorst, 0f, 0f);
            Csv("PM-TRK-02", "Trick", "pelvis_roll_delta", rollDeltaMax, 0f, 25f);
            Assert.That(upWorst, Is.LessThanOrEqualTo(0.05f)); Assert.AreEqual(0f, handWorst); Assert.That(rollDeltaMax, Is.LessThan(25f));
        }

        [UnityTest] public IEnumerator PMTRK03_trick_fall_zeroing_stays_out_of_slalom_ui()
        {
            // STUB: needs a deterministic fall trigger in trick mode (lean > 55 deg during a spin). Until a probe command exists,
            // this asserts the invariant on whatever the autopilot does: the slalom Fall UI is never shown in trick mode.
            bool slalomUi = false;
            yield return RunTrick("none", 20f, s => slalomUi |= s.slalomFallUi);
            Assert.IsFalse(slalomUi);
            Assert.Inconclusive("PM-TRK-03 fall injection not wired yet (see STAGED_README open items)");   // UNVERIFIED: never PASS; Blake sign-off only
        }

        [UnityTest] public IEnumerator TRKEVT01_EVT03_clock_and_gear_scene_checks()
        {
            // STUB: TRK-EVT-01 passDir flip and TRK-EVT-03 slalom-ski visibility need SkiViewGame accessors that the probe
            // contract does not expose yet (passDir, ski renderers). Kept as a named placeholder so the probe list matches Blake's.
            yield return null;
            Assert.Inconclusive("TRK-EVT-01 / TRK-EVT-03 scene accessors pending");   // UNVERIFIED: never PASS; Blake sign-off only
        }
    }
}
