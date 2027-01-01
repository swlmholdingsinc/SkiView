#if SKIVIEW_W3_CLINICS_COACH
using System;
using System.Globalization;

namespace SkiView
{
    /// <summary>W3-13 Jump &amp; Tricks Clinic lessons: pure evaluator (no UnityEngine). Same shape as the Slalom Clinic: lesson ids in
    /// clinic_lessons_v2.json, one attempt -> hard pass/fail (EvaluateComplete equivalent), a DATA readout and feedback "when" keys.
    /// Telemetry arrives through guarded read-only hook lines (TickJump / OnJump* / TickTrick / OnTrick*); all state is value-type
    /// statics updated in place (0 B per step). Strings are built only in Readout() (results panel open).
    /// Unity glue (begin lesson, publish result, PlayerPrefs) is SkiViewClinicJT.Glue.cs.</summary>
    public static partial class SkiViewClinicJT
    {
        public const string JCounter = "jump_counter_cut", JApproach = "jump_approach", JPop = "jump_pop", JLanding = "jump_landing";
        public const string TSurface = "trick_surface", TWake = "trick_wake_pop", TReverse = "trick_reverse";
        public static readonly string[] JumpLadder = { JCounter, JApproach, JPop, JLanding };
        public static readonly string[] TrickLadder = { TSurface, TWake, TReverse };

        // ---- thresholds (live cite or [DESIGN]) ----
        public const float FarSideDeg = 12f;          // SkiViewGame.Jump.cs:76 JA_FAR_SIDE_DEG (jaWasFar)
        public const float SlingMin = 0.5f;           // [DESIGN] half charge of JA_SLING_CHARGE_S 3.2 s (Jump.cs:74) = 1.6 s far-side hold
        public const float CrossMaxDeg = 20f;         // SkiViewGame.Jump.cs:657 crossing penalty starts above 20 deg
        public const float CrossWarnDeg = 26f;        // SkiViewGame.Jump.cs:531 "LATE & HARD" = JA_FALL_CROSS_DEG - 6
        public const float ToeSpeedMin = 21.5f;       // SkiViewGame.Jump.cs:64 v2 retune: 21.5 m/s (soft cut) .. 25.1 m/s (late hard cut)
        public const float PopLo = 0.78f, PopHi = 0.96f;   // SkiViewGame.Jump.cs:638 "PERFECT POP!" band (PopEffect :554)
        public const float LandPitchLo = 4f, LandPitchHi = 14f, LandVzMax = 7f;   // W3JumpMath.cs:153-154,168 CleanRideOut tier
        public const float CrestBonusRad = 0.28f;     // SkiViewGame.Trick.cs:572 full wake bonus |theta| < 0.28 (store pop)
        public const float NearWakeRad = 0.34f;       // SkiViewGame.Trick.cs:442 NearWake
        public const float WakeAirMinM = 0.25f, FlipAirMinM = 0.50f;   // W3TrickMath.cs:44 (crest-air path)
        public const float ConfirmS = 0.45f;          // W3TrickRules.cs:41 ConfirmS (IWWF 9.16-9.17 ride-away)
        public const float ReverseLinkMaxS = 1.2f;    // [DESIGN TARGET, Karthik] NO live time window exists (Trick.cs:685 / W3TrickRules.cs:117-126)

        // TrickCode indices (SkiViewGame.Trick.cs:37): S0 B1 F2 O3 BB4 WB5 WF6 WO7 WBB8 W5B9 BFL10 FFL11 BFLB12 TO13 TWB14 TS15 TB16 TF17 TBB18 TWF19 TWO20 TWBB21
        public static bool IsSurfaceSpin(int c) => c >= 1 && c <= 4;
        public static bool IsWakeCode(int c) => (c >= 5 && c <= 12) || c == 14 || c == 19 || c == 20 || c == 21;
        public static bool IsFlipCode(int c) => c >= 10 && c <= 12;

        public static string ActiveLesson;            // set by glue (or tests); null = not tracking
        public static bool Track => ActiveLesson != null;
        public static bool Owns(string id) => id != null && (Array.IndexOf(JumpLadder, id) >= 0 || Array.IndexOf(TrickLadder, id) >= 0);
        public static bool IsJump(string id) => id != null && Array.IndexOf(JumpLadder, id) >= 0;

