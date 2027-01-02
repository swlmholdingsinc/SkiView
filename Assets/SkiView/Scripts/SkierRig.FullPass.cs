using UnityEngine;

namespace SkiView
{
    /// <summary>FULLPASS-R12 (Ray Mercer FULL-PASS-TARGETS v1.1, md ef486ed9 / csv 6fc5918e, delta c2b290f3; sec 4 gaps 1-9). DRAFT v1.1, Diego (Rig &amp; Animation), Dec 10 2026.
    /// v1.1: sex-keyed bands (FpSex M/F, detected from SkiViewGame.Athletes[AthleteIdx].female), gate pull 35-40 / crossing 5-12, men's recovery +0.6 lean ~20 / knee 120-140, head pull cap loosened to 0-12 (F 10).
    /// POSE / RENDER ONLY. SkierSim, path, timing, physics, scoring and SimTrace are never read or written here; the only inputs are rig fields the
    /// game already feeds the rig (latS = |sim lateral| / BUOY_OFFSET, ballTau / pfT211 real-time ball clock, buoy, toBoat) and the rig's own bones.
    /// One flag, fullPassR12, default OFF, layered on A2B3: every hook in SkierRig.cs is "fullPassR12 &amp;&amp; a2b3R12 ? new : existing".
    /// The flag is settable only in Development builds / Editor ("-fullpass 1" or env SKIVIEW_FULLPASS=1); a Release player has no setter.
    /// Tuning (dev only): env SKIVIEW_FULLPASS_TUNE="key=value;key=value" (keys listed in FullPassBoot).
    /// Every correction is an integrator or a smoothed state with a per-second rate limit, held on dt&lt;=0 re-evaluations and reset on snap, so nothing pops.
    ///  G  gate: sim centre crossing estimated from latS (|lateral| minimum while the lateral rate flips sign), fallback B1 + gateC.
    ///     pull lean band 38-48 at centre -1.05..-0.75; upright &lt;=10, knee 132-155, chest square to the boat (+-12), handle drop at the crossing.
    ///  L  lateral body-lean loop (shoulder-mid vs foot-mid, the PoseLogR12 lat_body_lean formula): pelvis lateral shift + hips tilt about the travel axis.
    ///  K  front-knee loop (pelvis along legUp): ball 145-158, recovery +0.5 122-145, gate 132-155.
    ///  H  even-buoy hip fold at the ball (spine closes Neck-frontUpperLeg-frontLowerLeg toward 145).
    ///  A  even-buoy A2 lift moved later / lower at the ball (FullPassApexWant), plus an even-ball lean cap 63.
    ///  R  re-grab: release held, back on the bar by +0.44 (graded re-grab ~+0.40).
    ///  D  handle drop (holding hands down): odd ball, gate and exit crossing.
    ///  E  head: tilt 0.60 x body lean at ball/peak, &lt;=8 in pulls, face along travel (hips velocity), a little toward the boat in pulls.</summary>
    public partial class SkierRig
    {
        public static bool fullPassR12 = true;   // rel16 (Karthik, Dec 11 2026): DEFAULT ON. Kill switch in every build: -fullpass 0 or SKIVIEW_FULLPASS=0. Requires a2b3R12 at every use site.

