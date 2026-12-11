using UnityEngine;

namespace SkiView.Wave3
{
    public enum TrickPoseMode : byte { None, SurfaceSpin, SideSlide, WakeSpin, HandleWrap, ToeHold, Flip }

    /// <summary>Wave 3 trick: pure wake-crest / air / pose functions (no scene, no state). Constants cited from
    /// raymond/wave3-jump-trick/TRICK_WAVE3_SPEC.md (section in brackets) or Blake's gates
    /// (blake/wave23-pose-qa/02-TRICK-IK-RIG-QA-CHECKLIST.md, 03 PM-TRK-*). Labels as in W3Jump.</summary>
    public static class W3Trick
    {
        // ---------------- wake-crest geometry (spec section 2) ----------------
        public const float KelvinTan = 0.354f;       // [LIVE] SkiViewWater.shader Kelvin half-angle 19.5 deg
        public const float TransomOffsetM = 2.5f;    // spec 2: d_aft ~ rope + 2.5 m transom offset (15.0 m at 12.5 m)
        public const float CrestRatioMin = 0.15f, CrestRatioMax = 0.75f;   // spec 2.1 clamp

        /// <summary>|theta| of the two divergent wake crests (rad) for the trick rope: asin(clamp(d_aft x 0.354 / L)).
        /// 12.5 m rope -> ~0.44 rad (spec 2).</summary>
        public static float CrestTheta(float ropeM)
        {
            float L = Mathf.Max(1f, ropeM);
            return Mathf.Asin(Mathf.Clamp((L + TransomOffsetM) * KelvinTan / L, CrestRatioMin, CrestRatioMax));
        }

        public const float CrestTolRad = 0.08f;      // spec 2.3 (~1.0 m of the visible crest peak)
        public const float EdgeLoadMin = 0.35f;      // spec 2.3
        public const float CrestWindowS = 0.22f;     // [DESIGN TARGET] spec 2.3 (13 f @60)
        public const float EdgeLoadRiseS = 0.75f;    // spec 2.2 "over the 0.35-0.75 s approach" (full load at the long end)
        public const float EdgeLoadDecayPerS = 4f;   // spec 2.2 exp(-4 dt)

        /// <summary>Skier swinging inward toward the wake (|theta| shrinking): sign(omega) == -sign(theta) (spec 2.2).</summary>
        public static bool Inward(float theta, float omega) => omega != 0f && theta != 0f && (omega > 0f) != (theta > 0f);

        public static float EdgeLoadStep(float load, bool inward, float dt)
            => inward ? Mathf.Min(1f, load + Mathf.Max(0f, dt) / EdgeLoadRiseS) : load * Mathf.Exp(-EdgeLoadDecayPerS * Mathf.Max(0f, dt));

        /// <summary>Launch window opens within CrestTolRad of a crest, crossing up the lip (inward), with edge load &gt;= 0.35.</summary>
        public static bool CrestWindowOpens(float theta, float omega, float thetaCrest, float edgeLoad)
            => Mathf.Abs(Mathf.Abs(theta) - thetaCrest) < CrestTolRad && Inward(theta, omega) && edgeLoad >= EdgeLoadMin;

        // ---------------- airborne parabola (spec section 2.4) ----------------
        public const float G = 9.81f;
        public const float LaunchVyMin = 2.4f, LaunchVyMax = 4.2f, FlipVyMul = 1.25f;   // [DESIGN TARGET]
        public const float WakeAirMinM = 0.25f, FlipAirMinM = 0.50f;                     // [DESIGN TARGET] missed-crest denial

        public static float LaunchVy(float edgeLoad, bool flip) => Mathf.Lerp(LaunchVyMin, LaunchVyMax, Mathf.Clamp01(edgeLoad)) * (flip ? FlipVyMul : 1f);
        public static float HangTime(float vy0) => 2f * Mathf.Max(0f, vy0) / G;
        public static float PeakHeight(float vy0) => vy0 * vy0 / (2f * G);
        public static float AirMinM(bool flip) => flip ? FlipAirMinM : WakeAirMinM;

        /// <summary>One fixed step of the air parabola (spec 2.4 order: vy -= g dt; y += vy dt). Returns true on touchdown
        /// (y clamped to 0, vy zeroed).</summary>
        public static bool AirStep(ref float y, ref float vy, float dt)
        {
            vy -= G * dt; y += vy * dt;
            if (y > 0f) return false;
            y = 0f; vy = 0f; return true;
        }