        public struct JumpState
        {
            public int prevPhase;                 // JPhase of the previous tick (None0 Approach1 Ramp2 Flight3 Landing4 RideOut5)
            public float maxFarDeg, sling, cutRunT, crossDeg, toeSpeed, popTau, landPitch, landVz;
            public bool wasFar, cut, eased, reachedRamp, crash, popped, popOnRamp, landed, rideOut, fell, missed, ended;
        }
        public struct TrickState
        {
            public float t, airPeak, popAbsTheta; public bool popSeen, popCrest;
            public int qualCode; public bool qualPending; public float qualT;   // a qualifying landing waiting for its 0.45 s ride-away
            public int basicCode; public float basicT; public bool basicSeen;   // last landed basic this pass (reverse lesson)
            public float bestLinkS; public int lastCode; public bool lastRotOk, lastWake, lastRev; public float lastAir, lastPopTheta;
            public bool fell, ended, passed;
        }
        public static JumpState J; public static TrickState Tr;
        public static bool ResultReady, ResultPass, ResultFell;

        public static void ResetAttempt() { J = default; J.cutRunT = float.NaN; J.popTau = -1f; Tr = default; Tr.bestLinkS = float.NaN; ResultReady = ResultPass = ResultFell = false; }

        // ================= jump =================
        /// <summary>Top of JumpStep (state after the previous step). Read-only copies. 0 B.</summary>
        public static void TickJump(int phase, float jaPhiDeg, float sling, bool wasFar, float cutRunT, bool easedOff,
                                    float crossDeg, float toeSpeed, bool popped, float popTau, float skiPitch, float vz, bool crash, bool missed)
        {
            if (!Track || J.ended) return;
            if (-jaPhiDeg > J.maxFarDeg) J.maxFarDeg = -jaPhiDeg;
            if (sling > J.sling) J.sling = sling;
            J.wasFar |= wasFar; J.eased |= easedOff; J.missed |= missed;
            if (!J.cut && !float.IsNaN(cutRunT)) { J.cut = true; J.cutRunT = cutRunT; }
            if (phase >= 2 && !J.reachedRamp) { J.reachedRamp = true; }
            if (J.reachedRamp) { J.crossDeg = crossDeg; J.toeSpeed = toeSpeed; J.crash = crash; }
            if (popped && !J.popped) { J.popped = true; J.popTau = popTau; J.popOnRamp = J.prevPhase == 2; }
            if (phase == 4 && !J.landed) { J.landed = true; J.landPitch = skiPitch; J.landVz = float.IsNaN(vz) ? 0f : vz; }
            if (phase == 5) J.rideOut = true;
            J.prevPhase = phase;
        }
        /// <summary>Touchdown fall branch (Jump.cs:742-750).</summary>
        public static void OnJumpFall(float skiPitch, float vz)
        {
            if (!Track || J.ended) return;
            J.fell = true; J.landed = true; J.landPitch = skiPitch; J.landVz = float.IsNaN(vz) ? 0f : vz; J.reachedRamp = true;
            EndJump();
        }
        /// <summary>EndJumpRun (Jump.cs:861). missed = jMissed; rideOut = JumpResult SCORED / RIDE OUT / ASSISTED.</summary>
        public static void OnJumpRunEnd(bool missed, bool rideOut)
        {
            if (!Track || J.ended) return;
            J.missed |= missed; J.rideOut |= rideOut;
            EndJump();
        }
        static void EndJump()
        {
            J.ended = true; ResultFell = J.fell; ResultPass = EvaluateJump(ActiveLesson, in J); ResultReady = true; OnResult();
        }

        public static bool EvaluateJump(string id, in JumpState s)
        {
            if (s.fell) return false;                                             // noFall hard, like SkiViewClinic.EvaluateComplete:189
            switch (id)
            {
                case JCounter: return s.wasFar && s.maxFarDeg >= FarSideDeg && s.sling >= SlingMin && s.cut && !s.eased && s.reachedRamp && !s.missed;
                case JApproach: return s.reachedRamp && !s.missed && !s.crash && s.crossDeg <= CrossMaxDeg && s.toeSpeed >= ToeSpeedMin;
                case JPop: return s.reachedRamp && s.popped && s.popOnRamp && s.popTau >= PopLo && s.popTau <= PopHi;
                case JLanding: return s.landed && s.rideOut && s.landPitch >= LandPitchLo && s.landPitch <= LandPitchHi && s.landVz <= LandVzMax;
                default: return false;
            }
        }