        // ---- tunables (SKIVIEW_FULLPASS_TUNE keys in brackets) ----
        static float fpGateC = -1.00f;                                  // [gateC] fallback centre crossing rel B1 (s), dev4 sim: -0.92 (38) / -1.00 (41)
        static float fpGatePullLo = 35f, fpGatePullHi = 40f;            // [gatePullLo/Hi] all skiers, v1.1 (Ray 35-40)
        static float fpGatePullA = -1.20f, fpGatePullB = -0.72f, fpGatePullF = 0.15f;   // [gatePullA/B/F] window rel centre
        static float fpGateXLo = 5f, fpGateXHi = 12f, fpGateXHalf = 0.45f, fpGateXF = 0.10f;   // [gateXLo/gateXHi/gateXHalf/gateXF] crossing 5-12 (Ray 5-15, csv <=12)
        static float fpGateKneeLo = 152f, fpGateKneeHi = 162f;   // dev16: the reach clamp lowers the pelvis, aim higher so G04 holds          // [gateKneeLo/Hi]
        static float fpChestBand = 12f, fpChestRate = 120f, fpChestMax = 45f;          // [chestBand/chestRate/chestMax]
        static float fpBallKneeLo = 145f, fpBallKneeHi = 158f;          // [ballKneeLo/Hi]
                static float fpEvenHipTgt = 145f, fpHipMax = 0f, fpHipRate = 140f;            // [evenHipTgt/hipMax/hipRate]
        static float fpEvenApexT = 0.22f, fpEvenPre = 0.18f, fpEvenHold = 0.05f, fpEvenMix = 0.75f, fpOddMix = 0f;   // [evenApexT/evenPre/evenHold/evenMix/oddMix]
                        static float fpRgStart = 0.18f, fpRgDone = 0.44f;               // [rgStart/rgDone]
        static float fpDropOddBall = 0.10f, fpDropGate = 0.09f, fpDropExit = 0.06f, fpDropRate = 0.5f;   // [dropOdd/dropGate/dropExit/dropRate]
        static float fpLeanKi = 7f, fpLeanRate = 200f, fpLeanDecay = 60f, fpLeanMax = 45f, fpPelvisH = 0.85f, fpPelvisMax = 0.18f, fpHipsShare = 1f;   // [leanKi/leanRate/leanDecay/leanMax/pelvisH/pelvisMax/hipsShare]
        static float fpKneeKi = 0.004f, fpKneeRate = 0.90f, fpKneeMax = 0.45f;         // [kneeKi (m per deg per s)/kneeRate (m/s)/kneeMax (m)]
        // dev12 (Dec 11): gate clock from raw ballTau (pfT211 is held pre-B1 by the 210m4 monotonic clamp, dev4 tc froze at -0.73 so the gate band ran the whole approach),
        // gate pull side latched opposite the turn-in lean, reach band, gate-crossing knee half-width, optional left upper-arm twist clamp (180 = off).
        static float fpGateClk = 1f, fpGateSide = 2f, fpGateKneeHalf = 0.35f, fpReachLo = 0f, fpReachHi = 90f, fpReachA = -0.40f, fpReachB = -0.22f, fpReachF = 0.08f, fpArmTwist = 180f;   // [gateClk/gateSide/gateKneeHalf/reachLo/reachHi/reachA/reachB/reachF/armTwist]
        // dev13 STACK (Ray/Justin dev12 review): ankles -> hips -> shoulders in one line. The pelvis is placed on the torso line through the stance mid
        // (same leg length, so the knees are unchanged by it), the knee loop raises the pelvis along that line, and the old lateral pelvis shift fades out.
        static float fpStack = 0.6f, fpStackMaxM = 0.40f, fpKneeBaseLo = 135f, fpKneeBaseHi = 158f, fpKneeBaseW = 1f;   // [kneeBaseLo/kneeBaseHi/kneeBaseW] dev13 pass-wide front-knee floor (athletic stance, no squat)   // [stack (0..1)/stackMax (m, max pelvis move from the base)]
        // dev14 (Ray G02 hard rule + wake stack): per-rope gate clock latched at the pre-gate lateral peak (sim lateral peak -> centre = 1.86 s at 38 / 1.88 s at 41,
        // all M/F dev13 runs), real-time advance from there; explicit gate-lean release before the crossing; full stack (pelvis on the torso line) inside the gate window;
        // wake hip-open cap (hip included >= wakeHipMin while |lateral| is inside the wakes); no knee floor in the recovery window.
        static float fpGatePeakT = 1.87f, fpGateRelA = -0.70f, fpGateRelB = -0.50f, fpGateRelRate = 220f, fpGateStack = 0.6f;   // [gatePeakT/gateRelA/gateRelB/gateRelRate/gateStack]
        static float fpWakeLatIn = 2.2f, fpWakeLatOut = 3.6f, fpWakeHipMin = 165f, fpWakeHipMax = 35f, fpWakeHipRate = 240f, fpRecNoFloorA = 0.18f, fpRecNoFloorB = 1.30f;   // [wakeLatIn/wakeLatOut/wakeHipMin/wakeHipMax/wakeHipRate/recNoFloorA/recNoFloorB]
        // dev15 (Ray/Justin dev14 review): wake-absorb cut in the wake window, pelvis fore/aft toward the front foot when the front knee is under its band
        // (rear leg already long), asymmetric lean gain (overshoot side faster) + no integration when the lean side is ambiguous (|lean| < 5, recovery windup to -45),
        // ball band from ball -0.25 s, exit crossing band on the lateral wake window after B6, fast knee-offset decay between the ball window and the recovery band.
        static float fpWakeAbsCut = 1f, fpKneeFwdKi = 0.020f, fpKneeFwdMax = 0.30f, fpLeanKiOver = 30f, fpLeanSideMin = 5f, fpBallA = -0.25f, fpKneeRecDecay = 1.5f, fpKneeRecA = 0.18f, fpKneeRecB = 0.44f;   // [wakeAbsCut/kneeFwdKi/kneeFwdMax/leanKiOver/leanSideMin/ballA/kneeRecDecay/kneeRecA/kneeRecB]
        // dev16 (Ray HOLD: Ball 1 feet out of the bindings): hard leg-reach clamp right before the leg IK. Both hip joints are kept within reachK x (thigh + shin)
        // of their ankle targets by translating the hips toward the boots, so the pelvis rise / rear shift can never exceed what the legs can reach.
        static float fpReachK = 0.98f;   // [reachK] (0 = off)
        static float fpHeadK = 0.40f, fpHeadRate = 10f, fpHeadMaxDelta = 30f, fpHeadPullBoat = 0.15f, fpHeadOn = 1f;   // [headK/headRate/headMaxDelta/headPullBoat/headOn]


        /// <summary>Per-sex target scale (v1.1, Ray delta c2b290f3). Defaults M = men's bands, F = women's bands (32/35 off reads, also applied at 38/41).
        /// Tune: "M.key=v" / "F.key=v" per sex, plain "key=v" both. Band tuples are [lo,hi] of the PoseLogR12 lateral lean / knee / head tilt.</summary>
        sealed class FpSex
        {
            public float ballLeanLo, ballLeanHi; public bool ballEvenOnly;     // lean at the ball (ball -0.06..+0.04); M: even buoys only cap 63, F: every buoy 50-56
            public float peakLeanLo, peakLeanHi;                               // near the peak (ball +0.08..+0.28); hi>=90 = off
            public float headBallLo, headBallHi, headPullMax;                  // head tilt at ball/peak band, head cap in pulls
            public float rec05Lo, rec05Hi, recKneeLo, recKneeHi;              // recovery +0.6 lean / front knee
            public float recPullLo, recPullHi, rec11Hi;                        // +0.8 pull lean band, +1.1 cap
            public float exitPullLo, exitPullHi, exitXLo, exitXHi;            // exit pull (B6 +1..+1.6) and crossing (B6 +2.15)
        }
        static readonly FpSex fpM = new FpSex { ballLeanLo = 46f, ballLeanHi = 59f, ballEvenOnly = false, peakLeanLo = 60f, peakLeanHi = 70f, headBallLo = 25f, headBallHi = 45f, headPullMax = 12f,
            rec05Lo = 15f, rec05Hi = 25f, recKneeLo = 128f, recKneeHi = 145f, recPullLo = 20f, recPullHi = 27f, rec11Hi = 16f, exitPullLo = 26f, exitPullHi = 36f, exitXLo = 0f, exitXHi = 12f };
        static readonly FpSex fpF = new FpSex { ballLeanLo = 48f, ballLeanHi = 52f, ballEvenOnly = false, peakLeanLo = 51f, peakLeanHi = 55f, headBallLo = 20f, headBallHi = 35f, headPullMax = 10f,
            rec05Lo = 10f, rec05Hi = 20f, recKneeLo = 122f, recKneeHi = 138f, recPullLo = 14f, recPullHi = 22f, rec11Hi = 14f, exitPullLo = 10f, exitPullHi = 20f, exitXLo = 3f, exitXHi = 8f };
        static int fpSexOverride = -1;                                         // [sex=0/1] dev override: 0 force M, 1 force F, -1 auto
        bool fpFemale; int fpSexIdx = -99; SkiViewGame fpGame;
        FpSex S => fpFemale ? fpF : fpM;
        public bool FullPassFemale => fpFemale;
        /// <summary>M/F from the game's own athlete table (SkiViewGame.Athletes[AthleteIdx].female, SkiViewGame.Athletes.cs:7-20; same value that picks the V5_F/V5_M body in SetAthlete).
        /// The rig has no athlete field, so it finds the game once (throttled retry) and re-reads only when AthleteIdx changes. Read-only; no SkiViewGame edit.</summary>
        void FullPassSex()
        {
            if (fpSexOverride >= 0) { fpFemale = fpSexOverride == 1; return; }
            if (fpGame == null) { if ((Time.frameCount & 31) != 0) return; fpGame = Object.FindFirstObjectByType<SkiViewGame>(); if (fpGame == null) return; }
            int i = fpGame.AthleteIdx; if (i == fpSexIdx) return;
            fpSexIdx = i; var A = SkiViewGame.Athletes; fpFemale = i >= 0 && i < A.Length && A[i].female;
        }

