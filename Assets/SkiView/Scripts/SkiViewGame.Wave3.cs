using SkiView.Wave3;
using UnityEngine;

namespace SkiView
{
    /// <summary>Wave 3 staged jump/trick work (raymond/wave3-jump-trick). Every behaviour is behind a w3_* switch that defaults
    /// OFF; with all switches off the game runs exactly the 10465f88 code paths (each hook is `if (W3.x) ... else &lt;live&gt;`).
    /// Switches use the pass-19 SkiViewArgs pattern (WebGL ?w3_jump_pose=1, players/editor -w3_jump_pose 1):
    ///   w3_jump_pose            K3/K4 world-space ramp pitch, K5 V 15 deg + high flight crouch, asymmetric K7-K9 absorb
    ///   w3_jump_release         pitch x vz release tiers + per-ski release schedule (JumpSkisFloat)
    ///   w3_jump_release_corners spec 8.5 m/s corner falls (needs w3_jump_release; OFF pending Blake PM-JMP-02 ruling, C-J4)
    ///   w3_jump_shock           vz-scaled touchdown bursts, sustained K8 spray, camera dip + FOV punch
    ///   w3_trick_crest_air      wake-crest window + airborne parabola for wake tricks, credit on touchdown
    ///   w3_trick_poses          TrickPoseState rig targets (wrap hand swap, toe-hold, flip tuck/spot, air crouch)
    ///   w3_trick_rules          IWWF 9.08 / 9.15-9.22 validation (same-pass reverse, round no-repeat, 6-flip cap, 9.17 confirm)
    ///   w3_trick_keys           key / swipe / pad input for the 13 IWWF 9.22 codes (needs w3_trick_rules; wake / flips want w3_trick_crest_air)
    ///   w3_all                  all of the above except w3_jump_release_corners and w3_trick_keys</summary>
    public partial class SkiViewGame : IW3PoseProbe
    {
        public struct W3Flags { public bool JumpPose, JumpRelease, JumpReleaseCorners, JumpShock, TrickCrestAir, TrickPoses, TrickRules, TrickKeys; }
        static W3Flags w3Flags; static bool w3Read;
        /// <summary>Read once per session (cheap static field afterwards).</summary>
        public static W3Flags W3 { get { if (!w3Read) { w3Flags = W3DeckGate(ReadW3()); w3Read = true; W3FoldInLog(w3Flags); } return w3Flags; } }   // fold-in: logged once

        static W3Flags ReadW3()
        {
            bool all = W3AllShipped();   // fold-in shipped config: Booster test gate decides the default (SkiViewGame.Wave3FoldIn.cs)
            bool rules = W3Sub(all, "w3_trick_rules");
            return new W3Flags
            {
                JumpPose = W3Sub(all, "w3_jump_pose"),
                JumpRelease = W3Sub(all, "w3_jump_release"),
                JumpReleaseCorners = SkiViewArgs.On("w3_jump_release_corners"),   // not in w3_all; default OFF
                JumpShock = W3Sub(all, "w3_jump_shock"),
                TrickCrestAir = W3Sub(all, "w3_trick_crest_air"),
                TrickPoses = W3Sub(all, "w3_trick_poses"),
                TrickRules = rules,
                TrickKeys = W3TrickKeys.Enabled(W3KeysShipped(), rules),   // NOT in w3_all; tests + clear=w3_trick_keys; needs w3_trick_rules
            };
        }
        public void W3RefreshSwitches() { w3Read = false; }

        public W3ProbeSample W3Sample()
        {
            return new W3ProbeSample
            {
                mode = (int)mode, jphase = (int)jphase, jT = jT, rampTau = JumpRampTau,
                jumpCrouch = jumpCrouch, jumpPitch = jumpPitch, jumpVYaw = jumpVYaw, skiPitchFly = skiPitchFly,
                touchdownVz = w3TouchdownVz, jumpResult = JumpResult, fallPresent = -1,   // FallPresentMode lands with Wave 2 (Blake 01)
                trickAirY = w3AirY, trickAirborne = w3Airborne, trickFlipPitch = w3FlipPitch,
                worldUpBlend = W3Trick.WorldUpBlend(w3FlipPitch), handFloorW = w3HandFloorW,
                elbowL = rig != null ? rig.W3ElbowL : 0f, elbowR = rig != null ? rig.W3ElbowR : 0f,
                elbowPlaneDeltaL = rig != null ? rig.W3ElbowPlaneDeltaL : 0f, elbowPlaneDeltaR = rig != null ? rig.W3ElbowPlaneDeltaR : 0f,
                toeAnchorGap = w3ToeGap, toeAnchorGap6d2n = w3ToeGap6d2n, absorb = W3Jump.Absorb(jT),
                pelvisRollDeg = skier != null ? skier.eulerAngles.z : 0f,
                trickFallThisPass = trickFallThisPass, slalomFallUi = mode == Mode.Fallen && !trickMode,
                trickPass = trickPass, trickScore = TrickScore, trickClock = TrickClock,
            };
        }

        public bool W3Drive(string command)
        {
            if (string.IsNullOrEmpty(command)) return false;
            if (command.StartsWith("jump:pop="))
            {
                if (!float.TryParse(command.Substring(9), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tau)) return false;
                jumpPopAt = tau < 0f ? 9f : tau;   // capture hook (Jump.cs:368): a press fraction &gt; 1 never fires on the ramp; 9 = no pop
                return jumpRamp != null;
            }
            if (command.StartsWith("trick:")) return W3DebugTrick(command.Substring(6));
            if (command.StartsWith("w3:"))
            {
                // probe-only override of the switches: "w3:all", "w3:none", or a csv of jump_pose,jump_release,... names
                string v = command.Substring(3); bool all = v == "all";
                w3Flags = new W3Flags
                {
                    JumpPose = all || v.Contains("jump_pose"), JumpRelease = all || v.Contains("jump_release"),
                    JumpReleaseCorners = v.Contains("jump_release_corners"), JumpShock = all || v.Contains("jump_shock"),
                    TrickCrestAir = all || v.Contains("trick_crest_air"), TrickPoses = all || v.Contains("trick_poses"), TrickRules = all || v.Contains("trick_rules"),
                };
                w3Flags.TrickKeys = W3TrickKeys.Enabled(v.Contains("trick_keys"), w3Flags.TrickRules);
                w3Read = true; return true;
            }
            if (command == "setup:jump") { if (!jumpMode) ToggleJumpMode(); autopilot = true; return jumpMode; }
            if (command == "setup:trick") { if (!trickMode) ToggleTrickMode(); autopilot = true; return trickMode; }
            return false;
        }
    }
}