        // ================= trick =================
        public static void BeginTrickPass() { if (!Track || Tr.ended) return; float t = Tr.t; Tr = default; Tr.t = t; Tr.bestLinkS = float.NaN; }   // per pass: IWWF 9.19 basic-before-reverse is per pass
        /// <summary>Every TrickStep (after the air step). 0 B.</summary>
        public static void TickTrick(float dt, float airY)
        {
            if (!Track || Tr.ended) return;
            Tr.t += dt > 0f ? dt : 0f;
            if (airY > Tr.airPeak) Tr.airPeak = airY;
            if (Tr.qualPending && Tr.t - Tr.qualT >= ConfirmS) { Tr.qualPending = false; Tr.passed = true; EndTrick(); }
        }
        /// <summary>Wake pop: store LaunchWakePop (crest=false) or W3WakeLaunch (crest=true, launched inside the crest window).</summary>
        public static void OnTrickPop(float absTheta, bool crest)
        {
            if (!Track || Tr.ended) return;
            Tr.popSeen = true; Tr.popCrest = crest; Tr.popAbsTheta = absTheta < 0f ? -absTheta : absTheta; Tr.airPeak = 0f;
        }
        /// <summary>A landed attempt: store CreditTrick (store engine) or W3DeckCredit (W3 deck engine). airPeak = w3LastAirPeak when known, else NaN.</summary>
        public static void OnTrickLanded(int code, bool rev, bool wake, bool rotationOk, float airPeak)
        {
            if (!Track || Tr.ended) return;
            float air = float.IsNaN(airPeak) ? Tr.airPeak : airPeak;
            Tr.lastCode = code; Tr.lastRev = rev; Tr.lastWake = wake; Tr.lastRotOk = rotationOk; Tr.lastAir = air; Tr.lastPopTheta = Tr.popSeen ? Tr.popAbsTheta : float.NaN;
            bool q = false;
            switch (ActiveLesson)
            {
                case TSurface: q = IsSurfaceSpin(code) && !wake && rotationOk; break;
                case TWake:
                    if (IsWakeCode(code) && wake && rotationOk && Tr.popSeen)
                        q = Tr.popCrest ? air >= (IsFlipCode(code) ? FlipAirMinM : WakeAirMinM) : Tr.popAbsTheta < CrestBonusRad;
                    break;
                case TReverse:
                    if (rev && rotationOk && Tr.basicSeen && Tr.basicCode == code)
                    {
                        float link = Tr.t - Tr.basicT;
                        if (float.IsNaN(Tr.bestLinkS) || link < Tr.bestLinkS) Tr.bestLinkS = link;
                        q = link <= ReverseLinkMaxS;
                    }
                    break;
            }
            if (!rev && rotationOk) { Tr.basicSeen = true; Tr.basicCode = code; Tr.basicT = Tr.t; }
            Tr.popSeen = false;
            if (q && !Tr.qualPending) { Tr.qualPending = true; Tr.qualCode = code; Tr.qualT = Tr.t; }
        }
        /// <summary>FailTrick (any fall): zeros a pending qualifying landing (IWWF 9.17) and ends the attempt as a fall.</summary>
        public static void OnTrickFall()
        {
            if (!Track || Tr.ended) return;
            Tr.qualPending = false; Tr.fell = true; Tr.passed = false; EndTrick();
        }
        /// <summary>FinishTrickPass: the horn. A pending landing that was not fallen out of stands (9.17 hold); otherwise fail.</summary>
        public static void OnTrickPassEnd(bool fell)
        {
            if (!Track || Tr.ended) return;
            if (fell) { OnTrickFall(); return; }
            if (Tr.qualPending) { Tr.qualPending = false; Tr.passed = true; }
            EndTrick();
        }
        static void EndTrick() { Tr.ended = true; ResultFell = Tr.fell; ResultPass = Tr.passed && !Tr.fell; ResultReady = true; OnResult(); }

        static partial void OnResult();   // Glue: writes SkiViewClinic.LastFell / LastComplete / ResultsOpen, MarkComplete, audio

        // ================= readout / feedback =================
        static string F1(float v) => float.IsNaN(v) ? "—" : v.ToString("0.0", CultureInfo.InvariantCulture);
        static string F2(float v) => float.IsNaN(v) ? "—" : v.ToString("0.00", CultureInfo.InvariantCulture);
        static string F0(float v) => float.IsNaN(v) ? "—" : v.ToString("0", CultureInfo.InvariantCulture);
        static string YN(bool b) => b ? "yes" : "no";