        // ---- state ----
        float fpLatPrev = float.NaN, fpLatV, fpLatVPrev, fpSinceC = 99f, fpTRelC = float.NaN, fpSincePeak = 99f, fpWakeW, fpHipOpen, fpGateRelW, fpKneeFwd, fpKneeRecW, fpReachShift;
        public float FullPassReachShift => fpReachShift;   // dev16 telemetry (m the reach clamp moved the hips this frame)
        public float FullPassAbsScale => 1f - Mathf.Clamp01(fpWakeAbsCut) * Mathf.Clamp01(fpWakeW);   // dev15: wake-absorb crouch scale (fullpass only)
        float fpLeanOff, fpKneeOff, fpChestYaw, fpHipFold, fpDrop, fpHeadW, fpRelPeak; int fpRelBuoy = -1;
        float fpLeanMeas = float.NaN, fpKneeMeas = float.NaN; Vector3 fpHipsPrev, fpTravel; bool fpHipsInit; Quaternion fpHeadQ = Quaternion.identity; bool fpHeadInit;
        // per-frame targets from FullPassClock
        float fpLeanLo, fpLeanHi, fpLeanW, fpLeanSide, fpKneeLo, fpKneeHi, fpKneeW, fpGateXW, fpGatePullW, fpBallW, fpPullW, fpHipW, fpDropWant;
        public float FullPassTRelCentre => fpTRelC;   // telemetry (dev log)
        public float FullPassLeanOff => fpLeanOff;
        float fpGateKneeW, fpTwistL; int fpCutSide; bool fpCutLatched;
        public float FullPassLeanW => fpLeanW; public float FullPassLeanLo => fpLeanLo; public float FullPassLeanHi => fpLeanHi; public float FullPassLeanSide => fpLeanSide;
        public float FullPassKneeOff => fpKneeOff; public float FullPassBallTau => ballTau; public float FullPassTwistL => fpTwistL;   // dev12 telemetry (PoseLogR12 v5 columns)

