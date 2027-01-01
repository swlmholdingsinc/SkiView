using UnityEngine;

namespace SkiView.Wave3
{
    /// <summary>Wave 3 jump K1-K9: pure pose / curve / release / shock functions (no scene, no state). Every constant is cited
    /// from raymond/wave3-jump-trick/JUMP_K1_K9_WAVE3_SPEC.md (section in brackets), the live code it replaces, or Blake's gate
    /// (blake/wave23-pose-qa/03-JUMP-POSE-GATE-AND-PLAYMODE-PROBES.md). Labels carried from the spec:
    ///   [MEASURED] cited study / frame data, [LIVE] existing constant in SkiViewGame.Jump.cs / SkiAudio.cs at 10465f88 (store port
    ///   10c-store, Q-RAY-J3: re-mirrored on the Booster store tree b09e21b1 - [LIVE store] cites the store line; [MAIN-ONLY] = no store analog),
    ///   [DESIGN TARGET] tune on playtest, [PLACEHOLDER] unmeasured, [BLAKE GATE] Blake's closed band overrides the spec.
    /// Units: angles in degrees, times in seconds, speeds in m/s, crouch = pelvis-to-ankle height / leg length (SkierRig.jumpCrouch).</summary>
    public static class W3Jump
    {
        // ---------------- K3 / K4 world-space trunk on the ramp (spec section 2 K3/K4, section 3.1) ----------------
        public const float K3TrunkWorldDeg = 41f;      // [MEASURED] Nardello 2021 via #120; v1.2 torso ruling (+-4)
        public const float K3TrunkTolDeg = 4f;         // [MEASURED] spec K3 "41 deg (+-4)"
        public const float K4TrunkWorldEndDeg = 49f;   // [MEASURED] K4 41 -> 49 forward during tau 0.67 -> 1.00
        public const float RampPopTau = 0.67f;         // spec K3/K4 tau split (0.00-0.67 / 0.67-1.00) [MAIN-ONLY LIVE main Jump.cs:370; store ramp extends on PoseTbl InverseLerp(0.55, 1, tau), Jump.cs:640]
        /// <summary>[LIVE store] SkiViewGame.cs:931 (main :656) b9.1 body-angle rate cap (240 deg/s = 4 deg/frame at 60 fps, Holly). Reused so the
        /// approach (0 deg) -> K3 (41 deg world) entry is a ramp, never a 1-frame snap (Blake gate 2: "abrupt lip pop jitter").</summary>
        public const float BodyRateDegPerS = 240f;

        /// <summary>World-space trunk lean target (deg forward of vertical) on the ramp for ramp fraction tau.</summary>
        public static float RampTrunkWorldDeg(float tau)
        {
            if (tau < RampPopTau) return K3TrunkWorldDeg;
            return Mathf.Lerp(K3TrunkWorldDeg, K4TrunkWorldEndDeg, Mathf.InverseLerp(RampPopTau, 1f, tau));
        }

