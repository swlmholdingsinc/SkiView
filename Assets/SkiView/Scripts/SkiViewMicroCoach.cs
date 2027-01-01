#if SKIVIEW_W3_CLINICS_COACH
using System;
using System.Globalization;

namespace SkiView
{
    /// <summary>W3-11 "Why You Fell" micro-coach (Ray Mercer, Dec 11 2026). OFF unless SKIVIEW_W3_CLINICS_COACH is defined.
    /// Read-only: every input is a copy of existing sim / jump / trick state passed in by a guarded hook line. Nothing here writes
    /// to SkierSim, SkiViewGame or SkiViewEvents. Hot path (SampleSlalom, Note*) is value-type only (0 B). The one-line string is
    /// built once, in Resolve*, when a fall (or a jump miss / balk) actually happens.
    /// Live sources (live r12 tree, md5s in DIEGO-APPLY.md): fall strings SkierSim.cs:435,454,515-517,530,550-551,556,563,586;
    /// SkiViewGame.cs:549 ("Ran out of course"); SkiViewGame.Jump.cs:529 (jCrash), :546-556 (PopEffect), :657 (crossing penalty),
    /// :741-743 (OUT THE FRONT / FELL BACK), :534/:536 (MissRamp); W3JumpMath.cs:152-175 (release tiers);
    /// SkiViewGame.Wave3DeckEngine.cs:187,205 and SkiViewGame.Wave3Trick.cs:145 (trick FailTrick); W3TrickMath.cs:234 (45 deg yaw fall).</summary>
    public static class SkiViewMicroCoach
    {
        public enum Discipline : byte { None = 0, Slalom = 1, Jump = 2, Trick = 3 }
        public enum Code : byte
        {
            None = 0,
            // slalom (priority = the one sim.Fall() message; inside a message the sub-rules below are evaluated top-down)
            GateLate, GateEarly, GateMiss, HitBuoy, NarrowLate, NarrowEarly, SlackLate, SlackEarly,
            EdgeGate, EdgeLate, EdgeOverPull, EdgeOverTurn, SnapSlack, TightLine, ExitGate, OutOfCourse, SlalomGeneric,
            // jump
            JumpCrashSteep, JumpCrashHeels, JumpNoseHeavyImpact, JumpNoPop, JumpLatePop, JumpSteepCross, JumpTrimDown, JumpNoseGeneric,
            JumpTailHeavyImpact, JumpEarlyPop, JumpTrimUp, JumpTailGeneric, JumpMissRamp, JumpBalkNoWidth, JumpBalkNoCut, JumpBalk,
            // trick
            TrickRollSpin, TrickUnderRot, TrickOverRot, TrickFellAfter, TrickGeneric
        }

        // ---- live constants mirrored read-only (cite) ----
        public const float GateBallM = 1.25f;          // SkierSim.cs:592 GATE_BALL
        public const float JumpPerfectPitch = 8.2f;    // SkiViewGame.Jump.cs:554 PopEffect perfect-band pitch
        public const float JumpCrossPenFrom = 20f, JumpCrossPenK = 0.65f;   // SkiViewGame.Jump.cs:657
        public const float JumpCrashCrossDeg = 32f;    // SkiViewGame.Jump.cs:79 JA_FALL_CROSS_DEG
        public const float JumpCrashLoad = -0.25f;     // SkiViewGame.Jump.cs:529
        public const float JumpCornerVz = 8.5f;        // W3JumpMath.cs:155 CornerVz (only reachable with w3_jump_release_corners)
        public const float JumpPitchOtf = 2f, JumpPitchBack = 16.5f;   // SkiViewGame.Jump.cs:741 / W3JumpMath.cs:152
        public const float TrickRollFallDeg = 55f;     // SkiViewGame.Wave3DeckEngine.cs:187, SkiViewGame.Wave3Trick.cs:142
        public const float TrickYawFallDeg = 45f;      // W3TrickMath.cs:234 YawFallErrDeg
        public const float TrickConfirmS = 0.45f;      // W3TrickRules.cs:41 ConfirmS
        public const float SlalomVOutDeadMs = 0.05f;   // [DESIGN] dead band (m/s) for the late / early split at a ball line