        static bool FpTuneSex(string key, float v, FpSex only)
        {
            FpSex[] t = only != null ? new[] { only } : new[] { fpM, fpF };
            foreach (var x in t)
                switch (key)
                {
                    case "ballLeanLo": x.ballLeanLo = v; break; case "ballLeanHi": x.ballLeanHi = v; break; case "ballEvenOnly": x.ballEvenOnly = v != 0f; break;
                    case "peakLeanLo": x.peakLeanLo = v; break; case "peakLeanHi": x.peakLeanHi = v; break;
                    case "headBallLo": x.headBallLo = v; break; case "headBallHi": x.headBallHi = v; break; case "headPullMax": x.headPullMax = v; break;
                    case "rec05Lo": x.rec05Lo = v; break; case "rec05Hi": x.rec05Hi = v; break; case "recKneeLo": x.recKneeLo = v; break; case "recKneeHi": x.recKneeHi = v; break;
                    case "recPullLo": x.recPullLo = v; break; case "recPullHi": x.recPullHi = v; break; case "rec11Hi": x.rec11Hi = v; break;
                    case "exitPullLo": x.exitPullLo = v; break; case "exitPullHi": x.exitPullHi = v; break; case "exitXLo": x.exitXLo = v; break; case "exitXHi": x.exitXHi = v; break;
                    default: return false;
                }
            return true;
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void FullPassBoot()
        {
            bool on = R12Switch("-fullpass", "SKIVIEW_FULLPASS");   // rel16: default ON, -fullpass 0 = OFF
            fullPassR12 = on;
            string tune = on ? System.Environment.GetEnvironmentVariable("SKIVIEW_FULLPASS_TUNE") : null;
            if (!string.IsNullOrEmpty(tune))
                foreach (string kv in tune.Split(';'))
                {
                    int e = kv.IndexOf('='); if (e <= 0) continue;
                    if (!float.TryParse(kv.Substring(e + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) continue;
                    string key = kv.Substring(0, e).Trim(); FpSex only = null;
                    if (key.StartsWith("M.")) { only = fpM; key = key.Substring(2); } else if (key.StartsWith("F.")) { only = fpF; key = key.Substring(2); }
                    if (FpTuneSex(key, v, only)) continue;
                    switch (key)
                    {
                        case "gateC": fpGateC = v; break; case "gatePullLo": fpGatePullLo = v; break; case "gatePullHi": fpGatePullHi = v; break;
                        case "gatePullA": fpGatePullA = v; break; case "gatePullB": fpGatePullB = v; break; case "gatePullF": fpGatePullF = v; break;
                        case "gateXLo": fpGateXLo = v; break; case "gateXHi": fpGateXHi = v; break; case "sex": fpSexOverride = (int)v; break; case "gateXHalf": fpGateXHalf = v; break; case "gateXF": fpGateXF = v; break;
                        case "gateKneeLo": fpGateKneeLo = v; break; case "gateKneeHi": fpGateKneeHi = v; break;
                        case "chestBand": fpChestBand = v; break; case "chestRate": fpChestRate = v; break; case "chestMax": fpChestMax = v; break;
                        case "ballKneeLo": fpBallKneeLo = v; break; case "ballKneeHi": fpBallKneeHi = v; break;
                        case "evenHipTgt": fpEvenHipTgt = v; break; case "hipMax": fpHipMax = v; break; case "hipRate": fpHipRate = v; break;
                        case "evenApexT": fpEvenApexT = v; break; case "evenPre": fpEvenPre = v; break; case "evenHold": fpEvenHold = v; break; case "evenMix": fpEvenMix = v; break; case "oddMix": fpOddMix = v; break;
                        case "rgStart": fpRgStart = v; break; case "rgDone": fpRgDone = v; break;
                        case "dropOdd": fpDropOddBall = v; break; case "dropGate": fpDropGate = v; break; case "dropExit": fpDropExit = v; break; case "dropRate": fpDropRate = v; break;
                        case "leanKi": fpLeanKi = v; break; case "leanRate": fpLeanRate = v; break; case "leanDecay": fpLeanDecay = v; break; case "leanMax": fpLeanMax = v; break;
                        case "pelvisH": fpPelvisH = v; break; case "pelvisMax": fpPelvisMax = v; break; case "hipsShare": fpHipsShare = v; break;
                        case "kneeKi": fpKneeKi = v; break; case "kneeRate": fpKneeRate = v; break; case "kneeMax": fpKneeMax = v; break;
                        case "headK": fpHeadK = v; break; case "headRate": fpHeadRate = v; break; case "headMaxDelta": fpHeadMaxDelta = v; break;
                        case "headPullBoat": fpHeadPullBoat = v; break; case "headOn": fpHeadOn = v; break;
                        case "gateClk": fpGateClk = v; break; case "gateSide": fpGateSide = v; break; case "gateKneeHalf": fpGateKneeHalf = v; break;
                        case "reachLo": fpReachLo = v; break; case "reachHi": fpReachHi = v; break; case "reachA": fpReachA = v; break; case "reachB": fpReachB = v; break; case "reachF": fpReachF = v; break;
                        case "armTwist": fpArmTwist = v; break; case "stack": fpStack = v; break; case "kneeBaseLo": fpKneeBaseLo = v; break; case "kneeBaseHi": fpKneeBaseHi = v; break; case "kneeBaseW": fpKneeBaseW = v; break; case "stackMax": fpStackMaxM = v; break;
                        case "gatePeakT": fpGatePeakT = v; break; case "gateRelA": fpGateRelA = v; break; case "gateRelB": fpGateRelB = v; break; case "gateRelRate": fpGateRelRate = v; break; case "gateStack": fpGateStack = v; break;
                        case "wakeLatIn": fpWakeLatIn = v; break; case "wakeLatOut": fpWakeLatOut = v; break; case "wakeHipMin": fpWakeHipMin = v; break; case "wakeHipMax": fpWakeHipMax = v; break; case "wakeHipRate": fpWakeHipRate = v; break;
                        case "recNoFloorA": fpRecNoFloorA = v; break; case "reachK": fpReachK = v; break;
                        case "wakeAbsCut": fpWakeAbsCut = v; break; case "kneeFwdKi": fpKneeFwdKi = v; break; case "kneeFwdMax": fpKneeFwdMax = v; break; case "leanKiOver": fpLeanKiOver = v; break;
                        case "leanSideMin": fpLeanSideMin = v; break; case "ballA": fpBallA = v; break; case "kneeRecDecay": fpKneeRecDecay = v; break; case "kneeRecA": fpKneeRecA = v; break; case "kneeRecB": fpKneeRecB = v; break; case "recNoFloorB": fpRecNoFloorB = v; break;
                    }
                }
            Debug.Log("[SkiView] fullPassR12 " + (on ? "ON (default; needs a2b3R12; tune " + (string.IsNullOrEmpty(tune) ? "default" : tune) + ")" : "OFF (kill switch -fullpass 0)") + ", FULLPASS-R12");
        }
#endif

        bool FpAdv => driveDt > 0f && !holdAll;

        /// <summary>A: even buoys get a later, lower lift at the ball (mix of the A2B3 window and a window centred on evenApexT). Odd buoys: oddMix (default 0 = A2B3 unchanged).</summary>
        float FullPassApexWant(float t, int buoy)
        {
            float w0 = A2B3ApexWant(t);
            float mix = (buoy > 0 && buoy % 2 == 0) ? fpEvenMix : fpOddMix;
            if (mix <= 0f) return w0;
            float d = t - fpEvenApexT, ramp = d < 0f ? fpEvenPre : a2b3Post;
            float w1 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - (Mathf.Abs(d) - fpEvenHold) / Mathf.Max(0.01f, ramp)));
            return Mathf.Lerp(w0, w1, Mathf.Clamp01(mix));
        }

        /// <summary>Phase clock + per-frame target bands. Gate centre crossing from latS (rig input, = |sim lateral| / BUOY_OFFSET; read only).</summary>
        void FullPassClock(int buoy, Vector3 toBoat, Vector3 rightH)
        {
            FullPassSex(); FpSex S = this.S;
            float lat = latS * SkierSim.BUOY_OFFSET;
            if (snapAll || float.IsNaN(fpLatPrev)) { fpLatPrev = lat; fpLatV = 0f; fpLatVPrev = 0f; fpSinceC = 99f; fpSincePeak = 99f; }
            else if (FpAdv)
            {
                float v = (lat - fpLatPrev) / driveDt; fpLatVPrev = fpLatV; fpLatV += (v - fpLatV) * (1f - Mathf.Exp(-driveDt / 0.06f));
                if (fpLatVPrev < 0f && fpLatV >= 0f && lat < 2.0f && fpSinceC > 0.5f) fpSinceC = 0f; else fpSinceC += driveDt;
                if (fpLatVPrev > 0f && fpLatV <= 0f && lat > 8f && fpSincePeak > 1.0f) fpSincePeak = 0.06f; else fpSincePeak += driveDt;   // dev14 lateral peak (0.06 s = rate filter lag)
                fpLatPrev = lat;
            }
            float t = (pfClkValid211 && !float.IsNaN(pfT211)) ? pfT211 : float.NaN; bool post = pfPost211;
            fpTRelC = float.NaN;
            if (buoy == 1 && !post && !float.IsNaN(t))
            {
                if (fpSincePeak < fpGatePeakT + 0.8f) fpTRelC = fpSincePeak - fpGatePeakT;                // dev14 per-rope gate clock (real time from the lateral peak)
                else if (fpSinceC < 0.8f && t < -0.3f) fpTRelC = fpSinceC;                                  // just crossed the gate centre
                else if (lat < 6f && fpLatV < -1f) fpTRelC = -lat / -fpLatV;                           // inbound: time to centre from the lateral rate
                else if (fpGateClk > 0f && !float.IsNaN(ballTau) && ballTau > 0f) fpTRelC = -ballTau - fpGateC;   // dev12: raw ballTau (pre-ball ~ real s)
                else fpTRelC = t - fpGateC;                                                            // far out: B1 clock fallback
            }
            float tc = fpTRelC;
            fpGatePullW = float.IsNaN(tc) ? 0f : P3Win(tc, fpGatePullA, fpGatePullB, fpGatePullF);
            fpGateXW = float.IsNaN(tc) ? 0f : P3Win(tc, -fpGateXHalf, fpGateXHalf, fpGateXF);
            fpGateKneeW = float.IsNaN(tc) ? 0f : P3Win(tc, -fpGateKneeHalf, fpGateKneeHalf, fpGateXF);
            fpGateRelW = float.IsNaN(tc) ? 0f : P3Win(tc, fpGateRelA, fpGateRelB, 0.06f);
            fpWakeW = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fpWakeLatIn, fpWakeLatOut, lat));
            bool even = buoy > 0 && buoy % 2 == 0;
            float tp = (post && !float.IsNaN(t)) ? t : float.NaN, tb = float.IsNaN(t) ? float.NaN : t;
            fpBallW = float.IsNaN(tb) ? 0f : P3Win(tb, -0.20f, 0.12f, 0.15f);
            fpHipW = (even && !float.IsNaN(tb)) ? P3Win(tb, -0.12f, 0.12f, 0.15f) : 0f;
            float wRec05 = float.IsNaN(tp) ? 0f : P3Win(tp, 0.46f, 0.68f, 0.12f);   // centred on +0.6 s (v1.1 recovery reads)
            float wRecPull = float.IsNaN(tp) || buoy == 6 ? 0f : P3Win(tp, 0.72f, 0.92f, 0.08f);
            float wRec11 = float.IsNaN(tp) || buoy == 6 ? 0f : P3Win(tp, 1.02f, 1.25f, 0.10f);
            float wExitPull = (buoy == 6 && !float.IsNaN(tp)) ? P3Win(tp, 0.95f, 1.60f, 0.10f) : 0f;
            float wExitX = (buoy == 6 && !float.IsNaN(tp)) ? Mathf.Max(P3Win(tp, 2.05f, 2.25f, 0.25f), tp > 1.6f ? fpWakeW : 0f) : 0f;   // dev15: + lateral wake window after B6
            float wBall = ((even || !S.ballEvenOnly) && !float.IsNaN(tb)) ? P3Win(tb, fpBallA, 0.04f, 0.06f) : 0f;   // dev15 from ball -0.25; ball lean band (M: even cap 63, F: 50-56 every buoy)
            float wPeak = (S.peakLeanHi < 90f && !float.IsNaN(tb)) ? P3Win(tb, 0.08f, 0.28f, 0.06f) : 0f;          // near-peak band (F 55-60; men 60-70 dev12)
            float wReach = (!post && buoy > 0 && !float.IsNaN(tb)) ? P3Win(tb, fpReachA, fpReachB, fpReachF) : 0f;   // dev12 reach band (ball -0.3, Ray 5-25 2D)
            fpPullW = Mathf.Max(fpGatePullW, Mathf.Max(wRecPull, Mathf.Max(wRec11, wExitPull)));
            // lean band: highest-weight window wins
            fpLeanLo = 0f; fpLeanHi = 90f; fpLeanW = 0f;
            FullPassBand(fpGatePullW, fpGatePullLo, fpGatePullHi); FullPassBand(fpGateXW, fpGateXLo, fpGateXHi); FullPassBand(wBall, S.ballLeanLo, S.ballLeanHi); FullPassBand(wPeak, S.peakLeanLo, S.peakLeanHi); FullPassBand(wReach, fpReachLo, fpReachHi);
            FullPassBand(wRec05, S.rec05Lo, S.rec05Hi); FullPassBand(wRecPull, S.recPullLo, S.recPullHi); FullPassBand(wRec11, 0f, S.rec11Hi);
            FullPassBand(wExitPull, S.exitPullLo, S.exitPullHi); FullPassBand(wExitX, S.exitXLo, S.exitXHi);
            Vector3 away = -toBoat; away.y = 0f;
            float awaySide = Vector3.Dot(away, rightH) >= 0f ? 1f : -1f;
            bool gateWins = fpLeanW == fpGatePullW && fpGatePullW > 0f;
            if (fpGatePullW <= 0f) fpCutLatched = false;
            else if (!fpCutLatched && !float.IsNaN(fpLeanMeas) && Mathf.Abs(fpLeanMeas) >= 5f) { fpCutSide = fpLeanMeas > 0f ? -1 : 1; fpCutLatched = true; }   // cut lean = opposite the turn-in lean
            if (gateWins && fpGateSide > 1.5f) fpLeanSide = -awaySide;   // dev12 gateSide=2: the base cut lean runs opposite the toBoat "away" estimate at the gate (dev12 telemetry)
            else if (gateWins && fpGateSide > 0f && fpCutLatched) fpLeanSide = fpCutSide;
            else fpLeanSide = gateWins || float.IsNaN(fpLeanMeas) || Mathf.Abs(fpLeanMeas) < 5f ? awaySide : Mathf.Sign(fpLeanMeas);
            // knee band
            fpKneeLo = 0f; fpKneeHi = 180f; fpKneeW = 0f;
            float wRecK = float.IsNaN(tp) ? 0f : P3Win(tp, 0.46f, 0.68f, 0.12f);
            fpKneeRecW = float.IsNaN(tp) ? 0f : P3Win(tp, fpKneeRecA, fpKneeRecB, 0.04f);
            if (fpGateKneeW > fpKneeW) { fpKneeW = fpGateKneeW; fpKneeLo = fpGateKneeLo; fpKneeHi = fpGateKneeHi; }
            if (fpBallW > fpKneeW) { fpKneeW = fpBallW; fpKneeLo = fpBallKneeLo; fpKneeHi = fpBallKneeHi; }
            if (wRecK > fpKneeW) { fpKneeW = wRecK; fpKneeLo = S.recKneeLo; fpKneeHi = S.recKneeHi; }
            bool recNoFloor = !float.IsNaN(tp) && tp >= fpRecNoFloorA && tp <= fpRecNoFloorB;   // dev14: no floor in recovery
            if (fpKneeW < 0.5f && !recNoFloor && fpKneeBaseW > 0f && (buoy > 0 || !float.IsNaN(fpTRelC))) { fpKneeW = fpKneeBaseW; fpKneeLo = fpKneeBaseLo; fpKneeHi = fpKneeBaseHi; }   // dev13 pass-wide knee floor
            // handle drop wish (m, holding hands down)
            float wOddBall = (!even && buoy > 0 && !float.IsNaN(tb)) ? P3Win(tb, -0.15f, 0.10f, 0.12f) : 0f;
            fpDropWant = Mathf.Max(fpDropOddBall * wOddBall, Mathf.Max(fpDropGate * fpGateXW, fpDropExit * wExitX));
        }