        // ---------------- pose targets (spec section 3) ----------------
        public const float SurfaceCrouch = 0.74f;        // spec 3 surface 180/360/540 "crouch 0.72-0.76" (band midpoint)
        public const float LaunchS = 0.12f, LaunchCrouchFrom = 0.70f, LaunchCrouchTo = 0.90f;   // spec 3 wake-spin launch
        public const float WakeAirCrouch = 0.74f;        // spec 3 wake-spin air tuck
        public const float WakeLandS = 0.18f, WakeLandCrouch = 0.58f;          // spec 3 wake-spin touchdown dip
        public const float FlipTuckFrom = 0.15f, FlipTuckTo = 0.65f, FlipTuckCrouch = 0.42f;   // spec 3 flip tuck (air fraction)
        public const float FlipSpotTo = 0.90f, FlipSpotCrouch = 0.78f;          // spec 3 flip spot 0.65-0.90
        public const float FlipLandS = 0.22f, FlipLandCrouch = 0.52f;           // spec 3 flip landing absorb
        public const float ToeStandCrouch = 0.84f;       // spec 3 toe-hold standing leg

        /// <summary>Crouch target for an airborne / landing trick state. tAir = s since launch (&lt; 0 = not launched),
        /// airFrac = tAir / predicted hang, tLand = s since touchdown (&lt; 0 = still airborne).</summary>
        public static float AirCrouch(bool flip, float tAir, float airFrac, float tLand)
        {
            if (tLand >= 0f)
            {
                float landS = flip ? FlipLandS : WakeLandS;
                return tLand < landS ? (flip ? FlipLandCrouch : WakeLandCrouch) : SurfaceCrouch;
            }
            if (tAir < 0f) return SurfaceCrouch;
            if (tAir < LaunchS) return Mathf.Lerp(LaunchCrouchFrom, LaunchCrouchTo, tAir / LaunchS);   // flips reuse the wake pop
            if (!flip) return WakeAirCrouch;
            if (airFrac < FlipTuckFrom) return LaunchCrouchTo;
            if (airFrac < FlipTuckTo) return FlipTuckCrouch;
            return FlipSpotCrouch;
        }

        /// <summary>[LIVE] SkierRig.cs exponential blend rate (1 - exp(-8 dt), clip weights) reused to smooth pose targets.</summary>
        public const float PoseBlendRate = 8f;
        public static float SmoothToward(float cur, float want, float dt) => Mathf.Lerp(cur, want, 1f - Mathf.Exp(-PoseBlendRate * Mathf.Max(0f, dt)));

        /// <summary>Flip pitch (deg, sign = direction: -360 backflip, +360 frontflip) for the air fraction. Rotation completes at
        /// the end of the spot phase (0.90) so the body is open and upright before water contact (Blake TRK-FLP-04).</summary>
        public static float FlipPitchDeg(float airFrac, float dirSign)
            => 360f * Mathf.Sign(dirSign) * Mathf.SmoothStep(0f, 1f, airFrac / FlipSpotTo);

