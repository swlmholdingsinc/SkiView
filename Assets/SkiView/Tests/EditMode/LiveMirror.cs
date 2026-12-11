using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>Test-only mirrors of the LIVE store formulas (Booster store tree, fold-in base b09e21b1) that Blake's gates grade (the live code is in
    /// Assembly-CSharp, which an asmdef test assembly cannot reference). W3LiveDriftTests asserts every exact source line below still exists, so a
    /// mirror can never silently drift from the shipped code. Re-mirrored 28 Nov 2026 (Q-RAY-J3) from main 10465f88 to the store lines.
    ///
    /// The store OFF jump pose is driven by the PoseTbl pose table (class SkierPoses: takeoffKnee*, takeoffTorso*, FlightPose, preLand*/land*,
    /// CrouchForKnee, landRecoverSec). SkierPoses.cs is a store-only file that is not in the fold-in tree or on the box (Diego's refcheck stubs it
    /// empty), so its numbers cannot be mirrored. Mirrors of PoseTbl-driven quantities pin the store source lines (drift test) and report
    /// Inconclusive with that reason instead of grading a formula the store no longer runs; every W3 assertion in those tests runs first.</summary>
    public static class LiveMirror
    {
        public const string PoseTblMissing = "store OFF value is PoseTbl-driven (SkierPoses.cs is store-only, not in tree b09e21b1 or on the box); source lines pinned by W3LiveDriftTests, value not mirrorable: ";
        static float PoseTbl(string what) { Assert.Inconclusive(PoseTblMissing + what); return float.NaN; }

        // ---------------- ramp (SkiViewGame.Jump.cs:640-644, JPhase.Ramp) ----------------
        public const string RampExtendSrc = "float extend = Mathf.InverseLerp(0.55f, 1f, tau);";                                     // :640
        public const string RampKneeSrc = "float kneeT = Mathf.Lerp(tp.takeoffKneeIn, tp.takeoffKneeOut, extend);";                    // :641
        public const string RampTorsoSrc = "float torsoW = Mathf.Lerp(tp.takeoffTorsoContact, tp.takeoffTorsoLip, extend);";           // :643
        public const string RampCrouchSrc = "jumpTorsoTarget = torsoW; jumpCrouch = SkierPoses.CrouchForKnee(kneeT); jumpPitch = torsoW + rampDeg; jumpHandleIn = tp.takeoffHandleIn;";   // :644
        public static float RampCrouch(float tau) => PoseTbl("ramp crouch CrouchForKnee(Lerp(takeoffKneeIn, takeoffKneeOut, extend)) Jump.cs:641/644");

        // ---------------- flight (SkiViewGame.Jump.cs:716-720) ----------------
        public const string FlightPoseSrc = "fp.FlightPose(jPost, land, out float bodyFwd, out float tipUp, out float flightKnee, out float vHalf);";   // :716
        public const string FlightSrc = "jumpCrouch = SkierPoses.CrouchForKnee(flightKnee);";                                          // :717
        public const string FlightPitchSrc = "jumpPitch = jumpVisualTip + bodyFwd; jumpTorsoTarget = bodyFwd;";                       // :719
        public const string VYawSrc = "jumpHandleIn = fp.flightHandleIn; jumpTip = 0f; jumpVYaw = vHalf; jumpSink = 0f;";               // :720
        public static float FlightCrouch(float jPost, float land) => PoseTbl("flight crouch CrouchForKnee(flightKnee) Jump.cs:716-717");
        public static float FlightPitch(float jPost, float land, float landPitchWant) => PoseTbl("flight pitch jumpVisualTip + bodyFwd (FlightPose) Jump.cs:716-719");

        // ---------------- landing (SkiViewGame.Jump.cs:771-777, 791) ----------------
        public const string AbsorbSrc = "float into = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(jT / 0.16f));";                          // :771
        public const string LandingKneeSrc = "float kneeL = Mathf.Lerp(Mathf.Lerp(lp.preLandKnee, lp.landKnee, into), lp.approachKnee, back);";   // :773
        public const string LandingCrouchSrc = "jumpCrouch = SkierPoses.CrouchForKnee(kneeL);";                                       // :776
        public const string LandingPitchSrc = "jumpPitch = jumpVisualTip + torso; jumpTorsoTarget = torso;";                          // :777
        public const string LandingEndSrc = "if (jphase == JPhase.Landing && jT > (W3.JumpPose ? W3LandingEndS : lp.landRecoverSec))";   // :791 (store recover time when OFF)
        public static float LandingCrouch(float jT) => PoseTbl("landing crouch CrouchForKnee(Lerp(Lerp(preLandKnee, landKnee, into), approachKnee, back)) Jump.cs:773/776");
        public static float AbsorbAt(float jT) => PoseTbl("landing absorb (SmoothStep into / back over lp.landRecoverSec) Jump.cs:771-773; main's Sin(jT/0.5 pi) absorb is not in the store");

        // ---------------- crash test (SkiViewGame.Jump.cs:734) ----------------
        public const string CrashSrc = "skiPitchFly < 2f || skiPitchFly > 16.5f";
        public static bool Crash(float skiPitchFly) => skiPitchFly < 2f || skiPitchFly > 16.5f;

        // ---------------- PopEffect (SkiViewGame.Jump.cs:547-552; landing pitch from pop timing) ----------------
        public const string PopNoneSrc = "if (tau < 0f) { dv = 0.45f; pitch = 6.5f; return; }";                                        // :547
        public const string PopLateSrc = "if (tau > 1f) { dv = 0.25f; pitch = -1f; return; }";                                         // :548
        public const string PopEarlySrc = "if (tau < 0.6f) { dv = effPop * 0.25f; pitch = 7.5f + (0.78f - tau) * 42f; return; }";      // :549
        public const string PopRampUpSrc = "if (tau < 0.78f) { dv = effPop * Mathf.Lerp(0.45f, 0.92f, (tau - 0.6f) / 0.18f); pitch = 7.5f + (0.78f - tau) * 24f; return; }";   // :550
        public const string PopSweetSrc = "if (tau <= 0.96f) { dv = effPop * (1.04f - Mathf.Abs(tau - 0.87f) * 1.15f); pitch = 8.2f; return; }";   // :551
        public const string PopLipSrc = "dv = effPop * 0.82f; pitch = 7.5f - (tau - 0.96f) * 120f;";                                   // :552
        public static float PopPitch(float tau)
        {
            if (tau < 0f) return 6.5f;
            if (tau > 1f) return -1f;
            if (tau < 0.6f) return 7.5f + (0.78f - tau) * 42f;
            if (tau < 0.78f) return 7.5f + (0.78f - tau) * 24f;
            if (tau <= 0.96f) return 8.2f;
            return 7.5f - (tau - 0.96f) * 120f;
        }

        // ---------------- touchdown bursts, switch OFF (SkiViewGame.Jump.cs:749-752) ----------------
        public const string RingSrc = "splash[5] = new Vector4(jPos.x, jPos.z, simTime, 0.85f);";                                       // :749
        public const string SheetSrc = "EmitBurst(crashSheet, jPos + hv.normalized * 0.6f, 110, hv * 0.45f, 2.0f, 1.4f, 3.4f, 0.95f, fxRnd);";   // :750
        public const string DropsSrc = "EmitBurst(crashDrops, jPos + hv.normalized * 0.4f, 290, hv * 0.55f, 2.6f, 1.6f, 4.4f, 0.95f, fxRnd);";   // :751
        public const string MistSrc = "EmitBurst(crashMist, jPos + hv.normalized * 0.8f + Vector3.up * 0.4f, 38, hv * 0.35f, 2.4f, 0.5f, 1.8f, 1f, fxRnd);";   // :752
        public const int SheetN = 110, DropsN = 290, MistN = 38; public const float RingW = 0.85f;

        // ---------------- trick (SkiViewGame.Trick.cs) ----------------
        public const string Pass1FallSrc = "if (fell && trickPass == 1";   // :751 prefix: the patched line appends "&& !W3.TrickRules)"
        public const string ReverseOnceSrc = "if (trickLast == null || trickLastHadRev)";   // :680 store reverse: once per trickLast (the store has no 1.2 s cap; main :508 had)
        public const string ReverseTableSrc = "float dy = (c == TrickCode.O || c == TrickCode.BB || c == TrickCode.WO || c == TrickCode.WBB) ? -360f";   // :687
        // :81-102 store ChartPoints (22 rows)
        public static readonly string[] ChartSrc =
        {
            "TrickCode.S    => 40,",
            "TrickCode.B    => 60,",
            "TrickCode.F    => 60,",
            "TrickCode.O    => 90,",
            "TrickCode.BB   => 90,",
            "TrickCode.WB   => 80,",
            "TrickCode.WF   => 80,",
            "TrickCode.WO   => 150,",
            "TrickCode.WBB  => 150,",
            "TrickCode.W5B  => 310,",
            "TrickCode.BFL  => 500,",
            "TrickCode.FFL  => 800,",
            "TrickCode.BFLB => 750,",
            "TrickCode.TS   => 130,",
            "TrickCode.TB   => 100,",
            "TrickCode.TF   => 100,",
            "TrickCode.TO   => 200,",
            "TrickCode.TBB  => 200,",
            "TrickCode.TWB  => 150,",
            "TrickCode.TWF  => 150,",
            "TrickCode.TWO  => 300,",
            "TrickCode.TWBB => 330,",
        };
        public static readonly string[] StarterCodes = { "S", "B", "F", "O", "BB", "WB", "WF" };
        public static readonly short[] StarterPts = { 40, 60, 60, 90, 90, 80, 80 };   // ChartSrc rows 1-7

        // SkiAudio.cs:563 heavy landing threshold
        public const string HeavySrc = "TouchdownVz > 7f";
    }
}