        /// <summary>H2 (after the A2B3 n05 PullPose line, before the torso limiter and the leg IK): phase clock, lean integrator, hips tilt about the travel axis.</summary>
        void FullPassBand(float w, float lo, float hi) { if (w > fpLeanW) { fpLeanW = w; fpLeanLo = lo; fpLeanHi = hi; } }

        void FullPassHipsTilt(int buoy, Vector3 toBoat, Vector3 rightH)
        {
            FullPassClock(buoy, toBoat, rightH);
            if (snapAll) { fpLeanOff = 0f; }
            else if (FpAdv)
            {
                float m = float.IsNaN(fpLeanMeas) ? 0f : Mathf.Abs(fpLeanMeas);
                float e = m < fpLeanLo ? fpLeanLo - m : m > fpLeanHi ? fpLeanHi - m : 0f;   // + = more lean on fpLeanSide
                if (fpGateRelW > 0.05f) fpLeanOff = Mathf.MoveTowards(fpLeanOff, 0f, fpGateRelRate * fpGateRelW * driveDt);   // dev14 gate release before the crossing
                else if (fpLeanW > 0.05f && !float.IsNaN(fpLeanMeas))
                {
                    float ki = e < 0f ? Mathf.Max(fpLeanKi, fpLeanKiOver) : fpLeanKi;   // dev15 anti-overshoot: over the band top = fast
                    if (m >= fpLeanSideMin || e < 0f || fpGatePullW > 0.05f) fpLeanOff += Mathf.Clamp(e * fpLeanSide * ki * fpLeanW, -fpLeanRate, fpLeanRate) * driveDt;
                    else fpLeanOff = Mathf.MoveTowards(fpLeanOff, 0f, fpLeanDecay * driveDt);   // dev15: side ambiguous -> no windup
                }
                else fpLeanOff = Mathf.MoveTowards(fpLeanOff, 0f, fpLeanDecay * driveDt);
                fpLeanOff = Mathf.Clamp(fpLeanOff, -fpLeanMax, fpLeanMax);
            }
            if (hips != null && Mathf.Abs(fpLeanOff) > 0.01f)
            {
                Vector3 ax = Vector3.Cross(Vector3.up, rightH);   // same axis convention as A2B3Late n05 lean (+angle tilts toward +rightH)
                if (ax.sqrMagnitude > 1e-8f) hips.rotation = Quaternion.AngleAxis(fpLeanOff * fpHipsShare, ax.normalized) * hips.rotation;
            }
        }