        // ---------------- flip rig gates (Blake TRK-FLP-01/02, PM-TRK-02) ----------------
        public const float WorldUpFadeFromDeg = 45f, WorldUpZeroDeg = 90f;   // [BLAKE GATE] taper past +-45, <= 0.05 past 90
        /// <summary>SkierRig world-up blend for a torso pitch (deg): 1 upright, smooth taper from 45 deg, 0 at/after 90 deg.</summary>
        public static float WorldUpBlend(float pitchDeg)
        {
            float inv = Mathf.Abs(Mathf.DeltaAngle(0f, pitchDeg));
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WorldUpFadeFromDeg, WorldUpZeroDeg, inv));
        }

        public const float RegrabBlendS = 0.25f;   // [BLAKE GATE] TRK-TOE-04 "<= 0.25 s blend" (reused for re-enables)
        /// <summary>Hand-floor / water-avoidance IK weight: 0 while airborne in a flip, smooth 0.25 s re-enable after touchdown.</summary>
        public static float HandFloorWeight(bool airborneFlip, float tSinceTouchdown)
            => airborneFlip ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Max(0f, tSinceTouchdown) / RegrabBlendS);

        // ---------------- handle wrap / unwrap (spec section 3 Handle Wrap) ----------------
        public const float WrapFromDeg = 90f, WrapToDeg = 270f;          // spec 3 behind-back pass at 90-270 deg yaw
        public const float WrapTrailFrom = 0.35f, WrapTrailTo = 0.65f;   // spec 3 trailing hand takes the bar
        public const float SmallOfBackM = 0.18f;                         // spec 3 hips - fwd x 0.18

        public static float WrapPhase(float yawDoneDeg) => Mathf.InverseLerp(WrapFromDeg, WrapToDeg, Mathf.Abs(yawDoneDeg));
        public static float WrapTrailGrip(float wrap01) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WrapTrailFrom, WrapTrailTo, wrap01));
        public static float WrapLeadGrip(float wrap01) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WrapTrailTo, 1f, wrap01));
        /// <summary>Handle travel 0 = in front, 1 = small of the back: lead pulls it back over 0..0.35, it comes round to the front
        /// with the trailing hand over 0.65..1.</summary>
        public static float WrapHandleBack(float wrap01)
        {
            if (wrap01 <= WrapTrailFrom) return Mathf.SmoothStep(0f, 1f, wrap01 / WrapTrailFrom);
            if (wrap01 <= WrapTrailTo) return 1f;
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WrapTrailTo, 1f, wrap01));
        }

        // ---------------- toe-hold strap-in (spec 3 Toe-Hold + Blake TRK-TOE-02/04) ----------------
        public const float ToeStrapInS = 0.45f;   // spec 3 strap-in (foot lift)
        /// <summary>Free foot lift weight over the 0.45 s strap-in.</summary>
        public static float ToeFootLift(float tStrap) => Mathf.SmoothStep(0f, 1f, tStrap / ToeStrapInS);
        /// <summary>Handle hands -> toe transfer: the last 0.25 s of the strap-in (Blake TRK-TOE-04 &lt;= 0.25 s blend), so the
        /// handle reaches ToeLoopAnchorWorld exactly when the foot arrives (gap 0 &lt;= 0.03 m, TRK-TOE-02).</summary>
        public static float ToeHandleTransfer(float tStrap) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ToeStrapInS - RegrabBlendS, ToeStrapInS, tStrap));
        /// <summary>Exit (re-grab): toe -> hands over 0.25 s.</summary>
        public static float ToeHandleRelease(float tExit) => 1f - Mathf.SmoothStep(0f, 1f, tExit / RegrabBlendS);

        // ---------------- arm reach (Blake TRK-TOE-01 / PM-TRK-01) ----------------
        public const float ElbowMinDeg = 120f, ElbowMaxDeg = 175f;   // [BLAKE GATE]
        public const float ElbowFlipMaxDegPerFrame = 20f;            // [BLAKE GATE] "> 20 deg/frame elbow plane flip" = FAIL
        public const float BlakeFrameS = 1f / 60f;                   // Blake determinism contract: fixed 1/60 s

        /// <summary>Internal elbow angle (180 = straight) for a shoulder-to-hand distance.</summary>
        public static float ElbowDeg(float upper, float fore, float dist)
        {
            float cos = (upper * upper + fore * fore - dist * dist) / (2f * upper * fore);
            return Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * Mathf.Rad2Deg;
        }
        public static float ReachForElbow(float upper, float fore, float elbowDeg)
            => Mathf.Sqrt(Mathf.Max(0f, upper * upper + fore * fore - 2f * upper * fore * Mathf.Cos(elbowDeg * Mathf.Deg2Rad)));
        /// <summary>Clamp a shoulder-to-hand distance so the two-bone elbow stays inside Blake's 120-175 deg band (pre-IK outrigger).</summary>
        public static float ClampReach(float upper, float fore, float dist)
            => Mathf.Clamp(dist, ReachForElbow(upper, fore, ElbowMinDeg), ReachForElbow(upper, fore, ElbowMaxDeg));
        /// <summary>Elbow pole-plane angle step, rate-limited to Blake's 20 deg per 1/60 s frame.</summary>
        public static float ElbowPlaneStep(float curDeg, float wantDeg, float dt)
            => Mathf.MoveTowardsAngle(curDeg, wantDeg, ElbowFlipMaxDegPerFrame * Mathf.Max(0f, dt) / BlakeFrameS);
        /// <summary>Soft-elbow balance-arm reach for toe-hold free arms: the middle of Blake's elbow band (147.5 deg).</summary>
        public static float FreeArmReach(float upper, float fore) => ReachForElbow(upper, fore, 0.5f * (ElbowMinDeg + ElbowMaxDeg));

        // ---------------- frame-to-frame rotation gate (Blake PM-TRK-02 pelvis delta < 25 deg) ----------------
        public const float PelvisDeltaMaxDeg = 25f;   // [BLAKE GATE]
        /// <summary>Largest per-frame root rotation (deg) of a flip with twist, sampled at Blake's 1/60 s, for a launch vy.</summary>
        public static float MaxFlipFrameDeltaDeg(float vy0, float twistDeg)
        {
            float hang = HangTime(vy0); int n = Mathf.Max(2, Mathf.CeilToInt(hang / BlakeFrameS));
            float worst = 0f;
            Quaternion prev = Quaternion.identity;
            for (int i = 1; i <= n; i++)
            {
                float f = Mathf.Min(1f, i * BlakeFrameS / hang);
                float s = Mathf.SmoothStep(0f, 1f, f / FlipSpotTo);
                Quaternion q = Quaternion.Euler(0f, twistDeg * s, 0f) * Quaternion.Euler(-360f * s, 0f, 0f);
                worst = Mathf.Max(worst, Quaternion.Angle(prev, q));
                prev = q;
            }
            return worst;
        }

        // ---------------- 10c-store-fix(-v2): side-slide blend (entry AND exit), pre-snap yaw error, config guard ----------------
        public const float SideSlideBlendS = 0.25f;     // each blend (entry, exit) takes at most this long, whole frames
        public const float SideSlideTotalS = 0.85f;     // [LIVE main] trickSlideT: entry blend + hold + exit blend share this
        public const float SlideBlendTolS = 1e-4f;      // float tolerance on frame accumulation
        /// <summary>[DERIVED] Largest allowed per-frame side-slide step, deg per second of frame time. A 90 deg arc in <= 0.25 s cannot stay
        /// under the 240 deg/s body-rate cap; Hermite peak slope is 1.5 x 90 / blend = 540 deg/s at 0.25 s, 579 deg/s at the 30 fps 7-frame
        /// blend (0.2333 s), and at most 1.5 x 90 / (0.25 - 1/30) = 623 deg/s for any frame rate of 30 fps or more (whole-frame rounding loses
        /// less than one frame). 640 covers those; a one-frame 90 deg snap is 90 / dt (2700 deg/s at 30 fps).</summary>
        public const float SlideMaxStepDegPerS = 640f;

        /// <summary>Blend duration in WHOLE frames that never exceeds SideSlideBlendS (30 fps: 7 frames = 0.2333 s, not 8 = 0.267 s).</summary>
        public static float WholeFrameBlendS(float dt)
        {
            if (!(dt > 0f)) return SideSlideBlendS;
            int n = Mathf.Max(1, (int)Mathf.Floor(SideSlideBlendS / dt + 1e-3f));
            return n * dt;
        }

        /// <summary>Yaw (deg) of a blend from `from` to `to` over `dur` (shortest arc, Hermite). Exactly `to` once elapsed >= dur.</summary>
        public static float SlideYaw(float from, float to, float elapsed, float dur)
        {
            if (!(dur > 0f) || elapsed >= dur - SlideBlendTolS) return to;
            float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / dur));
            return from + Mathf.DeltaAngle(from, to) * u;   // Unity LerpAngle
        }

        /// <summary>Side slide on the deck engine: entry blend (from -> hold) <= 0.25 s, hold, exit blend (hold -> facing) <= 0.25 s, all of
        /// SideSlideTotalS. The engine calls Step once per frame; the first call fixes the whole-frame blend length from that frame's dt.
        /// Step returns the yaw to set; Done is true on the frame the exit blend lands exactly on exitTo.</summary>
        public struct SideSlide
        {
            public float from, hold, exitTo, inDur, outDur, t, outT; public bool exiting, done, started;
            public static SideSlide Begin(float fromYaw, float holdYaw, float exitYaw) => new SideSlide { from = fromYaw, hold = holdYaw, exitTo = exitYaw, started = true };
            public float Step(float dt)
            {
                if (!started || done) return exitTo;
                if (inDur <= 0f) inDur = outDur = WholeFrameBlendS(dt);
                t += dt;
                if (!exiting)
                {
                    if (t < inDur - SlideBlendTolS) return SlideYaw(from, hold, t, inDur);
                    if (t >= SideSlideTotalS - outDur - SlideBlendTolS) { exiting = true; outT = 0f; }   // trigger frame: still on the hold yaw
                    return hold;
                }
                outT += dt;
                if (outT >= outDur - SlideBlendTolS) { done = true; return exitTo; }
                return SlideYaw(hold, exitTo, outT, outDur);
            }
        }

        /// <summary>FinishSideSlide is allowed only once the exit blend has landed. The 0.85 s countdown must not cut the exit short
        /// (v2 did, and snapped the remainder in ~12% of jittered slides). countdownRemain is informational; it does not finish the slide.</summary>
        public static bool SideSlideMayFinish(bool exitBlendDone, float countdownRemain) => exitBlendDone;

        /// <summary>Absolute yaw error (deg) from the facing target, measured before any 0/180 snap.</summary>
        public static float YawErrorDeg(float yaw, bool facingBack) => Mathf.Abs(Mathf.DeltaAngle(yaw, facingBack ? 180f : 0f));
        public const float YawFallErrDeg = 45f, YawCreditErrDeg = 25f;   // [LIVE main] CompleteSpin
        public static bool YawFalls(float err) => err > YawFallErrDeg;
        public static bool YawRotationOk(float err) => err <= YawCreditErrDeg;
        /// <summary>CompleteSpin yaw bookkeeping, pure (the engine calls this): error measured on the PRE-snap yaw against the facing the spin
        /// ends on, the main fall / credit gates, and the yaw to snap to afterwards.</summary>
        public readonly struct YawCompletion
        {
            public readonly float err, snapYaw; public readonly bool falls, rotationOk;
            public YawCompletion(float err, float snapYaw, bool falls, bool rotationOk) { this.err = err; this.snapYaw = snapYaw; this.falls = falls; this.rotationOk = rotationOk; }
        }
        public static YawCompletion CompleteYaw(float yaw, bool facingBack)
        {
            float err = YawErrorDeg(yaw, facingBack);
            return new YawCompletion(err, facingBack ? 180f : 0f, YawFalls(err), YawRotationOk(err));
        }

        /// <summary>Ship rule (Blake 10c-store-fix, VERIFY): the rig has no Flip branch (Diego), so with w3_trick_poses the deck flip only rotates on the
        /// crest_air path (W3DeckFlipPitch zeroes the store pitch when poses are ON; W3TrickRigParams sets w3FlipPitch only for w3Airborne &amp;&amp; w3AirFlip).
        /// Poses therefore need crest_air whenever the deck carries flips. Returns the effective poses flag: it can only turn poses OFF, never anything ON.</summary>
        public static bool PosesAllowed(bool poses, bool crestAir, bool deckFlips) => poses && (crestAir || !deckFlips);

        /// <summary>Pose for a running trick (w3_trick_poses already ON). A rules-table row — including rules-only deck flips —
        /// supplies its own pose (Flip, not SurfaceSpin). This does not turn poses on.</summary>
        public static TrickPoseMode PoseMode(int forceRow, TrickPoseMode keysPose, bool toeHandsFree, bool spinning, float spinTargetDeg, string runningCode)
        {
            if (forceRow >= 0 && forceRow < W3TrickRules.Table.Length) return W3TrickRules.Table[forceRow].pose;
            if (keysPose != TrickPoseMode.None) return keysPose;
            if (toeHandsFree) return TrickPoseMode.ToeHold;
            int row = string.IsNullOrEmpty(runningCode) ? -1 : W3TrickRules.IndexOf(runningCode);
            if (row >= 0) return W3TrickRules.Table[row].pose;
            if (spinning) return Mathf.Abs(spinTargetDeg) >= 359f ? TrickPoseMode.HandleWrap : TrickPoseMode.SurfaceSpin;
            return TrickPoseMode.None;
        }
    }
}