        /// <summary>Everything the resolver needs, captured in place (no allocation).</summary>
        public struct Telemetry
        {
            public Discipline disc;
            // slalom (SampleSlalom)
            public int preGateSide;      // sign of x on the run-in while wide (|x| > 3 m, z > 0): the setup side for the gate turn-in
            public int steps;
            // jump (NoteJumpRampEntry / NoteJumpTouchdown / NoteJumpMiss)
            public bool rampSeen, crash, eased, popped, missBalk, missWasFar, missCutOn, missSeen;
            public float crossDeg, load, popTau, pitch, vz, trim;
            // trick (NoteTrickFail)
            public bool trickSeen, trickAfterFinish;
            public float trickRollDeg, trickYawErrSigned;
        }

        public static Telemetry T;
        public static Code LastCode = Code.None;
        public static int LastBall;          // 1..6 when the line names a ball, else 0
        public static string LastLine = "";  // never null; "" until a fall resolves
        public static bool HasLine => LastLine.Length > 0;

        /// <summary>New run (slalom BeginPass / jump StartApproach / trick StartTrickPassAtEntry). Clears everything: no stale line.</summary>
        public static void BeginRun(Discipline d)
        {
            T = default; T.disc = d; LastCode = Code.None; LastBall = 0; LastLine = "";
        }

        // ================= slalom =================
        /// <summary>Per fixed step, after sim.CheckCourse (read-only). 0 B.</summary>
        public static void SampleSlalom(SkierSim sim)
        {
            if (sim == null) return;
            T.steps++;
            if (!sim.gatesCleared && !sim.entryMissed && sim.z > 0f && sim.z < 1e3f && Math.Abs(sim.x) > 3f)
                T.preGateSide = sim.x > 0f ? 1 : -1;
        }