        /// <summary>H3 (just before hips.position += pelvisWant - hipJointMid): pelvis lateral shift (lean) + pelvis height (front-knee band).</summary>
        Vector3 FullPassPelvis(Vector3 pelvisWant, Vector3 legUp, Vector3 rightH, Vector3 mid)
        {
            if (snapAll) fpKneeOff = 0f;
            else if (FpAdv)
            {
                float k = fpKneeMeas;
                float e = float.IsNaN(k) ? 0f : (k < fpKneeLo ? fpKneeLo - k : k > fpKneeHi ? fpKneeHi - k : 0f);   // + = straighten (raise pelvis)
                if (fpKneeRecW > 0.05f && fpKneeW < 0.5f) fpKneeOff = Mathf.MoveTowards(fpKneeOff, 0f, fpKneeRecDecay * fpKneeRecW * driveDt);   // dev15: ball -> recovery
                else if (fpKneeW > 0.05f && !float.IsNaN(k)) fpKneeOff += Mathf.Clamp(e * fpKneeKi * fpKneeW * 60f, -fpKneeRate, fpKneeRate) * driveDt;
                else fpKneeOff = Mathf.MoveTowards(fpKneeOff, 0f, fpKneeRate * 0.5f * driveDt);
                fpKneeOff = Mathf.Clamp(fpKneeOff, -fpKneeMax, fpKneeMax);
                float eF = (fpKneeW > 0.05f && !float.IsNaN(k)) ? fpKneeLo - k : 0f;   // dev15 front knee under its band: pelvis back toward the rear foot
                if (eF > 0f) fpKneeFwd = Mathf.Min(fpKneeFwd + eF * fpKneeFwdKi * fpKneeW * driveDt, fpKneeFwdMax);
                else fpKneeFwd = Mathf.MoveTowards(fpKneeFwd, 0f, 0.5f * driveDt);
            }
            if (snapAll) fpKneeFwd = 0f;
            float st = Mathf.Clamp01(Mathf.Lerp(fpStack, fpGateStack, Mathf.Max(fpGatePullW, Mathf.Max(fpGateXW, fpGateRelW))));   // dev14 full stack in the gate window
            float shift = Mathf.Clamp(fpPelvisH * Mathf.Sin(fpLeanOff * Mathf.Deg2Rad), -fpPelvisMax, fpPelvisMax) * (1f - st);
            Vector3 p = pelvisWant + rightH * shift;
            Vector3 lineUp = legUp.normalized;
            if (st > 0f && neck != null && hips != null)
            {
                Vector3 tor = neck.position - hips.position;   // torso line (hips already carry lean + limiter); translation below keeps it
                if (tor.sqrMagnitude > 1e-6f && tor.normalized.y > 0.05f)
                {
                    tor.Normalize();
                    float L = (pelvisWant - mid).magnitude;
                    Vector3 stackP = mid + tor * L;
                    Vector3 d = Vector3.ClampMagnitude(stackP - p, fpStackMaxM);
                    p += d * st; lineUp = Vector3.Slerp(lineUp, tor, st).normalized;
                }
            }
            if (fpKneeFwd > 1e-4f && lF && rF)
            {
                Vector3 fwdR = transform.parent != null ? transform.parent.forward : transform.forward;
                Vector3 df = Vector3.Dot(lF.position - rF.position, fwdR) >= 0f ? lF.position - rF.position : rF.position - lF.position; df.y = 0f;
                if (df.sqrMagnitude > 1e-6f) p -= df.normalized * fpKneeFwd;   // toward the REAR foot: lengthens the front hip-ankle span (rear leg takes the bend)
            }
            return p + lineUp * fpKneeOff;
        }

