using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace SkiView
{
    /// <summary>Rigged slalom skier (Mixamo Remy, Humanoid). Layers, in order:
    /// 1. A manual PlayableGraph of upper-body clips (idle breathing, a bit of "Pulling A Rope"), or "Treading Water" after a fall.
    /// 2. Stance from SkierPoses (footage targets): a straight sideways board on the pull, knees and handle per phase.
    ///    Feet IK to the FrontBoot / RearBoot attaches, so the rear boot yaw (REAR_YAW, 3°) is the rear foot aim.
    /// 3. Arms to a handle at the hip. On the reach (#125) every buoy reaches inward toward the boat; the outside hand releases.
    /// Manual time, so it also evaluates in the headless editor capture.</summary>
    [ExecuteAlways]
    public partial class SkierRig : MonoBehaviour   // 6e: partial (SkierRig.Motion6e.cs)
    {
        public Animator animator;
        public AnimationClip idle, pull, edge, fallen;
        AnimationClip pullStanceClip; bool pullIsStance;
        public AnimationClip leanL, leanR;   // Christopher Oct 23: SlalomStance_LeanLeft/_LeanRight, blended on the turn side
        public AnimationClip start, fall, standUp;     // pass 11 (Mixamo batch 3): deep-water start load-up, fall, get-up (one-shots)
        // FALLS-211 typed intros (optional). Null = Mixamo `fall` (clip 5). Clip ids: fall_otf_tipdig / fall_edge_back / fall_handle_pop
        public AnimationClip fallOtf, fallEdge, fallHandle;
        [System.NonSerialized] public byte fallPresentMode;   // SkiViewGame.FallPresentMode as byte
        AnimationClip fallBound;   // clip currently wired into mixer slot 5
        public enum RiderAction { None, DeepStart, Fall }
        const int NCLIP = 9;                           // 0 idle, 1 pull, 2 edge, 3 treading water, 4 start, 5 fall, 6 stand up, 7/8 slalom lean left/right
        readonly float[] clipTarget = new float[NCLIP];
        Vector3 baseLocal; bool baseSet;
        public Transform frontBoot, rearBoot;          // boot roots on the ski (heel at origin, +Z toward the toes)
        public float ankleAboveSole = 0.075f;          // measured from the bind pose by the builder
        [Header("Stance")]
        public float pelvisFwd = 0.0f;                // pelvis ahead of the ankle midpoint (over the front foot)
        public float crouchPull = 0.72f, crouchGlide = 0.76f;   // Scott Oct 23: low athletic stance, knees bent (was 0.76 / 0.80, read as standing)   // pelvis-to-ankle height as a fraction of leg length
        public float leanTotalPullDeg = 45f, leanTotalApexDeg = 58f, leanBodyMaxDeg = 35f;   // b10.8 Scott: 58 deg sideways apex
        public float leanTotalApexShortDeg = 36f;   // b9.1: Holly's apex lean by rope, ~36 deg at 15 off up to ~60 deg at 41 off
        public float rope01 = 0f;                    // 0 = 15 off .. 1 = 41 off, set by the game every frame
        public float reachArmM = 0.10f;              // b9.1: inside arm extends along the rope at the apex (more at long line, lean does it at short line)
        // reach v2 (Scott Oct 23): a REAL stretch at short line. At 38-41 off, at the ball: free hand off the handle, inside arm
        // straight along the rope from the shoulder, shoulders open to the boat, hips low and back, body long (ref 39/41 off footage:
        // ankle-hip-shoulder near one straight line, ~60-65 deg off vertical, inside arm in line with the rope, chest square to the boat)
        public float stretchFrom01 = 0.85f, stretchFull01 = 0.95f;   // rope01: 0.875 = 38 off, 0.94 = 39.5 off, 1 = 41 off
        public float stretchLeanDeg = 58f, stretchLeanExtraDeg = 0f, stretchBodyMaxDeg = 75f, stretchHipDrop = 0.05f, stretchHipBack = 0.04f, stretchCrouchUp = 0.14f, stretchBodyLongW = 0.9f;   // b10.8: 58 deg stretch lean; body-long weight: higher pulled the skinned hair off the scalp
        public float Stretch01 { get; private set; }
        float reachS;
        public float LeanTotalDeg { get; private set; }
        public float leanFwdShare = 0.08f, leanSideRate = 3.5f; float leanSide, leanSideT, edgeSigned;   // b10.8: lean sideways not forward; b10.3: max forward component of the lean direction
        public float leanGlideDeg = 0f, leanPullDeg = 0f, chestExtraLeanDeg = 0f;   // stacked lean away from the pull (refs: 40-50 deg total with the ski edge)
        public float shoulderBackDeg = 8f, upperYawShare = 0.55f, hipYawShare = 0.25f;
        public float handleFwd = 0.36f, handleDrop = 0.12f, handHalf = 0.075f;
        public float stanceDebug = -1f;
        public int forceClip = -1;
        PlayableGraph graph; AnimationMixerPlayable mix;
        readonly float[] w = new float[NCLIP];
        bool built; float releaseW, releaseSide = 1f, stanceW = 1f;
        // #125 GRIP-ELBOW-v1 (Ray UNDERHAND-ELBOW v1): underhand RIGHT arm elbow pole tucked toward the right hip while the right hand holds.
        // rElbowPole = offset from the right hip joint in the chest frame (x = out to the skier's right, y = up, z = forward toward the handle).
        // rElbowTuck = blend 0 (c35e642 pole) .. 1 (hip pole); rElbowTuckRate = per-second smoothing of the blend (no pops on release / re-grab).
        public Vector3 rElbowPole = new Vector3(0.05f, -0.30f, -0.15f);   // pull / hookup pole: below and behind the hip so the upper arm hangs (v1e, Karthik 1:20; v1b (-0.15, 0, 0.15) lifted the arm to 70-80 deg)
        public Vector3 rElbowPoleRelax = new Vector3(0.08f, 0.15f, 0.00f);   // GRIP-ELBOW-v1c: edge change / pre-turn pole (Ray: arm along the side, 5-10 cm out)
        public float rRelaxTauIn = 1.5f, rRelaxTauOut = 0.3f, rRelaxRamp = 0.3f;   // ballTau window (s before the ball) for the relaxed pole, with ramp
        [Range(0f, 1f)] public float rElbowTuck = 1f;
        public float rElbowTuckRate = 8f;
        float rTuckW, rRelaxW;
        public float skiTipUpDeg = 9f, skiSinkAtSpeed = -0.03f,   // Karthik note Oct 23: ski V2 root (deck top) 0.03 m above the water, tail buried by the tip-up pitch (was 5 deg / 3.5 cm)
                skiCarveRollDeg = 5f;
        public float hipDropAtEdge = 0.05f, headTiltWithBody = 0.25f;
        public float dwsCrouch = 0.34f; float dwsDepth;
        // pass 13: jump stance on two skis. The game sets these each frame: jumpCrouch >= 0 overrides the crouch, jumpPitchDeg tips the
        // ankle-hip-shoulder line forward over the skis (the "bird" in the air), jumpHandleIn pulls the handle in to the hips
        public bool jumpOn; public Transform jumpBootL, jumpBootR;
        public float jumpCrouch = -1f, jumpPitchDeg = 0f, jumpHandleIn = 0f;
        /// <summary>0 water or approach, 1 ramp, 2 flight, 3 landing. Flight and landing stay on a neutral clip so a slalom lean cannot fold the torso.</summary>
        public int jumpPose;
        public SkierPoses poses = new SkierPoses();
        float shoulderYaw, kneeS = 148f, armS = 0.9f;
        // #125 Ray v2: closed-loop knee depth and hip flexion (measured after IK, corrected next frame)
        public float maxTorsoWorldDeg = 70f; public float TorsoWorldDeg { get; private set; } public float HipTrim => hipTrim; public float reachShoulderTiltDeg = 26f, gripRollDeg = 90f, palmUpRollSign = 1f; float kneeTrim, hipTrim, hipS = 150f; public float kneeTrimGain = 0.9f, hipTrimGain = 1.2f;
        public float HipDeg { get; private set; } = 180f; public float KneeRDeg { get; private set; } = 180f; public float KneeWant { get; private set; } public float HipWant { get; private set; }
        int reachTowardBoat; float latS, inbS;
        public float WaterClearance { get; private set; } = 1f;
        public float HeadY => head ? head.position.y : 9f;   // world head height, used to keep a chest-deep sit from putting the face under
        public float KneeDeg { get; private set; } = 180f;
        public string LowestBone { get; private set; } = ""; public float RootY { get; private set; }   // lowest body point above the water (m), read by SkiViewGame   // pass 3: ski buried tail-down, extra edge in carves
        public string Debug_
        {
            get
            {
#if UNITY_EDITOR
                if (hips == null || lLL == null || rLL == null || lF == null || rF == null || lH == null || rH == null || lUL == null) return "";
                return $"hipsY={hips.position.y:F2} kneeL={lLL.position.y:F2} kneeR={rLL.position.y:F2} footL={lF.position.y:F2} footR={rF.position.y:F2} handL={lH.position.y:F2} handR={rH.position.y:F2} headY={(head ? head.position.y : 0):F2} legLen={(Vector3.Distance(lUL.position, lLL.position) + Vector3.Distance(lLL.position, lF.position)):F2}";
#else
                return "";
#endif
            }
        }
        public float headPitchDownDeg = 6f, gazeToBoat = 0.2f;
        Transform ski; Vector3 skiBasePos; bool skiBaseSet; Transform neck, head, spine2;
        float skiPitchApplied; [System.NonSerialized] public float SkiEdgeRollDeg;
        // #125 head stabiliser (Diego SPEC-TWIST-HEADSTAB §3, [start] values)
        public float leanStabFromDeg = 10f, stabMaxDeg = 70f, spine2Share = 0.15f, neckShare = 0.45f, headStabRate = 14f;
        float driveDt; Quaternion headStab; bool headStabInit; public float HeadRollDeg { get; private set; }
        Transform hips, spine, chest, lUL, lLL, lF, lT, rUL, rLL, rF, rT, lUA, lLA, lH, rUA, rLA, rH;
        public Vector3 HandL { get; private set; }
        Vector3 armTgtL, armTgtR, armTL, armTR; System.Action solveArms, noArms;   // armT* = hand targets, armTgt* = elbow poles
        void SolveArmsCached() { if (lUA) lUA.localRotation = clipLUA; if (rUA) rUA.localRotation = clipRUA; if (lLA) lLA.localRotation = clipLLA; if (rLA) rLA.localRotation = clipRLA;   /* run25 PM 2:56: swing from the CLIP pose every solve (clavicle iterates 4x; shortest-arc from the previous result compounded a 110-170 deg left twist) */ Vector3 tL = armTL, tR = armTR; if (pfActive211 && pfKw211 > 0.01f) { if (BarKeep125 < 0) tL = KeptStraight211(true, tL, pfKw211); else if (BarKeep125 > 0) tR = KeptStraight211(false, tR, pfKw211); } TwoBone(lUA, lLA, lH, tL, CalmPole(0, lUA, tL, armTgtL), false); TwoBone(rUA, rLA, rH, tR, CalmPole(1, rUA, tR, armTgtR), false);   /* PULLCALM-w2dev3: elbow pole continuity */ TwistL = LimitTwist(lUA, lLA, clipLUA, twistLimitDeg); TwistR = LimitTwist(rUA, rLA, clipRUA, twistLimitDeg); }
        // run25 PM 2:35 stopgap: twist of the upper arm about its own bone axis relative to the clip pose; excess beyond the limit is removed (deltoid cap lump)
        static float LimitTwist(Transform a, Transform b, Quaternion clip, float lim)
        {
            if (a == null || b == null) return 0f;
            Vector3 ax = b.localPosition.normalized; Quaternion d = Quaternion.Inverse(clip) * a.localRotation;
            Vector3 v = new Vector3(d.x, d.y, d.z); Vector3 pr = Vector3.Dot(v, ax) * ax; Quaternion tw = new Quaternion(pr.x, pr.y, pr.z, d.w);
            if (tw.x * tw.x + tw.y * tw.y + tw.z * tw.z + tw.w * tw.w < 1e-8f) return 0f;
            tw = Quaternion.Normalize(tw); tw.ToAngleAxis(out float ang, out Vector3 tax); if (ang > 180f) ang -= 360f; float sgn = Vector3.Dot(tax, ax) >= 0f ? 1f : -1f; float t = ang * sgn;
            if (Mathf.Abs(t) > lim) { float ex = t - Mathf.Sign(t) * lim; a.localRotation = a.localRotation * Quaternion.AngleAxis(-ex, ax); }
            return t;
        }
        static void NoArms() { }   // fall: arms come from the clip; the follow still runs on the clavicles
        int buoyHeld = -1, heldReach; float buoyNewT; bool inbInit; bool resetSnap, snapAll, holdAll; /* #125 DT0-HOLD-v1 */ public void ResetSmoothing() { resetSnap = true; } float freeX, turnX, leanX; public float leanFallDegPerS = 60f; float kneeDrop, worldLeanS, relB1S, b1Slide; public float RelB1 { get; private set; } public float B1Slide => b1Slide; public float b1SlideGain = 0.004f, b1SlideMax = 0.15f; public float TurnW { get; private set; } SkierClavicleDrive clavicle; SkierCorrectiveShapes correctives; SkierForearmTwist forearmTwist;   // #125 FOREARM-TWIST-v1
        public float ballTau = float.NaN;   // seconds to the next ball (+) / since the last (-); set by the game
        public bool kneeRateOn = true; public bool kneeFrontRateOn = true; public float kneeFrontRate = 240f;   /* #125 KNEE-IK-v5 */ public float kneeExtRate = 216f,   /* KNEE-IK-v6 r2: rear 240->216 deg/s (ik7 r1 rear 60 fps substep 4.6 deg at f433-434 = limit 4.0 + ~0.6 overshoot) */  kneeRateMaxShift = 0.06f;   /* #125 KNEE-IK-v3 */
        public bool pwSmoothOn = false; public float pwK = 12f;   /* KNEE-IK-v4 V1: pelvis low-pass OFF, wide roll gate */ Vector3 pwOffL; bool pwInit;   /* #125 KNEE-IK-v2 run C */
        public float kdKneeK = 6f, kdApplyK = 8f, kdOnDeg = 160f, kdOffDeg = 150f; float kdKneeF = 180f, kdApplied; bool kdOn;   /* #125 KNEE-IK-v2 */
        public bool kneeIkOn = true; public float rollCapGlide = 128f, rollCapB1 = 140f, rollRampS = 0.2f, rollMaxDeg = 18f; float rollW, rollPreR = -1f; float KneeLoopR = 180f; public float PelvisRollDeg { get; private set; }   /* #125 KNEE-IK-v1 */
        public float FootErrF { get; private set; } public float FootErrR { get; private set; }
        public Vector3 HandR { get; private set; }
        public float ReleaseL { get; private set; }
        SkierHandleGrip handleGrip;   // #125 HANDS-GRIP-v4
        SkierElbowWeightFix elbowFix; SkierShoulderWeightFix shoulderFix;   // #125 FOREARM-v1
        public SkierHandleGrip HandleGrip => handleGrip;   // #125 HANDS-GRIP-v4: SkiViewGame seats the handle on the palms' bar centres
        public const bool LeftFootForward = true;   // #125 GRIP RULING: lead foot = LEFT (Solve: fb = frontBoot -> aF = AnkleTarget(fb) -> TwoBone(lUL, lLL, lF, aF, ..); not configurable)
        public float ReleaseR { get; private set; }

        Transform[] boneById;
        bool[] boneTried;
        Transform[] boneScan;
        static string[] bonePlain, boneMix;
        /// <summary>Cached humanoid bone. The mixamorig name fallback scans once and never rebuilds strings per frame.</summary>
        public Transform CachedBone(HumanBodyBones b) { return B(b); }
        Transform B(HumanBodyBones b)
        {
            if (animator == null) return null;
            int id = (int)b, n = (int)HumanBodyBones.LastBone;
            if (id < 0 || id >= n) return null;
            if (boneById == null || boneById.Length != n) { boneById = new Transform[n]; boneTried = new bool[n]; }
            if (boneTried[id]) return boneById[id];
            Transform t = null;
            if (animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman)
                t = animator.GetBoneTransform(b);
            if (!t) t = FindBoneFallback(b);
            boneById[id] = t;
            boneTried[id] = true;
            return t;
        }
        Transform FindBoneFallback(HumanBodyBones b)
        {
            int id = (int)b;
            EnsureBoneNames();
            if (id < 0 || id >= bonePlain.Length) return null;
            if (boneScan == null) boneScan = animator.GetComponentsInChildren<Transform>(true);
            string plain = bonePlain[id], mix = boneMix[id];
            for (int i = 0; i < boneScan.Length; i++)
            {
                var t = boneScan[i];
                if (t == null) continue;
                string name = t.name;
                if (name == mix || name == plain || BoneNameTail(name, plain)) return t;
            }
            return null;
        }
        static bool BoneNameTail(string name, string plain)
        {
            int c = name.LastIndexOf(':');
            if (c < 0) return false;
            int start = c + 1;
            return name.Length - start == plain.Length && string.CompareOrdinal(name, start, plain, 0, plain.Length) == 0;
        }
        static void EnsureBoneNames()
        {
            if (bonePlain != null) return;
            int n = (int)HumanBodyBones.LastBone;
            bonePlain = new string[n];
            boneMix = new string[n];
            for (int i = 0; i < n; i++)
            {
                bonePlain[i] = ((HumanBodyBones)i).ToString();
                boneMix[i] = "mixamorig:" + bonePlain[i];
            }
        }
        bool bootsFixed125;
        public float pivotLegFrac = 0.97f, pivotHip = 155f, twistLimitDeg = 180f;   /* pre25p: limit 40 left the lump and pulled the left hand 8 cm off the handle; measure only */ public float PivotW { get; private set; } public float TwistL { get; private set; } public float TwistR { get; private set; } Quaternion clipLUA, clipRUA, clipLLA, clipRLA;
        float ceilL125, ceilR125;   // P1a ceiling guard state
        bool bootsAligned125; Transform bootsVf125; Vector3 bootsFront125;
        /// <summary>P1a: call after a ski / kit swap so the boots are re-seated on the next Build.</summary>
        public void MarkBootsDirty() { bootsAligned125 = false; }
        /// <summary>FALLS-211: map presentation mode → optional typed clip; falls back to Mixamo fall.</summary>
        AnimationClip ActiveFallClip()
        {
            if (fallPresentMode == 1 && fallOtf != null) return fallOtf;
            if (fallPresentMode == 2 && fallEdge != null) return fallEdge;
            if (fallPresentMode == 3 && fallHandle != null) return fallHandle;
            return fall;
        }
        /// <summary>Called from SkiViewGame.LatchFallPresent — thin clip select into mixer slot 5 when typed clips exist.</summary>
        public void SetFallPresent(byte mode)
        {
            fallPresentMode = mode;
            EnsureFallSlot();
        }
        void EnsureFallSlot()
        {
            var want = ActiveFallClip();
            if (want == null || want == fallBound) return;
            if (!built || !graph.IsValid() || !mix.IsValid()) { fallBound = want; return; }
            var old = mix.GetInput(5);
            if (old.IsValid()) { mix.DisconnectInput(5); old.Destroy(); }
            var cp = AnimationClipPlayable.Create(graph, want);
            cp.SetApplyFootIK(false); cp.SetTime(0); cp.Pause();
            graph.Connect(cp, 0, mix, 5);
            fallBound = want;
        }
        public void RebindAnimator(Animator newAnim)
        {
            if (newAnim == null || ReferenceEquals(animator, newAnim)) return;
            if (graph.IsValid()) graph.Destroy();
            built = false;
            clavicle = null; handleGrip = null; correctives = null; forearmTwist = null; spine2 = null;
            animator = newAnim;
            Build();
        }

        void Build()
        {
            // Seat kit FrontBoot / RearBoot (heel origin, +Z toes) so AnkleTarget lands on the V3 front-ankle locator.
            // Do not use FrontBoot.position: AlignSkiV3207 applies +90 X from the FBX-space mesh, but the FrontBoot empty
            // may already be in flattened local space (0,0,+0.145), so world Z stays at the stance mid and the front foot
            // sits ~8 cm behind the visible heel cup. Use the V3 root along the ski plus the locator's authored 0.145 m tip offset.
            if (!bootsAligned125 || bootsVf125 == null || !bootsVf125.gameObject.activeInHierarchy || frontBoot == null || frontBoot.localPosition != bootsFront125) AlignKitBootsToV3();   // P1a: once (was every Drive); redone only if the active V3 ski changes or the boot was moved; MarkBootsDirty() forces it
            if (built && graph.IsValid()) return;
            if (animator == null) return;
            boneById = null; boneTried = null; boneScan = null;
            graph = PlayableGraph.Create("SkierRig");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "skier", animator);
            mix = AnimationMixerPlayable.Create(graph, NCLIP);
            var clips = new[] { idle, pull, edge, fallen, start, fall, standUp, leanL, leanR };
            for (int i = 0; i < NCLIP; i++)
            {
                if (clips[i] == null) continue;
                var cp = AnimationClipPlayable.Create(graph, clips[i]);
                cp.SetApplyFootIK(false); cp.SetTime(i < 4 ? i * 0.37 : 0); if (i >= 7) cp.Pause();
                if (i >= 4 && i < 7) cp.Pause();   // one-shots: time is set explicitly from the action clock
                graph.Connect(cp, 0, mix, i);
            }
            if (!baseSet) { baseLocal = transform.localPosition; baseSet = true; }
            output.SetSourcePlayable(mix);
            hips = B(HumanBodyBones.Hips); spine = B(HumanBodyBones.Spine); chest = B(HumanBodyBones.Chest) ?? spine;
            lUL = B(HumanBodyBones.LeftUpperLeg); lLL = B(HumanBodyBones.LeftLowerLeg); lF = B(HumanBodyBones.LeftFoot); lT = B(HumanBodyBones.LeftToes);
            rUL = B(HumanBodyBones.RightUpperLeg); rLL = B(HumanBodyBones.RightLowerLeg); rF = B(HumanBodyBones.RightFoot); rT = B(HumanBodyBones.RightToes);
            // #125 Diego runtime: clavicle rhythm + corrective shapes (Init caches the bind pose here, before the first Drive)
            if (clavicle == null) { clavicle = animator.GetComponent<SkierClavicleDrive>(); if (!clavicle) clavicle = animator.gameObject.AddComponent<SkierClavicleDrive>(); clavicle.animator = animator; clavicle.Init(); }
            if (clavicle != null) clavicle.maxDeg = 15f;   // run25 PM 1:31: f313 'arm behind the head' was the drawn shoulder/deltoid lifted to head height by a 35 deg clavicle swing (bones go down to the handle)
            if (handleGrip == null) { handleGrip = animator.GetComponent<SkierHandleGrip>(); if (!handleGrip) handleGrip = animator.gameObject.AddComponent<SkierHandleGrip>(); handleGrip.animator = animator; handleGrip.leftFootForward = LeftFootForward; handleGrip.Init(); }   // #125 Diego: hook grip + bar seat (HANDS-GRIP-v3)
            // P1a: removed from use (patched 0 verts on the 210 body); if (elbowFix == null) { elbowFix = animator.GetComponent<SkierElbowWeightFix>(); if (!elbowFix) elbowFix = animator.gameObject.AddComponent<SkierElbowWeightFix>(); elbowFix.animator = animator; elbowFix.Init(); }   // #125 FOREARM-v1: right-elbow weight steps (v3m) -> mirrored left split
            // P1a: removed from use (patched 0 verts on the 210 body); if (shoulderFix == null) { shoulderFix = animator.GetComponent<SkierShoulderWeightFix>(); if (!shoulderFix) shoulderFix = animator.gameObject.AddComponent<SkierShoulderWeightFix>(); shoulderFix.animator = animator; shoulderFix.Init(); }   // #125 SHOULDER-STOPGAP-v1: medial Arm weight on neck/trapezius (v3m)
            if (correctives == null) { correctives = animator.GetComponent<SkierCorrectiveShapes>(); if (!correctives) correctives = animator.gameObject.AddComponent<SkierCorrectiveShapes>(); correctives.animator = animator; correctives.Init(); }
            if (forearmTwist == null) { forearmTwist = animator.GetComponent<SkierForearmTwist>(); if (!forearmTwist) forearmTwist = animator.gameObject.AddComponent<SkierForearmTwist>(); forearmTwist.animator = animator; forearmTwist.Init(); }   // #125 FOREARM-TWIST-v1
            lUA = B(HumanBodyBones.LeftUpperArm); lLA = B(HumanBodyBones.LeftLowerArm); lH = B(HumanBodyBones.LeftHand);
            rUA = B(HumanBodyBones.RightUpperArm); rLA = B(HumanBodyBones.RightLowerArm); rH = B(HumanBodyBones.RightHand);
            if (lH && rH) { handBindL125 = lH.localPosition; handBindR125 = rH.localPosition; handBind125 = true; }
            neck = B(HumanBodyBones.Neck); head = B(HumanBodyBones.Head);
            foreach (var t in animator.GetComponentsInChildren<Transform>(true)) if (t.name == "mixamorig:Spine2") { spine2 = t; break; }
            fallBound = fall;
            built = true;
        }

        /// <param name="load">0 = slack/slow boat, 1 = full pull</param>
        /// <param name="carve">0..1 carve rate</param>
        /// <param name="pylon">tow point (world)</param>
        /// <param name="turnReach">0..1: how far into the buoy turn (outside hand releases)</param>
        /// <param name="action">pass 11: DeepStart (stance IK on, deep crouch, "Pull Heavy Object Start" as the upper-body base) or
        /// Fall (fall clip, then treading water; no stance IK)</param>
        /// <param name="actionT">seconds since the action began</param>
        /// <param name="depth">DeepStart only: 1 = sitting back in the water, 0 = up on the ski</param>
        [Tooltip("#125 SIM-JUMP-v2: seconds to ease the world lean through upright when the ski heading crosses the rope line (was one frame)")]
        public float perpFlipTime = 0.3f;
        float perpSideS = 1f; bool perpSideInit;
        /// <summary>#125 TURNFIX (Scott, build 203: "a weird kind of edge change the wrong way and then corrects himself"). false (default): the
        /// turn's world lean is in the ski's roll plane on the ski-edge side, signed and eased at 140 deg/s, so the body stays stacked on the
        /// edge from the reach through the ball and the exit, and passes upright only at the real edge change. true: run23/24 rope-perpendicular lean.</summary>
        public bool worldLeanRopePerp125 = false;
        /// <summary>POSE-206: in the turn the world lean is the ski roll + at most poses.bodyExtraDeg (body follows the ski on both sides), not max(pose lean, ski roll). false = r6b22.</summary>
        public bool bodyFollowsSki206 = true;
        // REF211-APEX (MOTION-REF.md sha 59b84dae, Karthik ruling 1, Nov 13 2026): apex lean follows the side-on footage, on the VISUAL rig pose only.
        // Old: body within ski roll +2 deg (poses.bodyExtraDeg), about 44 deg at the apex (visEdge 42 + 2). New: 59-69 deg ankle-to-shoulder, target 64 mid-band.
        // The +2 cap is lifted only inside an apex window centred on ball +0.33 s (hold +/-0.07 s, 0.25 s ramps each side). The lift weight is limited
        // per second on the Drive dt (P1a: the per-render-frame presentation dt, same as the ceiling guard / world-lean smoothers), on top of the
        // existing 140 deg/s world-lean rate, so there is no snap. SkierSim and the visible ski edge are unchanged.
        public const float REF211_APEX_LEAN_OLD_DEG = 44f;      // old effective apex lean: ski 42 + bodyExtraDeg 2
        public const float REF211_APEX_LEAN_TARGET_DEG = 64f;   // new target, mid of 59-69
        public const float REF211_APEX_LEAN_MIN_DEG = 59f, REF211_APEX_LEAN_MAX_DEG = 69f;
        // POSE-210m6c #1 (Blake QA-210m6b #2, apex lean 38 OFF peaks 39-60, 1/6 in 59-69): hold +/-0.07 -> +/-0.15 s, lift-weight rate 4/s -> 8/s.
        // env SKIVIEW_APEXHOLD6C=0 = 210m6b values (REF211_APEX_HOLD_OLD_S / REF211_APEX_W_RATE_OLD_PER_S).
        public const float REF211_APEX_T_S = 0.33f, REF211_APEX_HOLD_S = 0.15f, REF211_APEX_RAMP_S = 0.25f;   // seconds after the ball (210m6b: hold 0.07)
        public const float REF211_APEX_W_RATE_PER_S = 8f;       // max change of the lift weight per second (0 -> 1 in 0.125 s), x Drive dt (210m6b: 4)
        public const float REF211_APEX_HOLD_OLD_S = 0.07f, REF211_APEX_W_RATE_OLD_PER_S = 4f;   // POSE-210m6c #1 off
        [Tooltip("POSE-210m6c #1: apex hold 0.15 s / lift rate 8/s (env SKIVIEW_APEXHOLD6C=0 = 210m6b 0.07 s / 4/s)")] public bool apexHold6c = true;
        bool apexHold6cEnv;
        // POSE-210m6c #1b: hold/rate alone left the rig lean at 53-54 (210m6c-dev F8 run, POSELOG6C): the apex lift reached apexW 1.0 but the world-lean blend weight
        // (turn, 0.6-0.8 after the ball at 38 OFF) still mixed the 64 deg target with the ski-roll lean (~44). While the lift is on, that blend uses max(turn, apexW).
        // env SKIVIEW_APEXFULL6C=0 = off.
        [Tooltip("POSE-210m6c #1b: apex lift drives the world-lean blend weight (max(turn, apexW)) (env SKIVIEW_APEXFULL6C=0 = off)")] public bool apexFull6c = true;
        bool apexFull6cEnv;
        // POSE-210m6c #1c: the 59-69 band is ankle-to-shoulder; with #1b the rig lean (LeanTotalDeg) holds 64 but the ankle-mid -> shoulder-mid line reads 55-58
        // (knee/hip flex stand it up; the torso is also capped at maxTorsoWorldDeg 70). The lift target and its clamp are raised by apexA2S6c so the ankle-to-shoulder line lands in the band.
        // env SKIVIEW_APEXA2S6C=<deg 0..12> (0 = rig lean 64, clamp 59-69).
        public const float APEXA2S6C_DEFAULT_DEG = 12f;   // env tests on 210m6c-dev r3 (38 OFF, POSELOG6C ankle->shoulder at ball +0.33 s): +7 57.6-59.9, +10 59.0-61.2, +12 60.0-62.1
        [System.NonSerialized] public float apexA2S6c = APEXA2S6C_DEFAULT_DEG; bool apexA2S6cEnv;
        public bool apexLeanRef211 = true;                      // false = old body-within-ski +2 cap at the apex
        float apexW211; bool ref211PullApplied;
        [Tooltip("POSE-210m6b #3: real-time pull-pose floor after the ball (+0.55..+1.55 s, full +0.80..+1.30) so the n05 pull (hip 162) blends in on short ropes (env SKIVIEW_PULLFLOOR211=0 = off)")] public bool pullFloor211 = true;
        bool pullFloorEnv211; float pullFloorA211;
        public float PullFloorBlend211 => pullFloorA211;          // POSE-210m6b #3: blend toward the pull pose applied this frame (0 = none)
        // POSE-210m6c #3 (Blake QA-210m6b #3, n05 hip 162-176.5 vs 162): (a) the floor blends the pose toward n05 by the floor weight itself (was: only the
        // part above the pose's own pull share, so PullFloorBlend211 read 0 whenever the slalom pull share already met the floor) -> PullFloorBlend211 = 1.0 over
        // ball +0.80..+1.30 s on every turn (real-time clock; falls back to -ballTau if the clock is not valid); (b) the hip-fold trim (closed loop on the rig hip)
        // was scaled by (1 - turn), and turn is still > 0 after the ball at 38 OFF, so the fold that brings the rig hip to 162 was cut; inside the floor it is
        // scaled by (1 - turn * (1 - blend)). env SKIVIEW_PULLHOLD6C=0 = 210m6b pull floor.
        [Tooltip("POSE-210m6c #3: pull floor blends by its weight + hip fold kept inside the floor (env SKIVIEW_PULLHOLD6C=0 = 210m6b)")] public bool pullHold6c = true;
        // POSE-210m6c #2 (Blake QA-210m6b #7, 38 OFF L free palm-to-hip 0.279-0.283 m on B2/B4/B6, limit 0.26): pre-test on 210m6b-dev with
        // SKIVIEW_HANDLELIMIT210M5B=0 gave 0.282/0.278/0.279 (no change: Blake's window is ball +/-0.5 s, before the limiter's +0.42 s latch), so the limiter stays ON
        // and the LEFT free-hand rest target (p0Free: upper-leg root + 0.16 m outboard) moves inboard toward the hip. R free hand (B1/3/5, 0.21 m) untouched.
        // env SKIVIEW_FREEINBOARD6C=<metres 0..0.10> (0 = 210m6b rest). Env tests 0.04 / 0.07 / 0.10: palm-to-hip unchanged (0.258-0.265) - kept at 0.04 as asked; the
        // measured gains came from #2b (straight L lerp, 0.28 -> 0.26) and the #1c apex lean (-> 0.251-0.253).
        public const float FREEINB6C_DEFAULT_M = 0.04f;
        [System.NonSerialized] public float freeInboardL6c = FREEINB6C_DEFAULT_M; bool freeInb6cEnv;
        // POSE-210m6c #2b: the inboard rest alone moved B2/4/6 only 0.282 -> 0.277 m: the free palm at rest is already 0.14-0.22 m from the hip; the median is set by
        // the release / re-grab transit (0.28-0.40 m). Only the L free hand used the horizontal arc about the shoulder (SwingLerp125, GRIP-ELBOW-L A2), which bulges
        // outboard; R uses a straight lerp. With the 65 deg elbow floor (QAFIX-210m4b) and the final wrist cap in place, L now lerps straight like R.
        // env SKIVIEW_LFREESTRAIGHT6C=0 = arc (210m6b).
        [Tooltip("POSE-210m6c #2b: L free hand straight lerp to/from the rest like R (env SKIVIEW_LFREESTRAIGHT6C=0 = shoulder arc)")] public bool lFreeStraight6c = true;
        bool lFreeStraight6cEnv;
        // #2c: L free-hand rest lowered by freeDropL6c (m). Default 0: env tests 0.06 / 0.12 did not move palm-to-hip (0.257-0.259 either way). env SKIVIEW_FREEDROP6C=<m 0..0.15>.
        public const float FREEDROP6C_DEFAULT_M = 0f;
        [System.NonSerialized] public float freeDropL6c = FREEDROP6C_DEFAULT_M;
        bool pullHold6cEnv; float pullFloorW6c, phHip6c = float.NaN, phTurn6c = float.NaN, pullFold6c;
        // #3b (rev 2): the hip-fold trim is scaled by (1 - turn) and turn is 0.6-0.85 at +0.8..+1.3 s, so the rig hip sat off target; scaling it by the floor instead
        // over-folded (trim wound up at its 35 deg clamp during the turn: rig hip 149-156). Now a separate fold term, closed on the rig hip vs pullHip (162), acts only
        // inside the floor (x blend), gain 6/s, clamp -15..+30 deg, and eases back to 0 at 60 deg/s outside it. The original trim path is unchanged.
        [System.NonSerialized] public float pullFoldGain6c = 6f;   // env SKIVIEW_PULLFOLDGAIN6C
        [Tooltip("FRONTKNEE-211 (Blake QA-210m6c-01): n05 front (left) knee closed loop toward poses.pullKnee 137 while the pull floor is on, same 6/s as the hip loop (env SKIVIEW_FRONTKNEE211=0 = 210m6c)")] public bool frontKnee211 = true;
        bool frontKneeEnv211; float frontKneeFix211; [System.NonSerialized] public float frontKneeGain211 = 11f;   // env SKIVIEW_FRONTKNEEGAIN211 (0..12); 211m0 default (Blake QA-210m6c-01 ~11/s)
        public const float FRONTKNEE211_MIN = -10f, FRONTKNEE211_MAX = 40f, FRONTKNEE211_OUT_DPS = 60f;   // deg added to the commanded knee (pelvis height via CrouchForKnee); eases out when the floor is off
        public const float PULLFOLD6C_GAIN = 6f, PULLFOLD6C_MIN = -15f, PULLFOLD6C_MAX = 30f, PULLFOLD6C_OUT_DPS = 60f;
        // 6e-D HERO POSE (Justin GATE_211 P1/P2, checklist f65e1f45; style-B gate 6e-D2, 37d72d8e): VISUAL rig only, timed on the SkierSim ball clock (pfT211 / -ballTau); SkierSim untouched.
        // Pull +0.80..+1.30 s: HipDeg (neck -> hip-mid -> knee-mid) 108 -> 129, front KneeDeg 126 -> 159 (deep sit early, then elongation); wakes from +1.30 s:
        // front knee eases 159 -> 145 by +1.45 s (never > 155). Retargets the existing n05 hip/knee loops (pullHold6c / frontKnee211). Default OFF = 6d2b.
        // 6e-D2 (Justin ruling 12:00 PM CT Nov 20, checklist 37d72d8e): the deep-sit retarget is the style-B (Charlie) row ONLY. Default/originals (KESTREL/LINNET/OSPREY/HARRIER)
        // and A Wade keep the n05 pull (hip ~162 / knee ~137, lean 30-42; wade-charlie-motion v2 has no measured Wade pull row: its 6 HAND pull rows are "not gradable").
        // ON only when SKIVIEW_HERO6E=1 AND the style is B (env SKIVIEW_STYLE6E=B|CHARLIE or arg -style6e B). Anything else = 6d2b n05 targets (hero6e false).
        public bool hero6e = false; bool hero6eEnv; public string style6e = ""; public float HeroHip6e { get; private set; } = 162f; public float HeroKnee6e { get; private set; } = 137f;
        public static bool IsStyleB6e(string s) { s = (s ?? "").Trim().ToUpperInvariant(); return s == "B" || s == "CHARLIE" || s == "STYLE_B" || s == "STYLEB"; }
        public const float HERO6E_HIP0 = 108f, HERO6E_HIP1 = 129f, HERO6E_KNEE0 = 126f, HERO6E_KNEE1 = 159f, HERO6E_WAKE_KNEE = 145f, HERO6E_WAKE_KNEE_MAX = 155f, HERO6E_WAKE_EASE_S = 0.15f, HERO6E_PULLFOLD_MAX = 50f;
        // 6e-D2b (Justin final B ruling 12:49-12:55 PM CT Nov 20, checklist 3dce1e97; Ray wade-charlie-motion v2 csv row 107, value_source=HAND, B-C395 B2, DidG8NUeocg
        // 39.5 OFF, +-10 deg, overlay frames/B_C395_B2_pull_HAND.jpg): piecewise-linear B curve on the ball clock through Charlie's measured points
        // f1199 +0.80 s hip 108 / knee 126, f1211 +1.00 s 124 / 149, f1223 +1.20 s 129 / 159, with the pull KEY FRAME +0.83..+0.93 s inside Justin's bands
        // (hip ~114 in 108-129, knee 130-138, cap <=150) and the wake cap knee <=155 from +1.30 s reached without a snap (was: smoothstep 0.80..1.30 that read
        // knee 126-132 at the key frame, 138 at +1.00 and snapped 159 -> 155 at +1.30). Lean is NOT changed here (B lean 51-58 is graded only).
        static readonly float[] HERO6E_T = { 0.80f, 0.83f, 0.88f, 0.93f, 1.00f, 1.20f, 1.30f, 1.45f };
        static readonly float[] HERO6E_HIPK = { 108f, 110f, 114f, 117f, 124f, 129f, 129f, 129f };
        static readonly float[] HERO6E_KNEEK = { 126f, 131f, 134f, 137f, 149f, 159f, 155f, 145f };
        static float Knots6e(float[] tk, float[] vk, float t) { if (t <= tk[0]) return vk[0]; for (int i = 1; i < tk.Length; i++) if (t <= tk[i]) return Mathf.Lerp(vk[i - 1], vk[i], Mathf.InverseLerp(tk[i - 1], tk[i], t)); return vk[vk.Length - 1]; }
        // POSE-210m6b #2b (Blake QA-210m5 #2 "confirm the peak lands at ball +0.33 s"): the apex weight was timed on -ballTau, which is distance-based and after the
        // ball runs ~0.2-0.6x real time at 38 OFF (SkierSim autopilot replay: -ballTau = 0.33 at real +1.0 s at 38 OFF, +0.30 s at 15 OFF), so at 38 OFF the lift
        // stayed on through the pull (+0.9..+1.5) and would also block the #2 lean-ease skip and the #3 pull floor. Now timed on the REF211 real-time ball clock
        // (pfT211) when it is valid; falls back to -ballTau otherwise. env SKIVIEW_APEXCLOCK211=0 = 210m6 behaviour (-ballTau).
        [Tooltip("POSE-210m6b #2b: time the REF211 apex lift on the real-time ball clock (env SKIVIEW_APEXCLOCK211=0 = old -ballTau timing)")] public bool apexRealClock211 = true;
        bool apexClkEnv211;
        public float ApexLiftW211 => apexW211;                  // for Blake's per-frame log

        // REF211-POSE-FIX-210m2 (Diego, Nov 13 2026; Blake QA-210m1 SV-POSE-210m1-001/-002 + Justin post-apex lean snap). MOTION-REF.md sha 59b84dae.
        // Root causes (README-POSE-FIX-210m2.md): (a) all 10 SkiViewLake scenes serialize regrabDoneTau 0.2 / freeRelTauStart 1.25 / regrabTime125 0.45 /
        // lRelRampS 0.58, so Ray's C1/C2 code defaults never ran; (b) ballTau is distance / boat speed (SkiViewGame.cs:893-895), so at 38 OFF it runs
        // ~1.7-2.0x real time before the ball and 0.1-0.4x after it; (c) FinalLimit125 pulls the free wrist onto the bar end at +1/6 per frame as soon as
        // the release weight dips (pullW125); (d) the handle-arm straight weight rides on that short release, then the post-latch wake spot bends both
        // elbows (~80-100 interior) at the ball. The fix drives release, re-grab and the kept-arm straight weight from a REAL-TIME ball clock, in code
        // (scene values cannot defeat it), and eases the body lean after the ball. SkierSim untouched. Each part has a switch; env SKIVIEW_POSEFIX211=0 = all off.
        [Tooltip("REF211-POSE-FIX: free-hand release / re-grab, kept-arm straight weight and seat on a real-time ball clock (MOTION-REF). false = 210m2 behaviour")]
        public bool poseFix211Release = true;
        [Tooltip("REF211-POSE-FIX: ease the visible body lean after the ball (SmoothDamp on the lean axis, capped deg/s). false = 210m2 behaviour")]
        public bool poseFix211Lean = true;
        public const float PF211_REL_ON_S = -0.40f, PF211_REL_FULL_S = -0.18f;        // release onset / fully off (s rel. ball, real time)
        public const float PF211_RG_T0_S = 0.00f, PF211_RG_MIN_S = 0.22f, PF211_RG_MAX_S = 0.34f;   // the free hand starts back at the ball (real time), duration from its path length
        public const float PF211_REGRAB_WRIST_M = 0.035f;   // free wrist step per 1/60 s on the re-grab (2.1 m/s; 2 cm could not catch the handle before the pull)
        public const float PF211_KW_ON0_S = -0.60f, PF211_KW_ON1_S = -0.34f, PF211_KW_OFF0 = 0.35f, PF211_KW_OFF1 = 1.0f;   // kept arm straight: fades in before the other hand lets go, fades out over this part of the re-grab
        public const float PF211_RG_TAIL_S = 0.25f, PF211_SEAT_BAND = 0.05f;                                     // FinalLimit seat weight = 1 - smoothstep(release / band)
        public const float PF211_WAKE_RAMP_S = 0.30f;                                   // post-latch wake/pull spot ramp (was 0.06 s)
        public const float PF211_RATE_TAU_S = 0.05f, PF211_RATE_MIN = 0.4f, PF211_RATE_MAX = 3f;   // ballTau rate (dTau/dt) estimate
        public const float PF211_D_FREEZE_S = -0.05f, PF211_D_DEFAULT_M = 0.35f;        // free-hand path length used to size the re-grab
        public const float PF211_LEAN_ST_OUT_S = 0.035f, PF211_LEAN_ST_IN_S = 0.12f, PF211_LEAN_MAX_DPS = 105f;   // 105 deg/s = 1.75 deg/frame at 60 fps
        // QAFIX-210m4 (Blake QA-210m3 D-01 / B6 / re-grab speed): see README-QAFIX-210m4.md. SKIVIEW_QAFIX210M4=0 turns all four off (A/B).
        public const float PF211_CLK_MAX_RATE = 4f;       // pre-ball clock: never runs backwards, at most 4x real time forwards (2x lagged the 38 OFF onset to -0.25 s in the replay)
        public const float PF211_LATCH_MIN_REL = 0.5f;    // bar latch only after a real release (peak release >= 0.5) and after the ball
        public const float PF211_ELBOW_FLOOR_DEG = 65f, PF211_ELBOW_GRIP_FLOOR_DEG = 50f;   // QAFIX-210m4b: hard floor on the free-arm elbow interior angle, every ball (B4 75-105 is the MOTION-REF target, not clamped)
        [Tooltip("QAFIX-210m4: monotonic ball clock, latch guard, release-side lock and hip-relative free-wrist cap (POSEFIX211 path only)")] public bool qaFix210m4 = true;
        bool qf4EnvInit, qf4PreRun, qf4HipInit; float qf4RelPrev; Vector3 qf4HipCurL, qf4HipCurR, qf4HipPrevL, qf4HipPrevR; int qf4WristCapN, qf4ElbFloorN;
        public int QaFix210m4WristCaps => qf4WristCapN;   // frames where the hip-relative wrist cap acted (log/telemetry)
        public int QaFix210m4ElbowFloors => qf4ElbFloorN;   // frames where the 65 deg elbow floor acted
        // HANDLE-LIMIT-210m5b (Justin 7:04): (1) cap from the latch: tA = max(+0.42 s, first frame both hands are on the bar after the ball) .. +1.40 s.
        // 1.8 m/s over every window >= 0.1 s (checked against the limited points 0.1..0.2 s back; any longer window splits into >= 0.1 s pieces, so
        // the triangle inequality bounds it too) plus a 2.5 m/s per-frame ceiling. Both caps blend in from 6 m/s over the first 0.05 s after tA
        // (no re-grab hitch) and ramp out after +1.40 (+30 m/s per s) until the lag is gone (no step).
        // (2) soft handle-to-hip distance band 0.26..0.40 m on the pull pose (fades in over 0.15 s from tA, out over 0.15 s after +1.40): a first-order
        // pull (tau 0.12 s, <= 0.5 m/s and <= 2 cm per frame) of a horizontal offset toward the boat (rope line), applied BEFORE the speed cap so the cap still holds.
        // Both hands get the same delta (one SolveArms) so they stay on the bar; Karthik's per-frame limits are respected: on the re-grab the
        // wrists vs the hips never step more than 2 cm per 1/60 s beyond what they would without this delta, and the upper-arm direction never
        // steps more than 15 deg per frame beyond the un-offset pose; hands that cannot reach (bar width change > 1 cm) back the delta off
        // (halve x3, then 0). Pose/rig layer only. SKIVIEW_HANDLELIM211=0 = speed cap off, SKIVIEW_HANDLEDIST211=0 = distance band off.
        public const float HL5_CAP_MPS = 1.8f, HL5B_FRAME_MPS = 2.5f, HL5B_T0 = PF211_RG_T0_S + PF211_RG_MAX_S, HL5B_T1 = 1.40f, HL5B_BLEND_S = 0.05f, HL5B_CAP_HI_MPS = 6f, HL5B_WIN_S = 0.1f;   // tA follows the earlier re-grab
        public const float HL5_RAMP_MPS2 = 30f, HL5_CATCHUP_MPS = 6f;
        public const float HD5_MIN_M = 0.26f, HD5_MAX_M = 0.40f, HD5_TAU_S = 0.12f, HD5_RATE_MPS = 0.5f, HD5_FADE_S = 0.15f, HD5_ELEV_DEG = 15f, HD5_BAR_TOL_M = 0.01f;
        // 6e-P4r (GATE_211 P4 + OSPREY rank-1 gate, checklist 37d72d8e; all styles; re-staged 2026-11-20 so every value traces to Ray MOTION-REF 211): the RELEASED
        // (free) hand is held "relaxed and low" (MOTION-REF binding rule "Free hand while released", TW MP6 owner-set; phase 3 row "Free arm (build)"; grading row 3):
        //   - PALM <= 0.25 m from its OWN hip (target 0.23 = 0.25 - 2 cm margin). Palm = hand bone + 1/2 (middle-proximal - hand), the hand rotation is kept, so the
        //     palm offset is constant while the hand translates.
        //   - interior elbow 75..105 deg (target 76..104 = 1 deg inside),
        //   - palm BELOW the shoulder-hip midpoint (along that side's hip->shoulder line). Replaces the untraced v1 "own side of the midline" rule.
        // Weight = smoothstep of that side's release weight (0.20 -> 0.80), so it follows the release (-0.40 s) and fades with the re-grab (by +0.46 s); rate-limited
        // world offset (P4_RATE_MPS), only that arm is re-solved. Runs after 6e-P3r and BEFORE WristCapLast211. SkierSim untouched. env SKIVIEW_ARM6E_P4=0 = off.
        [Tooltip("6e-P4r: free palm <=0.25 m from its own hip, elbow 75-105, below the shoulder-hip midpoint; env SKIVIEW_ARM6E_P4=0 = off")] public bool arm6eP4 = true; bool arm6eP4Env;
        public const float P4_HIP_M = 0.23f, P4_ELB_MIN = 76f, P4_ELB_MAX = 104f, P4_REL0 = 0.20f, P4_REL1 = 0.80f, P4_RATE_MPS = 1.0f, P4_MAX_OFF_M = 0.45f;
        Vector3 p4OffL, p4OffR; float p4WL, p4WR; Transform p4MidL, p4MidR; bool p4MidInit;
        public float P4WeightL6e => p4WL; public float P4WeightR6e => p4WR;
        // 6e-P3r (GATE_211 P3 + OSPREY rank-1 gate, checklist 37d72d8e; all styles; re-staged 2026-11-20 so every value traces to Ray MOTION-REF 211 / PT2 v2):
        //  P3a REACH (ball -0.40 .. +0.06 s at full weight; MOTION-REF timeline "free-hand release onset -0.40 +-0.10" .. "reach key frame -0.07..+0.06"): every arm
        //      that holds the bar is extended to interior elbow >= 166 deg (MOTION-REF binding rule + phase 3 "handle-arm elbow >=165, held >=0.30 s", TW MP1; PT2 v2.1
        //      GW@2:40 / C20 "handle arm fully straight"). 0.46 s at full weight covers the 0.30 s hold. No hip pull on the reach (PT2 v2.1: hand 3.5-4 shoulder widths out).
        //  P3b PULL (ball +0.73 .. +1.30 s at full weight; MOTION-REF phase 5 "handle back at the hip by +0.83 +-0.10" .. "first wake +1.13..+1.30"): the handle centre
        //      is pulled to <= 0.15 m from the LEAD (front-foot, LeftFootForward) hip (MOTION-REF phase 5 "handle distance", TW MP8 ruling; Justin OSPREY gate 0.15 at
        //      every buoy), while each holding elbow is kept >= 90 deg (MOTION-REF phase 5 "elbows ~90 bend; ruling 90-120", TW MP8). No elbow straightening on the pull.
        // One common world delta for the holding hands (they stay on the bar), faded over P3_FADE_S outside each window and rate-limited (P3_RATE_MPS). While P3b is
        // active the 210m5b soft hip-centre band (0.26..0.40, from Ray's 0.29-0.38) yields to 0.06..0.25 m (0.25 = the 0.15 lead-hip ruling + half the 0.18 m hip width;
        // 0.06 = anti-penetration floor, engineering). Wrist <= shoulder is left to the Skyward Ceiling Guard (runs before). Runs after HandleLimit210m5 and BEFORE
        // WristCapLast211 (the re-grab per-frame caps still win). SkierSim untouched. env SKIVIEW_ARM6E_P3=0 = off (6e-D2 arms).
        [Tooltip("6e-P3r: reach handle arm >=166 (-0.40..+0.06 s) + pull handle <=0.15 m from the lead hip (+0.73..+1.30 s); env SKIVIEW_ARM6E_P3=0 = off")] public bool arm6eP3 = true; bool arm6eP3Env;
        public const float P3_ELBOW_DEG = 179.4f, P3A_T0 = -0.40f, P3A_T1 = 0.06f, P3B_T0 = 0.73f, P3B_T1 = 1.30f, P3_FADE_S = 0.08f, P3_RATE_MPS = 1.2f;
        // 6e2 (Diego 2026-11-20, 6d2c self-check addendum F; SkierSim untouched). Pose layer only; master switch SKIVIEW_6E2=0 = exact 6d2c values.
        //  K1   FRONTKNEE211_MAX 40 -> 60 deg (6d2c POSELOG: frontKneeFix211 saturates at +40 while the front knee sits at 122-128; K1 133-137, Karthik 12:26). env SKIVIEW_6E2_K1=0 = 40.
        //  P3b  internal pull target 0.15 -> 0.13 m from the lead hip (6d2c dumps 0.163-0.167 m on hand bones vs the 0.15 ruling; rig measures the bar seat). Floor 0.06 kept. env SKIVIEW_6E2_HIP=0 = 0.15.
        //  P3b  elbow floor 90 -> 90.5 deg (6d2c L elbow 89.99 rounds to FAIL in the 90-120 band). env SKIVIEW_6E2_ELB=0 = 90.
        //  B    HERO6E_PULLFOLD_MAX 50 -> 85 deg (B only, inert unless SKIVIEW_HERO6E=1 + STYLE6E=B; 6d2c B fold saturates at 50 with hip 146-152 vs 108-129). env SKIVIEW_6E2_BFOLD=0 = 50.
        // 6e2-K1C pelvis crouch (Karthik GO 14:20; pose layer only, SkierSim untouched). 6d2d POSELOG: frontKneeFix211 saturates at +60 while the front knee sits 122-132 on the
        //  first pull, because the knee-IK trim (kneeTrim) closes on the STRAIGHTER leg (= rear, 136-144) and pulls the pelvis back down. Inside the pull floor, default/osprey/A only
        //  (inert when hero6e/B is on), the trim now closes on the FRONT knee instead, so pelvis height settles where the front knee holds ~137. Guard (Ray v3 "rear can't lock"):
        //  control fades back to the straighter leg as the rear knee goes K1C_REAR_SOFT -> K1C_REAR_HARD. Off: SKIVIEW_K1CROUCH=0 (exact 6d2d).
        // 6d2f-WA wake absorb (see the use site). Keyframe source: ray/wake-absorb-6d2f/WAKE-KNEE-ABSORB-6d2f.md (sha256 79c6a632..., Ray 16:55), front = rear knee,
        //  one curve for all ropes. Keys are t vs WAKE 1; W1 = ball +1.20 (MOTION-REF rows 19-21: W1 ball +1.13..+1.30; Ray: onset ~+1.0, deepest ~+1.35..+1.50, recovered ~+2.1).
        //  -0.35 137 (n05 pull key) | -0.20 125 (Ray interpolation) | 0.00 111 (Hb3k S3a @3:04) | +0.15..+0.30 105 (Charlie 39.5 B3 102/102) | +0.40 115 (Ray interpolation) | +0.90 123 (Asher 41 f0335).
        public const float WAKEABS_W1 = 1.20f, WAKEABS_EASE_S = 0.15f, WAKEABS_GAIN = 11f, WAKEABS_FIX_MAX = 45f, WAKEABS_OUT_DPS = 60f, WAKEABS_FLOOR_DEG = 8f;
        static readonly float[] WAKEABS_KT = { -0.35f, -0.20f, 0.00f, 0.15f, 0.30f, 0.40f, 0.90f }, WAKEABS_KK = { 137f, 125f, 111f, 105f, 105f, 115f, 123f };
        static int wakeAbsOn = -1; [System.NonSerialized] public float wakeAbsW, wakeAbsFix, wakeAbsTgt = 180f;
        static bool WakeAbsorbOn { get { if (wakeAbsOn < 0) { wakeAbsOn = System.Environment.GetEnvironmentVariable("SKIVIEW_WAKEABSORB") == "0" ? 0 : 1;
            Debug.Log("[SkiView] wakeabsorb " + (wakeAbsOn == 1 ? "ON (both knees, W1 = ball +" + WAKEABS_W1 + " s, keys 137/125/111/105/105/115/123 at W1 -0.35/-0.20/0/+0.15/+0.30/+0.40/+0.90, pelvis only, Ray WAKE-KNEE-ABSORB-6d2f 79c6a632)" : "OFF") + " (SKIVIEW_WAKEABSORB), 6d2f-WA"); } return wakeAbsOn == 1; } }
        static float WakeAbsT(float tBall) => float.IsNaN(tBall) ? float.NaN : tBall - WAKEABS_W1;
        static float WakeAbsorbW(float tw) { if (float.IsNaN(tw) || tw <= WAKEABS_KT[0] - 0.05f || tw >= WAKEABS_KT[WAKEABS_KT.Length - 1]) return 0f; return tw < WAKEABS_KT[0] ? Mathf.SmoothStep(0f, 1f, (tw - WAKEABS_KT[0] + 0.05f) / 0.05f) : 1f; }
        static float WakeAbsTarget(float tw) { if (float.IsNaN(tw)) return 180f; if (tw <= WAKEABS_KT[0]) return WAKEABS_KK[0]; for (int i = 1; i < WAKEABS_KT.Length; i++) if (tw <= WAKEABS_KT[i]) return Mathf.Lerp(WAKEABS_KK[i - 1], WAKEABS_KK[i], (tw - WAKEABS_KT[i - 1]) / (WAKEABS_KT[i] - WAKEABS_KT[i - 1])); return WAKEABS_KK[WAKEABS_KK.Length - 1]; }
        float WakeAbsTBall => (buoy6dWa > 0 && pfClkValid211 && pfPost211 && !float.IsNaN(pfT211)) ? pfT211 : float.NaN; int buoy6dWa;
        // 6d2g wake/handle stage (Karthik 17:15, pose layer only). Each piece has its own switch; all ride on SKIVIEW_WAKEABSORB.
        //  WA3 SKIVIEW_WAKEREAR : rear knee tracks the same curve (front = rear) by a pelvis TRANSLATION toward the rear ankle (no rotation -> no spine change).
        //  WA4 SKIVIEW_WAKEHIP  : hip to Ray's wake hip keys by a RIGID pitch of pelvis+torso about the hip-joint midpoint (hip flex, spine locals untouched);
        //                         the spine re-aim toward leanUp (ph.straight) is faded out in the window so it cannot bend the spine against the fold;
        //                         the hipTrim loop is held in the window (it opened the hip against the absorb and the spine straightener then rounded the back:
        //                         6d2fc f84 torso curve 29.1 -> 34.6 deg, Spine1 bow -38 -> -47 mm). Hip keys = Ray WAKE-KNEE-ABSORB-6d2f.md (79c6a632) Hip column:
        //                         W1 -0.35 162 (n05) | -0.20 140 (interp) | 0.00 129 (Hb3k S3a) | +0.15/+0.30 130 (Charlie B3 136/121 -> mid of 125-136) | +0.40 135 (interp) | +0.90 142 (Asher f0335).
        //  WA2 SKIVIEW_WAKEFLOOR: bent knee may not go more than WAKEABS_FLOOR_DEG under the key.
        //  P3W SKIVIEW_P3BWAKE  : P3b handle-at-lead-hip held from the pull window through the wake ceiling window (W1 +0.60) and the internal seat target
        //                         0.13 -> 0.12 m (6d2f f72 hand-bone 0.155 vs rig seat 0.13; MOTION-REF row 29 "two hands at the waist/hips", GATE P2 <=0.15 at the wakes).
        static int waRearOn = -1, waHipOn = -1, waFloorOn = -1, p3WakeOn = -1;
        static bool EnvOn6g(ref int c, string n, string what) { if (c < 0) { c = System.Environment.GetEnvironmentVariable(n) == "0" ? 0 : 1; Debug.Log("[SkiView] " + what + (c == 1 ? " ON" : " OFF") + " (" + n + "), 6d2g"); } return c == 1; }
        static bool WaRearOn => EnvOn6g(ref waRearOn, "SKIVIEW_WAKEREAR", "wakerear (rear knee on the wake curve, pelvis shift toward the rear ankle)");
        static bool WaHipOn => EnvOn6g(ref waHipOn, "SKIVIEW_WAKEHIP", "wakehip (hip keys 162/140/129/130/130/135/142 by rigid pelvis+torso pitch, hipTrim held)");
        static bool WaFloorOn => EnvOn6g(ref waFloorOn, "SKIVIEW_WAKEFLOOR", "wakefloor (bent knee >= key - 8)");
        static bool P3WakeOn => EnvOn6g(ref p3WakeOn, "SKIVIEW_P3BWAKE", "p3bwake (handle at the lead hip through W1 +0.60, seat target -0.01 m)");
        static readonly float[] WAKEHIP_KK = { 162f, 140f, 129f, 130f, 130f, 135f, 142f };
        public const float WAKEHIP_GAIN = 6f, WAKEHIP_FIX_MAX = 45f, WAKEHIP_OUT_DPS = 60f, P3B_WAKE_TRIM_M = 0.01f, P3B_WAKE_T1 = WAKEABS_W1 + 0.60f;
        [System.NonSerialized] public float wakeHipFix, wakeHipTgt = 180f, wakeRearShift;
        // 6d2h (Karthik OK 18:10; pose layer only, SkierSim/physics untouched). Off switches (=0):
        //  SKIVIEW_WAKESPINE  (1) spine straightener stays ON in the wake window and re-aims the hips->neck chord at the PELVIS axis (folded spine) instead of leanUp
        //                         (6d2g faded it -> the animation's deep-crouch spine flexion showed: f84 torso curve 42.3 deg / Spine1 bow -48 mm). Off = 6d2g fade.
        //  SKIVIEW_WAKEFRONT  (2) front-knee guard: the absorb fix may go NEGATIVE (raise the pelvis, down to -WAKEFRONT_RAISE_MAX) when the front is under the curve,
        //                         so the WA3 rear shift cannot over-bend the front (6d2g f72 front 103 vs key 111). Off = clamp at 0 (6d2g).
        //  SKIVIEW_K1PRE      (3) K1 pre-wake: front target = max(Ray curve, K1PRE_LO) until W1-0.265 (fd f56), blended to the curve by W1-0.20 (Ray key 125; rear follows the curve),
        //                         and the front-knee loop gain x K1PRE_GAINX while the K1 floor ramps in before W1-0.20 (6d2g f50/53/56 front 128/125/118). Off = 6d2g.
        //  SKIVIEW_WAKEHIPFF  (4) hip entry: WA4 fold gain WAKEHIP_GAIN_FF with a WAKEHIP_LEAD_S key lookahead (6d2g f60/f72 hip 153/141, keys 140/129). Off = 6d2g gain 6, no lead.
        static int waSpineOn = -1, waFrontOn = -1, k1PreOn = -1, waHipFfOn = -1;
        static bool EnvOn6h(ref int c, string n, string what) { if (c < 0) { c = System.Environment.GetEnvironmentVariable(n) == "0" ? 0 : 1; Debug.Log("[SkiView] " + what + (c == 1 ? " ON" : " OFF") + " (" + n + "), 6d2h"); } return c == 1; }
        static bool WaSpineOn => EnvOn6h(ref waSpineOn, "SKIVIEW_WAKESPINE", "wakespine (straightener aims the chord at the pelvis axis in the wake window)");
        static bool WaFrontOn => EnvOn6h(ref waFrontOn, "SKIVIEW_WAKEFRONT", "wakefront (front-knee guard: absorb fix may raise the pelvis, max 25 deg)");
        static bool K1PreOn => EnvOn6h(ref k1PreOn, "SKIVIEW_K1PRE", "k1pre (front >= 134 until W1-0.265, blend to the curve by W1-0.20; front loop gain x2.5 before W1-0.20)");
        static bool WaHipFfOn => EnvOn6h(ref waHipFfOn, "SKIVIEW_WAKEHIPFF", "wakehipff (hip fold gain 20/s, key lookahead 0.05 s)");
        public const float WAKEFRONT_RAISE_MAX = 25f, K1PRE_LO = 134f, K1PRE_T0 = -0.265f, K1PRE_T1 = -0.20f, K1PRE_GAINX = 2.5f, WAKEHIP_GAIN_FF = 20f, WAKEHIP_LEAD_S = 0.05f;
        //  6d2i SKIVIEW_WAKEDEFICIT (Karthik 18:56 ruling): the WA3 rear pelvis shift is scaled by (1 - cut), cut = clamp01((front key - front knee) / WAKEDEF_FULL_DEG),
        //                         slewed at WAKEDEF_RATE /s, so a front knee under its key stops being bent further by the rear shift (front meets rear). Every clamp unchanged. Off = 6d2h.
        static int waDefCutOn = -1;
        static bool WaDefCutOn { get { if (waDefCutOn < 0) { waDefCutOn = System.Environment.GetEnvironmentVariable("SKIVIEW_WAKEDEFICIT") == "0" ? 0 : 1; Debug.Log("[SkiView] wakedeficit (WA3 rear shift x (1 - front deficit / 4 deg)) " + (waDefCutOn == 1 ? "ON" : "OFF") + " (SKIVIEW_WAKEDEFICIT), 6d2i"); } return waDefCutOn == 1; } }
        public const float WAKEDEF_FULL_DEG = 4f, WAKEDEF_RATE = 6f;
        //  6d2i SKIVIEW_WAKESPINETRIM: WAKESPINE straightener weight in the wake window 0.85 -> WAKESPINE_TRIM_W (the f84 mid-back skin poke through the vest goes away
        //                         with WAKESPINE=0, so it is pose-driven). SKIVIEW_WAKESPINE_W=<0..0.85> overrides the trim weight for the diag sweep. Off = 6d2h 0.85.
        static int waSpTrimOn = -1; static float waSpW6i = -1f;
        public const float WAKESPINE_TRIM_W = 0.82f;   /* 6d2j: back toward 0.80-0.85 now that WAKEARMCLR keeps the R elbow off the torso (6d2i 0.70) */
        static float WaSpineW6i { get { if (waSpW6i < 0f) { waSpTrimOn = System.Environment.GetEnvironmentVariable("SKIVIEW_WAKESPINETRIM") == "0" ? 0 : 1; float w = WAKESPINE_TRIM_W; var o = System.Environment.GetEnvironmentVariable("SKIVIEW_WAKESPINE_W"); if (!string.IsNullOrEmpty(o) && float.TryParse(o, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ow)) w = Mathf.Clamp(ow, 0f, 0.85f); waSpW6i = waSpTrimOn == 1 ? w : 0.85f; Debug.Log("[SkiView] wakespinetrim (wake-window straightener weight " + waSpW6i.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", 6d2h 0.85) " + (waSpTrimOn == 1 ? "ON" : "OFF") + " (SKIVIEW_WAKESPINETRIM), 6d2i"); } return waSpW6i; } }
        [System.NonSerialized] public float wakeDefCut;
        // 6d2j SKIVIEW_WAKEARMCLR (Karthik 19:44): in the wake window keep the R elbow >= WAKEARMCLR_M from the Spine2->Neck axis (perpendicular distance),
        //   R-only re-solve after the arm solve: same hand position/rotation, elbow pole pushed away from the torso; push eased at WAKEARMCLR_RATE m/s. Pose layer only. Off (=0) = 6d2i.
        public const float WAKEARMCLR_M = 0.12f, WAKEARMCLR_RATE = 0.6f; static int waArmClr6j = -1;
        static bool WaArmClrOn { get { if (waArmClr6j < 0) { waArmClr6j = System.Environment.GetEnvironmentVariable("SKIVIEW_WAKEARMCLR") == "0" ? 0 : 1; Debug.Log("[SkiView] wakearmclr (R elbow >= " + WAKEARMCLR_M.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m from Spine2 axis in the wake window) " + (waArmClr6j == 1 ? "ON" : "OFF") + " (SKIVIEW_WAKEARMCLR), 6d2j"); } return waArmClr6j == 1; } }
        // 6d2j SKIVIEW_HEADFOLLOW (Scott 07:50 ship-blocker "body moves but his head and neck don't"): LevelHead wrote a world-locked head (tilt 2-3 deg at every
        //   frame while Spine2 tilts 23-56 deg). The head now carries HEADFOLLOW_W of the rotation it inherits from Spine2/Neck, eased with tau = 1/HEADFOLLOW_RATE
        //   (6d2k 0.05 s; r3 0.08 s); the gaze stays "level, toward the boat" (Ray MOTION-REF pull/wake head rows) through the existing gazeToBoat yaw (+-55 deg vs chest). Off (=0) = 6d2i.
        public const float HEADFOLLOW_W = 0.45f, HEADFOLLOW_RATE = 30f; static int headFollow6j = -1;   // 6d2k: r3 was 0.40 @ 12.5/s (HN1 pull lag 6 fr) -> 0.45 @ tau 0.05 s; 6d2l: rate 30/s (tau 0.033 s, pull yaw lag 4 -> 3 fr)
        // 6d2l HN1 rev2 (hn1-211.py b9e855a7: head/Spine2 ROLL range 0.336/0.324 < 0.40): the gaze->rigid delta is split into twist about world up (yaw,
        //   HEADFOLLOW_W_YAW) and swing (roll/pitch, HEADFOLLOW_W_ROLL). Offline model on the 6d2k headlogs: roll 0.69 pull / 0.66 turnwake, yaw 0.97 / 0.76, lag 3 / 1.
        public const float HEADFOLLOW_W_YAW = 0.55f, HEADFOLLOW_W_ROLL = 1.00f, HEADFOLLOW_W_ROLL_APEX = 0.85f;   // 6d2l r3: roll follow 1.00 out of the apex, 0.85 at apex/reach (hn1sim sim2 on 6d2k headlogs)
        public const float HF_APEX_EASE = 4f, HF_PITCH_MAX_DEG = 0f, HF_NECK_SHARE = 0.40f;   // 6d2l r3: phase ease 4/s, eyes never above the horizon, Neck/Head 40/60
        float hfApex6l, hfWr6l = HEADFOLLOW_W_ROLL, hfWrApex6l = HEADFOLLOW_W_ROLL_APEX, hfWy6l = HEADFOLLOW_W_YAW; static bool hfEnv6l; static float hfEnvWr = float.NaN, hfEnvWra = float.NaN, hfEnvWy = float.NaN;
        public float HeadPitchDeg6l { get; private set; }
        public float HeadFollowApexW6l => hfApex6l;
        void HfEnv6l()
        {
            if (!hfEnv6l)
            {
                hfEnv6l = true; var ci = System.Globalization.CultureInfo.InvariantCulture;
                float.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_HF_WR") ?? "", System.Globalization.NumberStyles.Float, ci, out hfEnvWr); if (hfEnvWr == 0f && System.Environment.GetEnvironmentVariable("SKIVIEW_HF_WR") != "0") hfEnvWr = float.NaN;
                float.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_HF_WRAPEX") ?? "", System.Globalization.NumberStyles.Float, ci, out hfEnvWra); if (hfEnvWra == 0f && System.Environment.GetEnvironmentVariable("SKIVIEW_HF_WRAPEX") != "0") hfEnvWra = float.NaN;
                float.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_HF_WY") ?? "", System.Globalization.NumberStyles.Float, ci, out hfEnvWy); if (hfEnvWy == 0f && System.Environment.GetEnvironmentVariable("SKIVIEW_HF_WY") != "0") hfEnvWy = float.NaN;
                Debug.Log("[SkiView] headfollow aim 6d2l r3: roll W " + (float.IsNaN(hfEnvWr) ? HEADFOLLOW_W_ROLL : hfEnvWr).ToString("0.00", ci) + " / apex " + (float.IsNaN(hfEnvWra) ? HEADFOLLOW_W_ROLL_APEX : hfEnvWra).ToString("0.00", ci) + ", yaw W " + (float.IsNaN(hfEnvWy) ? HEADFOLLOW_W_YAW : hfEnvWy).ToString("0.00", ci) + ", neck share " + HF_NECK_SHARE.ToString("0.00", ci) + ", pitch max " + HF_PITCH_MAX_DEG.ToString("0", ci) + " deg (env SKIVIEW_HF_WR / SKIVIEW_HF_WRAPEX / SKIVIEW_HF_WY)");
            }
            if (!float.IsNaN(hfEnvWr)) hfWr6l = hfEnvWr; if (!float.IsNaN(hfEnvWra)) hfWrApex6l = hfEnvWra; if (!float.IsNaN(hfEnvWy)) hfWy6l = hfEnvWy;
        }
        static bool HeadFollowOn6j { get { if (headFollow6j < 0) { headFollow6j = System.Environment.GetEnvironmentVariable("SKIVIEW_HEADFOLLOW") == "0" ? 0 : 1; Debug.Log("[SkiView] headfollow (head carries yaw " + HEADFOLLOW_W_YAW.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " / roll " + HEADFOLLOW_W_ROLL.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " (apex " + HEADFOLLOW_W_ROLL_APEX.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ") of the spine/neck rotation, neck/head 40/60, pitch clamp, rate " + HEADFOLLOW_RATE.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "/s; gaze level toward the boat) " + (headFollow6j == 1 ? "ON" : "OFF") + " (SKIVIEW_HEADFOLLOW), 6d2l r3"); } return headFollow6j == 1; } }
        [System.NonSerialized] public float headTilt6j = float.NaN, spine2Tilt6j = float.NaN, headVsSpine2_6j = float.NaN;
        [System.NonSerialized] public float armClrPush6j, armClrIn6j = float.NaN, armClrOut6j = float.NaN;
        static float WakeFrontTarget(float tw) { float c = WakeAbsTarget(tw); if (!K1PreOn || float.IsNaN(tw) || tw >= K1PRE_T1) return c; float f = tw <= K1PRE_T0 ? K1PRE_LO : Mathf.Lerp(K1PRE_LO, WakeAbsTarget(K1PRE_T1), (tw - K1PRE_T0) / (K1PRE_T1 - K1PRE_T0)); return Mathf.Max(c, f); }
        // 6d2l MO1HIP (Karthik 10:26; Justin MO1 verdict #4: edge hip >= 155.4, outbound hip <= 159, edge lean <= 17.4; Ray POSE-TABLE-MO1 b0aed734:
        //   wake hip 143, edge change 170 (Nate) / 151 (Whitney), outbound 144 / 152). The WA4 hip curve gets an OPEN key at the edge change
        //   (tw +0.25, ~f86) and re-flexes to the outbound glide; after the wake window (cut at the next-ball clock, ~f110) the fold is HELD
        //   toward MO1_OUT for MO1_HOLD_S instead of dropping at 60 deg/s (6d2k f118 hip 167). Same rigid pelvis+torso pitch: knees stay on the
        //   6d2f absorb curve, spine locals untouched. Off: SKIVIEW_MO1HIP=0 (exact 6d2k WA4). Knobs: SKIVIEW_MO1_EDGE / _OUT / _HOLD.
        static int mo1Hip = -1; static float mo1Edge = 160f, mo1Out = 144f, mo1HoldS = 0.30f, mo1TEdge = 0.28f, mo1Gain = 20f, mo1Wake = 140f;
        static float[] MO1_KT, MO1_KK;
        // 6d2m (Justin verdict 4fcf4c55 via Karthik 11:56): three pose-layer MO1 fixes, each with its own off switch; SkierSim/physics untouched.
        //  EDGEROLL211 (SKIVIEW_EDGEROLL211=0 off): in the wake window around the edge change the whole body rolls about the ankle mid so the
        //    ankle-mid -> shoulder-mid lean tracks the sim's LeanTotalDeg of THIS frame (no lag); only lean EXCESS over the sim is removed. Knobs _GAIN/_MAX.
        //  EDGEKNEE211 (SKIVIEW_EDGEKNEE211=0 off): around the edge change the crouch blends toward knee SKIVIEW_EDGEKNEE211_DEG (less crouch); the
        //    wake-absorb integrator is frozen by the same weight so nothing winds up. Knob _DEG / _W.
        //  PULLHANDLE211 (SKIVIEW_PULLHANDLE211=0 off): on the pull (pull floor, outside the wake window) both hands move down the hip->shoulder axis
        //    so (hand-mid - hip-mid) . axis <= SKIVIEW_PULLHANDLE211_M (default 0.04 m); <= 0.15 m offset, 0.6 m/s rate.
        static int edgeRoll211 = -1, edgeKnee211 = -1, pullHandle211 = -1; static float edgeRollGain = 1f, edgeRollMax = 30f, edgeKneeDeg = 140f, edgeKneeWmax = 1f, pullHandleM = 0.04f;
        static void Init6d2m() { if (edgeRoll211 >= 0) return; System.Func<string, string> E = System.Environment.GetEnvironmentVariable; var ci = System.Globalization.CultureInfo.InvariantCulture;
            edgeRoll211 = E("SKIVIEW_EDGEROLL211") == "0" ? 0 : 1; edgeKnee211 = E("SKIVIEW_EDGEKNEE211") == "0" ? 0 : 1; pullHandle211 = E("SKIVIEW_PULLHANDLE211") == "0" ? 0 : 1;
            edgeRollGain = Mo1Env("SKIVIEW_EDGEROLL211_GAIN", edgeRollGain, 0f); edgeRollMax = Mo1Env("SKIVIEW_EDGEROLL211_MAX", edgeRollMax, 0f); edgeKneeDeg = Mo1Env("SKIVIEW_EDGEKNEE211_DEG", edgeKneeDeg, 90f); edgeKneeWmax = Mathf.Clamp01(Mo1Env("SKIVIEW_EDGEKNEE211_W", edgeKneeWmax, 0f)); pullHandleM = Mo1Env("SKIVIEW_PULLHANDLE211_M", pullHandleM, -0.2f);
            edgeR0 = Mo1Env("SKIVIEW_EDGE211_R0", edgeR0 + 1f, 0f) - 1f; edgeR1 = Mo1Env("SKIVIEW_EDGE211_R1", edgeR1 + 1f, 0f) - 1f; edgeF0 = Mo1Env("SKIVIEW_EDGE211_F0", edgeF0 + 1f, 0f) - 1f; edgeF1 = Mo1Env("SKIVIEW_EDGE211_F1", edgeF1 + 1f, 0f) - 1f;   /* env values are offset +1 (Mo1Env floor) */
            Debug.Log("[SkiView] 6d2m edgeroll211 " + (edgeRoll211 == 1 ? "ON" : "OFF") + " gain " + edgeRollGain.ToString("0.00", ci) + " max " + edgeRollMax.ToString("0", ci) + ", edgeknee211 " + (edgeKnee211 == 1 ? "ON" : "OFF") + " knee " + edgeKneeDeg.ToString("0", ci) + " w " + edgeKneeWmax.ToString("0.00", ci) + ", pullhandle211 " + (pullHandle211 == 1 ? "ON" : "OFF") + " tgt " + pullHandleM.ToString("0.000", ci) + " m, bell tE" + edgeR0.ToString("+0.00;-0.00", ci) + ".." + edgeR1.ToString("+0.00;-0.00", ci) + " / " + edgeF0.ToString("+0.00;-0.00", ci) + ".." + edgeF1.ToString("+0.00;-0.00", ci) + " (SKIVIEW_EDGEROLL211 / _EDGEKNEE211 / _PULLHANDLE211; SKIVIEW_EDGE211_R0/R1/F0/F1 = 1+offset), pose layer only"); }
        static float edgeR0 = -0.075f, edgeR1 = -0.035f, edgeF0 = 0.08f, edgeF1 = 0.22f;   // bell around the MO1 edge key (tw = mo1TEdge): rise tE+R0..tE+R1, fall tE+F0..tE+F1 (wake key f83 ~ tE-0.05, edge key f86 ~ tE)
        static float EdgeBell211(float tw, float tE) { if (float.IsNaN(tw)) return 0f; return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tE + edgeR0, tE + edgeR1, tw)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tE + edgeF0, tE + edgeF1, tw))); }
        [System.NonSerialized] public float edgeRollDeg211, edgeKneeW211, edgeKneeRaiseM211, pullHandleOffM211; float pullHandleD211;
        static float Mo1Env(string n, float d, float lo) { float v; return float.TryParse(System.Environment.GetEnvironmentVariable(n) ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= lo ? v : d; }
        static bool Mo1HipOn { get { if (mo1Hip < 0) { mo1Hip = System.Environment.GetEnvironmentVariable("SKIVIEW_MO1HIP") == "0" ? 0 : 1; var ci = System.Globalization.CultureInfo.InvariantCulture;
                    mo1Edge = Mo1Env("SKIVIEW_MO1_EDGE", mo1Edge, 100f); mo1Out = Mo1Env("SKIVIEW_MO1_OUT", mo1Out, 100f); mo1HoldS = Mo1Env("SKIVIEW_MO1_HOLD", mo1HoldS, 0f); mo1TEdge = Mo1Env("SKIVIEW_MO1_TEDGE", mo1TEdge, 0.16f); mo1Gain = Mo1Env("SKIVIEW_MO1_GAIN", mo1Gain, 1f); mo1Wake = Mo1Env("SKIVIEW_MO1_WAKE", mo1Wake, 100f); mo1Stack = Mo1Env("SKIVIEW_MO1_STACK", mo1Stack, 0f);
                    MO1_KT = new[] { -0.35f, -0.20f, 0.00f, 0.15f, mo1TEdge, mo1TEdge + 0.07f, 0.45f, 0.65f, 0.90f }; MO1_KK = new[] { 162f, 140f, 135f, mo1Wake, mo1Edge, mo1Edge, 150f, 146f, 142f };
                    Debug.Log("[SkiView] mo1hip (WA4 hip keys 162/140/135/" + mo1Wake.ToString("0", ci) + "/" + mo1Edge.ToString("0", ci) + "/" + mo1Edge.ToString("0", ci) + "/150/146/142 at tw -0.35/-0.20/0/0.15/" + mo1TEdge.ToString("0.00", ci) + "/" + (mo1TEdge + 0.07f).ToString("0.00", ci) + "/0.45/0.65/0.90, gain " + mo1Gain.ToString("0", ci) + "/s, post-window hold " + mo1Out.ToString("0", ci) + " for " + mo1HoldS.ToString("0.00", ci) + " s, stack " + mo1Stack.ToString("0.00", ci) + " (max " + MO1_STACK_MAX_M.ToString("0.00", ci) + " m)) " + (mo1Hip == 1 ? "ON" : "OFF") + " (SKIVIEW_MO1HIP; knobs SKIVIEW_MO1_EDGE/_TEDGE/_WAKE/_OUT/_HOLD/_GAIN/_STACK), 6d2l"); } return mo1Hip == 1; } }
        static float Mo1HipTarget(float tw) { if (float.IsNaN(tw)) return 180f; if (tw <= MO1_KT[0]) return MO1_KK[0]; for (int i = 1; i < MO1_KT.Length; i++) if (tw <= MO1_KT[i]) return Mathf.Lerp(MO1_KK[i - 1], MO1_KK[i], (tw - MO1_KT[i - 1]) / (MO1_KT[i] - MO1_KT[i - 1])); return MO1_KK[MO1_KK.Length - 1]; }
        float mo1HoldT = -1f; bool mo1WasIn; [System.NonSerialized] public float mo1HoldW;
        static float mo1Stack = 1f; public const float MO1_STACK_MAX_M = 0.20f; [System.NonSerialized] public float mo1StackM;
        static float WakeHipTarget(float tw) { if (float.IsNaN(tw)) return 180f; if (tw <= WAKEABS_KT[0]) return WAKEHIP_KK[0]; for (int i = 1; i < WAKEABS_KT.Length; i++) if (tw <= WAKEABS_KT[i]) return Mathf.Lerp(WAKEHIP_KK[i - 1], WAKEHIP_KK[i], (tw - WAKEABS_KT[i - 1]) / (WAKEABS_KT[i] - WAKEABS_KT[i - 1])); return WAKEHIP_KK[WAKEHIP_KK.Length - 1]; }
        public const float K1C_REAR_SOFT = 158f, K1C_REAR_HARD = 165f; static int k1cOn = -1; [System.NonSerialized] public float K1cW;
        static bool K1cOn { get { if (k1cOn < 0) { k1cOn = System.Environment.GetEnvironmentVariable("SKIVIEW_K1CROUCH") == "0" ? 0 : 1; Debug.Log("[SkiView] k1crouch " + (k1cOn == 1 ? "ON" : "OFF") + " (pull floor: knee trim closes on the front knee, rear guard " + K1C_REAR_SOFT + "-" + K1C_REAR_HARD + ", not B) (SKIVIEW_K1CROUCH), 6e2-K1C"); } return k1cOn == 1; } }
        public const float K1MAX_6E2 = 60f, P3B_HIP_6E2 = 0.13f, P3B_ELB_6E2 = 90.5f, BFOLD_6E2 = 85f;
        static bool e2Init; static bool e2K1 = true, e2Hip = true, e2Elb = true, e2BFold = true;
        static void Init6e2() { if (e2Init) return; e2Init = true; bool all = System.Environment.GetEnvironmentVariable("SKIVIEW_6E2") != "0";
            e2K1 = all && System.Environment.GetEnvironmentVariable("SKIVIEW_6E2_K1") != "0"; e2Hip = all && System.Environment.GetEnvironmentVariable("SKIVIEW_6E2_HIP") != "0";
            e2Elb = all && System.Environment.GetEnvironmentVariable("SKIVIEW_6E2_ELB") != "0"; e2BFold = all && System.Environment.GetEnvironmentVariable("SKIVIEW_6E2_BFOLD") != "0";
            Debug.Log("[SkiView] 6e2 K1max=" + (e2K1 ? K1MAX_6E2 : FRONTKNEE211_MAX) + " p3bHip=" + (e2Hip ? P3B_HIP_6E2 : P3B_HIP_M) + " p3bElb=" + (e2Elb ? P3B_ELB_6E2 : P3B_ELB_MIN) + " Bfold=" + (e2BFold ? BFOLD_6E2 : HERO6E_PULLFOLD_MAX) + " (SKIVIEW_6E2 / _K1 / _HIP / _ELB / _BFOLD), 6e2"); }
        static float FrontKneeMax6e2 { get { Init6e2(); return e2K1 ? K1MAX_6E2 : FRONTKNEE211_MAX; } }
        static float P3bHip6e2 { get { Init6e2(); return e2Hip ? P3B_HIP_6E2 : P3B_HIP_M; } }
        static float P3bElb6e2 { get { Init6e2(); return e2Elb ? P3B_ELB_6E2 : P3B_ELB_MIN; } }
        static float BFoldMax6e2 { get { Init6e2(); return e2BFold ? BFOLD_6E2 : HERO6E_PULLFOLD_MAX; } }
        public const float P3B_HIP_M = 0.15f, P3B_ELB_MIN = 90f, P3_HD_MIN_M = 0.06f, P3_HD_MAX_M = 0.25f, P3_REL_HOLD = 0.05f, P3_MAX_OFF_M = 0.35f;
        Vector3 p3Off; float p3W, p3WA, p3WB; int p3Iters;
        public float P3Weight6e => p3W;                  // 0..1 window weight this frame (telemetry / POSELOG)
        public Vector3 P3Offset6e => p3Off;              // applied common hand delta (m, world)
        float Hd5Min => (arm6eP3 && p3WB > 0f) ? P3_HD_MIN_M : HD5_MIN_M;   // 6e-P3r: band floor/ceiling while the P3b pull window is active
        float Hd5Max => (arm6eP3 && p3WB > 0f) ? P3_HD_MAX_M : HD5_MAX_M;
        [Tooltip("HANDLE-LIMIT-210m5b: handle-vs-hip speed cap on the pull (env SKIVIEW_HANDLELIM211=0 = off)")] public bool handleLimit210m5 = true;
        [Tooltip("HANDLE-LIMIT-210m5b: soft handle-to-hip distance band 0.26..0.40 m on the pull (env SKIVIEW_HANDLEDIST211=0 = off)")] public bool handleDist211 = true;
        // POSE-210m6b #7 (Blake QA-210m5 #7, Karthik "isolate HANDLE-LIMIT-210m5b"): one master switch for the whole 210m5/5b handle layer so the D-01 palm-hip
        // regression (B2/4/6 0.30-0.31 m) can be bisected in ONE build. OFF = HandleLimit210m5() returns before it reads or writes any hand, bone or state
        // (= the pre-210m5 hand path; only its telemetry reads 0). Default ON (210m6 behaviour). env SKIVIEW_HANDLELIMIT210M5B=0 or command-line arg -handlelimit210m5b 0 = off (arg wins).
        [Tooltip("POSE-210m6b #7: master switch for HANDLE-LIMIT-210m5/5b (speed cap + distance band); false = layer fully bypassed (env SKIVIEW_HANDLELIMIT210M5B=0)")] public bool handleLimit210m5bAll = true;
        bool hl5EnvInit, hl5Init, hl5Act; Vector3 hl5Lim, hl5PrevRaw, hl5PrevFin, hd5O, hl5DPrev, hl5PrevHL, hl5PrevHR, hl5UaPL, hl5UaPR; float hl5V, hl5VRaw, hl5D, hl5T = float.NaN, hl5PrevT = float.NaN, hl5LatchT = float.NaN, hl5Clock, hd5Off, hd5Err; int hl5N, hd5N, hl5BackN;
        readonly Vector3[] hl5HP = new Vector3[96]; readonly float[] hl5HT = new float[96]; int hl5HN, hl5HH;
        public float HandleHipSpeed211 => hl5V;        // m/s, final handle centre vs hip centre, this rendered frame (dump manifest / ARMDBG)
        public float HandleHipSpeedRaw211 => hl5VRaw;  // m/s, same before the limiter and the distance band
        public float HandleHipDist211 => hl5D;         // m, |handle - hip centre| (final)
        public float HandleBandOffset211 => hd5Off;    // m, distance change from the band offset (toward the boat, + = pushed out), before the speed cap
        public float HandleBandErr211 => hd5Err;       // m, final distance outside 0.26..0.40 (- = too close, + = too far, 0 = inside)
        public bool HandleLimitActive211 => hl5Act;    // limiter / band is offsetting the hands this frame
        public int HandleLimitFrames211 => hl5N;
        public int HandleLimitBackoffs211 => hl5BackN;
        static float Sm5(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        Vector3 BootFwd(Transform boot, Vector3 up, Vector3 fwd)
        {
            Vector3 bf = boot != null ? boot.forward : fwd;
            bf -= Vector3.Dot(bf, up) * up;
            return bf.sqrMagnitude > 1e-6f ? bf.normalized : fwd;
        }
        Vector3 HipCentre5() => (lUL && rUL) ? (lUL.position + rUL.position) * 0.5f : (hips ? hips.position : transform.position);
        Vector3 HandleCentre5() { var hg = handleGrip; return (hg && hg.Seated) ? (hg.BarCentreL + hg.BarCentreR) * 0.5f : (lH.position + rH.position) * 0.5f; }
        Vector3 Hl5Step(Vector3 p, Vector3 q, float capW, float capF, float dt)
        {
            Vector3 st = q - p; float m = st.magnitude; if (m < 1e-7f) return q;
            Vector3 u = st / m; float sMax = Mathf.Min(m, float.IsInfinity(capF) ? m : capF * dt);
            if (float.IsInfinity(capW) || hl5HN == 0) return p + u * sMax;
            if (Hl5Ok(sMax, p, u, capW, dt)) return p + u * sMax;
            if (!Hl5Ok(0f, p, u, capW, dt)) return p;
            float lo = 0f, hi = sMax; for (int it = 0; it < 12; it++) { float mid = 0.5f * (lo + hi); if (Hl5Ok(mid, p, u, capW, dt)) lo = mid; else hi = mid; }
            return p + u * lo;
        }
        bool Hl5Ok(float s, Vector3 p, Vector3 u, float capW, float dt) { Vector3 x = p + u * s; for (int k = 0; k < hl5HN; k++) { int i = (hl5HH - 1 - k + hl5HP.Length) % hl5HP.Length; float a = hl5Clock - hl5HT[i]; if (a < HL5B_WIN_S - 1e-5f) continue; if (a > 2f * HL5B_WIN_S + dt) break; if ((x - hl5HP[i]).magnitude > capW * a) return false; } return true; }
        // POSE-210m6b #1 (Blake QA-210m5 #1, Karthik): the QAFIX-210m4 re-grab wrist cap in FinalLimit125 ran BEFORE the elbow floor, the p4k blend, the ceiling
        // guard and HANDLE-LIMIT-210m5b, which then moved the free hand again in the same frame (Blake: 1.32-1.42 m/s = 2.2-2.4 cm/frame vs the hips). This is
        // the LAST write on the hands in Drive (after HandleLimit210m5, before MeasureClearance / ARMDBG): on the re-grab the free wrist step vs the HIP MIDPOINT
        // (HipCentre5 = mid of the two upper-leg roots = Blake's ARMDBG hipL/hipR reference) is <= 2 cm per 1/60 s (1.2 m/s, x dt) against the previous FINAL
        // pose, and the free upper-arm direction (chest frame; bounds the elevation change) steps <= 15 deg per 1/60 s. Only the free hand moves (one SolveArms).
        // Priority (Karthik): this cap wins over the bar seat/latch, the ceiling guard and the handle limiter for the free hand; the water floor is kept and any
        // conflict is counted (WristCapLastFloorConflicts211). If the capped hand still lags the upstream pose when the re-grab window closes, the same cap keeps
        // running on that hand (catch-up, <= WC211_CATCHUP_S) so the window end never snaps it. env SKIVIEW_WRISTCAPLAST211=0 = off (210m6 behaviour).
        public const float WC211_ELEV_DEG = 15f, WC211_CATCHUP_S = 0.5f, WC211_LAG_EPS_M = 0.001f;
        [Tooltip("POSE-210m6b #1: final re-grab wrist cap vs the hip midpoint (2 cm/frame) + 15 deg/frame upper-arm step, applied last (env SKIVIEW_WRISTCAPLAST211=0 = off)")] public bool wristCapLast211 = true;
        bool wcEnv211, wcInit211; int wcFree211, wcCatchSide211, wcCapN211, wcElevN211, wcFloorN211, wcCatchRelN211; float wcCatchT211, wcLag211; Vector3 wcPrevL211, wcPrevR211, wcUaPrevL211, wcUaPrevR211; float wcStepL211, wcStepR211;
        public int WristCapLastFrames211 => wcCapN211;          // frames where the final cap moved the free hand
        public int WristCapLastElevFrames211 => wcElevN211;     // ... of which the 15 deg/frame arm step needed a further pull-back
        public int WristCapLastFloorConflicts211 => wcFloorN211;
        public float WristStepL211 => wcStepL211;               // final L / R wrist step vs the hip midpoint this frame, cm per 1/60 s (telemetry)
        public float WristStepR211 => wcStepR211;
        public float WristCapLag211 => wcLag211;               // m, free hand behind the upstream pose after the cap (0 = not capped)
        public int WristCapCatchupReleases211 => wcCatchRelN211;  // catch-up ran out (WC211_CATCHUP_S) with lag left
        void WristCapLast211(bool ok)
        {
            if (!wcEnv211) { wcEnv211 = true; string e = System.Environment.GetEnvironmentVariable("SKIVIEW_WRISTCAPLAST211"); if (e == "0") wristCapLast211 = false; else if (e == "1") wristCapLast211 = true; Debug.Log("[SkiView] wristcaplast211 " + (wristCapLast211 ? "ON" : "OFF") + " (SKIVIEW_WRISTCAPLAST211), ref hip midpoint, 2 cm + 15 deg per 1/60 s, 210m6b"); }
            if (!lH || !rH || !lUA || !rUA || !lLA || !rLA) return;
            bool adv = driveDt > 0f && !holdAll;
            Transform C = chest ? chest : transform;
            Vector3 hip = HipCentre5();
            float sc = Mathf.Clamp(driveDt * 60f, 0.25f, 4f), fs = Mathf.Max(driveDt * 60f, 1e-4f);
            if (wcFree211 != 0) { wcCatchSide211 = 0; wcCatchT211 = 0f; }
            else if (wcCatchSide211 != 0 && adv) { wcCatchT211 += driveDt; if (wcCatchT211 > WC211_CATCHUP_S) { wcCatchSide211 = 0; wcCatchRelN211++; } }
            int free = (wristCapLast211 && ok && wcInit211 && !snapAll) ? (wcFree211 != 0 ? wcFree211 : wcCatchSide211) : 0;
            float lag = 0f;
            if (free != 0)
            {
                bool fL = free == 1; Transform fH = fL ? lH : rH, kH = fL ? rH : lH, fU = fL ? lUA : rUA, fA = fL ? lLA : rLA;
                Vector3 relPrev = fL ? wcPrevL211 : wcPrevR211, uaPrev = fL ? wcUaPrevL211 : wcUaPrevR211;
                float capM = PF211_REGRAB_WRIST_M * sc, capE = WC211_ELEV_DEG * sc;
                Vector3 st = (fH.position - hip) - relPrev; float m = st.magnitude;
                Vector3 ua0 = C.InverseTransformDirection(fA.position - fU.position).normalized;
                bool overM = m > capM + 1e-5f, overE = Vector3.Angle(uaPrev, ua0) > capE + 0.01f;
                if (overM || overE)
                {
                    Quaternion qK = kH.rotation, qF = fH.rotation; Vector3 kP = kH.position, fP0 = fH.position;
                    float floorY = Mathf.Min(fP0.y, handMinY125);
                    bool floored = false;
                    float f1 = overM ? capM / m : 1f;
                    WcSolve211(fL, WcAt211(f1, hip, relPrev, st, floorY, ref floored), kP, qK, qF, kH, fH);
                    if (!WcElevOk211(uaPrev, C, fA, fU, capE))
                    {   // pull further back toward the previous hip-relative point until the upper-arm step is <= 15 deg (bisection, 8 solves max)
                        float lo = 0f, hi = f1; for (int it = 0; it < 8; it++) { float mid = 0.5f * (lo + hi); WcSolve211(fL, WcAt211(mid, hip, relPrev, st, floorY, ref floored), kP, qK, qF, kH, fH); if (WcElevOk211(uaPrev, C, fA, fU, capE)) lo = mid; else hi = mid; }
                        WcSolve211(fL, WcAt211(lo, hip, relPrev, st, floorY, ref floored), kP, qK, qF, kH, fH); if (adv) wcElevN211++;
                    }
                    if (floored && adv) wcFloorN211++;   // last solved target was lifted to the water floor (cap may be exceeded by the lift)
                    if (adv) wcCapN211++; lim6_125 |= 262144;
                    if (hl5Init && adv) { hl5PrevHL = lH.position - hip; hl5PrevHR = rH.position - hip; }   // keep the 210m5b per-frame guard on the true final hands
                    lag = (fP0 - fH.position).magnitude;
                }
                if (adv || holdAll) { if (lag > WC211_LAG_EPS_M) { if (wcFree211 != 0) wcCatchSide211 = free; } else if (wcFree211 == 0) wcCatchSide211 = 0; }
            }
            else if (!ok || !wristCapLast211 || snapAll) wcCatchSide211 = 0;
            wcLag211 = lag;
            if (wcInit211 && adv) { wcStepL211 = ((lH.position - hip) - wcPrevL211).magnitude * 100f / fs; wcStepR211 = ((rH.position - hip) - wcPrevR211).magnitude * 100f / fs; }
            if (adv || !wcInit211 || snapAll)
            {
                wcPrevL211 = lH.position - hip; wcPrevR211 = rH.position - hip;
                wcUaPrevL211 = C.InverseTransformDirection(lLA.position - lUA.position).normalized; wcUaPrevR211 = C.InverseTransformDirection(rLA.position - rUA.position).normalized;
                if (hips) { qf4HipCurL = lH.position - hips.position; qf4HipCurR = rH.position - hips.position; }   // QAFIX-210m4 cap now starts from the true final pose
                wcInit211 = true;
            }
        }
        void HandleLimit210m5(bool slalom125, Vector3 toBoat5)
        {
            if (!hl5EnvInit)
            {
                hl5EnvInit = true; string e5 = System.Environment.GetEnvironmentVariable("SKIVIEW_HANDLELIM211"), e6 = System.Environment.GetEnvironmentVariable("SKIVIEW_HANDLEDIST211");
                if (e5 == "0") handleLimit210m5 = false; else if (e5 == "1") handleLimit210m5 = true;
                if (e6 == "0") handleDist211 = false; else if (e6 == "1") handleDist211 = true;
                string e7b = System.Environment.GetEnvironmentVariable("SKIVIEW_HANDLELIMIT210M5B"); if (e7b == "0") handleLimit210m5bAll = false; else if (e7b == "1") handleLimit210m5bAll = true;
                if (SkiViewArgs.Has("handlelimit210m5b")) handleLimit210m5bAll = SkiViewArgs.On("handlelimit210m5b");   // POSE-210m6b #7: arg wins over env
                Debug.Log("[SkiView] handlelim211 " + (handleLimit210m5 ? "ON" : "OFF") + " (SKIVIEW_HANDLELIM211), handledist211 " + (handleDist211 ? "ON" : "OFF") + " (SKIVIEW_HANDLEDIST211), 210m5b");
                Debug.Log("[SkiView] handlelimit210m5b " + (handleLimit210m5bAll ? "ON" : "OFF (layer bypassed)") + " (SKIVIEW_HANDLELIMIT210M5B / -handlelimit210m5b), 210m6b");
            }
            if (!handleLimit210m5bAll) { hl5Act = false; hl5V = 0f; hl5VRaw = 0f; hd5Off = 0f; hd5Err = 0f; hl5T = float.NaN; return; }   // POSE-210m6b #7: isolated (bypass)
            if (!lH || !rH || !lUA || !rUA || !lLA || !rLA) return;
            bool adv = driveDt > 0f && !holdAll;
            Transform C5 = chest ? chest : transform;
            Vector3 hip = HipCentre5(), c0 = HandleCentre5(), raw = c0 - hip;
            float t = (pfClkValid211 && pfPost211) ? pfT211 : float.NaN; hl5T = t;
            bool both = ReleaseL <= 1e-3f && ReleaseR <= 1e-3f;
            bool base5 = slalom125 && !toeHandsFree125 && both;
            bool onL = handleLimit210m5 && base5, onD = handleDist211 && base5;
            if (adv) hl5Clock += driveDt;
            if (float.IsNaN(t) || (!float.IsNaN(hl5PrevT) && t < hl5PrevT - 0.05f)) { hl5LatchT = float.NaN; hl5HN = 0; }   // new ball / clock lost
            if (!float.IsNaN(t) && float.IsNaN(hl5LatchT) && base5) hl5LatchT = t;                                        // latch: both hands on the bar
            hl5PrevT = t;
            float tA = float.IsNaN(hl5LatchT) ? float.NaN : Mathf.Max(HL5B_T0, hl5LatchT);
            bool hasA = !float.IsNaN(t) && !float.IsNaN(tA);
            bool inWin = hasA && t >= tA && t <= HL5B_T1, after = hasA && t > HL5B_T1;
            // (2) soft distance band (pre-cap)
            float d0 = raw.magnitude, wD = hasA ? Sm5((t - tA) / HD5_FADE_S) * (1f - Sm5((t - HL5B_T1) / HD5_FADE_S)) : 0f;
            // band push is horizontal toward the boat (the rope line), not along hip->handle: the bar swings across the hip on the pull, so that direction flips
            Vector3 ub5 = new Vector3(toBoat5.x, 0f, toBoat5.z); ub5 = ub5.sqrMagnitude > 1e-6f ? ub5.normalized : Vector3.zero;
            Vector3 oWant = Vector3.zero;
            if (onD && ub5 != Vector3.zero && (d0 < Hd5Min || d0 > Hd5Max))   /* 6e-P3r: Hd5Min/Hd5Max (0.06..0.25 m while P3b is active) */
            {   // smallest k with |raw + ub5 k| = clamp(d0, band); if the far side has no root, the closest point (k = -a)
                float dc = Mathf.Clamp(d0, Hd5Min, Hd5Max), a = Vector3.Dot(raw, ub5), disc = a * a - d0 * d0 + dc * dc, k;
                if (disc >= 0f) { float sq = Mathf.Sqrt(disc), k1 = -a + sq, k2 = -a - sq; k = Mathf.Abs(k1) < Mathf.Abs(k2) ? k1 : k2; } else k = -a;
                oWant = ub5 * (k * wD);
            }
            if (!onD || snapAll || !hl5Init) hd5O = Vector3.zero;
            else if (adv) { Vector3 g = hd5O + (oWant - hd5O) * Mathf.Min(1f, driveDt / HD5_TAU_S), s5 = g - hd5O; float mx = Mathf.Min(HD5_RATE_MPS * driveDt, PF211_REGRAB_WRIST_M); hd5O = s5.magnitude > mx ? hd5O + s5.normalized * mx : g; }
            hd5Off = (raw + hd5O).magnitude - d0;   // signed distance change from the band offset (+ = pushed out)
            Vector3 want = raw + hd5O;
            if (slalom125 && !toeHandsFree125)   // ceiling room on the target too, so the cap sees what the ceiling will allow
            { float roomW = Mathf.Min(Mathf.Min(lUA.position.y + 0.04f, 0.98f) - lH.position.y, Mathf.Min(rUA.position.y + 0.04f, 0.98f) - rH.position.y); if (want.y - raw.y > roomW) want.y = raw.y + Mathf.Max(0f, roomW); }
            // (1) speed cap (on raw + band offset)
            if (!hl5Init || snapAll || !onL) { hl5Lim = want; hl5HN = 0; }
            else if (adv)
            {
                float capW = float.PositiveInfinity, capF = float.PositiveInfinity;
                if (inWin) { float b = Sm5((t - tA) / HL5B_BLEND_S); capW = Mathf.Lerp(HL5B_CAP_HI_MPS, HL5_CAP_MPS, b); capF = Mathf.Lerp(HL5B_CAP_HI_MPS, HL5B_FRAME_MPS, b); }
                else if (after) { float r = HL5_RAMP_MPS2 * (t - HL5B_T1); capW = HL5_CAP_MPS + r; capF = HL5B_FRAME_MPS + r; }
                else if ((hl5Lim - want).sqrMagnitude > 1e-8f) { capW = float.PositiveInfinity; capF = HL5_CATCHUP_MPS; }   // clock lost with lag left: catch up, never snap
                hl5Lim = Hl5Step(hl5Lim, want, capW, capF, driveDt);
            }
            Vector3 delta = (hip + hl5Lim) - c0;
            if (slalom125 && !toeHandsFree125)   // never push a hand over the skyward ceiling guard above
            { float roomY = Mathf.Min(Mathf.Min(lUA.position.y + 0.04f, 0.98f) - lH.position.y, Mathf.Min(rUA.position.y + 0.04f, 0.98f) - rH.position.y); if (delta.y > roomY) delta.y = Mathf.Max(0f, roomY); }
            Vector3 uaL0 = C5.InverseTransformDirection(lLA.position - lUA.position).normalized, uaR0 = C5.InverseTransformDirection(rLA.position - rUA.position).normalized;
            Vector3 hL0 = lH.position - hip, hR0 = rH.position - hip;
            if (base5 && hl5Init && adv && pfRg211)   // Karthik: re-grab wrist vs hips <= 2 cm per 1/60 s, never worse than the un-offset pose's own step
            {   // search between last frame's applied delta (s = 0: the wrists step exactly as they would without this layer) and this frame's
                float lw = PF211_REGRAB_WRIST_M * driveDt * 60f; Vector3 dP = hl5DPrev;
                Vector3 rawPL = hl5PrevHL - dP, rawPR = hl5PrevHR - dP; float rsL = (hL0 - rawPL).magnitude, rsR = (hR0 - rawPR).magnitude;
                if (!Hl5WristOk(1f, dP, delta, hL0, hR0, lw, rsL, rsR)) { float lo = 0f, hi = 1f; for (int it = 0; it < 10; it++) { float mid = 0.5f * (lo + hi); if (Hl5WristOk(mid, dP, delta, hL0, hR0, lw, rsL, rsR)) lo = mid; else hi = mid; } delta = dP + (delta - dP) * lo; hl5BackN++; }
            }
            bool want5 = (onL || onD) && delta.sqrMagnitude > 1e-8f; hl5Act = false;
            if (want5)
            {
                Quaternion qLU = lUA.rotation, qLL = lLA.rotation, qL0 = lH.rotation, qRU = rUA.rotation, qRL = rLA.rotation, qR0 = rH.rotation;
                Vector3 pL0 = lH.position, pR0 = rH.position, aT0L = armTL, aT0R = armTR; float sep0 = (pR0 - pL0).magnitude;
                float sc = 1f;
                for (int tr = 0; tr < 4 && !hl5Act; tr++, sc *= 0.5f)
                {
                    if (tr == 3) sc = 0f; if (sc <= 0f) break;
                    Vector3 dd = delta * sc; armTL = pL0 + dd; armTR = pR0 + dd;
                    SolveArmsCached(); lH.rotation = qL0; rH.rotation = qR0; HandsFromBones();
                    Vector3 uaL = C5.InverseTransformDirection(lLA.position - lUA.position).normalized, uaR = C5.InverseTransformDirection(rLA.position - rUA.position).normalized;
                    bool elev = !hl5Init || ((Vector3.Angle(hl5UaPL, uaL) <= Mathf.Max(HD5_ELEV_DEG, Vector3.Angle(hl5UaPL, uaL0)) + 0.01f) && (Vector3.Angle(hl5UaPR, uaR) <= Mathf.Max(HD5_ELEV_DEG, Vector3.Angle(hl5UaPR, uaR0)) + 0.01f));
                    bool bar = Mathf.Abs((rH.position - lH.position).magnitude - sep0) <= HD5_BAR_TOL_M && (lH.position - (pL0 + dd)).magnitude <= HD5_BAR_TOL_M && (rH.position - (pR0 + dd)).magnitude <= HD5_BAR_TOL_M;
                    if (elev && bar) { hl5Act = true; if (tr > 0) hl5BackN++; }
                    else { lUA.rotation = qLU; lLA.rotation = qLL; lH.rotation = qL0; rUA.rotation = qRU; rLA.rotation = qRL; rH.rotation = qR0; HandsFromBones(); }
                }
                if (!hl5Act) { armTL = aT0L; armTR = aT0R; hl5BackN++; hd5O = Vector3.zero; }   // nothing applied: the band restarts softly from 0
                else { if (sc < 1f) hd5O *= sc; lim6_125 |= 131072; if (adv) hl5N++; if (adv && hd5O.sqrMagnitude > 1e-8f) hd5N++; }
            }
            Vector3 fin = HandleCentre5() - HipCentre5();
            hl5DPrev = hl5Act ? fin - raw : Vector3.zero;   // applied handle delta this frame (hands moved by the same world offset)
            if (onL && (fin - hl5Lim).sqrMagnitude > 1e-8f) hl5Lim = fin;   // back-off / reach / not applied: carry the true point (history and next step start from it, no step later)
            if (onL && adv && (inWin || after)) { hl5HP[hl5HH] = hl5Lim; hl5HT[hl5HH] = hl5Clock; hl5HH = (hl5HH + 1) % hl5HP.Length; hl5HN = Mathf.Min(hl5HN + 1, hl5HP.Length); }
            if (adv && hl5Init) { hl5V = (fin - hl5PrevFin).magnitude / driveDt; hl5VRaw = (raw - hl5PrevRaw).magnitude / driveDt; }
            else if (!hl5Init || snapAll) { hl5V = 0f; hl5VRaw = 0f; }
            if (adv || !hl5Init || snapAll)
            {
                hl5PrevFin = fin; hl5PrevRaw = raw; Vector3 hip2 = HipCentre5(); hl5PrevHL = lH.position - hip2; hl5PrevHR = rH.position - hip2;
                hl5UaPL = C5.InverseTransformDirection(lLA.position - lUA.position).normalized; hl5UaPR = C5.InverseTransformDirection(rLA.position - rUA.position).normalized;
            }
            hl5D = fin.magnitude; hd5Err = hl5D < Hd5Min ? hl5D - Hd5Min : (hl5D > Hd5Max ? hl5D - Hd5Max : 0f); hl5Init = true;
        }
        string Hl5Dbg() { var ic = System.Globalization.CultureInfo.InvariantCulture; return string.Format(ic, ",{0:0.0000},{1:0.0000},{2:0.0000},{3:0.0000},{4},{5:0.0000},{6:0.0000},{7}", hl5V, hl5VRaw, hl5D, float.IsNaN(hl5T) ? -99f : hl5T, hl5Act ? 1 : 0, hd5Off, hd5Err, hl5BackN); }
        public const float PF211_LEAN_W0 = 0.05f, PF211_LEAN_W1 = 0.20f, PF211_LEAN_W2 = 1.20f, PF211_LEAN_W3 = 1.45f;   // ease window after the ball (s)
        bool pfEnvInit211, pfClkValid211, pfPost211, pfActive211, pfRg211, pfLeanInit211; float pfPrevTau211 = float.NaN, pfRate211 = 1f, pfSince211, pfT211 = float.NaN, pfD211 = PF211_D_DEFAULT_M, pfKw211, pfLeanWin211;
        Vector3 pfLeanS211, pfLeanV211;
        public float PoseFixClock211 => pfT211;          // s rel. ball, real time (NaN = off); for Blake's per-frame log
        public float PoseFixKeptW211 => pfKw211;         // kept (handle) arm straight weight
        public float PoseFixLeanWin211 => pfLeanWin211;  // lean ease window weight
        // POSE-210m6b #2 (Blake QA-210m5 #2, Karthik): PoseFixLean211 re-lerped LeanTotalDeg / leanUp inside the REF211 apex window and pulled the 64 deg apex
        // lean back down (B1/B3/B5 45-55, peak early). While the apex lift is active (apexW211 > 0 and the lift branch applied it this frame) the lean ease
        // is skipped: PoseFixLean211 runs pass-through (window 0, velocity tracked) so it re-enters smoothly after the apex. env SKIVIEW_PFLEAN_APEXSKIP211=0 = 210m6 behaviour.
        [Tooltip("POSE-210m6b #2: skip the PoseFixLean211 ease while the REF211 apex lift is active (env SKIVIEW_PFLEAN_APEXSKIP211=0 = off)")] public bool pfLeanApexSkip211 = true;
        bool pfApexSkipEnv211, apexLiftOn211; int pfApexSkipN211;
        public bool ApexLiftOn211 => apexLiftOn211;      // apex lift applied this frame (lean ease skipped when pfLeanApexSkip211)
        public int PoseFixLeanApexSkips211 => pfApexSkipN211;
        public bool PoseFixRegrab211 => pfRg211;
        static float Ss211(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
        float PfRgDur211() => Mathf.Clamp(1.5f * pfD211 / (PF211_REGRAB_WRIST_M * 60f * 0.95f), PF211_RG_MIN_S, PF211_RG_MAX_S);   // smoothstep peak speed 1.5 D / T <= 0.95 x 2 cm/frame
        float PoseFixRel211(float t) { float rg0 = PF211_RG_T0_S, rg1 = rg0 + PfRgDur211(); return Ss211(PF211_REL_ON_S, PF211_REL_FULL_S, t) * (1f - Ss211(rg0, rg1, t)); }
        float PoseFixKw211(float t) { float rg0 = PF211_RG_T0_S, d = PfRgDur211(); return Ss211(PF211_KW_ON0_S, PF211_KW_ON1_S, t) * (1f - Ss211(rg0 + PF211_KW_OFF0 * d, rg0 + PF211_KW_OFF1 * d, t)); }
        /// <summary>REF211-POSE-FIX ball clock: seconds relative to the ball in REAL (presentation) time. After the ball it integrates dt from the frame
        /// ballTau changes sign; before the ball it is -ballTau / rate, with rate = -dTau/dt smoothed (ballTau is distance-based, SkiViewGame.cs:893).
        /// Holds on dt<=0 re-evaluations, resets on snap. offline replay: /workspace/skiview-qa/karthik/r6b23/store-210/diego-p1/posefix211_offline.py</summary>
        void PoseFixClockStep211(float dt)
        {
            if (float.IsNaN(ballTau)) { pfClkValid211 = false; pfPrevTau211 = float.NaN; pfT211 = float.NaN; qf4PreRun = false; return; }
            if (holdAll) return;
            if (float.IsNaN(pfPrevTau211) || snapAll) { pfRate211 = 1f; pfPost211 = ballTau <= 0f; pfSince211 = pfPost211 ? -ballTau : 0f; qf4PreRun = false; }
            else
            {
                float d = pfPrevTau211 - ballTau;
                if (pfPrevTau211 > 0f && ballTau <= 0f) { float r = (dt > 0f && d > 1e-6f) ? d / dt : pfRate211; pfPost211 = true; pfSince211 = -ballTau / Mathf.Max(PF211_RATE_MIN, r); }
                else if (ballTau > 0f && pfPrevTau211 <= 0f) { pfPost211 = false; pfRate211 = 1f; }
                else if (pfPost211) pfSince211 += dt;
                if (!pfPost211 && Mathf.Abs(d) < 0.5f && dt > 0f) { float r = Mathf.Clamp(d / dt, PF211_RATE_MIN, PF211_RATE_MAX); pfRate211 += (r - pfRate211) * (1f - Mathf.Exp(-dt / PF211_RATE_TAU_S)); }
            }
            pfPrevTau211 = ballTau; pfClkValid211 = true;
            float tRaw = pfPost211 ? pfSince211 : -ballTau / Mathf.Max(PF211_RATE_MIN, pfRate211);
            // QAFIX-210m4 D-01: -ballTau/rate is not monotonic when the rate estimate swings (38 OFF B4: release 0.079 -> 0.000 -> 0.256 over
            // three frames). The dip to 0 latched the bar at the release onset and the free hand then rode the straight handle arm (elbow 175).
            // Pre-ball, real time never runs backwards and at most PF211_CLK_MAX_RATE x forwards; dt<=0 re-evaluations hold.
            if (qaFix210m4 && !pfPost211 && qf4PreRun && !snapAll && !float.IsNaN(pfT211)) tRaw = dt > 0f ? Mathf.Clamp(tRaw, pfT211, pfT211 + PF211_CLK_MAX_RATE * dt) : pfT211;
            qf4PreRun = !pfPost211;
            pfT211 = tRaw;
        }
        /// <summary>REF211-POSE-FIX lean ease: SmoothDamp on the body lean axis inside the post-ball window (pass-through outside it, velocity tracked
        /// so entry is continuous), capped at PF211_LEAN_MAX_DPS. Holds on dt<=0, snaps on init/reset.</summary>
        Vector3 PoseFixLean211(Vector3 want, float dt, bool passThrough = false)
        {
            float t = (pfClkValid211 && pfPost211) ? pfT211 : -1f;
            float win = (t < 0f || passThrough) ? 0f : Ss211(PF211_LEAN_W0, PF211_LEAN_W1, t) * (1f - Ss211(PF211_LEAN_W2, PF211_LEAN_W3, t));   // POSE-210m6b #2: passThrough = apex lift active (window 0, state/velocity still tracked so the exit is continuous)
            pfLeanWin211 = win;
            if (snapAll || !pfLeanInit211) { pfLeanS211 = want; pfLeanV211 = Vector3.zero; pfLeanInit211 = true; return want; }
            if (holdAll || dt <= 0f) return pfLeanS211.sqrMagnitude > 1e-8f ? pfLeanS211.normalized : want;
            if (win <= 0f) { pfLeanV211 = (want - pfLeanS211) / dt; pfLeanS211 = want; return want; }
            float st = Mathf.Lerp(PF211_LEAN_ST_OUT_S, PF211_LEAN_ST_IN_S, win);
            pfLeanS211 = Vector3.SmoothDamp(pfLeanS211, want, ref pfLeanV211, st, PF211_LEAN_MAX_DPS * Mathf.Deg2Rad, dt);
            return pfLeanS211.sqrMagnitude > 1e-8f ? pfLeanS211.normalized : want;
        }
        float worldW125, worldLeanSgn125;   // TURNFIX: blend weight (falls only, after the ball); signed world lean (deg, + = skier's right)
        [Tooltip("#125 GRIP-ELBOW-v1g: R reach lift at 2/4/6 starts at this ballTau (s before the ball)")] public float rReachTauStart = 0.75f;
        [Tooltip("#125 GRIP-ELBOW-v1g: R reach lift done at this ballTau")] public float rReachTauEnd = 0.40f;
        [Tooltip("#125 GRIP-ELBOW-v1g: max rate of the R reach weight (s for 0->1)")] public float rReachRampS = 0.35f;
        [Tooltip("#125 GRIP-ELBOW-v1g: re-grab smoothstep duration (s); 0.2 = 6 frames at 29.97; 0 = old exp blend")] public float regrabTime = 0.2f;
        [Tooltip("#125 GRIP-ELBOW-v1g: R reach weight fall time (s) after the ball")] public float rReachDownS = 0.3f;
        [Tooltip("#125 GRIP-ELBOW-v1g: ease-out power on the R reach weight (1 = linear)")] public float rReachShape = 2f;
        [Tooltip("#125 GRIP-ELBOW-v1g: R lift timing from ballTau alone (not the L reach phase) before the ball")] public bool rReachOwn = true;
        [Tooltip("#125 GRIP-ELBOW-v1g: R reach path, 0 = straight line, 1 = swing about the shoulder")] public float rReachArc = 0.5f;
        [Tooltip("#125 GRIP-ELBOW-v1g: max swing rate of the held R hand target about the shoulder (deg/s, 0 = off); 330 = 11 deg/frame at 29.97")] public float rHoldMaxDegPerS = 330f;
        [Tooltip("#125 GRIP-ELBOW-L A2: L-only. L release/re-grab weight rate-limited both ways (lRelRampS); L reach/release targets swung about the L shoulder (no straight-lerp elbow fold); L hand target direction in the chest frame swings at most lMaxDegPerS (330 = 11 deg/frame at 29.97). R untouched.")] public bool lEaseOn = true; public float lRelRampS = 0.30f, lMaxDegPerS = 330f; float lRelW; bool lEaseInit, lDirInit; Vector3 lDir;
        [Tooltip("#125 GRIP-ELBOW-L A3: L re-grab (weight going down, after the reach/release peak) ramps over lRegrabRampS; the L tuck pole weight eases at the same rate; held-L before the ball (L weight 0, ballTau>0) is exactly base (plain reach lerp, no swing limit).")] public float lRegrabRampS = 0.33f, lRegrabMaxDegPerS = 235f; float lTuckW; bool lPreHeld, lRegrabbing, lPoleInit; Vector3 lPoleDir;   // A3b: L elbow pole direction (chest frame) gets the same swing limit; during the L re-grab both limits are lRegrabMaxDegPerS
        static Vector3 SwingLerp125(Vector3 o, Vector3 a, Vector3 b, float w) { Vector3 a0 = a - o, a1 = b - o; Vector3 h0 = new Vector3(a0.x, 0f, a0.z), h1 = new Vector3(a1.x, 0f, a1.z); if (h0.sqrMagnitude < 1e-5f || h1.sqrMagnitude < 1e-5f) return Vector3.Lerp(a, b, w); Vector3 hd = Vector3.Slerp(h0.normalized, h1.normalized, w) * Mathf.Lerp(h0.magnitude, h1.magnitude, w); return new Vector3(o.x + hd.x, Mathf.Lerp(a.y, b.y, w), o.z + hd.z); }   // Pro horizontal-arc swing (never arcs upward over +Y!)
        Vector3 rHoldDir; bool rHoldInit;
        [Tooltip("#125 GRIP-ELBOW-v1g: 1 = ease the R reach back down after the ball too (rReachDownS); 0 = v2.7 drop at the ball (a slow drop puts the R palm into the bar f293-299)")] public float rReachHoldAfter = 0f;
        [Tooltip("#125 REACH-HANDLE-ARM-v2 (ARM-SPEC-SCOTT-v1 c8c1b74f): handle (inside) arm straight along the rope toward the boat at the reach, free (outside) hand low/close to its hip, elbow ~90 down/back; re-grab with the handle still out front")] public bool reachHandleOn = true;
        [Tooltip("#125 REACH-HANDLE-ARM-v2: handle-arm target length (x armLen) from the shoulder toward the boat; IK clamps at 0.999 so >1 = straight (base 0.97)")] public float reachHandleLen = 1.02f;
        [Tooltip("#125 REACH-HANDLE-ARM-v2: free hand target distance (x armLen) from its shoulder; ~0.71 = elbow 90 deg for equal bones")] public float freeRelaxLen = 0.71f;
        [Tooltip("#125 REACH-HANDLE-ARM-v2-r2: holding wrist target distance (x armLen) re-applied after Seat(); >1.04 covers the palm offset already removed and the clavicle shoulder shift (<=~2 cm); 0 = off")] public float reachStraightLen = 1.06f; float rhWL125, rhWR125;
        /* r5 toe-hold */ [System.NonSerialized] public bool toeHandsFree125;
        /* r5 pre-gate tall coast */ [System.NonSerialized] public bool preGateGlide125;
        /* r6b7 B2 */ [System.NonSerialized] public bool trickOn125, trickAirborne125;
        /* r6b7 B1 */ Vector3 handBindL125, handBindR125; bool handBind125;
        /* #125 v2-r4 */ [System.NonSerialized] public int BarKeep125; public float freeHandDist125 = 0.355f, freeHandMinY125 = 0.12f;   /* v2-r7: dead r4 limiter fields/LimElbow125 removed */
        [Tooltip("#125 REACH-HANDLE-ARM-v2-r3: WaterClearance (read by SkiViewGame rollLimit, the 'keep the body out of the water' lean cap) from body bones only; arms/hands no longer feed the skier roll -> legs/hips (LEGTRACE: r2b free L hand 0.2 cm clearance at f278 set rollLimit, legs moved from f279)")] public bool clearBodyOnly125 = true; public float WaterClearanceArms125 { get; private set; } = 1f;
        [Tooltip("#125 REACH-HANDLE-ARM-v2-r3: holding-arm push-out weight ramps IN over reachRampS125 (r2b f193 -87.5 pop: ReleaseR*4 jump), stays out while the free hand's release > seatRel125 (not seated), then ramps OUT over holdOutDownS125")] public float reachRampS125 = 0.25f, holdOutDownS125 = 0.20f, seatRel125 = 0.02f; float rhHoldL125; bool reachEnvInit125;
        static Vector3 Straight125(Vector3 sh, Vector3 t, float len, float w) { if (w <= 0f) return t; Vector3 d = t - sh; float m = d.magnitude; if (m < 1e-4f || m >= len) return t; return sh + d / m * Mathf.Lerp(m, len, Mathf.Clamp01(w)); }
        /* #125 v2-r6 */ public float elbowMaxDegPerFrame125 = 12f, wristMaxPerFrame125 = 0.105f, handMinY125 = 0.09f, seatDist125 = 0.05f; bool barLatch125; float wakeW125; float pullW125, rfMax125; int keepSide125, latchBuoy125 = -1, keepBuoy125 = -1, fbN125; float holdInt125 = -1f;   /* v2-r9: kept-arm straight interior held until the free palm latches */ float fbW125;
        float h0P4 = float.NaN; int fSideP4 = 1; Vector3 bestL4f; float wakeWL125; Vector3 off4g; bool off4gInit; Vector3 shDL4h, shDR4h, shPL4h, shPR4h, gL4h; bool act4h;   /* p4h */ int n4g;   /* p4g: smoothed hip-relative shared wake spot */   /* p4f 2: even-ball free-L wake weight, 0.25 s ramp */   /* p4 R: free-hand torso height at the re-grab start */
        static int passCtr125; int passId125, frameIdx125 = -1, capIdx125 = -1; bool finInit125; Vector3 finCurL125, finCurR125, finPrevL125, finPrevR125, finCurSL125, finCurSR125, finPrevSL125, finPrevSR125; float finCurEL125, finCurER125, finPrevEL125, finPrevER125, hd6L125 = -1f, hd6R125 = -1f; int lim6_125;
        static float Interior125(Vector3 s, Vector3 e, Vector3 h) { return Vector3.Angle(s - e, h - e); }
        static float IntOf125(float a, float b, float d) { float dc = Mathf.Clamp(d, Mathf.Abs(a - b) + 1e-3f, a + b); return Mathf.Acos(Mathf.Clamp((a * a + b * b - dc * dc) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg; }
        Vector3 ElbClamp125(Vector3 sh, Vector3 t, float a, float b, float prevInt, ref int f, int bit = 1) {   /* radial: shoulder->target distance so the elbow interior stays within prev +-12 */
            Vector3 v = t - sh; float d = v.magnitude; if (d < 1e-4f) return t; float th = IntOf125(a, b, d), thL = Mathf.Clamp(th, prevInt - elbowLimDt125, prevInt + elbowLimDt125);
            if (Mathf.Abs(thL - th) < 1e-3f) return t; f |= bit; return sh + v / d * Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * Mathf.Cos(thL * Mathf.Deg2Rad))); }
        int LimArm125(Transform ua, Transform la, Transform hb, ref Vector3 t, Vector3 prevLocal, float prevInt, bool shRel, Vector3 prevSh) {   /* shRel (holding arm while the bar is kept on it): wrist step measured shoulder-relative in the chest frame, so the straight arm swinging with the shoulder is not shortened (B2STRAIGHT trace) */   /* v2-r7 JOINT cap: elbow +-12 never exceeded (radial clamp applied last); wrist step (CHEST-local, = gateA3/elbow.csv w frame) scaled back by bisection until <= cap; leftover carries */
            int f = 0; float a = Vector3.Distance(ua.position, la.position), b = Vector3.Distance(la.position, hb.position); if (a < 1e-4f || b < 1e-4f) return 0;
            Transform C = chest ? chest : transform; Vector3 sh = ua.position, pw = shRel ? sh + C.TransformVector(prevSh) : C.TransformPoint(prevLocal);
            Vector3 t0 = t;
            Vector3 c1 = LimArmCand125(1f, pw, t0, sh, a, b, prevInt); int g1 = 0; ElbClamp125(sh, t, a, b, prevInt, ref g1); f |= g1;
            if (LimArmStp125(c1, shRel, C, sh, prevSh, prevLocal) <= wristLimDt125) { t = c1; return f; }
            f |= 2; float lo = 0f, hi = 1f; for (int it = 0; it < 14; it++) { float m = 0.5f * (lo + hi); if (LimArmStp125(LimArmCand125(m, pw, t0, sh, a, b, prevInt), shRel, C, sh, prevSh, prevLocal) <= wristLimDt125) lo = m; else hi = m; }
            t = LimArmCand125(lo, pw, t0, sh, a, b, prevInt); return f; }
        static float LimArmStp125(Vector3 q, bool shRel, Transform C, Vector3 sh, Vector3 prevSh, Vector3 prevLocal) => shRel ? (C.InverseTransformVector(q - sh) - prevSh).magnitude : (C.InverseTransformPoint(q) - prevLocal).magnitude;
        Vector3 LimArmCand125(float s, Vector3 pw, Vector3 t0, Vector3 sh, float a, float b, float prevInt) { int g = 0; return ElbClamp125(sh, Vector3.Lerp(pw, t0, s), a, b, prevInt, ref g); }
        static Vector3 LatAway125(Vector3 d, Vector3 fwdH, Vector3 rightH, float sideS, float fwdShare) { float fd = Mathf.Clamp(Vector3.Dot(d, fwdH) / Mathf.Max(0.2f, Mathf.Abs(Vector3.Dot(d, rightH))), -1f, 1f); return rightH * sideS + fwdH * (fd * fwdShare * Mathf.Abs(sideS)); }
        void WcSolve211(bool fL, Vector3 t, Vector3 kP, Quaternion qK, Quaternion qF, Transform kH, Transform fH) { if (fL) { armTL = t; armTR = kP; } else { armTR = t; armTL = kP; } SolveArmsCached(); kH.rotation = qK; fH.rotation = qF; HandsFromBones(); }
        static Vector3 WcAt211(float f, Vector3 hip, Vector3 relPrev, Vector3 st, float floorY, ref bool floored) { Vector3 t = hip + relPrev + st * f; floored = t.y < floorY; if (floored) t.y = floorY; return t; }
        static bool WcElevOk211(Vector3 uaPrev, Transform C, Transform fA, Transform fU, float capE) => Vector3.Angle(uaPrev, C.InverseTransformDirection(fA.position - fU.position).normalized) <= capE + 0.01f;
        bool Hl5WristOk(float s, Vector3 dP, Vector3 delta, Vector3 hL0, Vector3 hR0, float lw, float rsL, float rsR) { Vector3 dd = dP + (delta - dP) * s; return (hL0 + dd - hl5PrevHL).magnitude <= Mathf.Max(lw, rsL) + 1e-5f && (hR0 + dd - hl5PrevHR).magnitude <= Mathf.Max(lw, rsR) + 1e-5f; }
        Vector3 ClP4(Vector3 t, bool on, float d, Vector3 end, Vector3 cP4, Vector3 uP4) { if (!on || float.IsNaN(h0P4) || d <= 0.10f) return t; float lim = Mathf.Max(h0P4, Vector3.Dot(end - cP4, uP4)) - 0.02f, hh4 = Vector3.Dot(t - cP4, uP4); if (hh4 > lim) { t -= uP4 * (hh4 - lim); lim6_125 |= 512; } return t; }
        Vector3 LimF125(Vector3 t, bool lm, bool kL) { if (lm) { float wSave211 = wristLimDt125; if (pfActive211 && pfRg211) wristLimDt125 = Mathf.Min(wristLimDt125, PF211_REGRAB_WRIST_M * Mathf.Clamp(driveDt * 60f, 0.25f, 4f)); if (kL) lim6_125 |= LimArm125(rUA, rLA, rH, ref t, finPrevR125, finPrevER125, false, finPrevSR125) << 2; else lim6_125 |= LimArm125(lUA, lLA, lH, ref t, finPrevL125, finPrevEL125, false, finPrevSL125); wristLimDt125 = wSave211; } return t; }
        void SolveF125(Vector3 t, bool kL, Transform kH, Transform fH, Quaternion qK, Quaternion qF) { if (kL) { armTL = kH.position; armTR = t; } else { armTR = kH.position; armTL = t; } SolveArmsCached(); kH.rotation = qK; fH.rotation = qF; HandsFromBones(); lim6_125 |= 16; }
        Vector3 wkBar, wkSLp, wkSRp, wkLead, wkOT, wkXT, wkYT, wkZT; float wkAL, wkBL, wkAR, wkBR;
        static float WakeDI(float a, float b, float ii) => Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * Mathf.Cos(ii * Mathf.Deg2Rad)));
        static float WakeFx(float a, float b, float d) => 180f - Mathf.Acos(Mathf.Clamp((a * a + b * b - d * d) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;
        Vector3 WakeTW(Vector3 q) => wkOT + wkXT * q.x + wkYT * q.y + wkZT * q.z;
        Vector3 WakeTQ(Vector3 w) { Vector3 v4 = w - wkOT; return new Vector3(Vector3.Dot(v4, wkXT), Vector3.Dot(v4, wkYT), Vector3.Dot(v4, wkZT)); }
        float WakeSc4g(Vector3 c)
        {
            Vector3 gl = c - wkBar * handHalf, gr = c + wkBar * handHalf; gl -= handleGrip.SeatOffset(true, wkBar, wkSLp, gl); gr -= handleGrip.SeatOffset(false, wkBar, wkSRp, gr);
            float fl = WakeFx(wkAL, wkBL, Vector3.Distance(wkSLp, gl)), fr = WakeFx(wkAR, wkBR, Vector3.Distance(wkSRp, gr));
            float hard = Mathf.Max(0f, 90f - fr) + Mathf.Max(0f, fr - 120f) + Mathf.Max(0f, 80f - fl) + Mathf.Max(0f, fl - 120f);
            float hp = Mathf.Max(0f, Vector3.Distance(c, wkLead) - 0.27f);
            float ct = 0f; if (finInit125) { float x = Mathf.Max(0f, Mathf.Abs(fl - (180f - finPrevEL125)) - 3f); ct = Mathf.Min(CT4CAP, 50f * x * x); }
            if (hard > 0f) ct = CT4CAP;
            int nh = 0; if (fr < 90f || fr > 120f) nh++; if (fl < 80f || fl > 120f) nh++; float pfl = 180f - finPrevEL125, ppfl = 180f - pp4k3;
            if (finInit125 && Mathf.Abs(fl - pfl) > elbowLimDt125) nh++;
            if (finInit125) { Transform C9 = chest ? chest : transform; if (Vector3.Distance(C9.InverseTransformPoint(gl), finPrevL125) > wristLimDt125) nh++; }
            float hipV = (lt4k3 >= 9 && Vector3.Distance(c, wkLead) > 0.28f) ? 1f : 0f; float revV = (finInit125 && (fl - pfl) * (pfl - ppfl) < 0f && Mathf.Abs(fl - pfl) > 3f) ? 1f : 0f;
            fc4N++; if (nh == 0 && hipV == 0f) fc4F++; fc4H = nh; fc4Hip = hipV; fc4Rev = revV; ct4Max = Mathf.Max(ct4Max, ct); if (hard > 0f) hd4MinNZ = Mathf.Min(hd4MinNZ, 1000f * hard); ct4Ch = ct; hd4Ch = 1000f * hard;
            return 1e9f * nh + 1e7f * hipV + 1e5f * revV + 1000f * hard + (fr - 100f) * (fr - 100f) + (fl - 100f) * (fl - 100f) + 6000f * hp + ct;
        }
        readonly Transform[] clearBones = new Transform[11];
        readonly Transform[] clearBoneSrc = new Transform[11];
        readonly string[] clearBoneNames = new string[11];
        static readonly float[] clearRad = { 0.12f, 0.13f, 0.15f, 0.07f, 0.12f, 0.045f, 0.045f, 0.04f, 0.04f, 0.055f, 0.055f };
        Vector3 d8End, d8Kp, d8Ax, d8Fp, d8E, d8TL, d8TR; float d8Rf = -1f; int d8Side;   /* v2-r8d: LOG ONLY */
        /* p4g-diag LOG ONLY: per-stage wrist targets + actual hands for B2/4/6 wake rows; writes SKIVIEW_ARMDBG125 + ".g4diag.csv"; no behaviour change */
        Vector3 dgSp125, dgOpt125, dgGL125, dgGR125; float dgSc125, dgScS125, dgHip125, dgHipO125, dgPL125, dgPR125; bool dgOn125; static string dgPathG4; static bool dgInitG4;
        Vector3[] dgTL = new Vector3[9], dgTR = new Vector3[9], dgHLp = new Vector3[9], dgHRp = new Vector3[9]; float[] dgFL = new float[9], dgFR = new float[9], dgTFL = new float[9], dgTFR = new float[9], dgGap = new float[9], dgHh = new float[9];
        static float FlexD125(Vector3 s, Vector3 e, Vector3 h, Vector3 t) { float a = Vector3.Distance(s, e), b = Vector3.Distance(e, h); if (a < 1e-4f || b < 1e-4f) return -1f; return 180f - Mathf.Acos(Mathf.Clamp((a * a + b * b - (t - s).sqrMagnitude) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg; }
        void DgStage125(int k, Vector3 a, Vector3 b) { if (!lUA || !rUA || !lLA || !rLA || !lH || !rH) return; dgTL[k] = a; dgTR[k] = b; dgHLp[k] = lH.position; dgHRp[k] = rH.position;
            dgFL[k] = 180f - Interior125(lUA.position, lLA.position, lH.position); dgFR[k] = 180f - Interior125(rUA.position, rLA.position, rH.position);
            dgTFL[k] = FlexD125(lUA.position, lLA.position, lH.position, a); dgTFR[k] = FlexD125(rUA.position, rLA.position, rH.position, b);
            if (handleGrip) { Vector3 cL = handleGrip.BarCentreL, cR = handleGrip.BarCentreR, end = cR - handleGrip.BarAxis(false) * (2f * handHalf); dgGap[k] = Vector3.Distance(cL, end); dgHh[k] = lUL ? Vector3.Distance((cL + cR) * 0.5f, lUL.position) : -1f; } else { dgGap[k] = dgHh[k] = -1f; } }
        void DgLog125(int buoy, bool J) { bool want = dgOn125 || (barLatch125 && fSideP4 < 0 && reachHandleOn && !J && buoy > 0); if (!want) return;
            if (!dgInitG4) { dgInitG4 = true; string ap = System.Environment.GetEnvironmentVariable("SKIVIEW_ARMDBG125"); if (!string.IsNullOrEmpty(ap)) { dgPathG4 = ap + ".g4diag.csv"; var h = new System.Text.StringBuilder("pass,frame,cap,dt,tau,buoy,latch,fSide,wakeW,wakeWL,lim6,spotOn,spX,spY,spZ,optX,optY,optZ,score,scoreSm,hipSp,hipOpt,predFL,predFR,gLx,gLy,gLz,gRx,gRy,gRz"); for (int k = 0; k < 9; k++) h.Append(string.Format(",tLx{0},tLy{0},tLz{0},tRx{0},tRy{0},tRz{0},hLx{0},hLy{0},hLz{0},hRx{0},hRy{0},hRz{0},fL{0},fR{0},tfL{0},tfR{0},gap{0},hip{0}", k)); System.IO.File.WriteAllText(dgPathG4, h.ToString() + "\n"); } }
            if (dgPathG4 == null) { dgOn125 = false; return; } var ci = System.Globalization.CultureInfo.InvariantCulture; var s = new System.Text.StringBuilder();
            s.Append(string.Format(ci, "{0},{1},{2},{3:F4},{4:F4},{5},{6},{7},{8:F4},{9:F4},{10},{11}", passId125, frameIdx125, capIdx125, driveDt, ballTau, buoy, barLatch125 ? 1 : 0, fSideP4, wakeW125, wakeWL125, lim6_125, dgOn125 ? 1 : 0));
            s.Append(string.Format(ci, ",{0:F5},{1:F5},{2:F5},{3:F5},{4:F5},{5:F5},{6:F3},{7:F3},{8:F4},{9:F4},{10:F2},{11:F2},{12:F5},{13:F5},{14:F5},{15:F5},{16:F5},{17:F5}", dgSp125.x, dgSp125.y, dgSp125.z, dgOpt125.x, dgOpt125.y, dgOpt125.z, dgSc125, dgScS125, dgHip125, dgHipO125, dgPL125, dgPR125, dgGL125.x, dgGL125.y, dgGL125.z, dgGR125.x, dgGR125.y, dgGR125.z));
            for (int k = 0; k < 9; k++) s.Append(string.Format(ci, ",{0:F5},{1:F5},{2:F5},{3:F5},{4:F5},{5:F5},{6:F5},{7:F5},{8:F5},{9:F5},{10:F5},{11:F5},{12:F2},{13:F2},{14:F2},{15:F2},{16:F4},{17:F4}", dgTL[k].x, dgTL[k].y, dgTL[k].z, dgTR[k].x, dgTR[k].y, dgTR[k].z, dgHLp[k].x, dgHLp[k].y, dgHLp[k].z, dgHRp[k].x, dgHRp[k].y, dgHRp[k].z, dgFL[k], dgFR[k], dgTFL[k], dgTFR[k], dgGap[k], dgHh[k]));
            System.IO.File.AppendAllText(dgPathG4, s.ToString() + "\n"); dgOn125 = false;
            if (!ct4Init) { ct4Init = true; ct4Path = dgPathG4.Replace(".g4diag.csv", ".cont4k2.csv"); System.IO.File.WriteAllText(ct4Path, "pass,frame,cap,on,contChosen,hardChosen,contMax,hardMinNZ,cap4\n"); }   /* p4k2 LOG ONLY */
            System.IO.File.AppendAllText(ct4Path, string.Format(ci, "{0},{1},{2},{3},{4:F3},{5:F3},{6:F3},{7:F3},{8:F1}\n", passId125, frameIdx125, capIdx125, ct4On ? 1 : 0, ct4Ch, hd4Ch, ct4Max, hd4MinNZ == float.MaxValue ? -1f : hd4MinNZ, CT4CAP)); ct4On = false;
            if (!fc4Init) { fc4Init = true; fc4Path = dgPathG4.Replace(".g4diag.csv", ".feas4k3.csv"); System.IO.File.WriteAllText(fc4Path, "pass,frame,cap,sinceLatch,nCand,nFeasible,chosenHardViol,chosenHipViol,chosenRev,fallback,lim6\n"); }   /* p4k3 LOG ONLY */
            string fb = fc4Fb; if (fc4H > 0f) fb += (fb.Length > 0 ? ";" : "") + "no hard-feasible candidate: min-violation spot"; else if (fc4Hip > 0f) fb += (fb.Length > 0 ? ";" : "") + "hip relaxed (no hip-feasible)";
            System.IO.File.AppendAllText(fc4Path, string.Format(ci, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10}\n", passId125, frameIdx125, capIdx125, lt4k3, fc4N, fc4F, fc4H, fc4Hip, fc4Rev, fb, lim6_125)); fc4Fb = ""; }
        static Vector3 chestRight4i(Vector3 bar) { return bar.sqrMagnitude > 1e-6f ? bar.normalized : Vector3.right; }   /* p4i A2 fallback axis */
        int off4j = 99; bool arm4k, bl4k; int n4k, lim6_125g4k; float ct4Max, ct4Ch, hd4Ch, hd4MinNZ; bool ct4On; static string ct4Path; static bool ct4Init; const float CT4CAP = 900f; float pp4k3; Vector3 ua4Prev, ua4Cur; bool ua4Init; int lt4k3, fc4N, fc4F; float fc4H, fc4Hip, fc4Rev; static string fc4Path; static bool fc4Init; string fc4Fb = "";   /* p4k3: candidate filter + elevation limiter state; feas log (LOG ONLY) */   /* p4k2: blend state; continuity-term log (LOG ONLY) */
        const float PF211_STRAIGHT_DEG = 179.4f;  // 2.0.8: boat-side arm visibly straight (>= 179 deg, never > 180 deg)
        /// <summary>Kept (boat-side) wrist target moved along its own shoulder line toward a straight arm by w. Never shortens the arm.</summary>
        Vector3 KeptStraight211(bool left, Vector3 t, float w)
        {
            if (w <= 0f) return t;
            Transform u = left ? lUA : rUA, l = left ? lLA : rLA, h = left ? lH : rH;
            float a = Vector3.Distance(u.position, l.position), b = Vector3.Distance(l.position, h.position); Vector3 v = t - u.position; float d = v.magnitude;
            if (a < 1e-4f || b < 1e-4f || d < 1e-4f) return t;
            float full = Mathf.Sqrt(a * a + b * b - 2f * a * b * Mathf.Cos(PF211_STRAIGHT_DEG * Mathf.Deg2Rad));
            return d >= full ? t : u.position + v * (Mathf.Lerp(d, full, Mathf.Clamp01(w)) / d);
        }
        void SolveL4k(Vector3 t) { Quaternion q = lH.rotation; armTL = t; TwoBone(lUA, lLA, lH, t, armTgtL, false); TwistL = LimitTwist(lUA, lLA, clipLUA, twistLimitDeg); lH.rotation = q; HandsFromBones(); }   /* L-only solve from the current pose, hand world rotation kept; R bones untouched */   /* p4j 3: rendered frames since the reach path was last on */
        float elbowLimDt125 = 12f, wristLimDt125 = 0.105f, kneeShiftDt125 = 0.06f;   // P1a: dt-scaled per-call limits, set each Drive
        void FinalLimit125(int buoy, bool J) {   /* v2-r6: once per rendered frame on the FINAL world hand/elbow (after solve, Seat, grip, twist); Time.frameCount is constant 0 in the batch Editor capture (r4b/r5 'frame' col), so the rendered frame = a Drive call with dt>0; dt=0 re-evaluations are limited against the same stored frame and do not advance it */
            bool p4n7w = false;   /* p4N8: p4k3 pipeline + state run unchanged in-window */   /* p4N7 Bug C: sync-only in window (no SolveArms / LimArm) */
            if (!lUA || !rUA || !lLA || !rLA || !lH || !rH) return;
            wcFree211 = 0;   // POSE-210m6b #1: set below on re-grab frames (1 = L free, 2 = R free)
            bool adv = driveDt > 0f;
            if (adv && !p4n7AdvDone) { pp4k3 = finPrevEL125; ua4Prev = ua4Cur; frameIdx125++; if (!float.IsNaN(ballTau)) capIdx125++; if (finInit125) { finPrevL125 = finCurL125; finPrevR125 = finCurR125; finPrevSL125 = finCurSL125; finPrevSR125 = finCurSR125; finPrevEL125 = finCurEL125; finPrevER125 = finCurER125; } if (qf4HipInit) { qf4HipPrevL = qf4HipCurL; qf4HipPrevR = qf4HipCurR; } p4n7AdvDone = true; }
            if (p4n7w) {
                lim6_125 = lim6_125g4k; lim6_125g4k = 0; hd6L125 = hd6R125 = -1f;
                Transform C6p = chest ? chest : transform;
                finCurL125 = C6p.InverseTransformPoint(lH.position); finCurR125 = C6p.InverseTransformPoint(rH.position);
                finCurSL125 = C6p.InverseTransformVector(lH.position - lUA.position); finCurSR125 = C6p.InverseTransformVector(rH.position - rUA.position);
                finCurEL125 = Interior125(lUA.position, lLA.position, lH.position); finCurER125 = Interior125(rUA.position, rLA.position, rH.position);
                if (!finInit125 || snapAll) { finPrevL125 = finCurL125; finPrevR125 = finCurR125; finPrevSL125 = finCurSL125; finPrevSR125 = finCurSR125; finPrevEL125 = finCurEL125; finPrevER125 = finCurER125; finInit125 = true; }
                ua4Cur = (chest ? chest : transform).InverseTransformDirection(lLA.position - lUA.position).normalized;
                if (!ua4Init || snapAll) { ua4Prev = ua4Cur; ua4Init = true; }
                return;
            }
            bool on = reachHandleOn && !J && buoy > 0; lim6_125 = lim6_125g4k; lim6_125g4k = 0; hd6L125 = hd6R125 = -1f; d8End = d8Kp = d8Ax = d8Fp = d8E = Vector3.zero; d8Rf = -1f; d8Side = 0;
            Vector3 tL = lH.position, tR = rH.position; bool hg = handleGrip && handleGrip.Seated; if (adv) off4j = on ? 0 : Mathf.Min(off4j + 1, 99);
            if (on && hg && BarKeep125 != 0) {   /* v2-r8 (R8D-FAULT 1-4): kept arm limited+solved FIRST; end recomputed from the solved kept palm; free WRIST targeted at end - qF*oF with the free hand held at its grip rotation; one residual pass under the joint cap; w <= 1 (no fallback gain); latch on the FINAL palm */
                bool kL = BarKeep125 < 0, lm = finInit125 && !snapAll && !p4n7w; float hh = handHalf;   /* handHalf = runtime serialized value (0.100 measured r8d), source default 0.075 untouched */
                Transform kH = kL ? lH : rH, fH = kL ? rH : lH; Quaternion qK = kH.rotation, qF = fH.rotation;
                Vector3 oK = (kL ? handleGrip.BarCentreL : handleGrip.BarCentreR) - kH.position, oF = (kL ? handleGrip.BarCentreR : handleGrip.BarCentreL) - fH.position, fp = fH.position + oF, f0 = fH.position;
                Vector3 tK = kH.position; if (tK.y < handMinY125) tK.y = handMinY125;
                { Transform kU = kL ? lUA : rUA, kA = kL ? lLA : rLA; float pe = kL ? finPrevEL125 : finPrevER125; if (lm && holdInt125 < 0f && 180f - pe <= 15f) holdInt125 = pe;   /* v2-r9 TIMING: capture the straight interior once the kept arm is straight */
                  if (lm && holdInt125 > 0f) { float a = Vector3.Distance(kU.position, kA.position), b = Vector3.Distance(kA.position, kH.position); Vector3 sh = kU.position, dv = tK - sh; if (a > 1e-4f && b > 1e-4f && dv.sqrMagnitude > 1e-8f) { float dist = Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * Mathf.Cos(holdInt125 * Mathf.Deg2Rad))); tK = sh + dv.normalized * dist; lim6_125 |= 256; } } }   /* hold flex at the straight value (radial only; pose direction untouched); after the latch BarKeep=0 and the r7 joint cap releases the bend at <=12/frame */
                if (lm) { if (kL) lim6_125 |= LimArm125(lUA, lLA, lH, ref tK, finPrevL125, finPrevEL125, true, finPrevSL125); else lim6_125 |= LimArm125(rUA, rLA, rH, ref tK, finPrevR125, finPrevER125, true, finPrevSR125) << 2; }
                if ((tK - kH.position).sqrMagnitude > 2.5e-7f) { if (kL) { armTL = tK; armTR = fH.position; } else { armTR = tK; armTL = fH.position; } SolveArmsCached(); kH.rotation = qK; fH.rotation = qF; HandsFromBones(); lim6_125 |= 16; }
                Vector3 kp = kH.position + oK, ax = handleGrip.BarAxis(kL), end = kL ? kp + ax * (2f * hh) : kp - ax * (2f * hh); float d = Vector3.Distance(fp, end); if (kL) hd6R125 = d; else hd6L125 = d;
                float rf = kL ? ReleaseR : ReleaseL;
                if (!holdAll && !snapAll) {
                    if (rf <= 1e-3f) { if (adv) fbN125++; } else { fbN125 = 0; fbW125 = 0f; }
                    rfMax125 = Mathf.Max(rfMax125, rf); if (pfActive211) { if (pfRg211 && rf > 1e-3f) pullW125 = Mathf.Max(pullW125, 1f - rf); } else if (adv && rfMax125 > 0.02f && rf < rfMax125 - 0.005f) pullW125 = Mathf.Min(1f, pullW125 + 1f / 6f);   /* REF211-POSE-FIX: no +1/6 per frame snap; pullW only arms the p4 R path clamp */
                    if (adv && fbN125 > 4 && d > seatDist125) fbW125 = Mathf.Min(1f, fbW125 + 1f / 3f); }   /* fbW kept for the log only: v2-r8 drops the (1+0.5 fbW) gain */
                float w = pfActive211 ? (rf <= 1e-3f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, rf / PF211_SEAT_BAND)) : Mathf.Max(pullW125, rf <= 1e-3f ? 1f : 0f); Vector3 pT = Vector3.Lerp(fp, end, w), tF = pT - oF; if (on && tF.y < handMinY125) tF.y = handMinY125;
                Vector3 cP4 = hips ? hips.position : transform.position, uP4 = (lUA.position + rUA.position) * 0.5f - cP4; uP4 = uP4.sqrMagnitude > 1e-6f ? uP4.normalized : Vector3.up;
                if (pullW125 <= 0f) h0P4 = float.NaN; else if (float.IsNaN(h0P4)) h0P4 = Vector3.Dot(f0 - cP4, uP4);
                tF = ClP4(tF, on, d, end, cP4, uP4);   /* p4 R (Karthik): re-grab wrist path <= max(start, bar end) along the torso axis until the palm is within 0.10 of the bar end (grab point unchanged) */
                tF = LimF125(tF, lm, kL); if ((tF - fH.position).sqrMagnitude > 2.5e-7f) SolveF125(tF, kL, kH, fH, qK, qF);
                if (w > 0f) { Vector3 g = pT - (fH.position + oF); if (g.sqrMagnitude > 1e-8f) { Vector3 t2 = ClP4(tF + g, on, d, end, cP4, uP4); if (on && t2.y < handMinY125) t2.y = handMinY125; t2 = LimF125(t2, lm, kL); if ((t2 - fH.position).sqrMagnitude > 2.5e-7f) { SolveF125(t2, kL, kH, fH, qK, qF); lim6_125 |= 128; } tF = t2; } }   /* residual pass: leftover palm-to-target gap, re-limited against the same stored frame */
                if (lm) { bool redo = false; float eL = Interior125(lUA.position, lLA.position, lH.position), eR = Interior125(rUA.position, rLA.position, rH.position);   /* r7 elbow recheck kept */
                    if (Mathf.Abs(eL - finPrevEL125) > elbowLimDt125 + 0.25f) { int g = 0; float a = Vector3.Distance(lUA.position, lLA.position), b = Vector3.Distance(lLA.position, lH.position); armTL = ElbClamp125(lUA.position, lH.position, a, b, finPrevEL125, ref g); redo = true; lim6_125 |= 32; } else armTL = lH.position;
                    if (Mathf.Abs(eR - finPrevER125) > elbowLimDt125 + 0.25f) { int g = 0; float a = Vector3.Distance(rUA.position, rLA.position), b = Vector3.Distance(rLA.position, rH.position); armTR = ElbClamp125(rUA.position, rH.position, a, b, finPrevER125, ref g); redo = true; lim6_125 |= 64; } else armTR = rH.position;
                    if (redo) { SolveArmsCached(); kH.rotation = qK; fH.rotation = qF; HandsFromBones(); } }
                Vector3 kpF = kH.position + oK, axF = handleGrip.BarAxis(kL), endF = kL ? kpF + axF * (2f * hh) : kpF - axF * (2f * hh); float dF = Vector3.Distance(fH.position + oF, endF);
                if (pfActive211 && pfRg211) wcFree211 = kL ? 2 : 1;   // POSE-210m6b #1: free hand for the final cap (WristCapLast211)
                if (qaFix210m4 && pfActive211 && lm && hips && qf4HipInit && pfRg211) {   /* QAFIX-210m4(b): free wrist step vs the hips <= 2 cm per 1/60 s (1.2 m/s) in the re-grab window only (Karthik; Justin 210m4b: no release cap, no handle limiter) */
                    float capM = PF211_REGRAB_WRIST_M * Mathf.Clamp(driveDt * 60f, 0.25f, 4f);
                    Vector3 hp = hips.position, relPrev = kL ? qf4HipPrevR : qf4HipPrevL, st = (fH.position - hp) - relPrev; float m = st.magnitude;
                    if (m > capM + 1e-4f) { Vector3 tC = hp + relPrev + st * (capM / m); if (on && tC.y < handMinY125) tC.y = handMinY125; SolveF125(tC, kL, kH, fH, qK, qF); if (adv) qf4WristCapN++; lim6_125 |= 32768; } }
                if (qaFix210m4 && lm && (rf > 1e-3f || pfRg211)) {   /* QAFIX-210m4b (Justin): hard elbow floor 65 deg interior on the free arm at every ball; corrects only below it (radial, keeps the direction) */
                    Transform fu = kL ? rUA : lUA, fl = kL ? rLA : lLA; float eF = Interior125(fu.position, fl.position, fH.position);
                    if (fu && fl && eF < PF211_ELBOW_FLOOR_DEG - 0.05f) { float ea = Vector3.Distance(fu.position, fl.position), eb = Vector3.Distance(fl.position, fH.position); Vector3 ev = fH.position - fu.position; float ed = ev.magnitude;
                        if (ed > 1e-4f) { Vector3 tE = fu.position + ev / ed * Mathf.Sqrt(Mathf.Max(0f, ea * ea + eb * eb - 2f * ea * eb * Mathf.Cos(PF211_ELBOW_FLOOR_DEG * Mathf.Deg2Rad))); if (on && tE.y < handMinY125) tE.y = handMinY125; SolveF125(tE, kL, kH, fH, qK, qF); if (adv) qf4ElbFloorN++; lim6_125 |= 65536; } } }
                kpF = kH.position + oK; axF = handleGrip.BarAxis(kL); endF = kL ? kpF + axF * (2f * hh) : kpF - axF * (2f * hh); dF = Vector3.Distance(fH.position + oF, endF);
                bool qf4LatchOk = !qaFix210m4 || !pfActive211 || (rfMax125 >= PF211_LATCH_MIN_REL && pfT211 >= 0f);   /* QAFIX-210m4 D-01: no latch on a release-onset dip (B4 38 OFF latched at -0.44 s) */
                if (!holdAll && !snapAll && rf <= 1e-3f && dF <= seatDist125 && qf4LatchOk) { barLatch125 = true; latchBuoy125 = buoy; fSideP4 = kL ? 1 : -1; if (!kL) lim6_125 |= 2048; }   /* p4f 3: 2048 = latch frame on an even ball (L at the R-palm bar end, dF<=seatDist; coupling starts here) */   /* v2-r8: latch measured on the FINAL palm */
                d8End = end; d8Kp = kp; d8Ax = ax; d8Fp = fp; d8E = tF - f0; d8Rf = rf; d8Side = kL ? 1 : -1; d8TL = kL ? tK : tF; d8TR = kL ? tF : tK; }
            else {
            if (on && !p4n7w && hg && barLatch125 && fSideP4 < 0 && latchBuoy125 == buoy) { Vector3 end4f = handleGrip.BarCentreR - handleGrip.BarAxis(false) * (2f * handHalf); bool keep4j = false; if (act4h && finInit125 && !snapAll) { Transform C4 = chest ? chest : transform; keep4j = Mathf.Abs(Interior125(lUA.position, lLA.position, lH.position) - finPrevEL125) <= elbowLimDt125 && Vector3.Distance(C4.InverseTransformPoint(lH.position), finPrevL125) <= wristLimDt125; }   /* p4j (b): even-ball wake - keep the grip-seated L result if within 12 deg/frame and 0.105 m/frame of the previous final */
                tL = keep4j ? lH.position : act4h ? gL4h : end4f - (handleGrip.BarCentreL - lH.position); lim6_125 |= 1024; }   /* p4h 4 */   /* p4f 3 (Karthik): from the latch, B2/4/6 L wrist target = R-palm bar end (as :231); 1024 logged in lim_r6 */
            if (on) { if (tL.y < handMinY125) tL.y = handMinY125; if (tR.y < handMinY125) tR.y = handMinY125; }
            if (on && finInit125 && !snapAll && !p4n7w) { lim6_125 |= LimArm125(lUA, lLA, lH, ref tL, finPrevL125, finPrevEL125, BarKeep125 < 0, finPrevSL125); lim6_125 |= LimArm125(rUA, rLA, rH, ref tR, finPrevR125, finPrevER125, BarKeep125 > 0, finPrevSR125) << 2; }
            d8TL = tL; d8TR = tR;
            if ((tL - lH.position).sqrMagnitude > 2.5e-7f || (tR - rH.position).sqrMagnitude > 2.5e-7f) { armTL = tL; armTR = tR; SolveArmsCached(); HandsFromBones(); lim6_125 |= 16;
                if (on && finInit125 && !snapAll && !p4n7w) { bool redo = false;   /* v2-r7: re-check the solved elbow; one radial correction + re-solve if the solver landed outside +-12 */
                    float eL = Interior125(lUA.position, lLA.position, lH.position), eR = Interior125(rUA.position, rLA.position, rH.position);
                    if (Mathf.Abs(eL - finPrevEL125) > elbowLimDt125 + 0.25f) { int g = 0; float a = Vector3.Distance(lUA.position, lLA.position), b = Vector3.Distance(lLA.position, lH.position); armTL = ElbClamp125(lUA.position, lH.position, a, b, finPrevEL125, ref g); redo = true; lim6_125 |= 32; }
                    if (Mathf.Abs(eR - finPrevER125) > elbowLimDt125 + 0.25f) { int g = 0; float a = Vector3.Distance(rUA.position, rLA.position), b = Vector3.Distance(rLA.position, rH.position); armTR = ElbClamp125(rUA.position, rH.position, a, b, finPrevER125, ref g); redo = true; lim6_125 |= 64; }
                    if (redo) { SolveArmsCached(); HandsFromBones(); } } }
            }
            { Transform C8 = chest ? chest : transform; Vector3 u8 = C8.InverseTransformDirection(lLA.position - lUA.position).normalized;   /* p4k3 (c): L upper-arm direction change <=14.5 deg/frame (bounds the elevation step) on latched even frames; reverted if hands >0.05 (hands win); 16384 */
              if (on && !p4n7w && barLatch125 && fSideP4 < 0 && latchBuoy125 == buoy && finInit125 && !snapAll && ua4Init && handleGrip && handleGrip.Seated) { float an = Vector3.Angle(ua4Prev, u8);
                if (an > 14.5f) { Quaternion u0 = lUA.rotation, l0 = lLA.rotation, hq = lH.rotation; Vector3 w0 = lH.position; Vector3 want = C8.TransformDirection(Vector3.Slerp(ua4Prev, u8, 14.5f / an));
                  lUA.rotation = Quaternion.FromToRotation(lLA.position - lUA.position, want) * lUA.rotation; lLA.rotation = Quaternion.FromToRotation(lH.position - lLA.position, w0 - lLA.position) * lLA.rotation; lH.rotation = hq; HandsFromBones();
                  Vector3 e9 = handleGrip.BarCentreR - handleGrip.BarAxis(false) * (2f * handHalf); bool bad = Vector3.Distance(e9, handleGrip.BarCentreL) > 0.05f && Vector3.Distance(e9, handleGrip.BarCentreL) > 1e-4f + 0f || Mathf.Abs(Interior125(lUA.position, lLA.position, lH.position) - finPrevEL125) > elbowLimDt125 + 0.25f;
                  if (bad) { lUA.rotation = u0; lLA.rotation = l0; lH.rotation = hq; HandsFromBones(); fc4Fb = "elev>15 kept (hands/elbow win)"; } else { lim6_125 |= 16384; fc4Fb = "elev limited"; } }
                u8 = C8.InverseTransformDirection(lLA.position - lUA.position).normalized; }
              ua4Cur = u8; if (!ua4Init || snapAll) { ua4Prev = u8; ua4Init = true; } }
            if (on) { arm4k = true; bl4k = false; n4k = 0; }
            else if (!p4n7w && finInit125 && !snapAll && lUA && lLA && lH) {   /* p4k2 1: end of the reach window - L-only blend; skipped inside p4N7 window */
                Transform C5 = chest ? chest : transform; Vector3 pPrev = C5.TransformPoint(finPrevL125), bse = lH.position; float e5 = Interior125(lUA.position, lLA.position, lH.position);
                if (adv && arm4k) { arm4k = false; n4k = 0; bl4k = Vector3.Distance(bse, pPrev) > 0.005f || Mathf.Abs(e5 - finPrevEL125) > 1f; }
                if (bl4k) { if (adv) n4k++; int rem = Mathf.Max(1, 4 - n4k + 1); Vector3 dv = bse - pPrev; bool done = n4k > 4 && dv.magnitude <= 0.019f && Mathf.Abs(e5 - finPrevEL125) <= elbowLimDt125;
                    if (done) { if (adv) bl4k = false; }
                    else { float stp = Mathf.Min(0.019f, dv.magnitude / rem); Vector3 t5 = dv.magnitude > 1e-6f ? pPrev + dv.normalized * stp : bse; SolveL4k(t5);
                        if (Mathf.Abs(Interior125(lUA.position, lLA.position, lH.position) - finPrevEL125) > elbowLimDt125) { int g = 0; float a = Vector3.Distance(lUA.position, lLA.position), b = Vector3.Distance(lLA.position, lH.position); SolveL4k(ElbClamp125(lUA.position, t5, a, b, finPrevEL125, ref g)); }
                        lim6_125 |= 4096; } } }
            Transform C6 = chest ? chest : transform; finCurL125 = C6.InverseTransformPoint(lH.position); finCurR125 = C6.InverseTransformPoint(rH.position); finCurSL125 = C6.InverseTransformVector(lH.position - lUA.position); finCurSR125 = C6.InverseTransformVector(rH.position - rUA.position); finCurEL125 = Interior125(lUA.position, lLA.position, lH.position); finCurER125 = Interior125(rUA.position, rLA.position, rH.position);
            if (!finInit125 || snapAll) { finPrevL125 = finCurL125; finPrevR125 = finCurR125; finPrevSL125 = finCurSL125; finPrevSR125 = finCurSR125; finPrevEL125 = finCurEL125; finPrevER125 = finCurER125; finInit125 = true; }
            if (hips) { qf4HipCurL = lH.position - hips.position; qf4HipCurR = rH.position - hips.position; if (!qf4HipInit || snapAll) { qf4HipPrevL = qf4HipCurL; qf4HipPrevR = qf4HipCurR; qf4HipInit = true; } } }   /* QAFIX-210m4: hip-relative final hands */
        static string armDbgPath; static bool armDbgInit;
        void ArmDbg125(float armLen) { if (!armDbgInit) { armDbgInit = true; armDbgPath = System.Environment.GetEnvironmentVariable("SKIVIEW_ARMDBG125"); if (!string.IsNullOrEmpty(armDbgPath)) System.IO.File.WriteAllText(armDbgPath, "frame,tau,relL,relR,rhWL,rhWR,armLen,laL,lbL,laR,lbR,shLx,shLy,shLz,tLx,tLy,tLz,hLx,hLy,hLz,shRx,shRy,shRz,tRx,tRy,tRz,hRx,hRy,hRz,dTgtL,dHandL,missL,dTgtR,dHandR,missR,clavL,clavR,clearPrev,clearArmsPrev,rhHoldL,fc_r6,pass_r6,frame_r6,cap_r6,dt_r6,keep_r6,latch_r6,fbN_r6,fbW_r6,hdL_r6,hdR_r6,lim_r6,elbIntL_r6,elbIntR_r6,pullW_r7,side8,rf8,endX8,endY8,endZ8,kpX8,kpY8,kpZ8,axX8,axY8,axZ8,fpPreX8,fpPreY8,fpPreZ8,eX8,eY8,eZ8,tLX8,tLY8,tLZ8,tRX8,tRY8,tRZ8,hRX8,hRY8,hRZ8,palmLX8,palmLY8,palmLZ8,palmRX8,palmRY8,palmRZ8,hdFinR8,hdFinL8,qRx8,qRy8,qRz8,qRw8,hipLX8,hipLY8,hipLZ8,hipRX8,hipRY8,hipRZ8,hhV5,hhRawV5,hhD5,hlT5,hlOn5,hdOff5,hdErr5,hlBack5\n"); } if (string.IsNullOrEmpty(armDbgPath) || !lUA || !rUA || !lH || !rH || !lLA || !rLA) return; var ic = System.Globalization.CultureInfo.InvariantCulture; System.Func<Vector3, string> V = v => string.Format(ic, "{0:0.00000},{1:0.00000},{2:0.00000}", v.x, v.y, v.z); System.IO.File.AppendAllText(armDbgPath, string.Format(ic, "{0},{1:0.000},{2:0.000},{3:0.000},{4:0.000},{5:0.000},{6:0.0000},{7:0.0000},{8:0.0000},{9:0.0000},{10:0.0000},", Time.frameCount, ballTau, ReleaseL, ReleaseR, rhWL125, rhWR125, armLen, Vector3.Distance(lUA.position, lLA.position), Vector3.Distance(lLA.position, lH.position), Vector3.Distance(rUA.position, rLA.position), Vector3.Distance(rLA.position, rH.position)) + V(lUA.position) + "," + V(armTL) + "," + V(lH.position) + "," + V(rUA.position) + "," + V(armTR) + "," + V(rH.position) + string.Format(ic, ",{0:0.0000},{1:0.0000},{2:0.0000},{3:0.0000},{4:0.0000},{5:0.0000},{6:0.00},{7:0.00},{8:0.0000},{9:0.0000},{10:0.000}\n", Vector3.Distance(lUA.position, armTL), Vector3.Distance(lUA.position, lH.position), Vector3.Distance(armTL, lH.position), Vector3.Distance(rUA.position, armTR), Vector3.Distance(rUA.position, rH.position), Vector3.Distance(armTR, rH.position), clavicle ? clavicle.LastDegL : 0f, clavicle ? clavicle.LastDegR : 0f, WaterClearance, WaterClearanceArms125, rhHoldL125).TrimEnd('\n') + string.Format(ic, ",{0},{1},{2},{3},{4:0.00000},{5},{6},{7},{8:0.000},{9:0.0000},{10:0.0000},{11},{12:0.00},{13:0.00},{14:0.000}", Time.frameCount, passId125, frameIdx125, capIdx125, driveDt, BarKeep125, barLatch125 ? 1 : 0, fbN125, fbW125, hd6L125, hd6R125, lim6_125, finCurEL125, finCurER125, pullW125) + Dbg8()); }
        string Dbg8() { var ic = System.Globalization.CultureInfo.InvariantCulture; System.Func<Vector3, string> V = v => string.Format(ic, ",{0:0.00000},{1:0.00000},{2:0.00000}", v.x, v.y, v.z); bool hg = handleGrip && handleGrip.Seated; Vector3 pL = hg ? handleGrip.BarCentreL : Vector3.zero, pR = hg ? handleGrip.BarCentreR : Vector3.zero; float fR = -1f, fL = -1f; if (hg && d8Side != 0) { Vector3 kpN = d8Side > 0 ? pL : pR, axN = handleGrip.BarAxis(d8Side > 0), endN = d8Side > 0 ? kpN + axN * (2f * handHalf) : kpN - axN * (2f * handHalf); if (d8Side > 0) fR = Vector3.Distance(pR, endN); else fL = Vector3.Distance(pL, endN); } Quaternion q = rH ? rH.rotation : Quaternion.identity;
            return string.Format(ic, ",{0},{1:0.0000}", d8Side, d8Rf) + V(d8End) + V(d8Kp) + V(d8Ax) + V(d8Fp) + V(d8E) + V(d8TL) + V(d8TR) + V(rH ? rH.position : Vector3.zero) + V(pL) + V(pR) + string.Format(ic, ",{0:0.0000},{1:0.0000},{2:0.00000},{3:0.00000},{4:0.00000},{5:0.00000}", fR, fL, q.x, q.y, q.z, q.w) + V(lUL ? lUL.position : Vector3.zero) + V(rUL ? rUL.position : Vector3.zero) + Hl5Dbg() + "\n"; }   /* p1: L/R hip (upper-leg) world positions for the leading-hip (L, LeftFootForward) and own-hip pose gates */   /* after the clavicle follow: shoulder, arm target, hand per frame */
        [Tooltip("#125 REACH-HANDLE-ARM-v2: arms-only release target -> 0 (re-grab) when ballTau < this (s); 0.20 = f281 in r2_a3c2 (ball f286/287)")] public float regrabDoneTau = 0.00f, freeRelTauStart = 0.40f, regrabTime125 = 0.40f;
        float releaseWLeg; float rReachS; bool rReachInit; bool regrabbing; float regrabFrom, regrabT;
        public void Drive(float load, float carve, bool isFallen, float dt, Vector3 pylon, float turnReach,
            RiderAction action = RiderAction.None, float actionT = 0f, float depth = 0f,
            int buoy = 0, int reachToward = 0, float lateral01 = 0f, float inbound = 0f)
        {
            SkiViewGcTrace.Begin("SkiView.Rig.Setup");
            Build(); p4n7AdvDone = false; P4N8Restore125();
            if (!reachEnvInit125) { reachEnvInit125 = true; passId125 = ++passCtr125; string ev = System.Environment.GetEnvironmentVariable("SKIVIEW_REACHARM125"); if (ev == "0") reachHandleOn = false; else if (ev == "1") reachHandleOn = true; string ec = System.Environment.GetEnvironmentVariable("SKIVIEW_CLEARBODY125"); if (ec == "0") clearBodyOnly125 = false; else if (ec == "1") clearBodyOnly125 = true; Debug.Log("[REACH125] reachHandleOn=" + reachHandleOn + " clearBodyOnly125=" + clearBodyOnly125); }   /* v2-r3b: run-time switches by env (no code edit between new base and Run 3) */
            if (!built) { SkiViewGcTrace.End("SkiView.Rig.Setup"); return; }
            if (poses == null) poses = new SkierPoses();
            if (!ref211PullApplied) { poses.ApplyRef211Pull(); poses.wakeLean = Mathf.Max(poses.wakeLean, 34f); ref211PullApplied = true; }   // REF211 pull, and wake lean held at the top of the 30-35 deg footage band (scenes serialize 32)
            { float fs125 = Mathf.Clamp(dt * 60f, 0.25f, 4f); elbowLimDt125 = elbowMaxDegPerFrame125 * fs125; wristLimDt125 = wristMaxPerFrame125 * fs125; kneeShiftDt125 = kneeRateMaxShift * fs125; }   // P1a: per-frame limits authored at 60 fps -> per second (x dt*60)
            driveDt = dt; snapAll = resetSnap || !inbInit; resetSnap = false; holdAll = dt <= 0f && !snapAll;   /* #125 DT0-HOLD-v1: dt<=0 re-evaluations HOLD every smoother (k=0); snap only on init/ResetSmoothing */
            Motion6eRelRestore();   // 6e J3: the rig's release smoother integrates its OWN releaseW, never the 6e envelope (no-op with SKIVIEW_MOTION6E=0)
            if (!pfEnvInit211) { pfEnvInit211 = true; string e0 = System.Environment.GetEnvironmentVariable("SKIVIEW_POSEFIX211"), e1 = System.Environment.GetEnvironmentVariable("SKIVIEW_POSEFIX211_REL"), e2 = System.Environment.GetEnvironmentVariable("SKIVIEW_POSEFIX211_LEAN");
                if (e0 == "0") { poseFix211Release = false; poseFix211Lean = false; } if (e1 == "0") poseFix211Release = false; else if (e1 == "1") poseFix211Release = true; if (e2 == "0") poseFix211Lean = false; else if (e2 == "1") poseFix211Lean = true; }   // REF211-POSE-FIX switches
            if (!qf4EnvInit) { qf4EnvInit = true; string e4 = System.Environment.GetEnvironmentVariable("SKIVIEW_QAFIX210M4"); if (e4 == "0") qaFix210m4 = false; else if (e4 == "1") qaFix210m4 = true; }   // QAFIX-210m4 switch
            PoseFixClockStep211(dt);   // REF211-POSE-FIX: real-time ball clock (holds on dt<=0)
            if (forearmTwist) { forearmTwist.hold = holdAll; forearmTwist.stepDt = dt; }   // P1a
            // PM 4:23 f211-214 pop: poseBuoy flickers 1<->2 on pendingHalf around the ball crossing (lean 64/39/64/33 frame to frame); hold it 0.1 s
            if (dt > 0f) { if (buoy == buoyHeld) buoyNewT = 0f; else { buoyNewT += dt; if (buoyNewT >= 0.1f || buoyHeld < 0) { buoyHeld = buoy; heldReach = reachToward; buoyNewT = 0f; } } }
            if (buoyHeld >= 0) { buoy = buoyHeld; if (heldReach != 0) reachToward = heldReach; } buoy6dWa = buoy;   /* 6d2f-WA */   /* also on dt=0 re-evaluations */
            reachTowardBoat = reachToward;
            latS = lateral01;
            inbS = dt <= 0f ? (!snapAll ? inbS : inbound) : Mathf.Lerp(inbS, inbound, 1f - Mathf.Exp(-6f * dt));
            reachS = dt <= 0f ? (!snapAll ? reachS : turnReach) : Mathf.Lerp(reachS, turnReach, 1f - Mathf.Exp(-8f * dt)); turnReach = reachS;   // reach v2: at 41 off the reach cue can step 0 -> 1 when the swing pins at full width
            if (dt > 0f) inbInit = true;   /* PM 4:23 pop: dt=0 re-evaluations used RAW inbound/reach (pull<->glide flicker, lean 64/43/61/36) */
            var root0 = transform.parent != null ? transform.parent : transform;
            if (baseSet) transform.localPosition = baseLocal;   // PlantFeet used to leave its offset behind after a fall
            if (isFallen && action == RiderAction.None) action = RiderAction.Fall;
            var target = clipTarget; System.Array.Clear(target, 0, NCLIP);
            if (action == RiderAction.Fall)
            {
                EnsureFallSlot();
                var fc = ActiveFallClip();
                // Falling Forward Death ends face-down. After the entry, hold the relaxed idle so the root
                // can roll the skier onto the vest with the chest and face up.
                bool vestFloat = actionT >= 1.90f;
                bool inClip = !vestFloat && fc != null && actionT < fc.length - 0.05f;
                if (vestFloat) target[0] = 1f;
                else if (inClip) target[5] = 1f;
                else target[3] = 1f;
                if (vestFloat) snapAll = true;   // hold the relaxed idle immediately; a slow blend leaves the face-down fall clip
                if (inClip) dt = Mathf.Min(dt, 0.05f);   // quick blend into the fall
            }
            TrackEdge(root0, dt);
            // Ramp / flight / landing are posed by IK. A slalom lean clip under that IK folds the torso: the clip was
            // chosen from which side of the boat he is still on, and a cut flips the edge before the centreline.
            bool neutralPose = action != RiderAction.Fall && jumpOn;
            bool dropLeans = neutralPose;
            if (action != RiderAction.Fall && jumpPose == 2 && jumpOn)
                target[0] = 1f;
            else if (action != RiderAction.Fall)
            {
                target[0] = 1f - 0.3f * load; target[1] = 0.3f * load;
                if (pull != pullStanceClip) { pullStanceClip = pull; pullIsStance = pull != null && pull.name.Contains("SlalomStance"); }
                if (pullIsStance) { target[0] = 0.15f * (1f - load); target[1] = 1f - target[0]; }
                if (!dropLeans && leanL != null && leanR != null && root0 != null)
                {
                    // Lean clip follows the ski edge, and only once the eased lean has caught that edge.
                    // The previous side's full-body pose under the new edge is what folded the cut.
                    float edgeMag = Mathf.Clamp01(Mathf.Abs(edgeSigned) / 0.28f);
                    float clipSide = edgeSigned >= 0f ? 1f : -1f;
                    bool agree = leanSide * clipSide > 0.35f && edgeMag > 0.2f;
                    float lw = agree ? Mathf.Clamp01(load) * edgeMag * 0.35f : 0f;
                    target[clipSide > 0f ? 8 : 7] = lw; target[1] *= 1f - lw; target[0] *= 1f - lw;
                    dropLeans = !agree && Mathf.Abs(edgeSigned) > 0.09f;
                }
                if (action == RiderAction.DeepStart && start != null)
                {
                    float dd = Mathf.Clamp01(depth);
                    for (int i = 0; i < 4; i++) target[i] *= 1f - dd;
                    target[4] = dd;
                    // Rise with the stand-up, then hand back to the ski stance so the last frames are not a held mid-stride.
                    if (standUp != null && dd < 0.78f)
                    {
                        float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.78f, 0.28f, dd));
                        float planted = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.02f, dd));
                        float wStand = rise * (1f - planted);
                        for (int i = 0; i < NCLIP; i++) if (i != 6) target[i] *= 1f - wStand;
                        target[6] = wStand;
                    }
                }
            }
            if (forceClip >= 0) for (int i = 0; i < NCLIP; i++) target[i] = i == forceClip ? 1f : 0f;
            float k = snapAll ? 1f : (dt <= 0f ? 0f : 1f - Mathf.Exp(-8f * dt));
            float kLean = dropLeans && dt > 0f && !snapAll ? 1f - Mathf.Exp(-18f * dt) : k;
            if (start != null && mix.GetInput(4).IsValid()) mix.GetInput(4).SetTime(Mathf.Min(actionT * 0.8f, start.length - 0.02f));
            if (standUp != null && mix.GetInput(6).IsValid())
            {
                float u = Mathf.Clamp01(Mathf.InverseLerp(0.78f, 0.18f, Mathf.Clamp01(depth)));
                mix.GetInput(6).SetTime(u * Mathf.Max(0.02f, standUp.length - 0.02f));
            }
            { var fc = ActiveFallClip(); if (fc != null && mix.GetInput(5).IsValid()) mix.GetInput(5).SetTime(Mathf.Min(actionT, fc.length - 0.02f)); }   // FALLS-211 typed or Mixamo fall
            if (action == RiderAction.Fall && actionT >= 1.90f && mix.GetInput(0).IsValid()) mix.GetInput(0).SetTime(0.0);
            for (int i = 0; i < NCLIP; i++)
            {
                float kk = (i == 7 || i == 8) ? kLean : k;
                w[i] = Mathf.Lerp(w[i], target[i], kk);
                if (mix.GetInput(i).IsValid()) mix.SetInputWeight(i, w[i]);
            }
            graph.Evaluate(Mathf.Max(0f, dt));
            if (lUA) clipLUA = lUA.localRotation; if (rUA) clipRUA = rUA.localRotation; if (lLA) clipLLA = lLA.localRotation; if (rLA) clipRLA = rLA.localRotation;
            SkiViewGcTrace.End("SkiView.Rig.Setup");
            SkiViewGcTrace.Begin("SkiView.Rig.Pose");
            var root = transform.parent != null ? transform.parent : transform;   // skier root (on the water, +Z = ski direction)
            if (action == RiderAction.Fall || frontBoot == null || rearBoot == null) { if (clavicle) clavicle.ApplyFollow(noArms ??= NoArms); if (correctives) correctives.Apply(); if (forearmTwist) forearmTwist.Apply(); HandsFromBones(); MeasureClearance(root); SkiViewGcTrace.End("SkiView.Rig.Pose"); return; }
            dwsDepth = action == RiderAction.DeepStart ? Mathf.Clamp01(depth) : 0f;

            stanceW = Mathf.Lerp(stanceW, Mathf.Clamp01(load), k);
            float s = stanceDebug >= 0f ? stanceDebug : stanceW;
            Vector3 up = root.up, fwd = root.forward, right = root.right;
            Vector3 toBoat = pylon - root.position; toBoat -= Vector3.Dot(toBoat, up) * up;
            float yawToBoat = Vector3.SignedAngle(fwd, toBoat, up);
            yawToBoat = Mathf.Clamp(yawToBoat, -75f, 75f);

            bool J = jumpOn && jumpBootL != null && jumpBootR != null;
            bool slalom125 = !J && !trickOn125;   // r6b7 B2
            if (handBind125 && lH && rH) { lH.localPosition = handBindL125; rH.localPosition = handBindR125; }   // r6b7 B1: restore fixed bone lengths
            Transform fb = J ? jumpBootL : frontBoot, rb = J ? jumpBootR : rearBoot;
            // Deep sit and the first rise: leave the ski where the start seated it under the water.
            // PoseSki at 0.55 depth put the deck back on the surface while the skier was still coming up.
            SkiViewGcTrace.Begin("SkiView.Rig.Pose.Ski");
            if (!J && dwsDepth <= 0.22f) PoseSki(root, s, carve);
            SkiViewGcTrace.End("SkiView.Rig.Pose.Ski");
            SkiViewGcTrace.Begin("SkiView.Rig.Pose.Body");
            float sw = J ? 0f : Mathf.Clamp01(Mathf.InverseLerp(stretchFrom01, stretchFull01, rope01)) * Mathf.SmoothStep(0f, 1f, releaseWLeg) * s;
            Stretch01 = sw;
            float edge01n = Mathf.Clamp01(Mathf.Abs(edgeSigned) / 0.35f);
            var ph = (!J && buoy > 0) ? poses.EvaluateSlalom(latS, inbS, Mathf.Clamp01(carve), edge01n, reachTowardBoat, ballTau) : poses.EvaluateSlalom(Mathf.Lerp(0.15f, 0.45f, s), s, Mathf.Clamp01(carve), edge01n, 1);
            if (J) ph.free = 0f;
            if (!pullFloorEnv211) { pullFloorEnv211 = true; string e9 = System.Environment.GetEnvironmentVariable("SKIVIEW_PULLFLOOR211"); if (e9 == "0") pullFloor211 = false; else if (e9 == "1") pullFloor211 = true; Debug.Log("[SkiView] pullfloor211 " + (pullFloor211 ? "ON" : "OFF") + " (SKIVIEW_PULLFLOOR211), 210m6b"); }
            if (!pullHold6cEnv) { pullHold6cEnv = true; string e11 = System.Environment.GetEnvironmentVariable("SKIVIEW_PULLHOLD6C"); if (e11 == "0") pullHold6c = false; else if (e11 == "1") pullHold6c = true; string e17 = System.Environment.GetEnvironmentVariable("SKIVIEW_PULLFOLDGAIN6C"); if (!string.IsNullOrEmpty(e17) && float.TryParse(e17, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float g17)) pullFoldGain6c = Mathf.Clamp(g17, 0f, 12f); Debug.Log("[SkiView] pullhold6c " + (pullHold6c ? "ON (blend = floor weight, n05 hip loop gain " + pullFoldGain6c.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "/s)" : "OFF") + " (SKIVIEW_PULLHOLD6C), 210m6c"); }   // POSE-210m6c #3
            if (!frontKneeEnv211) { frontKneeEnv211 = true; string e21 = System.Environment.GetEnvironmentVariable("SKIVIEW_FRONTKNEE211"); if (e21 == "0") frontKnee211 = false; else if (e21 == "1") frontKnee211 = true; string e22 = System.Environment.GetEnvironmentVariable("SKIVIEW_FRONTKNEEGAIN211"); if (!string.IsNullOrEmpty(e22) && float.TryParse(e22, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float g22)) frontKneeGain211 = Mathf.Clamp(g22, 0f, 12f); Debug.Log("[SkiView] frontknee211 " + (frontKnee211 ? "ON (n05 front knee loop toward " + poses.pullKnee.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " deg, gain " + frontKneeGain211.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "/s, inside the pull floor)" : "OFF") + " (SKIVIEW_FRONTKNEE211), 211m0-knee"); }   // FRONTKNEE-211
            if (!pullHold6c) pullFloorA211 = (pullFloor211 && slalom125 && buoy > 0 && pfClkValid211 && pfPost211) ? poses.ApplyPullFloor211(ref ph, SkierPoses.PullFloorW211(pfT211)) : 0f;   // POSE-210m6b #3: n05 pull floor on the real-time ball clock
            else { float tF6c = (pfClkValid211 && pfPost211 && !float.IsNaN(pfT211)) ? pfT211 : (!float.IsNaN(ballTau) && ballTau < 0f ? -ballTau : float.NaN);
                pullFloorW6c = (pullFloor211 && slalom125 && buoy > 0) ? SkierPoses.PullFloorW211(tF6c) : 0f; pullFloorA211 = pullFloorW6c > 0f ? poses.ApplyPullFloor211(ref ph, pullFloorW6c, true) : 0f; }   // POSE-210m6c #3a
            phHip6c = ph.hip;
            if (!hero6eEnv) { hero6eEnv = true; string eh = System.Environment.GetEnvironmentVariable("SKIVIEW_HERO6E"); string es = SkiViewArgs.Get("style6e", System.Environment.GetEnvironmentVariable("SKIVIEW_STYLE6E")); style6e = string.IsNullOrEmpty(es) ? "default" : es.Trim();
                bool req6e = eh == "1", b6e = IsStyleB6e(style6e); hero6e = req6e && b6e;   // 6e-D2: style B only; SKIVIEW_HERO6E=1 on any other style stays OFF
                Debug.Log("[SkiView] hero6e " + (hero6e ? "ON style B (6e-D2b Charlie B2 HAND knots: +0.80 108/126, key +0.88 114/134, +1.00 124/149, +1.20 129/159, +1.30 knee 155, +1.45 145)" : "OFF (6d2b n05 targets 162/137)") + " style6e=" + style6e + (req6e && !b6e ? " (SKIVIEW_HERO6E=1 ignored: not style B)" : "") + " (SKIVIEW_HERO6E + SKIVIEW_STYLE6E / -style6e), 6e-D2"); }
            { float tH6e = (pfClkValid211 && pfPost211 && !float.IsNaN(pfT211)) ? pfT211 : (!float.IsNaN(ballTau) && ballTau < 0f ? -ballTau : float.NaN);   // 6e-D: same clock as the 6c pull floor
              if (hero6e && !J && !float.IsNaN(tH6e)) { HeroHip6e = Knots6e(HERO6E_T, HERO6E_HIPK, tH6e); HeroKnee6e = Knots6e(HERO6E_T, HERO6E_KNEEK, tH6e); }   /* 6e-D2b: Charlie B2 HAND knots (was smoothstep 108->129 / 126->159 + wake ease) */
              else { HeroHip6e = poses.pullHip; HeroKnee6e = poses.pullKnee; } }
            // PM 4:23 pop: reach ends in ~2 frames at the ball (pivot pelvis 1->0); limit only the EXIT of free/turn (entry untouched for B2 rows)
            if (dt > 0f) { freeX = Mathf.Max(ph.free, freeX - dt * 4f); turnX = Mathf.Max(ph.turn, turnX - dt * 4f); }
            if (!J) { ph.free = Mathf.Max(ph.free, freeX); ph.turn = Mathf.Max(ph.turn, turnX); } else { freeX = 0f; turnX = 0f; }
            // PM 5:07: limit only the lean FALL after the ball (64->41->31 in 2 frames); onset untouched. dt=0 re-evaluations hold.
            if (dt > 0f) leanX = buoy == 1 ? Mathf.Max(ph.lean, leanX - leanFallDegPerS * dt) : ph.lean;   /* B1 exit only: B2 reach->apex fall must stay fast (pre25z APEX line 59) */
            if (!J) ph.lean = Mathf.Max(ph.lean, leanX); else leanX = 0f;
            if (slalom125 && preGateGlide125) { ph.lean = 0f; ph.knee = Mathf.Lerp(ph.knee, 172f, 0.6f); ph.hip = Mathf.Lerp(ph.hip, 175f, 0.6f); } // r5 tall upright coast
            kneeS = Mathf.Lerp(kneeS, ph.knee, k);
            armS = Mathf.Lerp(armS, ph.arm, k);
            // Feet key off the boot attaches (rear boot yawed REAR_YAW = 3°). Ankle targets are in that boot's local space.
            Vector3 aF = AnkleTarget(fb), aR = AnkleTarget(rb);
            float legLen = (Vector3.Distance(lUL.position, lLL.position) + Vector3.Distance(lLL.position, lF.position));
            hipS = Mathf.Lerp(hipS, ph.hip, k);
            float relB1raw = (!J && buoy == 1) ? Mathf.SmoothStep(0f, 1f, releaseWLeg) : 0f;   // #125 v1g-fixA: legs keep the pre-v1g release timeline (re-grab easing is arms only)
            relB1S = dt <= 0f ? relB1S : (relB1raw > relB1S ? relB1raw : Mathf.MoveTowards(relB1S, relB1raw, dt / 0.25f));   /* PM 3:58: 0.25 s blend out of the B1 release (f211-213 jump) */
            float relB1 = relB1S; RelB1 = relB1;   /* run25 PM 3:25: B1 release f198-212, master has BOTH knees bent; close on the mean, not the locked leg */
            if (!J && dt > 0f) { float kn = Mathf.Lerp(Mathf.Max(KneeDeg, KneeLoopR), (KneeDeg + KneeLoopR) * 0.5f, relB1); K1cW = (frontKnee211 && K1cOn && !hero6e) ? pullFloorA211 * (1f - relB1) * Mathf.InverseLerp(K1C_REAR_HARD, K1C_REAR_SOFT, KneeRDeg) /* K1C-b: guard on the measured rear knee (KneeLoopR = max(pre-roll, rear) read >165 in 6d2e -> W 0, inert) */ : 0f; kn = Mathf.Lerp(kn, KneeDeg, K1cW);   /* 6e2-K1C */   /* run25 PM 1:31: at the B2 reach the knee left undriven was the FRONT one (96-99); close the loop on it in the turn */   /* Ray v3: close the loop on the STRAIGHTER leg so the rear knee can't lock at 175 */ kneeTrim = Mathf.Clamp(kneeTrim + (kneeS - kn) * kneeTrimGain * (1f + 4f * relB1) * dt, -50f - 25f * ph.turn, 40f)   /* run25 PM 1:31: at the B2 reach the driven (straighter, rear) knee sat at 175 with trim saturated at -50 */; hipTrim = Mathf.Clamp(hipTrim + (HipDeg - hipS) * hipTrimGain * dt * ((WakeAbsorbOn && WaHipOn && !hero6e) ? 1f - wakeAbsW : 1f) /* 6d2g WA4: held in the wake window */, -10f, 35f); }
            else if (J) { kneeTrim = Mathf.MoveTowards(kneeTrim, 0f, 60f * dt); hipTrim = Mathf.MoveTowards(hipTrim, 0f, 60f * dt); }
            KneeWant = kneeS; HipWant = hipS;
            float crouch = SkierPoses.CrouchForKnee(kneeS + kneeTrim);
            if (J && jumpCrouch >= 0f) crouch = jumpCrouch;
            crouch = W3Crouch(crouch, dt);   // Wave 3 trick crouch (returns crouch unchanged while w3 weight is 0)
            crouch = Mathf.Lerp(crouch, dwsCrouch, dwsDepth);
            Vector3 mid = (aF + aR) * 0.5f;
            // #125 Ray v3: legs read straight because sin(knee/2) is the hip->ankle distance, but the pelvis sits over the MID of a
            // ~0.6 m stance; each ankle is half a stance away along the ski, so the pelvis must drop to keep the commanded knee.
            if (!J) { float hs = (aF - aR).magnitude * 0.5f / Mathf.Max(0.3f, legLen); crouch = Mathf.Sqrt(Mathf.Max(0.09f, crouch * crouch - hs * hs)); }
            /* #125 KNEE-IK-v2 (run A 4:25: f216-222 pelvis flip = this kneeDrop bang-bang, +-0.05/frame on a 1-frame-late knee read). Now: knee read low-passed (alpha=1-exp(-k dt)), hysteresis on/off 160/150, same integrator, applied drop low-passed; holds at dt=0, snaps on ResetSmoothing/init */ if (!J) { float kmeas = Mathf.Max(KneeDeg, KneeRDeg); if (snapAll) { kdKneeF = kmeas; kdOn = kmeas > kdOnDeg; } else if (!holdAll && dt > 0f) { kdKneeF += (kmeas - kdKneeF) * (1f - Mathf.Exp(-kdKneeK * dt)); if (kdKneeF > kdOnDeg) kdOn = true; else if (kdKneeF < kdOffDeg) kdOn = false; kneeDrop = Mathf.Clamp(kneeDrop + (kdOn && (ph.turn > 0.05f || relB1 > 0.05f) ? 3f : -1.5f) * dt, 0f, 0.35f); } if (snapAll) kdApplied = kneeDrop; else if (!holdAll && dt > 0f) kdApplied += (kneeDrop - kdApplied) * (1f - Mathf.Exp(-kdApplyK * dt)); }   if (!J) crouch *= 1f - kdApplied * Mathf.Max(Mathf.Clamp01(ph.turn * 2f), relB1);   /* #125 DT0-HOLD-v1: applied on holds too */   /* run25: unlock only in the turns (W12 regressed in run24) */   // run24: integrating unlock, no leg stays at 175   // run23: unlock the rear knee (was 175 after the ball)
            // sideways stack on the ski. The root roll is the big lean; only a few degrees of extra hinge, so the pull stays one board.
            Vector3 rightH = new Vector3(right.x, 0f, right.z); rightH = rightH.sqrMagnitude > 1e-4f ? rightH.normalized : right;
            Vector3 fwdH = Vector3.Cross(rightH, Vector3.up);
            float sideS = leanSide;
            float fwdShare = (edge01n < 0.25f) ? 0f : leanFwdShare;
            Vector3 away = LatAway125(toBoat.sqrMagnitude > 1e-4f ? -toBoat.normalized : -right, fwdH, rightH, sideS, fwdShare);
            away -= Vector3.Dot(away, up) * up;
            float rootRoll = Vector3.Angle(up, Vector3.up);
            bool airborne = J && (jumpPose == 1 || jumpPose == 2);
            float extra = airborne ? 0f : Mathf.Clamp(ph.lean - rootRoll, 0f, poses.bodyExtraDeg);
            float lean = extra * Mathf.Deg2Rad;
            LeanTotalDeg = rootRoll + extra;
            Vector3 leanUp = (up * Mathf.Cos(lean) + away * Mathf.Sin(lean)).normalized;
            if (J && jumpPitchDeg != 0f) leanUp = Quaternion.AngleAxis(jumpPitchDeg, right) * leanUp;
            // run23 lean axis: the old lean rolled the body about the SKI axis with the ski edge, i.e. along the rope, straight at a boat
            // camera (2D lean read 9-32° vs 52-60 commanded). In the master the reach/apex lean is world-space, perpendicular to the rope,
            // back over the ski tail. Through reach + apex the commanded lean is now set in WORLD space (not stacked on the ski roll).
            TurnW = J ? 0f : ph.turn;
            // TURNFIX: after the ball (ballTau < 0) the world-lean weight may only fall (4/s, as turnX); the reach/hook gap of the
            // ballTau phases (SkierPoses.EvaluateSlalom) dipped ph.turn 1 -> 0.44 -> 0.82 -> 0 and the body swung out and back.
            bool postBall125 = !J && !float.IsNaN(ballTau) && ballTau < 0f;
            float wW125 = J ? 0f : ph.turn;
            if (postBall125) wW125 = dt > 0f ? Mathf.MoveTowards(worldW125, Mathf.Min(worldW125, ph.turn), 4f * dt) : Mathf.Min(worldW125, ph.turn);
            if (!worldLeanRopePerp125) worldW125 = wW125; else wW125 = ph.turn;
            // REF211-APEX: lift weight from time after the ball (ballTau < 0 after the ball; set from the interpolated presentation state in P1a),
            // rate-limited per second on the Drive dt, held through dt<=0 re-evaluations, snapped only on init/reset.
            if (!apexHold6cEnv) { apexHold6cEnv = true; string e10 = System.Environment.GetEnvironmentVariable("SKIVIEW_APEXHOLD6C"); if (e10 == "0") apexHold6c = false; else if (e10 == "1") apexHold6c = true; Debug.Log("[SkiView] apexhold6c " + (apexHold6c ? "ON hold 0.15 s rate 8/s" : "OFF hold 0.07 s rate 4/s") + " (SKIVIEW_APEXHOLD6C), 210m6c"); }   // POSE-210m6c #1
            if (!apexFull6cEnv) { apexFull6cEnv = true; string e13 = System.Environment.GetEnvironmentVariable("SKIVIEW_APEXFULL6C"); if (e13 == "0") apexFull6c = false; else if (e13 == "1") apexFull6c = true; Debug.Log("[SkiView] apexfull6c " + (apexFull6c ? "ON (world-lean weight max(turn, apexW) during the lift)" : "OFF") + " (SKIVIEW_APEXFULL6C), 210m6c"); }   // POSE-210m6c #1b
            if (!apexA2S6cEnv) { apexA2S6cEnv = true; string e15 = System.Environment.GetEnvironmentVariable("SKIVIEW_APEXA2S6C"); if (!string.IsNullOrEmpty(e15) && float.TryParse(e15, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float a15)) apexA2S6c = Mathf.Clamp(a15, 0f, 12f); Debug.Log("[SkiView] apexa2s6c +" + apexA2S6c.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " deg on the apex lift target (SKIVIEW_APEXA2S6C), 210m6c"); }   // POSE-210m6c #1c
            float apexA2S6cOn = apexFull6c ? apexA2S6c : 0f;
            float apexHoldS6c = apexHold6c ? REF211_APEX_HOLD_S : REF211_APEX_HOLD_OLD_S, apexRate6c = apexHold6c ? REF211_APEX_W_RATE_PER_S : REF211_APEX_W_RATE_OLD_PER_S;
            if (!apexClkEnv211) { apexClkEnv211 = true; string e8 = System.Environment.GetEnvironmentVariable("SKIVIEW_APEXCLOCK211"); if (e8 == "0") apexRealClock211 = false; else if (e8 == "1") apexRealClock211 = true; Debug.Log("[SkiView] apexclock211 " + (apexRealClock211 ? "REALTIME" : "BALLTAU") + " (SKIVIEW_APEXCLOCK211), 210m6b"); }
            float apexT211 = (apexRealClock211 && pfClkValid211 && !float.IsNaN(pfT211)) ? pfT211 : -ballTau;   // POSE-210m6b #2b: s after the ball, real time
            float apexWant211 = (J || !apexLeanRef211 || float.IsNaN(ballTau)) ? 0f
                : a2b3R12 ? (fullPassR12 ? FullPassApexWant(apexT211, buoy) : A2B3ApexWant(apexT211)) /* A2B3-R12 A2 window (flag OFF = next line, unchanged); FULLPASS-R12 even-buoy lift */
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - (Mathf.Abs(apexT211 - REF211_APEX_T_S) - apexHoldS6c) / REF211_APEX_RAMP_S));
            if (snapAll) apexW211 = apexWant211; else if (!holdAll && dt > 0f) apexW211 = Mathf.MoveTowards(apexW211, apexWant211, (a2b3R12 ? A2B3WRate : apexRate6c) * dt);
            apexLiftOn211 = false;
            if (!J && !worldLeanRopePerp125 && wW125 > 0.01f)
            {
                float sideT125 = leanSideT >= 0f ? 1f : -1f, tgt125 = bodyFollowsSki206 ? rootRoll + Mathf.Clamp(ph.lean - rootRoll, 0f, poses.bodyExtraDeg) : Mathf.Max(ph.lean, rootRoll);
                if (bodyFollowsSki206 && apexW211 > 0f) tgt125 = Mathf.Lerp(tgt125, Mathf.Clamp(Mathf.Max(tgt125, REF211_APEX_LEAN_TARGET_DEG + apexA2S6cOn), REF211_APEX_LEAN_MIN_DEG + apexA2S6cOn, REF211_APEX_LEAN_MAX_DEG + apexA2S6cOn), apexW211); if (bodyFollowsSki206 && apexW211 > 0f) apexLiftOn211 = true; if (a2b3R12 && bodyFollowsSki206 && apexW211 > 0f) tgt125 += A2B3LeanAdd(apexW211);   /* A2B3-R12 A2 extra lift */   // REF211-APEX: was capped at ski +2 (~44), now 64 at the apex   // POSE-206: body follows the ski edge (both sides); was max(pose lean, ski roll)
                worldLeanSgn125 = dt <= 0f ? (!snapAll ? worldLeanSgn125 : sideT125 * tgt125) : Mathf.MoveTowards(worldLeanSgn125, sideT125 * tgt125, (a2b3R12 ? A2B3LeanRate : 140f) * dt);
                worldLeanS = Mathf.Abs(worldLeanSgn125);
                float wl = worldLeanSgn125 * Mathf.Deg2Rad;
                Vector3 wUp = (Vector3.up * Mathf.Cos(wl) + rightH * Mathf.Sin(wl)).normalized;
                float wWl6c = (apexFull6c && apexLiftOn211) ? Mathf.Max(wW125, apexW211) : wW125;   // POSE-210m6c #1b
                leanUp = Vector3.Slerp(leanUp, wUp, Mathf.SmoothStep(0f, 1f, wWl6c));
                LeanTotalDeg = Mathf.Lerp(LeanTotalDeg, worldLeanS, wWl6c);
                perpSideInit = false;
            }
            else if (!J && worldLeanRopePerp125 && ph.turn > 0.01f && toBoat.sqrMagnitude > 1e-4f)
            {
                Vector3 rope = new Vector3(toBoat.x, 0f, toBoat.z).normalized;
                Vector3 perp = Vector3.Cross(Vector3.up, rope); float perpSgn = Vector3.Dot(perp, fwd) < 0f ? -1f : 1f;   // run24: sign flipped (run23 B1 leaned opposite to the master)
                // #125 SIM-JUMP-v2: the side flips in ONE frame when the ski heading crosses the rope line (f230 B1 / f304 B2: hip-shoulder axis 81-89 deg, shoulders 1.7 m);
                // ease the lean angle to upright and back over perpFlipTime instead. dt<=0 re-evaluations keep the eased value.
                perpSideS = !perpSideInit ? perpSgn : (dt <= 0f ? perpSideS : Mathf.MoveTowards(perpSideS, perpSgn, dt / Mathf.Max(1e-3f, perpFlipTime)));
                perpSideInit = true; perp *= perpSideS >= 0f ? 1f : -1f; float perpMag = Mathf.Abs(perpSideS);   // v2: side flips at once, the lean ANGLE eases through upright
                worldLeanS = dt <= 0f ? (!snapAll ? worldLeanS : ph.lean) : Mathf.MoveTowards(worldLeanS, ph.lean, 140f * dt);
                float wl = worldLeanS * Mathf.Deg2Rad * perpMag;
                Vector3 wUp = (Vector3.up * Mathf.Cos(wl) + perp * Mathf.Sin(wl)).normalized;
                leanUp = Vector3.Slerp(leanUp, wUp, Mathf.SmoothStep(0f, 1f, ph.turn));
                LeanTotalDeg = Mathf.Lerp(LeanTotalDeg, worldLeanS, ph.turn);
            }
            else { worldLeanS = LeanTotalDeg; perpSideInit = false; worldLeanSgn125 = (edgeSigned >= 0f ? 1f : -1f) * LeanTotalDeg; }
            if (!pfApexSkipEnv211) { pfApexSkipEnv211 = true; string e7 = System.Environment.GetEnvironmentVariable("SKIVIEW_PFLEAN_APEXSKIP211"); if (e7 == "0") pfLeanApexSkip211 = false; else if (e7 == "1") pfLeanApexSkip211 = true; Debug.Log("[SkiView] pflean_apexskip211 " + (pfLeanApexSkip211 ? "ON" : "OFF") + " (SKIVIEW_PFLEAN_APEXSKIP211), 210m6b"); }
            bool pfSkip211 = pfLeanApexSkip211 && apexLiftOn211; if (pfSkip211 && dt > 0f && !holdAll) pfApexSkipN211++;   // POSE-210m6b #2
            if (poseFix211Lean && !J) { leanUp = PoseFixLean211(leanUp, dt, pfSkip211); if (pfLeanWin211 > 0f) LeanTotalDeg = Mathf.Lerp(LeanTotalDeg, Vector3.Angle(leanUp, Vector3.up), pfLeanWin211); }   // REF211-POSE-FIX: eased post-apex roll-up (no snap)
            else { pfLeanInit211 = false; pfLeanWin211 = 0f; }
            // shoulders open toward the boat on the pull; on the reach they follow the buoy (odd toward, even away) and finish last
            float open = Mathf.Clamp(ph.shoulderToBoat, -1f, 1f);
            float yawWant = (open >= 0f ? yawToBoat : -yawToBoat) * Mathf.Abs(open);
            shoulderYaw = snapAll ? yawWant : dt <= 0f ? shoulderYaw : Mathf.MoveTowards(shoulderYaw, yawWant, poses.shoulderYawRate * dt);
            hips.rotation = Quaternion.FromToRotation(up, leanUp) * Quaternion.AngleAxis(shoulderYaw * 0.2f, up) * hips.rotation;
            phTurn6c = ph.turn; if (!J && Mathf.Abs(hipTrim) > 0.01f) hips.rotation = Quaternion.AngleAxis(hipTrim * (1f - ph.turn), right) * hips.rotation;
            if (pullHold6c && !J && !holdAll) { if (snapAll) pullFold6c = 0f; else if (dt > 0f) { if (pullFloorA211 > 0.01f) pullFold6c = Mathf.Clamp(pullFold6c + (HipDeg - HeroHip6e) * pullFoldGain6c * pullFloorA211 * dt, PULLFOLD6C_MIN, hero6e ? BFoldMax6e2 : PULLFOLD6C_MAX);   /* 6e2 B fold cap */   /* 6e-D: HeroHip6e (== poses.pullHip when OFF) */ else pullFold6c = Mathf.MoveTowards(pullFold6c, 0f, PULLFOLD6C_OUT_DPS * dt); } }
            if (pullHold6c && !J && Mathf.Abs(pullFold6c * pullFloorA211) > 0.01f) hips.rotation = Quaternion.AngleAxis(pullFold6c * pullFloorA211, right) * hips.rotation;   /* POSE-210m6c #3b: n05 hip loop inside the pull floor */   // pre24: no extra fold on top of the world lean (B2 read 85° flat)   // torso folds over the thighs
            if (a2b3R12 && !J && slalom125) A2B3PullPose(right, leanUp, away);   /* A2B3-R12 n05: unfold the hip + lean in the pull floor */
            if (fullPassR12 && a2b3R12 && !J && slalom125) FullPassHipsTilt(buoy, toBoat, rightH);   /* FULLPASS-R12: phase clock + lateral lean loop (hips tilt); OFF = skipped */
            if (frontKnee211 && !J && !holdAll) { if (snapAll) frontKneeFix211 = 0f; else if (dt > 0f) { if (pullFloorA211 > 0.01f) frontKneeFix211 = Mathf.Clamp(frontKneeFix211 + (((WakeAbsorbOn && !hero6e && WakeAbsorbW(WakeAbsT(WakeAbsTBall)) > 0f) ? Mathf.Min(HeroKnee6e, WakeFrontTarget(WakeAbsT(WakeAbsTBall))) : HeroKnee6e) - KneeDeg) * frontKneeGain211 * ((K1PreOn && WakeAbsorbOn && !hero6e && K1cW > 0.01f && WakeAbsT(WakeAbsTBall) < K1PRE_T1) ? K1PRE_GAINX : 1f) /* 6d2h K1PRE */ * pullFloorA211 * dt, FRONTKNEE211_MIN, FrontKneeMax6e2);   /* 6e2 K1 clamp */   /* 6e-D: HeroKnee6e (== poses.pullKnee when OFF) */ else frontKneeFix211 = Mathf.MoveTowards(frontKneeFix211, 0f, FRONTKNEE211_OUT_DPS * dt); } }   /* FRONTKNEE-211: the KNEE-IK (:834 kneeTrim on the straighter knee, :844 kneeDrop) overrode the SkierPoses pull knee target; close the loop on the FRONT knee (KneeDeg) like the hip loop above */
            // #125 side-on limiter: lean + hip fold must not stack past the real torso range (Ray v2.1 38-50 deg); excess is taken out of the hip pitch
            if (slalom125 && neck != null)
            {
                Vector3 tv = neck.position - hips.position; float tw = Vector3.Angle(tv, Vector3.up); TorsoWorldDeg = tw;
                float capT = a2b3R12 ? A2B3TorsoCap(apexW211) : maxTorsoWorldDeg;   /* A2B3-R12 A2: cap raised with the lift weight (OFF = maxTorsoWorldDeg) */
                if (tw > capT && tv.sqrMagnitude > 1e-6f) { Vector3 ax = Vector3.Cross(tv, Vector3.up).normalized; hips.rotation = Quaternion.AngleAxis(tw - capT, ax) * hips.rotation; hipTrim = Mathf.Max(-10f, hipTrim - (tw - capT) * 0.5f * dt * 10f); }
            }
            Vector3 hipJointMid = (lUL.position + rUL.position) * 0.5f;
            Vector3 legUp = Vector3.Slerp(leanUp, Vector3.Slerp(Vector3.up, leanUp, 0.8f), ph.turn);   // run25: in the turn the whole body inclines from the edge (legs ~60% of the lean, hips low); outside the turns as before run24   // run24: pelvis stays under the body (legs take ~1/3 of the lean, torso the rest) so the front knee bends in the reach
            if (frontKnee211 && !J && Mathf.Abs(frontKneeFix211 * pullFloorA211) > 0.01f) { float k0 = kneeS + kneeTrim; crouch *= SkierPoses.CrouchForKnee(k0 + frontKneeFix211 * pullFloorA211) / Mathf.Max(0.05f, SkierPoses.CrouchForKnee(k0)); }   // FRONTKNEE-211: pelvis height carries the front-knee correction
            // 6d2f-WA WAKE ABSORB (Scott/Karthik 16:51 "bend his knees more through the wake"; pose layer only, SkierSim/physics untouched).
            //  Curve = Ray WAKE-KNEE-ABSORB-6d2f.md (see the constants). Closed loop on the STRAIGHTER knee (max front/rear, front = rear target) that only
            //  LOWERS the pelvis (CrouchForKnee): both knees flex, the torso/spine rotation is untouched (no waist break, no added spine bend).
            //  Composes with K1Cb: inside the pull floor the front-knee loop (frontKneeFix211) follows min(pull knee, this curve), see the FRONTKNEE-211 line.
            //  Off: SKIVIEW_WAKEABSORB=0 (exact 6d2f). Not B (hero6e owns its wake knee).
            edgeBellW6n = 0f;   /* 6d2n EDGEHANDLE6N: bell weight, set below only inside the wake window */
            if (WakeAbsorbOn && slalom125 && !J && !holdAll && !hero6e) { float tw = WakeAbsT(WakeAbsTBall); float wWa = WakeAbsorbW(tw);
                Init6d2m(); edgeBellW6n = wWa > 0f ? EdgeBell211(tw, mo1TEdge) : 0f; bool mo1k = Mo1HipOn; edgeKneeW211 = (edgeKnee211 == 1 && wWa > 0f) ? EdgeBell211(tw, mo1TEdge) * edgeKneeWmax : 0f;   // 6d2m EDGEKNEE211
                wakeAbsW = snapAll || dt <= 0f ? wWa : Mathf.MoveTowards(wakeAbsW, wWa, dt / WAKEABS_EASE_S); if (wWa > 0f) wakeAbsTgt = WakeAbsTarget(tw);
                if (snapAll) wakeAbsFix = 0f; else if (dt > 0f) { if (wWa > 0.01f) { float kMx = WaRearOn ? KneeDeg : Mathf.Max(KneeDeg, KneeRDeg), kMn = Mathf.Min(KneeDeg, KneeRDeg), eWa = kMx - (WaRearOn ? WakeFrontTarget(tw) : wakeAbsTgt) /* 6d2h K1PRE: front target */; if (WaFloorOn && kMn < wakeAbsTgt - WAKEABS_FLOOR_DEG) eWa = Mathf.Min(eWa, kMn - (wakeAbsTgt - WAKEABS_FLOOR_DEG));   /* 6d2f-WA2 floor: the bent knee may not go more than WAKEABS_FLOOR_DEG under the key (6d2fc B2 +0.30 front 83 vs band 100-120) */
                    wakeAbsFix = Mathf.Clamp(wakeAbsFix + eWa * WAKEABS_GAIN * wWa * (1f - edgeKneeW211) * dt, WaFrontOn ? -WAKEFRONT_RAISE_MAX : 0f /* 6d2h WAKEFRONT: may raise the pelvis */, WAKEABS_FIX_MAX); } else wakeAbsFix = Mathf.MoveTowards(wakeAbsFix, 0f, WAKEABS_OUT_DPS * dt); }
                float waS15 = (fullPassR12 && a2b3R12) ? FullPassAbsScale : 1f;   /* FULLPASS-R12 dev15: wake-absorb cut in the wake window; OFF = 1 */
                if (Mathf.Abs(wakeAbsFix * wakeAbsW) > 0.01f) { float k0 = kneeS + kneeTrim + (frontKnee211 ? frontKneeFix211 * pullFloorA211 : 0f); crouch *= SkierPoses.CrouchForKnee(k0 - wakeAbsFix * wakeAbsW * waS15) / Mathf.Max(0.05f, SkierPoses.CrouchForKnee(k0)); }
                }
            else { wakeAbsW = 0f; wakeAbsFix = 0f; }
            Vector3 pelvisWant = mid + fwd * pelvisFwd + legUp * (legLen * crouch);
            // run25 PM 2:35 BOOT-PIVOT: at the reach the skier is one long lever tilting about the boot line (rear leg long, pelvis out along the lean, not a crouch)
            PivotW = (!J && buoy > 0) ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.8f, ph.free)) * ph.turn : 0f;
            if (PivotW > 0.01f) { pelvisWant = Vector3.Lerp(pelvisWant, mid + leanUp * (legLen * pivotLegFrac), PivotW); if (!holdAll) hipS = Mathf.Lerp(hipS, pivotHip, PivotW); }   /* #125 DT0-HOLD-v1 */
            // PM 3:58 B1 release, CAPPED: slide the pelvis along the ski toward the REAR ankle only while the legs differ (front knee too bent,
            // rear locked ~175). Integrates on the knee difference, so it stops when both reach the shared target the knee loop sets; no fixed weight.
            if (!J && dt > 0f) { float diff = Mathf.Abs(KneeDeg - KneeLoopR); b1Slide = relB1 > 0.01f ? Mathf.Clamp(b1Slide + (diff - 8f) * b1SlideGain * dt * 10f, 0f, b1SlideMax) : Mathf.MoveTowards(b1Slide, 0f, dt * 1.2f); }
            if (b1Slide > 0.001f) { Vector3 toR = (aR - aF).normalized; pelvisWant += toR * b1Slide * Mathf.Max(relB1, 0f); }
            // #125 KNEE-IK-v2 run C: pelvis offset from the stance mid low-passed in root space (alpha = 1-exp(-k dt)); rB f213-215 the pelvis rose 83 mm/frame (front 94->106)
            if (!J && pwSmoothOn) { Vector3 offL = root.InverseTransformVector(pelvisWant - mid); if (snapAll || !pwInit) { pwOffL = offL; pwInit = true; } else if (!holdAll && dt > 0f) pwOffL += (offL - pwOffL) * (1f - Mathf.Exp(-pwK * dt)); pelvisWant = mid + root.TransformVector(pwOffL); }
            else pwInit = false;
            if (fullPassR12 && a2b3R12 && !J && slalom125) pelvisWant = FullPassPelvis(pelvisWant, legUp, rightH, mid);   /* FULLPASS-R12: pelvis lean shift + front-knee band; OFF = skipped */
            hips.position += pelvisWant - hipJointMid;
            Vector3 twistAx = Vector3.Lerp(up, leanUp, 0.5f).normalized;
            Vector3 chestRight = Quaternion.AngleAxis(shoulderYaw, up) * right;
            if (spine != null) spine.rotation = Quaternion.AngleAxis(shoulderYaw * 0.4f, twistAx) * spine.rotation;
            if (chest != null && chest != spine) chest.rotation = Quaternion.AngleAxis(shoulderYaw * 0.4f, twistAx) * chest.rotation;
            if (fullPassR12 && a2b3R12 && !J && slalom125) FullPassChestYaw(toBoat, twistAx);   /* FULLPASS-R12: gate chest square to the boat; OFF = skipped */
            // #125 Bitch rev3 / Ray v2.1: shoulders tilt 24-29 deg DOWN on the handle (boat) side at the reach
            if (!J && buoy > 0 && chest != null)
            {
                float tw = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.8f, ph.free));
                Vector3 bS = toBoat.sqrMagnitude > 1e-4f ? toBoat.normalized : right; bS -= Vector3.Dot(bS, fwd) * fwd;
                if (tw > 0.01f && bS.sqrMagnitude > 1e-4f) { bS.Normalize(); chest.rotation = Quaternion.AngleAxis(reachShoulderTiltDeg * tw, Vector3.Cross(up, bS).normalized) * chest.rotation; }
            }
            bool wSp6h = WakeAbsorbOn && WaHipOn && WaSpineOn && slalom125 && !hero6e && wakeAbsW > 0.01f;   // 6d2h WAKESPINE
            if (!J && neck != null && spine != null && (ph.straight > 0.05f || wSp6h))
            {
                Vector3 cur = (neck.position - hips.position).normalized;
                Vector3 pAx6h = spine.position - hips.position; Vector3 aim6h = (wSp6h && pAx6h.sqrMagnitude > 1e-8f) ? Vector3.Slerp(leanUp, pAx6h.normalized, wakeAbsW) : leanUp;   /* 6d2h: folded-spine aim = the pelvis axis */
                if (cur.sqrMagnitude > 1e-6f) spine.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, aim6h), wSp6h ? Mathf.Lerp(ph.straight, 1f, wakeAbsW) * WaSpineW6i /* 6d2i WAKESPINETRIM: f84 back poke is pose-driven (WAKESPINE=0 split) */ : ph.straight * 0.85f * ((WakeAbsorbOn && WaHipOn && !hero6e) ? 1f - wakeAbsW : 1f) /* 6d2g WA4: no spine re-aim in the wake window (torso still; attitude set by the rigid hip flex) */) * spine.rotation;
            }
            // 6d2g WA4 wake hip flex: rigid pitch of pelvis + torso about the hip-joint midpoint toward Ray's hip keys (no spine-local change). Off: SKIVIEW_WAKEHIP=0.
            if (WakeAbsorbOn && WaHipOn && slalom125 && !J && !holdAll && !hero6e && lUL != null && rUL != null) { float twH = WakeAbsT(WakeAbsTBall), wH = WakeAbsorbW(twH); if (wH > 0f) wakeHipTgt = Mo1HipOn ? Mo1HipTarget(WaHipFfOn ? twH + WAKEHIP_LEAD_S : twH) : WakeHipTarget(WaHipFfOn ? twH + WAKEHIP_LEAD_S : twH) /* 6d2h WAKEHIPFF lead; 6d2l MO1HIP curve */;
                if (Mo1HipOn && !snapAll) { if (wH > 0.01f) { mo1WasIn = true; mo1HoldT = -1f; mo1HoldW = 0f; } else if (mo1WasIn) { mo1WasIn = false; mo1HoldT = 0f; } if (mo1HoldT >= 0f) { mo1HoldT += dt; mo1HoldW = mo1HoldS > 0f ? 1f - Mathf.SmoothStep(0f, 1f, mo1HoldT / mo1HoldS) : 0f; if (mo1HoldW <= 0f) { mo1HoldT = -1f; mo1HoldW = 0f; } else wakeHipTgt = mo1Out; } } else mo1HoldW = 0f;   /* 6d2l MO1HIP post-window hold */
                if (snapAll) wakeHipFix = 0f; else if (dt > 0f) { if (wH > 0.01f || mo1HoldW > 0f) wakeHipFix = Mathf.Clamp(wakeHipFix + (HipDeg - wakeHipTgt) * (Mo1HipOn ? mo1Gain : WaHipFfOn ? WAKEHIP_GAIN_FF : WAKEHIP_GAIN) * Mathf.Max(wH, mo1HoldW) * dt, 0f, WAKEHIP_FIX_MAX); else wakeHipFix = Mathf.MoveTowards(wakeHipFix, 0f, WAKEHIP_OUT_DPS * dt); }
                float aH = wakeHipFix * Mathf.Max(wakeAbsW, mo1HoldW); if (aH > 0.01f) { Vector3 Ph = (lUL.position + rUL.position) * 0.5f; Quaternion qh = Quaternion.AngleAxis(aH, right); hips.position = Ph + qh * (hips.position - Ph); hips.rotation = qh * hips.rotation; }
                if (Mo1HipOn && mo1Stack > 0f && lUA != null && rUA != null && lF != null && lT != null)   /* 6d2l MO1 STACK: as the hip opens into the edge change, bring the hip joints under the shoulders (pelvis forward along the ski); the legs re-solve after this, knees stay on the absorb loop */
                {
                    float wS = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(mo1TEdge - 0.12f, mo1TEdge - 0.02f, twH)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(mo1TEdge + 0.10f, mo1TEdge + 0.25f, twH))); if (float.IsNaN(twH) || wH <= 0.01f) wS = 0f;
                    Vector3 sk = lT.position - lF.position; sk.y = 0f;
                    if (wS > 0.001f && sk.sqrMagnitude > 1e-6f) { sk.Normalize(); float dS = Vector3.Dot((lUA.position + rUA.position) * 0.5f - (lUL.position + rUL.position) * 0.5f, sk); mo1StackM = dS < 0f ? Mathf.Min(-dS, MO1_STACK_MAX_M) * wS * mo1Stack : 0f; if (mo1StackM > 0.0005f) hips.position += sk * mo1StackM; } else mo1StackM = 0f;
                } else mo1StackM = 0f;
                Init6d2m(); edgeRollDeg211 = 0f;
                if (edgeKnee211 == 1 && edgeKneeW211 > 0.001f && lLL != null && rLL != null)   /* 6d2m EDGEKNEE211: raise the pelvis along ankle-mid -> hip-mid until the mean hip-ankle distance gives knee SKIVIEW_EDGEKNEE211_DEG (legs re-solve after this) */
                {
                    float th = Vector3.Distance(lUL.position, lLL.position), sh0 = Vector3.Distance(lLL.position, lF.position);
                    float dT = Mathf.Sqrt(Mathf.Max(0f, th * th + sh0 * sh0 - 2f * th * sh0 * Mathf.Cos(edgeKneeDeg * Mathf.Deg2Rad)));
                    float dA = Vector3.Distance(lUL.position, aF) + Vector3.Distance(rUL.position, aR), dB = Vector3.Distance(lUL.position, aR) + Vector3.Distance(rUL.position, aF), dC = Mathf.Min(dA, dB) * 0.5f;
                    Vector3 u = (lUL.position + rUL.position) * 0.5f - (aF + aR) * 0.5f;
                    if (dT > dC && u.sqrMagnitude > 1e-4f) { edgeKneeRaiseM211 = Mathf.Min(dT - dC, 0.25f) * edgeKneeW211; hips.position += u.normalized * edgeKneeRaiseM211; } else edgeKneeRaiseM211 = 0f;
                } else edgeKneeRaiseM211 = 0f;
                if (edgeRoll211 == 1 && wH > 0.01f && lUA != null && rUA != null)   /* 6d2m EDGEROLL211: visual roll tracks the sim lean at the edge change (no lag) */
                {
                    float wR = EdgeBell211(twH, mo1TEdge) * wH; Vector3 A = (aF + aR) * 0.5f, v = (lUA.position + rUA.position) * 0.5f - A;
                    if (wR > 0.001f && v.sqrMagnitude > 1e-4f) { float cur = Vector3.Angle(v, Vector3.up), ex = cur - Mathf.Max(0f, LeanTotalDeg); Vector3 ax = Vector3.Cross(v, Vector3.up);
                        if (ex > 0f && ax.sqrMagnitude > 1e-8f) { edgeRollDeg211 = Mathf.Min(ex * edgeRollGain, edgeRollMax) * wR; Quaternion qr = Quaternion.AngleAxis(edgeRollDeg211, ax.normalized); hips.position = A + qr * (hips.position - A); hips.rotation = qr * hips.rotation; } }
                }
            }
            else wakeHipFix = 0f;

            /* #125 KNEE-IK-v5: FRONT (left) knee rate limit, both directions, |dKnee| <= kneeFrontRate deg/s * dt. dt=0 -> band collapses to last angle (hold); snapAll (init/ResetSmoothing) -> no limit.
               Enforced by moving the pelvis along front hip->ankle (cap kneeRateMaxShift) BEFORE the rear roll, which pivots on the front hip and keeps this distance. */
            if (!J && kneeRateOn && kneeFrontRateOn && !snapAll && lUL != null && lLL != null && lF != null && KneeDeg < 179.5f)
            {
                float v5La = (lLL.position - lUL.position).magnitude, v5Lb = (lF.position - lLL.position).magnitude, v5St = kneeFrontRate * Mathf.Max(dt, 0f) * (1f + 4f * edgeKneeW211);   /* 6d2m EDGEKNEE211: rate band x5 inside the edge bell */
                float v5KLo = Mathf.Clamp(KneeDeg - v5St, 1f, 180f), v5KHi = Mathf.Clamp(KneeDeg + v5St, 1f, 180f);
                float v5DLo = Mathf.Sqrt(v5La * v5La + v5Lb * v5Lb - 2f * v5La * v5Lb * Mathf.Cos(v5KLo * Mathf.Deg2Rad)), v5DHi = Mathf.Sqrt(v5La * v5La + v5Lb * v5Lb - 2f * v5La * v5Lb * Mathf.Cos(v5KHi * Mathf.Deg2Rad));
                Vector3 v5ToF = aF - lUL.position; float v5DF = v5ToF.magnitude, v5Sh = 0f;
                if (v5DF > v5DHi + 0.0005f) v5Sh = Mathf.Min(v5DF - v5DHi, kneeShiftDt125); else if (v5DF < v5DLo - 0.0005f) v5Sh = -Mathf.Min(v5DLo - v5DF, kneeShiftDt125);
                if (v5Sh != 0f && v5DF > 1e-5f) hips.position += v5ToF / v5DF * v5Sh;
            }
            // #125 KNEE-IK-v1 (b, Karthik 3:07): roll the pelvis about the ski-forward axis through the FRONT hip joint so the REAR hip->ankle
            // distance gives at most kneeCap; front hip->ankle unchanged (pivot on it). Feet untouched (IK still solves to aF/aR). Torso orientation kept.
            if (!J && kneeIkOn && lUL != null && rUL != null && rLL != null && rF != null)
            {
                bool glide = PivotW < 0.02f && releaseWLeg < 0.5f, b1 = relB1 > 0.02f;   /* run C: rB rear locked 175 at f220-224 when the old glide gate (releaseWLeg/kneeDrop) dropped the roll after B1 */
                if (!holdAll) rollW = snapAll ? ((glide || b1) ? 1f : 0f) : Mathf.MoveTowards(rollW, (glide || b1) ? 1f : 0f, dt / Mathf.Max(0.15f, rollRampS));
                float kRateLim = (!snapAll && kneeRateOn && KneeRDeg < 179f) ? KneeRDeg + kneeExtRate * Mathf.Max(dt, 0f) * (1f + 4f * edgeKneeW211) : 999f;   /* #125 KNEE-IK-v3: rear extension <= kneeExtRate deg/s; dt=0 -> holds last; snap -> no limit */
                if (rollW > 0.001f || kRateLim < 179f)
                {
                    float la = (rLL.position - rUL.position).magnitude, lb = (rF.position - rLL.position).magnitude;
                    float cap = Mathf.Lerp(rollCapGlide, rollCapB1, Mathf.Clamp01(relB1 / 0.5f));
                    float dCap = Mathf.Sqrt(la * la + lb * lb - 2f * la * lb * Mathf.Cos(cap * Mathf.Deg2Rad));
                    Vector3 P = lUL.position, ax = fwd - Vector3.Dot(fwd, up) * up; if (ax.sqrMagnitude < 1e-6f) ax = fwd; ax.Normalize();
                    Vector3 r0 = rUL.position - P; float d0 = (rUL.position - aR).magnitude, dWant = d0 - Mathf.Max(0f, d0 - dCap) * rollW;
                    float dLimR = 999f; if (kRateLim < 179f) { float dLim = Mathf.Sqrt(la * la + lb * lb - 2f * la * lb * Mathf.Cos(kRateLim * Mathf.Deg2Rad)); dWant = Mathf.Min(dWant, dLim); dLimR = dLim; }   /* KNEE-IK-v3 */
                    float th = 0f;
                    for (int it = 0; it < 4; it++) { float fa = ((Quaternion.AngleAxis(th, ax) * r0 + P) - aR).magnitude - dWant, fb2 = ((Quaternion.AngleAxis(th + 0.1f, ax) * r0 + P) - aR).magnitude - dWant; float dd = (fb2 - fa) / 0.1f; if (Mathf.Abs(dd) < 1e-6f) break; th -= fa / dd; th = Mathf.Clamp(th, -rollMaxDeg, rollMaxDeg); }
                    if (Mathf.Abs(th) > 0.01f) { Quaternion q = Quaternion.AngleAxis(th, ax); hips.position = P + q * (hips.position - P); hips.rotation = q * hips.rotation; if (spine != null) spine.rotation = Quaternion.Inverse(q) * spine.rotation; }
                    if (kRateLim < 179f) { Vector3 toA = aR - rUL.position; float res = toA.magnitude - dLimR;   /* KNEE-IK-v4: shift only the RATE-limit residual, not the glide cap (ik4 r2 front W12 60 fps 114) */ if (res > 0.002f) hips.position += toA.normalized * Mathf.Min(res, kneeShiftDt125); }   /* KNEE-IK-v3 r2: residual past the 18 deg roll clamp (r1 f220 rear 149->175 unreachable) taken as a pelvis shift toward the rear ankle, max 6 cm */
                    PelvisRollDeg = th; rollPreR = Mathf.Acos(Mathf.Clamp((la * la + lb * lb - d0 * d0) / (2f * la * lb), -1f, 1f)) * Mathf.Rad2Deg;   /* run2: knee loops see the PRE-roll rear angle (run1 kneeTrim fed back +20 and straightened the front) */
                }
                else { PelvisRollDeg = 0f; rollPreR = -1f; }
            }
            // 6d2g WA3 wake rear knee: pelvis TRANSLATION toward the rear ankle so the rear knee reaches the same key as the front (Ray: front = rear). Off: SKIVIEW_WAKEREAR=0.
            if (WakeAbsorbOn && WaRearOn && slalom125 && !J && !holdAll && !hero6e && wakeAbsW > 0.01f && rUL != null && rLL != null && rF != null)
            { float la3 = (rLL.position - rUL.position).magnitude, lb3 = (rF.position - rLL.position).magnitude, dT3 = Mathf.Sqrt(la3 * la3 + lb3 * lb3 - 2f * la3 * lb3 * Mathf.Cos(Mathf.Lerp(wakeAbsTgt, Mathf.Max(wakeAbsTgt, edgeKneeDeg), edgeKneeW211) * Mathf.Deg2Rad));   /* 6d2m EDGEKNEE211: rear key opens with the edge knee */
                Vector3 toA3 = aR - rUL.position; float dA3 = toA3.magnitude, ex3 = (dA3 - dT3) * wakeAbsW; wakeRearShift = 0f;
                if (WaDefCutOn) { float def6i = WakeFrontTarget(WakeAbsT(WakeAbsTBall)) - KneeDeg; wakeDefCut = dt > 0f ? Mathf.MoveTowards(wakeDefCut, Mathf.Clamp01(def6i / WAKEDEF_FULL_DEG), WAKEDEF_RATE * dt) : wakeDefCut; ex3 *= 1f - wakeDefCut; }   /* 6d2i WAKEDEFICIT (Karthik 18:56): cut the WA3 rear shift by the front-knee deficit so front meets rear; no clamp changed */
                if (ex3 > 0.0005f && dA3 > 1e-5f) { wakeRearShift = Mathf.Min(ex3, kneeShiftDt125); hips.position += toA3 / dA3 * wakeRearShift; } }
            else { wakeRearShift = 0f; wakeDefCut = 0f; }
            PullCalmBegin(dt, ph.turn); PullCalmPelvis(root, fwd, dt, slalom125 && !J && W3Weight <= 0f && action == RiderAction.None, ph.turn);   /* PULLCALM-w2dev3: pull-phase pelvis/spine stabiliser before the leg IK (SKIVIEW_PULLCALM=0 = off) */
            Vector3 highSide = (Vector3.up - up) * 0.5f;
            if (W3Weight > 0f) { highSide *= w3Trick.worldUpBlend; aR = W3ToeFoot(aR, toBoat.sqrMagnitude > 1e-4f ? toBoat.normalized : fwd, legLen); }   // Wave 3 flip world-up fade, toe-hold free leg
            if (J)
            {
                Vector3 lift = jumpPose == 3 ? up * 0.12f : Vector3.zero;
                TwoBone(lUL, lLL, lF, aF, (lUL.position + aF) * 0.5f + BootFwd(fb, up, fwd) * 0.45f - right * 0.05f + highSide + lift);
                TwoBone(rUL, rLL, rF, aR, (rUL.position + aR) * 0.5f + BootFwd(rb, up, fwd) * 0.45f + right * 0.05f + highSide + lift);
            }
            else
            {
                if (fullPassR12 && a2b3R12 && slalom125) FullPassReachClamp(aF, aR);   /* FULLPASS-R12 dev16: hard leg-reach clamp (feet stay in the bindings); OFF = skipped */
                TwoBone(lUL, lLL, lF, aF, (lUL.position + aF) * 0.5f + BootFwd(fb, up, fwd) * 0.5f + highSide);
                TwoBone(rUL, rLL, rF, aR, (rUL.position + aR) * 0.5f + BootFwd(rb, up, fwd) * 0.5f + highSide);
            }
            // #125 Christopher: feet must END in the bindings. If a leg can't reach (lean/hip fold), pull the pelvis toward the
            // boots and re-solve, so the error goes into the torso position, never into a floating foot.
            for (int it = 0; it < 3; it++)
            {
                Vector3 eF = aF - lF.position, eR = aR - rF.position;
                if (Mathf.Max(eF.magnitude, eR.magnitude) < 0.008f) break;
                hips.position += (eF.magnitude > eR.magnitude ? eF : eR) * 1.0f;
                TwoBone(lUL, lLL, lF, aF, (lUL.position + aF) * 0.5f + BootFwd(fb, up, fwd) * 0.5f + highSide);
                TwoBone(rUL, rLL, rF, aR, (rUL.position + aR) * 0.5f + BootFwd(rb, up, fwd) * 0.5f + highSide);
            }
            FootErrF = (aF - lF.position).magnitude; FootErrR = (aR - rF.position).magnitude;
            AimFoot(lF, lT, fb); AimFoot(rF, rT, rb);

            Vector3 sh = (lUA.position + rUA.position) * 0.5f;
            Vector3 dirP = pylon - sh; dirP -= Vector3.Dot(dirP, up) * up;
            if (dirP.sqrMagnitude < 1e-6f) dirP = fwd; else dirP.Normalize();
            float armFrac = armS;
            if (J)
            {
                if (jumpPose == 2) armFrac = poses.flightArm;
                else if (jumpPose == 1) armFrac = poses.takeoffArm;
                else if (jumpPose == 3) armFrac = poses.landArm;
                else armFrac = poses.approachArm;
            }
            float drop = J ? poses.jumpHandleDrop : ph.handleDrop;
            float fwdD = J ? poses.jumpHandleFwd : poses.handleFwd;
            Vector3 hipC = (lUL.position + rUL.position) * 0.5f;
            Vector3 waist = hipC + dirP * fwdD - up * drop;
            float armLen = Vector3.Distance(lUA.position, lLA.position) + Vector3.Distance(lLA.position, lH.position);
            Vector3 aim = waist - sh; if (aim.sqrMagnitude < 1e-6f) aim = dirP;
            float reachFrac = Mathf.Clamp(aim.magnitude / Mathf.Max(0.05f, armLen), 0.78f, armFrac);
            Vector3 handleC = sh + aim.normalized * (armLen * reachFrac);
            // #125 Ray v2.1: at the ball the handle is on ONE straight arm toward the boat at about shoulder height
            float reachW = (!J && buoy > 0) ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.8f, ph.free)) : 0f;
            Vector3 bar = Vector3.Cross(up, dirP); if (bar.sqrMagnitude < 1e-6f) bar = right; else bar.Normalize();
            Vector3 tL = handleC - bar * handHalf, tR = handleC + bar * handHalf;
            Vector3 fH125 = new Vector3(fwd.x, 0f, fwd.z); if (fH125.sqrMagnitude > 1e-6f) fH125.Normalize(); else fH125 = Vector3.forward;
            Vector3 rightH125 = new Vector3(right.x, 0f, right.z); if (rightH125.sqrMagnitude > 1e-6f) rightH125.Normalize(); else rightH125 = Vector3.Cross(Vector3.up, fH125).normalized;
            Vector3 bh125 = toBoat; bh125.y = 0f; bh125 = bh125.sqrMagnitude > 1e-6f ? bh125.normalized : fH125;
            // Skier-relative boat side: works identically on northbound AND southbound passes on all 10 lakes!
            // boatDotR125 < 0 => boat is to skier's LEFT (L is inside/boat hand -> keep L, release R -> side = +1)
            // boatDotR125 > 0 => boat is to skier's RIGHT (R is inside/boat hand -> keep R, release L -> side = -1)
            float boatDotR125 = Vector3.Dot(bh125, rightH125);
            float sideFromBoat125 = Mathf.Abs(boatDotR125) > 0.06f ? (boatDotR125 < 0f ? 1f : -1f) : (buoy > 0 ? (buoy % 2 == 1 ? 1f : -1f) : (leanSide >= 0f ? -1f : 1f));
            { Vector3 bh = bh125; bool rh125 = reachHandleOn && !J && buoy > 0; float kLen = rh125 ? reachHandleLen : 0.97f; float hsNow = sideFromBoat125;
                // Charlie Ross / Chris Parrish horizontal boat reach: aim straight from the kept shoulder down the horizontal rope line toward the boat pylon, never above shoulder height!
                Vector3 pa = pylon - lUA.position, pb = pylon - rUA.position;
                Vector3 paH = new Vector3(pa.x, Mathf.Clamp(pa.y * 0.25f, -0.18f, 0.0f), pa.z); if (paH.sqrMagnitude < 1e-4f) paH = bh;
                Vector3 pbH = new Vector3(pb.x, Mathf.Clamp(pb.y * 0.25f, -0.18f, 0.0f), pb.z); if (pbH.sqrMagnitude < 1e-4f) pbH = bh;
                Vector3 kL = lUA.position + paH.normalized * (armLen * kLen);
                Vector3 kR = rUA.position + pbH.normalized * (armLen * kLen);
                kL.y = Mathf.Clamp(kL.y, Mathf.Max(handMinY125, 0.26f), Mathf.Min(lUA.position.y + 0.00f, 0.96f));
                kR.y = Mathf.Clamp(kR.y, Mathf.Max(handMinY125, 0.26f), Mathf.Min(rUA.position.y + 0.00f, 0.96f));
                float reachWL = !rh125 ? reachW : hsNow < 0f ? 0f : Mathf.Max(reachW, Mathf.Clamp01(ReleaseR * 4f));
                if (rh125 && hsNow > 0f) { float wW = Mathf.Max(reachWL, (ReleaseR > seatRel125 || (!float.IsNaN(ballTau) && ballTau <= 0f && ballTau > -1.5f && !barLatch125)) ? rhHoldL125 : 0f); rhHoldL125 = snapAll ? wW : (holdAll || dt <= 0f) ? rhHoldL125 : Mathf.MoveTowards(rhHoldL125, wW, dt / Mathf.Max(0.01f, wW > rhHoldL125 ? reachRampS125 : holdOutDownS125)); reachWL = Mathf.SmoothStep(0f, 1f, rhHoldL125); }
                else if (!holdAll && dt > 0f) rhHoldL125 = 0f;
                rhWL125 = rh125 && hsNow > 0f ? reachWL : 0f; rhWR125 = 0f;
                bool pfK211 = poseFix211Release && rh125 && pfClkValid211; pfKw211 = pfK211 ? PoseFixKw211(pfT211) : 0f; if (pfK211 && pfT211 < 0f) pfKw211 = Mathf.Max(pfKw211, Mathf.SmoothStep(0f, 1f, releaseW * 2f));   // REF211-POSE-FIX: kept-arm straight weight on the real-time clock
                if (pfK211 && hsNow > 0f) { reachWL = pfKw211; rhWL125 = pfKw211; }
                lPreHeld = lEaseOn && !J && lRelW <= 0f && (float.IsNaN(ballTau) || ballTau > 0f);
                tL = (lEaseOn && !J && !lPreHeld) ? SwingLerp125(lUA.position, tL, kL, reachWL) : Vector3.Lerp(tL, kL, reachWL);
                float rw = reachW; float wsNow = sideFromBoat125;
                if (!J && buoy > 0 && wsNow < 0f && !float.IsNaN(ballTau) && ballTau > 0f) { float rts125 = rReachTauStart + ((reachHandleOn && buoy > 0) ? 0.45f : 0f); rw = (rReachOwn ? 1f : reachW) * Mathf.SmoothStep(0f, 1f, (rts125 - ballTau) / Mathf.Max(0.01f, rts125 - rReachTauEnd)); }
                if (rh125 && wsNow < 0f && !float.IsNaN(ballTau) && ballTau <= 0f) rw = Mathf.Max(rw, lRelW > seatRel125 ? 1f : Mathf.Clamp01(lRelW * 4f));
                rReachS = (dt <= 0f || !rReachInit || wsNow > 0f || ((rh125 ? 1f : rReachHoldAfter) == 0f && !float.IsNaN(ballTau) && ballTau <= 0f)) ? ((rReachInit && dt <= 0f) ? rReachS : rw) : Mathf.MoveTowards(rReachS, rw, dt / Mathf.Max(0.01f, rw > rReachS ? rReachRampS * ((reachHandleOn && !J && buoy > 0) ? 1.6f : 1f) : rReachDownS)); rReachInit = true;
                float rwS = 1f - Mathf.Pow(1f - Mathf.Clamp01(rReachS), rReachShape);
                if (pfK211) { rReachS = wsNow < 0f ? pfKw211 : 0f; rwS = rReachS; }   // REF211-POSE-FIX: R kept (B2/4/6) = same clock as L; R free (B1/3/5) never reaches on its own, it rides the bar below
                tR = SwingLerp125(rUA.position, tR, kR, rwS);
                if (pfK211 && hsNow > 0f) tR = Vector3.Lerp(tR, tL + bar * (2f * handHalf), pfKw211);   // mirror of the even-ball line below: both hands stay on the bar while it goes out
                if (rh125 && hsNow < 0f && rwS > 0f) tL = Vector3.Lerp(tL, tR - bar * (2f * handHalf), rwS); if (rh125 && hsNow < 0f) rhWR125 = rwS; }
            wakeW125 = (reachHandleOn && !J && buoy > 0 && !float.IsNaN(ballTau) && ballTau < 0f && barLatch125) ? (snapAll ? 1f : (holdAll || dt <= 0f) ? wakeW125 : Mathf.MoveTowards(wakeW125, 1f, dt / ((poseFix211Release && pfClkValid211) ? PF211_WAKE_RAMP_S : 0.06f))) : 0f;   /* p1: wake pull starts at the latch (B2 latch tau -0.32 never reached -0.40 in the capture) */
            wakeWL125 = (wakeW125 > 0f && fSideP4 < 0) ? (snapAll ? 1f : (holdAll || dt <= 0f) ? wakeWL125 : Mathf.MoveTowards(wakeWL125, 1f, dt / 0.25f)) : wakeW125;   /* p4f 2 (Karthik): B2/4/6 free L only; R keeps wakeW125; odd balls = wakeW125 (p4d) */
            if (reachHandleOn && !J && buoy > 0 && !float.IsNaN(ballTau) && (ballTau < -0.40f || wakeW125 > 0f) && ballTau > -1.5f) { bool eL4f = fSideP4 < 0 && barLatch125; float wwL4f = !eL4f ? 0f : Mathf.Min(Mathf.Max(wakeWL125, Mathf.SmoothStep(0f, 1f, (-0.40f - ballTau) / 0.18f)), Mathf.SmoothStep(0f, 1f, (ballTau + 1.5f) / 0.15f)) * (wakeWL125 > 0f ? 1f : (1f - Mathf.Clamp01(Mathf.Max(rhWL125, rhWR125) * 20f))) * (1f - Mathf.Clamp01(releaseW * 20f)); float ww = Mathf.Min(Mathf.Max(wakeW125, Mathf.SmoothStep(0f, 1f, (-0.40f - ballTau) / 0.18f)), Mathf.SmoothStep(0f, 1f, (ballTau + 1.5f) / 0.15f)) * (wakeW125 > 0f ? 1f : (1f - Mathf.Clamp01(Mathf.Max(rhWL125, rhWR125) * 20f)))   /* p4 H: after the latch the wake pull is not held back by the push-out weight */ * (1f - Mathf.Clamp01(releaseW * 20f)); if (ww > 0f) {   /* p2: after the latch the wake pull blends in during the hold-arm release (was: wait for rhW<0.05) */ Vector3 tu = sh - hipC; tu = tu.sqrMagnitude > 1e-6f ? tu.normalized : up; Vector3 bH = toBoat; bH.y = 0f; bH = bH.sqrMagnitude > 1e-6f ? bH.normalized : fwd; Vector3 lead125 = LeftFootForward ? lUL.position : rUL.position; Vector3 wc = lead125 + up * 0.08f + bH * 0.03f;
                { bool fRp4 = fSideP4 > 0; bestL4f = Vector3.zero;   /* free side of the latch (R free = L holds) */ float aL4 = Vector3.Distance(lUA.position, lLA.position), bL4 = Vector3.Distance(lLA.position, lH.position), aR4 = Vector3.Distance(rUA.position, rLA.position), bR4 = Vector3.Distance(rLA.position, rH.position);
                  float tgL = WakeDI(aL4, bL4, fRp4 ? 80f : 90f), tgR = WakeDI(aR4, bR4, fRp4 ? 90f : 80f), loL = WakeDI(aL4, bL4, fRp4 ? 62f : 66f), loR = WakeDI(aR4, bR4, 62f); float wLoP4 = fRp4 ? 1f : 12f;   /* p4d (Karthik 2): R-hold balls, re-grabbed L elbow <=120 is a hard floor on the L shoulder-to-handle distance (flex 114, weight 12) */   /* hold flex ~100 (interior 80), re-grabbed flex ~90; never past flex 118 */
                  Vector3 dir0 = rUA.position - lead125, dir1 = (lUA.position + rUA.position) * 0.5f - lead125, dir2 = lUA.position - lead125; Vector3 best = wc; float bc = float.MaxValue;
                  for (int di = 0; di < 3; di++) { Vector3 ddir = di == 0 ? dir0 : di == 1 ? dir1 : dir2; Vector3 dn = ddir.sqrMagnitude > 1e-6f ? ddir.normalized : up; float capP4 = fRp4 ? 0.12f : 0.22f; for (int si = 0; si <= 24; si++) { Vector3 c = wc + dn * (0.01f * si), o = c - lead125; if (o.magnitude > capP4) o = o.normalized * capP4; c = lead125 + o;   /* p4c (Karthik 1): R-hold balls B2/4/6 handle <=0.25 of the lead L hip (cap 0.22), B1/3/5 <=0.15 (cap 0.12) */
                      float dl = Vector3.Distance(lUA.position, c - bar * handHalf), dr = Vector3.Distance(rUA.position, c + bar * handHalf), cost = Mathf.Max(0f, dl - tgL) + wLoP4 * Mathf.Max(0f, loL - dl) + Mathf.Max(0f, dr - tgR) + Mathf.Max(0f, loR - dr) + 0.001f * si; if (cost < bc) { bc = cost; best = c; } } }
                  if (eL4f && handleGrip) { float bcL = float.MaxValue; bestL4f = best; for (int di = 0; di < 3; di++) { Vector3 ddir = di == 0 ? dir0 : di == 1 ? dir1 : dir2; Vector3 dn = ddir.sqrMagnitude > 1e-6f ? ddir.normalized : up; for (int si = 0; si <= 24; si++) { Vector3 c = wc + dn * (0.01f * si), o = c - lead125; if (o.magnitude > 0.22f) o = o.normalized * 0.22f; c = lead125 + o; Vector3 g = c - bar * handHalf; handleGrip.leftFootForward = LeftFootForward; g -= handleGrip.SeatOffset(true, bar, lUA.position, g); float dlS = Vector3.Distance(lUA.position, g), cs = Mathf.Max(0f, dlS - tgL) + wLoP4 * Mathf.Max(0f, loL - dlS) + 0.001f * si; if (cs < bcL) { bcL = cs; bestL4f = c; } } } }   /* p4f 1 (Karthik): B2/4/6 free L ONLY - separate L spot scored on the SEATED wrist point; the shared spot 'best' (R hold) is p4d unchanged */
                  if (!eL4f) { off4gInit = false; lt4k3 = 0; } else if (dt > 0f) lt4k3++;   /* p4k3: frames since latch (even) */
                  if (eL4f && handleGrip) {   /* p4g (Karthik A): B2/4/6 wake - SHARED spot = runtime optimum on the SEATED wrists (live body state), lead hip <=0.30, aim R~100 / L~100, hard R 90-120 / L 80-120; smoothed hip-relative <=0.02 m/frame */
                    handleGrip.leftFootForward = LeftFootForward;
                    Vector3 sLp = lUA.position + shDL4h, sRp = rUA.position + shDR4h;   /* p4h 2: predict with the shoulder AFTER the clavicle follow (last frame's follow delta) */
                    wkBar = bar; wkSLp = sLp; wkSRp = sRp; wkLead = lead125; wkAL = aL4; wkBL = bL4; wkAR = aR4; wkBR = bR4;
                    ct4Max = 0f; hd4MinNZ = float.MaxValue; ct4On = true; fc4N = 0; fc4F = 0;
                    Vector3 bo = Vector3.zero; float bs = float.MaxValue; const float rad4g = 0.40f;   /* p4h 3: hip is a cost now, not the search radius */
                    for (int ix = -5; ix <= 5; ix++) for (int iy = -5; iy <= 5; iy++) for (int iz = -5; iz <= 5; iz++) { Vector3 o = new Vector3(ix, iy, iz) * 0.08f; if (o.magnitude > rad4g) continue; float v = WakeSc4g(lead125 + o); if (v < bs) { bs = v; bo = o; } }
                    Vector3 b0 = bo; for (int ix = -3; ix <= 3; ix++) for (int iy = -3; iy <= 3; iy++) for (int iz = -3; iz <= 3; iz++) { Vector3 o = b0 + new Vector3(ix, iy, iz) * 0.02f; if (o.magnitude > rad4g) continue; float v = WakeSc4g(lead125 + o); if (v < bs) { bs = v; bo = o; } }
                    b0 = bo; for (int ix = -3; ix <= 3; ix++) for (int iy = -3; iy <= 3; iy++) for (int iz = -3; iz <= 3; iz++) { Vector3 o = b0 + new Vector3(ix, iy, iz) * 0.005f; if (o.magnitude > rad4g) continue; float v = WakeSc4g(lead125 + o); if (v < bs) { bs = v; bo = o; } }   /* p4h: global optimum = seed (and logged) */
                    Vector3 oT = (sLp + sRp) * 0.5f, xT = sRp - sLp; xT = xT.sqrMagnitude > 1e-6f ? xT.normalized : chestRight4i(bar); Vector3 yT = Vector3.ProjectOnPlane(oT - hipC, xT); yT = yT.sqrMagnitude > 1e-6f ? yT.normalized : up; Vector3 zT = Vector3.Cross(xT, yT);   /* p4i A2: torso frame - origin = predicted shoulder midpoint, X = L->R shoulder, Y = hip-centre->shoulder-mid (orthogonalised), Z = X x Y */
                    wkOT = oT; wkXT = xT; wkYT = yT; wkZT = zT;
                    if (!off4gInit) { off4g = WakeTQ(lead125 + bo); off4gInit = true; } else if (dt > 0f && !holdAll) { Vector3 p0 = off4g, pb = p0; float pv = WakeSc4g(WakeTW(p0)); for (int ix = -4; ix <= 4; ix++) for (int iy = -4; iy <= 4; iy++) for (int iz = -4; iz <= 4; iz++) { Vector3 dd = new Vector3(ix, iy, iz) * 0.005f; if (dd.magnitude > 0.02f) continue; Vector3 o = p0 + dd; if ((WakeTW(o) - lead125).magnitude > rad4g) continue; float v = WakeSc4g(WakeTW(o)) + 20000f * dd.sqrMagnitude; if (v < pv) { pv = v; pb = o; } } off4g = pb; }   /* p4i A2: HARD 0.02 m/frame step measured in the torso frame */   /* p4h 1: HARD 0.02 m/frame step - search inside the reachable neighbourhood + continuity cost; seeded at the global optimum */

                    WakeSc4g(WakeTW(off4g));   /* p4k2 LOG: components of the chosen spot (ct4Ch/hd4Ch); pure */
                    best = WakeTW(off4g); bestL4f = best; n4g++; { Vector3 g4 = best - bar * handHalf; gL4h = g4 - handleGrip.SeatOffset(true, bar, sLp, g4); act4h = true; }   /* p4h 4: coupling target = the spot's seated L wrist */
                    { dgSp125 = best; dgOpt125 = lead125 + bo; dgSc125 = bs; dgScS125 = WakeSc4g(best); dgHip125 = (best - lead125).magnitude;   /* p4i: spot to lead L hip */ dgHipO125 = bo.magnitude; Vector3 gl = best - bar * handHalf, gr = best + bar * handHalf; gl -= handleGrip.SeatOffset(true, bar, sLp, gl); gr -= handleGrip.SeatOffset(false, bar, sRp, gr); dgPL125 = WakeFx(aL4, bL4, Vector3.Distance(sLp, gl)); dgPR125 = WakeFx(aR4, bR4, Vector3.Distance(sRp, gr)); dgGL125 = gl; dgGR125 = gr; dgOn125 = true; }   /* p4g-diag LOG ONLY (read-only SeatOffset) */ }
                  wc = best; }   /* p4 H/E (Karthik): wake handle spot within 0.12 of the lead hip chosen for hold flex ~100 and re-grabbed flex ~90 */   /* p2: tighter to the lead hip (B1 R elbow 84-90 in p1) */   /* p1: handle to the LEADING (front-foot L) hip, hand raised 0.10 for clearance (was hipC + tu*0.15 + bH*0.04) */ tL = eL4f ? Vector3.Lerp(tL, bestL4f - bar * handHalf, wwL4f) : Vector3.Lerp(tL, wc - bar * handHalf, ww); tR = Vector3.Lerp(tR, wc + bar * handHalf, ww); } }   /* v2-r4: wakes, both hands on the handle at the leading hip, elbows ~90-110 */
            if (lUA && rUA) { shPL4h = lUA.position; shPR4h = rUA.position; }   /* p4h 2: pre-solve shoulders */
            DgStage125(0, tL, tR);   /* p4g-diag LOG ONLY: after wake block */
            if (handleGrip) { handleGrip.leftFootForward = LeftFootForward; handleGrip.Seat(bar, lUA.position, rUA.position, ref tL, ref tR); }
            DgStage125(1, tL, tR);   /* p4g-diag LOG ONLY: after Seat */
            if (reachHandleOn && !J && buoy > 0 && reachStraightLen > 0f) { Vector3 tL0 = tL, tR0 = tR; float sw4 = 1f - Mathf.Clamp01(wakeW125); tL = Straight125(lUA.position, tL, armLen * reachStraightLen, rhWL125 * sw4); tR = Straight125(rUA.position, tR, armLen * reachStraightLen, rhWR125 * sw4); tR += (tL - tL0) * rhWL125 * sw4; tL += (tR - tR0) * rhWR125 * (fSideP4 < 0 && barLatch125 ? 1f - Mathf.Clamp01(wakeWL125) : sw4);   /* p4f 2 */   /* p4 H: the post-latch bend-in is not re-straightened */ } if (reachHandleOn && !J && buoy > 0) { float capL = lUA.position.y + 0.00f, capR = rUA.position.y + 0.00f; if (tL.y > capL) tL.y = capL; if (tR.y > capR) tR.y = capR; } /* r5 Pro Tour: boatward reach y <= shoulder.y + 0.02 */   /* v2-r2b (d): the free hand's re-grab spot moves with the pushed-out holding hand (computed AFTER the push-out); (b) the bar is already coupled: SkiViewGame hangs the handle from the KEPT palm's bar centre after the solve, so it goes out with the hand */   /* #125 REACH-HANDLE-ARM-v2-r2 TRACE: Seat() pulls the WRIST target back by the palm offset (~8 cm, oL along the forearm) and the clavicle follow (15 deg cap, saturated) moves the shoulder after kL is placed; 1.02 x armLen left ~1 cm of slack, so the IK target sat inside reach and the handle arm bent 67-76. Re-extend the holding wrist target AFTER Seat to reachStraightLen x armLen along its own shoulder->target direction, weighted by the handle-arm reach weight. */   // #125 HANDS-GRIP-v3: wrist targets so each palm's bar centre sits on the one bar axis (before the release lerp)
            DgStage125(2, tL, tR);   /* p4g-diag LOG ONLY: after Straight125/coupling */
            Vector3 boatH = toBoat; boatH.y = 0f; if (boatH.sqrMagnitude > 1e-6f) boatH.Normalize(); else boatH = fwd;
            Vector3 reachDir = boatH;   // #125: handle arm reaches inward toward the boat at every buoy
            // #125: the OUTSIDE hand (away from the boat) is the one released, consistently; the free arm goes out over the buoy side
            // MASTER-PASS v2.7 (Scott via Ray): B1/3/5 LEFT hand keeps the handle, RIGHT is free; B2/4/6 RIGHT keeps, LEFT free. +1 = right released.
            float wantSide = sideFromBoat125;
            if (Mathf.Abs(wantSide) < 0.05f) wantSide = releaseSide >= 0f ? 1f : -1f;
            float wantRel = J ? 0f : (buoy > 0 ? (float.IsNaN(ballTau) ? Mathf.Clamp01(ph.free * 1.8f) : Mathf.Clamp01(Mathf.Min((ballTau + 0.12f) / 0.06f, (0.90f - ballTau) / 0.20f))) : Mathf.Clamp01((turnReach - 0.25f) / 0.5f));
            releaseWLeg = Mathf.Lerp(releaseWLeg, wantRel, snapAll ? 1f : dt <= 0f ? 0f : 1f - Mathf.Exp(-12f * dt));
            // Scenes serialize a 1.25 s free hand after the ball. The hand is back on the handle right after the buoy.
            float regrabAt125 = Mathf.Min(regrabDoneTau, 0.02f);
            float releaseUntil125 = Mathf.Min(freeRelTauStart, 0.20f);
            float wantRelLeg125 = wantRel; if (reachHandleOn && !J && buoy > 0 && !float.IsNaN(ballTau) && ballTau < regrabAt125 && ballTau > -1.5f) wantRel = 0f; else if (reachHandleOn && !J && buoy > 0 && !float.IsNaN(ballTau) && ballTau >= regrabAt125 && ballTau < releaseUntil125) wantRel = 1f; else if (reachHandleOn && !J && buoy > 0 && !float.IsNaN(ballTau) && ballTau >= releaseUntil125) wantRel = 0f;
            if (dt > 0f && regrabTime > 0f && wantRel < releaseW - 1e-4f)
            {
                if (!regrabbing) { regrabbing = true; regrabFrom = releaseW; regrabT = 0f; }
                regrabT += dt; releaseW = Mathf.Lerp(regrabFrom, wantRel, Mathf.SmoothStep(0f, 1f, regrabT / Mathf.Max(0.01f, (reachHandleOn && !J && buoy > 0) ? Mathf.Min(regrabTime125, 0.16f) : regrabTime)));
            }
            else if (dt > 0f) { regrabbing = false; releaseW = Mathf.Lerp(releaseW, wantRel, 1f - Mathf.Exp(-12f * dt)); }
            else if (!regrabbing) releaseW = wantRel;
            bool pf211 = poseFix211Release && reachHandleOn && !J && buoy > 0 && pfClkValid211; pfActive211 = pf211;   // REF211-POSE-FIX: release / re-grab on the real-time clock (overrides the tau windows + scene values above)
            if (pf211) { float rg0 = PF211_RG_T0_S, rg1 = rg0 + PfRgDur211(); pfRg211 = pfT211 >= rg0 && pfT211 < rg1 + PF211_RG_TAIL_S; if (!holdAll) releaseW = PoseFixRel211(pfT211); regrabbing = false; wantRel = pfRg211 ? 0f : (releaseW > 0f ? 1f : 0f); }
            else pfRg211 = false;
            Motion6eRelease(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0, carve, inbound, dt);   // 6e J3 SKIVIEW_J3_REGRAB6E: load-cued release / hip-cued re-grab on the final base releaseW
            if (fullPassR12 && a2b3R12) releaseW = FullPassRelease(releaseW, slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0, buoy);   /* FULLPASS-R12: later re-grab (+0.40); OFF = skipped */
            bool qf4Lock = qaFix210m4 && pf211;   // QAFIX-210m4 B6: the side may only change once the previous release is fully back (38 OFF B6 switched at release 0.24 -> handle hand R got 0.14)
            if (qf4Lock ? qf4RelPrev <= 1e-3f : ((wantRelLeg125 > 0.05f && releaseW < 0.12f) || (wantRelLeg125 < 0.05f && releaseW < 0.35f))) releaseSide = wantSide;
            if (!holdAll && (dt > 0f || snapAll)) qf4RelPrev = pf211 ? releaseW : 0f;
            Vector3 fH = fH125;
            Transform frUA = releaseSide > 0f ? rUA : lUA;
            // Joel Poland / Charlie Ross / Chris Parrish calm low outside free hand:
            // Kept low over the water alongside/slightly ahead of the outside hip on ALL buoy turns & turn-ins — NEVER thrown into the sky!
            bool fr125 = reachHandleOn && !J && buoy > 0;
            Transform fUL = releaseSide > 0f ? rUL : lUL;
            Vector3 outH125 = releaseSide > 0f ? rightH125 : -rightH125;
            if (!freeInb6cEnv) { freeInb6cEnv = true; string e12 = System.Environment.GetEnvironmentVariable("SKIVIEW_FREEINBOARD6C"); if (!string.IsNullOrEmpty(e12) && float.TryParse(e12, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fi6)) freeInboardL6c = Mathf.Clamp(fi6, 0f, 0.10f);
                string e16 = System.Environment.GetEnvironmentVariable("SKIVIEW_FREEDROP6C"); if (!string.IsNullOrEmpty(e16) && float.TryParse(e16, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fd6)) freeDropL6c = Mathf.Clamp(fd6, 0f, 0.15f); Debug.Log("[SkiView] freedrop6c L free-hand rest " + freeDropL6c.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " m lower (SKIVIEW_FREEDROP6C), 210m6c");
                Debug.Log("[SkiView] freeinboard6c " + (freeInboardL6c > 0f ? "ON L free-hand rest " + freeInboardL6c.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " m inboard (out 0.16 -> " + (0.16f - freeInboardL6c).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + ")" : "OFF") + " (SKIVIEW_FREEINBOARD6C), 210m6c"); }   // POSE-210m6c #2
            Vector3 p0Free = fUL.position + outH125 * (releaseSide > 0f ? 0.16f : 0.16f - freeInboardL6c) + fH * 0.14f + Vector3.up * (releaseSide > 0f ? 0.03f : 0.03f - freeDropL6c);   // POSE-210m6c #2: L free-hand rest inboard
            Vector3 dvFree = p0Free - frUA.position;
            float maxFreeDist = armLen * 0.76f;
            Vector3 free = frUA.position + (dvFree.sqrMagnitude > 1e-6f ? dvFree.normalized : Vector3.down) * Mathf.Min(dvFree.magnitude, maxFreeDist);
            float freeMaxY = Mathf.Max(0.28f, frUA.position.y - 0.05f);
            free.y = Mathf.Clamp(free.y, Mathf.Max(freeHandMinY125, 0.22f), freeMaxY);
            if (head != null) { if (free.y > head.position.y - 0.12f) free.y = head.position.y - 0.12f; float bk = Vector3.Dot(free - head.position, fH); if (bk < -0.20f) free -= fH * (bk + 0.20f); }
            ReleaseL = releaseSide < 0f ? releaseW : 0f; ReleaseR = releaseSide > 0f ? releaseW : 0f;
            bool lEz = lEaseOn && !J; if (lEz && pf211) { lRelW = ReleaseL; lRegrabbing = pfRg211 && lRelW > 0f; lEaseInit = true; } else if (lEz) { float lt = ReleaseL; lRelW = (snapAll || !lEaseInit) ? lt : (holdAll || dt <= 0f) ? lRelW : Mathf.MoveTowards(lRelW, lt, dt / Mathf.Max(0.01f, lt < lRelW ? lRegrabRampS : lRelRampS)); lRegrabbing = lt < lRelW - 1e-5f || (lRegrabbing && lRelW > 0f && lt <= lRelW); ReleaseL = lRelW; lEaseInit = true; } else { lRelW = ReleaseL; lEaseInit = false; }   /* #125 GRIP-ELBOW-L A2: L release/re-grab rate-limited both ways; holds at dt<=0, snaps on init/ResetSmoothing */
            float wpL4 = pf211 ? ReleaseL : fr125 ? Mathf.SmoothStep(0f, 1f, ReleaseL / 0.7f) : ReleaseL, wpR4 = pf211 ? ReleaseR : fr125 ? Mathf.SmoothStep(0f, 1f, ReleaseR / 0.7f) : ReleaseR;   /* p4 T: the free hand is at the tuck from release 0.7 (E window) and leaves it below 0.7; REF211-POSE-FIX: with the fix the weight shape is the clock curve only */
            if (pf211 && !holdAll) { float dm211 = Vector3.Distance(releaseSide < 0f ? tL : tR, free); if (snapAll) pfD211 = dm211; else if (pfT211 < PF211_D_FREEZE_S && dt > 0f) pfD211 = Mathf.Lerp(pfD211, dm211, 1f - Mathf.Exp(-10f * dt)); }   /* REF211-POSE-FIX: free-hand path length, frozen before the re-grab */
            if (!lFreeStraight6cEnv) { lFreeStraight6cEnv = true; string e14 = System.Environment.GetEnvironmentVariable("SKIVIEW_LFREESTRAIGHT6C"); if (e14 == "0") lFreeStraight6c = false; else if (e14 == "1") lFreeStraight6c = true; Debug.Log("[SkiView] lfreestraight6c " + (lFreeStraight6c ? "ON" : "OFF (shoulder arc)") + " (SKIVIEW_LFREESTRAIGHT6C), 210m6c"); }   // POSE-210m6c #2b
            tL = (lEz && !lFreeStraight6c) ? SwingLerp125(lUA.position, tL, free, wpL4) : Vector3.Lerp(tL, free, wpL4); tR = Vector3.Lerp(tR, free, wpR4);
            DgStage125(3, tL, tR);   /* p4g-diag LOG ONLY: after free-hand lerp */
            W3TrickHands(ref tL, ref tR, fH, right);   // Wave 3 wrap / toe-hold arms + elbow band (no-op while w3 weight is 0)
            float pw = Mathf.Clamp01(Mathf.Max(releaseW, 1f - armFrac));
            Vector3 pL = (lUA.position + tL) * 0.5f - Vector3.up * 0.30f;   // run25: pole from shoulder/hand midpoint, elbows DOWN (old pole fed back last frame's elbow -> f313 elbow flipped up behind the head)
            Vector3 pR = (rUA.position + tR) * 0.5f - Vector3.up * 0.30f;
            float returning = Mathf.Clamp01(releaseW) * (1f - wantRel);
            Vector3 tuckHip = releaseSide > 0f ? rUL.position : lUL.position;
            if (lEz) { float tw = releaseSide < 0f ? Mathf.Clamp01(ReleaseL) * (1f - wantRel) : 0f; lTuckW = snapAll ? tw : (holdAll || dt <= 0f) ? lTuckW : Mathf.MoveTowards(lTuckW, tw, dt / Mathf.Max(0.01f, lRegrabRampS)); } else lTuckW = 0f;   /* #125 GRIP-ELBOW-L A3: tuck pole weight eased */
            if (releaseSide < 0f) pL = Vector3.Lerp(pL, tuckHip + up * 0.08f, lEz ? lTuckW : returning);   /* #125 GRIP-ELBOW-L A2: L tuck follows the eased L weight */
            else pR = Vector3.Lerp(pR, tuckHip + up * 0.08f, returning);
            if (ReleaseL > 0.05f) pL = Vector3.Lerp(pL, fr125 ? lUA.position - fH * 0.40f - chestRight * 0.25f - up * 0.05f : lUA.position - fH * 0.5f + Vector3.up * 0.1f, ReleaseL);   /* #125 REACH-HANDLE-ARM-v2: free elbow pole down and back */
            if (ReleaseR > 0.05f) pR = Vector3.Lerp(pR, fr125 ? rUA.position - fH * 0.40f + chestRight * 0.25f - up * 0.05f : rUA.position - fH * 0.5f + Vector3.up * 0.1f, ReleaseR);
            armTgtL = pL - up * 0.25f - chestRight * 0.15f; armTgtR = pR - up * 0.25f + chestRight * 0.15f; armTL = tL; armTR = tR;
            DgStage125(4, armTL, armTR);   /* p4g-diag LOG ONLY: arm targets set */
            {   // #125 GRIP-ELBOW-v1e: right (underhand) elbow down and in toward the hip while held
                float want = (!J && handleGrip && handleGrip.Seated) ? rElbowTuck * (1f - ReleaseR) : 0f;
                rTuckW = Mathf.Lerp(rTuckW, want, snapAll ? 1f : dt <= 0f ? 0f : 1f - Mathf.Exp(-rElbowTuckRate * dt));
                float rx = float.IsNaN(ballTau) ? 0f : Mathf.Min(Mathf.SmoothStep(0f, 1f, (rRelaxTauIn - ballTau) / Mathf.Max(0.01f, rRelaxRamp)), Mathf.SmoothStep(0f, 1f, (ballTau - rRelaxTauOut + rRelaxRamp) / Mathf.Max(0.01f, rRelaxRamp)));
                rRelaxW = Mathf.Lerp(rRelaxW, rx, snapAll ? 1f : dt <= 0f ? 0f : 1f - Mathf.Exp(-rElbowTuckRate * dt));
                Vector3 po = Vector3.Lerp(rElbowPole, rElbowPoleRelax, rRelaxW);
                if (rTuckW > 0.001f) { Vector3 hipPole = rUL.position + chestRight * po.x + up * po.y + dirP * po.z; armTgtR = Vector3.Lerp(armTgtR, hipPole, rTuckW); }
            }
            {   // #125 GRIP-ELBOW-v1g: held R hand target swings about the shoulder at most rHoldMaxDegPerS (root frame); before the ball only; off while R is the free arm (v2.7 B1/3/5)
                Vector3 dR = transform.InverseTransformDirection(armTR - rUA.position); float mR = dR.magnitude;
                if (!J && rHoldMaxDegPerS > 0f && (dt > 0f || holdAll) && rHoldInit && mR > 1e-4f && ReleaseR < 0.01f && !float.IsNaN(ballTau) && ballTau > 0f)
                {   float rMax = pf211 ? Mathf.Max(rHoldMaxDegPerS, lMaxDegPerS) : rHoldMaxDegPerS; Vector3 tR1 = armTR;
                    Vector3 lim = Vector3.RotateTowards(rHoldDir, dR / mR, rMax * Mathf.Deg2Rad * Mathf.Max(0f, dt), 0f); dR = lim * mR; armTR = rUA.position + transform.TransformDirection(dR);
                    if (pf211) armTL += (armTR - tR1) * (rhWR125 * (1f - ReleaseL)); }   // the left hand is still on the bar here: it waits for the rate-limited right hand instead of going out alone
                if (mR > 1e-4f) { rHoldDir = dR.normalized; rHoldInit = true; }
            }
            {   // Horizontal yaw frame for L swing rate limit (immune to chest roll tilting vectors skyward!)
                Quaternion yawQ125 = Quaternion.LookRotation(fH, Vector3.up);
                Vector3 dL = Quaternion.Inverse(yawQ125) * (armTL - lUA.position); float mL = dL.magnitude;
                if (lEz && !lPreHeld && lMaxDegPerS > 0f && !snapAll && lDirInit && mL > 1e-4f) { Vector3 lim = Vector3.RotateTowards(lDir, dL / mL, (lRegrabbing ? Mathf.Min(lMaxDegPerS, lRegrabMaxDegPerS) : lMaxDegPerS) * Mathf.Deg2Rad * Mathf.Max(0f, dt), 0f); dL = lim * mL; armTL = lUA.position + yawQ125 * dL; }
                if (mL > 1e-4f && !holdAll) { lDir = dL / mL; lDirInit = lEz; }
                Vector3 dP = Quaternion.Inverse(yawQ125) * (armTgtL - lUA.position); float mP = dP.magnitude;
                if (lEz && !lPreHeld && lMaxDegPerS > 0f && !snapAll && lPoleInit && mP > 1e-4f) { Vector3 limP = Vector3.RotateTowards(lPoleDir, dP / mP, (lRegrabbing ? Mathf.Min(lMaxDegPerS, lRegrabMaxDegPerS) : lMaxDegPerS) * Mathf.Deg2Rad * Mathf.Max(0f, dt), 0f); dP = limP * mP; armTgtL = lUA.position + yawQ125 * dP; }
                if (mP > 1e-4f && !holdAll) { lPoleDir = dP / mP; lPoleInit = lEz; }
            }
            {   bool on_r6 = reachHandleOn && !J && buoy > 0;   /* v2-r6 (on r4b): pre-solve = hand Y floor both targets + bar keep/latch state only; r4 dt-scaled target caps dropped, limits are on the FINAL pose (see FinalLimit125) */
                if (on_r6) { if (armTL.y < handMinY125) armTL.y = handMinY125; if (armTR.y < handMinY125) armTR.y = handMinY125; }
                if (!holdAll) {
                    if (!on_r6) { barLatch125 = false; keepSide125 = 0; keepBuoy125 = -1; holdInt125 = -1f; fbN125 = 0; fbW125 = 0f; latchBuoy125 = -1; pullW125 = 0f; rfMax125 = 0f; }
                    else if ((latchBuoy125 >= 0 && buoy != latchBuoy125) || (latchBuoy125 < 0 && keepSide125 != 0 && keepBuoy125 >= 0 && buoy != keepBuoy125)) { keepBuoy125 = -1; barLatch125 = false; latchBuoy125 = -1; keepSide125 = 0; fbN125 = 0; fbW125 = 0f; pullW125 = 0f; rfMax125 = 0f; }   /* r5 cleared at tau<-1.5 which never occurs (tau min -1.262): clear on the next ball */
                    if (on_r6 && !barLatch125 && keepSide125 == 0 && pfActive211 && pfT211 < 0f && pfKw211 > 0.001f) { keepSide125 = sideFromBoat125 > 0f ? -1 : 1; keepBuoy125 = buoy; }   // the boat-side hand owns the bar from the start of the reach, so nothing switches when the other hand lets go
                    if (on_r6 && !barLatch125 && keepSide125 == 0) { if (ReleaseR > 0.02f && ReleaseL < 0.01f) keepSide125 = -1; else if (ReleaseL > 0.02f && ReleaseR < 0.01f) keepSide125 = 1; if (keepSide125 != 0) keepBuoy125 = buoy; } }
                BarKeep125 = (on_r6 && !barLatch125) ? keepSide125 : 0; if (BarKeep125 == 0) holdInt125 = -1f; }
            DgStage125(5, armTL, armTR);   /* p4g-diag LOG ONLY: after pre-solve floor/BarKeep */
            SkiViewGcTrace.End("SkiView.Rig.Pose.Body");
            SkiViewGcTrace.Begin("SkiView.Rig.Pose.Arms");
            if (clavicle) clavicle.ApplyFollow(solveArms ??= SolveArmsCached);   // Diego runtime v3: clavicle follow wraps the arm solve (4 iterations)
            else SolveArmsCached();
            if (spine2 && neck && rUA && rLA && rH)
            {   // 6d2j WAKEARMCLR
                Vector3 axn6j = neck.position - spine2.position; axn6j = axn6j.sqrMagnitude > 1e-6f ? axn6j.normalized : up;
                Vector3 off6j = Vector3.ProjectOnPlane(rLA.position - spine2.position, axn6j); float clr6j = off6j.magnitude; armClrIn6j = clr6j;
                float need6j = (WaArmClrOn && !J && wakeAbsW > 0.001f) ? Mathf.Max(0f, WAKEARMCLR_M - clr6j) * Mathf.Clamp01(wakeAbsW * 4f) : 0f;
                armClrPush6j = (snapAll || dt <= 0f) ? need6j : Mathf.MoveTowards(armClrPush6j, need6j, WAKEARMCLR_RATE * dt);
                if (armClrPush6j > 1e-4f)
                {   Vector3 awy6j = clr6j > 1e-4f ? off6j / clr6j : chestRight; Vector3 hp6j = rH.position; Quaternion hq6j = rH.rotation; float want6j = clr6j + armClrPush6j;
                    Vector3 pole6j = rLA.position + awy6j * (0.10f + armClrPush6j * 4f);
                    for (int it6j = 0; it6j < 4; it6j++) { TwoBone(rUA, rLA, rH, hp6j, pole6j, false); if (Vector3.ProjectOnPlane(rLA.position - spine2.position, axn6j).magnitude >= want6j - 0.003f) break; pole6j += awy6j * 0.20f; }
                    TwistR = LimitTwist(rUA, rLA, clipRUA, twistLimitDeg); rH.rotation = hq6j; HandsFromBones();
                }
                armClrOut6j = Vector3.ProjectOnPlane(rLA.position - spine2.position, axn6j).magnitude;
            }
            if (lUA && rUA) { shDL4h = act4h ? Vector3.Lerp(shDL4h, lUA.position - shPL4h, 0.5f) : lUA.position - shPL4h; shDR4h = rUA.position - shPR4h; }   /* p4k2: L-only shoulder-prediction hysteresis on latched frames; R exactly p4j */   /* p4h 2: clavicle-follow shoulder delta */
            DgStage125(6, armTL, armTR);   /* p4g-diag LOG ONLY: after solve */
            armDbgLen125 = armLen;   /* v2-r4: logged after MeasureClearance (same-frame clearance) */ /* #125 v2-r2 debug log (env SKIVIEW_ARMDBG125=path; off when unset) */
            headTiltWithBody = poses.headTiltWithBody; headPitchDownDeg = poses.headPitchDownDeg; gazeToBoat = poses.gazeToBoat;
            // mixed grip: left foot forward -> left palm down (bind pose), right palm up; at the reach the kept (inside) hand rolls palm-up
            if (!J && !(handleGrip && handleGrip.Seated))   // #125 HANDS-GRIP-v3: the seat sets held/returning hand orientation (fixed overhand/underhand), so no roll on top
            {
                float rwU = (buoy > 0) ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.8f, ph.free)) : 0f;
                float rollR = gripRollDeg * (1f - ReleaseR), rollL = gripRollDeg * rwU * (1f - ReleaseL) * (releaseSide > 0f ? 1f : 0f);
                if (releaseSide < 0f) rollR = gripRollDeg * (1f - ReleaseR);
                if (rH != null && rLA != null && rollR > 0.5f) rH.rotation = Quaternion.AngleAxis(palmUpRollSign * rollR, (rH.position - rLA.position).normalized) * rH.rotation;
                if (lH != null && lLA != null && rollL > 0.5f) lH.rotation = Quaternion.AngleAxis(-palmUpRollSign * rollL, (lH.position - lLA.position).normalized) * lH.rotation;
            }
            /* p4N7 Bug C: advance capIdx first; lean BEFORE LevelHead; arms BEFORE handleGrip; FinalLimit sync-only in window */
            /* p4N8: p4N7 early Advance/Lean/Arms removed - p4k3 pipeline runs untouched in-window */
            SkiViewGcTrace.End("SkiView.Rig.Pose.Arms");
            SkiViewGcTrace.Begin("SkiView.Rig.Pose.Grip");
            if (forearmTwist) forearmTwist.PreGrip();   // #125 FOREARM-TWIST-v1c: cache pre-grip ForeArm/hand
            if (toeHandsFree125 && handleGrip)
            {
                // r5 Pro Tour toe-hold: handle in rear toe strap, both arms extended free for balance
                handleGrip.Apply(0f, 0f);
                if (lUA && rUA && lH && rH)
                {
                    // r6b7 B1: rotation-only fixed-length IK (no post-IK hand translation)
                    if (handBind125) { lH.localPosition = handBindL125; rH.localPosition = handBindR125; }
                    Vector3 u = transform.up, f = transform.forward, r = transform.right;
                    TwoBone(lUA, lLA, lH, lUA.position - r * .45f + f * .10f + u * .15f, lUA.position - r * .15f - f * .20f - u * .15f);
                    TwoBone(rUA, rLA, rH, rUA.position + r * .45f + f * .10f + u * .15f, rUA.position + r * .15f - f * .20f - u * .15f);
                }
            }
            else if (handleGrip) handleGrip.Apply(1f - ReleaseL, 1f - ReleaseR);   // #125 HANDS-GRIP-v4: seat + twist share + wrist clamp + analytic fist wrap; only the releasing hand is gated, free hand relaxed
            if (forearmTwist) { if (toeHandsFree125) forearmTwist.Redistribute(0f, 0f); else forearmTwist.Redistribute(1f - ReleaseL, 1f - ReleaseR); }   // #125 FOREARM-TWIST-v1c: ForeArm roll share from the unwrapped hand roll; hand world restored
            if (!trickAirborne125) LevelHead(up, fwd, toBoat); else headStabInit = false;   // r6b7 B2
            if (correctives) correctives.Apply();
            if (forearmTwist) forearmTwist.Apply();   // #125 FOREARM-TWIST-v1: after IK + grip + correctives, writes only forearm_twist_L/R
            HandsFromBones();
            if (act4h && handleGrip && handleGrip.Seated && finInit125 && !snapAll && lUA && lLA && lH) {   /* p4k2 grip residual skipped inside p4N7 window */
                Vector3 e7 = handleGrip.BarCentreR - handleGrip.BarAxis(false) * (2f * handHalf), er7 = e7 - handleGrip.BarCentreL; float m7 = er7.magnitude;
                if (m7 > 0.07f) { Vector3 t7 = lH.position + er7 * (1f - 0.06f / m7); Transform C7 = chest ? chest : transform;
                    if (Vector3.Distance(C7.InverseTransformPoint(t7), finPrevL125) <= wristLimDt125) { Quaternion u0 = lUA.rotation, l0 = lLA.rotation; Vector3 a0 = armTL; float tw0 = TwistL; SolveL4k(t7);
                        if (Mathf.Abs(Interior125(lUA.position, lLA.position, lH.position) - finPrevEL125) > elbowLimDt125) { lUA.rotation = u0; lLA.rotation = l0; armTL = a0; TwistL = tw0; HandsFromBones(); } else lim6_125g4k = 8192; } } }
            DgStage125(7, armTL, armTR);   /* p4g-diag LOG ONLY: after grip/twist/correctives + HandsFromBones */
            SkiViewGcTrace.End("SkiView.Rig.Pose.Grip");
            SkiViewGcTrace.Begin("SkiView.Rig.Pose.Late");
            FinalLimit125(buoy, J);
            // Hard Slalom Skyward Ceiling Guard: in slalom, neither hand can ever rise above its shoulder height + 4 cm!
            if (slalom125 && !toeHandsFree125 && action != RiderAction.Fall && lUA != null && rUA != null && lH != null && rH != null)
            {
                float maxLY = Mathf.Min(lUA.position.y + 0.04f, 0.98f), maxRY = Mathf.Min(rUA.position.y + 0.04f, 0.98f);
                // P1a: the lowering is rate-limited (<= 2.4 m/s) so the guard can never snap a hand in one frame
                float needL = Mathf.Max(0f, lH.position.y - maxLY), needR = Mathf.Max(0f, rH.position.y - maxRY), gStep = 2.4f * Mathf.Max(driveDt, 0f);
                if (snapAll) { ceilL125 = needL; ceilR125 = needR; } else if (!holdAll) { ceilL125 = Mathf.MoveTowards(ceilL125, needL, gStep); ceilR125 = Mathf.MoveTowards(ceilR125, needR, gStep); }
                if (ceilL125 > 1e-4f || ceilR125 > 1e-4f)
                {
                    Quaternion qL0 = lH.rotation, qR0 = rH.rotation;
                    armTL = lH.position; armTR = rH.position;
                    armTL.y -= Mathf.Min(ceilL125, needL > 0f ? ceilL125 : 0f);
                    armTR.y -= Mathf.Min(ceilR125, needR > 0f ? ceilR125 : 0f);
                    SolveArmsCached();
                    lH.rotation = qL0; rH.rotation = qR0;
                    HandsFromBones();
                }
            }
            HandleLimit210m5(slalom125 && action != RiderAction.Fall, toBoat);   // HANDLE-LIMIT-210m5b: handle-vs-hip speed cap (latch/+0.42..+1.40 s) + soft distance band, both hands move with the bar
            Arm6eP3(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0);   // 6e-P3r: reach handle arm >=166, pull handle <=0.15 m from the lead hip (before the last wrist cap)
            Arm6eP4(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0);
            PullHandle211(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0);   // 6d2m PULLHANDLE211   // 6e-P4r: free palm <=0.25 m from its own hip, elbow 75-105, below the shoulder-hip midpoint (before the last wrist cap)
            EdgeHandle6n(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0);   // 6d2n EDGEHANDLE6N (before the last wrist cap, like PULLHANDLE211)
            Motion6eLate(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0, lateral01, dt);   // 6e SKIVIEW_MOTION6E: J1 chain / J2 triangle / J4 knees / J3 free hand on the final 6d2n pose (before the last wrist cap)
            if (a2b3R12) A2B3Late(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0, fH125, rightH125);   /* A2B3-R12 B3 free hand + handle elbow ~160 + n05 hip loop (before the last wrist cap) */
            if (fullPassR12 && a2b3R12) FullPassLate(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0, buoy, fH125, rightH125, toBoat);   /* FULLPASS-R12: even hip fold, handle drop, head; OFF = skipped */
            if (gazeR12) GazeLate(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0, toBoat, fH125);   /* GAZE-R12 (dev17): natural head/neck yaw into the turn / down-course; -gaze 0 = rel16 head */
            PullCalmArmsLate(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J && buoy > 0, dt);   /* W2M4 Fix 1b: final arm rate limit after every late arm pass */
            WristCapLast211(slalom125 && action != RiderAction.Fall && !toeHandsFree125);
            ApplySlalomReelPose208(slalom125 && action != RiderAction.Fall && !toeHandsFree125 && !J, toBoat, fH125, rightH125, lateral01, carve, load, ph);
            if (forearmTwist) forearmTwist.ResyncLate6n();   // 6d2n TWISTSYNC6N: twist bones follow the hand AFTER the last arm re-solve   // POSE-210m6b #1: LAST hand write - re-grab wrist <= 2 cm/frame vs the hip midpoint, arm <= 15 deg/frame
            DgStage125(8, d8TL, d8TR); DgLog125(buoy, J); act4h = false;
            W3Measure();   // Wave 3 probe values (read-only; fold-in: after the 6d2m/6d2n/6e late arm passes so the probe sees the final pose)
            PullCalmEnd();   /* PULLCALM-w2dev3: commit the final elbow bend */
            SkiViewGcTrace.End("SkiView.Rig.Pose.Late");
            SkiViewGcTrace.End("SkiView.Rig.Pose");
            SkiViewGcTrace.Begin("SkiView.Rig.Clearance");
            MeasureClearance(root);
            SkiViewGcTrace.End("SkiView.Rig.Clearance");
            ArmDbg125(armDbgLen125);
            PoseLog6c(buoy, ballTau, dt, J);
        }

        // 6e-P3r solve. Interior elbow of an arm = f(|shoulder - hand|) for fixed bones, so ">= X deg" == "hand at least d(X) from the shoulder". Common delta D for the
        // holding hands, 6 projected passes. P3a: push every holding hand out to d(166) along shoulder->hand. P3b: keep every holding hand >= d(90) from its shoulder,
        // then pull the handle centre inside P3B_HIP_M of the lead hip (runs last, so the hip ruling wins if both cannot hold; elbows are logged by POSELOG).
        static float P3Win(float t, float t0, float t1, float f) => Mathf.Clamp01((t - (t0 - f)) / f) * (1f - Mathf.Clamp01((t - t1) / f));
        void Arm6eP3(bool on)
        {
            if (!arm6eP3Env) { arm6eP3Env = true; string e = System.Environment.GetEnvironmentVariable("SKIVIEW_ARM6E_P3"); if (e == "0") arm6eP3 = false; else if (e == "1") arm6eP3 = true;
                Debug.Log("[SkiView] arm6e P3r " + (arm6eP3 ? "ON (reach -0.40..+0.06 s holding elbow >=166; pull +0.73..+1.30 s handle <=0.15 m from the lead hip, elbows >=90, band 0.06..0.25)" : "OFF (6e-D2 arms)") + " (SKIVIEW_ARM6E_P3), 6e-P3r"); }
            if (!arm6eP3 || !lUA || !rUA || !lLA || !rLA || !lH || !rH || !lUL || !rUL) { p3W = p3WA = p3WB = 0f; p3Off = Vector3.zero; return; }
            bool adv = driveDt > 0f && !holdAll;
            float t = (pfClkValid211 && pfPost211 && !float.IsNaN(pfT211)) ? pfT211 : -ballTau;   // s rel. ball (- before, + after); NaN = no clock
            bool holdL = ReleaseL < P3_REL_HOLD, holdR = ReleaseR < P3_REL_HOLD;
            bool live = on && !float.IsNaN(t) && (holdL || holdR);
            p3WA = live ? P3Win(t, P3A_T0, P3A_T1, P3_FADE_S) : 0f;
            p3WB = live ? Mathf.Max(P3Win(t, P3B_T0, P3B_T1, P3_FADE_S), (P3WakeOn && WakeAbsorbOn && !hero6e) ? P3Win(t, P3B_T1, P3B_WAKE_T1, P3_FADE_S) : 0f) /* 6d2g P3W */ : 0f;
            float wT = Mathf.Max(p3WA, p3WB); p3W = wT;
            Vector3 want = Vector3.zero; p3Iters = 0;
            if (wT > 0f)
            {
                float aL = Vector3.Distance(lUA.position, lLA.position), bL = Vector3.Distance(lLA.position, lH.position), aR = Vector3.Distance(rUA.position, rLA.position), bR = Vector3.Distance(rLA.position, rH.position);
                bool reach = p3WA >= p3WB; float cs = Mathf.Cos((reach ? (a2b3R12 ? Mathf.Min(P3_ELBOW_DEG, a2b3ElbDeg) : P3_ELBOW_DEG) : P3bElb6e2) * Mathf.Deg2Rad)   /* 6e2 */, dTL = Mathf.Sqrt(aL * aL + bL * bL - 2f * aL * bL * cs), dTR = Mathf.Sqrt(aR * aR + bR * bR - 2f * aR * bR * cs);
                Vector3 lead = LeftFootForward ? lUL.position : rUL.position, hc = HandleCentre5(), D = p3Off;
                for (int it = 0; it < 6; it++)
                {
                    p3Iters++;
                    if (holdL) { Vector3 v = lH.position + D - lUA.position; float m = v.magnitude; if (m > 1e-4f && m < dTL) D += v / m * (dTL - m); }
                    if (holdR) { Vector3 v = rH.position + D - rUA.position; float m = v.magnitude; if (m > 1e-4f && m < dTR) D += v / m * (dTR - m); }
                    if (!reach) { Vector3 h = hc + D - lead; float hm = h.magnitude, hT = P3bHip6e2 - ((P3WakeOn && !hero6e) ? P3B_WAKE_TRIM_M : 0f) /* 6d2g P3W */; if (hm > hT) D -= h / hm * (hm - hT); }   /* 6e2 */
                }
                if (D.magnitude > P3_MAX_OFF_M) D = D.normalized * P3_MAX_OFF_M;
                want = D * wT;
            }
            if (snapAll) p3Off = want; else if (adv) p3Off = Vector3.MoveTowards(p3Off, want, P3_RATE_MPS * driveDt);
            if (p3Off.sqrMagnitude < 1e-8f) return;
            Quaternion qL0 = lH.rotation, qR0 = rH.rotation;
            bool none3 = !holdL && !holdR, hL3 = holdL || none3, hR3 = holdR || none3;   // only the holding hand(s) carry the delta (also while it eases back to 0)
            armTL = lH.position + (hL3 ? p3Off : Vector3.zero); armTR = rH.position + (hR3 ? p3Off : Vector3.zero);
            SolveArmsCached(); lH.rotation = qL0; rH.rotation = qR0; HandsFromBones();
        }

        // 6e-P4r solve: 6 projected passes on the free-hand target t (palm offset po = palm - hand, constant because the hand rotation is kept): (a) palm into the
        // 0.23 m sphere about its own hip (upper-leg head), (b) palm below the own shoulder-hip midpoint along hip->shoulder, (c) |shoulder - t| into the shell that
        // gives elbow 76..104 for the current bone lengths (runs last, so the elbow band always holds; the hip/height misses are logged by POSELOG).
        Vector3 P4Target(Transform ua, Transform la, Transform h, Transform ownUL, Transform mid1)
        {
            float a = Vector3.Distance(ua.position, la.position), b = Vector3.Distance(la.position, h.position);
            float dMin = Mathf.Sqrt(a * a + b * b - 2f * a * b * Mathf.Cos(P4_ELB_MIN * Mathf.Deg2Rad)), dMax = Mathf.Sqrt(a * a + b * b - 2f * a * b * Mathf.Cos(P4_ELB_MAX * Mathf.Deg2Rad));
            Vector3 hp = ownUL.position, po = mid1 ? (mid1.position - h.position) * 0.5f : Vector3.zero;
            Vector3 ax = ua.position - hp; float axm = ax.magnitude; ax = axm > 1e-4f ? ax / axm : Vector3.up; Vector3 mp = (ua.position + hp) * 0.5f;
            Vector3 t = h.position;
            for (int it = 0; it < 6; it++)
            {
                Vector3 v = t + po - hp; float m = v.magnitude; if (m > P4_HIP_M) t = hp + v / m * P4_HIP_M - po;
                float up = Vector3.Dot(t + po - mp, ax); if (up > 0f) t -= ax * up;
                Vector3 u = t - ua.position; float d = u.magnitude; if (d > 1e-4f) t = ua.position + u / d * Mathf.Clamp(d, dMin, dMax);
            }
            return t;
        }
        void PullHandle211(bool on)
        {
            Init6d2m(); pullHandleOffM211 = 0f;
            if (pullHandle211 != 1 || !lUA || !rUA || !lH || !rH || !lUL || !rUL) { pullHandleD211 = 0f; return; }
            Vector3 hip = (lUL.position + rUL.position) * 0.5f, ax = (lUA.position + rUA.position) * 0.5f - hip; if (ax.sqrMagnitude < 1e-4f) return; ax.Normalize();
            float w = on ? pullFloorA211 * (1f - Mathf.Clamp01(wakeAbsW)) * (1f - Mathf.Clamp01(Mathf.Max(ReleaseL, ReleaseR))) : 0f;
            float hh = Vector3.Dot((lH.position + rH.position) * 0.5f - hip, ax), want = Mathf.Clamp(hh - pullHandleM, 0f, 0.15f) * w;
            if (snapAll) pullHandleD211 = want; else if (driveDt > 0f && !holdAll) pullHandleD211 = Mathf.MoveTowards(pullHandleD211, want, 0.6f * driveDt);
            float wStr = on ? Mathf.Clamp01(pullFloorA211 * 1.5f) * (1f - Mathf.Clamp01(Mathf.Max(ReleaseL, ReleaseR))) : 0f;
            if (pullHandleD211 < 1e-4f && wStr < 0.02f) return; pullHandleOffM211 = pullHandleD211;
            Quaternion qL0 = lH.rotation, qR0 = rH.rotation; Vector3 pL0 = lH.position - ax * pullHandleD211, pR0 = rH.position - ax * pullHandleD211; Vector3 dS = 0.5f * ((KeptStraight211(true, pL0, wStr) - pL0) + (KeptStraight211(false, pR0, wStr) - pR0)); armTL = pL0 + dS; armTR = pR0 + dS;
            SolveArmsCached(); lH.rotation = qL0; rH.rotation = qR0; HandsFromBones();
        }
        // 6d2n EDGEHANDLE6N (Justin 6d2m macro brief #5; MO1 edge handle 4.73 -> >= 4.9, Ray POSE-TABLE-MO1 edge handle 16.9 +/-12; Karthik standing
        //   pose-layer approval): inside the MO1 edge bell (EdgeBell211, the EDGEKNEE211 window, weight edgeBellW6n) both hands rise along the
        //   hip->shoulder axis until (hand-mid - hip-mid) . axis >= SKIVIEW_EDGEHANDLE6N_M (default 0.075 m); <= 0.06 m, 0.6 m/s (as PULLHANDLE211).
        //   SKIVIEW_EDGEHANDLE6N_SWING (0..1, default 0.35) puts part of the lift on an arc about the shoulder mid (arms stay longer, hands go
        //   toward the boat) instead of only bending the elbows. One rigid offset for both hands (grip width unchanged). Arms only: lean, knee,
        //   hip, HN1 untouched. Offline check on Colin 6d2m pd/mo1 (verify/mo1_edgehandle_sim.py): edge f86 4.73 -> 7.50, wake f82/f83 +0.04/+0.13,
        //   pull f47 / outbound f118 0.00. Off: SKIVIEW_EDGEHANDLE6N=0 (exact 6d2m).
        static int edgeHandle6n = -1; static float edgeHandleM6n = 0.075f, edgeHandleSwing6n = 0.35f;
        [System.NonSerialized] public float edgeHandleOffM6n, edgeBellW6n; float edgeHandleD6n;
        void EdgeHandle6n(bool on)
        {
            if (edgeHandle6n < 0) { edgeHandle6n = System.Environment.GetEnvironmentVariable("SKIVIEW_EDGEHANDLE6N") == "0" ? 0 : 1; edgeHandleM6n = Mo1Env("SKIVIEW_EDGEHANDLE6N_M", edgeHandleM6n, 0f); edgeHandleSwing6n = Mathf.Clamp01(Mo1Env("SKIVIEW_EDGEHANDLE6N_SWING", edgeHandleSwing6n, 0f));
                var ci = System.Globalization.CultureInfo.InvariantCulture; Debug.Log("[SkiView] 6d2n edgehandle6n " + (edgeHandle6n == 1 ? "ON" : "OFF") + " tgt " + edgeHandleM6n.ToString("0.000", ci) + " m swing " + edgeHandleSwing6n.ToString("0.00", ci) + " (SKIVIEW_EDGEHANDLE6N / _M / _SWING), pose layer only"); }
            edgeHandleOffM6n = 0f;
            if (edgeHandle6n != 1 || !lUA || !rUA || !lH || !rH || !lUL || !rUL) { edgeHandleD6n = 0f; return; }
            Vector3 hip = (lUL.position + rUL.position) * 0.5f, shM = (lUA.position + rUA.position) * 0.5f, ax = shM - hip; if (ax.sqrMagnitude < 1e-4f) return; ax.Normalize();
            float w = on ? Mathf.Clamp01(edgeBellW6n) * (1f - Mathf.Clamp01(Mathf.Max(ReleaseL, ReleaseR))) : 0f;
            Vector3 hm = (lH.position + rH.position) * 0.5f;
            float hh = Vector3.Dot(hm - hip, ax), want = Mathf.Clamp(edgeHandleM6n - hh, 0f, 0.06f) * w;
            if (snapAll) edgeHandleD6n = want; else if (driveDt > 0f && !holdAll) edgeHandleD6n = Mathf.MoveTowards(edgeHandleD6n, want, 0.6f * driveDt);
            if (edgeHandleD6n < 1e-4f && w < 0.02f) return; edgeHandleOffM6n = edgeHandleD6n;
            Vector3 lift = ax * edgeHandleD6n;
            if (edgeHandleSwing6n > 0f)
            {
                Vector3 p = hm - shM; float r = p.magnitude, pa = Vector3.Dot(p, ax); Vector3 pp = p - ax * pa; float pa2 = Mathf.Min(pa + edgeHandleD6n, r * 0.999f), n = pp.magnitude;
                Vector3 arc = (n > 1e-5f ? shM + ax * pa2 + pp * (Mathf.Sqrt(Mathf.Max(r * r - pa2 * pa2, 0f)) / n) : shM + ax * pa2) - hm;
                lift = Vector3.Lerp(lift, arc, edgeHandleSwing6n);
            }
            Quaternion qL0 = lH.rotation, qR0 = rH.rotation; Vector3 eL0 = lH.position + lift, eR0 = rH.position + lift; Vector3 dE = 0.5f * ((KeptStraight211(true, eL0, 0.35f * w) - eL0) + (KeptStraight211(false, eR0, 0.35f * w) - eR0)); armTL = eL0 + dE; armTR = eR0 + dE;
            SolveArmsCached(); lH.rotation = qL0; rH.rotation = qR0; HandsFromBones();
        }
        void Arm6eP4(bool on)
        {
            if (!arm6eP4Env) { arm6eP4Env = true; string e = System.Environment.GetEnvironmentVariable("SKIVIEW_ARM6E_P4"); if (e == "0") arm6eP4 = false; else if (e == "1") arm6eP4 = true;
                Debug.Log("[SkiView] arm6e P4r " + (arm6eP4 ? "ON (free palm <=0.23 m from its own hip, elbow 76..104, below the shoulder-hip midpoint)" : "OFF") + " (SKIVIEW_ARM6E_P4), 6e-P4r"); }
            if (!arm6eP4 || !lUA || !rUA || !lLA || !rLA || !lH || !rH || !lUL || !rUL) { p4WL = p4WR = 0f; p4OffL = p4OffR = Vector3.zero; return; }
            if (!p4MidInit) { p4MidInit = true; p4MidL = B(HumanBodyBones.LeftMiddleProximal); p4MidR = B(HumanBodyBones.RightMiddleProximal); }
            bool adv = driveDt > 0f && !holdAll;
            p4WL = on ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(P4_REL0, P4_REL1, ReleaseL)) : 0f;
            p4WR = on ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(P4_REL0, P4_REL1, ReleaseR)) : 0f;
            Vector3 wL = p4WL > 0f ? (P4Target(lUA, lLA, lH, lUL, p4MidL) - lH.position) * p4WL : Vector3.zero, wR = p4WR > 0f ? (P4Target(rUA, rLA, rH, rUL, p4MidR) - rH.position) * p4WR : Vector3.zero;
            if (wL.magnitude > P4_MAX_OFF_M) wL = wL.normalized * P4_MAX_OFF_M; if (wR.magnitude > P4_MAX_OFF_M) wR = wR.normalized * P4_MAX_OFF_M;
            if (snapAll) { p4OffL = wL; p4OffR = wR; } else if (adv) { p4OffL = Vector3.MoveTowards(p4OffL, wL, P4_RATE_MPS * driveDt); p4OffR = Vector3.MoveTowards(p4OffR, wR, P4_RATE_MPS * driveDt); }
            if (p4OffL.sqrMagnitude < 1e-8f && p4OffR.sqrMagnitude < 1e-8f) return;
            Quaternion qL0 = lH.rotation, qR0 = rH.rotation;
            armTL = lH.position + p4OffL; armTR = rH.position + p4OffR;
            SolveArmsCached(); lH.rotation = qL0; rH.rotation = qR0; HandsFromBones();
        }

        // POSE-210m6c log (Blake QA-210m6b #2/#3): per rendered frame CSV, env SKIVIEW_POSELOG6C=<path> (any build; off when unset). Rig values, no 2D:
        // LeanTotalDeg, apexW211, the ankle-mid -> shoulder-mid lean vs world up (lean3d), PullFloorBlend211 + floor weight, n05 hip target and the rig hip (HipDeg).
        static string poseLog6cPath; static bool poseLog6cInit; static System.IO.StreamWriter poseLog6cW; static int poseLog6cN;
        void PoseLog6c(int buoy, float ballTau, float dt, bool J)
        {
            if (!poseLog6cInit) { poseLog6cInit = true; poseLog6cPath = System.Environment.GetEnvironmentVariable("SKIVIEW_POSELOG6C");
                if (!string.IsNullOrEmpty(poseLog6cPath)) { try { poseLog6cW = new System.IO.StreamWriter(poseLog6cPath, false); poseLog6cW.WriteLine("frame,t_unscaled,dt,buoy,ballTau,tReal,clkValid,post,apexW211,LeanTotalDeg,lean3d,pullFloorW,PullFloorBlend211,hipTarget,hipS,HipDeg,hipTrim,pullFold6c,turn,KneeDeg,KneeRDeg,jump,FrontKneeDeg211,frontKneeFix211,K1cW,kneeTrim,KneeLoopR,relB1,wakeAbsW,wakeAbsFix,wakeAbsTgt,wakeHipFix,wakeHipTgt,wakeRearShift,p3WB,wakeDefCut,armClrIn,armClrPush,armClrOut,headTilt,spine2Tilt,headVsSpine2")   /* 6d2f: K1C diag columns (POSELOG only) */; Debug.Log("[SkiView] poselog6c -> " + poseLog6cPath + ", 210m6c"); } catch (System.Exception ex) { Debug.LogWarning("[SkiView] poselog6c: " + ex.Message); poseLog6cW = null; } } }
            if (poseLog6cW == null || holdAll || dt <= 0f) return;
            float l3 = float.NaN; if (lUA && rUA && lF && rF) { Vector3 v = (lUA.position + rUA.position) * 0.5f - (lF.position + rF.position) * 0.5f; if (v.sqrMagnitude > 1e-6f) l3 = Vector3.Angle(v, Vector3.up); }
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            poseLog6cW.WriteLine(string.Format(ic, "{0},{1:0.0000},{2:0.00000},{3},{4:0.0000},{5:0.0000},{6},{7},{8:0.0000},{9:0.00},{10:0.00},{11:0.0000},{12:0.0000},{13:0.00},{14:0.00},{15:0.00},{16:0.00},{17:0.00},{18:0.000},{19:0.00},{20:0.00},{21},{22:0.00},{23:0.00},{24:0.000},{25:0.00},{26:0.00},{27:0.000},{28:0.000},{29:0.00},{30:0.0},{31:0.00},{32:0.0},{33:0.0000},{34:0.000},{35:0.000},{36:0.0000},{37:0.0000},{38:0.0000},{39:0.00},{40:0.00},{41:0.00}",
                Time.frameCount, Time.unscaledTime, dt, buoy, ballTau, pfT211, pfClkValid211 ? 1 : 0, pfPost211 ? 1 : 0, apexW211, LeanTotalDeg, l3, pullFloorW6c, pullFloorA211, phHip6c, hipS, HipDeg, hipTrim, pullFold6c, phTurn6c, KneeDeg, KneeRDeg, J ? 1 : 0, KneeDeg, frontKneeFix211, K1cW, kneeTrim, KneeLoopR, RelB1, wakeAbsW, wakeAbsFix, wakeAbsTgt, wakeHipFix, wakeHipTgt, wakeRearShift, p3WB, wakeDefCut, armClrIn6j, armClrPush6j, armClrOut6j, headTilt6j, spine2Tilt6j, headVsSpine2_6j));
            if (++poseLog6cN % 60 == 0) poseLog6cW.Flush();
        }

        static readonly float[] p4n7T = { };   /* p4N8: dead p4N7 table emptied (P4N7Lean/Arms no longer called) */

        /* p4N8: stride 22 = latch,k,pitch,roll, Lw,Le,Rw,Re (Chest-local, tools/feas_p4N8.py lean-free), ShL,ShR (p4k3 true shoulder Chest-local, p4N3_shoulder_true.csv) */
        static readonly float[] p4n8T = {
            304, -12, 0.000f, 0.000f, -0.002330f, 0.636139f, 0.151127f, -0.064503f, 0.391280f, 0.126778f, 0.270520f, 0.663670f, 0.243260f, 0.230988f, 0.452416f, 0.132091f, -0.191430f, 0.222965f, -0.033996f, 0.181104f, 0.230634f, -0.010908f,
            304, -11, 0.000f, 0.000f, 0.006440f, 0.622680f, 0.169390f, -0.072665f, 0.384570f, 0.131171f, 0.302130f, 0.645180f, 0.260710f, 0.255953f, 0.446242f, 0.130937f, -0.191460f, 0.210187f, -0.029349f, 0.181389f, 0.232070f, -0.012920f,
            304, -10, 0.000f, 0.000f, 0.080410f, 0.571880f, 0.190640f, -0.076353f, 0.378986f, 0.139343f, 0.385970f, 0.590180f, 0.285330f, 0.287478f, 0.434494f, 0.128452f, -0.189739f, 0.202904f, -0.023223f, 0.182557f, 0.234887f, -0.017401f,
            304, -9, 0.000f, 0.000f, 0.102830f, 0.554590f, 0.165750f, -0.077838f, 0.377784f, 0.143096f, 0.456390f, 0.573360f, 0.248810f, 0.317184f, 0.419120f, 0.124790f, -0.189036f, 0.204295f, -0.023713f, 0.182979f, 0.237753f, -0.020880f,
            304, -8, 0.000f, 0.000f, 0.114570f, 0.520770f, 0.171200f, -0.090694f, 0.372283f, 0.155939f, 0.474540f, 0.559530f, 0.246540f, 0.337800f, 0.398996f, 0.127878f, -0.188299f, 0.205313f, -0.025397f, 0.183775f, 0.237324f, -0.021329f,
            304, -7, 0.000f, 0.000f, 0.123100f, 0.503550f, 0.172020f, -0.086318f, 0.360236f, 0.167579f, 0.464580f, 0.509600f, 0.304470f, 0.338288f, 0.368705f, 0.153644f, -0.186876f, 0.209126f, -0.025663f, 0.185923f, 0.232089f, -0.020268f,
            304, -6, 0.000f, 0.000f, 0.130580f, 0.481190f, 0.197720f, -0.084412f, 0.347441f, 0.180278f, 0.459610f, 0.456810f, 0.345200f, 0.326496f, 0.341129f, 0.179525f, -0.185734f, 0.212843f, -0.024431f, 0.187515f, 0.228200f, -0.020614f,
            304, -5, 0.000f, 0.000f, 0.133290f, 0.454930f, 0.249870f, -0.081864f, 0.333244f, 0.192288f, 0.432630f, 0.399700f, 0.391510f, 0.309112f, 0.311523f, 0.203049f, -0.184368f, 0.217274f, -0.022962f, 0.189248f, 0.222847f, -0.020320f,
            304, -4, 0.000f, 0.000f, 0.126660f, 0.445670f, 0.289720f, -0.074364f, 0.319081f, 0.200394f, 0.373056f, 0.335612f, 0.441055f, 0.275782f, 0.293899f, 0.223460f, -0.182765f, 0.222436f, -0.021411f, 0.190969f, 0.215965f, -0.019145f,
            304, -3, 0.000f, 0.000f, 0.117480f, 0.426230f, 0.332150f, -0.068333f, 0.304681f, 0.209213f, 0.309359f, 0.262318f, 0.472604f, 0.247593f, 0.265007f, 0.238666f, -0.180477f, 0.229380f, -0.018915f, 0.192826f, 0.208347f, -0.018073f,
            304, -2, 0.500f, 0.000f, 0.115280f, 0.385117f, 0.371859f, -0.061582f, 0.293361f, 0.214649f, 0.223242f, 0.214734f, 0.486459f, 0.207733f, 0.252724f, 0.247994f, -0.177996f, 0.237939f, -0.017008f, 0.193980f, 0.199132f, -0.014805f,
            304, -1, 0.500f, -0.500f, 0.088333f, 0.341527f, 0.417114f, -0.057446f, 0.276757f, 0.219711f, 0.124392f, 0.183761f, 0.485340f, 0.169059f, 0.234323f, 0.252966f, -0.175695f, 0.245482f, -0.015507f, 0.194143f, 0.189964f, -0.010715f,
            304, 0, 0.500f, -1.000f, -0.003169f, 0.342465f, 0.456211f, -0.045321f, 0.289206f, 0.211668f, 0.026856f, 0.158520f, 0.465819f, 0.142935f, 0.200588f, 0.257720f, -0.175723f, 0.249243f, -0.015679f, 0.192481f, 0.185242f, -0.005784f,
            304, 1, 0.000f, -1.000f, 0.026899f, 0.247120f, 0.439777f, -0.009978f, 0.279915f, 0.190821f, -0.005968f, 0.066412f, 0.432769f, 0.143128f, 0.159849f, 0.266668f, -0.169674f, 0.271855f, -0.020652f, 0.194460f, 0.194370f, 0.005330f,
            304, 2, 0.000f, -1.000f, 0.058685f, 0.159134f, 0.398468f, 0.015247f, 0.255903f, 0.167896f, 0.008860f, -0.021817f, 0.382703f, 0.161018f, 0.124046f, 0.263870f, -0.169883f, 0.274451f, -0.020973f, 0.193327f, 0.197215f, 0.007497f,
            304, 3, -0.500f, -1.000f, 0.070216f, 0.073302f, 0.353341f, 0.021852f, 0.219987f, 0.151949f, 0.041399f, -0.090348f, 0.316418f, 0.181589f, 0.096892f, 0.254472f, -0.171186f, 0.274190f, -0.021507f, 0.192459f, 0.202238f, 0.007675f,
            304, 4, 0.000f, -1.000f, 0.062865f, 0.001567f, 0.296946f, 0.029093f, 0.189012f, 0.129201f, 0.087495f, -0.136791f, 0.236911f, 0.199133f, 0.077815f, 0.242446f, -0.177357f, 0.263082f, -0.019730f, 0.191216f, 0.207535f, 0.007426f,
            304, 5, 0.500f, -1.000f, 0.034277f, -0.063501f, 0.230366f, 0.006677f, 0.176545f, 0.152709f, 0.138952f, -0.156558f, 0.150343f, 0.220917f, 0.058561f, 0.224875f, -0.183504f, 0.247532f, -0.017822f, 0.189700f, 0.212304f, 0.006900f,
            304, 6, 0.500f, -1.000f, 0.027862f, -0.073809f, 0.163779f, 0.002457f, 0.178582f, 0.155544f, 0.194884f, -0.144581f, 0.065904f, 0.235662f, 0.047190f, 0.207715f, -0.184902f, 0.249206f, -0.018230f, 0.188133f, 0.218292f, 0.006246f,
            304, 7, 0.500f, -0.500f, -0.005110f, -0.068280f, 0.134888f, -0.001981f, 0.184208f, 0.160466f, 0.214867f, -0.100955f, 0.061533f, 0.263336f, 0.078120f, 0.216878f, -0.186742f, 0.248365f, -0.018520f, 0.186452f, 0.224720f, 0.005403f,
            304, 8, 0.000f, -0.500f, -0.025042f, -0.061835f, 0.085775f, -0.008660f, 0.179106f, 0.163836f, 0.204526f, -0.087034f, 0.065245f, 0.274060f, 0.090264f, 0.214509f, -0.188131f, 0.248083f, -0.018705f, 0.184861f, 0.231270f, 0.004068f,
            304, 9, 0.000f, 0.000f, -0.045776f, -0.069855f, 0.081037f, -0.025679f, 0.166124f, 0.172275f, 0.189506f, -0.083977f, 0.072051f, 0.280749f, 0.095008f, 0.206916f, -0.188461f, 0.250474f, -0.019234f, 0.183268f, 0.239173f, 0.002372f,
            304, 10, 0.000f, 0.000f, -0.073788f, -0.054733f, 0.052749f, -0.031680f, 0.163770f, 0.174805f, 0.189202f, -0.078143f, 0.078789f, 0.291556f, 0.105367f, 0.198778f, -0.188721f, 0.251250f, -0.020064f, 0.181341f, 0.248490f, 0.000050f,
            304, 11, 0.000f, 0.000f, -0.057700f, -0.064190f, 0.065430f, -0.032890f, 0.163655f, 0.174451f, 0.184290f, -0.065980f, 0.081060f, 0.298930f, 0.115236f, 0.193167f, -0.188595f, 0.252149f, -0.021031f, 0.179541f, 0.255350f, -0.002380f,
            304, 12, 0.000f, 0.000f, -0.090590f, -0.049740f, 0.042830f, -0.038843f, 0.159946f, 0.176128f, 0.170310f, -0.056520f, 0.084070f, 0.301912f, 0.118737f, 0.186614f, -0.188314f, 0.252755f, -0.022199f, 0.177921f, 0.260431f, -0.004889f,
            304, 13, 0.000f, 0.000f, -0.103420f, -0.050310f, 0.042500f, -0.043804f, 0.156268f, 0.177356f, 0.156920f, -0.045680f, 0.087160f, 0.303518f, 0.121781f, 0.182109f, -0.188499f, 0.250797f, -0.023682f, 0.176661f, 0.263836f, -0.007238f,
            304, 14, 0.000f, 0.000f, -0.085030f, -0.062320f, 0.060030f, -0.051716f, 0.153769f, 0.188911f, 0.144270f, -0.041240f, 0.092640f, 0.302669f, 0.121224f, 0.176692f, -0.192759f, 0.231298f, -0.021766f, 0.175268f, 0.266769f, -0.009615f,
            304, 15, 0.000f, 0.000f, -0.092920f, -0.062430f, 0.060570f, -0.068560f, 0.141131f, 0.210183f, 0.138440f, -0.035540f, 0.098560f, 0.305531f, 0.122992f, 0.172706f, -0.194358f, 0.206786f, -0.013766f, 0.174695f, 0.268132f, -0.011524f,
            304, 16, 0.000f, 0.000f, -0.057290f, -0.085970f, 0.094600f, -0.072339f, 0.136490f, 0.215841f, 0.139650f, -0.033550f, 0.105990f, 0.309711f, 0.125942f, 0.170728f, -0.193635f, 0.200598f, -0.011020f, 0.174744f, 0.268327f, -0.012670f,
            304, 17, 0.000f, 0.000f, -0.084200f, -0.078110f, 0.074600f, -0.078036f, 0.130849f, 0.218518f, 0.147150f, -0.015860f, 0.101830f, 0.325405f, 0.134838f, 0.165586f, -0.193160f, 0.200741f, -0.009846f, 0.175307f, 0.267684f, -0.013152f,
            304, 18, 0.000f, 0.000f, -0.100660f, -0.070600f, 0.064830f, -0.082677f, 0.126799f, 0.223338f, 0.144460f, -0.021710f, 0.115140f, 0.328851f, 0.127994f, 0.161377f, -0.191612f, 0.199770f, -0.007090f, 0.177350f, 0.264977f, -0.013000f,
            304, 19, 0.000f, 0.000f, -0.095960f, -0.082830f, 0.085700f, -0.088892f, 0.127382f, 0.227740f, 0.144170f, -0.031900f, 0.122630f, 0.329640f, 0.119120f, 0.159285f, -0.190094f, 0.201958f, -0.005680f, 0.179903f, 0.261339f, -0.012404f,
            304, 20, 0.000f, 0.000f, -0.143180f, -0.078860f, 0.079650f, -0.127477f, 0.132590f, 0.219137f, 0.140490f, -0.031700f, 0.128490f, 0.332342f, 0.112987f, 0.156911f, -0.185063f, 0.257643f, -0.007433f, 0.181939f, 0.258285f, -0.011588f,
            304, 21, 0.000f, 0.000f, -0.159380f, -0.071300f, 0.070500f, -0.132405f, 0.131463f, 0.220746f, 0.121230f, -0.023750f, 0.132600f, 0.329658f, 0.098204f, 0.147916f, -0.184034f, 0.258993f, -0.005880f, 0.182957f, 0.257028f, -0.011390f,
            304, 22, 0.000f, 0.000f, -0.172490f, -0.090100f, 0.106400f, -0.151427f, 0.134998f, 0.221734f, 0.111810f, -0.039650f, 0.135560f, 0.323273f, 0.077940f, 0.133192f, -0.180805f, 0.266975f, -0.006318f, 0.183520f, 0.256334f, -0.010923f,
            304, 23, 0.000f, 0.000f, -0.087060f, -0.085210f, 0.077360f, -0.179807f, 0.113011f, 0.205893f, 0.115340f, -0.031350f, 0.132270f, 0.331259f, 0.077706f, 0.126331f, -0.179269f, 0.270277f, -0.007545f, 0.183794f, 0.255729f, -0.010367f,
            304, 24, 0.000f, 0.000f, -0.172620f, -0.095510f, 0.083490f, -0.219153f, 0.121206f, 0.207116f, 0.108950f, -0.048780f, 0.132410f, 0.323359f, 0.061659f, 0.112874f, -0.178977f, 0.270705f, -0.008115f, 0.183912f, 0.255432f, -0.010134f,
            304, 25, 0.000f, 0.000f, -0.082080f, -0.059600f, 0.104390f, -0.252786f, 0.108962f, 0.187221f, 0.120292f, -0.038836f, 0.130289f, 0.337897f, 0.061832f, 0.097680f, -0.178624f, 0.271093f, -0.008999f, 0.184310f, 0.254384f, -0.009367f,
            304, 26, 0.000f, 0.000f, -0.128444f, -0.049878f, 0.054988f, -0.288852f, 0.111086f, 0.168011f, 0.066578f, -0.000803f, 0.051496f, 0.300973f, 0.041129f, 0.094512f, -0.177774f, 0.272023f, -0.011013f, 0.182963f, 0.257432f, -0.012311f,
            304, 27, 0.000f, 0.000f, -0.211708f, -0.047436f, 0.014338f, -0.326969f, 0.119469f, 0.166890f, 0.058510f, 0.024700f, 0.019880f, 0.289295f, 0.033830f, 0.092021f, -0.183842f, 0.251998f, -0.012664f, 0.183007f, 0.257356f, -0.012207f,
            304, 28, 0.000f, -0.500f, -0.223187f, -0.013985f, -0.013970f, -0.358975f, 0.125646f, 0.148755f, 0.054116f, 0.026821f, 0.022100f, 0.285441f, 0.032005f, 0.092892f, -0.185367f, 0.245936f, -0.011492f, 0.183134f, 0.257121f, -0.011896f,
            304, 29, 0.000f, -1.000f, -0.216900f, -0.010671f, -0.019433f, -0.379426f, 0.126157f, 0.119411f, 0.051664f, 0.029449f, 0.024070f, 0.283519f, 0.030980f, 0.093281f, -0.184659f, 0.248887f, -0.012087f, 0.183233f, 0.256930f, -0.011664f,
            304, 30, 0.000f, -1.000f, -0.212152f, -0.010046f, -0.020644f, -0.397515f, 0.126658f, 0.085972f, 0.054994f, 0.030584f, 0.029260f, 0.287651f, 0.033951f, 0.095659f, -0.184382f, 0.249979f, -0.012288f, 0.183243f, 0.256909f, -0.011640f,
            304, 31, 0.500f, -1.000f, -0.208877f, -0.010252f, -0.022081f, -0.409510f, 0.126008f, 0.052712f, 0.054818f, 0.031329f, 0.029083f, 0.287375f, 0.034007f, 0.095862f, -0.184374f, 0.250013f, -0.012290f, 0.183219f, 0.256956f, -0.011701f,
            304, 32, 0.000f, -1.000f, -0.212291f, -0.008193f, -0.029104f, -0.418927f, 0.131923f, 0.016542f, 0.054631f, 0.030955f, 0.031530f, 0.288379f, 0.033759f, 0.094006f, -0.184021f, 0.251350f, -0.012527f, 0.183171f, 0.257047f, -0.011814f,
            304, 33, 0.000f, -0.500f, -0.215086f, -0.005829f, -0.036002f, -0.422858f, 0.138762f, -0.017597f, 0.056474f, 0.030483f, 0.033030f, 0.289612f, 0.036405f, 0.097536f, -0.183590f, 0.252856f, -0.012870f, 0.183181f, 0.256962f, -0.012698f,
            304, 34, 0.000f, -0.500f, -0.221100f, -0.005217f, -0.024150f, -0.421575f, 0.146867f, -0.057240f, 0.054797f, 0.027813f, 0.035705f, 0.287681f, 0.037444f, 0.100680f, -0.183131f, 0.254107f, -0.013277f, 0.183316f, 0.256626f, -0.014175f,
            304, 35, 0.000f, 0.000f, -0.236490f, -0.000800f, -0.006730f, -0.411891f, 0.160120f, -0.094786f, 0.066822f, -0.019288f, 0.060435f, 0.297013f, 0.041394f, 0.103783f, -0.180595f, 0.261705f, -0.014341f, 0.184266f, 0.254694f, -0.014182f,
            304, 36, 0.000f, 0.000f, -0.279920f, -0.022270f, 0.043060f, -0.389546f, 0.137454f, -0.120905f, 0.128849f, -0.083701f, 0.042065f, 0.316937f, 0.053458f, 0.108093f, -0.180486f, 0.261112f, -0.014645f, 0.185196f, 0.252690f, -0.014690f,
            304, 37, 0.000f, 0.000f, -0.325950f, -0.029170f, 0.084108f, -0.379721f, 0.099238f, -0.128105f, 0.130805f, -0.122185f, -0.002092f, 0.295848f, 0.028744f, 0.090271f, -0.186216f, 0.235751f, -0.008904f, 0.186322f, 0.250130f, -0.015166f,
            304, 38, 0.000f, 0.000f, -0.405810f, 0.035800f, 0.076012f, -0.376546f, 0.129119f, -0.158188f, 0.107710f, -0.119350f, 0.060690f, 0.297490f, 0.027767f, 0.090518f, -0.186058f, 0.234769f, -0.007056f, 0.187270f, 0.248149f, -0.016289f,
            304, 39, 0.000f, 0.000f, -0.459045f, 0.111700f, 0.060828f, -0.364883f, 0.170315f, -0.167453f, 0.105570f, -0.121410f, 0.058020f, 0.294903f, 0.024911f, 0.093974f, -0.174783f, 0.273591f, -0.014206f, 0.188466f, 0.245072f, -0.017043f,
            304, 40, 0.000f, 0.000f, -0.513567f, 0.194982f, 0.089532f, -0.390797f, 0.169411f, -0.131122f, 0.129230f, -0.129720f, 0.032520f, 0.300919f, 0.029670f, 0.093077f, -0.175762f, 0.271604f, -0.014481f, 0.187803f, 0.246679f, -0.017540f,
            304, 41, 0.000f, -0.500f, -0.555699f, 0.269872f, 0.078430f, -0.408836f, 0.203158f, -0.117516f, 0.063820f, -0.114780f, 0.032240f, 0.266645f, 0.008954f, 0.078079f, -0.174079f, 0.274201f, -0.016865f, 0.188252f, 0.246625f, -0.019346f,
            304, 42, 0.000f, -0.500f, -0.582897f, 0.362643f, 0.050540f, -0.421585f, 0.243719f, -0.105184f, 0.023545f, -0.090189f, 0.070840f, 0.248735f, -0.004003f, 0.050567f, -0.172775f, 0.276507f, -0.019701f, 0.188110f, 0.247377f, -0.021938f,
            304, 43, 0.000f, -1.000f, -0.593498f, 0.438940f, 0.002910f, -0.423093f, 0.286730f, -0.107582f, 0.049374f, -0.099458f, 0.078090f, 0.265053f, -0.005636f, 0.021261f, -0.172702f, 0.276579f, -0.021037f, 0.187861f, 0.247449f, -0.024714f,
            304, 44, 0.000f, -0.500f, -0.583289f, 0.513492f, -0.042470f, -0.418772f, 0.329679f, -0.102148f, 0.059366f, -0.107971f, 0.067040f, 0.271395f, -0.008232f, 0.006661f, -0.170710f, 0.278957f, -0.023529f, 0.188951f, 0.244863f, -0.028979f,
            304, 45, -0.500f, -0.500f, -0.573700f, 0.548503f, -0.107557f, -0.400431f, 0.363811f, -0.124335f, 0.029482f, -0.087039f, 0.097664f, 0.235437f, -0.022503f, -0.011730f, -0.168383f, 0.281529f, -0.025990f, 0.190307f, 0.241327f, -0.033671f,
            304, 46, -0.500f, 0.000f, -0.547130f, 0.583906f, -0.172017f, -0.377439f, 0.397971f, -0.139653f, 0.032820f, -0.086739f, 0.104510f, 0.225715f, -0.027375f, -0.028969f, -0.166790f, 0.283430f, -0.026533f, 0.191189f, 0.238847f, -0.036619f,
            304, 47, 0.000f, 0.000f, -0.499110f, 0.628910f, -0.213680f, -0.356566f, 0.436071f, -0.130560f, 0.101470f, -0.114050f, 0.106520f, 0.263633f, -0.021306f, -0.047269f, -0.165906f, 0.284690f, -0.025579f, 0.191750f, 0.237292f, -0.038076f,
            457, -12, 0.000f, 0.000f, 0.025264f, 0.637884f, 0.160544f, -0.074642f, 0.408836f, 0.116155f, 0.297400f, 0.653430f, 0.247500f, 0.250383f, 0.441661f, 0.140296f, -0.191044f, 0.223472f, -0.033442f, 0.181459f, 0.231713f, -0.012334f,
            457, -11, 0.000f, 0.000f, 0.029460f, 0.617860f, 0.174390f, -0.078978f, 0.393582f, 0.125859f, 0.327200f, 0.634730f, 0.262050f, 0.278352f, 0.437092f, 0.131274f, -0.191102f, 0.209501f, -0.028513f, 0.181680f, 0.233070f, -0.014171f,
            457, -10, 0.000f, 0.000f, 0.099560f, 0.560880f, 0.170990f, -0.076838f, 0.381286f, 0.138680f, 0.409090f, 0.575260f, 0.283720f, 0.304967f, 0.430512f, 0.120147f, -0.189380f, 0.203734f, -0.022870f, 0.182888f, 0.235570f, -0.018484f,
            457, -9, 0.000f, 0.500f, 0.107775f, 0.543587f, 0.167030f, -0.076398f, 0.369713f, 0.150824f, 0.474545f, 0.555906f, 0.250670f, 0.327192f, 0.411329f, 0.124440f, -0.188655f, 0.204979f, -0.023961f, 0.183406f, 0.237534f, -0.021318f,
            457, -8, 0.000f, 0.000f, 0.113570f, 0.534240f, 0.163930f, -0.074874f, 0.364540f, 0.153677f, 0.473720f, 0.555330f, 0.249780f, 0.331563f, 0.393701f, 0.139249f, -0.188105f, 0.205554f, -0.025741f, 0.184028f, 0.236813f, -0.021200f,
            457, -7, 0.000f, 0.000f, 0.122860f, 0.519130f, 0.178670f, -0.068384f, 0.353045f, 0.162664f, 0.464890f, 0.508120f, 0.303340f, 0.319278f, 0.372278f, 0.165887f, -0.186741f, 0.209233f, -0.026011f, 0.186070f, 0.231866f, -0.020298f,
            457, -6, 0.000f, 0.000f, 0.130870f, 0.497970f, 0.201200f, -0.066313f, 0.340358f, 0.174899f, 0.459600f, 0.455090f, 0.344410f, 0.315833f, 0.342187f, 0.185875f, -0.185592f, 0.213012f, -0.024711f, 0.187668f, 0.227931f, -0.020629f,
            457, -5, 0.000f, 0.500f, 0.139734f, 0.470991f, 0.231970f, -0.065016f, 0.328173f, 0.186200f, 0.436281f, 0.393819f, 0.391870f, 0.310536f, 0.310435f, 0.202701f, -0.184186f, 0.217554f, -0.023205f, 0.189442f, 0.222379f, -0.020249f,
            457, -4, 0.000f, 0.000f, 0.146780f, 0.444080f, 0.270880f, -0.060846f, 0.321036f, 0.192356f, 0.371227f, 0.335779f, 0.440388f, 0.271978f, 0.300510f, 0.222546f, -0.182581f, 0.222714f, -0.021658f, 0.191138f, 0.215492f, -0.019035f,
            457, -3, 0.000f, -0.500f, 0.151496f, 0.405771f, 0.313710f, -0.054614f, 0.311211f, 0.199730f, 0.303667f, 0.264197f, 0.472707f, 0.243600f, 0.270267f, 0.238390f, -0.180242f, 0.229787f, -0.019077f, 0.193000f, 0.207639f, -0.017817f,
            457, -2, 0.500f, -0.500f, 0.128864f, 0.364357f, 0.373544f, -0.052392f, 0.298589f, 0.208513f, 0.213960f, 0.214549f, 0.486744f, 0.204508f, 0.253491f, 0.248115f, -0.177769f, 0.238294f, -0.017172f, 0.194105f, 0.198502f, -0.014549f,
            457, -1, 0.500f, -1.000f, 0.080349f, 0.376545f, 0.411357f, -0.053272f, 0.283952f, 0.216456f, 0.115149f, 0.183848f, 0.484935f, 0.166773f, 0.231165f, 0.253320f, -0.175538f, 0.245701f, -0.015657f, 0.194214f, 0.189642f, -0.010588f,
            457, 0, 0.500f, -1.000f, -0.007924f, 0.349752f, 0.456370f, -0.047448f, 0.300706f, 0.210511f, 0.016465f, 0.161165f, 0.463256f, 0.136464f, 0.199192f, 0.256608f, -0.175601f, 0.249402f, -0.015837f, 0.192529f, 0.185008f, -0.005652f,
            457, 1, 0.000f, -1.000f, 0.024221f, 0.255451f, 0.441321f, -0.017736f, 0.298886f, 0.194810f, -0.014379f, 0.068065f, 0.431304f, 0.137218f, 0.157263f, 0.265137f, -0.169580f, 0.271966f, -0.020845f, 0.194457f, 0.194210f, 0.005362f,
            457, 2, 0.000f, -1.000f, 0.053996f, 0.165426f, 0.401352f, 0.003181f, 0.278102f, 0.179685f, -0.001660f, -0.021605f, 0.381000f, 0.145694f, 0.130071f, 0.263396f, -0.169797f, 0.274640f, -0.021202f, 0.193170f, 0.196524f, 0.007555f,
            457, 3, 0.000f, -1.000f, 0.062373f, 0.079291f, 0.359680f, 0.002105f, 0.244493f, 0.176676f, 0.030449f, -0.091871f, 0.311973f, 0.152387f, 0.109711f, 0.256788f, -0.171150f, 0.274316f, -0.021773f, 0.192350f, 0.201955f, 0.007753f,
            457, 4, 0.500f, -1.000f, 0.051061f, 0.004213f, 0.306300f, -0.000335f, 0.212452f, 0.170619f, 0.076240f, -0.137692f, 0.231702f, 0.160836f, 0.088524f, 0.246513f, -0.177535f, 0.262656f, -0.020086f, 0.191054f, 0.207198f, 0.007499f,
            457, 5, 1.000f, -1.000f, 0.022683f, -0.061450f, 0.239924f, -0.010141f, 0.180450f, 0.170488f, 0.134083f, -0.154218f, 0.147408f, 0.170310f, 0.069142f, 0.233125f, -0.183491f, 0.247790f, -0.018466f, 0.189569f, 0.212695f, 0.006970f,
            457, 6, 1.000f, -0.500f, 0.033792f, -0.072638f, 0.156147f, -0.017852f, 0.175265f, 0.173225f, 0.195314f, -0.142863f, 0.065392f, 0.182723f, 0.048154f, 0.213391f, -0.184966f, 0.249374f, -0.018789f, 0.187967f, 0.219052f, 0.006290f,
            457, 7, 0.500f, -0.500f, -0.005167f, -0.069071f, 0.132614f, -0.027616f, 0.178992f, 0.181352f, 0.215000f, -0.096663f, 0.063677f, 0.188137f, 0.077730f, 0.229251f, -0.186856f, 0.248390f, -0.018935f, 0.186268f, 0.225989f, 0.005331f,
            457, 8, 0.000f, -0.500f, -0.020787f, -0.062119f, 0.085510f, -0.041205f, 0.169578f, 0.187068f, 0.210342f, -0.083964f, 0.069410f, 0.195615f, 0.093369f, 0.233378f, -0.188194f, 0.248212f, -0.019086f, 0.184659f, 0.232569f, 0.003970f,
            457, 9, 0.000f, 0.000f, -0.051610f, -0.065960f, 0.076710f, -0.053622f, 0.161154f, 0.189978f, 0.200020f, -0.078520f, 0.069020f, 0.199111f, 0.100543f, 0.231762f, -0.188159f, 0.251584f, -0.019809f, 0.183161f, 0.239258f, 0.002354f,
            457, 10, 0.000f, 0.000f, -0.074560f, -0.057360f, 0.060510f, -0.059937f, 0.159537f, 0.191491f, 0.188090f, -0.076030f, 0.069960f, 0.202857f, 0.106258f, 0.228398f, -0.188102f, 0.252913f, -0.020978f, 0.181606f, 0.246566f, 0.000392f,
            457, 11, 0.000f, 0.000f, -0.089063f, -0.050047f, 0.048747f, -0.063362f, 0.158298f, 0.191387f, 0.171540f, -0.069110f, 0.068570f, 0.206799f, 0.112307f, 0.224756f, -0.187836f, 0.253466f, -0.022478f, 0.179916f, 0.253789f, -0.001926f,
            457, 12, 0.000f, 0.000f, -0.101243f, -0.054727f, 0.046907f, -0.078582f, 0.149856f, 0.195388f, 0.158460f, -0.060030f, 0.071830f, 0.206691f, 0.121346f, 0.224559f, -0.188313f, 0.250852f, -0.023809f, 0.178405f, 0.258994f, -0.004302f,
            457, 13, 0.000f, 0.000f, -0.110263f, -0.041323f, 0.027693f, -0.085247f, 0.144191f, 0.199079f, 0.146890f, -0.054550f, 0.076290f, 0.208772f, 0.127268f, 0.223471f, -0.190304f, 0.241858f, -0.023885f, 0.177269f, 0.262370f, -0.006484f,
            457, 14, 0.000f, 0.000f, -0.080517f, -0.062707f, 0.051507f, -0.108800f, 0.129874f, 0.214378f, 0.138630f, -0.046800f, 0.082110f, 0.209898f, 0.135415f, 0.224476f, -0.193760f, 0.222433f, -0.019081f, 0.176183f, 0.264811f, -0.008428f,
            457, 15, 0.000f, 0.000f, -0.074730f, -0.068280f, 0.052980f, -0.130463f, 0.110175f, 0.224626f, 0.134810f, -0.042670f, 0.088240f, 0.214323f, 0.140954f, 0.224290f, -0.194152f, 0.207402f, -0.013658f, 0.175725f, 0.266186f, -0.010128f,
            457, 16, 0.000f, 0.000f, -0.059970f, -0.083420f, 0.074210f, -0.137291f, 0.104621f, 0.226120f, 0.144380f, -0.023710f, 0.084140f, 0.222457f, 0.154124f, 0.228460f, -0.193798f, 0.206073f, -0.012214f, 0.175881f, 0.266306f, -0.011061f,
            457, 17, 0.000f, 0.000f, -0.071010f, -0.076010f, 0.066540f, -0.145437f, 0.102166f, 0.231246f, 0.140980f, -0.017000f, 0.090790f, 0.226456f, 0.161542f, 0.229952f, -0.192984f, 0.201948f, -0.009734f, 0.176147f, 0.266366f, -0.012133f,
            457, 18, 0.000f, 0.000f, -0.087600f, -0.073550f, 0.058880f, -0.152794f, 0.098122f, 0.234074f, 0.139000f, -0.025830f, 0.106040f, 0.227563f, 0.161611f, 0.230828f, -0.191564f, 0.201272f, -0.007060f, 0.177917f, 0.264100f, -0.012392f,
            457, 19, 0.000f, 0.000f, -0.077440f, -0.094630f, 0.090210f, -0.154809f, 0.098717f, 0.235281f, 0.138460f, -0.030560f, 0.112920f, 0.227424f, 0.160345f, 0.232043f, -0.190326f, 0.204304f, -0.005299f, 0.180097f, 0.261102f, -0.012360f,
            457, 20, 0.000f, 0.000f, -0.082527f, -0.105483f, 0.103897f, -0.166974f, 0.098107f, 0.229731f, 0.129860f, -0.035540f, 0.113400f, 0.223460f, 0.153923f, 0.231266f, -0.189846f, 0.216729f, -0.006266f, 0.181680f, 0.258966f, -0.012342f,
            457, 21, 0.000f, 0.000f, -0.153200f, -0.089730f, 0.074260f, -0.193127f, 0.112804f, 0.221909f, 0.125630f, -0.035860f, 0.114930f, 0.222348f, 0.152348f, 0.232288f, -0.187125f, 0.239221f, -0.011053f, 0.182800f, 0.257365f, -0.011704f,
            457, 22, 0.000f, 0.000f, -0.079163f, -0.071097f, 0.035167f, -0.186711f, 0.096613f, 0.192397f, 0.119720f, -0.042080f, 0.116660f, 0.218020f, 0.146669f, 0.231813f, -0.180442f, 0.263227f, -0.013732f, 0.183525f, 0.256317f, -0.010905f,
            457, 23, 0.000f, 0.000f, -0.162090f, -0.106670f, 0.053700f, -0.219530f, 0.101091f, 0.187679f, 0.110980f, -0.041530f, 0.109450f, 0.217853f, 0.139712f, 0.228944f, -0.178269f, 0.269882f, -0.012561f, 0.183650f, 0.256066f, -0.010673f,
            457, 24, 0.000f, 0.000f, -0.094880f, -0.090360f, 0.082150f, -0.244237f, 0.093475f, 0.173318f, 0.101390f, -0.056910f, 0.109510f, 0.212250f, 0.125861f, 0.222886f, -0.177764f, 0.272045f, -0.011026f, 0.183771f, 0.255776f, -0.010428f,
            457, 25, 0.000f, 0.000f, -0.123830f, -0.070720f, 0.051200f, -0.276630f, 0.097999f, 0.163452f, 0.097309f, -0.063732f, 0.095644f, 0.206587f, 0.114702f, 0.217172f, -0.178152f, 0.270315f, -0.012326f, 0.183832f, 0.255623f, -0.010310f,
            457, 26, 0.000f, 0.000f, -0.150113f, -0.052327f, 0.027763f, -0.307933f, 0.097174f, 0.158747f, 0.039515f, -0.012314f, 0.027518f, 0.189492f, 0.082851f, 0.191835f, -0.182837f, 0.255544f, -0.013179f, 0.183007f, 0.257356f, -0.012201f,
            457, 27, 0.000f, 0.000f, -0.178777f, -0.057493f, 0.021887f, -0.339649f, 0.096208f, 0.143996f, 0.061569f, 0.023132f, 0.021461f, 0.216746f, 0.089362f, 0.194906f, -0.185424f, 0.245673f, -0.011450f, 0.183084f, 0.257218f, -0.012014f,
            457, 28, 0.000f, 0.000f, -0.175697f, -0.024087f, 0.006933f, -0.359422f, 0.106657f, 0.123405f, 0.061850f, 0.022880f, 0.023600f, 0.219576f, 0.089082f, 0.194742f, -0.183953f, 0.251592f, -0.012585f, 0.183217f, 0.256964f, -0.011700f,
            457, 29, 0.500f, 0.000f, -0.172349f, -0.013419f, 0.011497f, -0.375011f, 0.112297f, 0.098318f, 0.063600f, 0.023599f, 0.023218f, 0.220626f, 0.089288f, 0.195198f, -0.182554f, 0.256520f, -0.013256f, 0.183331f, 0.256733f, -0.011431f,
            457, 30, 0.000f, 0.000f, -0.170097f, -0.012417f, 0.010483f, -0.386717f, 0.107660f, 0.065908f, 0.066560f, 0.022740f, 0.029950f, 0.227654f, 0.092441f, 0.196503f, -0.182430f, 0.256933f, -0.013295f, 0.183373f, 0.256647f, -0.011343f,
            457, 31, 0.000f, 0.000f, -0.188060f, -0.014440f, 0.007170f, -0.402335f, 0.118206f, 0.037267f, 0.067930f, 0.021890f, 0.031870f, 0.231919f, 0.092216f, 0.195306f, -0.182338f, 0.257241f, -0.013321f, 0.183356f, 0.256679f, -0.011378f,
            457, 32, 0.000f, 0.000f, -0.206313f, -0.013857f, 0.002163f, -0.413886f, 0.131810f, 0.012601f, 0.068880f, 0.020960f, 0.032350f, 0.233829f, 0.092006f, 0.194503f, -0.182131f, 0.257917f, -0.013381f, 0.183315f, 0.256764f, -0.011476f,
            457, 33, 0.000f, 0.000f, -0.205603f, -0.014347f, -0.000857f, -0.413375f, 0.129864f, -0.022034f, 0.069470f, 0.020380f, 0.033770f, 0.237495f, 0.091746f, 0.192591f, -0.181853f, 0.258760f, -0.013547f, 0.183321f, 0.256692f, -0.012306f,
            457, 34, -0.500f, 0.000f, -0.205726f, -0.013070f, -0.001601f, -0.409957f, 0.129540f, -0.050248f, 0.068660f, 0.019895f, 0.037978f, 0.243475f, 0.091187f, 0.189327f, -0.181606f, 0.259218f, -0.013805f, 0.183453f, 0.256372f, -0.013739f,
            457, 35, 0.000f, 0.000f, -0.208630f, -0.014340f, 0.011800f, -0.398785f, 0.129080f, -0.075871f, 0.106952f, -0.039014f, 0.049368f, 0.251959f, 0.093876f, 0.190303f, -0.179570f, 0.264853f, -0.014233f, 0.184309f, 0.254586f, -0.013952f,
            457, 36, 0.000f, 0.000f, -0.271330f, -0.034940f, 0.041610f, -0.392354f, 0.134402f, -0.103617f, 0.111260f, -0.073860f, 0.052510f, 0.256120f, 0.076062f, 0.175344f, -0.179314f, 0.264710f, -0.014610f, 0.185275f, 0.252461f, -0.014363f,
            457, 37, 0.000f, 0.000f, -0.314440f, -0.013130f, 0.063370f, -0.385487f, 0.126241f, -0.136486f, 0.134080f, -0.121050f, 0.030740f, 0.261310f, 0.048956f, 0.146758f, -0.184424f, 0.245690f, -0.011609f, 0.186378f, 0.249919f, -0.014870f,
            457, 38, 0.000f, 0.000f, -0.393370f, 0.045000f, 0.079520f, -0.374415f, 0.127033f, -0.159908f, 0.131360f, -0.131710f, -0.006500f, 0.263018f, 0.028286f, 0.118469f, -0.186251f, 0.233405f, -0.006390f, 0.187284f, 0.248045f, -0.016048f,
            457, 39, 0.000f, 0.000f, -0.447755f, 0.120687f, 0.045296f, -0.345184f, 0.161584f, -0.183223f, 0.138470f, -0.133660f, 0.010580f, 0.274867f, 0.032280f, 0.121978f, -0.174850f, 0.273704f, -0.013801f, 0.188335f, 0.245329f, -0.016755f,
            457, 40, 0.000f, 0.000f, -0.504963f, 0.203090f, 0.070965f, -0.379528f, 0.164852f, -0.146333f, 0.110830f, -0.121960f, 0.057180f, 0.280918f, 0.037451f, 0.122047f, -0.175806f, 0.271606f, -0.014464f, 0.187668f, 0.247035f, -0.017608f,
            457, 41, 0.000f, -0.500f, -0.547111f, 0.296605f, 0.056999f, -0.402950f, 0.203601f, -0.130036f, 0.049526f, -0.103019f, 0.064990f, 0.258926f, 0.014337f, 0.095465f, -0.173800f, 0.274632f, -0.017194f, 0.188363f, 0.246448f, -0.019730f,
            457, 42, 0.000f, 0.000f, -0.573950f, 0.373390f, 0.009210f, -0.409270f, 0.245994f, -0.135929f, 0.024260f, -0.090430f, 0.071420f, 0.246558f, 0.004971f, 0.077060f, -0.172745f, 0.276563f, -0.020127f, 0.188039f, 0.247489f, -0.022363f,
            457, 43, 0.000f, 0.500f, -0.574701f, 0.461354f, -0.036720f, -0.410232f, 0.296224f, -0.137202f, 0.040545f, -0.100594f, 0.058970f, 0.258064f, 0.005061f, 0.067455f, -0.172390f, 0.276957f, -0.021667f, 0.188005f, 0.247127f, -0.025389f,
            457, 44, 0.000f, 0.000f, -0.570680f, 0.515170f, -0.072120f, -0.403849f, 0.335155f, -0.136745f, 0.059080f, -0.107930f, 0.068140f, 0.273167f, 0.004177f, 0.055962f, -0.170364f, 0.279324f, -0.024245f, 0.189123f, 0.244422f, -0.029732f,
            457, 45, 0.500f, 0.000f, -0.541990f, 0.567165f, -0.150020f, -0.397421f, 0.359114f, -0.134892f, 0.059420f, -0.104461f, 0.086924f, 0.274337f, 0.002096f, 0.055212f, -0.168142f, 0.281763f, -0.026556f, 0.190408f, 0.241015f, -0.034219f,
            457, 46, 0.000f, 0.000f, -0.522500f, 0.598340f, -0.188500f, -0.384423f, 0.393315f, -0.130933f, 0.072030f, -0.094850f, 0.124650f, 0.280913f, -0.000067f, 0.047620f, -0.166547f, 0.283651f, -0.027046f, 0.191298f, 0.238472f, -0.037191f,
            457, 47, 0.000f, 0.000f, -0.517170f, 0.623330f, -0.182210f, -0.366242f, 0.427679f, -0.124282f, 0.080850f, -0.103760f, 0.116820f, 0.286918f, 0.000342f, 0.044376f, -0.165985f, 0.284603f, -0.025716f, 0.191647f, 0.237471f, -0.038195f,
            457, 48, -0.500f, 0.000f, -0.471720f, 0.663745f, -0.196306f, -0.339527f, 0.463930f, -0.112561f, 0.078330f, -0.111211f, 0.099451f, 0.287569f, -0.004688f, 0.040959f, -0.164700f, 0.286686f, -0.021408f, 0.193152f, 0.234241f, -0.037289f,
            457, 49, 0.000f, 0.000f, -0.516750f, 0.614270f, -0.216460f, -0.339937f, 0.464676f, -0.112666f, 0.107210f, -0.113900f, 0.106680f, 0.301628f, 0.003703f, 0.023489f, -0.167423f, 0.282909f, -0.026131f, 0.190041f, 0.239398f, -0.040706f,
            610, -12, 0.000f, 0.000f, 0.014237f, 0.644305f, 0.155942f, -0.078692f, 0.411803f, 0.114452f, 0.284490f, 0.660720f, 0.241920f, 0.240616f, 0.447736f, 0.135795f, -0.191274f, 0.222982f, -0.033739f, 0.181247f, 0.231270f, -0.011657f,
            610, -11, 0.000f, 0.000f, 0.020110f, 0.623620f, 0.173120f, -0.082695f, 0.396690f, 0.124663f, 0.315120f, 0.639950f, 0.261380f, 0.266994f, 0.439058f, 0.135381f, -0.191251f, 0.209806f, -0.028891f, 0.181565f, 0.232534f, -0.013529f,
            610, -10, 0.000f, 0.000f, 0.090970f, 0.567280f, 0.171490f, -0.081915f, 0.384535f, 0.137882f, 0.397720f, 0.582450f, 0.285020f, 0.292355f, 0.433876f, 0.125730f, -0.189537f, 0.203402f, -0.023043f, 0.182756f, 0.235158f, -0.017880f,
            610, -9, 0.000f, 0.000f, 0.114300f, 0.530690f, 0.167370f, -0.084858f, 0.374163f, 0.151562f, 0.462100f, 0.567050f, 0.249270f, 0.315179f, 0.418099f, 0.127709f, -0.188836f, 0.204679f, -0.023802f, 0.183203f, 0.237633f, -0.021083f,
            610, -8, 0.000f, 0.000f, 0.126850f, 0.499860f, 0.165210f, -0.086409f, 0.362287f, 0.162263f, 0.464840f, 0.564120f, 0.249990f, 0.328519f, 0.399673f, 0.136309f, -0.188374f, 0.205162f, -0.025363f, 0.183752f, 0.236884f, -0.020747f,
            610, -7, 0.000f, 0.000f, 0.137980f, 0.483170f, 0.180660f, -0.081187f, 0.355742f, 0.168723f, 0.463480f, 0.512120f, 0.302200f, 0.319484f, 0.377568f, 0.161806f, -0.187088f, 0.208903f, -0.024957f, 0.185682f, 0.232489f, -0.020330f,
            610, -6, 0.000f, 0.000f, 0.146790f, 0.461230f, 0.202920f, -0.076677f, 0.343273f, 0.179185f, 0.458900f, 0.460660f, 0.342370f, 0.316616f, 0.349129f, 0.181542f, -0.185995f, 0.212483f, -0.023872f, 0.187220f, 0.228747f, -0.020669f,
            610, -5, 0.000f, 0.500f, 0.156877f, 0.433892f, 0.232350f, -0.073192f, 0.337471f, 0.185596f, 0.440187f, 0.400535f, 0.387355f, 0.321079f, 0.316725f, 0.194053f, -0.184702f, 0.216730f, -0.022432f, 0.188888f, 0.223710f, -0.020481f,
            610, -4, 0.000f, 0.000f, 0.165030f, 0.406380f, 0.270750f, -0.061694f, 0.324608f, 0.191227f, 0.374872f, 0.338450f, 0.438443f, 0.281584f, 0.303911f, 0.217867f, -0.183131f, 0.221846f, -0.020862f, 0.190623f, 0.216871f, -0.019356f,
            610, -3, 0.000f, -0.500f, 0.150172f, 0.367564f, 0.333730f, -0.059808f, 0.316837f, 0.200503f, 0.307599f, 0.267013f, 0.471608f, 0.251146f, 0.271821f, 0.236365f, -0.180854f, 0.228862f, -0.018351f, 0.192513f, 0.208995f, -0.018075f,
            610, -2, 0.000f, -0.500f, 0.128146f, 0.342145f, 0.378640f, -0.056416f, 0.308774f, 0.207649f, 0.221631f, 0.212309f, 0.489671f, 0.218098f, 0.240586f, 0.249385f, -0.178473f, 0.237302f, -0.016588f, 0.193663f, 0.200100f, -0.014979f,
            610, -1, 0.000f, -0.500f, 0.085565f, 0.352072f, 0.416270f, -0.066182f, 0.299550f, 0.219728f, 0.124130f, 0.177322f, 0.489143f, 0.183884f, 0.208207f, 0.256710f, -0.176202f, 0.244657f, -0.015157f, 0.193934f, 0.191115f, -0.011117f,
            610, 0, 0.500f, -0.500f, -0.001858f, 0.347623f, 0.456426f, -0.049345f, 0.297786f, 0.212140f, 0.025333f, 0.157097f, 0.465528f, 0.149495f, 0.175925f, 0.258698f, -0.176180f, 0.248483f, -0.015392f, 0.192355f, 0.186252f, -0.006219f,
            610, 1, 0.000f, -0.500f, 0.026099f, 0.251411f, 0.442656f, -0.019993f, 0.294641f, 0.196849f, -0.006385f, 0.063123f, 0.435638f, 0.148779f, 0.130195f, 0.262505f, -0.170058f, 0.271632f, -0.020498f, 0.194448f, 0.195632f, 0.006074f,
            610, 2, 0.000f, -1.000f, 0.051553f, 0.160073f, 0.402403f, 0.001263f, 0.274263f, 0.181391f, 0.008814f, -0.026056f, 0.385753f, 0.151016f, 0.126268f, 0.262768f, -0.169993f, 0.274612f, -0.020994f, 0.193026f, 0.196775f, 0.007056f,
            610, 3, -0.500f, -1.000f, 0.061411f, 0.072164f, 0.360185f, -0.008435f, 0.242028f, 0.185021f, 0.041906f, -0.096429f, 0.317459f, 0.163757f, 0.103236f, 0.255527f, -0.171739f, 0.273648f, -0.021426f, 0.191912f, 0.201481f, 0.007173f,
            610, 4, 0.000f, -1.000f, 0.058676f, -0.005426f, 0.295009f, -0.010539f, 0.209585f, 0.179277f, 0.082707f, -0.142525f, 0.234285f, 0.175855f, 0.080596f, 0.243770f, -0.178941f, 0.259380f, -0.019343f, 0.190568f, 0.206255f, 0.006878f,
            610, 5, 0.500f, -1.000f, 0.041232f, -0.063592f, 0.214860f, -0.006013f, 0.180863f, 0.165622f, 0.133192f, -0.160032f, 0.145726f, 0.190286f, 0.060090f, 0.228408f, -0.182691f, 0.252754f, -0.018511f, 0.189042f, 0.211101f, 0.006330f,
            610, 6, 0.500f, -0.500f, 0.022167f, -0.091014f, 0.129752f, -0.020838f, 0.156320f, 0.167048f, 0.187824f, -0.145405f, 0.059036f, 0.207180f, 0.043349f, 0.209191f, -0.184931f, 0.251120f, -0.018357f, 0.187524f, 0.217475f, 0.005676f,
            610, 7, 0.500f, 0.000f, 0.010510f, -0.072884f, 0.098517f, -0.029991f, 0.164745f, 0.177930f, 0.217067f, -0.103897f, 0.029362f, 0.214989f, 0.054713f, 0.212086f, -0.187008f, 0.249263f, -0.018262f, 0.185903f, 0.222829f, 0.004684f,
            610, 8, 0.000f, 0.000f, -0.013248f, -0.058062f, 0.047173f, -0.034800f, 0.158752f, 0.177334f, 0.204540f, -0.086790f, 0.022990f, 0.222420f, 0.063116f, 0.212088f, -0.187771f, 0.251054f, -0.018546f, 0.184515f, 0.227962f, 0.003489f,
            610, 9, 0.000f, 0.000f, -0.046300f, -0.054840f, 0.029710f, -0.039905f, 0.152787f, 0.175534f, 0.194410f, -0.086670f, 0.021190f, 0.224216f, 0.066295f, 0.206292f, -0.187625f, 0.253177f, -0.020397f, 0.183263f, 0.235787f, 0.002038f,
            610, 10, 0.000f, 0.000f, -0.066630f, -0.048860f, 0.013620f, -0.047439f, 0.145461f, 0.175748f, 0.175290f, -0.075070f, 0.022160f, 0.237950f, 0.078466f, 0.198369f, -0.188089f, 0.251404f, -0.022450f, 0.181033f, 0.249618f, -0.000608f,
            610, 11, 0.000f, 0.000f, -0.074170f, -0.056110f, 0.010430f, -0.055647f, 0.134366f, 0.177134f, 0.166770f, -0.063920f, 0.024790f, 0.248995f, 0.089230f, 0.193116f, -0.189656f, 0.245283f, -0.022935f, 0.178849f, 0.258083f, -0.003589f,
            610, 12, 0.000f, 0.000f, -0.081650f, -0.060810f, 0.011420f, -0.055768f, 0.128782f, 0.178151f, 0.158490f, -0.055080f, 0.027260f, 0.257095f, 0.096320f, 0.188209f, -0.191404f, 0.237265f, -0.022156f, 0.177111f, 0.263161f, -0.006447f,
            610, 13, 0.000f, 0.000f, -0.088550f, -0.066730f, 0.015430f, -0.058131f, 0.122000f, 0.182374f, 0.150800f, -0.051200f, 0.030410f, 0.258600f, 0.099782f, 0.185758f, -0.192953f, 0.227779f, -0.019919f, 0.176091f, 0.265670f, -0.008658f,
            610, 14, 0.000f, 0.000f, -0.094880f, -0.076410f, 0.020370f, -0.059897f, 0.112031f, 0.186745f, 0.143150f, -0.050560f, 0.034690f, 0.257440f, 0.101246f, 0.184498f, -0.193756f, 0.217603f, -0.016294f, 0.175722f, 0.266769f, -0.010563f,
            610, 15, 0.000f, 0.000f, -0.101560f, -0.083470f, 0.025680f, -0.062831f, 0.103601f, 0.192770f, 0.135500f, -0.047640f, 0.037500f, 0.261448f, 0.101229f, 0.180764f, -0.193649f, 0.208591f, -0.012541f, 0.175600f, 0.267260f, -0.012079f,
            610, 16, 0.000f, 0.000f, -0.118400f, -0.072910f, 0.021360f, -0.066528f, 0.100298f, 0.199468f, 0.128150f, -0.046850f, 0.040370f, 0.260434f, 0.100067f, 0.179890f, -0.192861f, 0.203127f, -0.009708f, 0.176028f, 0.266828f, -0.012959f,
            610, 17, 0.000f, 0.000f, -0.113060f, -0.079620f, 0.024160f, -0.068915f, 0.095627f, 0.202357f, 0.118740f, -0.047520f, 0.039000f, 0.260977f, 0.093847f, 0.174401f, -0.191912f, 0.200660f, -0.007711f, 0.176735f, 0.265980f, -0.013743f,
            610, 18, 0.000f, 0.000f, -0.127213f, -0.070992f, 0.016552f, -0.070437f, 0.091409f, 0.203145f, 0.109830f, -0.038630f, 0.031530f, 0.262044f, 0.088328f, 0.170318f, -0.190926f, 0.201064f, -0.006012f, 0.177966f, 0.264346f, -0.014271f,
            610, 19, 0.000f, 0.000f, -0.144640f, -0.053920f, 0.008170f, -0.075561f, 0.089880f, 0.205563f, 0.095440f, -0.029800f, 0.017440f, 0.267361f, 0.072386f, 0.153640f, -0.189894f, 0.204190f, -0.004555f, 0.179602f, 0.262090f, -0.014987f,
            610, 20, 0.000f, 0.000f, -0.142280f, -0.075300f, 0.020140f, -0.082272f, 0.086658f, 0.206105f, 0.081290f, -0.019940f, 0.013020f, 0.269156f, 0.060590f, 0.142521f, -0.189085f, 0.208570f, -0.003697f, 0.181249f, 0.259802f, -0.014678f,
            610, 21, 0.000f, 0.000f, -0.140140f, -0.090310f, 0.032810f, -0.083518f, 0.087142f, 0.205202f, 0.074790f, -0.036250f, 0.013060f, 0.271201f, 0.047481f, 0.126908f, -0.188658f, 0.212441f, -0.003447f, 0.182313f, 0.258369f, -0.013625f,
            610, 22, 0.000f, 0.000f, -0.138190f, -0.099760f, 0.035750f, -0.086644f, 0.082185f, 0.205024f, 0.052730f, -0.032190f, 0.002090f, 0.271087f, 0.025511f, 0.088924f, -0.188354f, 0.211380f, -0.002948f, 0.182741f, 0.257792f, -0.012883f,
            610, 23, 0.000f, 0.000f, -0.153380f, -0.109420f, 0.050610f, -0.099963f, 0.087164f, 0.201989f, 0.050430f, -0.047470f, 0.006810f, 0.271311f, 0.020420f, 0.078586f, -0.188404f, 0.225380f, -0.006249f, 0.183046f, 0.257298f, -0.012093f,
            610, 24, 0.000f, 0.000f, -0.213513f, -0.099952f, 0.064202f, -0.126060f, 0.102409f, 0.189964f, 0.049370f, -0.044260f, 0.001590f, 0.270457f, 0.019265f, 0.076654f, -0.180405f, 0.263305f, -0.013623f, 0.183078f, 0.257232f, -0.012009f,
            610, 25, 0.000f, 0.000f, -0.221443f, -0.098572f, 0.058652f, -0.132416f, 0.100303f, 0.188795f, 0.041590f, -0.047480f, -0.003250f, 0.268955f, 0.011511f, 0.054844f, -0.179869f, 0.264940f, -0.013520f, 0.183148f, 0.257100f, -0.011849f,
            610, 26, 0.000f, 0.000f, -0.149907f, -0.104752f, 0.018808f, -0.163313f, 0.088879f, 0.182337f, 0.036170f, -0.061820f, -0.001800f, 0.266947f, 0.004573f, 0.027922f, -0.179129f, 0.267199f, -0.013214f, 0.183331f, 0.256734f, -0.011419f,
            610, 27, 0.000f, 0.000f, -0.194822f, -0.096712f, 0.000767f, -0.195343f, 0.085582f, 0.177354f, 0.048890f, -0.058400f, -0.001420f, 0.281611f, 0.006874f, -0.012801f, -0.178357f, 0.269624f, -0.012722f, 0.183293f, 0.256788f, -0.011805f,
            610, 28, 0.000f, 0.000f, -0.126377f, -0.101252f, 0.022198f, -0.223810f, 0.082023f, 0.168252f, 0.058530f, -0.065880f, 0.000300f, 0.286703f, 0.009272f, -0.028657f, -0.178089f, 0.270431f, -0.012581f, 0.183381f, 0.256598f, -0.011954f,
            610, 29, 0.000f, 0.000f, -0.153200f, -0.109460f, 0.018920f, -0.252460f, 0.079921f, 0.155656f, 0.069910f, -0.054780f, -0.004160f, 0.295651f, 0.016466f, -0.054305f, -0.177944f, 0.270832f, -0.012538f, 0.183298f, 0.256774f, -0.012430f,
            610, 30, 0.000f, 0.000f, -0.169072f, -0.115393f, 0.021278f, -0.278063f, 0.079868f, 0.141314f, 0.072620f, -0.063840f, -0.003070f, 0.295120f, 0.016010f, -0.054714f, -0.177826f, 0.271171f, -0.012453f, 0.183428f, 0.256528f, -0.012282f,
            610, 31, 0.000f, 0.000f, -0.110937f, -0.083442f, 0.060272f, -0.298996f, 0.076176f, 0.120023f, 0.072050f, -0.054070f, -0.004780f, 0.296409f, 0.017783f, -0.060005f, -0.177770f, 0.271475f, -0.012080f, 0.183376f, 0.256644f, -0.012117f,
            610, 32, 0.000f, 0.000f, -0.120070f, -0.087540f, 0.042800f, -0.301078f, 0.074632f, 0.115948f, 0.080540f, -0.058690f, -0.004390f, 0.298130f, 0.021681f, -0.073272f, -0.177799f, 0.271529f, -0.011811f, 0.183416f, 0.256569f, -0.011687f,
            610, 33, 0.000f, 0.000f, -0.105490f, -0.061340f, 0.023470f, -0.308561f, 0.070116f, 0.100255f, 0.074300f, -0.053540f, -0.005640f, 0.292973f, 0.020592f, -0.078002f, -0.177750f, 0.271845f, -0.011471f, 0.183382f, 0.256637f, -0.011691f,
            610, 34, 0.000f, 0.000f, -0.126268f, -0.079792f, 0.005857f, -0.316760f, 0.067896f, 0.085328f, 0.073320f, -0.053180f, -0.006010f, 0.290178f, 0.020960f, -0.083633f, -0.177752f, 0.271900f, -0.011356f, 0.183395f, 0.256608f, -0.011578f,
            610, 35, 0.000f, 0.000f, -0.126168f, -0.079002f, 0.084773f, -0.331334f, 0.068616f, 0.061748f, 0.072360f, -0.052890f, -0.006400f, 0.287254f, 0.021410f, -0.089162f, -0.177747f, 0.272096f, -0.011023f, 0.183409f, 0.256574f, -0.011453f,
            610, 36, 0.000f, 0.000f, -0.125998f, -0.078262f, 0.086233f, -0.331454f, 0.068746f, 0.061922f, 0.071430f, -0.052600f, -0.006790f, 0.284203f, 0.021961f, -0.094641f, -0.177762f, 0.272138f, -0.010871f, 0.183424f, 0.256540f, -0.011330f,
            610, 37, 0.000f, 0.000f, -0.121570f, -0.072500f, 0.069820f, -0.332607f, 0.067906f, 0.057014f, 0.073600f, -0.053670f, -0.006690f, 0.283153f, 0.023249f, -0.100074f, -0.177789f, 0.272252f, -0.010535f, 0.183586f, 0.256181f, -0.010890f,
            610, 38, 0.000f, 0.000f, -0.118670f, -0.067960f, 0.051890f, -0.332999f, 0.067904f, 0.056182f, 0.074830f, -0.054750f, -0.006710f, 0.281184f, 0.024231f, -0.105347f, -0.177808f, 0.272287f, -0.010389f, 0.183735f, 0.255837f, -0.010548f,
            610, 39, 0.000f, 0.000f, -0.131410f, -0.089900f, 0.034270f, -0.331298f, 0.065438f, 0.052418f, 0.080390f, -0.060840f, -0.006320f, 0.281030f, 0.025781f, -0.110194f, -0.177812f, 0.272296f, -0.010355f, 0.183953f, 0.255303f, -0.010093f,
            610, 40, 0.000f, 0.000f, -0.104540f, -0.047830f, 0.015970f, -0.330436f, 0.063429f, 0.047705f, 0.085750f, -0.062030f, -0.006460f, 0.281977f, 0.028220f, -0.115545f, -0.177817f, 0.272304f, -0.010323f, 0.184131f, 0.254842f, -0.009746f,
            610, 41, 0.000f, 0.000f, -0.117160f, -0.045630f, 0.057580f, -0.342228f, 0.067987f, 0.028424f, 0.091550f, -0.063360f, -0.006670f, 0.283214f, 0.030659f, -0.120577f, -0.177803f, 0.272313f, -0.010361f, 0.184364f, 0.254218f, -0.009337f,
            610, 42, 0.000f, 0.000f, -0.109200f, -0.042820f, 0.059400f, -0.336669f, 0.062098f, 0.018600f, 0.097610f, -0.065190f, -0.006770f, 0.284339f, 0.032676f, -0.125530f, -0.177748f, 0.272296f, -0.010551f, 0.184761f, 0.253161f, -0.008932f,
            610, 43, 0.000f, 0.000f, -0.102130f, -0.040660f, 0.060950f, -0.331899f, 0.056517f, 0.014290f, 0.102890f, -0.067190f, -0.006900f, 0.284805f, 0.034124f, -0.130156f, -0.178191f, 0.271087f, -0.010647f, 0.185225f, 0.251871f, -0.008523f,
            610, 44, 0.000f, 0.000f, -0.095830f, -0.040040f, 0.062040f, -0.326602f, 0.050907f, 0.008306f, 0.107980f, -0.069230f, -0.006910f, 0.284788f, 0.035295f, -0.134828f, -0.178545f, 0.270006f, -0.010755f, 0.185735f, 0.250393f, -0.008155f,
            610, 45, 0.000f, 0.000f, -0.095160f, -0.044580f, 0.068550f, -0.322840f, 0.047707f, 0.004836f, 0.108240f, -0.075510f, -0.000380f, 0.273997f, 0.031771f, -0.140254f, -0.178587f, 0.269593f, -0.010864f, 0.186423f, 0.248268f, -0.007648f,
        };
        Quaternion[] p4n8Sv; Transform[] p4n8Tf; bool p4n8Dirty; bool p4n8Init; string p4n8Path; bool p4n8DbgRead; string p4n8Dbg;
        void P4N8Restore125() { if (!p4n8Dirty) return; for (int i = 0; i < p4n8Tf.Length; i++) if (p4n8Tf[i]) p4n8Tf[i].localRotation = p4n8Sv[i]; p4n8Dirty = false; HandsFromBones(); }
        static Transform P4N8Find(Transform t, string nm) { if (t.name == nm) return t; for (int i = 0; i < t.childCount; i++) { var r = P4N8Find(t.GetChild(i), nm); if (r) return r; } return null; }
        void P4N8Arms125() {
            if (!lUA || !lLA || !lH || !rUA || !rLA || !rH || animator == null) return;
            if (!P4N7InWindow(out int lat, out int k, out int KB)) return;
            int row = -1; for (int i = 0; i < p4n8T.Length; i += 22) if ((int)p4n8T[i] == lat && (int)p4n8T[i + 1] == k) { row = i; break; } if (row < 0) return;
            Transform C = chest ? chest : B(HumanBodyBones.Chest); if (!C) return;
            if (p4n8Tf == null) { p4n8Tf = new[] { lUA.parent, lUA, lLA, lH, rUA.parent, rUA, rLA, rH, C, P4N8Find(animator.transform, "forearm_twist_L"), P4N8Find(animator.transform, "forearm_twist_R") }; p4n8Sv = new Quaternion[11]; }
            if (!p4n8Dirty) { for (int i = 0; i < 11; i++) if (p4n8Tf[i]) p4n8Sv[i] = p4n8Tf[i].localRotation; p4n8Dirty = true; }
            float pitch = p4n8T[row + 2], roll = p4n8T[row + 3];
            if (Mathf.Abs(pitch) > 1e-4f || Mathf.Abs(roll) > 1e-4f) C.localRotation = Quaternion.Euler(pitch, 0f, roll) * C.localRotation;   /* same Chest-local Euler as p4N7 (feas rot model); head rides the chest as feas Gate H assumes */
            Vector3 V(int o) => new Vector3(p4n8T[row + o], p4n8T[row + o + 1], p4n8T[row + o + 2]);
            void Side(Transform ua, Transform la, Transform h, Vector3 wc, Vector3 ec, Vector3 sc, Transform tw) {
                Quaternion hq = h.rotation; Quaternion rel0 = Quaternion.Inverse(la.rotation) * hq; Transform cl = ua.parent; Vector3 S = C.TransformPoint(sc);
                if (cl && cl != C) { Vector3 a0 = ua.position - cl.position, a1 = S - cl.position; if (a0.sqrMagnitude > 1e-8f && a1.sqrMagnitude > 1e-8f) cl.rotation = Quaternion.FromToRotation(a0, a1) * cl.rotation; }
                Vector3 E = C.TransformPoint(ec), T = C.TransformPoint(wc);
                ua.rotation = Quaternion.FromToRotation(la.position - ua.position, E - ua.position) * ua.rotation;
                la.rotation = Quaternion.FromToRotation(h.position - la.position, T - la.position) * la.rotation;
                h.rotation = hq;
                /* p4N8 twist share: roll added by the override (about ForeArm->hand axis, hand position invariant) split foreK=0.5 ForeArm / rest on forearm_twist */
                Vector3 axL = h.localPosition.sqrMagnitude > 1e-10f ? h.localPosition.normalized : Vector3.up;
                Quaternion dq = Quaternion.Inverse(rel0) * (Quaternion.Inverse(la.rotation) * hq); if (dq.w < 0f) { dq.x = -dq.x; dq.y = -dq.y; dq.z = -dq.z; dq.w = -dq.w; }
                float tot = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(dq.x, dq.y, dq.z), axL), dq.w) * Mathf.Rad2Deg;
                if (Mathf.Abs(tot) > 0.01f) { la.rotation = la.rotation * Quaternion.AngleAxis(0.5f * tot, axL); h.rotation = hq;
                    if (tw) { Vector3 axT = tw.parent == la ? Quaternion.Inverse(tw.localRotation) * axL : axL; tw.localRotation = tw.localRotation * Quaternion.AngleAxis(0.5f * tot, axT); } }
            }
            Side(lUA, lLA, lH, V(4), V(7), V(16), p4n8Tf[9]); Side(rUA, rLA, rH, V(10), V(13), V(19), p4n8Tf[10]); HandsFromBones(); if (correctives) correctives.Apply();   /* stateless blendshapes from the p4N8 pose */
            if (!p4n8DbgRead) { p4n8DbgRead = true; p4n8Dbg = System.Environment.GetEnvironmentVariable("SKIVIEW_ARMDBG125"); }
            string ap = p4n8Dbg; if (string.IsNullOrEmpty(ap)) return;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (!p4n8Init) { p4n8Init = true; p4n8Path = ap + ".p4n8.csv"; System.IO.File.WriteAllText(p4n8Path, "pass,frame,cap,latch,k,dt,shL_err_mm,shR_err_mm,handL_err_mm,elbL_err_mm,handR_err_mm,elbR_err_mm,flexL,flexR\n"); }
            System.IO.File.AppendAllText(p4n8Path, string.Format(ci, "{0},{1},{2},{3},{4},{5:0.0000},{6:0.0000},{7:0.0000},{8:0.0000},{9:0.0000},{10:0.0000},{11:0.0000},{12:0.000},{13:0.000}\n",
                passId125, frameIdx125, capIdx125, lat, k, driveDt, (C.InverseTransformPoint(lUA.position) - V(16)).magnitude * 1000f, (C.InverseTransformPoint(rUA.position) - V(19)).magnitude * 1000f,
                (C.InverseTransformPoint(lH.position) - V(4)).magnitude * 1000f, (C.InverseTransformPoint(lLA.position) - V(7)).magnitude * 1000f, (C.InverseTransformPoint(rH.position) - V(10)).magnitude * 1000f, (C.InverseTransformPoint(rLA.position) - V(13)).magnitude * 1000f,
                180f - Vector3.Angle(lUA.position - lLA.position, lH.position - lLA.position), 180f - Vector3.Angle(rUA.position - rLA.position, rH.position - rLA.position)));
        }
        int p4n7Pass = -1; bool p4n7Init; string p4n7Path;

        /* p4N7 Bug A: deterministic by capIdx — entire k=-12..KB, no stateful latch / no k<1 dead-code. */
        bool P4N7Active125() { int a,b,c; return P4N7InWindow(out a, out b, out c); }
        /* Advance rendered-frame counters BEFORE p4N7 apply so capIdx matches this Drive (FinalLimit used to run first). */
        void P4N7Advance125() {
            if (!(driveDt > 0f)) return;
            if (p4n7AdvDone) return; p4n7AdvDone = true;
            pp4k3 = finPrevEL125; ua4Prev = ua4Cur; frameIdx125++; if (!float.IsNaN(ballTau)) capIdx125++;
            if (finInit125) { finPrevL125 = finCurL125; finPrevR125 = finCurR125; finPrevSL125 = finCurSL125; finPrevSR125 = finCurSR125; finPrevEL125 = finCurEL125; finPrevER125 = finCurER125; }
        }
        bool p4n7AdvDone;
        bool P4N7InWindow(out int lat, out int k, out int KB) {
            lat = -1; k = 0; KB = 0;
            int cp = capIdx125;
            if (cp >= 292 && cp <= 351) { lat = 304; KB = 47; k = cp - lat; return true; }   /* B2: 292..351 */
            if (cp >= 445 && cp <= 506) { lat = 457; KB = 49; k = cp - lat; return true; }   /* B4: 445..506 */
            if (cp >= 598 && cp <= 655) { lat = 610; KB = 45; k = cp - lat; return true; }   /* B6: 598..655 */
            return false;
        }

        int P4N7Row(int lat, int k) {
            const int STR = 18;
            for (int i = 0; i < p4n7T.Length; i += STR) if ((int)p4n7T[i] == lat && (int)p4n7T[i + 1] == k) return i;
            return -1;
        }

        /* Bug B: NEVER touch Hips. Chest-only Euler matches feas_p4N7 rot(pitch,roll) about piv; legs.bin == nb3. */
        void P4N7Lean125() {
            if (!P4N7InWindow(out int lat, out int k, out int _discard)) return;
            int row = P4N7Row(lat, k); if (row < 0) return;
            Transform C = chest ? chest : (animator ? B(HumanBodyBones.Chest) : null); if (!C) return;
            float pitch = p4n7T[row + 2], roll = p4n7T[row + 3];
            if (Mathf.Abs(pitch) > 1e-4f || Mathf.Abs(roll) > 1e-4f)
                C.localRotation = Quaternion.Euler(pitch, 0f, roll) * C.localRotation;
        }

        void P4N7Arms125() {
            if (!lUA || !lLA || !lH || !rUA || !rLA || !rH || animator == null) return;
            if (!P4N7InWindow(out int lat, out int k, out int KB)) return;
            int row = P4N7Row(lat, k); if (row < 0) return;
            Transform C = chest ? chest : B(HumanBodyBones.Chest); if (!C) return;
            Vector3 lwc = new Vector3(p4n7T[row + 4], p4n7T[row + 5], p4n7T[row + 6]);
            Vector3 lec = new Vector3(p4n7T[row + 7], p4n7T[row + 8], p4n7T[row + 9]);
            Vector3 rwc = new Vector3(p4n7T[row + 10], p4n7T[row + 11], p4n7T[row + 12]);
            Vector3 rec = new Vector3(p4n7T[row + 13], p4n7T[row + 14], p4n7T[row + 15]);
            void ApplySide(Transform ua, Transform la, Transform h, Vector3 wc, Vector3 ec) {
                Vector3 T = C.TransformPoint(wc); Vector3 Egoal = C.TransformPoint(ec);
                Vector3 s = ua.position; float a = (la.position - s).magnitude, b = (h.position - la.position).magnitude;
                Vector3 st = T - s; float D = Mathf.Min(st.magnitude, a + b - 1e-4f); if (D < 1e-5f) return;
                Vector3 ax = st.normalized; float x = (a * a - b * b + D * D) / (2f * D); float rr = Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
                Vector3 d = (Egoal - s); Vector3 pp = d - ax * Vector3.Dot(d, ax);
                if (pp.sqrMagnitude < 1e-10f) { pp = (la.position - s) - ax * Vector3.Dot(la.position - s, ax); }
                if (pp.sqrMagnitude < 1e-10f) return; pp.Normalize();
                Vector3 E = s + ax * x + pp * rr;
                Quaternion hq = h.rotation;
                ua.rotation = Quaternion.FromToRotation(la.position - s, E - s) * ua.rotation;
                la.rotation = Quaternion.FromToRotation(h.position - la.position, T - la.position) * la.rotation;
                h.rotation = hq;
            }
            ApplySide(lUA, lLA, lH, lwc, lec);
            ApplySide(rUA, rLA, rH, rwc, rec);
            HandsFromBones();
            string ap = System.Environment.GetEnvironmentVariable("SKIVIEW_ARMDBG125");
            if (string.IsNullOrEmpty(ap)) return;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (!p4n7Init) { p4n7Init = true; p4n7Path = ap + ".p4n7.csv"; System.IO.File.WriteAllText(p4n7Path, "pass,frame,cap,latch,k,pitch,roll,handL_err_mm,elbL_err_mm,handR_err_mm,elbR_err_mm,flexL,flexR\n"); }
            Vector3 hl = C.InverseTransformPoint(lH.position), el = C.InverseTransformPoint(lLA.position);
            Vector3 hr = C.InverseTransformPoint(rH.position), er = C.InverseTransformPoint(rLA.position);
            float fL = 180f - Vector3.Angle(lUA.position - lLA.position, lH.position - lLA.position);
            float fR = 180f - Vector3.Angle(rUA.position - rLA.position, rH.position - rLA.position);
            System.IO.File.AppendAllText(p4n7Path, string.Format(ci, "{0},{1},{2},{3},{4},{5:0.000},{6:0.000},{7:0.000},{8:0.000},{9:0.000},{10:0.000},{11:0.00},{12:0.00}\n",
                passId125, frameIdx125, capIdx125, lat, k, p4n7T[row + 2], p4n7T[row + 3], (hl - lwc).magnitude * 1000f, (el - lec).magnitude * 1000f, (hr - rwc).magnitude * 1000f, (er - rec).magnitude * 1000f, fL, fR));
        }

        float armDbgLen125;

        void TrackEdge(Transform root0, float dt)
        {
            if (root0 == null) { edgeSigned = 0f; return; }
            Vector3 rightH = new Vector3(root0.right.x, 0f, root0.right.z);
            rightH = rightH.sqrMagnitude > 1e-4f ? rightH.normalized : root0.right;
            edgeSigned = Vector3.Dot(root0.up, rightH);
            if (Mathf.Abs(edgeSigned) > 0.09f || Mathf.Abs(leanSideT) < 0.01f) leanSideT = edgeSigned >= 0f ? 1f : -1f;
            leanSide = snapAll ? leanSideT : dt <= 0f ? leanSide : Mathf.MoveTowards(leanSide, leanSideT, leanSideRate * dt);
        }

        /// <summary>Put the ski back under the boots after a fall left it floating in world space.</summary>
        public void RestoreSkiAfterFall()
        {
            var root = transform.parent != null ? transform.parent : transform;
            PoseSki(root, 0.35f, 0f);
        }

        /// <summary>After the deep-water ski is seated on the surface, bend the knees so the boots stay in the bindings.</summary>
        public void PlantFeetOnSki()
        {
            if (frontBoot == null || rearBoot == null || lUL == null || rUL == null || lLL == null || rLL == null || lF == null || rF == null) return;
            Transform fb = LeftFootForward ? frontBoot : rearBoot;
            Transform rb = LeftFootForward ? rearBoot : frontBoot;
            Vector3 aF = AnkleTarget(fb), aR = AnkleTarget(rb);
            Vector3 fwd = frontBoot.parent != null ? frontBoot.parent.forward : transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            TwoBone(lUL, lLL, lF, aF, (lUL.position + aF) * 0.5f + fwd * 0.45f);
            TwoBone(rUL, rLL, rF, aR, (rUL.position + aR) * 0.5f + fwd * 0.45f);
            AimFoot(lF, lT, fb);
            AimFoot(rF, rT, rb);
        }

        /// Ski sits in the water at speed: tail buried, tip up, rolled further onto its edge in a carve.
        /// Pivot = skier origin (ankle midpoint); the boots ride on the ski so the leg IK follows.
        void PoseSki(Transform root, float s, float carve)
        {
            if (ski == null && frontBoot != null) ski = frontBoot.parent;
            if (ski == null) return;
            if (!skiBaseSet) { skiBasePos = ski.localPosition; skiBaseSet = true; }
            Vector3 hR = Vector3.Cross(Vector3.up, root.forward); float rollSign = hR.sqrMagnitude > 1e-6f ? -Mathf.Sign(Vector3.Dot(root.up, hR.normalized)) : 0f;
            float extraRoll = rollSign * Mathf.Clamp01(carve * 1.6f) * skiCarveRollDeg;
            // the root already pitches 3 deg nose-down for the body; undo that on the ski and add the tip-up
            skiPitchApplied = -(3f + skiTipUpDeg * Mathf.Lerp(0.5f, 1f, s));
            var R = Quaternion.Euler(skiPitchApplied, 0f, extraRoll);
            ski.localRotation = R;
            SkiEdgeRollDeg = extraRoll;
            ski.localPosition = R * skiBasePos + Vector3.down * (skiSinkAtSpeed * Mathf.Lerp(0.3f, 1f, s));
        }

        // b10.2: the competition vest is a rigid merged mesh on the skier root, fitted to the upright torso. With the rig's 50-60 deg
        // lean it stayed upright round the belly (the grey ball in side views); it now rides on the Spine bone.

        /// Head level, eyes forward (a little toward the boat/next buoy), neck not hyperextended.
        void LevelHead(Vector3 up, Vector3 fwd, Vector3 toBoat)
        {
            if (head == null) return;
            Vector3 g = Vector3.Slerp(new Vector3(fwd.x, 0, fwd.z).normalized, toBoat.sqrMagnitude > 1e-4f ? new Vector3(toBoat.x, 0, toBoat.z).normalized : fwd, gazeToBoat);
            if (chest != null)
            {
                Vector3 cf = chest.forward; cf.y = 0;
                if (cf.sqrMagnitude > 1e-4f) { cf.Normalize(); float a = Vector3.SignedAngle(cf, g, Vector3.up); g = Quaternion.AngleAxis(Mathf.Clamp(a, -55f, 55f), Vector3.up) * cf; }
            }
            Vector3 right = Vector3.Cross(Vector3.up, g).normalized;
            g = Quaternion.AngleAxis(headPitchDownDeg, right) * g;
            float leanW = Mathf.InverseLerp(leanStabFromDeg, leanTotalApexDeg, LeanTotalDeg);
            Quaternion headWant = Quaternion.LookRotation(g, Vector3.Slerp(Vector3.up, up, headTiltWithBody));   // eyes ~level with the horizon
            Quaternion corr = headWant * Quaternion.Inverse(head.rotation);
            corr.ToAngleAxis(out float ang, out Vector3 ax); if (ang > 180f) ang -= 360f;
            if (ax.sqrMagnitude > 1e-6f && !float.IsNaN(ax.x))
            {
                ang = Mathf.Clamp(ang, -stabMaxDeg, stabMaxDeg);
                if (spine2 != null) spine2.rotation = Quaternion.AngleAxis(ang * spine2Share * leanW, ax) * spine2.rotation;
                if (neck != null) neck.rotation = Quaternion.AngleAxis(ang * neckShare * Mathf.Lerp(0.5f, 1f, leanW), ax) * neck.rotation;
            }
            if (HeadFollowOn6j)   /* 6d2l r3 HEADFOLLOW AIM (Justin 09:50): phase-blended aim, world up, pitch clamp, Neck/Head 40/60 */
            {
                HfEnv6l();
                // phase gate: apex/reach (apex lift, or the turn outside the pull floor and wake window), eased 4/s -> no snap at the flatten-out
                float pt6l = float.IsNaN(phTurn6c) ? 0f : phTurn6c;
                float gx6l = Mathf.Clamp01(Mathf.Max(apexW211, pt6l * (1f - Mathf.Max(pullFloorW6c, wakeAbsW))));
                hfApex6l = snapAll ? gx6l : driveDt <= 0f ? hfApex6l : Mathf.MoveTowards(hfApex6l, gx6l, HF_APEX_EASE * driveDt);
                float wr6l = Mathf.Lerp(hfWr6l, hfWrApex6l, Mathf.Clamp01(hfApex6l / 0.5f));
                Quaternion d6l = head.rotation * Quaternion.Inverse(headWant);   // world-frame delta gaze -> chest/neck-carried (rigid) head
                Quaternion tw6l = new Quaternion(0f, d6l.y, 0f, d6l.w); float tm6l = Mathf.Sqrt(tw6l.y * tw6l.y + tw6l.w * tw6l.w);
                tw6l = tm6l > 1e-6f ? new Quaternion(0f, tw6l.y / tm6l, 0f, tw6l.w / tm6l) : Quaternion.identity;   // twist about world up = yaw
                Quaternion sw6l = d6l * Quaternion.Inverse(tw6l);                                                       // swing = roll/pitch
                headWant = Quaternion.SlerpUnclamped(Quaternion.identity, sw6l, wr6l) * Quaternion.SlerpUnclamped(Quaternion.identity, tw6l, hfWy6l) * headWant;
                Vector3 hf6l = headWant * Vector3.forward; float hp6l = Mathf.Asin(Mathf.Clamp(hf6l.y, -1f, 1f)) * Mathf.Rad2Deg;   // face-forward pitch vs the horizon
                if (hp6l > HF_PITCH_MAX_DEG) { Vector3 hr6l = Vector3.Cross(Vector3.up, hf6l); if (hr6l.sqrMagnitude > 1e-6f) headWant = Quaternion.AngleAxis(hp6l - HF_PITCH_MAX_DEG, hr6l.normalized) * headWant; }
            }
            headStab = (snapAll || !headStabInit) ? headWant : driveDt <= 0f ? headStab : Quaternion.Slerp(headStab, headWant, 1f - Mathf.Exp(-(HeadFollowOn6j ? HEADFOLLOW_RATE : headStabRate) * driveDt));
            if (HeadFollowOn6j && neck != null)   // 6d2l r3: the neck takes 40% of the aim delta so it visibly articulates vs the chest; the head (child) takes the rest -> same head world
            {
                Quaternion dn6l = headStab * Quaternion.Inverse(head.rotation);
                neck.rotation = Quaternion.Slerp(Quaternion.identity, dn6l, HF_NECK_SHARE) * neck.rotation;
            }
            headStabInit = true; head.rotation = headStab;
            if (HeadFollowOn6j) { Vector3 f6l = head.forward; HeadPitchDeg6l = Mathf.Asin(Mathf.Clamp(f6l.y, -1f, 1f)) * Mathf.Rad2Deg; }
            if (spine2 != null) { Vector3 wu = Vector3.up; headTilt6j = Vector3.Angle(head.up, wu); spine2Tilt6j = Vector3.Angle(spine2.up, wu); headVsSpine2_6j = Quaternion.Angle(spine2.rotation, head.rotation); }
            Vector3 hr = head.rotation * Vector3.right; HeadRollDeg = Mathf.Asin(Mathf.Clamp(hr.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        public void RemeasureClearance()
        {
            var root = transform.parent != null ? transform.parent : transform;
            MeasureClearance(root);
        }

        void MeasureClearance(Transform root)
        {
            float wy = 0f, m = 9f;   // lake surface is y = 0 (waves +-5 cm)
            // bone centre minus a rough flesh radius (knees/hands are thin, torso and head are not)
            clearBones[0] = hips; clearBones[1] = spine; clearBones[2] = chest; clearBones[3] = neck; clearBones[4] = head;
            clearBones[5] = lLA; clearBones[6] = rLA; clearBones[7] = lH; clearBones[8] = rH; clearBones[9] = lLL; clearBones[10] = rLL;
            var bones = clearBones; var rad = clearRad;
            float mA = 9f;   /* v2-r3: indices 5-8 = lLA, rLA, lH, rH (arms) */
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue; float c = bones[i].position.y - rad[i] - wy;
                if (i >= 5 && i <= 8) { if (c < mA) mA = c; if (clearBodyOnly125) continue; }
                if (c < m) { m = c; if (clearBoneNames[i] == null || clearBoneSrc[i] != bones[i]) { clearBoneSrc[i] = bones[i]; clearBoneNames[i] = bones[i].name; } LowestBone = clearBoneNames[i]; }
            }
            WaterClearanceArms125 = mA;
            RootY = root.position.y;
            if (!holdAll) {   /* #125 DT0-HOLD-v1: holds never rewrite the measured pose state */
            KneeDeg = Vector3.Angle(lUL.position - lLL.position, lF.position - lLL.position);
            KneeRDeg = Vector3.Angle(rUL.position - rLL.position, rF.position - rLL.position); if (!holdAll) KneeLoopR = rollPreR >= 0f ? Mathf.Max(rollPreR, KneeRDeg) : KneeRDeg;
            if (neck != null) { Vector3 hm = (lUL.position + rUL.position) * 0.5f, km = (lLL.position + rLL.position) * 0.5f; HipDeg = Vector3.Angle(neck.position - hm, km - hm); }
            }
            WaterClearance = m;
        }

        // W2M4 Fix 1 (Diego, Dec 12 2026). Root cause: the legacy offset used vf.localPosition in the V3 root's unscaled local units, while the
        //  W2F root carries a different scale/origin, so the real locator (InverseTransformPoint) sat 0.144 m (ankle) / 0.212 m (heel-vs-locator) ahead.
        //  Fix: keep the rig's feet exactly where they always were (no pose change) and shift the V3 ski root along the ski axis so the authored
        //  FrontBoot/RearBoot ankle locators land on the rig's ankle targets. Idempotent (tracks the shift per V3 instance). SKIVIEW_W2M4SEAT=0 off,
        //  =heel treats the locator as the heel origin instead of the ankle.
        static int w2m4SeatEnv = -2; static bool W2M4SeatOn { get { if (w2m4SeatEnv == -2) { var e = System.Environment.GetEnvironmentVariable("SKIVIEW_W2M4SEAT"); w2m4SeatEnv = e == "0" ? 0 : e == "heel" ? 2 : 1; } return w2m4SeatEnv != 0; } }
        readonly System.Collections.Generic.Dictionary<Transform, Vector4> w2m4Shift = new System.Collections.Generic.Dictionary<Transform, Vector4>();
        float W2M4Seat(Transform skiT, Transform vf, float legacyAnkleZ, float midZ)
        {
            if (!W2M4SeatOn || vf == null || vf.parent == null) return legacyAnkleZ;
            var v3 = vf.parent; float prev = 0f;
            if (w2m4Shift.TryGetValue(v3, out var st) && (v3.localPosition - (Vector3)st).sqrMagnitude < 1e-8f) prev = st.w;
            float anchor = legacyAnkleZ - prev;   // the rig's historical ankle target (independent of our own shift)
            float markZ = skiT.InverseTransformPoint(vf.position).z + (w2m4SeatEnv == 2 ? HeelToAnkleZ : 0f);
            float d = anchor - markZ;
            if (Mathf.Abs(d) > 0.002f)
            {
                v3.position += skiT.TransformDirection(Vector3.forward) * (d * skiT.lossyScale.z);
                var sp = skiT.GetComponentInChildren<SkiSpray>(true); if (sp != null) sp.tailZ += d / 1.67f;   // keep the tail spray on the moved tail (0..1 along 1.67 m)
                var vr = v3.Find("RearBoot");
                Debug.Log("[SkierRig] w2m4 seat " + v3.name + " shift dz=" + d.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " -> FrontBoot z=" + skiT.InverseTransformPoint(vf.position).z.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " RearBoot z=" + (vr != null ? skiT.InverseTransformPoint(vr.position).z.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : "-") + " rig ankle z=" + anchor.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " mode=" + (w2m4SeatEnv == 2 ? "heel" : "ankle"));
            }
            w2m4Shift[v3] = new Vector4(v3.localPosition.x, v3.localPosition.y, v3.localPosition.z, prev + d);
            return anchor;
        }
        const float HeelToAnkleZ = 0.068f;   // must match AnkleTarget
        const float HeelSpacing = 0.29f;      // 11.4 in, rear heel behind front heel; rear toe plate mesh is not moved

        /// <summary>Place kit boot IK targets so the front foot sits in the V3 front binding (heel cup + toe) and the rear foot
        /// on the existing rear toe plate. Safe if the V3 root still has the FBX +90 X while FrontBoot is on local Y or local Z.</summary>
        public void AlignKitBootsToV3()
        {
            if (frontBoot == null || rearBoot == null || frontBoot.parent == null || frontBoot.parent != rearBoot.parent) return;
            var skiT = frontBoot.parent;
            Transform vf = null;
            foreach (Transform ch in skiT)
                if (ch.gameObject.activeInHierarchy && ch.name.StartsWith("SlalomSki_V3")) { vf = ch.Find("FrontBoot"); if (vf != null) break; }
            if (vf == null) return;
            Vector3 mid = skiT.InverseTransformPoint(vf.parent.position);
            Vector3 loc = vf.localPosition;
            float off = Mathf.Abs(loc.z) >= Mathf.Abs(loc.y) ? loc.z : loc.y;
            float frontAnkleZ = mid.z + off;
            frontAnkleZ = W2M4Seat(skiT, vf, frontAnkleZ, mid.z);   // W2M4 Fix 1: move the V3/W2F ski so its boot locators sit on the rig's feet
            var fp = frontBoot.localPosition;
            var lp = rearBoot.localPosition;
            frontBoot.localPosition = new Vector3(fp.x, fp.y, frontAnkleZ - HeelToAnkleZ);
            rearBoot.localPosition = new Vector3(lp.x, lp.y, frontAnkleZ - HeelToAnkleZ - HeelSpacing);
            bootsAligned125 = true; bootsVf125 = vf; bootsFront125 = frontBoot.localPosition;   // P1a dirty-flag state
            if (!bootsFixed125)
            {
                bool dbl = vf.parent != null && vf.parent.name.Contains("DoubleBoot") && W2M4SeatOn;   // W2M4: the W2F DoubleBoot carries its own rear boot -> hide the kit rear shell (no duplicate)
                foreach (var r in rearBoot.GetComponentsInChildren<Renderer>(true)) { r.enabled = !dbl; r.gameObject.layer = 0; }
                if (dbl) Debug.Log("[SkierRig] w2m4 seat: kit rear boot hidden (DoubleBoot provides both boots)");
                bootsFixed125 = true;
                Debug.Log($"[SkierRig] 210 feet: front heel z={frontAnkleZ - HeelToAnkleZ:0.000} (V3 ankle z={frontAnkleZ:0.000} loc={loc}), rear heel z={frontAnkleZ - HeelToAnkleZ - HeelSpacing:0.000}");
            }
        }

        // Offsets are on the boot attach (heel at the origin, +Z to the toes), not on the plate mesh.
        // The rear boot yaw (3°) is in that transform, so the ankle and the sole follow it.
        Vector3 AnkleTarget(Transform boot) => BootSeat6n ? boot.TransformPoint(new Vector3(0, 0.012f + bootSeatSole6n, bootSeatHeel6n)) : boot.TransformPoint(new Vector3(0, 0.012f + ankleAboveSole, HeelToAnkleZ));

        // 6d2n BOOTSEAT6N (Nora m-y106-f54 note "zero the rearward offset"; Justin brief #4). Offline (verify/boot_seat_check.py + Blender read of
        //   lean3d / Nora 6d2n body, same feet): the IK always reaches (reach <= 0.97, L/R spacing 0.289 m = HeelSpacing), so the feet DO land on
        //   AnkleTarget; the mismatch is the target constants. The body ankle bone sits 3.4-3.6 cm in front of the heel (rig assumes 6.8 cm) and
        //   6.0 cm above the sole (rig: ankleAboveSole 0.075 from the older body). Result: the heel sits ~3.3 cm ahead of the boot heel origin (the
        //   cuff/heel cup reads rearward of the ankle) and, with FOOTSEAT6N's neutral pitch, the sole floats ~1.5 cm above the binding sole.
        //   MOVES THE ANKLE TARGET (back 3.3 cm, down 1.5 cm) -> knee/lean/MO1 change, so DEFAULT OFF until Colin's A/B on Booster confirms the V3
        //   binding heel cup sits at boot origin and MO1/HN1 gates hold. On: SKIVIEW_BOOTSEAT6N=1; _HEEL (m, default 0.035), _SOLE (m, default 0.060).
        static int bootSeat6n = -1; static float bootSeatHeel6n = 0.035f, bootSeatSole6n = 0.060f;
        bool BootSeat6n
        {
            get
            {
                if (bootSeat6n < 0)
                {
                    bootSeat6n = System.Environment.GetEnvironmentVariable("SKIVIEW_BOOTSEAT6N") == "1" ? 1 : 0;
                    bootSeatHeel6n = Mathf.Clamp(Mo1Env("SKIVIEW_BOOTSEAT6N_HEEL", bootSeatHeel6n, 0f), 0.02f, 0.08f);
                    bootSeatSole6n = Mathf.Clamp(Mo1Env("SKIVIEW_BOOTSEAT6N_SOLE", bootSeatSole6n, 0f), 0.04f, 0.10f);
                    var ci = System.Globalization.CultureInfo.InvariantCulture;
                    Debug.Log("[SkierRig] 6d2n bootseat6n " + (bootSeat6n == 1 ? "ON" : "OFF") + " heel->ankle " + (bootSeat6n == 1 ? bootSeatHeel6n : HeelToAnkleZ).ToString("0.000", ci) + " m, ankle above sole " + (bootSeat6n == 1 ? bootSeatSole6n : ankleAboveSole).ToString("0.000", ci) + " m (6d2m: " + HeelToAnkleZ.ToString("0.000", ci) + " / " + ankleAboveSole.ToString("0.000", ci) + "; SKIVIEW_BOOTSEAT6N / _HEEL / _SOLE)");
                }
                return bootSeat6n == 1;
            }
        }

        // 6d2n FOOTSEAT6N (Justin 6d2m macro brief #4, ankle-into-boot offset in m-y106-f54). AimFoot below had two faults:
        //   (1) pitch: it maps the foot->toe BONE axis onto boot.forward (the sole line). In the bind pose that axis points ~31-41 deg below
        //       horizontal (lean3d body 31, gear FBX 41), so every frame the foot was dorsiflexed by that much: heel driven through the sole, shin
        //       rotated back out of the cuff (6d2m dumps: toe base ABOVE the ankle, shin-vs-foot 44-73 deg vs ~121 neutral).
        //   (2) roll: LookRotation(cur, foot.up) - on this rig foot.up IS the toe axis (|up.toe| = 1.0000 in all 11 dumps), so the roll is undefined:
        //       front vs rear foot roll split 12.6 deg (y106 f54), 82-131 deg (y200 f7 / f86 / f118 / y110 f7) on ONE ski.
        //   Fix: calibrate each foot's rest orientation in a ground frame (toe direction flattened, root up) from the body SkinnedMeshRenderer
        //   bindposes, then foot.rotation = LookRotation(boot.forward, boot.up) * rest. Positions untouched (IK targets unchanged) -> MO1/HN1
        //   unaffected. Falls back to the 6d2m AimFoot if no bindpose is found or the pitch is implausible. Off: SKIVIEW_FOOTSEAT6N=0.
        static int footSeat6n = -1; bool footSeatCal6n, footSeatOk6n; float footBindH6n = float.NaN; Quaternion footRestL6n = Quaternion.identity, footRestR6n = Quaternion.identity;
        bool FootRest6n(Transform foot, Transform toes, out Quaternion rest, out float pitch)
        {
            rest = Quaternion.identity; pitch = float.NaN; if (foot == null || toes == null || animator == null) return false;
            foreach (var smr in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.sharedMesh == null) continue; var bs = smr.bones; var bp = smr.sharedMesh.bindposes; if (bs == null || bp == null || bp.Length != bs.Length) continue;
                int iF = System.Array.IndexOf(bs, foot), iT = System.Array.IndexOf(bs, toes); if (iF < 0 || iT < 0) continue;
                Matrix4x4 toRoot = transform.worldToLocalMatrix * smr.transform.localToWorldMatrix;   // mesh space -> rig root space (SMR is not a bone)
                Matrix4x4 mF = toRoot * bp[iF].inverse, mT = toRoot * bp[iT].inverse;
                Quaternion qF = Quaternion.LookRotation(mF.GetColumn(2), mF.GetColumn(1));
                Vector3 toe = (Vector3)mT.GetColumn(3) - (Vector3)mF.GetColumn(3); Vector3 flat = Vector3.ProjectOnPlane(toe, Vector3.up);
                if (toe.sqrMagnitude < 1e-6f || flat.sqrMagnitude < 1e-6f) continue;
                pitch = Vector3.Angle(toe, flat); footBindH6n = mF.GetColumn(3).y;   // ankle bone height above the rig root in bind (BOOTSEAT6N diagnostic)
                rest = Quaternion.Inverse(Quaternion.LookRotation(flat.normalized, Vector3.up)) * qF; return true;
            }
            return false;
        }
        void AimFoot(Transform foot, Transform toes, Transform boot)
        {
            if (foot == null || boot == null) return;
            if (footSeat6n < 0) footSeat6n = System.Environment.GetEnvironmentVariable("SKIVIEW_FOOTSEAT6N") == "0" ? 0 : 1;
            if (footSeat6n == 1)
            {
                if (!footSeatCal6n)
                {
                    footSeatCal6n = true; float pL, pR;
                    bool okL = FootRest6n(lF, lT, out footRestL6n, out pL), okR = FootRest6n(rF, rT, out footRestR6n, out pR);
                    footSeatOk6n = okL && okR && pL > 5f && pL < 60f && pR > 5f && pR < 60f;
                    Debug.Log("[SkiView] 6d2n footseat6n " + (footSeatOk6n ? "ON" : "FALLBACK(6d2m AimFoot)") + " bind toe pitch L " + pL.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " R " + pR.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " deg, bind ankle height " + footBindH6n.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " m vs ankleAboveSole " + ankleAboveSole.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " (SKIVIEW_FOOTSEAT6N)"); _ = BootSeat6n;   // logs the BOOTSEAT6N state once
                }
                if (footSeatOk6n && (foot == lF || foot == rF)) { foot.rotation = Quaternion.LookRotation(boot.forward, boot.up) * (foot == lF ? footRestL6n : footRestR6n); return; }
            }
            Vector3 cur = toes != null ? toes.position - foot.position : foot.forward;
            if (cur.sqrMagnitude < 1e-8f) return;
            var align = Quaternion.LookRotation(boot.forward, boot.up) * Quaternion.Inverse(Quaternion.LookRotation(cur.normalized, foot.up));
            foot.rotation = align * foot.rotation;
        }

        static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, bool keepHinge = false)
        {
            if (a == null || b == null || c == null) return;
            // run25 PM 2:13: shortest-arc upper-arm rotation rolled the deltoid (38 LeftArm w=1 verts) up above the shoulder at f264/f313; keep the clip's elbow hinge axis
            Vector3 h0 = Vector3.Cross(b.position - a.position, c.position - b.position); Vector3 hingeLocal = h0.sqrMagnitude > 1e-6f ? Quaternion.Inverse(a.rotation) * h0.normalized : Vector3.zero;
            float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position);
            if (la < 1e-5f || lb < 1e-5f) return;   // r6b7 A1 guarded conditioning
            Vector3 ap = a.position, t = target - ap;
            Vector3 dir = t.sqrMagnitude > 1e-10f ? t : c.position - ap;
            if (dir.sqrMagnitude < 1e-10f) dir = a.forward;
            dir.Normalize();
            float hi = (la + lb) * .999f;
            float lo = Mathf.Min(hi, Mathf.Max(1e-4f, Mathf.Abs(la - lb) + 1e-4f));
            float d = Mathf.Clamp(t.magnitude, lo, hi);
            Vector3 bend = Vector3.ProjectOnPlane(pole - ap, dir);
            if (bend.sqrMagnitude < 1e-8f) { Vector3 seed = Mathf.Abs(dir.y) < .9f ? Vector3.up : Vector3.forward; bend = Vector3.ProjectOnPlane(seed, dir); }
            bend.Normalize();
            float cosA = Mathf.Clamp((la * la + d * d - lb * lb) / (2 * la * d), -1f, 1f);
            Vector3 mid = ap + dir * (la * cosA) + bend * (la * Mathf.Sqrt(1 - cosA * cosA));
            a.rotation = Quaternion.FromToRotation(b.position - ap, mid - ap) * a.rotation;
            Vector3 end = ap + dir * d;
            if (keepHinge && hingeLocal != Vector3.zero)
            {
                Vector3 u = (mid - ap).normalized, want = Vector3.Cross(mid - ap, end - mid);
                if (want.sqrMagnitude > 1e-6f) { Vector3 cur = Vector3.ProjectOnPlane(a.rotation * hingeLocal, u), w2 = Vector3.ProjectOnPlane(want, u); if (cur.sqrMagnitude > 1e-6f && w2.sqrMagnitude > 1e-6f) a.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(cur, w2, u), u) * a.rotation; }
            }
            b.rotation = Quaternion.FromToRotation(c.position - b.position, end - b.position) * b.rotation;
        }


        // 2.0.8 Scott 12:41 AM Reel Pose Overhaul v2 (DhohC_JvmcP.mp4):
        // Phase 2 (wake cut): BOTH arms 179-180 deg, one straight line shoulders->hips->ankles (hip >=175, kneeL/R >=175), 48 deg sideways lean away from boat.
        // Phases 1/3/4/5: pull-out connected (~32 deg), edge-change roll (~22 deg), apex reach w/ hips up + straight boat arm (~37 deg), turn shoulders level & head up (~37 deg).
        public static bool EnableReelPose208 = true;

        static void TwoBoneExact(Transform u, Transform l, Transform e, Vector3 target, Vector3 poleDir, float maxDeg)
        {
            Vector3 upPos = u.position;
            float a = Vector3.Distance(upPos, l.position);
            float b = Vector3.Distance(l.position, e.position);
            if (a < 1e-4f || b < 1e-4f) return;

            Vector3 toT = target - upPos;
            float maxD = Mathf.Sqrt(a * a + b * b - 2f * a * b * Mathf.Cos(maxDeg * Mathf.Deg2Rad));
            float minD = Mathf.Abs(a - b) + 1e-3f;
            float d = Mathf.Clamp(toT.magnitude, minD, maxD);
            Vector3 dir = toT.sqrMagnitude > 1e-8f ? toT.normalized : Vector3.down;

            // Law of cosines for shoulder angle alpha
            float cosAlpha = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            float sinAlpha = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAlpha * cosAlpha));

            Vector3 bend = poleDir - dir * Vector3.Dot(poleDir, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.Cross(dir, Vector3.up);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.Cross(dir, Vector3.right);
            bend.Normalize();

            Vector3 wantElbow = upPos + (dir * cosAlpha + bend * sinAlpha) * a;
            Vector3 curU = (l.position - upPos).normalized;
            Vector3 wantU = (wantElbow - upPos).normalized;
            if (curU.sqrMagnitude > 1e-6f && wantU.sqrMagnitude > 1e-6f)
                u.rotation = Quaternion.FromToRotation(curU, wantU) * u.rotation;

            Vector3 curL = (e.position - l.position).normalized;
            Vector3 wantEnd = upPos + dir * d;
            Vector3 wantL = (wantEnd - l.position).normalized;
            if (curL.sqrMagnitude > 1e-6f && wantL.sqrMagnitude > 1e-6f)
                l.rotation = Quaternion.FromToRotation(curL, wantL) * l.rotation;
        }

        void ApplySlalomReelPose208(bool active, Vector3 toBoat, Vector3 fH, Vector3 rightH, float lat01, float carve, float load, SkierPoses.Phase ph)
        {
            if (!EnableReelPose208 || !active) return;
            if (!hips || !lUL || !lLL || !lF || !rUL || !rLL || !rF || !lUA || !lLA || !lH || !rUA || !rLA || !rH) return;

            Vector3 boatH = new Vector3(toBoat.x, 0f, toBoat.z);
            if (boatH.sqrMagnitude < 1e-6f) boatH = fH; else boatH.Normalize();

            Vector3 skiFwd = (lF.position - rF.position);
            skiFwd.y = 0f;
            if (skiFwd.sqrMagnitude < 1e-4f) skiFwd = fH; else skiFwd.Normalize();

            Vector3 awayRaw = -boatH;
            Vector3 awayLat = awayRaw - skiFwd * Vector3.Dot(awayRaw, skiFwd);
            if (awayLat.sqrMagnitude < 0.04f)
            {
                Vector3 sidePerp = Vector3.Cross(Vector3.up, skiFwd).normalized;
                float sgn = Mathf.Abs(carve) > 0.02f ? -Mathf.Sign(carve) : (lat01 >= 0f ? 1f : -1f);
                awayLat = sidePerp * sgn;
            }
            else awayLat.Normalize();
            Vector3 awayDir = (awayLat * 0.96f + awayRaw * 0.04f).normalized;

            float twoHandW = 1f - Mathf.Clamp01(releaseW * 2.5f);
            float absLat = Mathf.Abs(lat01);
            float wakeCutW = twoHandW * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.38f, 0.78f, absLat));
            bool isPullOut = preGateGlide125 || (twoHandW > 0.5f && absLat > 0.50f && load > 0.35f && Vector3.Dot(boatH, rightH) < 0f); float edgeW = isPullOut ? 0f : twoHandW * (1f - wakeCutW) * Mathf.Clamp01(Mathf.InverseLerp(0.50f, 0.85f, absLat));
            float pullOutW = twoHandW * Mathf.Clamp01(1f - wakeCutW - edgeW);
            float apexTurnW = 1f - twoHandW;
            // Distinguish apex vs turn smoothly within apexTurnW
            bool isTurn = false;   // Phase is an unnamed struct; ToString() is the type name and never contains Turn
            float turnW = apexTurnW * (isTurn ? 0.90f : (Mathf.Clamp01(Mathf.InverseLerp(0.65f, 0.95f, Mathf.Abs(carve)))));
            float apexW = Mathf.Max(0f, apexTurnW - turnW);
            float wSum = Mathf.Max(0.001f, wakeCutW + pullOutW + edgeW + apexW + turnW);

            // Phase-matched lean, knee flex (interior deg = 180 - bend), and hip collinearity error (deg) from pro reel MediaPipe targets
            float wantLeanDeg = (wakeCutW * 48.0f + pullOutW * 29.5f + edgeW * 19.0f + apexW * 39.5f + turnW * 39.0f) / wSum;
            float kneeBendL = (wakeCutW * 6.5f + pullOutW * 4.3f + edgeW * 2.0f + apexW * 42.0f + turnW * 48.0f) / wSum;
            float kneeBendR = (wakeCutW * 5.1f + pullOutW * 1.4f + edgeW * 34.0f + apexW * 15.0f + turnW * 48.2f) / wSum;
            float wantCollinDeg = (wakeCutW * 0.0f + pullOutW * 15.0f + edgeW * 3.5f + apexW * 18.0f + turnW * 16.0f) / wSum;

            float lKneeInt = Mathf.Clamp(180f - kneeBendL, 115f, 179.5f);
            float rKneeInt = Mathf.Clamp(180f - kneeBendR, 115f, 179.5f);

            Vector3 lFootPos = lF.position, rFootPos = rF.position;
            Quaternion lFootRot = lF.rotation, rFootRot = rF.rotation;
            Vector3 midFoot = 0.5f * (lFootPos + rFootPos);

            float rad = wantLeanDeg * Mathf.Deg2Rad;
            Vector3 wantDir = (Vector3.up * Mathf.Cos(rad) + awayDir * Mathf.Sin(rad)).normalized;

            // 1. Pivot hips around midFoot so ankle->shoulder matches wantDir
            Vector3 shMid0 = 0.5f * (lUA.position + rUA.position);
            Vector3 curDir = shMid0 - midFoot;
            if (curDir.sqrMagnitude > 1e-4f)
            {
                curDir.Normalize();
                float blendBody = Mathf.Clamp01(wakeCutW * 1.0f + pullOutW * 0.96f + edgeW * 0.95f + apexTurnW * 0.96f);
                Vector3 targetDir = Vector3.Slerp(curDir, wantDir, blendBody).normalized;
                Quaternion qBody = Quaternion.FromToRotation(curDir, targetDir);
                hips.position = midFoot + qBody * (hips.position - midFoot);
                hips.rotation = qBody * hips.rotation;
            }

            // 2. Align torso with athletic hip hinge (collinearity = 0 deg on wake cut; reel hip offset outside phase 2)
            Vector3 hipBendAxis = Vector3.Cross(wantDir, awayDir);
            if (hipBendAxis.sqrMagnitude < 1e-6f) hipBendAxis = skiFwd; else hipBendAxis.Normalize();
            // Lower body tilts slightly more away while torso stands slightly more upright -> creates natural athletic hip angle = wantCollinDeg
            float halfHinge = wantCollinDeg * 0.5f;
            Vector3 legWantDir = (Quaternion.AngleAxis(halfHinge, hipBendAxis) * wantDir).normalized;
            Vector3 torsoWantDir = (Quaternion.AngleAxis(-halfHinge, hipBendAxis) * wantDir).normalized;

            if (spine != null)
            {
                Vector3 shNow = 0.5f * (lUA.position + rUA.position);
                Vector3 torsoV = shNow - hips.position;
                if (torsoV.sqrMagnitude > 1e-4f)
                    spine.rotation = Quaternion.FromToRotation(torsoV.normalized, torsoWantDir) * spine.rotation;
            }
            if (chest != null && chest != spine)
            {
                Vector3 shNow2 = 0.5f * (lUA.position + rUA.position);
                Vector3 torsoV2 = shNow2 - hips.position;
                if (torsoV2.sqrMagnitude > 1e-4f)
                    chest.rotation = Quaternion.FromToRotation(torsoV2.normalized, torsoWantDir) * chest.rotation;
            }

            if (apexTurnW > 0.2f && chest != null)
            {
                Vector3 shLine = rUA.position - lUA.position;
                Vector3 shFlat = new Vector3(shLine.x, 0f, shLine.z);
                if (shLine.sqrMagnitude > 1e-4f && shFlat.sqrMagnitude > 1e-4f)
                {
                    Quaternion qLvl = Quaternion.FromToRotation(shLine.normalized, shFlat.normalized);
                    chest.rotation = Quaternion.Slerp(Quaternion.identity, qLvl, apexTurnW * 0.55f) * chest.rotation;
                }
            }
            if (head != null)
            {
                Quaternion qHead = Quaternion.FromToRotation(head.up, Vector3.up);
                head.rotation = Quaternion.Slerp(Quaternion.identity, qHead, 0.50f + apexTurnW * 0.35f) * head.rotation;
            }

            // 3. Position hips at exact leg length for phase-driven knee flex (NO >=179 clamp outside phase 2!)
            float lA = Vector3.Distance(lUL.position, lLL.position), lB = Vector3.Distance(lLL.position, lF.position);
            float rA = Vector3.Distance(rUL.position, rLL.position), rB = Vector3.Distance(rLL.position, rF.position);
            float lLegWant = Mathf.Sqrt(lA * lA + lB * lB - 2f * lA * lB * Mathf.Cos(lKneeInt * Mathf.Deg2Rad));
            float rLegWant = Mathf.Sqrt(rA * rA + rB * rB - 2f * rA * rB * Mathf.Cos(rKneeInt * Mathf.Deg2Rad));
            float avgLegWant = 0.5f * (lLegWant + rLegWant) + 0.010f * wakeCutW - 0.022f * apexTurnW - 0.018f * edgeW;

            Vector3 hipJointMid = 0.5f * (lUL.position + rUL.position);
            Vector3 desiredHipMid = midFoot + legWantDir * avgLegWant;
            hips.position += (desiredHipMid - hipJointMid);

            // Re-lock torso onto torsoWantDir so hip-shoulder-ankle matches wantCollinDeg cleanly
            if (spine != null)
            {
                Vector3 hMidNow = 0.5f * (lUL.position + rUL.position);
                Vector3 torDir = (0.5f * (lUA.position + rUA.position) - hMidNow).normalized;
                if (torDir.sqrMagnitude > 1e-4f)
                    spine.rotation = Quaternion.FromToRotation(torDir, torsoWantDir) * spine.rotation;
            }

            Vector3 kneePole = (skiFwd * 0.65f + boatH * 0.35f).normalized;
            TwoBoneExact(lUL, lLL, lF, lFootPos, kneePole, lKneeInt);
            TwoBoneExact(rUL, rLL, rF, rFootPos, kneePole, rKneeInt);
            lF.rotation = lFootRot;
            rF.rotation = rFootRot;

            // 4. Phase-driven arms: boat-side arm ALWAYS straight (179.9 deg); outside/free arm follows reel elbow flex outside phase 2
            Quaternion qLH0 = lH.rotation, qRH0 = rH.rotation;
            const float STRAIGHT_ARM = 179.9f;
            bool boatIsLeft = Vector3.Dot(boatH, rightH) < 0f;
            if (twoHandW > 0.5f)
            {
                float aL = Vector3.Distance(lUA.position, lLA.position), bL = Vector3.Distance(lLA.position, lH.position);
                float aR = Vector3.Distance(rUA.position, rLA.position), bR = Vector3.Distance(rLA.position, rH.position);
                // On wakeCutW: BOTH arms straight (179.9). On edgeW: left elbow softens to ~133 deg, right to ~146 deg. On pullOutW: boat-side straight, outside ~135 deg.
                float elL = (wakeCutW * STRAIGHT_ARM + pullOutW * (boatIsLeft ? STRAIGHT_ARM : 148f) + edgeW * 165.0f) / Mathf.Max(0.001f, wakeCutW + pullOutW + edgeW);
                float elR = (wakeCutW * STRAIGHT_ARM + pullOutW * (boatIsLeft ? 138f : STRAIGHT_ARM) + edgeW * 146.0f) / Mathf.Max(0.001f, wakeCutW + pullOutW + edgeW);
                float dL = Mathf.Sqrt(aL * aL + bL * bL - 2f * aL * bL * Mathf.Cos(elL * Mathf.Deg2Rad));
                float dR = Mathf.Sqrt(aR * aR + bR * bR - 2f * aR * bR * Mathf.Cos(elR * Mathf.Deg2Rad));

                Vector3 shMid = 0.5f * (lUA.position + rUA.position);
                Vector3 barDir = Vector3.Cross(Vector3.up, boatH);
                if (barDir.sqrMagnitude < 1e-4f) barDir = rightH; else barDir.Normalize();
                if (Vector3.Dot(barDir, rUA.position - lUA.position) < 0f) barDir = -barDir;
                Vector3 reachDir = (boatH * 0.90f - Vector3.up * 0.255f).normalized;
                Vector3 hCenter = shMid + reachDir * (0.5f * (dL + dR));
                float barHalf = 0.185f; Vector3 tL = hCenter - barDir * barHalf;
                Vector3 tR = hCenter + barDir * barHalf;
                tL = lUA.position + (tL - lUA.position).normalized * dL;
                tR = rUA.position + (tR - rUA.position).normalized * dR;
                armTL = tL; armTR = tR;

                Vector3 elbowPole = Vector3.Lerp((-Vector3.up * 0.75f - boatH * 0.25f).normalized, (-boatH).normalized, wakeCutW * 0.85f).normalized;
                TwoBoneExact(lUA, lLA, lH, tL, elbowPole - barDir * 0.15f, elL);
                TwoBoneExact(rUA, rLA, rH, tR, Vector3.Lerp(elbowPole + barDir * 0.15f, Vector3.up * 0.25f - boatH * 0.95f, wakeCutW * 0.6f), elR);
                lH.rotation = qLH0; rH.rotation = qRH0;
            }
            else
            {
                // Boat-side arm FULLY STRAIGHT reaching toward boat; free arm bends to reel target (apex ~100 deg, turn ~160 deg)
                Transform bUA = boatIsLeft ? lUA : rUA, bLA = boatIsLeft ? lLA : rLA, bH = boatIsLeft ? lH : rH;
                Transform fUA = boatIsLeft ? rUA : lUA, fLA = boatIsLeft ? rLA : lLA, fH2 = boatIsLeft ? rH : lH;
                float aB = Vector3.Distance(bUA.position, bLA.position), bB = Vector3.Distance(bLA.position, bH.position);
                float fullB = Mathf.Sqrt(aB * aB + bB * bB - 2f * aB * bB * Mathf.Cos(STRAIGHT_ARM * Mathf.Deg2Rad));
                Vector3 tB = bUA.position + (boatH * 0.88f - Vector3.up * 0.30f).normalized * fullB;
                TwoBoneExact(bUA, bLA, bH, tB, (-Vector3.up * 0.75f - boatH * 0.25f).normalized, STRAIGHT_ARM);

                float freeEl = (apexW * 85.5f + turnW * 84.5f) / Mathf.Max(0.001f, apexW + turnW);
                float aF2 = Vector3.Distance(fUA.position, fLA.position), bF2 = Vector3.Distance(fLA.position, fH2.position);
                float dF2 = Mathf.Sqrt(aF2 * aF2 + bF2 * bF2 - 2f * aF2 * bF2 * Mathf.Cos(freeEl * Mathf.Deg2Rad));
                Vector3 freeDir = (awayDir * 0.48f + boatH * 0.32f - Vector3.up * 0.52f).normalized;
                Vector3 tF = fUA.position + freeDir * dF2;
                TwoBoneExact(fUA, fLA, fH2, tF, (-Vector3.up * 0.7f + awayDir * 0.3f).normalized, freeEl);
                if (boatIsLeft) { armTL = tB; armTR = tF; } else { armTR = tB; armTL = tF; }
                lH.rotation = qLH0; rH.rotation = qRH0;
            }

            LeanTotalDeg = wantLeanDeg;
            ApplyReelSkiEdgeRoll(awayDir, legWantDir, torsoWantDir, lat01, carve, pullOutW, wakeCutW, edgeW, apexTurnW, kneePole, lKneeInt, rKneeInt);
            HandsFromBones();
        }

        void ApplyReelSkiEdgeRoll(Vector3 awayDir, Vector3 legWantDir, Vector3 torsoWantDir, float lat01, float carve, float pullOutW, float wakeCutW, float edgeW, float apexTurnW, Vector3 kneePole, float lKneeInt, float rKneeInt)
        {
            if (ski == null && frontBoot != null) ski = frontBoot.parent;
            if (ski == null || frontBoot == null || rearBoot == null) return;

            float wSum = pullOutW + wakeCutW + edgeW + apexTurnW;
            float mag = (pullOutW * 30f + wakeCutW * 25f + edgeW * 22f + apexTurnW * 33f) / Mathf.Max(0.001f, wSum);

            ski.localRotation = Quaternion.Euler(skiPitchApplied, 0f, 0f);
            Vector3 longAxis = ski.forward;
            Vector3 flatUp = Vector3.up - longAxis * Vector3.Dot(Vector3.up, longAxis);
            Vector3 leanH = awayDir; leanH.y = 0f;
            if (flatUp.sqrMagnitude > 1e-6f && leanH.sqrMagnitude > 1e-6f)
            {
                Vector3 wantUp = Quaternion.AngleAxis(mag, longAxis) * flatUp.normalized;
                Vector3 wantTilt = wantUp - flatUp.normalized * Vector3.Dot(wantUp, flatUp.normalized);
                float signed = Vector3.Dot(wantTilt, leanH.normalized) >= 0f ? mag : -mag;
                ski.rotation = Quaternion.AngleAxis(signed, longAxis) * ski.rotation;
            }

            Transform fb = LeftFootForward ? frontBoot : rearBoot;
            Transform rb = LeftFootForward ? rearBoot : frontBoot;
            Vector3 aF = AnkleTarget(fb), aR = AnkleTarget(rb);
            Vector3 midFoot = 0.5f * (aF + aR);

            // Preserve phase-driven knee flex & hip collinearity on the edged ski (NO >=179 clamp outside phase 2!)
            float lA = Vector3.Distance(lUL.position, lLL.position), lB = Vector3.Distance(lLL.position, lF.position);
            float rA = Vector3.Distance(rUL.position, rLL.position), rB = Vector3.Distance(rLL.position, rF.position);
            float lLegWant = Mathf.Sqrt(lA * lA + lB * lB - 2f * lA * lB * Mathf.Cos(lKneeInt * Mathf.Deg2Rad));
            float rLegWant = Mathf.Sqrt(rA * rA + rB * rB - 2f * rA * rB * Mathf.Cos(rKneeInt * Mathf.Deg2Rad));
            float legWant = 0.5f * (lLegWant + rLegWant) + 0.015f * wakeCutW;
            Vector3 hipJointMid = 0.5f * (lUL.position + rUL.position);
            hips.position += (midFoot + legWantDir * legWant - hipJointMid);

            if (spine != null)
            {
                Vector3 hMidNow = 0.5f * (lUL.position + rUL.position);
                Vector3 torDir = (0.5f * (lUA.position + rUA.position) - hMidNow).normalized;
                if (torDir.sqrMagnitude > 1e-4f)
                    spine.rotation = Quaternion.FromToRotation(torDir, torsoWantDir) * spine.rotation;
            }

            TwoBoneExact(lUL, lLL, lF, aF, kneePole, lKneeInt);
            TwoBoneExact(rUL, rLL, rF, aR, kneePole, rKneeInt);
            lF.position = aF;
            rF.position = aR;
            lF.rotation = fb.rotation;
            rF.rotation = rb.rotation;
        }

        void HandsFromBones()
        {
            HandL = lH != null ? lH.position : transform.position + Vector3.up;
            HandR = rH != null ? rH.position : transform.position + Vector3.up;
        }

        /// <summary>Back-compat: midpoint of the hands.</summary>
        public Vector3 ToeLoopAnchorWorld125 => rF ? rF.position + transform.up * 0.07f - transform.forward * 0.04f : transform.position;   // r6b7 B1
        public bool HandPoint(out Vector3 p) { p = (HandL + HandR) * 0.5f; return lH != null; }

        void OnDisable() { if (graph.IsValid()) graph.Destroy(); built = false; }
        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); built = false; if (poseLog6cW != null) { try { poseLog6cW.Flush(); poseLog6cW.Dispose(); } catch { } poseLog6cW = null; } }   // POSE-210m6c log: flush
    }
}
