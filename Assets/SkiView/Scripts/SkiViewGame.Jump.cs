using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Tournament Water-Ski Jump (3-pass round, 2 jump skis, helmet, 23 m rope):
    ///   - Instant jump-lane approach start on Pass 1, Pass 2 &amp; Pass 3 (zero 80s wrong-way dock cruise)
    ///   - Active A/D player counter-cut &amp; double-wake whip physics + Space CUT / POP timing gauge
    ///   - Calibrated 2.55+ m/s ramp lip pop &amp; aerodynamic V-ski flight (165-238 ft pro jumps) + W/S air pitch trim
    ///   - Unobstructed over-water chase/side flight camera (never blocked by shore trees)
    /// Preserves exact serialized field layout for 10-lake baked scene compatibility.
    /// </summary>
    public partial class SkiViewGame
    {
        public enum JPhase { None, Approach, Ramp, Flight, Landing, RideOut }
        [Header("Jump (pass 13)")]
        public bool jumpMode;
        public bool jumpOnly;
        public bool rampJumpModeOnly;
        public Vector2[] playBox;
        bool boxWarned;

        public float OutsidePlayBox(Vector3 p)
        {
            if (playBox == null || playBox.Length < 3) return 0f;
            Vector2 c = Vector2.zero; foreach (var q in playBox) c += q; c /= playBox.Length;
            float o = 0f; Vector2 pp = new Vector2(p.x, p.z);
            for (int i = 0; i < playBox.Length; i++)
            {
                Vector2 a = playBox[i], b = playBox[(i + 1) % playBox.Length], e = (b - a).normalized, n = new Vector2(e.y, -e.x);
                if (Vector2.Dot(c - a, n) > 0) n = -n;
                o = Mathf.Max(o, Vector2.Dot(pp - a, n));
            }
            return o;
        }

        void PlayBoxWall(float dt)
        {
            float o = OutsidePlayBox(skierPos);
            if (o <= 0f) { boxWarned = false; return; }
            float k = Mathf.Min(o, 12f) * 0.35f;
            sim.theta *= Mathf.Exp(-k * dt); sim.omega *= Mathf.Exp(-k * 1.5f * dt);
            if (!boxWarned) { banner = "EDGE OF THE SKI AREA"; bannerT = 1.6f; boxWarned = true; }
        }

        public bool jumpCrashNext;
        public Transform jumpSkiL, jumpSkiR;
        public GameObject helmet;
        public SkiSpray jumpSprayL, jumpSprayR;
        public float jumpSkiAnkleZ = 0.95f, jumpStanceHalf = JUMP_STANCE_HALF;
        public float jumpRopeM = 23f, jumpBoatKmh = 54f, jumpPopTau = 0.86f, jumpPopDv = 2.60f, jumpClA = 0.56f, jumpCdA = 0.25f;
        public JPhase jphase = JPhase.None;
        public float jumpCutAt = float.NaN, jumpPopAt = float.NaN;   // NaN = not scripted. Exact 0 is also not scripted (see JumpMarkOverrides).
        public bool jumpCam = true; public static bool jumpDebug = false;
        /// <summary>jump-control-20261110 v2: OFF by default. A pass flown with this ON (or with autopilot, or on capture marks) is ASSISTED:
        /// it shows its distance but never counts toward JumpBest (the round's "longest of 3") or Challenge Mode (see jumpPassAssisted). ON = the old scripted approach (Hermite JKEYS
        /// path, auto-cut at ASSIST_CUT, arrival forced onto the ramp toe at runT 0 and the ramp-width clamp). Autopilot and capture marks
        /// (jumpCutAt) still use the scripted path so existing captures and SkiViewJumpWebGLTest are unchanged.</summary>
        [Tooltip("Jump approach assist (scripted cut). Off = the player steers the whole approach. Assisted passes show as ASSISTED and are never scored.")]
        public bool jumpAssist = false;
        // Player-steered approach: rope-angle dynamics on the jump rope circle. TUNING PLACEHOLDERS (no source gives these coefficients);
        // see /workspace/skiview-qa/raymond/jump-control-20261110/README-v2.md for the sourced behaviour each one is meant to produce.
        // v2 retune (tools/player_model_v2.py): at 54 km/h a later, harder cut inside the hit window arrives FASTER (21.5 -> 25.1 m/s)
        // at a steeper crossing angle (10.9 -> 21.9 deg) with a narrower miss window, as Dodd describes; easing off in the wakes still costs speed.
        const float JA_EDGE_ACC_DEG = 14f;      // deg/s^2 of rope-angle acceleration at full edge load (placeholder)
        const float JA_EDGE_RISE_S = 0.08f;     // seconds to build from flat ski to full edge load (placeholder). jumptrick-211: was 0.45 s, which cost 433 ms
                                                //   from released keys while a direct A->D switch was instant; 0.08 s makes both feel the same (LAG-TRACE stage 2a)
        const float JA_DRAG = 0.5f;             // 1/s damping of the swing rate (placeholder)
        const float JA_ROPE_RESTORE_DEG = 14f;  // deg/s^2 * sin(phi): the boat pulls a flat ski back in behind it; on the far side this is the
                                                //   "slingshot" pull toward the wake line, so a wider, longer-held position stores more swing (placeholder)
        const float JA_MAX_RATE_DEG = 60f;      // deg/s swing-rate hard cap, only a safety bound in v2 (placeholder)
        const float JA_SLING_K = 0.6f;          // extra edge-toward acceleration share for a fully charged far-side hold (placeholder)
        const float JA_SLING_CHARGE_S = 3.2f;   // seconds of holding width on the far side (edge away, past JA_FAR_SIDE_DEG) to fully charge (placeholder)
        const float JA_MAX_PHI_DEG = 80f;       // max width on the rope circle, "up alongside the boat" (placeholder)
        const float JA_FAR_SIDE_DEG = 12f;      // past this on the far side the next edge toward the ramp counts as the cut (placeholder)
        const float JA_WAKE_BAND_DEG = 9f;      // |phi| band treated as "between the wakes" (placeholder)
        const float JA_EASE_OFF_CAP = 0.82f;    // easing off the edge in the wakes caps the swing rate at this fraction (placeholder)
        const float JA_FALL_CROSS_DEG = 32f;    // crossing angle to the ramp axis above this = crash (placeholder; existing distance penalty starts at 20)
        const float JA_BALK_RUNT = 2.5f;        // seconds past the planned arrival with no ramp contact = balk (placeholder)
        bool jaPlayer, jaEasedOff, jaWasFar; float jaPhi, jaRate, jaEdge, jaSling;
        // jumptrick-211 (visual only; the rope-angle physics, crash and hit rules are unchanged): on the player approach the body leans and the
        // ski yaws from the commanded edge, so the cut shows before the path bends. TUNING PLACEHOLDERS, see jump-trick-refine-20261112/patch/README.md.
        const float JA_YAW_LEAD_DEG = 6f;       // ski points this far inside the path at full edge load (carving attack angle)
        const float JA_LEAN_TAU_S = 0.06f;      // visual lean time constant on the approach (was the shared 0.18 s)
        const float JA_LEAN_RATE_DEG = 600f;    // visual lean rate cap on the approach (was the shared 240 deg/s)
        float jaLoad211;                        // signed edge load of the last step: + = toward the ramp side
        /// <summary>jumptrick-211: true only on the player-steered jump approach. False in slalom and trick, so the shared lean/rotation code
        /// in ApplyVisuals takes its original path there.</summary>
        bool JaLeadVisual211 => mode == Mode.Jump && jphase == JPhase.Approach && jaPlayer;
        /// <summary>+1 when the ramp side of the boat is to the skier's right.</summary>
        float JaRampRight211(Vector3 face) => Vector3.Dot(Vector3.Cross(Vector3.up, face), SideOfBoat()) >= 0f ? 1f : -1f;
        /// <summary>jumptrick-211: lean target led by the commanded edge. While an edge is set the body never leans against it; the force-balance
        /// lean (rope pull + turn) still wins when it is larger on the same side.</summary>
        float JaLeadLean211(float physLean, Vector3 face, float cap)
        {
            if (Mathf.Abs(jaLoad211) < 0.05f) return physLean;
            float lead = JaRampRight211(face) * jaLoad211 * cap;
            return (physLean * lead > 0f && Mathf.Abs(physLean) > Mathf.Abs(lead)) ? physLean : lead;
        }
        /// <summary>jumptrick-211: rendered facing = path direction turned JA_YAW_LEAD_DEG x load toward the edged side.</summary>
        Vector3 JaLeadFace211(Vector3 face) => Quaternion.AngleAxis(JaRampRight211(face) * jaLoad211 * JA_YAW_LEAD_DEG, Vector3.up) * face;

        // jumptrick-210b (c) SPEC C-1: from the cut input to the ramp, the v3f approach camera leaves the skier->ramp line by JA_CAM_CUT_SWING_DEG
        // toward the INSIDE of the cut (the ramp side of the boat), blended in with a smoothstep over JA_CAM_SWING_S. tools/framing_210b.py: from the
        // inside the view runs closer to the new heading during the turn, so a 3 deg heading change turns the ski further on screen than on the line
        // or from the outside (the outside shows a longer ski but a smaller on-screen turn). FitJumpApproach still frames the ramp and the skier.
        // Negative = outside. TUNING PLACEHOLDERS (range 10-15 deg), see jump-trick-refine-20261112/patch/README-210b.md.
        const float JA_CAM_CUT_SWING_DEG = 12f;
        const float JA_CAM_SWING_S = 0.8f;      // smoothstep blend time (peak swing rate 1.5 x 12 / 0.8 = 22.5 deg/s about the skier)
        bool jaCamSwingOn210b; float jaCamSwingU210b;
        void JaCamSwingStep210b(float dt)
        {
            if (!jMissed && (cutOn || (jaPlayer && jaWasFar && jaLoad211 > 0.5f))) jaCamSwingOn210b = true;   // latched from the cut input
            if (jMissed) jaCamSwingOn210b = false;
            jaCamSwingU210b = Mathf.MoveTowards(jaCamSwingU210b, jaCamSwingOn210b ? 1f : 0f, dt / JA_CAM_SWING_S);
        }
        /// <summary>jumptrick-210b: the skier->ramp line used by the v3f approach camera, turned away from the ramp side so the camera
        /// (skierPos - toR * back) sits on the inside of the cut. Unchanged when the swing is off.</summary>
        Vector3 JaCamSwing210b(Vector3 toR)
        {
            float w = Mathf.SmoothStep(0f, 1f, jaCamSwingU210b);
            if (w <= 0f) return toR;
            float rampRight = Vector3.Dot(Vector3.Cross(Vector3.up, toR), SideOfBoat()) >= 0f ? 1f : -1f;
            return Quaternion.AngleAxis(-rampRight * JA_CAM_CUT_SWING_DEG * w, Vector3.up) * toR;
        }

        // jumptrick-210b (a): leaving jump or trick mode puts the jump/trick-touched state that slalom reads back to its cold-start value
        // (field initialisers / Init / SkierSim.Recover), so the next slalom round starts as it would after a fresh start. Called only from
        // SetJumpGear(false) / SetTrickGear(false) when that gear was on, so a slalom-only session never reaches it. Inventory and the
        // fields deliberately left alone: patch/README-210b.md (a). JtCam211 has no state (it only reads jumpMode / trickMode).
        void ResetJumpTrickState210b()
        {
            { int evRope = sim != null ? sim.ropeIndex : 0; SkiViewEvents.AbortOpen(SkiViewEventSrc.Jump, evRope); SkiViewEvents.AbortOpen(SkiViewEventSrc.Trick, evRope); SkiViewEvents.AbortOpen(SkiViewEventSrc.Wave3, evRope); }   // SkiViewEvents v2 (observe-only): leaving jump/trick mid-air closes any open Takeoff
            if (mode == Mode.Jump || mode == Mode.Trick) mode = Mode.Turn;
            jphase = JPhase.None; jcActive = false; boatLatOff = 0f;   // boatLatOff: jump-lane boat offset, which JumpBoatAndTrigger applies in every mode
            jaPhi = jaRate = jaEdge = jaSling = 0f; jaEasedOff = jaWasFar = false;   // rope-angle approach, edge load
            jaLoad211 = 0f; trickSteer211 = 0f; jaCamSwingOn210b = false; jaCamSwingU210b = 0f;
            if (sim != null)
            {
                sim.Recover();   // fallen, glide, theta 0.05, omega 0, lean 0, stretch, rwLoad, rwSlack (as SkipToSetup / a challenge launch)
                ropeTarget = SkierSim.ROPE_M[sim.ropeIndex]; sim.ropeM = ropeTarget;   // slalom rope (SetTrickGear(false) left the trick rope)
                PlaceSkier(); skierPrev = skierPos; skierVel = boatFwd * BoatSpeed;
            }
            headPrev = float.NaN; headRate = 0f;   // head-rate filter
            leanRightDeg = 0f; rollLimit = 70f; waterLift125 = 0f; poseLean125 = 0f; leanInbS = 0f;   // body lean / pose smoothers
            latBall125b = 1f; phPrev125b = 0f; flipT125b = 9f; flipOld125b = 1f; ropeSag = 0f; ropeSagVel = 0f; lastRopeT = -1f; sprayUpSet206 = false;
            if (rig != null) rig.ResetSmoothing();
            camVel = Vector3.zero; jfW = 0f;   // camera smoothing state; a zero dir / fov makes each camera hard-snap on its next use, as at a cold start
            bcLook = bcLookVel = bcDir = bcDirVel = Vector3.zero; bcFov = bcFovVel = bcRise = bcRiseVel = 0f;
            fpDir = fpDirVel = ccFwd = ccFwdVel = ccVel = Vector3.zero; fpRoll = fpRollVel = fpEyeY = fpEyeYVel = 0f;
            fpYawFix = fpYawFixVel = fpEdgePitch = fpEdgePitchVel = fpLookDown = fpLookDownVel = fpPitchVel = 0f; fpPitchCur = 24f;
            fpLeanX = fpLeanXVel = fpTilt = fpTiltVel = fpReach = fpReachVel = 0f;
            faceCamOff = faceCamVel = Vector3.zero;
            jcPos = jcPosVel = jcLook = jcLookVel = Vector3.zero; jcFov = jcFovVel = 0f; jcLast = false; camBlend = 1f;
            snapCamNext = true;
        }
        /// <summary>jump-control v2: latched for the current pass when jumpAssist, autopilot or a capture mark (jumpCutAt / jumpPopAt) is on at
        /// StartApproach, or when jumpAssist / autopilot is switched on at any point before EndJumpRun. Such a pass registers as ASSISTED.</summary>
        bool jumpPassAssisted;
        public bool JumpPassAssisted => jumpPassAssisted;
        /// <summary>ASSISTED passes in the current round (never in JumpBest).</summary>
        public int JumpAssistedCount { get; private set; }
        bool PlayerApproach => !jumpAssist && !autopilot && !JumpMarkOverrides(jumpCutAt);
        /// <summary>+1 = edge toward the ramp side of the boat, -1 = away. Screen-relative: the key / screen half on the ramp's side of the
        /// view edges toward the ramp, whichever camera is on (steerInput +1 = A / Left / left half, SkiViewGame.cs ReadInputAndStep).</summary>
        float JumpEdgeIn()
        {
            if (Mathf.Abs(steerInput) < 0.05f) return 0f;
            Vector3 camR = cam != null ? cam.transform.right : Vector3.Cross(Vector3.up, boatFwd); camR.y = 0f;
            float rampOnScreenRight = Vector3.Dot(camR, SideOfBoat()) >= 0f ? 1f : -1f;
            return -steerInput * rampOnScreenRight;
        }

        public float JumpCutT { get; private set; } = float.NaN;
        public float JumpPopT { get; private set; } = -1f;
        public float JumpCrossDeg { get; private set; }
        public float JumpToeSpeed { get; private set; }
        public float JumpLandLat { get; private set; }
        public string JumpResult { get; private set; } = "";
        bool jumpPress, cutOn, jMissed; Vector3 cutA, cutB; float landPitchWant = 7.5f, popDv;
        public const float CUT_OPEN = -6.4f, CUT_LATE = -2.6f, AUTO_CUT = -4.15f, AUTO_POP = 0.87f;
        public float JumpRampTau => rampLenOut > 0f ? Mathf.Clamp01(rampS / rampLenOut) : 0f;

        public void JumpPress() { if (mode == Mode.Jump) jumpPress = true; }
        public void JumpArm() { if (jumpMode) cutArmed = true; }
        bool cutArmed; const float ASSIST_CUT = -3.85f;
        JPhase jumpLogPhase; bool jumpLogCut, jumpLogMiss; float jumpLogNext = -1f;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        struct FloatBits { [System.Runtime.InteropServices.FieldOffset(0)] public float f; [System.Runtime.InteropServices.FieldOffset(0)] public uint u; }
        /// <summary>A capture time replaces the player and the assist. Serialized NaN can load as 0 on WebGL, and 0 is past the cut window, so 0 and non-finite values stay unset.</summary>
        public static bool JumpMarkOverrides(float mark)
        {
            uint bits = new FloatBits { f = mark }.u;
            if ((bits & 0x7F800000u) == 0x7F800000u) return false;
            return mark != 0f;
        }
        public static bool WantJumpCut(ref bool cutArmed, float runT, float jumpCutAt, bool autopilot, bool playerDown, bool alreadyCut)
        {
            if (alreadyCut) return false;
            bool press = playerDown;
            if (press && runT < CUT_OPEN) { cutArmed = true; press = false; }
            if (cutArmed && runT >= AUTO_CUT) press = true;
            if (JumpMarkOverrides(jumpCutAt)) press = runT >= jumpCutAt;
            else if (autopilot) press = runT >= AUTO_CUT;
            else if (runT >= ASSIST_CUT) press = true;
            return press && runT >= CUT_OPEN && runT < CUT_LATE;
        }
        public float JumpT => jT;
        public float JumpRunT => runT;
        public float JumpDistance { get; private set; }
        public float JumpLipSpeed { get; private set; }
        public float JumpAirTime { get; private set; }
        public float JumpApex { get; private set; }
        public Vector3 JumpTouchdown { get; private set; }
        public bool JumpGearOn { get; private set; }

        public const int JUMP_PASSES = 3;
        public struct JumpPassRec { public string kind; public float dist; }
        readonly JumpPassRec[] jumpRound = new JumpPassRec[JUMP_PASSES];
        public int JumpPassCount { get; private set; }
        public float JumpBest { get; private set; }
        public bool JumpResultsOpen { get; private set; }
        public IReadOnlyList<JumpPassRec> JumpRoundLog => jumpRound;
        public float RampProgress => rampLenOut > 0f ? rampS / rampLenOut : 0f;
        public Vector3 JumpSide => jSide;
        public Vector3 JumpVel => jVel;

        [System.NonSerialized] float jumpCounterBonus;
        [System.NonSerialized] float jumpAirTrimDeg;

        const float KM = 82f, RHO = 1.2f, MU = 0.026f, ROPE_K = 4000f, ARM = 0.6f;
        static readonly Vector3[] JKEYS = { new Vector3(-11f, 0f, 0f), new Vector3(-7.8f, 36f, 0f), new Vector3(-5.9f, 5f, -22f), new Vector3(-4.3f, -35f, 0f), new Vector3(0f, 42f, 15.5f) };
        Vector3[] jkeys;
        float jT, runT, jR, popDvApplied, jPost, rampS, rampV, rampLat, rampLatV, landT, skiPitchFly, flyMaxY;
        bool popped, jCrash;
        Vector3 jPos, jVel, jSide, jLip, jAxis, jRight, jToe, jFwd;
        float boatLatOff, boatLatTarget, jT0Along;
        float lipVisualTip125;   // r6b7 J1
        float jumpCrouch = -1f, jumpPitch = 0f, jumpHandleIn = 0f, jumpTip = 4f, jumpVYaw = 0f, jumpSink = 0.03f, jumpVisualTip = 4f;
        SkierPoses PoseTbl => rig != null && rig.poses != null ? rig.poses : new SkierPoses();

        Vector3 SideOfBoat() { Vector3 r = Vector3.Cross(Vector3.up, boatFwd).normalized; return Vector3.Dot(r, jSide) >= 0f ? r : -r; }
        float RampSinA => Mathf.Clamp(RampRatio, 0.05f, 0.5f);

        public void SetJumpGear(bool on)
        {
            bool wasOn210b = JumpGearOn;   // jumptrick-210b
            JumpGearOn = on;
            if (on) { NormalizeJumpGear(); ChallengeCancel(); }
            if (on && trickMode) { trickMode = false; SetTrickGear(false); }
            if (ski != null) ski.gameObject.SetActive(!on);
            if (jumpSkiL != null) jumpSkiL.gameObject.SetActive(on);
            if (jumpSkiR != null) jumpSkiR.gameObject.SetActive(on);
            if (on) ApplyJumpSkis();
            if (helmet != null) helmet.SetActive(on && !Helmet125Ready);
            if (jumpCourse != null) jumpCourse.SetActive(on);
            SetHair125(on); SetGear125(on);
            if (rampJumpModeOnly && jumpRamp != null) jumpRamp.gameObject.SetActive(on);
            if (rig != null) { rig.jumpOn = on; rig.jumpBootL = on && jumpSkiL != null ? jumpSkiL.Find("Boot") : null; rig.jumpBootR = on && jumpSkiR != null ? jumpSkiR.Find("Boot") : null; }
            ropeTarget = on ? jumpRopeM : SkierSim.ROPE_M[sim.ropeIndex];
            SkiAudio.Instance?.TournamentJumpAmbience(on);
            if (wasOn210b && !on) ResetJumpTrickState210b();   // jumptrick-210b (a): leaving jump mode
        }

        static float RopeHorizFor(float ropeM) { float dy = SkierSim.PYLON_Y - SkierSim.HANDLE_Y; return Mathf.Sqrt(ropeM * ropeM - dy * dy); }
        static float RopeMForRadius(float radius) { float h = radius - SkierSim.ARM_REACH, dy = SkierSim.PYLON_Y - SkierSim.HANDLE_Y; return Mathf.Sqrt(h * h + dy * dy); }

        void JumpGeometry()
        {
            if (jumpRamp == null) return;
            jFwd = path.CourseFwd(jumpDir);
            jLip = jumpRamp.position; jLip.y = 0f;
            Vector3 lat = jLip - jFwd * Vector3.Dot(jLip, jFwd); jSide = lat.normalized;
            jAxis = jumpRamp.forward; jAxis.y = 0f; jAxis.Normalize(); jRight = Vector3.Cross(Vector3.up, jAxis);
            float cosA = Mathf.Sqrt(1f - RampSinA * RampSinA);
            jToe = jLip - jAxis * (rampLenOut * cosA);
            boatLatTarget = lat.magnitude - 17f;
            jR = RopeHorizFor(jumpRopeM) + SkierSim.ARM_REACH;
        }

        public void ResetJumpRound()
        {
            JumpPassCount = 0; JumpBest = 0f; JumpResultsOpen = false; JumpAssistedCount = 0;
            for (int i = 0; i < JUMP_PASSES; i++) jumpRound[i] = default;
        }

        public void CloseJumpResults() { JumpResultsOpen = false; }

        /// <summary>Starts a fresh 3-pass jump round and immediately places Pass 1 in the jump-lane approach at full speed!</summary>
        public void BeginJumpRound()
        {
            if (!inited) Init();
            ChallengeCancel();
            if (!jumpMode) { jumpMode = true; SetJumpGear(true); }
            bool femaleJ = AthleteIdx >= 0 && Athletes[AthleteIdx].female;
            jumpBoatKmh = DivisionJumpKmh(femaleJ, SetupJumpKmhIdx);   // skis-runsetup: JUMP_DIVISIONS table (Open Women 54 km/h)
            rampHeight = DivisionRampM(femaleJ, SetupJumpRampIdx);     // Open Women ramp capped at 1.65 m
            FixRampVisualHeight();   // jump-control v2: ramp visuals scaled about the waterline to the physics rampHeight
            jumpRopeM = 23f;
            ResetJumpRound();
            JumpGeometry();
            if (sim != null) { sim.ropeM = jumpRopeM; ropeTarget = jumpRopeM; }
            ApplySki(SetupSki);
            if (jumpRamp != null) BeginJumpRun(false);
            AccountsJumpBegin();   // hold item 11
        }

        void RegisterJumpPass(string kind, float dist)
        {
            if (JumpPassCount >= JUMP_PASSES) return;
            jumpRound[JumpPassCount] = new JumpPassRec { kind = kind, dist = dist };
            if (kind == "SCORED" && dist > JumpBest) JumpBest = dist;   // ASSISTED / BALK / FALL never reach JumpBest
            if (kind == "ASSISTED") JumpAssistedCount++;
            JumpPassCount++;
            passes = JumpPassCount;
            AccountsJumpPass(kind, dist);   // hold item 11
            if (JumpPassCount >= JUMP_PASSES)
            {
                AccountsJumpEnd();   // hold item 11: submit the round
                JumpResultsOpen = true;
                banner = JumpBest <= 0f && JumpAssistedCount > 0 ? "JUMP ROUND COMPLETE · ASSISTED · NOT SCORED"
                    : SkiView.UI.SkiViewUI.Kmh
                    ? $"JUMP ROUND COMPLETE · BEST {JumpBest:0.0} m"
                    : $"JUMP ROUND COMPLETE · BEST {Mathf.FloorToInt(JumpBest / 0.3048f + 0.5f)} ft";
                bannerT = 4f;
            }
        }

        public string JumpResultsSummary()
        {
            var sb = new System.Text.StringBuilder();
            bool kmh = SkiView.UI.SkiViewUI.Kmh;
            for (int i = 0; i < JumpPassCount; i++)
            {
                var r = jumpRound[i];
                bool best = r.kind == "SCORED" && r.dist >= JumpBest - 0.01f && JumpBest > 0f;
                string line;
                if (r.kind == "BALK") line = $"Pass {i + 1}: — Balk";
                else if (r.kind == "FALL") line = $"Pass {i + 1}: — Fall";
                else if (r.kind == "ASSISTED")
                {
                    int fa = Mathf.FloorToInt(r.dist / 0.3048f + 0.5f);
                    line = (kmh ? $"Pass {i + 1}: {r.dist:0.0} m / {fa} ft" : $"Pass {i + 1}: {fa} ft / {r.dist:0.0} m") + "  — ASSISTED (unscored)";
                }
                else
                {
                    int ft = Mathf.FloorToInt(r.dist / 0.3048f + 0.5f);
                    line = kmh ? $"Pass {i + 1}: {r.dist:0.0} m / {ft} ft" : $"Pass {i + 1}: {ft} ft / {r.dist:0.0} m";
                    if (best) line += "  Best";
                }
                if (i > 0) sb.Append('\n');
                sb.Append(line);
            }
            return sb.ToString();
        }

        public string JumpDistFmt(float m)
        {
            int ft = Mathf.FloorToInt(m / 0.3048f + 0.5f);
            return SkiView.UI.SkiViewUI.Kmh ? $"{m:0.0} m · {ft} ft" : $"{ft} ft · {m:0.0} m";
        }

        /// <summary>Places the boat directly in the jump lane 10.6 s before the ramp at full speed and starts the 3/4 counter-cut approach.</summary>
        public void BeginJumpRun(bool crash = false)
        {
            if (!inited) Init();
            if (jumpRamp == null) return;
            SetJumpGear(true);
            jumpMode = true; jumpCrashNext = crash;
            JumpGeometry();
            float vb = jumpBoatKmh / 3.6f;
            float startAlong = PlanT0Along() - vb * 10.6f;
            passDir = jumpDir;
            boatS = path.FindS(jumpDir, startAlong);
            boatLatOff = boatLatTarget;
            boatPos = path.Position(boatS) + jSide * boatLatOff;
            boatFwd = path.Tangent(boatS);
            prevHeading = Heading(boatFwd);
            sim.Recover();
            sim.ropeM = jumpRopeM; sim.theta = 0f; sim.omega = 0f;
            throttle = 1f; actionT = 0f; turnaround = false; skipTurn = false; spinSink = false;
            ropeTarget = sim.ropeM;
            mode = Mode.Turn;
            PlaceSkier();
            skierPrev = skierPos - boatFwd * (vb * FIXED);
            skierVel = boatFwd * vb;
            snapCamNext = true;
            if (rig != null) rig.ResetSmoothing();
            StartApproach();
        }

        float PlanT0Along()
        {
            Vector3 entry = jToe - jSide * 0.5f;
            float latEntry = Vector3.Dot(entry - jFwd * Vector3.Dot(entry, jFwd), jSide) - boatLatTarget;
            float phiToe = Mathf.Asin(Mathf.Clamp(latEntry / jR, -0.95f, 0.95f));
            JKEYS[4].y = phiToe * Mathf.Rad2Deg;
            return Vector3.Dot(entry, jFwd) + PYLON_BACK + jR * Mathf.Cos(phiToe);
        }

        void StartApproach()
        {
            W3JumpReset();   // Wave 3 (w3_jump_*): per-run state only
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewMicroCoach.BeginRun(SkiViewMicroCoach.Discipline.Jump);   // W3-11
#endif
            mode = Mode.Jump; jphase = JPhase.Approach; jT = 0f; popped = false; jCrash = jumpCrashNext;
            JumpDistance = 0f; JumpAirTime = 0f; JumpApex = 0f;
            bool armed = cutArmed; jumpPress = false; cutOn = false; jMissed = false; cutArmed = armed; skipTurn = false;
            JumpCutT = float.NaN; JumpPopT = -1f; popDv = 0f; landPitchWant = 8.0f; JumpResult = ""; jcActive = false;
            jaCamSwingOn210b = false; jaCamSwingU210b = 0f;   // jumptrick-210b (c)
            jumpCounterBonus = 0f; jumpAirTrimDeg = 0f;
            jT0Along = PlanT0Along();
            Vector3 rel = skierPos - Pylon(); rel.y = 0f; Vector3 sd = SideOfBoat();
            float phi0 = Mathf.Asin(Mathf.Clamp(Vector3.Dot(rel, sd) / Mathf.Max(1f, rel.magnitude), -0.95f, 0.95f)) * Mathf.Rad2Deg;
            jkeys = (Vector3[])JKEYS.Clone();
            jkeys[0] = new Vector3(Mathf.Min(RunTime(), -8.6f), phi0, 0f);
            jaPlayer = PlayerApproach; jaPhi = phi0; jaRate = 0f; jaEdge = 0f; jaEasedOff = false; jaWasFar = false; jaSling = 0f;
            jumpPassAssisted = !jaPlayer || JumpMarkOverrides(jumpPopAt) || DeepLinkRun;   // v3b: ?at= runs are ASSISTED; jump-control v2: jumpAssist || autopilot || capture marks -> ASSISTED (unscored)
            int pNum = Mathf.Min(JUMP_PASSES, JumpPassCount + 1);
            banner = jaPlayer ? $"JUMP PASS {pNum}/{JUMP_PASSES} · PULL OUT WIDE · COUNTER-CUT · EDGE THROUGH BOTH WAKES · SPACE TO POP"
                              : $"JUMP PASS {pNum}/{JUMP_PASSES} · ASSISTED (NOT SCORED) · HOLD A COUNTER-CUT · SPACE TO CUT & POP";
            bannerT = 3.2f;
        }

        float RunTime() => (Vector3.Dot(boatPos, jFwd) - jT0Along) / (jumpBoatKmh / 3.6f);

        static float Hermite(Vector3 a, Vector3 b, float t, out float rate)
        {
            float T = Mathf.Max(0.01f, b.x - a.x), u = Mathf.Clamp01((t - a.x) / T);
            float u2 = u * u, u3 = u2 * u;
            float h00 = 2 * u3 - 3 * u2 + 1, h10 = u3 - 2 * u2 + u, h01 = -2 * u3 + 3 * u2, h11 = u3 - u2;
            float p = h00 * a.y + h10 * T * a.z + h01 * b.y + h11 * T * b.z;
            float d00 = 6 * u2 - 6 * u, d10 = 3 * u2 - 4 * u + 1, d01 = -6 * u2 + 6 * u, d11 = 3 * u2 - 2 * u;
            rate = (d00 * a.y + d10 * T * a.z + d01 * b.y + d11 * T * b.z) / T;
            return p;
        }

        float Phi(float t, out float rate)
        {
            if (cutOn && t >= cutB.x) { rate = cutB.z; return cutB.y + rate * (t - cutB.x); }
            if (cutOn && t >= cutA.x) return Hermite(cutA, cutB, t, out rate);
            for (int i = 0; i < 3; i++)
            {
                if (t <= jkeys[i + 1].x)
                {
                    float basePhi = Hermite(jkeys[i], jkeys[i + 1], t, out rate);
                    return basePhi + (i == 2 ? jumpCounterBonus * Mathf.InverseLerp(jkeys[2].x, jkeys[3].x, t) : 0f);
                }
            }
            rate = 0f;
            return jkeys[3].y + jumpCounterBonus;
        }

        void BeginCut(float t)
        {
            float phi = Phi(t, out float rate);
            float toe = jkeys[4].y;
            float avg = (toe - phi) / Mathf.Max(0.5f, -t);
            // Active right/cut lean (steerInput < 0) or wide counter-cut builds stronger whip speed across the double wakes!
            float whipBoost = 1f + Mathf.Clamp01(JumpEdgeIn()) * 0.14f + Mathf.Clamp01(-jumpCounterBonus / 7.5f) * 0.10f;   // jump-control: screen-relative (was -steerInput, mirrored when the ramp is on the boat's left)
            float endRate = Mathf.Clamp(0.88f * avg * whipBoost, 10f, 22.5f);
            cutA = new Vector3(t, phi, rate);
            cutB = new Vector3(0f, toe, endRate);
            cutOn = true;
            if (float.IsNaN(JumpCutT)) SkiViewEvents.Emit(SkiViewEventKind.JumpCut, SkiViewEventSrc.Jump, 0, 0, sim.ropeIndex, -1, 0f);   // SkiViewEvents (observe-only)
            JumpCutT = t;
            banner = "DOUBLE-WAKE CUT · GET READY TO POP ON THE RAMP!";
            bannerT = 2.0f;
        }

        void EnterRamp(float cosA, bool clampToRamp)
        {
            jphase = JPhase.Ramp; jT = 0f;
            Vector3 rel = skierPos - jToe; rampS = Vector3.Dot(rel, jAxis) / cosA; rampLat = Vector3.Dot(rel, jRight);
            Vector3 vh = skierVel; vh.y = 0f;
            rampV = Vector3.Dot(vh, jAxis) / cosA; rampLatV = Vector3.Dot(vh, jRight);
            float hwR = rampWidth * 0.5f - 0.3f;
            if (clampToRamp && Mathf.Abs(rampLat) > hwR) rampLat = Mathf.Clamp(rampLat, -hwR, hwR);
            JumpLipSpeed = vh.magnitude; JumpToeSpeed = vh.magnitude; JumpCrossDeg = Mathf.Abs(Vector3.SignedAngle(jAxis, vh, Vector3.up));
            EmitBurst(crashDrops, skierPos + Vector3.up * 0.1f, 140, skierVel * 0.25f, 1.6f, 1.0f, 3.0f, 0.8f, fxRnd);
            EmitBurst(crashSheet, skierPos, 60, skierVel * 0.1f, 1.2f, 0.6f, 1.8f, 0.7f, fxRnd);
            EmitBurst(crashMist, skierPos + Vector3.up * 0.3f, 25, skierVel * 0.2f, 1.8f, 0.3f, 1.2f, 0.7f, fxRnd);
        }

        /// <summary>jump-control-20261110: the player steers the whole approach. The skier stays on the jump-rope circle around the pylon
        /// (same geometry as the scripted path) but the rope angle phi is integrated from the player's edge: pull out wide on the far side,
        /// counter-cut, then a progressive edge through both wakes. Nothing forces the skier onto the toe: a late or weak cut arrives slower
        /// (shorter jump, from the existing ramp / flight physics), a cut that misses the ramp width is a pass, and a bad angle or an edge
        /// away from the ramp at the toe is a crash. Returns true when the run ended this step.</summary>
        bool JumpPlayerApproach(float dt, float cosA)
        {
            float e = jMissed ? 0f : JumpEdgeIn();
            jaEdge = Mathf.MoveTowards(jaEdge, Mathf.Abs(e), dt / JA_EDGE_RISE_S);             // progressive edge [S1]
            float load = jaEdge * (e > 0f ? 1f : e < 0f ? -1f : 0f);
            jaLoad211 = load;   // jumptrick-211: drives the approach lean / ski yaw (visual only)
            bool inWakes = Mathf.Abs(jaPhi) < JA_WAKE_BAND_DEG;
            if (cutOn && inWakes && jaRate > 0f && e <= 0f) jaEasedOff = true;                   // "do not ease off the edge between the wakes" [S1]
            // v2 slingshot: holding width on the far side (edged away, before the turn) charges jaSling; the edge toward the ramp then pulls
            // harder. Later = longer hold = more charge and a wider swing = more ramp speed [Dodd], at a steeper crossing angle.
            if (!cutOn && jaPhi < -JA_FAR_SIDE_DEG && load < -0.5f) jaSling = Mathf.Min(1f, jaSling + dt / JA_SLING_CHARGE_S);
            float gain = load > 0f ? 1f + JA_SLING_K * jaSling : 1f;
            float acc = load * JA_EDGE_ACC_DEG * gain - JA_DRAG * jaRate - JA_ROPE_RESTORE_DEG * Mathf.Sin(jaPhi * Mathf.Deg2Rad);
            jaRate = Mathf.Clamp(jaRate + acc * dt, -JA_MAX_RATE_DEG, JA_MAX_RATE_DEG);
            if (jaEasedOff && jaRate > 0f) jaRate = Mathf.Min(jaRate, JA_MAX_RATE_DEG * JA_EASE_OFF_CAP);
            jaPhi += jaRate * dt;
            if (Mathf.Abs(jaPhi) >= JA_MAX_PHI_DEG) { jaPhi = Mathf.Sign(jaPhi) * JA_MAX_PHI_DEG; if (jaPhi * jaRate > 0f) jaRate = 0f; }
            if (jaPhi < -JA_FAR_SIDE_DEG) jaWasFar = true;
            if (!cutOn && jaWasFar && load > 0.5f && jaRate > 0f)
            {
                if (float.IsNaN(JumpCutT)) SkiViewEvents.Emit(SkiViewEventKind.JumpCut, SkiViewEventSrc.Jump, 0, 0, sim.ropeIndex, -1, 0f);   // SkiViewEvents (observe-only)
                cutOn = true; JumpCutT = runT;
                banner = "DOUBLE-WAKE CUT · HOLD THE EDGE THROUGH BOTH WAKES"; bannerT = 1.6f;
            }
            float ph = jaPhi * Mathf.Deg2Rad;
            skierPos = Pylon() - boatFwd * (jR * Mathf.Cos(ph)) + SideOfBoat() * (jR * Mathf.Sin(ph)); skierPos.y = 0f;
            skierVel = (skierPos - skierPrev) / dt; UpdateHeadRate(dt);

            var ap = PoseTbl;
            jumpCrouch = SkierPoses.CrouchForKnee(ap.approachKnee); jumpPitch = 0f; jumpTorsoTarget = float.NaN; jumpHandleIn = ap.approachHandleIn;
            jumpTip = ap.approachTip; jumpVisualTip = ap.approachTip; jumpVYaw = 0f; jumpSink = 0.03f;

            if (jMissed) { if (runT > cutB.x + 1.2f) { EndJumpRun(); return true; } return false; }
            Vector3 relT = skierPos - jToe; float alongT = Vector3.Dot(relT, jAxis), latT = Vector3.Dot(relT, jRight);
            if (alongT >= 0f && alongT < rampLenOut)
            {
                if (Mathf.Abs(latT) <= rampWidth * 0.5f)
                {
                    EnterRamp(cosA, false);
                    // a bad angle or skis edged away from the ramp at the toe ("on your heels", "skis behind you") = crash [S1]
                    if (JumpCrossDeg > JA_FALL_CROSS_DEG || load < -0.25f) jCrash = true;
#if SKIVIEW_W3_CLINICS_COACH
                    SkiViewMicroCoach.NoteJumpRampEntry(JumpCrossDeg, load, jaEasedOff, jCrash);   // W3-11
#endif
                    if (jaEasedOff) { banner = "EASED OFF IN THE WAKES · LOST SPEED"; bannerT = 1.4f; }
                    else if (JumpCrossDeg > JA_FALL_CROSS_DEG - 6f && !jCrash) { banner = "LATE & HARD · STEEP CROSSING"; bannerT = 1.2f; }
                    return false;
                }
                MissRamp("MISSED THE RAMP · PASSED"); return false;
            }
            if (runT > JA_BALK_RUNT || alongT >= rampLenOut) MissRamp("NO CUT · BALKED THE RAMP");
            return false;
        }

        void MissRamp(string why)
        {
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewMicroCoach.NoteJumpMiss(why == "NO CUT · BALKED THE RAMP", jaWasFar, cutOn); SetCoach(SkiViewMicroCoach.ResolveJumpMiss(), 4f);   // W3-11
#endif
            jMissed = true; cutOn = true; cutB = new Vector3(runT, 0f, 0f);
            JumpResult = "MISSED"; banner = why; bannerT = 2.6f;
        }

        void PopEffect(float tau, out float dv, out float pitch)
        {
            // Ensure baked scene components with legacy jumpPopDv=0.6 get calibrated 2.60 m/s tournament pop impulse!
            float effPop = Mathf.Max(jumpPopDv, 2.60f);
            if (tau < 0f) { dv = 0.45f; pitch = 6.5f; return; }
            if (tau > 1f) { dv = 0.25f; pitch = -1f; return; }
            if (tau < 0.6f) { dv = effPop * 0.25f; pitch = 7.5f + (0.78f - tau) * 42f; return; }
            if (tau < 0.78f) { dv = effPop * Mathf.Lerp(0.45f, 0.92f, (tau - 0.6f) / 0.18f); pitch = 7.5f + (0.78f - tau) * 24f; return; }
            if (tau <= 0.96f) { dv = effPop * (1.04f - Mathf.Abs(tau - 0.87f) * 1.15f); pitch = 8.2f; return; }
            dv = effPop * 0.82f; pitch = 7.5f - (tau - 0.96f) * 120f;
        }

        void UpdateHeadRate(float dt)
        {
            Vector3 vh = skierVel; vh.y = 0f;
            if (vh.magnitude > 2f)
            {
                float hd = Mathf.Atan2(vh.x, vh.z);
                if (!float.IsNaN(headPrev))
                {
                    float d = Mathf.DeltaAngle(headPrev * Mathf.Rad2Deg, hd * Mathf.Rad2Deg) * Mathf.Deg2Rad / dt;
                    headRate = Mathf.Lerp(headRate, Mathf.Clamp(d, -4f, 4f), 1f - Mathf.Exp(-dt / 0.05f));   // jumptrick-211: 0.12 -> 0.05 s (jump + trick only; slalom has its own filter in SkiViewGame.cs)
                }
                headPrev = hd;
            }
        }

        Vector3 RopeForce(Vector3 p, Vector3 v)
        {
            Vector3 pyl = Pylon() + Vector3.up * SkierSim.PYLON_Y, hand = p + Vector3.up * 0.95f;
            Vector3 d = hand - pyl; float L = d.magnitude; if (L <= jR) return Vector3.zero;
            Vector3 n = d / L; Vector3 vb = boatFwd * (jumpBoatKmh / 3.6f);
            float vr = Vector3.Dot(v - vb, n), c = 2f * Mathf.Sqrt(ROPE_K * KM);
            return -n * Mathf.Max(0f, ROPE_K * (L - jR) + c * vr);
        }

        void JumpStep(float dt)
        {
            jT += dt; runT = RunTime();
            if (jumpAssist || autopilot) jumpPassAssisted = true;   // jump-control v2: switching an assist on mid-pass also makes it ASSISTED
            MaybeJumpLog(); JumpV12Trace();   // JUMP-V12 Dev-only per-step trace (-jumpsimlog), compiled out of Release
#if SKIVIEW_W3_CLINICS_COACH
            if (SkiViewClinicJT.Track) SkiViewClinicJT.TickJump((int)jphase, jaPhi, jaSling, jaWasFar, JumpCutT, jaEasedOff, JumpCrossDeg, JumpToeSpeed, popped, JumpPopT, skiPitchFly, w3TouchdownVz, jCrash, jMissed);   // W3-13 0 B
#endif
            float g = 9.81f, sinA = RampSinA, cosA = Mathf.Sqrt(1f - sinA * sinA);
            skierPrev = skierPos;
            switch (jphase)
            {
                case JPhase.Approach:
                {
                    bool press = jumpPress; jumpPress = false;
                    JaCamSwingStep210b(dt);   // jumptrick-210b (c)
                    if (jaPlayer) { JumpPlayerApproach(dt, cosA); break; }   // jump-control-20261110: the player steers (default)
                    // ---- scripted approach (jumpAssist / autopilot / capture marks only) ----
                    float eIn = JumpEdgeIn();   // jump-control: screen-relative (the raw steerInput sign was mirrored on lakes with the ramp on the boat's left)
                    // Edge away from the ramp deepens the far-side hold up to -7.5 deg wider for a bigger whip
                    if (!cutOn && runT > -6.8f && eIn < -0.1f)
                        jumpCounterBonus = Mathf.MoveTowards(jumpCounterBonus, -7.5f, 8.5f * (-eIn) * dt);
                    // Edge toward the ramp during the cut boosts endRate slightly across the wakes
                    if (cutOn && runT < -0.2f && eIn > 0.1f)
                        cutB.z = Mathf.Min(23.5f, cutB.z + 2.8f * eIn * dt);

                    bool armed = cutArmed;
                    if (WantJumpCut(ref armed, runT, jumpCutAt, autopilot, press, cutOn)) BeginCut(runT);
                    cutArmed = armed;
                    if (!cutOn && runT >= CUT_LATE)
                    {
                        float p0 = Phi(runT, out float r0); cutA = new Vector3(runT, p0, r0); cutB = new Vector3(runT + 3.0f, 0f, 0f); cutOn = true; jMissed = true;
                        JumpResult = "MISSED"; banner = "NO CUT · BALKED THE RAMP"; bannerT = 2.6f;
                    }
                    if (jMissed && runT > cutB.x + 1.2f) { EndJumpRun(); break; }

                    float phi = Phi(runT, out float rate) * Mathf.Deg2Rad;
                    Vector3 sd = SideOfBoat();
                    skierPos = Pylon() - boatFwd * (jR * Mathf.Cos(phi)) + sd * (jR * Mathf.Sin(phi)); skierPos.y = 0f;
                    skierVel = (skierPos - skierPrev) / dt; UpdateHeadRate(dt);

                    var ap = PoseTbl;
                    jumpCrouch = SkierPoses.CrouchForKnee(ap.approachKnee); jumpPitch = 0f; jumpTorsoTarget = float.NaN; jumpHandleIn = ap.approachHandleIn;
                    jumpTip = ap.approachTip; jumpVisualTip = ap.approachTip; jumpVYaw = 0f; jumpSink = 0.03f;

                    if (runT >= 0f && !jMissed) EnterRamp(cosA, true);   // scripted: lateral clamp keeps the old always-on-the-ramp behaviour
                    break;
                }
                case JPhase.Ramp:
                {
                    rampV -= (g * sinA + MU * g * cosA) * dt;
                    rampS += rampV * dt; rampLat += rampLatV * dt;
                    float tau = Mathf.Clamp01(rampS / rampLenOut);
                    bool pp = jumpPress; jumpPress = false;
                    if (JumpMarkOverrides(jumpPopAt)) pp = tau >= jumpPopAt;
                    else if (autopilot) pp = tau >= AUTO_POP;
                    if (!popped && pp)
                    {
                        popped = true; JumpPopT = tau;
                        banner = tau >= 0.78f && tau <= 0.96f ? "PERFECT POP!" : tau < 0.78f ? "EARLY POP" : "LATE POP";
                        bannerT = 1.4f;
                    }

                    var tp = PoseTbl;
                    float extend = Mathf.InverseLerp(0.55f, 1f, tau);
                    float kneeT = Mathf.Lerp(tp.takeoffKneeIn, tp.takeoffKneeOut, extend);
                    float rampDeg = Mathf.Asin(Mathf.Clamp(sinA, 0f, 1f)) * Mathf.Rad2Deg;
                    float torsoW = Mathf.Lerp(tp.takeoffTorsoContact, tp.takeoffTorsoLip, extend);
                    jumpTorsoTarget = torsoW; jumpCrouch = SkierPoses.CrouchForKnee(kneeT); jumpPitch = torsoW + rampDeg; jumpHandleIn = tp.takeoffHandleIn;
                    if (W3.JumpPose) { jumpTorsoTarget = SkiView.Wave3.W3Jump.RampTrunkWorldDeg(tau); jumpPitch = W3RampPitch(jumpTorsoTarget, dt); }   // Wave 3 K3 41 -> K4 49 deg world-space trunk; local pitch follows jumpTorsoTarget; sign: SkiView.Wave3.W3Jump.RampLocalFromWorldSign [DESIGN TARGET] until TRK-CAP-01
                    if (JumpV12On) JumpV12Ramp(g, sinA, cosA, dt);   // JUMP-V12 (Dev flag jumpV12, default OFF): pose-only K-1 v1.2 knee, SkiViewGame.JumpV12.cs
                    jumpTip = 0f; jumpVisualTip = 0f; jumpVYaw = 0f; jumpSink = 0f;
                    skierPos = jToe + jAxis * (rampS * cosA) + jRight * rampLat + Vector3.up * (rampS * sinA);
                    skierVel = (skierPos - skierPrev) / dt;

                    if (rampS >= rampLenOut)
                    {
                        PopEffect(popped ? JumpPopT : -1f, out popDv, out landPitchWant);
                        landPitchWant -= Mathf.Max(0f, JumpCrossDeg - 20f) * 0.65f;
                        if (jCrash) landPitchWant = -4f;
                        // Forward + vertical leg extension boost off the waxed lip
                        float fwdBoost = popped && JumpPopT >= 0.72f && JumpPopT <= 0.97f ? 0.65f : 0f;
                        jPos = skierPos;
                        jVel = jAxis * ((rampV + fwdBoost) * cosA) + Vector3.up * (rampV * sinA + popDv) + jRight * rampLatV;
                        jphase = JPhase.Flight; jT = 0f; jPost = 0f; flyMaxY = jPos.y;
                        SkiViewEvents.Emit(SkiViewEventKind.Takeoff, SkiViewEventSrc.Jump, 0, 0, sim.ropeIndex, -1, jVel.y);   // SkiViewEvents (observe-only)
                        skiPitchFly = Mathf.Asin(sinA) * Mathf.Rad2Deg + 4f;
                        lipVisualTip125 = Mathf.Asin(Mathf.Clamp(sinA, 0f, 1f)) * Mathf.Rad2Deg;
                        jumpAirTrimDeg = 0f;
                        JumpLipSpeed = jVel.magnitude;
                        EmitBurst(crashDrops, skierPos, 175, jVel * 0.8f, 0.85f, -1.4f, 0.6f, 0.75f, fxRnd);
                    }
                    break;
                }
                case JPhase.Flight:
                {
                    jPost = Mathf.MoveTowards(jPost, jT < 0.10f ? 0f : 1f, 2.8f * dt);
                    {
                        bool lp = jumpPress; jumpPress = false;
                        if (JumpMarkOverrides(jumpPopAt) && jumpPopAt > 1f) lp = jT >= (jumpPopAt - 1f) * 0.3f;
                        if (!popped && lp && jT < 0.16f)
                        {
                            popped = true; JumpPopT = 0.89f;
                            PopEffect(JumpPopT, out float ldv, out landPitchWant);
                            jVel.y += ldv * 0.85f;
                            if (jCrash) landPitchWant = -4f;
                            banner = "LIP POP!"; bannerT = 1.2f;
                        }
                    }

                    // Active W/S (Up/Down) in-air V-ski pitch & aero lift trim!
                    float trimIn = 0f;
                    if (!autopilot)
                    {
                        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) trimIn += 1f;
                        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) trimIn -= 1f;
                    }
                    jumpAirTrimDeg = Mathf.Clamp(jumpAirTrimDeg + trimIn * 16f * dt, -5.5f, 5.5f);

                    float effClA = Mathf.Max(jumpClA, 0.56f) * (1f + jumpAirTrimDeg * 0.025f);
                    float effCdA = Mathf.Min(jumpCdA, 0.25f);
                    int sub = 4; float h = dt / sub;
                    for (int i = 0; i < sub; i++)
                    {
                        Vector3 v = jVel; float sp = v.magnitude;
                        Vector3 vh = new Vector3(v.x, 0, v.z); float vhm = vh.magnitude;
                        Vector3 n = vhm > 0.1f ? (Vector3.up * vhm - vh / vhm * v.y) / Mathf.Max(0.1f, sp) : Vector3.up;
                        float cl = Mathf.Lerp(0.55f, 1f, jPost) * effClA, cd = Mathf.Lerp(0.55f, 1f, jPost) * effCdA;
                        Vector3 F = 0.5f * RHO * sp * sp * (cl * n - cd * (sp > 0.1f ? v / sp : Vector3.zero)) + RopeForce(jPos, v);
                        jVel += (F / KM + Vector3.down * g) * h;
                        jPos += jVel * h;
                    }
                    flyMaxY = Mathf.Max(flyMaxY, jPos.y);
                    skierPos = jPos; skierVel = jVel;

                    float fall = Mathf.InverseLerp(0.4f, -0.6f, jVel.y / Mathf.Max(1f, jVel.magnitude) * 10f);
                    float targetLandPitch = Mathf.Clamp(landPitchWant + jumpAirTrimDeg, -6f, 19f);
                    float pitchWant = Mathf.Lerp(Mathf.Max(18f, targetLandPitch + 4f), targetLandPitch, fall);
                    skiPitchFly = Mathf.MoveTowards(skiPitchFly, pitchWant, 30f * dt);

                    float land = Mathf.Clamp01((0.9f - jPos.y) / 0.9f) * (jVel.y < 0 ? 1f : 0f);
                    var fp = PoseTbl;
                    fp.FlightPose(jPost, land, out float bodyFwd, out float tipUp, out float flightKnee, out float vHalf);
                    jumpCrouch = SkierPoses.CrouchForKnee(flightKnee);
                    jumpVisualTip = Mathf.Lerp(lipVisualTip125, tipUp + jumpAirTrimDeg * 0.6f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(jT / .16f)));   // r6b7 J1 0.16 s lip blend
                    jumpPitch = jumpVisualTip + bodyFwd; jumpTorsoTarget = bodyFwd;
                    jumpHandleIn = fp.flightHandleIn; jumpTip = 0f; jumpVYaw = vHalf; jumpSink = 0f;
                    if (W3.JumpPose) { jumpCrouch = SkiView.Wave3.W3Jump.FlightCrouch(jPost, land); jumpVYaw = SkiView.Wave3.W3Jump.FlightVYawDeg(jPost, land); }   // Wave 3 K4-K6
                    if (JumpV12On) JumpV12Flight(flightKnee);   // JUMP-V12 (Dev flag jumpV12, default OFF): pose-only K-1 v1.2 knee, SkiViewGame.JumpV12.cs

                    if (jPos.y <= 0f && jVel.y < 0f)
                    {
                        jPos.y = 0f; skierPos = jPos;
                        JumpAirTime = jT; JumpApex = flyMaxY; JumpTouchdown = jPos;
                        Vector3 lipC = jumpRamp.position; Vector3 d = jPos - lipC; d.y = 0f;
                        JumpDistance = Mathf.Round((d.magnitude + 2.1f) * 10f) / 10f;
                        int ft = Mathf.FloorToInt(JumpDistance / 0.3048f + 0.5f);
                        JumpLandLat = Vector3.Dot(jPos - jFwd * Vector3.Dot(jPos, jFwd), jSide);

                        Vector3 hv = jVel; hv.y = 0f;
                        SkiViewEvents.Emit(SkiViewEventKind.Land, SkiViewEventSrc.Jump, 0, 0, sim.ropeIndex, -1, -jVel.y);   // SkiViewEvents (observe-only): touchdown, before the land/crash decision
                        W3RecordTouchdown(-jVel.y);   // Wave 3: sink speed + impact clock (state only)
#if SKIVIEW_W3_CLINICS_COACH
                        SkiViewMicroCoach.NoteJumpTouchdown(skiPitchFly, -jVel.y, jumpAirTrimDeg, popped, JumpPopT, JumpCrossDeg, jCrash);   // W3-11
#endif
                        if (W3.JumpRelease ? W3TouchdownFalls() : (skiPitchFly < 2f || skiPitchFly > 16.5f))   // store 16.5 deg kept when OFF
                        {
                            string why = W3.JumpRelease ? SkiView.Wave3.W3Jump.FallWhy(w3Tier) : skiPitchFly < 2f ? "OUT THE FRONT" : "FELL BACK"; JumpResult = why;
                            sim.Fall(why); skierVel = hv * 0.55f;
                            SkiViewEvents.Emit(SkiViewEventKind.HandleRelease, SkiViewEventSrc.Jump, 0, 0, sim.ropeIndex, 2, 0f);   // SkiViewEvents (observe-only): Index 2 = jump crash, the handle is off at once (actionT starts at fallImpactT - 0.02, past every fallGripBreakT)
                            mode = Mode.Fallen; impactDone = false; fallFace = hv.sqrMagnitude > 1f ? hv.normalized : boatFwd;
                            actionT = fallImpactT - 0.02f; fallT = fallDuration - actionT; jphase = JPhase.None;
                            RegisterJumpPass("FALL", 0f);
#if SKIVIEW_W3_CLINICS_COACH
                            SetCoach(SkiViewMicroCoach.ResolveJumpFall(why), 5f); SkiViewClinicJT.OnJumpFall(skiPitchFly, -jVel.y);   // W3-11 / W3-13
#endif
                            banner = $"{why} · {ft} ft ({JumpDistance:0.0} m) · NO SCORE"; bannerT = 3.5f;
                            return;
                        }
                        if (SkiAudio.Instance != null) SkiAudio.Instance.TouchdownVz = -jVel.y;
                        jphase = JPhase.Landing; jT = 0f; jVel = hv; JumpResult = "RIDE OUT";
                        if (W3.JumpShock) W3TouchdownBursts(hv);   // Wave 3: bursts scaled by sink speed
                        else
                        {
                            splash[5] = new Vector4(jPos.x, jPos.z, simTime, 0.85f);
                            EmitBurst(crashSheet, jPos + hv.normalized * 0.6f, 110, hv * 0.45f, 2.0f, 1.4f, 3.4f, 0.95f, fxRnd);
                            EmitBurst(crashDrops, jPos + hv.normalized * 0.4f, 290, hv * 0.55f, 2.6f, 1.6f, 4.4f, 0.95f, fxRnd);
                            EmitBurst(crashMist, jPos + hv.normalized * 0.8f + Vector3.up * 0.4f, 38, hv * 0.35f, 2.4f, 0.5f, 1.8f, 1f, fxRnd);
                        }
                        banner = jumpPassAssisted ? $"LANDED · ASSISTED · NOT SCORED · {ft} FT · {JumpDistance:0.0} M" : $"LANDED! · {ft} FT · {JumpDistance:0.0} M"; bannerT = 3.5f;
                    }
                    break;
                }
                case JPhase.Landing:
                case JPhase.RideOut:
                {
                    float vb = jumpBoatKmh / 3.6f; Vector3 v = jVel; float sp = v.magnitude;
                    Vector3 F = RopeForce(jPos, v) - (sp > 0.1f ? v / sp : Vector3.zero) * KM * 1.6f * Mathf.Max(0f, sp - vb * 0.85f);
                    F.y = 0f; jVel += F / KM * dt; jVel.y = 0f;
                    { Vector3 sdb = SideOfBoat(); float vs = Vector3.Dot(jVel, sdb); jVel -= sdb * (vs * (1f - Mathf.Exp(-dt / 0.6f))); jVel -= sdb * (Mathf.Clamp(Vector3.Dot(jPos - Pylon(), sdb), -1f, 1f) * 1.2f * dt); }
                    jPos += jVel * dt; jPos.y = 0f;
                    skierPos = jPos; skierVel = jVel; UpdateHeadRate(dt);

                    var lp = PoseTbl;
                    if (jphase == JPhase.Landing)
                    {
                        float into = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(jT / 0.16f));
                        float back = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((jT - 0.20f) / Mathf.Max(0.1f, lp.landRecoverSec - 0.20f)));
                        float kneeL = Mathf.Lerp(Mathf.Lerp(lp.preLandKnee, lp.landKnee, into), lp.approachKnee, back);
                        float torso = Mathf.Lerp(Mathf.Lerp(lp.preLandLean, lp.landTorso, into), 0f, back);
                        jumpVisualTip = Mathf.Lerp(Mathf.Lerp(lp.preLandTip, lp.landTip, Mathf.Clamp01(jT / 0.2f)), lp.waterTip, back);
                        jumpCrouch = SkierPoses.CrouchForKnee(kneeL);
                        jumpPitch = jumpVisualTip + torso; jumpTorsoTarget = torso;
                        jumpHandleIn = Mathf.Lerp(lp.flightHandleIn, lp.landHandleIn, into);
                    }
                    else
                    {
                        float ru = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(jT / 0.8f));
                        jumpCrouch = SkierPoses.CrouchForKnee(Mathf.Lerp(lp.approachKnee, lp.glideKnee, ru));
                        jumpPitch = Mathf.Lerp(lp.waterTip, 0f, ru); jumpTorsoTarget = float.NaN;
                        jumpVisualTip = lp.waterTip;
                        jumpHandleIn = Mathf.Lerp(lp.landHandleIn, 0.05f, ru);
                    }
                    jumpTip = lp.waterTip; jumpVYaw = 0f; jumpSink = 0.03f;
                    if (W3.JumpPose) W3LandingPose();   // Wave 3 asymmetric K7 -> K8 -> K9 absorb

                    if (jphase == JPhase.Landing && jT > (W3.JumpPose ? W3LandingEndS : lp.landRecoverSec))   // store PoseTbl recover time when OFF
                    {
                        jphase = JPhase.RideOut; jT = 0f;
                        JumpResult = jumpPassAssisted ? "ASSISTED" : "SCORED";
                        int ft = Mathf.FloorToInt(JumpDistance / 0.3048f + 0.5f);
                        banner = jumpPassAssisted ? (SkiView.UI.SkiViewUI.Kmh ? $"ASSISTED · NOT SCORED · {JumpDistance:0.0} m" : $"ASSISTED · NOT SCORED · {ft} FT ({JumpDistance:0.0} m)")
                               : SkiView.UI.SkiViewUI.Kmh ? $"SCORED · {JumpDistance:0.0} m" : $"SCORED · {ft} FT ({JumpDistance:0.0} m)";
                        bannerT = 2.8f;
                        if (JumpDistance >= 40f && !jumpPassAssisted) SkiAudio.Instance?.SpectatorReaction();
                    }
                    bool skipRideOut = jumpPress && jT > 0.6f; jumpPress = false;
                    if (jphase == JPhase.RideOut && (jT > 2.3f || skipRideOut)) EndJumpRun();
                    break;
                }
            }
        }

        // ---------- Unobstructed over-water dynamic jump camera (tracks from the open-water boat/course side — never inside shore trees!) ----------
        bool jcActive; Vector3 jcPos, jcPosVel, jcLook, jcLookVel; float jcFov, jcFovVel;
        const float JC_TAKEOVER_M = 6f;    // jump-control v3f: was 22 m; the v3f approach framing keeps the ramp in shot until here   // jump-control: player mode hands over to the jump camera this far (m, along the ramp axis) before the toe. TUNING PLACEHOLDER (scripted path: runT -1.35 s = 27.5 m at the planned speed)
        bool JumpCamWanted => jumpCam && jumpRamp != null && ((mode == Mode.Jump && !jMissed && (jphase != JPhase.Approach || (jaPlayer ? Vector3.Dot(jToe - skierPos, jAxis) < JC_TAKEOVER_M : runT > -1.35f)) && jphase != JPhase.None) || (mode == Mode.Fallen && jumpMode && jcActive));

        bool UpdateJumpCamera(bool snap)
        {
            if (!JumpCamWanted) { jcActive = false; return false; }
            Vector3 tgt = skierPos + Vector3.up * (mode == Mode.Fallen ? 0.35f : 1.0f) + skierVel * 0.06f;
            // Position over the open water channel. -jSide is usually the course side; if that lens sits on rock or the bank, use the other side.
            Vector3 lift = Vector3.up * (2.65f + Mathf.Max(0f, skierPos.y) * 0.35f);
            Vector3 wantPos = skierPos - jFwd * 8.4f - jSide * 6.8f + lift;
            Vector3 otherSide = skierPos - jFwd * 8.4f + jSide * 6.8f + lift;
            if (GroundY(wantPos) > -0.15f || CameraInsideSolid(wantPos) || CameraInsideTree(wantPos))
            {
                if (GroundY(otherSide) < GroundY(wantPos) && !CameraInsideSolid(otherSide)) wantPos = otherSide;
                else wantPos += Vector3.up * 1.6f;
            }
            bool hard = snap || !Application.isPlaying || !jcActive;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            float wantFov = 46f;
            if (hard)
            {
                jcActive = true;
                jcPos = wantPos; jcPosVel = Vector3.zero;
                jcLook = tgt; jcLookVel = Vector3.zero;
                jcFov = wantFov; jcFovVel = 0f;
            }
            else
            {
                jcPos = Vector3.SmoothDamp(jcPos, wantPos, ref jcPosVel, 0.14f, Mathf.Infinity, dt);
                jcLook = Vector3.SmoothDamp(jcLook, tgt, ref jcLookVel, 0.09f, Mathf.Infinity, dt);
                jcFov = Mathf.SmoothDamp(jcFov, wantFov, ref jcFovVel, 0.25f, Mathf.Infinity, dt);
            }
            Vector3 look = jcLook; float fov = jcFov;
            if (W3.JumpShock) W3CamShock(ref look, ref fov);   // Wave 3 touchdown dip + FOV punch
            cam.transform.position = jcPos;
            cam.transform.rotation = Quaternion.LookRotation(look - jcPos, Vector3.up);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.25f;
            return true;
        }

        string JumpPrompt()
        {
            if (mode != Mode.Jump) return "";
            if (jphase == JPhase.Approach && jaPlayer) return !jaWasFar ? "   ·   PULL OUT WIDE (A / D)" : !cutOn ? "   ·   TURN AND EDGE TO THE RAMP" : "   ·   HOLD THE EDGE THROUGH BOTH WAKES";
            if (jphase == JPhase.Approach && !cutOn) return runT > -4.6f ? "   ·   CUT NOW! (SPACE / TAP)" : "   ·   HOLD A WIDE, SPACE TO CUT";
            if (jphase == JPhase.Ramp && !popped) return "   ·   POP! (SPACE / TAP)";
            return "";
        }

        void EndJumpRun()
        {
            MaybeJumpLog();
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewClinicJT.OnJumpRunEnd(jMissed, JumpResult == "SCORED" || JumpResult == "RIDE OUT" || JumpResult == "ASSISTED");   // W3-13
#endif
            cutArmed = false; jphase = JPhase.None; mode = Mode.Turn; bcFov = 0f; jcActive = false;
            if (jMissed) RegisterJumpPass("BALK", 0f);
            else if (JumpResult == "SCORED" || JumpResult == "RIDE OUT" || JumpResult == "ASSISTED")
                RegisterJumpPass(jumpPassAssisted ? "ASSISTED" : "SCORED", JumpDistance);   // jump-control v2: assisted passes are never scored

            if (!jumpMode)
            {
                SetJumpGear(false);
                return;
            }
            // Immediately line up Pass 2 / Pass 3 in the jump lane instead of making the player wait 90s for an island loop!
            if (!JumpResultsOpen && JumpPassCount < JUMP_PASSES && jumpRamp != null)
            {
                BeginJumpRun(false);
                return;
            }
            Vector3 rel = skierPos - Pylon(); rel.y = 0f;
            sim.ropeM = jumpRopeM;
            Vector3 right = Vector3.Cross(Vector3.up, boatFwd);
            sim.theta = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(rel, right) / sim.Radius, -0.99f, 0.99f)); sim.omega = 0f;
        }

        static string MarkText(float v)
        {
            uint bits = new FloatBits { f = v }.u;
            string n = float.IsNaN(v) ? "NaN" : float.IsInfinity(v) ? "Inf" : v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            return "0x" + bits.ToString("X8") + "=" + n;
        }
        /// <summary>Browser console trace. On with ?jumplog=1. One line on phase / cut / miss changes and every 0.5 s of sim.</summary>
        void MaybeJumpLog()
        {
            if (!SkiViewArgs.On("jumplog")) return;
            if (simTime >= jumpLogNext && jumpRamp != null && cam != null)   // r6b21 QA: ramp frame height % (viewport span of lip-top / toe corners) + lens
            {
                float rw = rampWidth * 0.5f; Vector3 lt = jLip + Vector3.up * rampHeight; float vmin = 9f, vmax = -9f; bool front = true;
                foreach (var q in new[] { lt - jRight * rw, lt + jRight * rw, jToe - jRight * rw, jToe + jRight * rw })
                { var v = cam.WorldToViewportPoint(q); if (v.z <= 0f) front = false; vmin = Mathf.Min(vmin, v.y); vmax = Mathf.Max(vmax, v.y); }
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[SkiView] jumpframe runT={0:0.00} rampH%={1:0.0} fov={2:0.0} front={3} jfW={4:0.00}", runT, front ? (vmax - vmin) * 100f : -1f, cam.fieldOfView, front ? 1 : 0, jfW));
            }
            bool changed = jphase != jumpLogPhase || cutOn != jumpLogCut || jMissed != jumpLogMiss;
            if (!changed && simTime < jumpLogNext) return;
            jumpLogPhase = jphase; jumpLogCut = cutOn; jumpLogMiss = jMissed; jumpLogNext = simTime + 0.5f;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[SkiView] jumplog phase={0} runT={1:0.00} jT={2:0.00} cut={3} missed={4} pop={5} ramp={6:0.00} result={7} boatKmh={8:0.0} frameDt={9:0.000} udt={10:0.000} acc={11:0.000} timeScale={12:0.00} gameScale={13:0.00} focus={14} bg={15} cutAt={16} popAt={17}",
                jphase, runT, jT, cutOn ? 1 : 0, jMissed ? 1 : 0, popped ? 1 : 0, RampProgress, JumpResult ?? "",
                jumpBoatKmh, lastFrameDt, Time.unscaledDeltaTime, acc, Time.timeScale, timeScale,
                Application.isFocused ? 1 : 0, Application.runInBackground ? 1 : 0, MarkText(jumpCutAt), MarkText(jumpPopAt)));
        }

        void JumpBoatAndTrigger(float dt, bool onLine, int dir)
        {
            if (jumpRamp == null) return;
            bool inRun = mode == Mode.Jump || (mode == Mode.Fallen && jumpMode);
            if (jumpMode && jFwd == Vector3.zero) JumpGeometry();
            float want = (jumpMode && (inRun || (dir == jumpDir && onLine))) ? boatLatTarget : 0f;
            boatLatOff = Mathf.MoveTowards(boatLatOff, want, 0.6f * dt);
            if (boatLatOff != 0f) boatPos += (jSide == Vector3.zero ? Vector3.zero : jSide) * boatLatOff;
            if (mode == Mode.Turn && jumpMode && dir == jumpDir && onLine && !JumpResultsOpen && JumpPassCount < JUMP_PASSES)
            {
                float t = RunTime();
                if (t > -11.2f && t < -9f) StartApproach();
            }
        }

        void PoseJumpSkis()
        {
            if (!JumpGearOn || jumpSkiL == null || jumpSkiR == null) return;
            bool air = mode == Mode.Jump && (jphase == JPhase.Flight || jphase == JPhase.Ramp);
            bool rootIsSki = mode == Mode.Jump && (jphase == JPhase.Ramp || jphase == JPhase.Flight || jphase == JPhase.Landing);
            float tip = rootIsSki ? 0f : (mode == Mode.Jump ? 3f + jumpTip : (WaterPose ? 0f : 4f));
            float vy = mode == Mode.Jump ? jumpVYaw : 0f, sink = mode == Mode.Jump ? jumpSink : 0.03f;
            if (mode == Mode.Fallen) return;
            PoseOneJumpSki(jumpSkiL, -1f, tip, vy, air, sink);
            PoseOneJumpSki(jumpSkiR, 1f, tip, vy, air, sink);
        }

        void PoseOneJumpSki(Transform t, float sg, float tip, float vy, bool air, float sink)
        {
            var R = Quaternion.Euler(-tip, sg * vy, 0f);
            Vector3 ankle = new Vector3(sg * jumpStanceHalf, air ? 0f : -sink, 0f);
            t.localRotation = R; t.localPosition = ankle - R * new Vector3(0, 0, jumpSkiAnkleZ);
        }

        bool JumpRootPose()
        {
            if (mode != Mode.Jump || skier == null) return false;
            Vector3 vh = skierVel; vh.y = 0f; Vector3 face = vh.sqrMagnitude > 1f ? vh.normalized : boatFwd;
            if (jphase == JPhase.Ramp)
            {
                float sA = RampSinA, cA = Mathf.Sqrt(1f - sA * sA);
                Vector3 nrm = Vector3.Cross(jAxis * cA + Vector3.up * sA, jRight).normalized;
                Vector3 f = skierVel - Vector3.Dot(skierVel, nrm) * nrm; if (f.sqrMagnitude < 1f) f = jAxis * cA + Vector3.up * sA;
                skier.SetPositionAndRotation(skierPos, Quaternion.LookRotation(f.normalized, nrm));
                return true;
            }
            if (jphase == JPhase.Flight)
            {
                float vd = lastVisT < 0f ? 0.016f : Mathf.Clamp(simTime - lastVisT, 0.016f, 0.25f);
                leanRightDeg = Mathf.MoveTowards(leanRightDeg, 0f, 120f * vd);
                skier.SetPositionAndRotation(skierPos, Quaternion.LookRotation(face) * Quaternion.Euler(-jumpVisualTip, 0f, 0f));
                return true;
            }
            if (jphase == JPhase.Landing)
            {
                leanRightDeg = Mathf.MoveTowards(leanRightDeg, 0f, 90f * Mathf.Max(0.016f, lastVisT < 0f ? 0.016f : Mathf.Clamp(simTime - lastVisT, 0f, 0.25f)));
                skier.SetPositionAndRotation(skierPos, Quaternion.LookRotation(face) * Quaternion.Euler(-jumpVisualTip, 0f, 0f));
                return true;
            }
            return false;
        }

        float JumpSlack()
        {
            if (jphase == JPhase.Flight) { Vector3 d = skierPos + Vector3.up * 0.95f - (Pylon() + Vector3.up * SkierSim.PYLON_Y); return Mathf.Clamp01((jR - d.magnitude) / 1.2f + 0.3f); }
            if (jphase == JPhase.Ramp) return 0.25f;
            return 0f;
        }

        void JumpSkisFloat(Vector3 flat)
        {
            if (W3.JumpRelease && W3JumpSkisFloat(flat)) return;   // Wave 3 per-ski release schedule
            if (jumpSkiL == null || jumpSkiR == null) return;
            float tt = actionT - fallImpactT; Vector3 side = Vector3.Cross(Vector3.up, fallFace);
            int k = 0;
            FloatOneJumpSki(jumpSkiL, ref k, flat, tt, side);
            FloatOneJumpSki(jumpSkiR, ref k, flat, tt, side);
        }

        void FloatOneJumpSki(Transform t, ref int k, Vector3 flat, float tt, Vector3 side)
        {
                float sg = k == 0 ? -1f : 1f, hop = k == 0 ? 1.4f : 0.5f, dur = k == 0 ? 0.55f : 0.4f;
                Vector3 dirF = (fallFace + side * sg * (k == 0 ? 0.5f : 0.9f)).normalized;
                Vector3 rest = flat + fallFace * (k == 0 ? 2.6f : 1.4f) + side * sg * (k == 0 ? 1.2f : 2.0f) + dirF * (0.4f * (1f - Mathf.Exp(-tt * 0.6f)));
                rest.y = 0.02f + Mathf.Sin(simTime * 2.3f + k) * 0.012f;
                float pop = Mathf.Clamp01(tt / dur);
                Vector3 p = Vector3.Lerp(flat + Vector3.up * 0.2f, rest, pop) + Vector3.up * (Mathf.Sin(pop * Mathf.PI) * hop);
                Quaternion spin = Quaternion.LookRotation(dirF) * Quaternion.Euler(-50f + 50f * pop, pop * (k == 0 ? 260f : 120f), sg * 40f * (1f - pop));
                Quaternion floatRot = Quaternion.LookRotation(dirF) * Quaternion.Euler(Mathf.Sin(simTime * 1.7f + k) * 2f, 0f, 4f * sg + Mathf.Sin(simTime * 2.3f) * 3f);
                Quaternion q = pop < 1f ? spin : floatRot;
                t.SetPositionAndRotation(p - q * new Vector3(0, 0, 1.0f), q);
                if (tt >= dur && k == 0 && splash[2].w == 0f) splash[2] = new Vector4(rest.x, rest.z, simTime, 0.3f);
                k++;
        }

        public void ToggleJumpMode()
        {
            if (jumpRamp == null && !jumpMode) return;
            if (jumpOnly && jumpMode) return;
            if (jumpMode) SkiAudio.Instance?.UiBack(); else SkiAudio.Instance?.UiConfirm();
            jumpMode = !jumpMode; SetJumpGear(jumpMode);
            if (jumpMode) BeginJumpRound();
            else { banner = "SLALOM MODE"; bannerT = 2.5f; SkipToSetup(); }
        }

        void JumpRigParams()
        {
            if (rig == null) return;
            bool j = mode == Mode.Jump;
            rig.jumpCrouch = j ? jumpCrouch : -1f; rig.jumpPitchDeg = j ? jumpPitch + (float.IsNaN(jumpTorsoTarget) ? 0f : torsoTrim) : 0f; rig.jumpHandleIn = j ? jumpHandleIn : 0f;
            if (j && W3.JumpPose && (jphase == JPhase.Ramp || jphase == JPhase.Flight)) rig.jumpPitchDeg = SkiView.Wave3.W3Jump.RenderedJumpPitchDeg(jumpPitch, jumpTorsoTarget, torsoTrim, jphase == JPhase.Ramp, w3RampPitch);   // 10c-store-fix-v3: Ramp and Flight both add torsoTrim (store rule); Ramp pitch is w3RampPitch from jumpTorsoTarget. Sign [DESIGN TARGET] until TRK-CAP-01
            rig.jumpPose = !j ? 0 : jphase == JPhase.Ramp ? 1 : jphase == JPhase.Flight ? 2 : jphase == JPhase.Landing ? 3 : 0;
            W3TrickRigParams();   // Wave 3 trick pose targets (rig.w3Trick.on = false unless w3_trick_poses)
        }

        void JumpSpray(float sdt, Vector3 face)
        {
            if (!JumpGearOn) return;
            bool onWater = mode == Mode.Turn || mode == Mode.Pass || (mode == Mode.Jump && (jphase == JPhase.Approach || jphase == JPhase.Landing || jphase == JPhase.RideOut));
            Vector3 su = skier.up; Vector3 leanH = su - Vector3.Dot(su, Vector3.up) * Vector3.up;
            Vector3 away = leanH.sqrMagnitude > 1e-4f ? -leanH.normalized : -skier.right;
            float edge = Mathf.Clamp01(Vector3.Angle(su, Vector3.up) / 55f);
            if (W3.JumpShock) edge += W3SprayBoost();   // Wave 3 sustained K8 spray (SkiSpray clamps 0..1)
            float sp = skierVel.magnitude;
            if (jumpSprayL != null) jumpSprayL.Drive(sp, edge, Mathf.Clamp01(Mathf.Abs(headRate) / 1.2f), away, face, sdt, onWater);
            if (jumpSprayR != null) jumpSprayR.Drive(sp, edge * 0.8f, Mathf.Clamp01(Mathf.Abs(headRate) / 1.2f) * 0.8f, away, face, sdt, onWater);
        }
    }
}