        /// <summary>H3b (non-jump, right before the two leg TwoBone solves): hard leg-reach clamp. Moves the hips (translation only) so that
        /// |hip joint - ankle target| <= reachK * (thigh + shin) for BOTH legs; TwoBone then lands both feet exactly on their binding targets.</summary>
        void FullPassReachClamp(Vector3 aL, Vector3 aR)
        {
            fpReachShift = 0f;
            if (fpReachK <= 0f || hips == null || !lUL || !lLL || !lF || !rUL || !rLL || !rF) return;
            float RL = fpReachK * (Vector3.Distance(lUL.position, lLL.position) + Vector3.Distance(lLL.position, lF.position));
            float RR = fpReachK * (Vector3.Distance(rUL.position, rLL.position) + Vector3.Distance(rLL.position, rF.position));
            Vector3 h0 = hips.position;
            for (int i = 0; i < 8; i++)
            {
                Vector3 vL = lUL.position - aL, vR = rUL.position - aR;
                float eL = vL.magnitude - RL, eR = vR.magnitude - RR;
                if (eL <= 1e-5f && eR <= 1e-5f) break;
                if (eL >= eR) hips.position -= vL.normalized * (eL + 1e-4f); else hips.position -= vR.normalized * (eR + 1e-4f);
            }
            fpReachShift = (hips.position - h0).magnitude;
        }

        /// <summary>H4 (after the shoulderYaw spine/chest lines, before the arm IK): gate chest square to the boat (+-chestBand) at the sim centre crossing.</summary>
        void FullPassChestYaw(Vector3 toBoat, Vector3 twistAx)
        {
            float want = 0f;
            Transform c = chest != null ? chest : spine;
            if (c != null && lUA && rUA && fpGateXW > 0.01f)
            {
                Vector3 cf = Vector3.Cross(rUA.position - lUA.position, Vector3.up); cf.y = 0f; Vector3 tb = toBoat; tb.y = 0f;   // PoseLogR12 chest_vs_boat formula
                if (cf.sqrMagnitude > 1e-8f && tb.sqrMagnitude > 1e-8f)
                {
                    float err = Vector3.SignedAngle(cf.normalized, tb.normalized, Vector3.up);
                    want = Mathf.Clamp(err - Mathf.Clamp(err, -fpChestBand, fpChestBand), -fpChestMax, fpChestMax) * fpGateXW;
                }
            }
            if (snapAll) fpChestYaw = want; else if (FpAdv) fpChestYaw = Mathf.MoveTowards(fpChestYaw, want, fpChestRate * driveDt);
            if (c != null && Mathf.Abs(fpChestYaw) > 0.01f) c.rotation = Quaternion.AngleAxis(fpChestYaw, Vector3.up) * c.rotation;
        }

        /// <summary>H5 (after Motion6eRelease, before the side latch): re-grab later. Non-integrating (pure function of the ball clock) so the rig/6e smoothers never see it.</summary>
        float FullPassRelease(float releaseW, bool on, int buoy)
        {
            if (!on || !pfClkValid211 || float.IsNaN(pfT211)) return releaseW;
            float t = pfT211;
            if (!pfPost211 && t > -0.45f) { if (buoy != fpRelBuoy) { fpRelBuoy = buoy; fpRelPeak = 0f; } fpRelPeak = Mathf.Max(fpRelPeak, releaseW); return releaseW; }
            if (pfPost211 && buoy == fpRelBuoy && fpRelPeak >= 0.9f && t >= 0f && t <= fpRgDone + 0.05f)
                return Mathf.Max(releaseW, 1f - Ss211(fpRgStart, fpRgDone, t));
            return releaseW;
        }