        /// <summary>DATA panel text (results open only). Dash = not measured this attempt. Never NaN.</summary>
        public static string Readout()
        {
            var want = IsJump(ActiveLesson) ? SkiViewMicroCoach.Discipline.Jump : SkiViewMicroCoach.Discipline.Trick;
            string why = SkiViewMicroCoach.HasLine && SkiViewMicroCoach.T.disc == want ? "\nWhy: " + SkiViewMicroCoach.LastLine : "";   // same discipline only (no stale line)
            switch (ActiveLesson)
            {
                case JCounter:
                    return "Fell: " + YN(J.fell) + "\nWidest far side: " + (J.maxFarDeg > 0f ? F0(J.maxFarDeg) + "° (need ≥ 12°)" : "—")
                        + "\nSling charge: " + F0(J.sling * 100f) + "% (need ≥ 50%)\nCut: " + (J.cut ? "yes" : "no") + "\nEased off in wakes: " + YN(J.eased)
                        + "\nOn the ramp: " + YN(J.reachedRamp && !J.missed) + why;
                case JApproach:
                    return "Fell: " + YN(J.fell) + "\nOn the ramp: " + YN(J.reachedRamp && !J.missed)
                        + "\nCrossing angle: " + (J.reachedRamp ? F1(J.crossDeg) + "° (target ≤ 20°)" : "—")
                        + "\nToe speed: " + (J.reachedRamp ? F1(J.toeSpeed) + " m/s (target ≥ 21.5)" : "—") + why;
                case JPop:
                    return "Fell: " + YN(J.fell) + "\nPop: " + (J.popped ? F0(J.popTau * 100f) + "% of ramp" + (J.popOnRamp ? "" : " (lip pop in the air)") : "none")
                        + " (target 78–96%)" + why;
                case JLanding:
                    return "Fell: " + YN(J.fell) + "\nLanding pitch: " + (J.landed ? F1(J.landPitch) + "° (clean 4–14°)" : "—")
                        + "\nSink speed: " + (J.landed ? F1(J.landVz) + " m/s (≤ 7.0)" : "—") + "\nRide-out: " + YN(J.rideOut) + why;
                case TSurface:
                case TWake:
                case TReverse:
                    string s = "Fell: " + YN(Tr.fell) + "\nLast trick: " + (Tr.lastCode > 0 || Tr.lastRotOk ? CodeName(Tr.lastCode) + (Tr.lastRev ? " (reverse)" : "") : "—")
                        + "\nRotation: " + (Tr.lastCode > 0 || Tr.lastRotOk ? (Tr.lastRotOk ? "complete" : "incomplete") : "—");
                    if (ActiveLesson == TWake) s += "\nPop at |rope angle|: " + F2(Tr.lastPopTheta) + " rad (store target < 0.28)\nAir: " + F2(Tr.lastAir) + " m (crest target ≥ 0.25)";
                    if (ActiveLesson == TReverse) s += "\nBasic → reverse: " + F2(Tr.bestLinkS) + " s (target ≤ 1.2 s)";
                    return s + why;
                default:
                    return "Fell: " + YN(ResultFell) + why;
            }
        }

        static readonly string[] Names = { "SIDE SLIDE", "SURFACE 180", "FRONT 180", "SURFACE 360", "BACK 360", "WAKE 180", "WAKE FRONT 180", "WAKE 360",
            "WAKE BACK 360", "WAKE 540", "WAKE BACKFLIP", "WAKE FRONTFLIP", "WAKE BACKFLIP 180", "TOE 360", "TOE WAKE BACK", "TOE SLIDE", "TOE BACK 180",
            "TOE FRONT 180", "TOE BACK 360", "TOE WAKE FRONT", "TOE WAKE 360", "TOE WAKE BACK 360" };   // SkiViewGame.Trick.cs:106-131
        public static string CodeName(int c) => c >= 0 && c < Names.Length ? Names[c] : "—";

        /// <summary>Feedback "when" keys for W3-13 lessons (fell / complete only, so no soft key is invented).</summary>
        public static bool TryMatch(string when, out bool match)
        {
            match = false;
            if (when == null || !when.StartsWith("jt_", StringComparison.Ordinal)) return false;
            switch (when)
            {
                case "jt_complete==true": match = ResultReady && ResultPass; return true;
                case "jt_complete==false": match = ResultReady && !ResultPass && !ResultFell; return true;
                case "jt_fell==true": match = ResultReady && ResultFell; return true;
                default: return true;   // unknown jt_ key: consumed, never matches (no invented feedback)
            }
        }
    }
}
#endif