        /// <summary>Ramp surface angle alpha = asin(RampSinA) in degrees (~14.8 on the 1.80 m ramp).</summary>
        public static float RampDeg(float rampSinA) => Mathf.Asin(Mathf.Clamp(rampSinA, -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>[DESIGN TARGET] until Diego's TRK-CAP-01 device capture confirms the sign on the remy root.
        /// Spec §3.1: local = world - α (this constant -1). Store OFF geometry (Jump.cs:644 jumpPitch = torsoW + rampDeg,
        /// :719 jumpPitch = jumpVisualTip + bodyFwd) uses local = world + α. Set to +1 if the capture shows the store sign.</summary>
        public const int RampLocalFromWorldSign = -1;
        /// <summary>During JPhase.Ramp the skier root is pitched by alpha, so SkierRig.jumpPitchDeg is local to the ramp normal:
        /// local = world + RampLocalFromWorldSign * alpha (spec 3.1 default: K3 41 deg world = ~26.2 deg local).</summary>
        public static float RampPitchLocalDeg(float tau, float rampSinA) => LocalFromWorldDeg(RampTrunkWorldDeg(tau), RampDeg(rampSinA));

        /// <summary>local = world + sign * alpha, with the in-tree sign (RampLocalFromWorldSign) or an explicit hypothesis.</summary>
        public static float LocalFromWorldDeg(float worldDeg, float rampDeg) => LocalFromWorldDeg(worldDeg, rampDeg, RampLocalFromWorldSign);
        public static float LocalFromWorldDeg(float worldDeg, float rampDeg, int sign) => worldDeg + sign * rampDeg;
        /// <summary>The world trunk angle that rendering `localDeg` would give if the remy root's true geometry is local = world + trueSign * alpha
        /// (spec 3.1 = -1; store OFF Jump.cs:644 = +1). [DESIGN TARGET] TRK-CAP-01 decides trueSign.</summary>
        public static float WorldTrunkFromLocalDeg(float localDeg, float rampDeg, int trueSign) => localDeg - trueSign * rampDeg;
        /// <summary>Signed miss (deg) of the rendered world trunk against RampTrunkWorldDeg if the in-tree sign is wrong: (assumed - true) * alpha.</summary>
        public static float RampTrunkMissDeg(float tau, float rampSinA, int trueSign)
            => WorldTrunkFromLocalDeg(RampPitchLocalDeg(tau, rampSinA), RampDeg(rampSinA), trueSign) - RampTrunkWorldDeg(tau);
        /// <summary>One frame of the rendered ramp pitch: rate-limited step toward LocalFromWorldDeg(the world trunk target, alpha). SkiViewGame.W3RampPitch calls this.</summary>
        public static float RampRenderStepDeg(float curLocalDeg, float worldTargetDeg, float rampSinA, float dt)
            => StepBodyDeg(curLocalDeg, LocalFromWorldDeg(worldTargetDeg, RampDeg(rampSinA)), dt);

        /// <summary>Rendered <c>SkierRig.jumpPitchDeg</c> under w3_jump_pose. Matches the store (jumpPitch + torsoTrim when the torso
        /// target is set) in both the Ramp and Flight phases: Ramp uses the rate-limited w3RampPitch as the pitch, then adds the same trim,
        /// so a non-zero trim causes no step at Ramp→Flight. torsoTrim is store-only and not in the box tree; tests pass a PLACEHOLDER of ±5 deg.</summary>
        public static float RenderedJumpPitchDeg(float jumpPitch, float torsoTarget, float torsoTrim, bool rampPhase, float w3RampPitch)
            => (rampPhase ? w3RampPitch : jumpPitch) + (float.IsNaN(torsoTarget) ? 0f : torsoTrim);

        /// <summary>Rate-limited step of a body angle toward its target (BodyRateDegPerS).</summary>
        public static float StepBodyDeg(float cur, float want, float dt) => Mathf.MoveTowards(cur, want, BodyRateDegPerS * Mathf.Max(0f, dt));

        // ---------------- K4-K6 flight (spec section 3.3) ----------------
        public const float FlightVHalfDeg = 15f;       // [DESIGN TARGET] K5 V 30-40 deg total; Lance lambda ~30 deg (live: 7 deg)
        public const float FlightCrouchLip = 0.93f;    // [MAIN-ONLY LIVE main Jump.cs:414] flight start (store flight crouch = PoseTbl FlightPose, Jump.cs:716-717)
        public const float FlightCrouchBird = 0.90f;   // spec 3.3 "hold jumpCrouch high (0.90-0.93) through K4-K5" (live: 0.74)
        /// <summary>JUMP-V12 K7 conversion fix (Raymond v1.2, Diego Q5): spec 3.2 "0.86 (nearly straight)" is a crouch, and crouch 0.86 is a 118.6 deg
        /// knee, not nearly straight. The contact value is now stated as a knee and converted like SkierPoses.CrouchForKnee (same formula; this
        /// asmdef cannot reference SkierPoses). Degrees stay PLACEHOLDER (no K7/K8/K9 footage).</summary>
        public const float K7ContactKneeDeg = 118.63f;   // [PLACEHOLDER] = old crouch 0.86
        public static readonly float K7ContactCrouch = Mathf.Sin(Mathf.Clamp(K7ContactKneeDeg, 70f, 175f) * 0.5f * Mathf.Deg2Rad);   // = SkierPoses.CrouchForKnee(118.63) = 0.86000

        /// <summary>Flight crouch: K4 lip 0.93 -> K5 bird 0.90 with posture jPost, then K6 descent opens to the K7 contact value
        /// (land 0..1 = live Jump.cs:413 descent weight). No pre-crouch before touchdown (spec K6).</summary>
        public static float FlightCrouch(float jPost, float land)
            => Mathf.Lerp(Mathf.Lerp(FlightCrouchLip, FlightCrouchBird, jPost), K7ContactCrouch, land);

        /// <summary>Ski V half-angle in the air: opens with posture, closes to 0 on the descent (live shape Jump.cs:415, 15 deg).</summary>
        public static float FlightVYawDeg(float jPost, float land) => FlightVHalfDeg * Mathf.Clamp01(jPost) * (1f - Mathf.Clamp01(land));

        // ---------------- K7 -> K8 -> K9 landing absorb (spec section 3.2, measured table section 2) ----------------
        // C-J2 RULED (fold-in step 11): named runtime parameter, Raymond default 0.16 s; set once by SkiViewGame.W3ApplyCJ2 from
        // -w3_cj2_absorb_peak_s / SKIVIEW_W3_CJ2_ABSORB_PEAK_S and logged on the "[SkiView] foldin w3" line. Clamped to the closed band 0.12-0.20 s
        // (blake/wave23-pose-qa/RULING-C-J2-landing-absorb.md, md5 a2d2654ba368be94e7f3fcaca3853167). Gate: peak 0.12-0.20, upright 0.44±0.08, dip <=0.60, hips above knees.
        public const float AbsorbPeakDefaultS = 0.16f; // [MEASURED band 0.12-0.20] deepest compression (Bradstreet L5 12.52 s)
        public const float AbsorbPeakMinS = 0.12f, AbsorbPeakMaxS = 0.20f;     // [MEASURED] K8 band
        public static float AbsorbPeakS { get; private set; } = AbsorbPeakDefaultS;
        public static float SetAbsorbPeakS(float s) { AbsorbPeakS = float.IsNaN(s) ? AbsorbPeakDefaultS : Mathf.Clamp(s, AbsorbPeakMinS, AbsorbPeakMaxS); return AbsorbPeakS; }
        public const float AbsorbUprightS = 0.44f;     // [MEASURED] K9 upright ~0.44 s (Bradstreet L5 12.80 s)
        public const float AbsorbSpanMinS = 0.36f - 0.08f, AbsorbSpanMaxS = 0.40f + 0.08f;   // [MEASURED] 0.36-0.40 +-0.08 s
        public const float LandingToRideOutS = 0.46f;  // spec 3.2 "JPhase.Landing -> RideOut at jT >= 0.46 s" (live: > 0.6 s)
        public const float LegacyLandingToRideOutS = 0.6f;   // [MAIN-ONLY LIVE main Jump.cs:464] (store OFF: PoseTbl lp.landRecoverSec, Jump.cs:791)

        /// <summary>[MAIN-ONLY LIVE main Jump.cs:462] symmetric absorb (peak 0.25 s) - kept for the switch-off parity tests. The store OFF landing is
        /// PoseTbl-driven (Jump.cs:771-777); SkierPoses.cs is not in the store tree, so its curve is not mirrored here (Q-RAY-J3 open item).</summary>
        public static float AbsorbLegacy(float jT) => Mathf.Sin(Mathf.Clamp01(jT / 0.5f) * Mathf.PI);

        static float Ease01(float x) => Mathf.SmoothStep(0f, 1f, x);   // Unity SmoothStep clamps x to 0..1 (Hermite 3x^2-2x^3)

        /// <summary>Asymmetric absorb 0..1: compression SmoothStep to the 0.16 s peak, rebound SmoothStep back to 0 at 0.44 s.</summary>
        public static float Absorb(float jT)
        {
            if (jT <= 0f) return 0f;
            if (jT < AbsorbPeakS) return Ease01(jT / AbsorbPeakS);
            return 1f - Ease01((jT - AbsorbPeakS) / (AbsorbUprightS - AbsorbPeakS));
        }

        public const float HeavyVzLo = 4.5f, HeavyVzHi = 8.5f;   // [DESIGN TARGET] centred on SkiAudio HeavyLanding 7.0 m/s
        public const float MinCrouchLight = 0.62f, MinCrouchHeavy = 0.48f;   // [DESIGN TARGET] spec 3.2
        public const float BlakeLandingDipMax = 0.60f;  // [BLAKE GATE] PM-JMP-01 "Landing dip (<= 0.60)" - caps MinCrouchLight (conflict C-J3)
        public const float RideOutCrouch = 0.80f;       // [MAIN-ONLY LIVE main Jump.cs:463] Lerp(0.80, .., absorb = 0) = ride-out stance (store: PoseTbl approachKnee, Jump.cs:773)

        /// <summary>Deepest K8 crouch for touchdown sink speed vz (m/s): light 0.62 -> heavy 0.48, capped at Blake's 0.60 dip.</summary>
        public static float LandingMinCrouch(float vz)
            => Mathf.Min(Mathf.Lerp(MinCrouchLight, MinCrouchHeavy, Mathf.InverseLerp(HeavyVzLo, HeavyVzHi, vz)), BlakeLandingDipMax);

        /// <summary>Landing crouch: 0.86 (K7 contact) -> min (K8) on compression, min -> 0.80 ride-out stance on rebound (K9).
        /// Continuous at the peak (both branches = min) and at 0.44 s (= live ride-out 0.80).</summary>
        public static float LandingCrouch(float jT, float vz)
        {
            float m = LandingMinCrouch(vz), a = Absorb(jT);
            return Mathf.Lerp(jT < AbsorbPeakS ? K7ContactCrouch : RideOutCrouch, m, a);
        }

        /// <summary>Per-frame landing crouch: the frame whose interval (jPrev, jT] contains the absorb peak outputs the exact
        /// minimum, so a discrete frame clock can never step over Blake's PM-JMP-01 dip (no new tuning number).</summary>
        public static float LandingCrouchFrame(float jPrev, float jT, float vz)
            => (jPrev < AbsorbPeakS && jT >= AbsorbPeakS) ? LandingMinCrouch(vz) : LandingCrouch(jT, vz);

        /// <summary>Landing trunk pitch: [LIVE] Jump.cs:463 shape 10 deg x absorb, on the new curve.</summary>
        public static float LandingPitchDeg(float jT) => 10f * Absorb(jT);

        // ---------------- rig geometry (SkierRig two-bone leg: hip-ankle distance = crouch x (thigh + shin)) ----------------
        /// <summary>Internal knee angle (180 = straight) for a crouch fraction, law of cosines on the SkierRig two-bone leg.</summary>
        public static float KneeDegFromCrouch(float crouch, float thigh, float shin)
        {
            float c = Mathf.Clamp01(crouch) * (thigh + shin);
            float cos = (thigh * thigh + shin * shin - c * c) / (2f * thigh * shin);
            return Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>Hip height minus knee height along the ankle->hip line (m). K8 "hips MUST stay above knees" iff &gt; 0.</summary>
        public static float HipAboveKneeM(float crouch, float thigh, float shin)
        {
            float c = Mathf.Max(1e-4f, Mathf.Clamp01(crouch) * (thigh + shin));
            float kneeAlong = (shin * shin - thigh * thigh + c * c) / (2f * c);   // knee projected on the ankle->hip line
            return c - kneeAlong;
        }

        // ---------------- touchdown release / crash matrix (spec section 4) ----------------
        public enum Tier : byte { CleanRideOut = 0, HeavySlamRideOut = 1, FellBack = 2, OutTheFront = 3 }
        public const float PitchOtfDeg = 2f, PitchBackDeg = 16.5f;  // [LIVE store] Jump.cs:734 "skiPitchFly < 2f || skiPitchFly > 16.5f" (main :429 was 16; Q-RAY-J3 re-mirror keeps the live fall decision)
        public const float CleanLoDeg = 4f, CleanHiDeg = 14f;       // spec section 4 clean band
        public const float HeavyVz = 7f;                            // [LIVE store] SkiAudio.cs:563 HeavyLanding (main :403)
        public const float CornerVz = 8.5f;                         // [DESIGN TARGET] combined-severity corner band

        /// <summary>Outcome tier from touchdown ski pitch (deg) and sink speed vz = -jVel.y (m/s). corners = the spec's 8.5 m/s
        /// corner falls (switch w3_jump_release_corners, default OFF: Blake PM-JMP-02 grades 2-16 deg as no-fall, conflict C-J4).</summary>
        public static Tier ReleaseTier(float pitch, float vz, bool corners)
        {
            if (pitch < PitchOtfDeg) return Tier.OutTheFront;
            if (pitch > PitchBackDeg) return Tier.FellBack;
            if (corners && vz > CornerVz)
            {
                if (pitch < CleanLoDeg) return Tier.OutTheFront;
                if (pitch > CleanHiDeg) return Tier.FellBack;
            }
            bool clean = pitch >= CleanLoDeg && pitch <= CleanHiDeg && vz <= HeavyVz;
            return clean ? Tier.CleanRideOut : Tier.HeavySlamRideOut;
        }

        public static bool IsFall(Tier t) => t >= Tier.FellBack;

        /// <summary>[LIVE] Jump.cs:430 banner / sim.Fall strings.</summary>
        public static string FallWhy(Tier t) => t == Tier.OutTheFront ? "OUT THE FRONT" : t == Tier.FellBack ? "FELL BACK" : "";

        /// <summary>Per-ski release schedule after a crash: delay (s after impact) per ski, &lt; 0 = stays bound; hop height (m).
        /// Ski A = rear/outside ski (the one that pops first), ski B = the other.</summary>
        public struct Release { public float delayA, delayB, hopA, hopB; }
        public const float LegacyHopA = 1.4f, LegacyHopB = 0.5f;    // [LIVE store] Jump.cs:979 (main :596)
        public const float BackPopA = 0.08f, BackPopB = 0.35f, BackPopBVz = 7.5f;   // spec 4 FELL BACK row [DESIGN TARGET for 7.5]
        public const float OtfSlowDelay = 0.15f, OtfFastDelay = 0.04f, OtfFastVz = 6f, OtfHopMax = 2.0f;   // spec 4 OTF row

        public static Release SkiRelease(Tier t, float vz)
        {
            var r = new Release { delayA = -1f, delayB = -1f, hopA = LegacyHopA, hopB = LegacyHopB };
            if (t == Tier.FellBack) { r.delayA = BackPopA; r.delayB = vz > BackPopBVz ? BackPopB : -1f; return r; }
            if (t != Tier.OutTheFront) return r;
            bool fast = vz >= OtfFastVz;
            r.delayA = r.delayB = fast ? OtfFastDelay : OtfSlowDelay;
            if (fast) r.hopA = Mathf.Clamp(LegacyHopA * vz / HeavyVz, LegacyHopA, OtfHopMax);   // "high hop 1.4-2.0 m scaled by vz/7"
            return r;
        }

        // ---------------- touchdown spray & camera shock (spec section 5) ----------------
        public const float ShockVzRef = 6.5f, ShockMin = 0.6f, ShockMax = 1.8f;   // spec 5.1
        public static float Shock(float vz) => Mathf.Clamp(vz / ShockVzRef, ShockMin, ShockMax);
        /// <summary>Scaled particle count (spec 5.2: round(n x shock)); SkiViewQuality.Spray is applied by the caller as today.</summary>
        public static int BurstCount(int n, float shock) => Mathf.RoundToInt(n * shock);
        public static float SheetSpeedScale(float shock) => 0.85f + 0.35f * shock;   // spec 5.2 crashSheet outward speed
        public static float SplashWeight(float shock) => LiveRingW * shock;           // spec 5.2 splash[5] x shock, on the live (store) ring weight
        // Q-RAY-J2 (store port): spec 5.2 scales the LIVE static touchdown burst ("Replaces static burst counts at SkiViewGame.Jump.cs:443-446":
        // round(85 x shock) etc. were main's live 85 / 260 / 32). The store OFF path is 110 / 290 / 38 with ring 0.85, so the base is the store
        // line and ON == OFF at the reference sink (shock 1.0 at ShockVzRef 6.5 m/s, spec 5.1). [LIVE store] Jump.cs:749-752.
        public const int LiveSheetN = 110, LiveDropsN = 290, LiveMistN = 38;   // [LIVE store] Jump.cs:750 / 751 / 752 (main 85 / 260 / 32)
        public const float LiveRingW = 0.85f;                                  // [LIVE store] Jump.cs:749 splash[5] weight (main 0.75)
        /// <summary>Sustained K8 spray: edge boost +0.55 x absorb x shock during JPhase.Landing (spec 5.2).</summary>
        public static float SprayEdgeBoost(float absorb, float shock) => 0.55f * Mathf.Clamp01(absorb) * shock;

        public const float CamShakeMinM = 0.06f, CamShakeMaxM = 0.14f, CamShakeS = 0.25f;   // spec 5.3
        public const float CamFovPerShock = 2f, CamFovS = 0.35f;                            // spec 5.3
        /// <summary>Vertical camera-look offset (m, negative = down) t s after impact. Spec gives amplitude + damping time only;
        /// the single quadratic-decay dip (no oscillation frequency, zero roll) is the [DESIGN TARGET] shape.</summary>
        public static float CamShakeY(float t, float shock)
        {
            if (t < 0f || t >= CamShakeS) return 0f;
            float amp = Mathf.Lerp(CamShakeMinM, CamShakeMaxM, Mathf.InverseLerp(ShockMin, ShockMax, shock));
            float k = 1f - t / CamShakeS;
            return -amp * k * k;
        }
        /// <summary>FOV punch (deg) t s after impact: +2 x shock damped over 0.35 s (same decay shape).</summary>
        public static float CamFovPunch(float t, float shock)
        {
            if (t < 0f || t >= CamFovS) return 0f;
            float k = 1f - t / CamFovS;
            return CamFovPerShock * shock * k * k;
        }
    }
}