        /// <summary>H6 (after A2B3Late, before WristCapLast211): even-ball hip fold, handle drop, arm re-solve, head tilt/gaze, then measure lean/knee for the next frame.</summary>
        void FullPassLate(bool on, int buoy, Vector3 fH, Vector3 rightH, Vector3 toBoat)
        {
            if (!lUA || !rUA || !lLA || !rLA || !lH || !rH || !lUL || !rUL || !lLL || !rLL || !lF || !rF || !neck) return;
            Vector3 fwdRoot = transform.parent != null ? transform.parent.forward : transform.forward;
            bool leftFront = Vector3.Dot(lF.position - rF.position, fwdRoot) >= 0f;
            Transform fUL = leftFront ? lUL : rUL, fLL = leftFront ? lLL : rLL;
            Transform sp = spine ? spine : chest;
            bool spun = false;
            // H: even-buoy hip fold toward evenHipTgt (A2B3 n05 geometry, opposite sign = close)
            Vector3 thigh = fLL.position - fUL.position, trunk = neck.position - fUL.position;
            float incl = Vector3.Angle(trunk, thigh);
            float wantF = (on && fpHipW > 0.01f) ? Mathf.Clamp(incl - fpEvenHipTgt, 0f, fpHipMax) * fpHipW : 0f;
            if (snapAll) fpHipFold = wantF; else if (FpAdv) fpHipFold = Mathf.MoveTowards(fpHipFold, wantF, fpHipRate * driveDt);
            if (sp && fpHipFold > 0.01f) { Vector3 n = Vector3.Cross(thigh, trunk); if (n.sqrMagnitude > 1e-8f) { sp.rotation = Quaternion.AngleAxis(-a2b3UnfoldSign * fpHipFold, n.normalized) * sp.rotation; spun = true; } }
            // dev14 W: wake hip-open cap (hip included >= wakeHipMin inside the wakes; torso back in line with the legs, no hip-sit)
            thigh = fLL.position - fUL.position; trunk = neck.position - fUL.position; incl = Vector3.Angle(trunk, thigh);
            float wantO = (on && fpWakeW > 0.01f) ? Mathf.Clamp(fpWakeHipMin - incl, 0f, fpWakeHipMax) * fpWakeW : 0f;
            if (snapAll) fpHipOpen = wantO; else if (FpAdv) fpHipOpen = Mathf.MoveTowards(fpHipOpen, wantO, fpWakeHipRate * driveDt);
            if (sp && fpHipOpen > 0.01f) { Vector3 n = Vector3.Cross(thigh, trunk); if (n.sqrMagnitude > 1e-8f) { sp.rotation = Quaternion.AngleAxis(a2b3UnfoldSign * fpHipOpen, n.normalized) * sp.rotation; spun = true; } }
            // D: handle drop (holding hands only, common delta so the bar stays level)
            float wantD = on ? fpDropWant : 0f;
            if (snapAll) fpDrop = wantD; else if (FpAdv) fpDrop = Mathf.MoveTowards(fpDrop, wantD, fpDropRate * driveDt);
            bool holdL = ReleaseL < P3_REL_HOLD, holdR = ReleaseR < P3_REL_HOLD;
            if (spun || (fpDrop > 1e-4f && (holdL || holdR)))
            {
                Vector3 dn = Vector3.down * fpDrop;
                Quaternion qL0 = lH.rotation, qR0 = rH.rotation;
                armTL = lH.position + (holdL ? dn : Vector3.zero); armTR = rH.position + (holdR ? dn : Vector3.zero);
                SolveArmsCached(); lH.rotation = qL0; rH.rotation = qR0; HandsFromBones();
            }
            // dev12: optional left upper-arm twist clamp (armTwist < 180); elbow stays put, forearm re-aimed so the wrist lands where it was, hand rotation kept
            if (on && fpArmTwist < 179f && lUA && lLA && lH)
            {
                Vector3 hp = lH.position; Quaternion hq = lH.rotation;
                fpTwistL = LimitTwist(lUA, lLA, clipLUA, fpArmTwist);
                if (Mathf.Abs(fpTwistL) > fpArmTwist) { Vector3 cur = lH.position - lLA.position, want = hp - lLA.position; if (cur.sqrMagnitude > 1e-8f && want.sqrMagnitude > 1e-8f) lLA.rotation = Quaternion.FromToRotation(cur, want) * lLA.rotation; lH.rotation = hq; HandsFromBones(); }
            }
            else fpTwistL = TwistL;
            // measure (PoseLogR12 formulas) for next frame's loops
            Vector3 v = (lUA.position + rUA.position) * 0.5f - (lF.position + rF.position) * 0.5f;
            fpLeanMeas = v.sqrMagnitude > 1e-6f ? Mathf.Atan2(Vector3.Dot(v, rightH), v.y) * Mathf.Rad2Deg : float.NaN;
            Transform fF = leftFront ? lF : rF;
            fpKneeMeas = Vector3.Angle(fUL.position - fLL.position, fF.position - fLL.position);
            // E: head
            FullPassHead(on, fH, rightH, toBoat);
        }

        void FullPassHead(bool on, Vector3 fH, Vector3 rightH, Vector3 toBoat)
        {
            if (head == null || hips == null) return;
            if (!fpHipsInit || snapAll) { fpHipsPrev = hips.position; fpTravel = fH; fpHipsInit = true; }
            else if (FpAdv)
            {
                Vector3 vel = (hips.position - fpHipsPrev) / driveDt; vel.y = 0f; fpHipsPrev = hips.position;
                if (vel.sqrMagnitude > 1f) fpTravel = Vector3.Slerp(fpTravel, vel.normalized, 1f - Mathf.Exp(-driveDt / 0.08f));
            }
            float wOn = on && fpHeadOn > 0f ? 1f : 0f;
            if (snapAll) fpHeadW = wOn; else if (FpAdv) fpHeadW = Mathf.MoveTowards(fpHeadW, wOn, 3f * driveDt);
            if (fpHeadW <= 1e-3f) { fpHeadInit = false; return; }
            float L = float.IsNaN(fpLeanMeas) ? 0f : fpLeanMeas, side = L >= 0f ? 1f : -1f, Lm = Mathf.Abs(L);
            FpSex S = this.S;
            float tiltBall = Mathf.Clamp(fpHeadK * Lm, S.headBallLo, S.headBallHi), tiltPull = Mathf.Min(fpHeadK * Lm, S.headPullMax);
            float wBallHead = (pfClkValid211 && !float.IsNaN(pfT211)) ? P3Win(pfT211, -0.15f, 0.35f, 0.10f) : 0f;
            float tilt = Mathf.Lerp(tiltPull, tiltBall, wBallHead);
            Vector3 g = fpTravel.sqrMagnitude > 1e-4f ? fpTravel.normalized : fH;
            Vector3 tb = new Vector3(toBoat.x, 0f, toBoat.z);
            if (tb.sqrMagnitude > 1e-4f && fpPullW > 0f) g = Vector3.Slerp(g, tb.normalized, fpHeadPullBoat * fpPullW);
            Vector3 gr = Vector3.Cross(Vector3.up, g); if (gr.sqrMagnitude > 1e-6f) g = Quaternion.AngleAxis(headPitchDownDeg, gr.normalized) * g;
            Vector3 ax = Vector3.Cross(Vector3.up, rightH);
            Vector3 upT = ax.sqrMagnitude > 1e-8f ? Quaternion.AngleAxis(tilt * side, ax.normalized) * Vector3.up : Vector3.up;
            Quaternion want = Quaternion.LookRotation(g, upT);
            if (!fpHeadInit || snapAll) { fpHeadQ = head.rotation; fpHeadInit = true; }
            if (FpAdv || snapAll) fpHeadQ = Quaternion.Slerp(fpHeadQ, want, snapAll ? 1f : 1f - Mathf.Exp(-fpHeadRate * driveDt));
            Quaternion cur = head.rotation;
            Quaternion tgt = Quaternion.RotateTowards(cur, fpHeadQ, fpHeadMaxDelta);   // neck safety: never more than headMaxDelta from the carried head
            head.rotation = Quaternion.Slerp(cur, tgt, fpHeadW);
        }
    }
}