        static int Sgn(float v) => v > 0f ? 1 : (v < 0f ? -1 : 0);
        static bool Starts(string s, string p) => s.StartsWith(p, StringComparison.Ordinal);
        static string F1(float v) => (float.IsNaN(v) || float.IsInfinity(v) ? 0f : v).ToString("0.0", CultureInfo.InvariantCulture);
        static string F0(float v) => (float.IsNaN(v) || float.IsInfinity(v) ? 0f : v).ToString("0", CultureInfo.InvariantCulture);
        static string Pct(float tau) => (float.IsNaN(tau) ? 0f : tau * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
        static string Ball(int n) => "Ball " + n.ToString(CultureInfo.InvariantCulture);

        /// <summary>Resolve the slalom fall line from sim.message (set once by SkierSim.Fall) + sim state at the fall step.</summary>
        public static string ResolveSlalom(SkierSim sim)
        {
            if (sim == null) return Set(Code.SlalomGeneric, 0, "Fall. Reset: stacked stance, handle low, eyes up.");
            string m = sim.message ?? "";
            int nb = sim.nextBuoy < 0 ? 0 : (sim.nextBuoy > 6 ? 6 : sim.nextBuoy);
            if (Starts(m, "Missed entry gate"))
            {
                float ex = float.IsNaN(sim.entryX) ? 0f : sim.entryX;
                int gs = Sgn(ex); string side = ex >= 0f ? "right" : "left";
                float by = Math.Max(0f, Math.Abs(ex) - GateBallM);
                if (T.preGateSide != 0 && gs == T.preGateSide)
                    return Set(Code.GateLate, 0, "Late turn-in — missed the gate on your setup side by " + F1(by) + " m. Turn in earlier off the glide.");
                if (T.preGateSide != 0 && gs == -T.preGateSide)
                    return Set(Code.GateEarly, 0, "Turned in too early — crossed the gate line " + F1(by) + " m wide " + side + ". Coast longer, then cut.");
                return Set(Code.GateMiss, 0, "Missed the entry gate " + side + " by " + F1(by) + " m. Cross the gate line inside the gate ball.");
            }
            if (Starts(m, "Hit buoy "))
            {
                int n = Math.Max(1, Math.Min(6, nb + 1));
                return Set(Code.HitBuoy, n, "Inside " + Ball(n) + " — you hit the buoy. Get wide earlier and round it on the outside.");
            }
            if (Starts(m, "Missed buoy "))
            {
                int n = Math.Max(1, Math.Min(6, nb + 1)); int side = SkierSim.BuoyX(n - 1) > 0f ? 1 : -1;
                float vOut = sim.LateralVel * side, deficit = Math.Max(0f, sim.BuoyClearNeed() - sim.lastBallX);
                if (vOut > SlalomVOutDeadMs)
                    return Set(Code.NarrowLate, n, "Late at " + Ball(n) + " — still swinging out, " + F1(deficit) + " m short of the ball line. Change edges earlier off the last ball.");
                return Set(Code.NarrowEarly, n, "Turned early at " + Ball(n) + " — you dove in " + F1(deficit) + " m short of the ball line. Hold your outbound edge longer.");
            }
            if (Starts(m, "Caught an edge (slack line)"))
            {
                int n = Math.Max(1, Math.Min(6, nb)); int side = SkierSim.BuoyX(n - 1) > 0f ? 1 : -1;
                if (sim.LateralVel * side > 0f)
                    return Set(Code.SlackLate, n, "Late turn — slack line out of " + Ball(n) + ". Start your edge change earlier.");
                return Set(Code.SlackEarly, n, "Early turn — slack line out of " + Ball(n) + ". Let the ski finish the turn before you load the line.");
            }
            if (m == "Caught an edge")
            {
                if (!sim.gatesCleared)
                    return Set(Code.EdgeGate, 0, "Caught an edge on the gate turn-in — too much lean at full width. Glide tall, then turn in smoothly.");
                int xs = Sgn(sim.x); int nextSide = nb < 6 ? (SkierSim.BuoyX(nb) > 0f ? 1 : -1) : 0;
                bool leanOut = Sgn(sim.lean) != 0 && Sgn(sim.lean) == Sgn(sim.theta);   // SkierSim.cs:398 goingOut
                if (xs != 0 && xs == nextSide)
                {
                    int n = nb + 1;
                    if (leanOut) return Set(Code.EdgeLate, n, "Late turn — pulled flat into " + Ball(n) + ". Start your edge change earlier.");
                    return Set(Code.EdgeOverPull, n, "Over-pulled into " + Ball(n) + " — hard edge at full width. Ease the load and let the ski turn.");
                }
                int pn = Math.Max(1, nb);
                return Set(Code.EdgeOverTurn, pn, "Over-turned " + Ball(pn) + " — too much lean at full width. Finish the turn with the ski, not the arms.");
            }
            if (Starts(m, "Slack line · knocked off"))
            {
                if (nb >= 1) return Set(Code.SnapSlack, nb, "Slack line out of " + Ball(nb) + " — the rope snapped tight. Keep the handle in and stay connected through the finish.");
                return Set(Code.SnapSlack, 0, "Slack line on the gate turn-in — the rope snapped tight. Stay connected to the boat through the cut.");
            }
            if (Starts(m, "Slack line · scoring ends at ball"))
            {
                int n = Math.Max(1, nb);
                return Set(Code.TightLine, n, "Slack line crossing the wakes after " + Ball(n) + ". Keep the line tight under the boat's pull through the finish.");
            }
            if (Starts(m, "Missed exit gate"))
                return Set(Code.ExitGate, 0, "Missed the exit gate " + (float.IsNaN(sim.exitX) || sim.exitX >= 0f ? "right" : "left") + " — after Ball 6 steer back to the centre line.");
            if (Starts(m, "Ran out of course"))
                return Set(Code.OutOfCourse, 0, "Ran out of course before the exit gate. Keep tempo with the boat through every ball.");
            int g = Math.Max(1, Math.Min(6, nb + 1));
            return Set(Code.SlalomGeneric, g, "Fall at " + Ball(g) + ". Reset: stacked stance, handle low, eyes up.");
        }

        // ================= jump =================
        /// <summary>Hook: player approach, after the ramp-contact crash test (SkiViewGame.Jump.cs:529). 0 B.</summary>
        public static void NoteJumpRampEntry(float crossDeg, float load, bool easedOff, bool crash)
        {
            T.rampSeen = true; T.crossDeg = Num(crossDeg); T.load = Num(load); T.eased = easedOff; T.crash = crash;
        }
        /// <summary>Hook: touchdown (SkiViewGame.Jump.cs:741), every landing. popped / popTau = live popped / JumpPopT (lip pop = 0.89).</summary>
        public static void NoteJumpTouchdown(float skiPitch, float vz, float airTrimDeg, bool popped, float popTau, float crossDeg, bool crash)
        {
            T.pitch = Num(skiPitch); T.vz = Num(vz); T.trim = Num(airTrimDeg); T.popped = popped && !float.IsNaN(popTau); T.popTau = float.IsNaN(popTau) ? -1f : popTau;   // NaN = no pop
            if (!T.rampSeen) { T.crossDeg = Num(crossDeg); T.crash = crash; }   // scripted approach has no ramp-entry hook
        }
        /// <summary>Hook: MissRamp (SkiViewGame.Jump.cs:540), before it writes. balk = "NO CUT · BALKED THE RAMP".</summary>
        public static void NoteJumpMiss(bool balk, bool wasFar, bool cutOn)
        {
            T.missSeen = true; T.missBalk = balk; T.missWasFar = wasFar; T.missCutOn = cutOn;
        }
        static float Num(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : v;

        /// <summary>Mirror of PopEffect's pitch output (SkiViewGame.Jump.cs:546-556). tau &lt; 0 = no pop.</summary>
        public static float PopPitch(bool popped, float tau)
        {
            if (!popped || tau < 0f) return 6.5f;
            if (tau > 1f) return -1f;
            if (tau < 0.6f) return 7.5f + (0.78f - tau) * 42f;
            if (tau < 0.78f) return 7.5f + (0.78f - tau) * 24f;
            if (tau <= 0.96f) return JumpPerfectPitch;
            return 7.5f - (tau - 0.96f) * 120f;
        }

        /// <summary>Resolve a jump touchdown fall. why = the live string ("OUT THE FRONT" / "FELL BACK").</summary>
        public static string ResolveJumpFall(string why)
        {
            bool otf = why == "OUT THE FRONT" || (why != "FELL BACK" && T.pitch < JumpPitchOtf);
            float popPitch = PopPitch(T.popped, T.popTau);
            float crossPen = Math.Max(0f, T.crossDeg - JumpCrossPenFrom) * JumpCrossPenK;
            if (otf)
            {
                if (T.crash && T.crossDeg > JumpCrashCrossDeg)
                    return Set(Code.JumpCrashSteep, 0, "Too steep into the ramp — " + F0(T.crossDeg) + "° crossing. Cut earlier and build the edge; arrive under 26°.");
                if (T.crash)
                    return Set(Code.JumpCrashHeels, 0, "On your heels at the ramp — skis edged away at the toe. Keep the edge toward the ramp all the way onto it.");
                if (T.vz > JumpCornerVz && T.pitch >= JumpPitchOtf)
                    return Set(Code.JumpNoseHeavyImpact, 0, "Nose-heavy landing at " + F1(T.vz) + " m/s sink. Spot the water and keep the tips up into the landing.");
                float dPop = Math.Max(0f, JumpPerfectPitch - popPitch), dTrim = Math.Max(0f, -T.trim);
                if (dPop > 0f && dPop >= crossPen && dPop >= dTrim)
                {
                    if (!T.popped) return Set(Code.JumpNoPop, 0, "No pop off the lip — the nose dropped and you went out the front. Pop as the lip arrives.");
                    return Set(Code.JumpLatePop, 0, "Late pop at " + Pct(T.popTau) + " of the ramp — nose-heavy, out the front. Pop between 78% and 96%.");
                }
                if (crossPen > 0f && crossPen >= dTrim)
                    return Set(Code.JumpSteepCross, 0, "Steep crossing (" + F0(T.crossDeg) + "°) pitched you forward. Cut earlier for a flatter line into the ramp.");
                if (dTrim > 0f)
                    return Set(Code.JumpTrimDown, 0, "Nose-heavy landing — too much down-trim in the air. Ease off before touchdown.");
                return Set(Code.JumpNoseGeneric, 0, "Nose-heavy landing — out the front. Keep the tips up and hips over the skis.");
            }
            if (T.vz > JumpCornerVz && T.pitch <= JumpPitchBack)
                return Set(Code.JumpTailHeavyImpact, 0, "Tail-heavy landing at " + F1(T.vz) + " m/s sink. Bring the tips down and absorb with your knees.");
            float ePop = Math.Max(0f, popPitch - JumpPerfectPitch), eTrim = Math.Max(0f, T.trim);
            if (ePop > 0f && ePop >= eTrim)
                return Set(Code.JumpEarlyPop, 0, "Early pop at " + Pct(T.popTau) + " of the ramp — tail-heavy, fell back. Wait for the last fifth of the ramp.");
            if (eTrim > 0f)
                return Set(Code.JumpTrimUp, 0, "Tail-heavy landing — too much up-trim in the air. Bring the tips down before touchdown.");
            return Set(Code.JumpTailGeneric, 0, "Tail-heavy landing — fell back. Stay forward over the skis as you land.");
        }

        /// <summary>Resolve the non-fall jump run end (MissRamp). Returns "" if no miss was noted.</summary>
        public static string ResolveJumpMiss()
        {
            if (!T.missSeen) return "";
            if (!T.missBalk) return Set(Code.JumpMissRamp, 0, "Missed the ramp — your line crossed the toe off the ramp. Aim the cut at the ramp toe.");
            if (!T.missWasFar) return Set(Code.JumpBalkNoWidth, 0, "Balked — you never got wide on the far side. Pull out past the wake, then counter-cut.");
            if (!T.missCutOn) return Set(Code.JumpBalkNoCut, 0, "Balked — no cut toward the ramp. Edge hard to the ramp once you're wide.");
            return Set(Code.JumpBalk, 0, "Balked the ramp. Commit to the cut and hold the edge through both wakes.");
        }

        // ================= trick =================
        /// <summary>Hook: FailTrick(reason) on the W3 deck engine (SkiViewGame.Wave3DeckEngine.cs:59). yawErrSigned = DeltaAngle(target facing,
        /// yaw) x spin direction: + = past the target (over-rotated), - = short (under-rotated). 0 B.</summary>
        public static void NoteTrickFail(bool afterFinish, float rollDeg, float yawErrSigned)
        {
            T.trickSeen = true; T.trickAfterFinish = afterFinish; T.trickRollDeg = Num(rollDeg); T.trickYawErrSigned = Num(yawErrSigned);
        }

        public static string ResolveTrickFall()
        {
            if (T.trickAfterFinish)
                return Set(Code.TrickFellAfter, 0, "Fell after the landing — ride away centred over the ski for half a second before the next trick.");
            float roll = Math.Abs(T.trickRollDeg), yaw = T.trickYawErrSigned;
            if (roll > TrickRollFallDeg)
                return Set(Code.TrickRollSpin, 0, "Caught an edge mid-spin — " + F0(roll) + "° of roll. Flatten the ski before you start the spin.");
            if (yaw < -TrickYawFallDeg)
                return Set(Code.TrickUnderRot, 0, "Under-rotated — landed " + F0(-yaw) + "° short. Pop off the wake crest so the spin finishes in the air.");
            if (yaw > TrickYawFallDeg)
                return Set(Code.TrickOverRot, 0, "Over-rotated — landed " + F0(yaw) + "° past. Spot the boat and stop the spin with the handle.");
            return Set(Code.TrickGeneric, 0, "Fell on the trick. Stay centred over the ski, handle close to the hip.");
        }

        static string Set(Code c, int ball, string line)
        {
            LastCode = c; LastBall = ball; LastLine = string.IsNullOrEmpty(line) ? "Fall." : line;
            return LastLine;
        }
    }
}
#endif
