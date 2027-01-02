using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>N1 greybox game loop: boat on the baked lake loop at 34 mph, one skier (Wade Cox) on the rope,
    /// scored slalom pass, island turnaround with rope shortening, reverse-direction pass, repeat.</summary>
    [ExecuteAlways]
    public partial class SkiViewGame : MonoBehaviour
    {
        [System.NonSerialized] public float HandleDistL125, HandleDistR125;   // run24 QA: palm to handle-end distance (m)
        public enum Mode { Turn, Pass, Fallen, DeepStart, Jump, Sink, Trick }
        /// <summary>FALLS-211: typed fall presentation (slalom). Jump OTF/FELL BACK naming mirrored for clip/pose select only; Jump.cs path unchanged.</summary>
        public enum FallPresentMode : byte { Generic = 0, OtfTipdig = 1, EdgeBack = 2, HandlePop = 3 }

        [Header("Scene refs (wired by SkiViewBuilder)")]
        public BoatPath path;
        public float[] islandCentres;   // b10.5: turn-island xz pairs from venue (drop mouth / circle clearance)
        public void EnsureIslandCentresPublic() => EnsureIslandCentres();
        [System.NonSerialized] bool islandCentresAttempted;
        void EnsureIslandCentres()
        {
            if (islandCentresAttempted || (islandCentres != null && islandCentres.Length >= 2)) return;
            islandCentresAttempted = true;
            var ta = Resources.Load<TextAsset>("SkiViewIslandCentres");
            if (ta == null) { Debug.LogWarning("[SkiView] SkiViewIslandCentres.json missing from Resources"); return; }
            string key = string.IsNullOrEmpty(lakeId) ? "skiview" : lakeId;
            islandCentres = ParseIslandCentresJson(ta.text, key);
            if (islandCentres == null || islandCentres.Length < 2)
                Debug.LogWarning("[SkiView] no islandCentres for lakeId=" + key);
            else
                Debug.Log($"[SkiView] islandCentres loaded for {key}: {islandCentres.Length / 2} islands");
        }
        static float[] ParseIslandCentresJson(string json, string key)
        {
            // Tiny extractor: "key": [n,n,...]  (Resources file is a flat object of float arrays)
            string needle = "\"" + key + "\":";
            int i = json.IndexOf("\"" + key + "\":");
            if (i < 0) return null;
            int lb = json.IndexOf('[', i); int rb = json.IndexOf(']', lb);
            if (lb < 0 || rb < 0) return null;
            var parts = json.Substring(lb + 1, rb - lb - 1).Split(',');
            var list = new System.Collections.Generic.List<float>();
            foreach (var p in parts)
            {
                var s = p.Trim(); if (s.Length == 0) continue;
                if (float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) list.Add(v);
            }
            return list.Count >= 2 ? list.ToArray() : null;
        }
        public Transform boat, skier, skierBody, ski, handle;
        [System.NonSerialized] Renderer[] handleRenderers; [System.NonSerialized] Transform handleRendererOwner;
        readonly System.Collections.Generic.List<Renderer> skiRendBuf = new System.Collections.Generic.List<Renderer>(256);
        readonly System.Collections.Generic.List<Transform> skiXformBuf = new System.Collections.Generic.List<Transform>(256);
        readonly System.Collections.Generic.List<SkinnedMeshRenderer> skierSkinBuf = new System.Collections.Generic.List<SkinnedMeshRenderer>(32);
        Renderer[] skiRends; string[] skiRendNames; Transform skiRendOwner;
        Transform[] skiXforms; string[] skiXformNames; Transform skiXformOwner;
        SkinnedMeshRenderer[] skierSkins; Transform skierSkinOwner;
        readonly Vector3[] jumpFitPts = new Vector3[6];
        static float jfMinFovCached = float.NaN;
        Collider lastCamHit; string lastCamHitName;
        string[] solidRendNames;
        public Transform boatTow, boatWake, boatSprayPoint;   // SkiBoat.fbx empties
        public ParticleSystem boatSpray, boatSheet; float lastBoatSprayT = -1f;   // pass 6: droplets + thin transom sheet (streaks, no puffs)
        public SkierRig rig; public bool IsMHSkierPackage => skierBody != null && skierBody.name.StartsWith("Rider_MHSkier");
        SkiSpray spray; bool sprayLooked; float lastSprayT = -1f;
        // pass 4: whole-body lean from the force balance on the ski edge (one line from the edge to the shoulders)
        float headPrev = float.NaN, headRate, leanRightDeg, rollLimit = 70f, waterLift125, poseLean125;
        float leanSgnHys; const float LEAN_SGN_DB_DEG = 4f;   // PULLCALM-w2dev3
        System.IO.StreamWriter simLog125; int simLogN125; bool simLogOn125, simLogOnRead125;
        public float LeanDeg => leanRightDeg;       // + = leaning toward the skier's right
        public float HeadingRate => headRate;        // rad/s, + = turning right
        public float turnGain = 1.25f, ropePullG = 1.6f, ropeSideFull = 0.45f, maxLeanDeg = 70f;            // Mixamo rider (null = capsule placeholder)
        Vector3 handleBar = Vector3.right;
        float lastVisT = -1f;
        // pass 12: water reacting to falls and deep-water starts. Crash sheet + droplets, plow spray off the ski tip and body,
        // and shader splash sources (_SVSplash: x, z, start time, strength; strength > 0 = foam patch + ring ripples,
        // < 0 = continuous small ripples around someone floating)
        public ParticleSystem crashSheet, crashDrops, plowSpray;
        public ParticleSystem crashMist;   // pass 14: fine mist hanging over a crash / landing
        public float fallImpactT = 0.85f;
        readonly Vector4[] splash = new Vector4[6];
        float lastFxT = -1f, plowAcc;
        bool impactDone, dwsPatchDone;
        Vector3 impactPos, skiFloatPos, skiFloatDir;
        static readonly int ID_Splash = Shader.PropertyToID("_SVSplash");
        public LineRenderer rope;
        public Camera cam;

        [Header("Tuning")]
        public string lakeId = "skiview", lakeName = "Ski View";   // pass 15: per-lake scenes
        public string[] lakeScenes, lakeNames;
        public float startProgress = -232f;
        /// <summary>b9 (Scott Oct 23): at Ski View slalom runs start at the south end (starting dock in front of the warming hut) and the
        /// first pass heads north (-1). Jump runs keep the southbound approach (Holly's layout); other lakes unchanged.</summary>
        int StartDir => lakeId == "skiview" && !jumpOnly && SkiViewArgs.Get("mode") != "jump" ? -1 : 1;   // spawn just out of the north island turn, southbound (session 2 lake)
        public bool autopilot = false;
        public float timeScale = 1f;

        [Header("Runtime (read-only)")]
        public Mode mode = Mode.Turn;
        public float boatS;
        public int passDir = 1;
        public int passes, cleanPasses;
        public float bestBuoys;
        public SkierSim sim = new SkierSim();
        public string banner = "";
        public float bannerT;
        public bool skipTurn;
        public float simTime;

        const float FIXED = 1f / 60f;
        /// <summary>Jump sim kept per rendered frame. A 0.1 s cap drops the rest of a long WebGL frame.</summary>
        public const float SimFrameCap = 0.5f;
        float lastFrameDt;
        const float PYLON_BACK = -0.36f;   // SkiBoat.fbx TowPoint is 0.36 m forward of the pivot (CG)
        float acc, prevHeading, fallT, ropeTarget, wakeT, skiT;
        // pass 11: deep-water start + fall sequence (Mixamo batch 3). actionT = seconds into the current fall / start;
        // throttle scales the boat speed (it idles back after a fall and accelerates through the start)
        float actionT, throttle = 1f;
        float dwsUpT = 9f;   // seconds since the deep-water start finished; Turn holds the stance upright until this passes 0.9
        public float dwsDuration = 3.2f, fallDuration = 3.4f;
        public float ActionT => actionT;
        Vector3 fallFace = Vector3.forward;
        // FALLS-211 presentation (Raymond DIEGO_RIG_ANIM / FALLS_SPEC_211) — presentation only; SkierSim untouched
        FallPresentMode fallPresent = FallPresentMode.Generic;
        bool fallPresentLatched;
        float fallGripBreakT = 0.45f;   // handle detach (s); F4=0.2, F1≈0.45, F3≈0.50, Generic≈0.45
        float fallSkiDetachT = 0.85f;   // ski pop (s); F3 early ≈0.40, F1 later ≈0.70, F4/Generic = fallImpactT
        static FallPresentMode MapFallPresent(string why)
        {
            if (string.IsNullOrEmpty(why)) return FallPresentMode.Generic;
            // Jump typed strings (Jump.cs) — mirror for presentation only
            if (why.StartsWith("OUT THE FRONT", System.StringComparison.Ordinal)) return FallPresentMode.OtfTipdig;
            if (why.StartsWith("FELL BACK", System.StringComparison.Ordinal)) return FallPresentMode.EdgeBack;
            // Slalom edge family (SkierSim) — closest to F3 edge-back
            if (why.StartsWith("Caught an edge", System.StringComparison.Ordinal)) return FallPresentMode.EdgeBack;
            // Hit buoy N: binary Fall today — Generic until Karthik buoy tiers (F5 hard-tip stumble is NOT a Fall)
            // No named handle-release why yet → HandlePop unmapped (stays Generic)
            return FallPresentMode.Generic;
        }
        void LatchFallPresent(string why)
        {
            if (fallPresentLatched) return;
            fallPresentLatched = true;
            fallPresent = MapFallPresent(why);
            // Phase times from DIEGO_RIG_ANIM / FALLS_SPEC_211 §3 (seconds from event start)
            switch (fallPresent)
            {
                case FallPresentMode.OtfTipdig: // tip 0.2–0.3; whip 0.3–0.4; grip 0.4–0.5; vault 0.5–0.6
                    fallGripBreakT = 0.45f; fallSkiDetachT = 0.70f; break; // ski stays bound through vault (E1)
                case FallPresentMode.EdgeBack: // slip 0.2–0.3; hips 0.3–0.4; release 0.4–0.6; early ski pop
                    fallGripBreakT = 0.50f; fallSkiDetachT = 0.40f; break;
                case FallPresentMode.HandlePop: // pop ~0.2; impact ~0.5
                    fallGripBreakT = 0.20f; fallSkiDetachT = 0.50f; break;
                default:
                    fallGripBreakT = 0.45f; fallSkiDetachT = fallImpactT; break;
            }
            if (rig != null) rig.SetFallPresent((byte)fallPresent);
        }
        void EnterFall()
        {
#if SKIVIEW_W3_CLINICS_COACH
            if (mode == Mode.Pass) SetCoach(SkiViewMicroCoach.ResolveSlalom(sim), 5f);   // W3-11 one line per fall
#endif
            if (SkiViewClinic.Active && SkiViewClinic.ActiveLessonId == "deep_water_start") { SkiViewClinic.NotifyDeepStartOutcome(this, false); }

            DropReset(); EndPass(false); mode = Mode.Fallen; fallT = fallDuration; actionT = 0f; impactDone = false;
            fallPresentLatched = false; skiFloatDir = Vector3.zero; LatchFallPresent(sim.message);
            Vector3 vh = skierVel; vh.y = 0f; fallFace = vh.sqrMagnitude > 1f ? vh.normalized : boatFwd;
        }
        /// <summary>Capture / debug: make the skier fall now (plays the fall, treading water, then the deep-water start).</summary>
        public void BeginFall(string why) { sim.Fall(why); EnterFall(); }
        // pass 18 turnaround (after a full pass): the boat idles back, the skier settles and sinks still holding the handle, then
        // the boat powers up into a deep-water start and pulls him round the turn island and into the next pass.
        [Header("Turnaround")] public float sinkDuration = 3.4f, sinkIdleThrottle = 0.12f;
        bool spinSink, spinSeen;   // pass 19: spin turn (Holly v2): float through the boat's spin, deep-water start once the line is tight
        public bool SpinTurn => spinSink;
        bool spinCall; public string CoachLine { get; private set; } float coachT; public bool CoachOn => coachT > 0f;
        public void SetCoach(string line, float secs = 6f) { CoachLine = line ?? ""; coachT = secs; }
        /// <summary>b10.18 Clinic deep_water_start: drop into DeepStart from current ski position.</summary>
        public void BeginClinicDeepStart()
        {
            DropReset(); mode = Mode.DeepStart; dwsFrom = 0.25f; throttle = 0.25f; actionT = 0f; dwsPatchDone = false;
            PlaceSkier(); dwsBlendT = 0f; DwsBlend(1e-4f); skierPrev = skierPos;
            banner = "CLINIC · DEEP-WATER START"; bannerT = 2.5f;
        }
        const float SPIN_IDLE = 2.2f;
        public bool turnaround;   // inside a post-pass turnaround (sink -> DWS -> island turn -> set-up); a tap skips to the set-up
        float dwsFrom = 0.25f; bool snapCamNext;
        float SinkDepth => mode == Mode.Sink ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 2.5f, actionT)) : 0f;
        /// <summary>Depth for the in-water pose: the sink before a DWS, then the DWS itself.</summary>
        float WaterDepth => mode == Mode.Sink ? SinkDepth : DwsDepth;
        bool WaterPose => mode == Mode.Sink || mode == Mode.DeepStart;
        float DwsDepth => mode == Mode.DeepStart ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.85f, dwsDuration * 0.94f, actionT)) : 0f;   // stay chest-deep through the first pull, then rise onto the ski
        bool inited;
        Vector3 skierPos, skierPrev, skierVel, boatPos, boatFwd;
        readonly Vector4[] wake = new Vector4[40];
        readonly Vector4[] skiTrail = new Vector4[24];
        int wakeN, skiN;
        Vector3 camVel;
        public bool cameraFollow = true;
        float ropeSag, ropeSagVel, lastRopeT = -1f;
        static readonly float[] RopeSlackByRope125 = { 0f, 0f, 0f, 0f, 0.35f, 1f, 1f, 1f, 1f };   // TURNFIX: 15/22/28/32/35/38/39.5/41/43 off
        /// <summary>#125 TURNWALL (Scott, Nov 10: "make sure that buoy turn is perfect"). From the ball to the centreline the ski/root roll
        /// may ease off the edge no faster than this (deg/s) and may not cross to the new edge before the centreline. Pro footage holds
        /// 45-55 deg through the pull and 30-35 deg at the wakes (video-refs/REAL-SKIER-POSE-REFS.md S2a-S3a); the turnfix clamp alone let the
        /// human 38/43 OFF ski go flat 0.6-0.9 s after the ball. 0 = off (turnfix behaviour). Visual only (SkierSim untouched).</summary>
        public float pullEaseMaxDegPerS125 = 45f;
        /// <summary>#125 TURNWALL-B (Karthik, Nov 10: close out the turn). Ball -> centreline floor on the ski/root roll, by pull phase
        /// p = 1 - |lateral| / |lateral at the ball|: hold pullMidDeg125b to p = pullMidPhase125b, then ease to pullWakeDeg125b at the
        /// centreline (footage: 45-55 deg mid-pull, 30-35 deg at the wakes, video-refs/REAL-SKIER-POSE-REFS.md S2a-S3a; centre values).
        /// Never above the roll the ski already has (no re-grow, turnfix). 0 = off. Visual only (SkierSim untouched).</summary>
        public float pullMidDeg125b = 50f, pullWakeDeg125b = 34f, pullMidPhase125b = 0.5f;   // hold 34 deg through the wakes (scenes serialize 32.5)
        /// <summary>#125 TURNWALL-B: edge change. For flipWindowS125b after the centreline the visual roll rate is flipRateDegPerS125b
        /// (220 deg/s = 3.7 deg/frame at 60 fps, inside the b9.1 4 deg/frame rule) and, while the ski is still on the old edge, the target
        /// is at least flipPushDeg125b on the new edge. Footage: the edge changes ~0.1-0.2 s after the wake (ray/120 spec :48, S4a).</summary>
        public float flipRateDegPerS125b = 220f, flipPushDeg125b = 35f, flipWindowS125b = 0.4f;
        [System.NonSerialized] float latBall125b = 1f, phPrev125b, flipT125b = 9f, flipOld125b = 1f;
        /// <summary>#125 TURNWALL-C (Karthik, Nov 10): ball arrival. In the last preBallWindowS125c before the ball (rig.ballTau, before the
        /// ball is rounded) the visual roll goes to the turn edge (lean into the turn, toward the centreline) and is floored at
        /// preBallRollDeg125c x smoothstep(1 - ballTau / window), rate preBallRateDegPerS125c (220 deg/s = 3.7 deg/frame at 60 fps, inside b9.1).
        /// 60 deg = footage body lean at the ball, Nate Smith 41 off (92qKEvK3nDw) f330/406/486/556/711: 66/62/62/59/54 deg (mean 61).
        /// Fixes paths that reached the ball under-rolled (auto 43 OFF ~40 deg, human 15@36 ball 1 18 deg). 0 = off. Visual only.</summary>
        public float preBallRollDeg125c = 60f, preBallWindowS125c = 0.7f, preBallRateDegPerS125c = 220f;
        /// <summary>POSE-206 (gap #2, Justin build-205 capture): visual ski edge. The root roll the player sees is leanRightDeg up to
        /// visEdgeKneeDeg206, then only visEdgeAboveW206 of the excess, so the 58-61 deg ball/apex roll reads ~42 deg (MASTER-PASS v2.7
        /// apex 42 +/-6) and the 32-40 deg wake roll is unchanged. Spray, the turn wall, audio, cams and the shadow still use the
        /// uncompressed leanRightDeg (Scott's wall ruling). Visual only: SkierSim never reads either value. visEdgeKneeDeg206 <= 0 = off.</summary>
        public float visEdgeKneeDeg206 = 36f, visEdgeAboveW206 = 0.25f;
        [System.NonSerialized] Vector3 sprayUp206; [System.NonSerialized] bool sprayUpSet206;
        public float VisEdgeDeg206 { get; private set; }
        float VisEdge206(float deg) { float a = Mathf.Abs(deg); if (visEdgeKneeDeg206 <= 0f || a <= visEdgeKneeDeg206) return deg; return Mathf.Sign(deg) * (visEdgeKneeDeg206 + (a - visEdgeKneeDeg206) * visEdgeAboveW206); }

        static readonly int ID_Time = Shader.PropertyToID("_SVTime"), ID_Wake = Shader.PropertyToID("_WakePts"),
            ID_WakeN = Shader.PropertyToID("_WakeCount"), ID_Ski = Shader.PropertyToID("_SkiPts"),
            ID_SkiN = Shader.PropertyToID("_SkiCount"), ID_Boat = Shader.PropertyToID("_BoatPos"), ID_BoatFwd = Shader.PropertyToID("_BoatFwd"),
            ID_WakeLambda = Shader.PropertyToID("_WakeLambda"), ID_WakeAmp = Shader.PropertyToID("_WakeAmp"),
            ID_SkierCover = Shader.PropertyToID("_SVSkierCover"), ID_WaterClipY = Shader.PropertyToID("_SVWaterClipY");
        // 211 Wave 3: WakeAmpToday is the WaterV5 material value (SkiViewBuilderEnv.cs :650), a crest-slope
        // scale, not a measured height in metres. Ski scales are tuning values (slalom + jump flatter / lighter
        // rooster; trick keeps today). Citations in README-211-wake-drop.md.
        const float WakeAmpToday = 0.8f, WakeAmpSkiScale = 0.5f, RoosterSkiScale = 0.5f, SprayConeToday = 16f, SprayConeSki = 11f;

        void OnEnable() { if (Application.isPlaying) Init(); }

        public void Init()
        {
            SkierSim.GateLog = m => Debug.Log("[SkiView] gates: " + m);
            if (path == null || path.Count == 0) return;
            EnsureIslandCentres();   // b10.7: scenes predate the field; load from Resources so mouth/channel math works in WebGL
            LakeFinish216.Apply(this);
            SkiViewNewLakes.EnsureApplied();
            LoadCameraPref();   // pass 17
            boatS = path.FindS(StartDir, startProgress);
            boatPos = path.Position(boatS); boatFwd = path.Tangent(boatS);
            prevHeading = Heading(boatFwd);
            sim = new SkierSim { ropeIndex = 0, ropeM = SkierSim.ROPE_M[0], theta = 0.25f };
            ropeTarget = sim.ropeM;
            ApplySetup();   // b9: saved ski / starting rope / speed
            SkiViewClinic.TryResumePending(this);
            mode = Mode.Turn; passes = 0; cleanPasses = 0; bestBuoys = 0; simTime = 0; wakeN = 0; skiN = 0;
            actionT = 0f; throttle = 1f; DropReset();
            PlaceSkier(); skierPrev = skierPos;
            if (Application.isPlaying) { mode = Mode.DeepStart; throttle = 0.25f; dwsPatchDone = false; }
            FixRampVisualHeight();   // jump-control-20261110 v2: un-sink Ramp_V1 and fit the ramp visuals to rampHeight (see SkiViewGame.Ramp.cs)
            if (jumpOnly && jumpRamp != null) { jumpMode = true; SetJumpGear(true); JumpGeometry(); }
            if (rampJumpModeOnly && jumpRamp != null && !jumpMode) jumpRamp.gameObject.SetActive(false);   // T26
            for (int i = 0; i < splash.Length; i++) splash[i] = Vector4.zero;   // the game opens with a deep-water start (captures skip it)
            banner = lakeName.ToUpperInvariant() + " · " + SkiViewBranding.SkierName + " · " + SkierSim.ROPE_LABEL[sim.ropeIndex] + " · " + SkiView.UI.SkiViewUI.SpeedMph(RunMph).ToUpperInvariant(); bannerT = 4f;
            if (Application.isPlaying)
            {
                // A click on the cut can unfocus the canvas. Unity 6 stops the player unless this is set.
                Application.runInBackground = true;
                if (Time.maximumDeltaTime < SimFrameCap) Time.maximumDeltaTime = SimFrameCap;
                SkiView.UI.SkiViewUI.Ensure(this)?.ShowCamToast(camMode); SkiAudio.Ensure(this);   // pass 18: UI Toolkit overlay + run-start view toast
            }
            EnsureHair125(); SetHair125(jumpMode); EnsureGear125(); SetGear125(jumpMode); ApplyColin125();   // #125 Diego REVIEW-1 #1: hair in plain slalom too
            ApplyAthleteArg();   // r5: faces/hair/vest AFTER hair+gear spawn
            solidRends = null;
            inited = true;
            ApplyArgs();   // pass 19: URL / command-line capture params
            if (AthleteIdx >= 0) SetAthlete(AthleteIdx);   // r5b: re-assert after Args/ApplySetup
            if (Application.isPlaying) PrewarmTrickAndJumpGear();   // P0: load trick/jump gear & textures at lake load, never mid-play
            if (rig) rig.ResetSmoothing();   // #125 DT0-HOLD-v1: init snaps the rig smoothers
            ApplyVisuals(true);
        }

        static float Heading(Vector3 f) => Mathf.Atan2(f.x, f.z);

        void Update()
        {
            if (!Application.isPlaying) return;
            if (!inited) Init();
#if UNITY_STANDALONE && !UNITY_EDITOR
            // 210 motion-lag (db2e4a4): the PC quality level ships vSyncCount 0 and no targetFrameRate, so Win64 free-ran far above the
            // 60 Hz panel with tearing while the skier, boat and rig only move on 60 Hz sim steps.
            // Lock to the display; re-asserted because SetQualityLevel (SkiViewResolution, settings menu) resets it.
            if (QualitySettings.vSyncCount != 1) { QualitySettings.vSyncCount = 1; Application.targetFrameRate = -1; }
#endif
            SkiViewGcTrace.Begin("SkiView.ReadInputAndStep");
            ReadInputAndStep(Time.deltaTime);
            SkiViewGcTrace.End("SkiView.ReadInputAndStep");
            // P1a render interpolation (Fix Your Timestep): present the state blended between the previous and current
            // 60 Hz sim steps by the leftover accumulator fraction. Skier root, boat, rope, handle and cameras all derive from
            // these fields inside ApplyVisuals, so they stay mutually consistent. The rig/lean smoothers get a presentation time
            // that advances every render frame, so they no longer hold on 0-step frames (DT0-HOLD) and jump on step frames.
            SkiViewGcTrace.Begin("SkiView.ApplyVisuals");
            if (RenderInterp && interpReady) { PresentBegin(); try { ApplyVisuals(false); } finally { PresentEnd(); } }
            else ApplyVisuals(false);
            SkiViewGcTrace.End("SkiView.ApplyVisuals");
#if UNITY_EDITOR || SKIVIEW_PERFLOG
            SkiViewPerfLog.Tick(this);
#endif
        }

        /// <summary>P1a: render interpolation between sim steps (on by default; -nointerp turns it off for A/B).</summary>
        public static bool RenderInterp = !System.Environment.CommandLine.Contains("-nointerp");
        bool interpReady;
        Vector3 iPrevSkierPos, iPrevSkierVel, iPrevBoatPos, iPrevBoatFwd; float iPrevBoatS;
        Vector3 iCurSkierPos, iCurSkierVel, iCurBoatPos, iCurBoatFwd; float iCurBoatS, iCurSimTime;
        float iPrevLat, iPrevOmega, iPresLat, iPresOmega;
        float PresLateral => presenting && SkiFeatureFlags.W1CamFeel ? iPresLat : (sim != null ? sim.Lateral : 0f);
        float PresOmega => presenting && SkiFeatureFlags.W1CamFeel ? iPresOmega : (sim != null ? sim.omega : 0f);
        /// <summary>Last presentation alpha (0..1) for profiling logs.</summary>
        public float InterpAlpha { get; private set; }
        void SnapshotPrev()
        {
            iPrevSkierPos = skierPos; iPrevSkierVel = skierVel; iPrevBoatPos = boatPos; iPrevBoatFwd = boatFwd; iPrevBoatS = boatS;
            iPrevLat = sim != null ? sim.Lateral : 0f; iPrevOmega = sim != null ? sim.omega : 0f;
            interpReady = true;
        }
        bool presenting;
        void PresentBegin()
        {
            presenting = true;
            iCurSkierPos = skierPos; iCurSkierVel = skierVel; iCurBoatPos = boatPos; iCurBoatFwd = boatFwd; iCurBoatS = boatS; iCurSimTime = simTime;
            float a = Mathf.Clamp01(acc / FIXED);
            // a teleport (run reset, pass start, skip, drop setup) outside FixedStep: show the current state, never blend across it
            if ((skierPos - iPrevSkierPos).sqrMagnitude > 4f || (boatPos - iPrevBoatPos).sqrMagnitude > 4f || Mathf.Abs(boatS - iPrevBoatS) > 3f) { SnapshotPrev(); a = 1f; }
            InterpAlpha = a;
            float curLat = sim != null ? sim.Lateral : 0f, curOm = sim != null ? sim.omega : 0f;
            if (a >= 0.9999f) { iPresLat = curLat; iPresOmega = curOm; return; }
            iPresLat = Mathf.LerpUnclamped(iPrevLat, curLat, a);
            iPresOmega = Mathf.LerpUnclamped(iPrevOmega, curOm, a);
            skierPos = Vector3.LerpUnclamped(iPrevSkierPos, iCurSkierPos, a);
            skierVel = Vector3.LerpUnclamped(iPrevSkierVel, iCurSkierVel, a);
            boatPos = Vector3.LerpUnclamped(iPrevBoatPos, iCurBoatPos, a);
            Vector3 bf = Vector3.Slerp(iPrevBoatFwd, iCurBoatFwd, a); boatFwd = bf.sqrMagnitude > 1e-6f ? bf.normalized : iCurBoatFwd;
            boatS = Mathf.LerpUnclamped(iPrevBoatS, iCurBoatS, a);
            simTime = iCurSimTime - (1f - a) * FIXED;   // presentation time: monotonic, advances every render frame
        }
        void PresentEnd()
        {
            presenting = false;
            skierPos = iCurSkierPos; skierVel = iCurSkierVel; boatPos = iCurBoatPos; boatFwd = iCurBoatFwd; boatS = iCurBoatS; simTime = iCurSimTime;
        }

        float steerInput; readonly SkiCarveInput carveInput = new SkiCarveInput(); readonly System.Collections.Generic.HashSet<int> uiFingers = new System.Collections.Generic.HashSet<int>(); bool mouseOnUi;
        /// <summary>210 cam-steer verify: last steer applied this FixedStep (+1 = left). FeedSteer injects a recorded tape.</summary>
        public float LastSteer { get; private set; }
        public void FeedSteer(float s) { steerInput = Mathf.Clamp(s, -1f, 1f); }
        void ReadInputAndStep(float dt)
        {
            SkiViewGcTrace.Begin("SkiView.Input.Sample");
            SkiFeatureFlags.EnsureLoaded();   // Wave 2/3 switches: one bool check after the first frame
            float s = 0;
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) s += 1;
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) s -= 1;
            // pass 19 touch guard: a finger that lands on a kit button (CAM, pause, skip pill, menus) is owned by the UI until it lifts -
            // it never steers or taps, even when it slides off the button. Without the kit, the old top strip stays the HUD.
            bool kit = SkiView.UI.SkiViewUI.Instance != null; float strip = kit ? 1.01f : 0.82f;
            int activeTouchSteer = 0; float touchSum = 0f;
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began && (t.position.y > Screen.height * strip || SkiView.UI.SkiViewUI.Blocks(t.position))) uiFingers.Add(t.fingerId);
                bool owned = uiFingers.Contains(t.fingerId);
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) { uiFingers.Remove(t.fingerId); carveInput.NoteTouchEnded(t.fingerId); }
                if (owned || SkiView.UI.SkiViewUI.Blocks(t.position)) continue;
                int sideDir = t.position.x < Screen.width * 0.5f ? 1 : -1;
                if (t.phase == TouchPhase.Began) carveInput.NoteTouchBegan(t.fingerId, sideDir, sim != null ? sim.theta : 0f, mode == Mode.Pass && SkiFeatureFlags.W2TouchBuffer);
                touchSum += sideDir; activeTouchSteer++;
            }
            if (activeTouchSteer > 0) s += SkiFeatureFlags.W2TouchBuffer ? carveInput.ResolveTouchSteer(touchSum, activeTouchSteer) : touchSum;   // switch off = pre-Wave-2 summing
            if (Input.GetMouseButtonDown(0)) mouseOnUi = Input.mousePosition.y > Screen.height * strip || SkiView.UI.SkiViewUI.Blocks(Input.mousePosition);
            if (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0)) mouseOnUi = false;
            // panel.Pick allocates. Skip it on frames with no mouse button, where mouseFree cannot change steer or tap.
            bool mouseBusy = Input.GetMouseButton(0) || Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0);
            bool mouseFree = !mouseBusy || (!mouseOnUi && !SkiView.UI.SkiViewUI.Blocks(Input.mousePosition));
            if (Input.touchCount == 0 && Input.GetMouseButton(0) && Input.mousePosition.y < Screen.height * strip && mouseFree)
                s += Input.mousePosition.x < Screen.width * 0.5f ? 1 : -1;
            DropKeys();
            LatchTrickKeys();
            if (Input.GetKeyDown(KeyCode.P) && !ChallengeActive) autopilot = !autopilot;
            if ((W3.TrickKeys ? W3CamKeyDown() : Input.GetKeyDown(KeyCode.C)) && !(SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false)) CycleCamera();   // Wave 3 w3_trick_keys: Trick mode cycles on V
            if (Input.GetKeyDown(KeyCode.V) && !(SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false) && SkiView.Wave3.W3KeysCam.AthleteOnV(W3.TrickKeys, trickMode)) CycleAthlete();   // store rebase: V stays CycleAthlete in every mode (W3KeysCam.CameraMovesToV = false)
            if (Input.GetKeyDown(KeyCode.B) && !(SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false)) CycleCurrentModeSki();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            SideCamKeys211();   // REF211-POSE-FIX: F8 debug side camera, dev/editor only
#endif
            // pass 14: jump button = Space or a tap / click below the HUD strip (cut on the approach, pop on the ramp)
            bool menu = SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false;
            bool tap = !menu && !trickMode && !RopeChoiceOpen && (Input.GetKeyDown(KeyCode.Space) || (Input.touchCount == 0 && Input.GetMouseButtonDown(0) && mouseFree));
            for (int i = 0; i < Input.touchCount; i++) { var t = Input.GetTouch(i); if (t.phase == TouchPhase.Began && !uiFingers.Contains(t.fingerId) && !menu) tap = true; }
            if (tap && mode == Mode.Jump) JumpPress();
            // b9.1: a tap / steer no longer skips the island turn (it teleported the boat to the run-in); only the SKIP pill does
            else if (tap && jumpMode && mode == Mode.Turn) JumpArm();   // jump mode: an early press is kept for the next approach (no skip, which blocked the run)
            else if (Input.GetKeyDown(KeyCode.Space) && mode == Mode.Turn) skipTurn = true;
#if SKIVIEW_GAMEPAD_A11Y
            s = A11ySteer(s, activeTouchSteer > 0 ? (SkiFeatureFlags.W2TouchBuffer ? carveInput.ResolveTouchSteer(touchSum, activeTouchSteer) : touchSum) : 0f, dt);   // W3-09 pad / touch-sensitivity bridge
#endif
            steerInput = Mathf.Clamp(s, -1, 1);
            SkiViewGcTrace.End("SkiView.Input.Sample");
            SkiViewGcTrace.Begin("SkiView.Input.Advance");
            Advance(dt);
            SkiViewGcTrace.End("SkiView.Input.Advance");
        }

        /// <summary>Advance the simulation by dt seconds of real time (fixed 60 Hz substeps).</summary>
        public void Advance(float dt)
        {
            lastFrameDt = dt;
            float scale = timeScale * (mode != Mode.Pass && mode != Mode.Jump && skipTurn ? 3f : 1f);
            float cap = mode == Mode.Jump ? SimFrameCap : 0.1f;
            int n = CountFixedSteps(ref acc, dt, scale, cap, FIXED);
            for (int i = 0; i < n; i++) FixedStep(FIXED);
        }

        /// <summary>Non-finite dt or scale cannot poison the accumulator.</summary>
        public static int CountFixedSteps(ref float acc, float frameDt, float scale, float cap, float fixedDt)
        {
            if (float.IsNaN(frameDt) || float.IsInfinity(frameDt) || frameDt < 0f) frameDt = 0f;
            if (!(scale >= 0f)) scale = 1f;
            if (!(cap > 0f)) cap = 0.1f;
            acc += Mathf.Min(frameDt, cap) * scale;
            if (!(acc >= 0f)) acc = 0f;
            int n = 0;
            while (acc >= fixedDt && n < 256) { acc -= fixedDt; n++; }
            return n;
        }

        /// <summary>Used by the headless capture script.</summary>
        public void SimulateFor(float seconds) => SimulateFor(seconds, true);
        public void SimulateFor(float seconds, bool applyVisuals)
        {
            if (!inited) Init();
            int n = Mathf.RoundToInt(seconds / FIXED);
            for (int i = 0; i < n; i++) FixedStep(FIXED);
            if (applyVisuals) ApplyVisuals(true);
        }

        void FixedStep(float dt)
        {
            SnapshotPrev();   // P1a: state before this step = interpolation 'prev'
            AccountsTick(dt);   // hold item 11: run log sampling
            simTime += dt;
            SkiViewEvents.Tick(simTime);   // SkiViewEvents (observe-only): step counter + event time stamp
            bannerT -= dt; coachT -= dt;
            if (mode == Mode.Turn) dwsUpT += dt;
            // throttle: idles back after a fall, ramps up through the deep-water start
            if (mode == Mode.DeepStart) throttle = Mathf.Lerp(dwsFrom, 1f, Mathf.SmoothStep(0f, 1f, actionT / dwsDuration));
            else if (mode == Mode.Sink) throttle = Mathf.Lerp(throttle, sinkIdleThrottle, 1f - Mathf.Exp(-dt / 0.55f));   // off the throttle
            else throttle = Mathf.MoveTowards(throttle, mode == Mode.Fallen ? 0.3f : 1f, 0.4f * dt);
            float v = path.Speed(boatS) * SpeedMul * throttle;
            if (mode == Mode.Sink && spinSink) v = spinSeen && !path.InSpin(boatS) ? Mathf.Min(path.Speed(boatS), SPIN_IDLE) : path.Speed(boatS);
            if (jumpMode && path.Speed(boatS) > 14f) v = jumpBoatKmh / 3.6f * throttle;   // jump: 54 km/h on the straights
            if (trickMode && path.Speed(boatS) > 8f) v = trickBoatKmh / 3.6f * throttle;   // tricks: skier-chosen km/h
            if (!DropBoatStep(dt)) { boatS = path.Wrap(boatS + v * dt); boatPos = path.Position(boatS); boatFwd = path.Tangent(boatS); }   // b9.1a: the boat circles back off the loop
            float h = Heading(boatFwd);
            float dpsi = Mathf.DeltaAngle(prevHeading * Mathf.Rad2Deg, h * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            prevHeading = h;

            float prog = path.Progress(boatS);
            int dir = path.Dir(boatS);
            Vector3 cf = path.CourseFwd(dir);
            float lat = Vector3.Cross(cf, boatPos).y;
            bool onLine = Mathf.Abs(lat) < 6f && Vector3.Dot(boatFwd, cf) > 0.97f;
            JumpBoatAndTrigger(dt, onLine, dir);   // pass 13: jump lane offset + jump-run trigger (jump mode only)
            TrickBoatAndTrigger(dt, onLine, dir);  // b10.11 tricks Phase A

            // start a pass when the boat is lined up and at speed on the run-in to the pre-gates (184.5 m from centre).
            // Session 2 lake is 670 m tip to tip, so the straight run-in is ~30 m (was 55 m on the 840 m trace).
            bool baseStart211 = !jumpMode && !trickMode && mode == Mode.Turn && onLine && prog > -214f && prog < -passWindowLate;
            if (PassStartGate211(baseStart211, !jumpMode && !trickMode && mode == Mode.Turn, lat, Vector3.Dot(boatFwd, cf), prog, path.Progress(boatS + Mathf.Max(0f, v) * dt), dt, out string psWhy211))   // QAFIX-210m4b: same condition; SKIVIEW_PASSGATE211=1 adds Ray's on-line hold (SkiViewGame.PassGate211.cs)
            {
                passDir = dir; mode = Mode.Pass; skipTurn = false; turnaround = false;
                slalomPassAssisted = autopilot;   // jump-control v3: latch per pass (SkiViewGame.RunAssist.cs)
                slalomPassDeepLink = DeepLinkRun;   // jump-control v3b: ?at= runs never write a PB (set here, after the reset above)
                sim.ropeM = ropeTarget;
                sim.BeginPass();
#if SKIVIEW_W3_CLINICS_COACH
                SkiViewMicroCoach.BeginRun(SkiViewMicroCoach.Discipline.Slalom);   // W3-11
#endif
                if (SkiViewClinic.Track) SkiViewClinic.BeginPassSamples();   // W3-02: Clinic run telemetry (passive, reads sim only)
                PassStartLog211(psWhy211, lat, Vector3.Dot(boatFwd, cf), prog);   // QAFIX-210m4b: pass-start log (theta, laterals, boat heading/dot)
                AccountsSlalomBegin();   // hold item 11: run ticket at the start of every scored pass
                banner = $"PASS {passes + 1} · {SkierSim.ROPE_LABEL[sim.ropeIndex]} · {MphTag} · {Bound(cf)}"; bannerT = 2.5f;
            }

            // spin-turn end: the boat comes off the plane into the idle stretch -> the skier lets the boat settle and sinks
            if (mode == Mode.Turn && dropPh == 0 && path.spins != null && path.Speed(boatS) < 6f && path.SpinAhead(boatS, 20f) && !path.InSpin(boatS - 25f) && path.Progress(boatS) > dropStartProgM)   // C: not during a drop pull-out, never before the end pre-gate (Harrow Pond)
            { BeginSink(); spinSink = true; spinSeen = false; spinCall = true;   // pass 19 (tutorial-script 5b/5c): call plate SPIN TURN -> SET UP · <rope> OFF + the skip pill, no banner
              if (PlayerPrefs.GetInt("sv.coach.spin", 0) == 0) { CoachLine = "The boat swings round and takes you back down the course."; coachT = 6f; PlayerPrefs.SetInt("sv.coach.spin", 1); PlayerPrefs.Save(); } }

            DropTick(dt);
            if (dropPh >= 2 && mode == Mode.Sink) DropFloatStep(dt);
            else if (mode == Mode.Sink && spinSink)
            {
                // spin turn: floats on the slack line (a rope can only pull) while the boat pivots round him, then deep-water starts
                actionT += dt; sim.omega = 0f; sim.lean = 0f;
                if (path.InSpin(boatS)) spinSeen = true;
                skierPrev = skierPos;
                Vector3 pyl = Pylon(); Vector3 vec = skierPos - pyl; vec.y = 0f; float dist = vec.magnitude;
                if (actionT < 1.2f) { sim.theta *= Mathf.Exp(-1.6f * dt); PlaceSkier(); }
                else
                {
                    if (dist > sim.Radius) { vec *= sim.Radius / dist; skierPos = pyl + vec; skierPos.y = 0f; }
                    Vector3 right = Vector3.Cross(Vector3.up, boatFwd);
                    sim.theta = Mathf.Atan2(-Vector3.Dot(vec, right), Vector3.Dot(vec, -boatFwd));
                }
                skierVel = (skierPos - skierPrev) / dt;
                bool taut = dist >= sim.Radius * 0.9f && Mathf.Abs(sim.theta) < 1.2f;
                if ((actionT >= sinkDuration && spinSeen && !path.InSpin(boatS) && taut) || actionT > 75f)
                {
                    sim.theta = Mathf.Clamp(sim.theta, -1.2f, 1.2f); spinSink = false;
                    mode = Mode.DeepStart; dwsFrom = Mathf.Clamp01(v / Mathf.Max(0.5f, path.Speed(boatS))); actionT = 0f; dwsPatchDone = false; banner = "DEEP-WATER START"; bannerT = 2f;
                }
            }
            else if (mode == Mode.Sink)
            {
                // glide and sink: the line goes slack as the boat comes off the plane, he drifts in straight behind and settles
                // into the water in the start crouch, handle in hand
                actionT += dt;
                sim.theta *= Mathf.Exp(-1.6f * dt); sim.omega = 0f; sim.lean = 0f;
                skierPrev = skierPos; PlaceSkier(); KeepSkierOnWater(); skierVel = (skierPos - skierPrev) / dt;
                if (actionT >= sinkDuration) { mode = Mode.DeepStart; dwsFrom = throttle; actionT = 0f; dwsPatchDone = false; banner = "DEEP-WATER START"; bannerT = 2f; }
            }
            else if (mode == Mode.DeepStart)
            {
                // deep-water start: the rope comes tight and the skier is dragged up straight behind the boat
                actionT += dt;
                if (SkiViewClinic.TrackDws) SkiViewClinic.NoteDws(actionT, DwsDepth);   // W3-02: stable-stance clock (passive)
                skierPrev = skierPos; PlaceSkier(); DwsBlend(dt); KeepSkierOnWater(); skierVel = (skierPos - skierPrev) / dt;
                if (actionT >= dwsDuration) {
                    if (SkiViewClinic.Active && SkiViewClinic.ActiveLessonId == "deep_water_start")
                        SkiViewClinic.NotifyDeepStartOutcome(this, true);
                    mode = Mode.Turn; dwsUpT = 0f; leanRightDeg = 0f; waterLift125 = 0f; rollLimit = 70f; banner = "UP! · NEXT PASS AFTER THE TURN"; bannerT = 2f; }
            }
            else if (mode == Mode.Jump) JumpStep(dt);
            else if (mode == Mode.Trick) { sim.theta = Mathf.Clamp(sim.theta - dpsi, -1.5f, 1.5f); TrickStep(dt); }
            else if (mode != Mode.Fallen)
            {
                // the skier lags the boat's heading change (rope frame rotates under him)
                bool inPass = mode == Mode.Pass;
                float thMax = inPass ? 1.62f : 1.4f;   // reach v2: in the course use the sim's own limit (1.4 capped 41 off at 11.38 m, inside the 11.5 m balls)
                sim.theta = Mathf.Clamp(sim.theta - dpsi, -thMax, thMax);
                sim.boatSpeedMs = Mathf.Max(8f, path.Speed(boatS));   // r5: turn-in / pull-out timing scales with boat speed
                if (inPass && autopilot) slalomPassAssisted = true;   // jump-control v3: autopilot at any point of the pass
                sim.apEnabled = !inPass || autopilot;   // AP-RETUNE: the look-ahead autopilot only runs when its steer is used
                sim.apBoatV = v;   // AP-RETUNE v2: the look-ahead times the balls off the actual boat speed (path speed x mph x throttle)
                float auto = sim.AutoSteer(inPass);
                float steer;
                if (inPass) steer = autopilot ? auto : carveInput.StepSlalomSteer(steerInput, dt, sim.ropeIndex, sim.theta, sim.omega, SkiFeatureFlags.W2CarveCurve, SkiFeatureFlags.W2TouchBuffer);
                else steer = (steerInput != 0 && !autopilot) ? Mathf.Clamp(steerInput * 0.6f + auto * 0.4f, -1, 1) : auto;
                if (DropPullingOut) steer = DropSteer();   // b9.1a: pull out wide to the tree side
                LastSteer = steer;
                sim.Step(dt, steer, inPass ? 1f : 0.8f, dpsi / dt);   // W2: heading rate for the slack tension proxy (ignored with SKIVIEW_W2_* OFF)
                PlayBoxWall(dt);   // pass 19
                skierPrev = skierPos;
                PlaceSkier();
                if (!inPass) KeepSkierOnWater();
                skierVel = (skierPos - skierPrev) / dt;
                {
                    Vector3 vh = skierVel; vh.y = 0f;
                    if (vh.magnitude > 2f)
                    {
                        float hd = Mathf.Atan2(vh.x, vh.z);
                        if (!float.IsNaN(headPrev)) { float d = Mathf.DeltaAngle(headPrev * Mathf.Rad2Deg, hd * Mathf.Rad2Deg) * Mathf.Deg2Rad / dt; headRate = Mathf.Lerp(headRate, Mathf.Clamp(d, -4f, 4f), 1f - Mathf.Exp(-dt / 0.12f)); }
                        headPrev = hd;
                    }
                }
                if (inPass)
                {
                    Vector3 pcf = path.CourseFwd(passDir);
                    Vector3 right = Vector3.Cross(Vector3.up, pcf);
                    float a = Vector3.Dot(skierPos, pcf);
                    float sx211 = Vector3.Dot(skierPos, right), sz211 = -(a + SkierSim.COURSE_LENGTH * 0.5f);
                    sim.CheckCourse(sx211, sz211);
#if SKIVIEW_W3_CLINICS_COACH
                    SkiViewMicroCoach.SampleSlalom(sim);   // W3-11 read-only, 0 B
#endif
                    if (SkiViewClinic.Track) SkiViewClinic.SamplePass(sim, FIXED);   // W3-02: before EndPass so the last step counts (passive)
                    if (SkiFeatureFlags.W2BuoyBeats) TickWave2Beats(dt);   // Wave 2 diegetic beats (before EndPass resets the detector)
                    PassTrack211(sx211, sz211); if (sim.passDone || sim.fallen) PassTrackEnd211();   // QAFIX-210m4b: B1 lateral + ball-to-ball log
                    if (sim.passDone) { EndPass(true); if (!SkiViewClinic.Active && !ChallengeActive && !BeginDrop(sim.last.clean) && (path.SpinAhead(boatS, 220f) || !jumpMode)) turnaround = true; }   // b9.1 / b10.17: Clinic & Challenge skip rope-choice drop
                    else if (sim.fallen) EnterFall();
                    else if (path.Progress(boatS) > 250f || Vector3.Dot(boatFwd, pcf) < 0.5f) { sim.Fall("Ran out of course"); EnterFall(); }
                }
            }
            else
            {
                fallT -= dt; actionT += dt;
                if (actionT >= fallGripBreakT && actionT - dt < fallGripBreakT) SkiViewEvents.Emit(SkiViewEventKind.HandleRelease, SkiViewEventSrc.Game, 0, 0, sim.ropeIndex, 1, fallGripBreakT);   // SkiViewEvents (observe-only): Index 1 = fall grip break, the step the handle detaches (rope slack, :1081/:1086)
                skierVel *= Mathf.Exp(-2.5f * dt);
                skierPos += skierVel * dt;
                // the boat comes back round and the skier gets up with a deep-water start
                if (fallT <= 0)
                {
                    if (jumpMode && !JumpResultsOpen && JumpPassCount < JUMP_PASSES && jumpRamp != null) { BeginJumpRun(false); return; }
                    // b10.2: get up from where he fell - the rope swings him in behind the boat during the DWS (was a 14 m snap onto the line)
                    fallPresentLatched = false; fallPresent = FallPresentMode.Generic; if (rig != null) rig.SetFallPresent(0);
                    skiFloatDir = Vector3.zero;   // the ski goes back under the boots for the deep-water start
                    if (rig != null) rig.RestoreSkiAfterFall();
                    sim.Recover(); floatPos = skierPos; floatPos.y = 0f;
                    { Vector3 vec = floatPos - Pylon(); vec.y = 0f; Vector3 rr = Vector3.Cross(Vector3.up, boatFwd); sim.theta = Mathf.Clamp(Mathf.Atan2(-Vector3.Dot(vec, rr), Vector3.Dot(vec, -boatFwd)), -1.0f, 1.0f); sim.omega = 0f; }
                    mode = Mode.DeepStart; dwsFrom = 0.25f; actionT = 0f; dwsPatchDone = false; leanRightDeg = 0f; waterLift125 = 0f; rollLimit = 70f; PlaceSkier(); dwsBlendT = 0f; DwsBlend(1e-4f); skierPrev = skierPos; banner = "DEEP-WATER START"; bannerT = 2f; }
            }

            // rope shortening while the boat is slow in the turn (1.5 s reel-in)
            if ((mode == Mode.Turn || mode == Mode.Sink) && Mathf.Abs(sim.ropeM - ropeTarget) > 0.001f && v < 10f)
                sim.ropeM = Mathf.MoveTowards(sim.ropeM, ropeTarget, Mathf.Abs(SkierSim.ROPE_M[0] - SkierSim.ROPE_M[1]) / 1.5f * dt);

            // wake + spray trails for the water shader
            wakeT -= dt; skiT -= dt;
            if (wakeT <= 0)
            {
                wakeT = 0.25f;
                Vector3 stern = boatPos + boatFwd * (boatWake != null ? boatWake.localPosition.z : -3.0f);   // WakeEmitter (transom, waterline)
                Push(wake, ref wakeN, new Vector4(stern.x, v, stern.z, simTime));
            }
            if (skiT <= 0 && mode != Mode.Fallen)
            {
                skiT = 0.1f;
                Push(skiTrail, ref skiN, new Vector4(skierPos.x, Mathf.Min(1f, skierVel.magnitude / 20f), skierPos.z, simTime));
            }
        }

        static void Push(Vector4[] arr, ref int n, Vector4 p)
        {
            for (int i = arr.Length - 1; i > 0; i--) arr[i] = arr[i - 1];
            arr[0] = p; n = Mathf.Min(n + 1, arr.Length);
        }

        static void EmitBurst(ParticleSystem ps, Vector3 at, int n, Vector3 baseVel, float spreadH, float upMin, float upMax, float sizeMul, System.Random rnd)
        {
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < n; i++)
            {
                // pass 15: softer core - births spread over a 0.6 m disc and fewer near-zero lateral speeds (was a 0.25 m point
                // with sqrt-distributed spread, which stacked many translucent sheets into one bright blob)
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f, h = Mathf.Lerp(0.35f, 1f, Mathf.Sqrt((float)rnd.NextDouble())) * spreadH;
                ep.position = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.6f * Mathf.Sqrt((float)rnd.NextDouble());
                ep.velocity = baseVel + new Vector3(Mathf.Cos(a) * h, Mathf.Lerp(upMin, upMax, (float)rnd.NextDouble()), Mathf.Sin(a) * h);
                ep.startSize = ps.main.startSize.constantMax * Mathf.Lerp(0.5f, 1f, (float)rnd.NextDouble()) * sizeMul;
                ps.Emit(ep, 1);
            }
        }
        readonly System.Random fxRnd = new System.Random(1234);

        /// <summary>Pass 12: splash sources for the water shader, crash / plow particles, and the ski floating free after a fall.</summary>
        void WaterFx()
        {
            float bdt = lastFxT < 0f ? 0f : Mathf.Clamp(simTime - lastFxT, 0f, 1.5f); lastFxT = simTime;
            RampWaterFx(bdt);
            for (int i = 0; i < splash.Length; i++) if (splash[i].w > 0f && simTime - splash[i].z > 8f) splash[i] = Vector4.zero;
            splash[1] = Vector4.zero; splash[3] = Vector4.zero;   // continuous sources are re-set every frame
            Vector3 flat = skierPos; flat.y = 0f;
            if (mode == Mode.Fallen)
            {
                if (!fallPresentLatched)
                {
                    skiFloatDir = Vector3.zero;   // Jump path never hits EnterFall reset
                    LatchFallPresent(sim.message);
                }
                // Splash sheet at fallImpactT (unchanged); ski detach timing is typed (FALLS-211)
                if (!impactDone && actionT >= fallImpactT)
                {
                    impactDone = true;
                    impactPos = flat + fallFace * 0.9f;
                    splash[0] = new Vector4(impactPos.x, impactPos.z, simTime, 1f); splash[2] = Vector4.zero;
                    // the crash: a sheet thrown up and forward, and droplets everywhere
                    EmitBurst(crashSheet, impactPos, 80, fallFace * 1.3f, 1.3f, 1.1f, 2.2f, 1f, fxRnd);
                    EmitBurst(crashDrops, impactPos, 120, fallFace * 1.6f, 2.0f, 1.2f, 2.8f, 1f, fxRnd);
                    EmitBurst(crashMist, impactPos + Vector3.up * 0.4f, 24, fallFace * 0.9f, 1.5f, 0.45f, 1.5f, 1f, fxRnd);
                }
                // Typed ski pop (F3 early / F1 after vault / F4 at body impact / Generic at fallImpactT)
                if (skiFloatDir.sqrMagnitude < 1e-6f && actionT >= fallSkiDetachT)
                {
                    if (!impactDone) { impactPos = flat + fallFace * 0.9f; }
                    Vector3 side = Vector3.Cross(Vector3.up, fallFace);
                    skiFloatPos = impactPos - side * 2.6f - fallFace * 0.4f; skiFloatDir = (fallFace - side * 0.35f).normalized;
                }
                if (actionT > 1.6f) splash[1] = new Vector4(flat.x, flat.z, simTime - (actionT - 1.6f), -1f);   // treading: rings around him
                if (impactDone && JumpGearOn) JumpSkisFloat(flat);
                bool skiDetached = skiFloatDir.sqrMagnitude > 1e-6f;
                if (skiDetached && ski != null && !JumpGearOn)
                {
                    float tt = Mathf.Max(0f, actionT - fallSkiDetachT);
                    Vector3 drift = skiFloatDir * (0.35f * (1f - Mathf.Exp(-tt * 0.6f)));
                    Vector3 rest = skiFloatPos + drift;
                    rest.y = 0.08f + Mathf.Sin(simTime * 2.3f) * 0.012f;   // ski floats on the surface, above the waterline clip
                    float pop = Mathf.Clamp01(tt / 0.45f);
                    Vector3 from = flat; from.y = 0.12f;
                    Vector3 p = Vector3.Lerp(from, rest, pop) + Vector3.up * (Mathf.Sin(pop * Mathf.PI) * 0.35f);
                    p.y = Mathf.Min(p.y, 0.42f);
                    Quaternion floatRot = Quaternion.LookRotation(skiFloatDir) * Quaternion.Euler(Mathf.Sin(simTime * 1.7f) * 2f, 0f, 4f + Mathf.Sin(simTime * 2.3f) * 3f);
                    Quaternion spin = Quaternion.LookRotation(skiFloatDir) * Quaternion.Euler(-60f + 60f * pop, pop * 220f, 0f);
                    ski.SetPositionAndRotation(p, pop < 1f ? spin : floatRot);
                    if (pop >= 1f)
                    {
                        float low = SkiBottomY(ski);
                        if (low < 0.05f) ski.position += Vector3.up * (0.05f - low);
                    }
                    if (tt >= 0.45f && splash[2].w == 0f) splash[2] = new Vector4(rest.x, rest.z, simTime, 0.35f);   // the ski lands
                }
            }
            if (mode == Mode.Sink && actionT > 1.6f) splash[3] = new Vector4(flat.x, flat.z, simTime - (actionT - 1.6f), -0.8f);   // settled, floating
            if (mode == Mode.DeepStart)
            {
                float dd = DwsDepth;
                if (actionT < 0.9f) splash[3] = new Vector4(flat.x, flat.z, simTime - actionT, -0.8f);   // floating, waiting for the pull
                if (!dwsPatchDone && actionT >= 0.9f) { dwsPatchDone = true; splash[4] = new Vector4(flat.x, flat.z, simTime, 0.08f); }   // small churn where he sat, not a white sheet
                // plowing: the ski and body push a bow wave until the ski planes
                float plow = Mathf.Clamp01(Mathf.InverseLerp(1.1f, 1.8f, actionT)) * Mathf.Clamp01(1f - dd) * Mathf.Clamp01(skierVel.magnitude / 4f);
                plowAcc += plow * 900f * bdt * (fpShown ? 0.35f : 1f);   // first person: the eye is right over the chest spray
                int n = Mathf.FloorToInt(plowAcc); plowAcc -= n;
                if (n > 0)
                {
                    Vector3 fwd = Flat(skierVel.sqrMagnitude > 0.5f ? skierVel : boatFwd);
                    Vector3 tip = ski != null ? ski.position + ski.forward * 0.75f : flat + fwd * 0.9f; tip.y = 0.05f;
                    Vector3 vel = skierVel * 0.7f; vel.y = 0f;
                    EmitBurst(plowSpray, tip, Mathf.Max(1, n / 3), vel + fwd * 1.2f, 1.4f, 0.6f, 1.6f, 0.45f, fxRnd);           // off the ski tip
                    if (!fpShown && dd < 0.35f) EmitBurst(plowSpray, flat + fwd * 0.2f + Vector3.up * 0.05f, Mathf.Max(1, n / 6), vel, 1.1f, 0.4f, 1.2f, 0.4f, fxRnd);   // light knee spray once he is rising
                }
            }
            if (!Application.isPlaying && bdt > 0f)
            {
                int k = Mathf.CeilToInt(bdt * 60f);
                for (int i = 0; i < k; i++) { if (crashSheet) crashSheet.Simulate(bdt / k, false, false, false); if (crashDrops) crashDrops.Simulate(bdt / k, false, false, false); if (crashMist) crashMist.Simulate(bdt / k, false, false, false); if (plowSpray) plowSpray.Simulate(bdt / k, false, false, false); }
            }
        }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        void EndPass(bool clean)
        {
            carveInput.ResetPass(); spray?.SetMaxEdgeLoad(0f);
            passes++;
            var res = sim.Finish(clean);   // single source of truth for banner, results screen and progression
            AccountsSlalomEnd(res);   // hold item 11: submit (challenge / clinic / tutorial / autopilot runs are flagged, never ranked)
            RecordChallengePassResult(res);
            bestBuoys = Mathf.Max(bestBuoys, res.buoys + res.rope * 6);
            string score = sim.Score() + " (" + sim.Breakdown(res) + ")";
            if (SkiViewClinic.Active)
            {
                SkiViewClinic.EndPass(this, !clean, res.buoys, sim.gatesCleared);
                banner = (res.clean || clean ? "CLINIC · PASS" : "CLINIC · FALL") + " · " + score;
                bannerT = 4f;
                if (mode == Mode.Pass) mode = Mode.Turn;
                return;   // no rope shorten in Clinic submode
            }
            if (res.clean)
            {
                cleanPasses++;
                sim.ropeIndex = Mathf.Min(sim.ropeIndex + 1, SkierSim.ROPE_M.Length - 1);
                banner = $"FULL PASS · {score} · Next: {SkierSim.ROPE_LABEL[sim.ropeIndex]} · {MphTag}";
            }
            else banner = $"{sim.message} · {score} · Next: {SkierSim.ROPE_LABEL[sim.ropeIndex]} · {MphTag}";
            bannerT = 4f;
            ropeTarget = SkierSim.ROPE_M[sim.ropeIndex];
            if (mode == Mode.Pass) mode = Mode.Turn;
        }

        /// <summary>Full pass done: start the turnaround (boat idles back, skier sinks holding the handle).</summary>
        void BeginSink()
        {
            mode = Mode.Sink; actionT = 0f; turnaround = true; skipTurn = false;
            banner += "   ·   tap to skip the turn"; bannerT = 4f;
        }

        /// <summary>Skip the turnaround: put the boat on the run-in for the next pass (opposite direction), skier up and set up behind.</summary>
        public void SkipToSetup()
        {
            if (DropSkip()) { SkipCount++; return; }
            int nd = -passDir; if (nd == 0) nd = 1; SkipCount++; DropReset();
            mode = Mode.Turn; actionT = 0f; throttle = 1f; skipTurn = false; turnaround = false; spinSink = false; spinCall = false;
            sim.Recover(); sim.ropeM = ropeTarget; sim.theta = 0.05f;
            boatS = path.FindS(nd, Mathf.Max(-212f, -(passWindowLate + 22f)));
            boatPos = path.Position(boatS); boatFwd = path.Tangent(boatS); prevHeading = Heading(boatFwd);
            PlaceSkier(); skierPrev = skierPos - boatFwd * (path.Speed(boatS) * FIXED); skierVel = boatFwd * path.Speed(boatS);
            headPrev = float.NaN; headRate = 0f; wakeN = 0; skiN = 0; lastRopeT = -1f;
            snapCamNext = true; if (rig) rig.ResetSmoothing();   // #125 DT0-HOLD-v1: teleport snaps the rig smoothers
            banner = $"SET UP · {SkierSim.ROPE_LABEL[sim.ropeIndex]} · {MphTag}"; bannerT = 2f;
        }

        Vector3 Pylon() => boatPos - boatFwd * PYLON_BACK;

        // Boat heel from the real lateral acceleration (v^2 * curvature), a fraction of the coordinated-turn angle, capped at 9 deg
        // and eased in time. The old -curv*60 (curv = sine of the heading change over 12 m) heeled the hull ~40 deg in the island
        // turns, so the gunwale dipped under the water plane and the boat looked like it was sinking.
        const float BANK_MAX = 9f, BANK_GAIN = 0.35f, BANK_TAU = 0.45f;
        float bankDeg, bankT = -1f;
        float BoatBank(float curv)
        {
            float k = Mathf.Asin(Mathf.Clamp(curv, -1f, 1f)) / 12f;   // 1/m, signed
            float v = path.Speed(boatS) * SpeedMul * throttle;
            float want = -Mathf.Clamp(Mathf.Atan(v * v * Mathf.Abs(k) / 9.81f) * Mathf.Rad2Deg * BANK_GAIN, 0f, BANK_MAX) * Mathf.Sign(k);
            bool first = bankT < 0f || simTime < bankT; float dt = first ? 0f : Mathf.Min(simTime - bankT, 0.5f); bankT = simTime;
            bankDeg = first ? want : Mathf.Lerp(bankDeg, want, 1f - Mathf.Exp(-dt / BANK_TAU));
            return bankDeg;
        }

        // The skier stays on open water: if the rope swings him over the shallows (shore band / beach), he is pulled back toward the
        // boat's own track (the trail point straight behind the pylon is always water) until there is at least WATER_MIN of depth.
        const float WATER_MIN = 1.0f;
        Terrain waterTerrain; bool waterTerrainLooked;
        float GroundY(Vector3 p)
        {
            if (!waterTerrainLooked || waterTerrain == null) { waterTerrain = Terrain.activeTerrain; waterTerrainLooked = true; }
            return waterTerrain == null ? -10f : waterTerrain.SampleHeight(p) + waterTerrain.transform.position.y;
        }
        void KeepSkierOnWater()
        {
            if (GroundY(skierPos) <= -WATER_MIN) return;
            Vector3 trail = path.Position(path.Wrap(boatS - PYLON_BACK - sim.Radius)); trail.y = 0f;
            Vector3 from = skierPos; float lo = 0f, hi = 1f;
            if (GroundY(trail) > -WATER_MIN) { trail = Pylon() - boatFwd * sim.Behind; trail.y = 0f; }
            for (int i = 0; i < 8; i++) { float m = (lo + hi) * 0.5f; if (GroundY(Vector3.Lerp(from, trail, m)) > -WATER_MIN) lo = m; else hi = m; }
            skierPos = Vector3.Lerp(from, trail, hi); skierPos.y = 0f;
            if (mode == Mode.Turn || mode == Mode.Pass)
            {
                // re-derive the rope angle so the pendulum carries on from the clamped spot
                Vector3 rel = skierPos - Pylon(); rel.y = 0f; Vector3 right = Vector3.Cross(Vector3.up, boatFwd);
                float th = Mathf.Atan2(-Vector3.Dot(rel, right), -Vector3.Dot(rel, boatFwd));   // SkierSim: Lateral = -R sin(theta)
                if (Mathf.Abs(th) < Mathf.Abs(sim.theta)) { sim.theta = th; sim.omega = 0f; }
            }
        }

        void PlaceSkier()
        {
            Vector3 right = Vector3.Cross(Vector3.up, boatFwd);
            skierPos = Pylon() - boatFwd * sim.Behind + right * sim.Lateral;
            skierPos.y = 0;
        }

        public void ApplyVisuals(bool snapCamera)
        {
            SkiViewGcTrace.Begin("SkiView.BuoyVis");
            TickGateDebug(); TickBuoyVis();
            SkiViewGcTrace.End("SkiView.BuoyVis");
            snapCamera |= snapCamNext; snapCamNext = false;
            if (path == null || boat == null) return;
            SkiViewGcTrace.Begin("SkiView.Apply.Boat");
            // boat: slight bow-up trim, banked into turns
            float curv = Vector3.Cross(path.Tangent(boatS - 6f), path.Tangent(boatS + 6f)).y;
            float bob = Mathf.Sin(simTime * 2.1f) * 0.02f;
            // pivot = static waterline under the CG: lifts a few cm and trims bow-up as it gets on plane
            float plane = Mathf.InverseLerp(4f, 15.2f, path.Speed(boatS));
            boat.SetPositionAndRotation(boatPos + Vector3.up * (0.06f * plane + bob),
                Quaternion.LookRotation(boatFwd) * Quaternion.Euler(-(1.0f + 2.5f * plane) + Mathf.Sin(simTime * 1.3f) * 0.3f, 0, BoatBank(curv)));
            if (boatSpray != null && boatSprayPoint != null)
            {
                float bdt = lastBoatSprayT < 0f ? 0f : Mathf.Clamp(simTime - lastBoatSprayT, 0f, 1.5f); lastBoatSprayT = simTime;
                // droplets: fine streaked spray kicked up and back from the prop wash
                boatSpray.transform.SetPositionAndRotation(boatSprayPoint.position, Quaternion.LookRotation((Vector3.up * 0.55f - boatFwd).normalized, Vector3.up));
                var bm = boatSpray.main; bm.startSpeed = new ParticleSystem.MinMaxCurve(1.2f + 1.5f * plane, 2.2f + 3.2f * plane);
                var bsh = boatSpray.shape; bsh.shapeType = ParticleSystemShapeType.Cone; bsh.angle = trickMode ? SprayConeToday : SprayConeSki; bsh.radius = 0.35f; bsh.radiusThickness = 1f;
                float rooster = (trickMode ? 1f : RoosterSkiScale) * plane * SkiViewQuality.Spray;
                var bem = boatSpray.emission; bem.rateOverTime = 650f * rooster;   // T6: preset spray scale; 211: slalom/jump lighter rooster (tuning)
                // thin sheet: a narrow curtain of streaks peeling off the full transom width, arcing back into the water
                if (boatSheet != null)
                {
                    boatSheet.transform.SetPositionAndRotation(boatSprayPoint.position + Vector3.up * 0.02f, Quaternion.LookRotation((Vector3.up * 0.28f - boatFwd).normalized, Vector3.up));
                    var sm2 = boatSheet.main; sm2.startSpeed = new ParticleSystem.MinMaxCurve(2.0f + 2.0f * plane, 3.0f + 3.0f * plane);
                    var ssh2 = boatSheet.shape; ssh2.shapeType = ParticleSystemShapeType.Box; ssh2.scale = new Vector3(1.9f, 0.02f, 0.04f); ssh2.randomDirectionAmount = 0.04f;
                    var sem2 = boatSheet.emission; sem2.rateOverTime = 1400f * rooster;
                }
                if (!Application.isPlaying && bdt > 0f)
                {
                    int n = Mathf.CeilToInt(bdt * 60f);
                    for (int i = 0; i < n; i++) { boatSpray.Simulate(bdt / n, false, false, false); if (boatSheet != null) boatSheet.Simulate(bdt / n, false, false, false); }
                }
            }

            SkiViewGcTrace.End("SkiView.Apply.Boat");
            SkiViewGcTrace.Begin("SkiView.Apply.Skier");
            Vector3 pyl = boatTow != null ? boatTow.position : Pylon() + Vector3.up * SkierSim.PYLON_Y;   // rope on the TowPoint empty
            Vector3 vel = skierVel; vel.y = 0;
            Vector3 face = vel.sqrMagnitude > 1f ? vel.normalized : boatFwd;
            if (skier != null)
            {
                if (JumpRootPose()) { }
                else if (TrickRootPose(face, pyl)) { }
                else if (mode == Mode.Fallen)
                {
                    if (!fallPresentLatched) LatchFallPresent(sim.message);
                    // pass 11 + FALLS-211: Mixamo fall (or typed clip when assigned) + interim pose lerps by type until authored clips land
                    float sink = Mathf.Lerp(0.05f, 1.05f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.40f, 1.25f, actionT)));   // chest-deep, not shoulder-deep
                    float pitch = 0f, roll = 0f; float t = actionT;
                    // Interim root angles (Diego placeholders — phase times from DIEGO_RIG_ANIM; degrees not in spec)
                    switch (fallPresent)
                    {
                        case FallPresentMode.OtfTipdig: // tip dig → whip fwd → vault (E1/E5/E8)
                            if (t < 0.30f) pitch = Mathf.Lerp(0f, 28f, t / 0.30f);
                            else if (t < 0.50f) pitch = Mathf.Lerp(28f, 72f, (t - 0.30f) / 0.20f);
                            else if (t < 0.75f) pitch = Mathf.Lerp(72f, 105f, (t - 0.50f) / 0.25f);
                            else pitch = Mathf.Lerp(105f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1.9f, t)));
                            break;
                        case FallPresentMode.EdgeBack: // hips drop / torso back (E2/E4/E9); also FELL BACK naming
                            if (t < 0.30f) pitch = Mathf.Lerp(0f, -22f, t / 0.30f);
                            else if (t < 0.55f) pitch = Mathf.Lerp(-22f, -58f, (t - 0.30f) / 0.25f);
                            else pitch = Mathf.Lerp(-58f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.9f, t)));
                            break;
                        case FallPresentMode.HandlePop: // free torso → side/wake (E3/E6)
                            if (t < 0.50f) { pitch = Mathf.Lerp(0f, 32f, t / 0.50f); roll = Mathf.Lerp(0f, 42f, t / 0.50f); }
                            else { float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.50f, 1.9f, t)); pitch = Mathf.Lerp(32f, 0f, u); roll = Mathf.Lerp(42f, 0f, u); }
                            break;
                        default: break; // Generic: upright Mixamo fall
                    }
                    // Vest float: once the entry is over, bring the root upright. SettleVestFloat then rolls the
                    // relaxed idle onto the back from the measured spine and face, so a fixed pitch cannot invert him.
                    if (t > 1.15f)
                    {
                        float settle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.15f, 1.9f, t));
                        pitch = Mathf.Lerp(pitch, 0f, settle);
                        roll = Mathf.Lerp(roll, 0f, settle);
                        sink = Mathf.Lerp(sink, 0.46f, settle);
                    }
                    skier.SetPositionAndRotation(skierPos + Vector3.down * sink, Quaternion.LookRotation(fallFace) * Quaternion.Euler(pitch, 0f, roll));
                }
                else if (WaterPose)
                {
                    // sitting back in the water facing the boat, ski tip up; rises and comes upright as the boat pulls (DWS), or
                    // the reverse as he settles in after a pass (sink): from skiing upright to the cannonball, handle held
                    float dd = WaterDepth;
                    Vector3 tb = pyl - skierPos; tb.y = 0; tb = tb.sqrMagnitude > 1e-4f ? tb.normalized : boatFwd;
                    if (mode == Mode.Sink) { Vector3 ff = Flat(face); tb = Vector3.Slerp(ff, tb, Mathf.Clamp01(actionT / 0.8f)).normalized; }
                    float bobM = 0f;
                    if (InDropFloat) { bobM = FloatBobM(actionT); if (actionT > 0.8f) tb = FloatFacing(tb, actionT, Mathf.Clamp(simTime - lastVisT, 0f, 0.1f)); }   // James P2/P3 float
                    else if (mode == Mode.Sink && dd > 0.98f) bobM = 0.025f * Mathf.Sin(simTime * 2.2f);   // settled chest-deep: small float bob, head stays up
                    // Chest-deep sit (was 0.57 m, which read as waist-deep) and a ski tip-up nearer 34 deg than the old 45 deg cannonball.
                    skier.SetPositionAndRotation(skierPos + Vector3.down * (1.02f * dd + bobM), Quaternion.LookRotation(tb) * Quaternion.Euler(Mathf.Lerp(3f, -34f, dd), 0, 0));
                }
                else
                {
                    Vector3 toBoat = (pyl - skierPos); toBoat.y = 0; toBoat.Normalize();
                    Vector3 r = Vector3.Cross(Vector3.up, face);
                    float side = Vector3.Dot(toBoat, r); // >0 boat to the skier's right
                    // Force balance on the body (Docs/SLALOM-SKIER-LOOK.md, pass 4): the ski pushes the body along
                    //   F = m(a_h - T_h/m) + m g  ->  lean = atan(|a_perp - T_perp/m| / g), toward (a_perp - T_perp/m).
                    // Pull: rope to one side, little curvature -> lean away from the boat (30-45 deg).
                    // Buoy: rope slack, hard curvature -> lean into the turn (50-70 deg).
                    float vlean = lastVisT < 0f ? 0f : Mathf.Clamp(simTime - lastVisT, 0f, 0.25f); bool visHold = lastVisT >= 0f && vlean <= 0f;   // #125 DT0-HOLD-v1: dt=0 re-evaluations HOLD the lean smoothers
                    float loadV = Mathf.InverseLerp(5f, 14f, path.Speed(boatS));
                    float reachL = mode == Mode.Pass ? Mathf.InverseLerp(0.72f, 0.95f, Mathf.Abs(M2Lat) / SkierSim.BUOY_OFFSET) * Mathf.InverseLerp(1.2f, 0.3f, Mathf.Abs(M2Om)) : 0f;
                    float pull = loadV * (1f - reachL);
                    float aRight = vel.magnitude * headRate;
                    float latF = aRight * turnGain - Mathf.Sign(side) * Mathf.Min(1f, Mathf.Abs(side) / ropeSideFull) * ropePullG * 9.81f * pull;
                    float leanCap = Mathf.Min(maxLeanDeg, rollLimit);
                    if (rig != null && rig.poses != null)
                    {
                        if (mode == Mode.Pass) { SyncPoseRope125(); leanCap = Mathf.Min(leanCap, rig.poses.SlalomLeanCap125); }
                        else if (mode == Mode.Jump && jphase == JPhase.Approach) leanCap = Mathf.Min(leanCap, rig.poses.approachLean);
                        else if (mode == Mode.Jump && (jphase == JPhase.Landing || jphase == JPhase.RideOut)) leanCap = Mathf.Min(leanCap, rig.poses.landMaxRoll);
                    }
                    float leanT = Mathf.Clamp(Mathf.Atan2(latF, 9.81f) * Mathf.Rad2Deg, -leanCap, leanCap);
                    bool jaVis211 = JaLeadVisual211;   // jumptrick-211: player jump approach only (false in slalom and trick)
                    if (jaVis211) leanT = JaLeadLean211(leanT, face, leanCap);
                    bool glide125 = mode == Mode.Pass && !jumpMode && !trickMode && sim != null && sim.PreGateGlide;
                    if (mode == Mode.Pass && rig != null && rig.poses != null)
                    {
                        float lat01 = Mathf.Clamp01(Mathf.Abs(M2Lat) / SkierSim.BUOY_OFFSET);
                        float inbRaw = Mathf.Abs(M2Lat) < 1.2f ? 0.35f : (M2Lat * sim.LateralVel < 0f ? 1f : 0f);
                        if (!visHold) leanInbS = Mathf.MoveTowards(leanInbS, inbRaw, 4f * (vlean > 0f ? vlean : 1f / 30f)); float inbound = leanInbS;
                        float edge01 = Mathf.Clamp01(Mathf.Abs(leanRightDeg) / Mathf.Max(1f, rig.poses.peakSkiRoll));
                        int buoyN = SkierPoses.ActiveTurnBuoy(sim.nextBuoy, sim.pendingHalf);
                        float want = rig.poses.EvaluateSlalom(lat01, inbound, Mathf.Clamp01(Mathf.Abs(M2Om) / 2.45f), edge01, SkierPoses.ReachTowardBoat(buoyN)).lean;
                        float sgn = Mathf.Abs(leanT) > 1f ? Mathf.Sign(leanT) : (Mathf.Abs(leanRightDeg) > 1f ? Mathf.Sign(leanRightDeg) : Mathf.Sign(M2Lat == 0f ? 1f : -M2Lat));
                        if (SkierRig.PullCalmOn) { if (!visHold) { if (Mathf.Abs(leanT) > LEAN_SGN_DB_DEG || leanSgnHys == 0f) leanSgnHys = Mathf.Abs(leanT) > LEAN_SGN_DB_DEG ? Mathf.Sign(leanT) : sgn; } sgn = leanSgnHys; }   /* PULLCALM-w2dev3: lean-side hysteresis (was +-25 deg chatter every 1-3 frames when the force-balance lean sat near 0) */
                        leanT = sgn * Mathf.Min(want, leanCap);
                        // TURNFIX: from the ball to the centreline (pendingHalf set) the ski roll may only ease off, never re-grow on the same edge
                        if (Mathf.Abs(sim.pendingHalf) > 0.01f && leanT * leanRightDeg > 0f && Mathf.Abs(leanT) > Mathf.Abs(leanRightDeg)) leanT = leanRightDeg;
                    }
                    if (glide125) leanT = 0f;   // r6b7 P1 tall upright coast
                    if (pullWakeDeg125b > 0f && pullWakeDeg125b < 34f) pullWakeDeg125b = 34f;   // scenes serialize 32.5; hold the ski edged through both wakes
                    // Pose lean already reaches the footage band (wake 34, carve up to the rope cap). An extra +6 laid the body onto the water.
                    float vl = vlean > 0f ? vlean : 1f / 30f;   // #125 (Ray v1 #4): never snap; 9->50 deg used to happen in one frame
                    // TURNWALL-B: latch |lateral| at the ball (pendingHalf set) and time the edge-change window from the centreline (pendingHalf cleared)
                    float ph125b = mode == Mode.Pass && sim != null ? sim.pendingHalf : 0f;
                    if (!visHold)
                    {
                        if (Mathf.Abs(ph125b) > 0.01f && Mathf.Abs(phPrev125b) <= 0.01f) latBall125b = Mathf.Max(1f, Mathf.Abs(M2Lat));
                        if (Mathf.Abs(ph125b) <= 0.01f && Mathf.Abs(phPrev125b) > 0.01f) { flipT125b = 0f; flipOld125b = Mathf.Sign(leanRightDeg); }
                        else if (flipT125b < 9f) flipT125b += vl;
                        phPrev125b = ph125b;
                    }
                    // TURNWALL-C: pre-ball floor on the turn edge (rig.ballTau is last frame's value; it is set further down this frame)
                    float preF125c = 0f, preSide125c = 1f;
                    if (mode == Mode.Pass && !glide125 && preBallRollDeg125c > 0f && preBallWindowS125c > 0f && sim != null && rig != null && Mathf.Abs(ph125b) <= 0.01f
                        && !float.IsNaN(rig.ballTau) && rig.ballTau > 0f && rig.ballTau < preBallWindowS125c)
                    {
                        preSide125c = M2Lat != 0f ? -Mathf.Sign(M2Lat) : Mathf.Sign(leanRightDeg);
                        preF125c = Mathf.Min(preBallRollDeg125c, leanCap) * Mathf.SmoothStep(0f, 1f, 1f - rig.ballTau / preBallWindowS125c);
                        if (leanT * preSide125c < 0f || Mathf.Abs(leanT) < preF125c) leanT = preSide125c * Mathf.Max(preF125c, leanT * preSide125c > 0f ? Mathf.Abs(leanT) : 0f);
                    }
                    bool flipWin125b = mode == Mode.Pass && !glide125 && flipT125b < flipWindowS125b;
                    if (flipWin125b && flipPushDeg125b > 0f && leanRightDeg * flipOld125b > 0f)
                        leanT = -flipOld125b * Mathf.Max(flipPushDeg125b, leanT * flipOld125b < 0f ? Mathf.Abs(leanT) : 0f);
                    float leanRate = mode == Mode.Pass ? (flipWin125b && flipRateDegPerS125b > 0f ? flipRateDegPerS125b : (preF125c > 0f ? preBallRateDegPerS125c : 110f)) : 240f;
                    if (jaVis211) leanRate = JA_LEAN_RATE_DEG;   // jumptrick-211
                    if (mode == Mode.Pass && !jaVis211) leanRate = M2LeanRate(leanRate, vlean);   // motion2 (c): edge-change onset speed ramp (SKIVIEW_MOTION2 off = raw)
                    float leanPrev125 = leanRightDeg;   // TURNWALL
                    if (!visHold) leanRightDeg = Mathf.MoveTowards(leanRightDeg, Mathf.Lerp(leanRightDeg, leanT, 1f - Mathf.Exp(-vl / (jaVis211 ? JA_LEAN_TAU_S : 0.18f))), leanRate * vl);   // b9.1: <= 4 deg/frame at 60 fps (Holly)
                    if (!visHold && preF125c > 0f && (leanRightDeg * preSide125c < 0f || Mathf.Abs(leanRightDeg) < preF125c))   // TURNWALL-C: hold the pre-ball floor
                        leanRightDeg = Mathf.MoveTowards(leanPrev125, preSide125c * Mathf.Max(preF125c, leanRightDeg * preSide125c > 0f ? Mathf.Abs(leanRightDeg) : 0f), leanRate * vl);
                    // TURNWALL: ball -> centreline, ease off the edge at most pullEaseMaxDegPerS125 and stay on the turn edge until the centreline
                    if (!visHold && mode == Mode.Pass && !glide125 && pullEaseMaxDegPerS125 > 0f && sim != null && Mathf.Abs(sim.pendingHalf) > 0.01f && Mathf.Abs(leanPrev125) > 0f)
                    {
                        float floor125 = Mathf.Max(0f, Mathf.Abs(leanPrev125) - pullEaseMaxDegPerS125 * vl);
                        if (pullMidDeg125b > 0f)   // TURNWALL-B pull-phase floor, capped at the current roll (no re-grow)
                        {
                            float p125b = Mathf.Clamp01(1f - Mathf.Abs(M2Lat) / Mathf.Max(1f, latBall125b));
                            float f125b = p125b <= pullMidPhase125b ? pullMidDeg125b
                                : Mathf.Lerp(pullMidDeg125b, pullWakeDeg125b, Mathf.SmoothStep(0f, 1f, (p125b - pullMidPhase125b) / Mathf.Max(0.01f, 1f - pullMidPhase125b)));
                            floor125 = Mathf.Min(Mathf.Abs(leanPrev125), Mathf.Max(floor125, f125b));
                        }
                        if (leanRightDeg * leanPrev125 < 0f || Mathf.Abs(leanRightDeg) < floor125) leanRightDeg = Mathf.Sign(leanPrev125) * floor125;
                    }
                    // Blake grade: the 4 deg/frame water back-off held the visual lean near 43 deg at the reach and 45 deg
                    // at the ball while the pose asked for 67 / 63. Lift the root by the shortfall so the ski and body stay
                    // above the surface. sim.lean and the 110 deg/s visual rate are unchanged.
                    poseLean125 = leanT;
                    if (rig != null && !visHold)
                    {
                        float short125 = 0.04f - rig.WaterClearance;
                        // A deep carve drops the hip through the surface. Lift the root first; ease the lean only if the lift is already at its cap.
                        if (short125 > 0f) waterLift125 = Mathf.Min(0.85f, waterLift125 + Mathf.Min(short125, 2.2f * Mathf.Max(vlean, 0.016f)));
                        else waterLift125 = Mathf.MoveTowards(waterLift125, 0f, 0.50f * Mathf.Max(vlean, 0.016f));
                        if (short125 > 0.02f && waterLift125 >= 0.84f)
                            rollLimit = Mathf.MoveTowards(rollLimit, 32f, 50f * Mathf.Max(vlean, 0.016f));
                        else
                            rollLimit = Mathf.MoveTowards(rollLimit, maxLeanDeg, 30f * Mathf.Max(vlean, 0.016f));
                    }
                    // 57 deg of root roll laid the shorts on the reflection even with the hip bone clear. Hold a deep carve that stays readable above the water.
                    if (mode == Mode.Pass && Mathf.Abs(leanRightDeg) > 46f) leanRightDeg = Mathf.Sign(leanRightDeg) * 46f;
                    if (mode == Mode.Turn && dwsUpT < 0.9f) leanRightDeg = 0f;
                    float roll = -leanRightDeg;   // positive Euler z tips the body to the skier's left
                    float pitch = rig != null ? 3f : -12f; // rig: slight tip-up (the stance IK handles hips/shoulders)
                    bool vis206 = mode == Mode.Pass && !jumpMode && !trickMode;   // POSE-206: slalom pass only
                    Quaternion rot206 = Quaternion.LookRotation(jaVis211 ? JaLeadFace211(face) : face) * Quaternion.Euler(pitch, 0, roll);   // jumptrick-211: ski yaw lead, approach only
                    sprayUp206 = rot206 * Vector3.up; sprayUpSet206 = vis206;
                    VisEdgeDeg206 = vis206 ? VisEdge206(leanRightDeg) : leanRightDeg;
                    if (vis206) rot206 = Quaternion.LookRotation(face) * Quaternion.Euler(pitch, 0, -VisEdgeDeg206);
                    float carveLift = mode == Mode.Pass && Mathf.Abs(leanRightDeg) > 38f ? 0.14f : 0f;
                    skier.SetPositionAndRotation(skierPos + Vector3.up * (waterLift125 + carveLift), rot206);
                    // Visual only: if the pass carries him over a shallow shelf, lift the root so the ski and boots stay out of the ground.
                    float groundY = GroundY(skierPos);
                    if (groundY > skier.position.y - 0.06f)
                        skier.position += Vector3.up * Mathf.Min(0.55f, groundY - skier.position.y + 0.06f);
                }
            }
            PoseJumpSkis();
            JumpRigParams();
            if (rig != null)
            {
                float vdt = lastVisT < 0f ? 0f : Mathf.Clamp(simTime - lastVisT, 0f, 0.25f);
                lastVisT = simTime;
                float load = Mathf.InverseLerp(5f, 14f, path.Speed(boatS));
                float reachT = mode == Mode.Pass ? Mathf.InverseLerp(0.72f, 0.95f, Mathf.Abs(M2Lat) / SkierSim.BUOY_OFFSET) * Mathf.InverseLerp(1.2f, 0.3f, Mathf.Abs(M2Om)) : 0f;
                if (mode == Mode.Fallen && !fallPresentLatched) LatchFallPresent(sim.message);
                var act = mode == Mode.Fallen ? SkierRig.RiderAction.Fall : WaterPose ? SkierRig.RiderAction.DeepStart : SkierRig.RiderAction.None;
                if (mode == Mode.DeepStart) load = Mathf.Lerp(load, 1f, DwsDepth);   // arms straight on the rope from the first tug
                if (mode == Mode.Sink) load = Mathf.Lerp(0.3f, 0.6f, SinkDepth);     // slack line, handle held in at the waist
                rig.rope01 = Mathf.InverseLerp(SkierSim.ROPE_M[0], SkierSim.ROPE_M[7], sim.ropeM);   // b9.1: reach / apex lean by rope length
            rig.preGateGlide125 = mode == Mode.Pass && !jumpMode && !trickMode && sim != null && sim.PreGateGlide;   // r6b7 P1
            SyncPoseRope125();
            rig.trickOn125 = mode == Mode.Trick;   // r6b7 B2
            rig.trickAirborne125 = rig.trickOn125 && (TrickAirborne || Mathf.Abs(trickFlipGoal) > .01f);
            if (!rig.trickOn125) rig.toeHandsFree125 = false;
                int poseBuoy = mode == Mode.Pass ? SkierPoses.ActiveTurnBuoy(sim.nextBuoy, sim.pendingHalf) : 0;
                int poseReach = poseBuoy > 0 ? SkierPoses.ReachTowardBoat(poseBuoy) : 0;
                float poseLat = mode == Mode.Pass ? Mathf.Clamp01(Mathf.Abs(M2Lat) / SkierSim.BUOY_OFFSET) : 0f;
                float poseIn = mode == Mode.Pass ? (Mathf.Abs(M2Lat) < 1.2f ? 0.35f : (M2Lat * sim.LateralVel < 0f ? 1f : 0f)) : 0f;
                if (mode == Mode.Pass && sim.nextBuoy >= 0)
                {
                    float vb = Mathf.Max(5f, BoatSpeed), tN = sim.nextBuoy < 6 ? (sim.z - SkierSim.BuoyZ(sim.nextBuoy)) / vb : 99f, tP = sim.nextBuoy > 0 ? (sim.z - SkierSim.BuoyZ(sim.nextBuoy - 1)) / vb : -99f;
                    rig.ballTau = Mathf.Abs(tP) < Mathf.Abs(tN) ? tP : tN;
                }
                else rig.ballTau = float.NaN;
                SkiViewGcTrace.Begin("SkiView.RigDrive");
                rig.Drive(load, mode == Mode.Jump ? Mathf.Abs(headRate) / 1.5f : Mathf.Abs(M2Om) / 2.45f, mode == Mode.Fallen, vdt, pyl, reachT, act, mode == Mode.Sink ? 0f : actionT, WaterDepth, poseBuoy, poseReach, poseLat, poseIn);
                SkiViewGcTrace.End("SkiView.RigDrive");
                SkiViewGcTrace.Begin("SkiView.Apply.Seat");
                if (mode == Mode.Fallen && actionT >= 1.90f) SettleVestFloat();
                if (mode == Mode.Fallen) FloatFallenSki();
                if (mode != Mode.Fallen && skiFloatDir.sqrMagnitude > 1e-6f)
                {
                    skiFloatDir = Vector3.zero;
                    if (rig != null) rig.RestoreSkiAfterFall();
                }
                KeepSkiOnWaterDuringStart();
                // A settled vest float keeps the hips in the water. Lifting a falling skier's head to 0.24 m puts the body back on the surface.
                if (WaterPose && skier != null && rig.HeadY < 0.24f)
                    skier.position += Vector3.up * (0.24f - rig.HeadY);   // rig rides the skier root; do not lift it twice
                if (mode == Mode.Fallen && actionT < 1.90f && skier != null && rig.HeadY < 0.16f)
                    skier.position += Vector3.up * (0.16f - rig.HeadY);
                if (WaterPose && WaterDepth > 0.45f) SettleDeepSit();
                if (WaterPose) KeepSkiOnWaterDuringStart();
                SkiViewGcTrace.End("SkiView.Apply.Seat");
                SkiViewGcTrace.Begin("SkiView.Apply.Skin");
                RefreshSkierSkin();
                SkiViewGcTrace.End("SkiView.Apply.Skin");
                if (mode == Mode.Pass && skier != null && rig != null && rig.animator != null)
                {
                    Transform hips = RigBone(HumanBodyBones.Hips);
                    Transform chest = RigBone(HumanBodyBones.Chest);
                    float low = 9f;
                    if (hips != null) low = Mathf.Min(low, hips.position.y);
                    if (chest != null) low = Mathf.Min(low, chest.position.y);
                    if (low < 0.20f) skier.position += Vector3.up * (0.20f - low);
                }
                if (rig != null) rig.RemeasureClearance();
                SimLog125(pyl);
                LockJumpBoots(vdt);   // #125
                UpdateGear125();
                UpdateContactShadow125();
            }
            if (skier != null)
            {
                if (spray == null) { if (ski != null) spray = ski.GetComponent<SkiSpray>(); else if (!sprayLooked) { sprayLooked = true; spray = skier.GetComponentInChildren<SkiSpray>(); } }
                float sdt = lastSprayT < 0f ? 0f : Mathf.Clamp(simTime - lastSprayT, 0f, 1.5f);
                lastSprayT = simTime;
                JumpSpray(sdt, face);
                if (spray != null && !JumpGearOn)
                {
                    Vector3 su = sprayUpSet206 ? sprayUp206 : skier.up; sprayUpSet206 = false;   // POSE-206: spray/wall keep the uncompressed roll
                    Vector3 leanH = su - Vector3.Dot(su, Vector3.up) * Vector3.up;
                    Vector3 away = leanH.sqrMagnitude > 1e-4f ? -leanH.normalized : -skier.right;
                    float edge = Mathf.Clamp01(Vector3.Angle(su, Vector3.up) / 55f);
                    if (rig != null) edge = Mathf.Max(edge, Mathf.Clamp01(Mathf.Abs(rig.SkiEdgeRollDeg) / 55f));
                    SprayEdge = edge;
                    spray.turnBoost = rig != null ? 1f + 1.6f * rig.TurnW : 1f;
                    spray.passLook125 = mode == Mode.Pass && !jumpMode && !trickMode;   // COLIN-TW1: sheet apex cap for the slalom pass only
                    spray.Drive(skierVel.magnitude, edge, Mathf.Clamp01(Mathf.Abs(sim.omega) / 1.6f), away, face, sdt, mode != Mode.Fallen && !WaterPose && WaterDepth < 0.4f && (!trickMode || !TrickAirborne));
                    // #125 TURNWALL: the buoy-turn spray wall, timed on the ball (rig.ballTau) at every ball of every rope (Scott, Nov 10, 5:14 AM)
                    bool wallOn125 = mode == Mode.Pass && !jumpMode && !trickMode && WaterDepth < 0.4f && sim != null && rig != null && !float.IsNaN(rig.ballTau);
                    int wallBall125 = sim != null ? (rig != null && !float.IsNaN(rig.ballTau) && rig.ballTau >= 0f ? sim.nextBuoy : sim.nextBuoy - 1) : -1;
                    spray.DriveTurnWall125(wallOn125 ? rig.ballTau : float.NaN, wallBall125, sim != null ? sim.ropeIndex : 0, BoatSpeed, edge, away, face, sdt, wallOn125);
                }
            }
            SkiViewGcTrace.Begin("SkiView.Apply.Handle");
            if (handle != null)
            {
                Vector3 hp = skier != null ? skier.TransformPoint(new Vector3(0, 1.05f, 0.35f)) : skierPos;
                Vector3 toP = (pyl - hp); toP.y = 0; toP = toP.sqrMagnitude > 1e-4f ? toP.normalized : boatFwd;
                Vector3 bar = Vector3.Cross(Vector3.up, toP).normalized;
                if (rig != null)
                {
                    // handle follows the hands; with one hand released it hangs from the other
                    // #125 Christopher: the bar sits IN the palms (wrist -> middle-finger knuckle midpoint), oriented palm to palm
                    var hg = rig.HandleGrip; bool seat125 = hg != null && hg.Seated;   // #125 HANDS-GRIP-v4: bar on each palm's bar centre (barfit), not wrist->knuckle 0.6
                    Vector3 pL = seat125 ? hg.BarCentreL : Palm125Core(true), pR = seat125 ? hg.BarCentreR : Palm125Core(false);
                    { hp = (pL + pR) * 0.5f; Vector3 lr = pR - pL; if (lr.sqrMagnitude > 1e-4f) bar = lr.normalized; }
                    // run25 PM 2:56: as soon as a hand starts to let go the bar stays in the KEPT palm (f199: rel 0.4 left the bar between the palms, kept hand 8 cm off)
                    float kL = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rig.ReleaseL * 4f)), kR = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rig.ReleaseR * 4f));
                    // v4: one-hand phases take the bar axis from the KEPT palm (v3 used kept->free palm, so the bar swung beside the palm at B2 f277/f287)
                    // and the bar line is anchored on the kept palm's bar centre through the whole release/re-grab blend (kept palm never leaves the bar)
                    float half = (pR - pL).magnitude * 0.5f;
                    if (rig.BarKeep125 < 0) { kR = 1f; kL = 0f; } else if (rig.BarKeep125 > 0) { kL = 1f; kR = 0f; }   // #125 v2-r4: bar coupled to the holding palm until the free hand is seated (no midpoint blend)
                    if (seat125 && kL > 0f && kL >= kR) { bar = Vector3.Slerp(bar, hg.BarAxis(false), kL).normalized; hp = pR - bar * Mathf.Lerp(half, rig.handHalf, kL); }
                    else if (seat125 && kR > 0f) { bar = Vector3.Slerp(bar, hg.BarAxis(true), kR).normalized; hp = pL + bar * Mathf.Lerp(half, rig.handHalf, kR); }
                    else if (kL > 0f && kL >= kR) hp = Vector3.Lerp(hp, pR - bar * rig.handHalf, kL);
                    else if (kR > 0f) hp = Vector3.Lerp(hp, pL + bar * rig.handHalf, kR);
                    if (W3.TrickPoses) hp = W3ToeHandle(hp);   // Wave 3 toe-hold: handle on ToeLoopAnchorWorld
                }
                handle.position = hp;
                if (mode == Mode.Fallen && actionT >= fallGripBreakT)
                {
                    // Grip is gone: the bar leaves the hands and rides the water beside the skier.
                    Vector3 side = Vector3.Cross(Vector3.up, Flat(fallFace));
                    if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                    Vector3 dropped = skierPos + side.normalized * 0.85f + Flat(fallFace) * 0.35f;
                    dropped.y = 0.05f;
                    float dropU = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fallGripBreakT, fallGripBreakT + 0.35f, actionT));
                    handle.position = Vector3.Lerp(hp, dropped, dropU);
                }
                if (SkiViewClinic.Track && mode == Mode.Pass) SkiViewClinic.NoteHandle(rig, hp);   // W3-02: handle vs hip for the Clinic handle-low row (passive)
                if (rig != null) { float hh = rig.handHalf; var hg2 = rig.HandleGrip; bool s2 = hg2 != null && hg2.Seated; HandleDistL125 = Vector3.Distance(s2 ? hg2.BarCentreL : Palm125Core(true), hp - bar * hh); HandleDistR125 = Vector3.Distance(s2 ? hg2.BarCentreR : Palm125Core(false), hp + bar * hh); }   // run24 QA log
                handle.rotation = Quaternion.FromToRotation(Vector3.up, bar);
                handleBar = bar;
                Handle13W1Apply(hp, pyl, bar);   // fold-in W1: Nora 13" handle mesh (SKIVIEW_W1HANDLE=1, default OFF)
            }
            SkiViewGcTrace.End("SkiView.Apply.Handle");
            if (rope != null) { rope.enabled = !DropRopeHidden; if (sim != null) ApplyRopeColor(sim.ropeIndex); }
            if (handle != null) { if (handleRenderers == null || handleRendererOwner != handle) { handleRenderers = handle.GetComponentsInChildren<Renderer>(true); handleRendererOwner = handle; } foreach (var hr in handleRenderers) if (hr != null) hr.enabled = !DropRopeHidden; }   // code-audit: cached (was a per-frame GC alloc)
            if (rope != null && !DropRopeHidden)
            {
                // main line to a V bridle on the 13 in handle bar
                Vector3 hc = handle != null ? handle.position : skierPos + Vector3.up;
                Vector3 toP = (pyl - hc).normalized;
                Vector3 apex = Handle13W1TowOr(hc + toP * 0.45f);   /* fold-in W1: mesh Tow_Attach when the handle mesh is on */ ropePyl = pyl; ropeApex = apex;
                // pass 7: sag + bounce. Under full load the line is nearly straight (a few cm of sag); it goes slack as the skier
                // reaches out at the buoy, in the slow turns, and after a fall. The sag is a lightly damped spring, so it bounces
                // when the load comes back on, plus a small hum from the boat.
                float rdt = lastRopeT < 0f ? 0f : Mathf.Clamp(simTime - lastRopeT, 0f, 0.25f); lastRopeT = simTime;
                float L = Vector3.Distance(pyl, apex);
                float loadR = Mathf.InverseLerp(5f, 14f, path.Speed(boatS));
                float reachR = mode == Mode.Pass ? Mathf.InverseLerp(0.72f, 0.95f, Mathf.Abs(sim.Lateral) / SkierSim.BUOY_OFFSET) * Mathf.InverseLerp(1.2f, 0.3f, Mathf.Abs(sim.omega)) : 0f;
                // TURNFIX (Scott, build 203: "the rope doesn't get a lot of slack in it until the skiers get into short rope"): the reach slack
                // is scaled by rope length, none at 15-32 off, a little at 35, full from 38 off in.
                float shortR125 = mode == Mode.Pass && sim != null ? RopeSlackByRope125[Mathf.Clamp(sim.ropeIndex, 0, RopeSlackByRope125.Length - 1)] : 1f;
                float slack = (mode == Mode.Fallen && actionT >= fallGripBreakT) ? 1f : Mathf.Clamp01(1f - loadR * (1f - 0.8f * reachR * shortR125));
                if (mode == Mode.Sink) slack = Mathf.Max(slack, Mathf.Clamp01(actionT / 1.2f) * 0.85f);   // boat off the plane: the line sags
                if (SkierSim.W2Slack && mode == Mode.Pass) slack = Mathf.Max(slack, sim.Slack01);   // W2 (display only): the real XPBD slack drives the sag; scoring never reads ropeSag
                if (mode == Mode.Jump) slack = Mathf.Max(slack, JumpSlack());
                ApplyTrickYawPose();
                float sagTarget = L * Mathf.Lerp(0.004f, 0.045f, slack * slack) + ((mode == Mode.Fallen && actionT >= fallGripBreakT) ? 0.8f : 0f);
                if (rdt <= 0f) { ropeSag = sagTarget; ropeSagVel = 0f; }
                else
                {
                    int sub = Mathf.CeilToInt(rdt / (1f / 120f)); float h = rdt / sub;
                    for (int i = 0; i < sub; i++) { float a = 55f * (sagTarget - ropeSag) - 2.2f * ropeSagVel; ropeSagVel += a * h; ropeSag += ropeSagVel * h; }
                    ropeSag = Mathf.Max(0f, ropeSag);
                }
                float hum = 0.012f * loadR * Mathf.Sin(simTime * 23f) + 0.008f * loadR * Mathf.Sin(simTime * 37f + 1.3f);
                Vector3 sideR = Vector3.Cross(Vector3.up, toP).normalized;
                const int N = 16;
                rope.positionCount = N + 4;
                for (int i = 0; i <= N; i++)
                {
                    float t = i / (float)N, bell = 4f * t * (1f - t);
                    Vector3 q = Vector3.Lerp(pyl, apex, t) + Vector3.down * (ropeSag * bell) + Vector3.down * (hum * Mathf.Sin(Mathf.PI * 2f * t))
                                + sideR * (ropeSagVel * 0.04f * Mathf.Sin(Mathf.PI * 2f * t));
                    if (q.y < 0.02f) q.y = 0.02f;   // a slack line lies on the water, never through it
                    rope.SetPosition(i, q);
                }
                if (Handle13W1DrawsBridle) { rope.SetPosition(N + 1, apex); rope.SetPosition(N + 2, apex); }   // fold-in W1: the mesh carries the V-bridle
                else { rope.SetPosition(N + 1, hc - handleBar * 0.16f); rope.SetPosition(N + 2, hc + handleBar * 0.16f); }
                rope.SetPosition(N + 3, apex);
                ApplyToeRope125(pyl);
            }

            SkiViewGcTrace.End("SkiView.Apply.Skier");
            SkiViewGcTrace.Begin("SkiView.WaterFx");
            WaterFx();
            SkiSpray.ClampSprayFxNow();   // after ramp/crash/plow Emit, before PerfLog.Tick
            SkiViewGcTrace.End("SkiView.WaterFx");
            if (mode == Mode.Fallen) FloatFallenSki();
            // water shader globals
            Shader.SetGlobalFloat(ID_Time, presenting ? iCurSimTime : simTime);   // P1a: wake/splash stamps are raw sim time
            Shader.SetGlobalVectorArray(ID_Splash, splash);
            Shader.SetGlobalVectorArray(ID_Wake, wake);
            Shader.SetGlobalFloat(ID_WakeN, wakeN);
            Shader.SetGlobalVectorArray(ID_Ski, skiTrail);
            Shader.SetGlobalFloat(ID_SkiN, skiN);
            Shader.SetGlobalVector(ID_Boat, new Vector4(boatPos.x, 0, boatPos.z, path.Speed(boatS)));
            Shader.SetGlobalVector(ID_BoatFwd, new Vector4(boatFwd.x, boatFwd.y, boatFwd.z, boatWake != null ? boatWake.localPosition.z : -3.0f));   // w: WakeEmitter z (stern)
            float uWake = path.Speed(boatS);
            Shader.SetGlobalFloat(ID_WakeLambda, uWake > 0.5f ? (2f * Mathf.PI * uWake * uWake / 9.81f) : 0f);   // λ=2πU²/g, MIT OCW 2.20 L21 §6.8; shader prefers _WakePts.y
            Shader.SetGlobalFloat(ID_WakeAmp, trickMode ? WakeAmpToday : WakeAmpToday * WakeAmpSkiScale);
            SkiViewGcTrace.Begin("SkiView.Apply.Cover");
            PublishSkierWaterCover();
            SkiViewGcTrace.End("SkiView.Apply.Cover");

            SkiViewGcTrace.Begin("SkiView.Apply.WaterGlobals");
            if (cam != null && cameraFollow)
            {
                SkiViewGcTrace.Begin("SkiView.UpdateCamera");
                UpdateCamera(snapCamera);
                SkiViewGcTrace.Begin("SkiView.WG.FirstPerson");
                FirstPersonRig();
                SkiViewGcTrace.End("SkiView.WG.FirstPerson");
                SkiViewGcTrace.End("SkiView.UpdateCamera");
            }
            // COLIN-OCC210: spray view corridor from the player camera to the skier (high chase / close chase, slalom pass only)
            SkiViewGcTrace.Begin("SkiView.WG.Occlusion");
            if (spray != null)
            {
                bool occ = cam != null && cameraFollow && !jcLast && (camMode == CamMode.SkierChase || camMode == CamMode.CloseChase)
                           && mode == Mode.Pass && !jumpMode && !trickMode;
                Vector3 occHead = skierPos + (skier != null ? skier.up : Vector3.up) * 1.65f;
                if (occ) { var hb = HeadBone(); if (hb != null) occHead = hb.position; }
                spray.SetOcclusionView125(occ, cam != null ? cam.transform.position : Vector3.zero, skierPos, occHead,
                    handle != null ? handle.position : skierPos + Vector3.up);
            }
            SkiViewGcTrace.End("SkiView.WG.Occlusion");
            SkiViewGcTrace.Begin("SkiView.WG.TrickBuoys");
            SinkTrickBuoys();
            SkiViewGcTrace.End("SkiView.WG.TrickBuoys");
            // A trick entry that is not in the air belongs on the water. A leftover lift left the skier standing in the sky.
            SkiViewGcTrace.Begin("SkiView.WG.TrickGround");
            if (mode == Mode.Trick && skier != null && trickAirY > 2.2f)
            {
                trickAirY = 0f;
                trickAirV = 0f;
            }
            if (mode == Mode.Trick && skier != null && !TrickAirborne && skier.position.y > 1.15f)
            {
                Vector3 grounded = skier.position;
                grounded.y = skierPos.y;
                skier.position = grounded;
            }
            SkiViewGcTrace.End("SkiView.WG.TrickGround");
            SkiViewGcTrace.End("SkiView.Apply.WaterGlobals");
        }

        /// <summary>After the fall entry, lay the skier on the vest: spine along the water, face to the sky, chest clear.</summary>
        /// <summary>Deep-water start: ski stays on the water under the boots. A chest-deep sit is kept; the ski is not used to lift him out.</summary>
        public static bool DiagDwsSeatLog = false;
        public static bool DiagLog = false;
        void KeepSkiOnWaterDuringStart()
        {
            bool settleTurn = mode == Mode.Turn && dwsUpT < 0.9f;
            if ((!WaterPose && !settleTurn) || ski == null || skier == null) return;
            float dd = WaterDepth;
            Vector3 fwd = Flat(ski.forward);
            if (fwd.sqrMagnitude < 0.2f) fwd = Flat(skier.forward);
            if (fwd.sqrMagnitude < 0.2f) fwd = Flat(boatFwd);
            float tip = settleTurn ? 6f : Mathf.Lerp(10f, 32f, Mathf.Clamp01(dd));
            // A 32 deg tip on a chest-deep sit lifts the front binding, and the boot, out of the lake.
            if (WaterPose && dd > 0.45f) tip = Mathf.Lerp(tip, 8f, Mathf.InverseLerp(0.45f, 0.90f, dd));

            Transform lf = null, rf = null;
            if (rig != null && rig.animator != null)
            {
                lf = RigBone(HumanBodyBones.LeftFoot);
                rf = RigBone(HumanBodyBones.RightFoot);
            }

            // Feet are planted on the ski. If the ski was left behind, those feet sit on the stranded ski
            // and reading the boots would pin the ski there. The sit stays under the skier root.
            Vector3 boots = skier.position;
            Vector3 p = ski.position;
            p.x = boots.x;
            p.z = boots.z;
            ski.SetPositionAndRotation(p, Quaternion.LookRotation(fwd) * Quaternion.Euler(-tip, 0f, 0f));
            // Chest-deep and the rise keep the deck under the surface. Seating the tail on the water puts the boots in the air.
            if (!(WaterPose && dd > 0.18f)) SeatSkiOnWater(ski);
            SinkChestDeepBindings();
            // Stance IK stands the pelvis back up over the ski. Lower the hips only, so the ski stays on the water,
            // then bend the knees until the boots are back in the bindings. A chest-deep sit keeps the head clear.
            if (WaterPose && rig != null && rig.animator != null)
            {
                Transform hips = RigBone(HumanBodyBones.Hips);
                Transform chest = RigBone(HumanBodyBones.Chest) ?? hips;
                Transform head = RigBone(HumanBodyBones.Head);
                // The deep-water clip walks the hips off the skier root. Put the body back over the root before the sit.
                if (hips != null)
                {
                    Vector3 hipOff = hips.position - skier.position;
                    hipOff.y = 0f;
                    if (hipOff.sqrMagnitude > 0.04f) hips.position -= hipOff;
                }
                if (hips != null && chest != null)
                {
                    float wantChest = Mathf.Lerp(0.48f, 0.04f, Mathf.Clamp01(dd));
                    float drop = chest.position.y - wantChest;
                    if (drop > 0.02f) hips.position += Vector3.down * Mathf.Min(drop, 1.15f);
                }
                rig.PlantFeetOnSki();
                if (head != null && hips != null && head.position.y < 0.40f)
                    hips.position += Vector3.up * (0.40f - head.position.y);
                rig.PlantFeetOnSki();
                if (!(WaterPose && dd > 0.18f)) SeatSkiOnWater(ski);
                SinkChestDeepBindings();
                rig.PlantFeetOnSki();
                // Boots ride the ski. If the ankles are still above the bindings, plant again after the ski is seated.
                if (lf != null && rf != null && rig.frontBoot != null && rig.rearBoot != null)
                {
                    float bootY = (rig.frontBoot.position.y + rig.rearBoot.position.y) * 0.5f;
                    if (lf.position.y > bootY + 0.10f || rf.position.y > bootY + 0.10f)
                        rig.PlantFeetOnSki();
                }
                // If the chest is still out of the water, sink the root and put the ski back on the surface under the boots.
                chest = RigBone(HumanBodyBones.Chest) ?? hips;
                head = RigBone(HumanBodyBones.Head);
                if (chest != null && chest.position.y > wantChestSafe(dd) + 0.05f)
                {
                    skier.position += Vector3.down * (chest.position.y - wantChestSafe(dd));
                    // Keep the ski under the root. Following raised feet walked the ski off the body.
                    Vector3 sp = ski.position; sp.x = skier.position.x; sp.z = skier.position.z; ski.position = sp;
                    if (!(WaterPose && dd > 0.18f)) SeatSkiOnWater(ski);
                    SinkChestDeepBindings();
                    rig.PlantFeetOnSki();
                    if (head != null && head.position.y < 0.38f) skier.position += Vector3.up * (0.38f - head.position.y);
                }
                if (lf != null && rf != null)
                {
                    float bootY = rig.frontBoot != null && rig.rearBoot != null ? (rig.frontBoot.position.y + rig.rearBoot.position.y) * 0.5f : -9f;
#if UNITY_EDITOR
                    if (Time.frameCount % 45 == 0)
                        if (DiagDwsSeatLog) Debug.Log($"[SkiView] dwsseat dd={dd:0.00} chest={(chest != null ? chest.position.y : -9f):0.00} head={(head != null ? head.position.y : -9f):0.00} foot={lf.position.y:0.00}/{rf.position.y:0.00} bootY={bootY:0.00} ski={ski.position.ToString("F2")}");
#endif
                }
            }
            else if (rig != null && rig.HeadY < 0.28f) skier.position += Vector3.up * (0.28f - rig.HeadY);
        }

        static float wantChestSafe(float dd) => Mathf.Lerp(0.48f, 0.04f, Mathf.Clamp01(dd));

        /// <summary>Keep both bindings under the surface while the skier is chest-deep. Seating the tail on the water leaves the boots in the air.</summary>
        void SinkChestDeepBindings()
        {
            if (!WaterPose || WaterDepth <= 0.18f || ski == null) return;
            // Boot transforms move with the ski in the same frame. Renderer bounds can stay at the old surface height
            // and keep driving the ski down to the lake bed.
            float top = float.NegativeInfinity;
            if (rig != null && rig.frontBoot != null && rig.rearBoot != null)
                top = Mathf.Max(rig.frontBoot.position.y, rig.rearBoot.position.y);
            if (float.IsNegativeInfinity(top))
            {
                EnsureSkiRendCache();
                for (int i = 0; i < skiRends.Length; i++)
                {
                    if (skiRends[i] == null || !skiRends[i].enabled || skiRends[i] is ParticleSystemRenderer) continue;
                    string n = skiRendNames[i];
                    if (n.IndexOf("Bind", System.StringComparison.OrdinalIgnoreCase) < 0
                        && n.IndexOf("Boot", System.StringComparison.OrdinalIgnoreCase) < 0
                        && n.IndexOf("Plate", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    top = Mathf.Max(top, skiRends[i].bounds.max.y);
                }
            }
            if (!float.IsNegativeInfinity(top))
            {
                if (top > -0.05f) ski.position += Vector3.down * (top + 0.08f);
                else if (top < -0.22f) ski.position += Vector3.up * (-0.10f - top);
            }
            // Renderer bounds lag a frame and can report the deck still on the surface after the ski has already sunk.
            // Reading them again in the same pose pass walked the ski down to the lake bed. Boots move with the ski now.
            float deck = float.NegativeInfinity;
            if (rig != null && rig.frontBoot != null && rig.rearBoot != null)
                deck = Mathf.Max(rig.frontBoot.position.y, rig.rearBoot.position.y) + 0.04f;
            else
            {
                EnsureSkiRendCache();
                for (int i = 0; i < skiRends.Length; i++)
                {
                    if (skiRends[i] == null || !skiRends[i].enabled || skiRends[i] is ParticleSystemRenderer) continue;
                    deck = Mathf.Max(deck, skiRends[i].bounds.max.y);
                }
            }
            // Chest-deep, the deck stays under the film. As the skier rises, let the ski come up with the boots
            // instead of pinning it near the lake bed after the feet have already left the sit.
            float deckFloor = Mathf.Lerp(-0.02f, -0.14f, Mathf.InverseLerp(0.18f, 0.70f, WaterDepth));
            if (deck > deckFloor) ski.position += Vector3.down * (deck - deckFloor);
            // Bounds can lag a frame behind the mesh. While the sit is still chest-deep, keep the ski origin well under the film.
            if (WaterDepth > 0.55f && ski.position.y > -0.58f)
            {
                Vector3 sunk = ski.position;
                sunk.y = -0.58f - 0.16f * WaterDepth;
                ski.position = sunk;
            }
        }

        /// <summary>After the vest float rolls the root, lay the detached ski flat on the water beside him.</summary>
        void FloatFallenSki()
        {
            if (mode != Mode.Fallen || ski == null || JumpGearOn) return;
            if (skiFloatDir.sqrMagnitude < 1e-6f) return;
            float tt = Mathf.Max(0f, actionT - fallSkiDetachT);
            Vector3 drift = skiFloatDir * (0.35f * (1f - Mathf.Exp(-tt * 0.6f)));
            Vector3 rest = skiFloatPos + drift;
            // The ski shader discards fragments below the waterline clip (0.045) while the vest float cover is on.
            // A deck parked at 0.03 m is entirely under that cut, so the floating ski disappears.
            rest.y = 0.015f;
            float pop = Mathf.Clamp01(tt / 0.45f);
            Vector3 from = skierPos; from.y = 0.02f;
            Vector3 p = Vector3.Lerp(from, rest, pop);
            p.y = Mathf.Min(p.y, 0.02f);
            Quaternion flat = Quaternion.LookRotation(skiFloatDir) * Quaternion.Euler(0f, 0f, 4f);
            ski.SetPositionAndRotation(p, flat);
            // The V3 mesh can stand up along the body after the vest-float roll. Lay that mesh flat again.
            EnsureSkiXformCache();
            for (int i = 0; i < skiXforms.Length; i++)
            {
                var t = skiXforms[i];
                if (t != null && skiXformNames[i].IndexOf("SkiV3", System.StringComparison.OrdinalIgnoreCase) >= 0 && skiXformNames[i].IndexOf("LOD", System.StringComparison.OrdinalIgnoreCase) < 0)
                    AlignSkiV3207(t);
            }
            if (pop >= 1f)
            {
                // Bindings hang below the deck, so the assembly bottom can sit on the clip while the deck floats.
                // Seat the ski deck itself just above the waterline clip.
                float low = SkiDeckBottomY(ski);
                const float seat = 0.015f;
                if (!float.IsPositiveInfinity(low) && (low < seat - 0.003f || low > seat + 0.008f))
                    ski.position += Vector3.up * (seat - low);
            }
        }

        float SkiDeckBottomY(Transform skiT)
        {
            float low = float.PositiveInfinity;
            EnsureSkiRendCache();
            if (skiT != ski) { skiRendOwner = null; EnsureSkiRendCacheFor(skiT); }
            for (int i = 0; i < skiRends.Length; i++)
            {
                if (skiRends[i] == null || !skiRends[i].enabled || skiRends[i] is ParticleSystemRenderer) continue;
                if (!skiRendNames[i].StartsWith("SkiV3_LOD", System.StringComparison.Ordinal)) continue;
                low = Mathf.Min(low, skiRends[i].bounds.min.y);
            }
            return low;
        }

        float SkiBottomY(Transform skiT)
        {
            float low = float.PositiveInfinity;
            if (skiT != ski) { skiRendOwner = null; EnsureSkiRendCacheFor(skiT); }
            else EnsureSkiRendCache();
            for (int i = 0; i < skiRends.Length; i++)
            {
                if (skiRends[i] == null || !skiRends[i].enabled) continue;
                // Spray particles live under the ski. Their world bounds sit on the water even when the ski mesh has left it.
                if (skiRends[i] is ParticleSystemRenderer) continue;
                low = Mathf.Min(low, skiRends[i].bounds.min.y);
            }
            return float.IsPositiveInfinity(low) ? skiT.position.y : low;
        }

        void SeatSkiOnWater(Transform skiT)
        {
            if (skiT == null) return;
            float low = SkiBottomY(skiT);
            if (Mathf.Abs(low - 0.02f) > 0.004f) skiT.position += Vector3.up * (0.02f - low);
        }

        Transform RigBone(HumanBodyBones b)
        {
            if (rig != null)
            {
                var cached = rig.CachedBone(b);
                if (cached != null) return cached;
            }
            var an = rig != null ? rig.animator : null;
            return an != null ? an.GetBoneTransform(b) : null;
        }

        Vector3 Palm125Core(bool left)
        {
            Vector3 w = rig != null ? (left ? rig.HandL : rig.HandR) : Vector3.zero; if (rig == null) return w;
            var k = RigBone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            return k != null ? Vector3.Lerp(w, k.position, 0.6f) : w;
        }

        void EnsureSkiRendCache() => EnsureSkiRendCacheFor(ski);

        void EnsureSkiRendCacheFor(Transform skiT)
        {
            if (skiT == null) { skiRends = System.Array.Empty<Renderer>(); skiRendNames = System.Array.Empty<string>(); skiRendOwner = null; return; }
            if (skiRendOwner == skiT && skiRends != null)
            {
                bool live = true;
                for (int i = 0; i < skiRends.Length; i++) if (skiRends[i] == null) { live = false; break; }
                if (live) return;
            }
            skiRendBuf.Clear();
            skiT.GetComponentsInChildren(true, skiRendBuf);
            bool same = skiRendOwner == skiT && skiRends != null && skiRends.Length == skiRendBuf.Count;
            if (same) for (int i = 0; i < skiRends.Length; i++) if (skiRends[i] != skiRendBuf[i]) { same = false; break; }
            if (same) return;
            skiRendOwner = skiT;
            skiRends = skiRendBuf.ToArray();
            skiRendNames = new string[skiRends.Length];
            for (int i = 0; i < skiRends.Length; i++) skiRendNames[i] = skiRends[i] != null ? skiRends[i].name : "";
        }

        void EnsureSkiXformCache()
        {
            if (ski == null) { skiXforms = System.Array.Empty<Transform>(); skiXformNames = System.Array.Empty<string>(); skiXformOwner = null; return; }
            if (skiXformOwner == ski && skiXforms != null)
            {
                bool live = true;
                for (int i = 0; i < skiXforms.Length; i++) if (skiXforms[i] == null) { live = false; break; }
                if (live) return;
            }
            skiXformBuf.Clear();
            ski.GetComponentsInChildren(true, skiXformBuf);
            bool same = skiXformOwner == ski && skiXforms != null && skiXforms.Length == skiXformBuf.Count;
            if (same) for (int i = 0; i < skiXforms.Length; i++) if (skiXforms[i] != skiXformBuf[i]) { same = false; break; }
            if (same) return;
            skiXformOwner = ski;
            skiXforms = skiXformBuf.ToArray();
            skiXformNames = new string[skiXforms.Length];
            for (int i = 0; i < skiXforms.Length; i++) skiXformNames[i] = skiXforms[i] != null ? skiXforms[i].name : "";
        }

        void EnsureSkierSkinCache()
        {
            if (skier == null) { skierSkins = System.Array.Empty<SkinnedMeshRenderer>(); skierSkinOwner = null; return; }
            skierSkinBuf.Clear();
            skier.GetComponentsInChildren(true, skierSkinBuf);
            bool same = skierSkinOwner == skier && skierSkins != null && skierSkins.Length == skierSkinBuf.Count;
            if (same) for (int i = 0; i < skierSkins.Length; i++) if (skierSkins[i] != skierSkinBuf[i]) { same = false; break; }
            if (same) return;
            skierSkinOwner = skier;
            skierSkins = skierSkinBuf.ToArray();
        }

        /// <summary>Deep-water sit and end-of-pass sink: drop the root until the waterline crosses the vest, face still clear.</summary>
        void SettleDeepSit()
        {
            if (skier == null || rig == null || rig.animator == null) return;
            Transform head = RigBone(HumanBodyBones.Head);
            Transform chest = RigBone(HumanBodyBones.Chest) ?? RigBone(HumanBodyBones.Hips);
            if (head == null || chest == null) return;
            const float chestWant = 0.10f;
            const float headMin = 0.22f;
            if (chest.position.y > chestWant && head.position.y > headMin)
                skier.position += Vector3.down * Mathf.Min(chest.position.y - chestWant, head.position.y - headMin);
            head = RigBone(HumanBodyBones.Head);
            if (head != null && head.position.y < headMin)
                skier.position += Vector3.up * (headMin - head.position.y);
        }

        void SettleVestFloat()
        {
            if (skier == null || rig == null || rig.animator == null) return;
            Transform head = RigBone(HumanBodyBones.Head);
            Transform hips = RigBone(HumanBodyBones.Hips);
            Transform chest = RigBone(HumanBodyBones.Chest) ?? hips;
            if (head == null || hips == null || chest == null) return;

            Vector3 spine = head.position - hips.position;
            if (spine.sqrMagnitude < 1e-4f) return;
            spine.Normalize();
            // Chest forward is the face direction on this Mixamo humanoid. If that axis runs up the spine, use chest up.
            Vector3 face = chest.forward;
            if (Mathf.Abs(Vector3.Dot(face, spine)) > 0.75f) face = chest.up;
            face = Vector3.ProjectOnPlane(face, spine);
            if (face.sqrMagnitude < 1e-4f) face = Vector3.ProjectOnPlane(head.forward, spine);
            if (face.sqrMagnitude < 1e-4f) return;
            face.Normalize();

            Vector3 spineWant = Flat(fallFace);
            if (spineWant.sqrMagnitude < 0.2f) spineWant = Vector3.forward;
            if (Vector3.Dot(spine, spineWant) < 0f) spineWant = -spineWant;

            Quaternion have = Quaternion.LookRotation(face, spine);
            Quaternion want = Quaternion.LookRotation(Vector3.up, spineWant);
            skier.rotation = want * Quaternion.Inverse(have) * skier.rotation;

            head = RigBone(HumanBodyBones.Head);
            hips = RigBone(HumanBodyBones.Hips);
            // A flat supine board puts the head and hips at the same height. Lifting the face then lifts the hips out of the water.
            // Tip the body so the head rides above the hips, then sink the hips under the surface.
            if (head != null && hips != null)
            {
                float span = Vector3.Distance(head.position, hips.position);
                float rise = head.position.y - hips.position.y;
                const float wantRise = 0.22f;
                if (span > 0.35f && rise < wantRise - 0.02f)
                {
                    Vector3 axis = Vector3.Cross((head.position - hips.position).normalized, Vector3.up);
                    if (axis.sqrMagnitude < 1e-4f) axis = skier.right;
                    axis.Normalize();
                    float ang = Mathf.Asin(Mathf.Clamp((wantRise - rise) / span, -0.55f, 0.55f)) * Mathf.Rad2Deg;
                    skier.RotateAround(hips.position, axis, ang);
                    head = RigBone(HumanBodyBones.Head);
                    hips = RigBone(HumanBodyBones.Hips);
                    if (head != null && hips != null && head.position.y < hips.position.y)
                        skier.RotateAround(hips.position, axis, -2f * ang);
                }
            }

            head = RigBone(HumanBodyBones.Head);
            hips = RigBone(HumanBodyBones.Hips);
            chest = RigBone(HumanBodyBones.Chest) ?? hips;
            Vector3 floatOff = hips.position - skier.position;
            floatOff.y = 0f;
            if (floatOff.sqrMagnitude > 0.04f) hips.position -= floatOff;
            hips = RigBone(HumanBodyBones.Hips);
            if (hips != null && hips.position.y > -0.18f) skier.position += Vector3.down * (hips.position.y + 0.22f);
            if (hips != null && hips.position.y < -0.32f) skier.position += Vector3.up * (-0.22f - hips.position.y);
            head = RigBone(HumanBodyBones.Head);
            // Face stays clear. A 0.16 m floor was lifting the hips back onto the surface after the sink.
            if (head != null && head.position.y < 0.11f) skier.position += Vector3.up * (0.11f - head.position.y);
            chest = RigBone(HumanBodyBones.Chest) ?? hips;
            hips = RigBone(HumanBodyBones.Hips);
            // Sink until the waterline crosses the vest, and keep the face clear.
            if (chest != null && chest.position.y > -0.02f && head != null && head.position.y > 0.11f)
                skier.position += Vector3.down * Mathf.Min(chest.position.y + 0.06f, head.position.y - 0.11f);
        }

        /// <summary>Close the lake over the chest-deep sit and the vest float. The cover follows the posed body, not the root.</summary>
        public void PublishSkierWaterCover()
        {
            float coverR = (mode == Mode.DeepStart || mode == Mode.Sink || (mode == Mode.Fallen && actionT >= 1.15f)) ? 2.8f : 0f;
            Vector3 coverAt = skier != null ? skier.position : skierPos;
            if (rig != null && rig.animator != null)
            {
                Transform hips = RigBone(HumanBodyBones.Hips);
                Transform head = RigBone(HumanBodyBones.Head);
                if (hips != null && head != null) coverAt = (hips.position + head.position) * 0.5f;
                else if (hips != null) coverAt = hips.position;
            }
            Shader.SetGlobalVector(ID_SkierCover, new Vector4(coverAt.x, coverAt.y, coverAt.z, coverR));
            // Cut at the waterline. A cut that follows the chest climbs with the rise and hides the vest.
            float clipY = coverR > 0.05f ? 0.045f : 0.02f;
            Shader.SetGlobalFloat(ID_WaterClipY, clipY);
            SkierWaterClip216.Sync(skier, coverR > 0.05f);
        }

        /// <summary>Edit-mode captures pose the rig, then render immediately. Skinned meshes otherwise keep the previous fall pose.</summary>
        void RefreshSkierSkin()
        {
            if (skier == null) return;
            EnsureSkierSkinCache();
            for (int i = 0; i < skierSkins.Length; i++)
            {
                var sm = skierSkins[i];
                if (sm == null) continue;
                sm.updateWhenOffscreen = true;
                sm.forceMatrixRecalculationPerRender = true;
            }
        }

        /// <summary>Trick entry balls sit in the water. Kept out of Trick.cs so the store-port byte check stays intact.</summary>
        void SinkTrickBuoys()
        {
            const float y = 0.05f;
            if (trickBuoyL != null && trickBuoyL.activeSelf) { var p = trickBuoyL.transform.position; p.y = y; trickBuoyL.transform.position = p; }
            if (trickBuoyR != null && trickBuoyR.activeSelf) { var p = trickBuoyR.transform.position; p.y = y; trickBuoyR.transform.position = p; }
        }

        /// <summary>jumptrick-211: in jump and trick mode, camera smoothing time constants are capped at JT_CAM_SMOOTH_S (SmoothDamp half-response
        /// ~0.1 s instead of 0.2-0.38 s). Slalom (neither flag set) returns the original value unchanged.</summary>
        const float JT_CAM_SMOOTH_S = 0.10f;
        float JtCam211(float smooth) => (jumpMode || trickMode) ? Mathf.Min(smooth, JT_CAM_SMOOTH_S) : smooth;
        public enum CamMode { Broadcast, SkierChase, FirstPerson, CloseChase, FaceCloseUp }   // pass 17: SkierChase = the higher chase view (player default)
        [Header("Camera (pass 7)")]
        public CamMode camMode = CamMode.Broadcast;
        // pass 8/9: low in the boat ahead of the pylon (at the windshield), on the rope line extended, looking straight back down the rope
        // (TWBC boat cam). Pass 9: ~16 deg lens, skier ~25% of the frame, so the pylon post and the stern deck edge fill the bottom
        // of the frame like the reference; 2.2 m from the pylon so the ball isn't a giant blob
        public float bcExtraRise = 0.2f, bcBehindPylon = 2.2f, bcPylonTopAboveTow = 0.04f, bcPylonInFrame = 0.42f, bcSkierH = 1.35f, bcSkierFrac = 0.22f, bcMinFov = 14f, bcMaxFov = 34f,
                     bcLookSmooth = 0.12f, bcFovSmooth = 0.4f, bcDirSmooth = 0.25f, bcMaxYaw = 50f, bcNearClip = 1.3f, bcTiltDown = 1.3f;
        Vector3 bcLook, bcLookVel, bcDir, bcDirVel; float bcFov, bcFovVel, bcRise, bcRiseVel;
        void UpdateCamera(bool snap)
        {
            // pass 17: switchable cameras with smooth blends; the jump shore camera still takes over unless first person is on
            SkiViewGcTrace.Begin("SkiView.Cam.Face");
            UpdateGaze211();   // QAFIX-210m4: eye gaze + blink (SkiViewGame.Gaze211.cs), every camera
            UpdateOspreyMH211();   // 6d2i OSPREY MH routing + LOD force + budget log (SkiViewGame.OspreyMH211.cs); SKIVIEW_OSPREYMH=0 -> no-op except the budget log
            UpdateCrew12();   // r12 crew seat sockets + placeholder bodies (SkiViewGame.Crew12.cs)
            UpdateLids211();   // HOLLY-V5-LIDS-210m7 / 211m1-wire: one lid driver (Blink OFF via SKIVIEW_IDLEBLINK211=0)
            SkiViewGcTrace.End("SkiView.Cam.Face");
            if (DebugTopCam()) return;   // b9.1e: cam=top debug overhead
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (DebugSideCam211()) return;   // REF211-POSE-FIX: F8 debug side camera (SkiViewGame.SideCam211.cs), dev/editor only
#endif
            SkiViewGcTrace.Begin("SkiView.Cam.Mode");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Switch");
            if (camMode != camModeLast) { bool wasFace = camModeLast == CamMode.FaceCloseUp; BeginCamBlend(); camModeLast = camMode; if (camMode == CamMode.FaceCloseUp) { faceCamOff = Vector3.zero; camBlend = 1f; } if (wasFace || camMode == CamMode.FaceCloseUp) SetHair125(jumpMode); }
            SkiViewGcTrace.End("SkiView.Cam.Mode.Switch");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Osprey");
            if (mhShown211) UpdateOspreyMH211();   // 6d2i: re-assert the SV_Head/Hair125 renderer hide after a SetHair125 on a face-cam switch (no one-frame Hair125 flash)
            SkiViewGcTrace.End("SkiView.Cam.Mode.Osprey");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Jump");
            bool jc = camMode != CamMode.FirstPerson && UpdateJumpCamera(snap);   // pass 14: shore camera through the ramp, flight and ride-out
            if (jc != jcLast) { if (!jc) BeginCamBlend(); jcLast = jc; }
            SkiViewGcTrace.End("SkiView.Cam.Mode.Jump");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.View");
            if (!jc)
            {
                if (camMode == CamMode.Broadcast) UpdateBroadcastCamera(snap);
                else if (camMode == CamMode.FirstPerson) UpdateFirstPersonCamera(snap);
                else if (camMode == CamMode.CloseChase) UpdateCloseChaseCamera(snap);
                else if (camMode == CamMode.FaceCloseUp) UpdateFaceCamera(snap);
                else UpdateHighChaseCamera(snap);
            }
            SkiViewGcTrace.End("SkiView.Cam.Mode.View");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Heads");
            UpdateMhHeads12();   // r12-mhheads r4: AFTER UpdateFaceCamera so MH ForceLOD is not left at Athletes/Osprey maximumLODLevel clamp (Phone-M/L); re-hide / crew / rebuild; 0 B per frame
            SkiViewGcTrace.End("SkiView.Cam.Mode.Heads");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Blend");
            ApplyCamBlend(snap);
            SkiViewGcTrace.End("SkiView.Cam.Mode.Blend");
            SkiViewGcTrace.End("SkiView.Cam.Mode");
            SkiViewGcTrace.Begin("SkiView.Cam.Trees");
            KeepCameraOutOfTrees();
            SkiViewGcTrace.End("SkiView.Cam.Trees");
        }

        /// <summary>Pull the gameplay camera back over the water if the lens enters the shore, a bank, or a tree.</summary>
        void KeepCameraOutOfTrees()
        {
            if (cam == null || camMode == CamMode.FirstPerson) return;
            Vector3 p = cam.transform.position;
            Vector3 open = skierPos; open.y = Mathf.Max(p.y, 1.2f);
            bool blocked = p.y < 0.45f || GroundY(p) > -0.35f;
            if (!blocked)
            {
                Vector3 toOpen = open - p;
                float dist = toOpen.magnitude;
                if (dist > 0.4f && SphereCastClosest(p, 0.35f, toOpen / dist, out RaycastHit hit, Mathf.Min(dist, 8f), ~0))
                {
                    string hn = CamHitName(hit.collider);
                    if (hit.collider != null && hit.collider.transform != skier && !hn.Contains("Water") && !hn.Contains("Buoy") && GroundY(hit.point) > -0.2f)
                        blocked = true;
                }
            }
            if (!blocked && CameraInsideTree(p)) blocked = true;
            if (!blocked && CameraInsideSolid(p)) blocked = true;
            if (!blocked)
            {
                // A chase lens that sits on the waterline fills the frame with the lake and loses the skier.
                if (p.y < 1.15f && GroundY(p) < -0.2f) { p.y = 1.15f; cam.transform.position = p; }
                return;
            }
            for (int i = 0; i < 12 && (p.y < 1.15f || GroundY(p) > -0.35f || CameraInsideTree(p) || CameraInsideSolid(p)); i++)
                p = Vector3.Lerp(p, open, 0.32f);
            if (p.y < 1.15f) p.y = 1.15f;
            cam.transform.position = p;
        }

        struct CachedTree216 { public float wx, wz, radiusSq, groundY, topY; }
        [System.NonSerialized] TerrainData cachedTreeTd;
        [System.NonSerialized] int cachedTreeCount = -1;
        [System.NonSerialized] CachedTree216[] cachedTrees;
        [System.NonSerialized] int[] treeGridHeads, treeGridNext;
        [System.NonSerialized] int treeGridW, treeGridH;
        [System.NonSerialized] float treeGridMinX, treeGridMinZ;
        const float TreeGridCell = 8f;

        void RebuildTreeGrid(Terrain terrain, TerrainData td)
        {
            cachedTreeTd = td;
            int n = td.treeInstanceCount;
            cachedTreeCount = n;
            if (n <= 0) { cachedTrees = System.Array.Empty<CachedTree216>(); treeGridHeads = null; treeGridNext = null; return; }
            var trees = td.treeInstances;   // single load-time read; 0 B/frame thereafter
            Vector3 origin = terrain.transform.position;
            Vector3 size = td.size;
            cachedTrees = new CachedTree216[trees.Length];
            treeGridMinX = origin.x;
            treeGridMinZ = origin.z;
            treeGridW = Mathf.Max(1, Mathf.CeilToInt(size.x / TreeGridCell));
            treeGridH = Mathf.Max(1, Mathf.CeilToInt(size.z / TreeGridCell));
            int cells = treeGridW * treeGridH;
            treeGridHeads = new int[cells];
            for (int c = 0; c < cells; c++) treeGridHeads[c] = -1;
            treeGridNext = new int[trees.Length];
            for (int i = 0; i < trees.Length; i++)
            {
                var t = trees[i];
                float wx = origin.x + t.position.x * size.x;
                float wz = origin.z + t.position.z * size.z;
                float r = 1.15f * Mathf.Max(0.6f, t.widthScale);
                float g = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + origin.y;
                cachedTrees[i] = new CachedTree216 { wx = wx, wz = wz, radiusSq = r * r, groundY = g, topY = g + 7.5f * Mathf.Max(0.6f, t.heightScale) };
                int cx = Mathf.Clamp((int)((wx - treeGridMinX) / TreeGridCell), 0, treeGridW - 1);
                int cz = Mathf.Clamp((int)((wz - treeGridMinZ) / TreeGridCell), 0, treeGridH - 1);
                int cell = cz * treeGridW + cx;
                treeGridNext[i] = treeGridHeads[cell];
                treeGridHeads[cell] = i;
            }
        }

        /// <summary>Terrain trees usually have no collider, so a sphere cast misses them. Treat the lens as blocked inside a crown.</summary>
        bool CameraInsideTree(Vector3 p)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null) return false;
            var td = terrain.terrainData;
            int n = td.treeInstanceCount;
            if (n <= 0) return false;
            if (td != cachedTreeTd || n != cachedTreeCount) RebuildTreeGrid(terrain, td);
            if (treeGridHeads == null) return false;
            int cx = (int)Mathf.Floor((p.x - treeGridMinX) / TreeGridCell);
            int cz = (int)Mathf.Floor((p.z - treeGridMinZ) / TreeGridCell);
            int x0 = Mathf.Max(0, cx - 1), x1 = Mathf.Min(treeGridW - 1, cx + 1);
            int z0 = Mathf.Max(0, cz - 1), z1 = Mathf.Min(treeGridH - 1, cz + 1);
            for (int gz = z0; gz <= z1; gz++)
            {
                int row = gz * treeGridW;
                for (int gx = x0; gx <= x1; gx++)
                {
                    for (int i = treeGridHeads[row + gx]; i >= 0; i = treeGridNext[i])
                    {
                        var t = cachedTrees[i];
                        float dx = p.x - t.wx, dz = p.z - t.wz;
                        if (dx * dx + dz * dz > t.radiusSq) continue;
                        if (p.y > t.groundY + 0.4f && p.y < t.topY) return true;
                    }
                }
            }
            return false;
        }

        readonly RaycastHit[] camCastHits = new RaycastHit[16];
        bool RaycastClosest(Vector3 origin, Vector3 dir, out RaycastHit hit, float dist, int mask)
        {
            hit = default;
            int n = Physics.RaycastNonAlloc(origin, dir, camCastHits, dist, mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; bool any = false;
            for (int i = 0; i < n; i++)
            {
                if (camCastHits[i].distance >= best) continue;
                best = camCastHits[i].distance; hit = camCastHits[i]; any = true;
            }
            return any;
        }
        bool SphereCastClosest(Vector3 origin, float radius, Vector3 dir, out RaycastHit hit, float dist, int mask)
        {
            hit = default;
            int n = Physics.SphereCastNonAlloc(origin, radius, dir, camCastHits, dist, mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; bool any = false;
            for (int i = 0; i < n; i++)
            {
                if (camCastHits[i].distance >= best) continue;
                best = camCastHits[i].distance; hit = camCastHits[i]; any = true;
            }
            return any;
        }

        string CamHitName(Collider c)
        {
            if (c == null) return "";
            if (c == lastCamHit && lastCamHitName != null) return lastCamHitName;
            lastCamHit = c; lastCamHitName = c.name; return lastCamHitName;
        }

        Renderer[] solidRends;
        /// <summary>Jump rocks and shore walls often have no collider. Pull the lens out if it sits inside a large solid.</summary>
        bool CameraInsideSolid(Vector3 p)
        {
            if (!jumpMode) return false;
            if (solidRends == null)
            {
                solidRends = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
                solidRendNames = new string[solidRends.Length];
                for (int k = 0; k < solidRends.Length; k++) solidRendNames[k] = solidRends[k] != null ? solidRends[k].name : "";
            }
            for (int i = 0; i < solidRends.Length; i++)
            {
                var r = solidRends[i];
                if (r == null || !r.enabled) continue;
                if (r is ParticleSystemRenderer || r is SkinnedMeshRenderer) continue;
                string n = solidRendNames != null && i < solidRendNames.Length ? solidRendNames[i] : "";
                if (n.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (n.IndexOf("Buoy", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                Bounds b = r.bounds;
                if (b.size.x > 80f && b.size.z > 80f) continue;
                if (b.size.y < 1.1f) continue;
                b.Expand(0.45f);
                if (b.Contains(p)) return true;
            }
            return false;
        }

        void UpdateHighChaseCamera(bool snap)
        {
            // legacy chase: behind and above the skier, looking up the rope toward the boat
            bool turn = mode != Mode.Pass;
            Vector3 back = -boatFwd;
            Vector3 want, look;
            float fov = 52f;
            if (IsPostPassCam)
            {
                // 210: post-pass swing stays at eye level (~2.1 m), frames skier + boat, never through the trees
                // Shorter back so tight lakes (Heron Marsh) stay over the water.
                Vector3 cf = Flat(boatFwd);
                float span = Vector3.Distance(new Vector3(skierPos.x, 0f, skierPos.z), new Vector3(boatPos.x, 0f, boatPos.z));
                float backM = Mathf.Clamp(Mathf.Max(8f, span * 0.4f), 8f, 16f);
                look = Vector3.Lerp(skierPos, boatPos, 0.45f) + Vector3.up * 1.15f;
                want = Vector3.Lerp(skierPos, boatPos, 0.3f) - cf * backM;
                want.y = WaterY(want) + PostCamY;
                ClampPostPassCam(ref want, look);
                fov = Mathf.Clamp(52f + Mathf.Max(0f, span - 20f) * 0.25f, 52f, 64f);
            }
            else
            {
                want = skierPos + back * (turn ? 14f : 9.5f) + Vector3.up * (turn ? 7.5f : 3.6f)
                               + Vector3.Cross(Vector3.up, boatFwd) * PresLateral * 0.3f;
                look = Vector3.Lerp(skierPos, boatPos, 0.38f) + Vector3.up * 1.2f;
            }
            // jump-control-20261110: on the jump approach, ease the aim toward the ramp and open the lens a little as it nears, so the
            // ramp moves from the top edge toward the centre of the frame while the skier stays in the lower half. TUNING PLACEHOLDERS:
            // 160 m / 40 m blend window, 0.55 max aim share, 60 deg lens.
            if (mode == Mode.Jump && jphase == JPhase.Approach && jumpRamp != null)
            {
                float dToe = Vector3.Dot(jToe - skierPos, jAxis);
                float w = Mathf.Clamp01((160f - dToe) / (160f - 40f));
                Vector3 rampMid = (jLip + jToe) * 0.5f + Vector3.up * (rampHeight * 0.5f);
                look = Vector3.Lerp(look, rampMid, 0.55f * w);
                fov = Mathf.Lerp(52f, 60f, w);
                // jump-control v3f: from JF_START_M out, slide the chase camera onto the skier->ramp line (JF_BACK_M behind, JF_UP_M up)
                jfW = Mathf.Clamp01((JF_START_M - dToe) / JF_BLEND_M);
                Vector3 toR = rampMid - skierPos; toR.y = 0f; toR = toR.sqrMagnitude > 1e-4f ? toR.normalized : boatFwd;
                toR = JaCamSwing210b(toR);   // jumptrick-210b (c) SPEC C-1: off the line during the cut (unchanged otherwise)
                // r6b21: keep the approach camera over open water - 35 m back on a narrow lake (Heron Marsh pass 1) put it inside the shore foliage
                float jb = JF_BACK_M; while (jb > 8f && GroundY(skierPos - toR * jb) > -0.3f) jb -= 3f;
                want = Vector3.Lerp(want, skierPos - toR * jb + Vector3.up * JF_UP_M, jfW);
            }
            else jfW = 0f;
            if (!IsPostPassCam && !(mode == Mode.Jump && jphase == JPhase.Approach))
                fov += DynamicFovBonus(Mathf.Max(1e-4f, Time.deltaTime), snap || !Application.isPlaying, 5.0f);
            cam.fieldOfView = fov; cam.nearClipPlane = 0.2f;
            if (snap || !Application.isPlaying) cam.transform.position = want;
            else cam.transform.position = Vector3.SmoothDamp(cam.transform.position, want, ref camVel, JtCam211(0.35f));   // jumptrick-211
            if (IsPostPassCam)
            {
                Vector3 p = cam.transform.position;
                ClampPostPassCam(ref p, look);
                cam.transform.position = p;
            }
            if (jfW > 0f)
            {
                // ...then aim and zoom so the skier and the ramp's four top corners fit the HUD-free band of the frame
                FitJumpApproach(cam.transform.position, out Vector3 fitLook, out float fitFov);
                look = Vector3.Lerp(look, fitLook, jfW); cam.fieldOfView = Mathf.Lerp(fov, fitFov, jfW);
            }
            cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position);
            if (jfW > 0f)
            {
                // r6b21: clip shore foliage between the long-lens approach camera and the skier (Heron Marsh pass 1 sat in a tree).
                // Push the near plane out to 60% of the skier distance, but never past where the frame's bottom edge meets the water.
                Vector3 cp = cam.transform.position; float hf = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                float a = Mathf.Asin(Mathf.Clamp(-cam.transform.forward.y, -1f, 1f)) + hf;
                float dw = (a > 0.01f && cp.y > 0.1f) ? cp.y / Mathf.Sin(a) * Mathf.Cos(hf) * 0.9f : 1000f;
                float nc = Mathf.Max(0.2f, Mathf.Min(dw, 0.6f * Vector3.Distance(cp, skierPos)));
                cam.nearClipPlane = Mathf.Lerp(0.2f, nc, jfW);
            }
        }

        // jump-control v3f: jump-approach framing. TUNING PLACEHOLDERS, chosen with tools/framing_v3f.py (camera math, not a render):
        // blend in from 150 m to 125 m before the toe; camera 35 m behind and 4 m above the skier on the skier->ramp line; content kept out of
        // the top 25% / bottom 21% of the frame (safe inset + scorebug / pips, call plate / hints) and inside 80% of the width; lens 5-60 deg.
        const float JF_START_M = 150f, JF_BLEND_M = 25f, JF_BACK_M = 35f, JF_UP_M = 4f, JF_TOP = 0.25f, JF_BOT = 0.21f, JF_HBAND = 0.8f, JF_MAX_FOV = 60f;
        // r6b21 QA A/B: ?jfminfov=20 tests a 20 deg lens floor (B); default 5 = Raymond v3f (A). Any non-cosmetic arg already makes a run unranked.
        static float JF_MIN_FOV { get { if (float.IsNaN(jfMinFovCached)) jfMinFovCached = float.TryParse(SkiViewArgs.Get("jfminfov"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? Mathf.Clamp(f, 1f, 60f) : 5f; return jfMinFovCached; } }
        float jfW;
        void FitJumpApproach(Vector3 cp, out Vector3 lookAt, out float fovOut)
        {
            float rw = rampWidth * 0.5f; Vector3 side = Vector3.Cross(Vector3.up, boatFwd).normalized * 0.4f;
            Vector3 lipTop = jLip + Vector3.up * rampHeight;
            jumpFitPts[0] = lipTop - jRight * rw; jumpFitPts[1] = lipTop + jRight * rw; jumpFitPts[2] = jToe - jRight * rw; jumpFitPts[3] = jToe + jRight * rw; jumpFitPts[4] = skierPos + side; jumpFitPts[5] = skierPos + Vector3.up * 1.8f - side;
            Vector3[] pts = jumpFitPts;
            float y0 = 0f, yMin = 0f, yMax = 0f, pMin = 0f, pMax = 0f;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 d = pts[i] - cp; float hz = new Vector2(d.x, d.z).magnitude;
                float yaw = Mathf.Atan2(d.x, d.z), pitch = Mathf.Atan2(d.y, hz);
                if (i == 0) { y0 = yaw; yMin = yMax = yaw; pMin = pMax = pitch; continue; }
                yaw = y0 + Mathf.DeltaAngle(y0 * Mathf.Rad2Deg, yaw * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                yMin = Mathf.Min(yMin, yaw); yMax = Mathf.Max(yMax, yaw); pMin = Mathf.Min(pMin, pitch); pMax = Mathf.Max(pMax, pitch);
            }
            float aspect = cam.aspect > 0.1f ? cam.aspect : 16f / 9f;
            float vV = 2f * Mathf.Atan(Mathf.Tan((pMax - pMin) * 0.5f) / (1f - JF_TOP - JF_BOT));
            float vH = 2f * Mathf.Atan(Mathf.Tan((yMax - yMin) / JF_HBAND * 0.5f) / aspect);
            fovOut = Mathf.Clamp(Mathf.Max(vV, vH) * Mathf.Rad2Deg, JF_MIN_FOV, JF_MAX_FOV);
            float yawC = (yMin + yMax) * 0.5f, pitchC = (pMin + pMax) * 0.5f + (JF_TOP - JF_BOT) * fovOut * Mathf.Deg2Rad * 0.5f;
            lookAt = cp + new Vector3(Mathf.Sin(yawC) * Mathf.Cos(pitchC), Mathf.Sin(pitchC), Mathf.Cos(yawC) * Mathf.Cos(pitchC)) * 10f;
        }

        /// <summary>Broadcast boat camera, in the TWBC tournament style (reference/twbc, study only). It is mounted low in the boat just ahead of
        /// and above the pylon, on the rope line, and looks back down the rope at the skier, so the pylon and rope enter from the bottom centre and the
        /// wake fills the foreground. The camera is gimbal-stabilised: the boat's pitch and roll are ignored, so the horizon stays level.
        /// Pan and tilt smoothly follow the skier with a little lead, and the lens zooms with the distance so the skier keeps a
        /// constant size (~38% of the frame height). It goes wider in the slow island turns.</summary>
        void UpdateBroadcastCamera(bool snap)
        {
            Vector3 tow = boatTow != null ? boatTow.position : Pylon() + Vector3.up * SkierSim.PYLON_Y;
            Vector3 pylonTop = tow + Vector3.up * bcPylonTopAboveTow;
            // look at the skier's middle (handle height), so the rope runs from the pylon top at bottom centre straight up to the hands
            Vector3 target = skierPos + Vector3.up * (mode == Mode.Fallen ? 0.3f : 0.8f);
            // the mount slides round the pylon so it stays on the rope line (pylon top directly under the skier, the rope line of sight
            // clears the seats); at wide angles it sits a little outboard of the gunwale, like a jib arm (never in shot)
            Vector3 toSkier = target - tow; toSkier.y = 0f;
            Vector3 aft = -boatFwd; aft.y = 0f; aft.Normalize();
            Vector3 dir = toSkier.sqrMagnitude > 1f ? toSkier.normalized : aft;
            float yaw = Vector3.SignedAngle(aft, dir, Vector3.up);
            float maxYaw = mode == Mode.Jump ? 72f : bcMaxYaw;   // pass 14: the jump approach swings much wider than a slalom pass
            dir = Quaternion.AngleAxis(Mathf.Clamp(yaw, -maxYaw, maxYaw), Vector3.up) * aft;
            float D = toSkier.magnitude + bcBehindPylon;
            // zoom so the skier (~1.35 m visible above the water, crouched) fills ~38% of the frame height (the real boat cam is a telephoto: a 50-60 deg lens
            // would make the skier ~7-10% tall at 18-23 m); wider in the turns
            float wantFov = 2f * Mathf.Atan(bcSkierH / bcSkierFrac * 0.5f / Mathf.Max(6f, D)) * Mathf.Rad2Deg * (mode == Mode.Pass ? 1f : mode == Mode.Jump ? 0.72f : 1.6f);   // pass 14: jump approach: tighter than a pass (skier ~30% of the frame), no turn widening
            float aspect = cam.aspect > 0.1f ? cam.aspect : 16f / 9f;
            wantFov = Mathf.Clamp(wantFov, mode == Mode.Jump ? 10f : bcMinFov, bcMaxFov) * Mathf.Lerp(1.25f, 1f, Mathf.InverseLerp(1.3f, 1.7f, aspect));   // 4:3 tablets get a little wider; 16:9 and up as specified
            bool hard = snap || !Application.isPlaying || bcFov <= 0f;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            if (hard) { bcDir = dir; bcDirVel = Vector3.zero; bcFov = wantFov; bcFovVel = 0f; }
            else
            {
                bcDir = Vector3.SmoothDamp(bcDir, dir, ref bcDirVel, JtCam211(bcDirSmooth), Mathf.Infinity, dt);   // jumptrick-211
                bcFov = Mathf.SmoothDamp(bcFov, wantFov, ref bcFovVel, JtCam211(bcFovSmooth), Mathf.Infinity, dt);
            }
            Vector3 bd = bcDir; bd.y = 0f; bd = bd.sqrMagnitude > 1e-4f ? bd.normalized : aft;
            // camera height: just enough above the pylon top that the ball pokes into the bottom ~22% of the lower half-frame
            float half = 0.5f * bcFov * Mathf.Deg2Rad, rise = 0.1f;
            for (int it = 0; it < 4; it++)
            {
                float axisDown = Mathf.Atan2(pylonTop.y + rise - target.y, D) + bcTiltDown * Mathf.Deg2Rad;
                rise = Mathf.Clamp(bcBehindPylon * Mathf.Tan(axisDown + bcPylonInFrame * half), 0.02f, 0.6f);
            }
            if (hard) { bcRise = rise; bcRiseVel = 0f; } else bcRise = Mathf.SmoothDamp(bcRise, rise, ref bcRiseVel, JtCam211(bcFovSmooth), Mathf.Infinity, dt);   // jumptrick-211
            Vector3 mount = pylonTop - bd * bcBehindPylon + Vector3.up * (bcRise + bcExtraRise);   // Scott Oct 23: +0.2 m so the pylon ball and rope don't block the skier
            if (hard) { bcLook = target; bcLookVel = Vector3.zero; }
            else bcLook = Vector3.SmoothDamp(bcLook, target, ref bcLookVel, JtCam211(bcLookSmooth), Mathf.Infinity, dt);   // jumptrick-211
            float plane = Mathf.InverseLerp(4f, 15.2f, path.Speed(boatS));
            float shake = ReducedMotion ? 0f : 0.05f * plane;   // stabilised head: only a little hull buzz gets through
            cam.transform.position = mount;
            // tilted a touch below the skier (skier sits just above centre) so the stern deck edge crosses the bottom of the frame
            cam.transform.rotation = Quaternion.LookRotation(bcLook - mount, Vector3.up) * Quaternion.Euler(bcTiltDown + shake * Mathf.Sin(simTime * 41f), shake * 0.6f * Mathf.Sin(simTime * 29f + 0.7f), 0f);
            cam.fieldOfView = bcFov;
            cam.nearClipPlane = bcNearClip;   // clips the windshield frame just behind the mount (the camera looks aft)
        }

        /// <summary>Pass 15: load the next lake scene (each lake has its own terrain, shore, trees, buildings, course, sky and boat colours).</summary>
        public void NextLake()
        {
            if (lakeScenes == null || lakeScenes.Length < 2) return;
            SkiAudio.Instance?.UiConfirm();
            int i = System.Array.IndexOf(lakeScenes, SceneManager.GetActiveScene().name);
            string next = lakeScenes[(i + 1 + lakeScenes.Length) % lakeScenes.Length];
            if (SkiViewBoot.Active) SkiViewBoot.Load(next);                       // pass 16: Addressables (per-lake bundles / asset packs)
            else if (Application.CanStreamedLevelBeLoaded(next)) SceneManager.LoadScene(next);
        }
        public Vector3 SkierPos => skierPos;
        public Vector3 BoatPos => boatPos;
        float leanInbS;
        // pass 18 audio taps (read by SkiAudio each frame)
        public float Throttle => throttle;
        public float BoatSpeed => path != null && path.Count > 0 ? path.Speed(boatS) * SpeedMul * throttle : 0f;
        public float SkierSpeed => skierVel.magnitude;
        public float SprayEdge { get; private set; }
        public SkiSpray Spray125 => spray;   // #125 TURNWALL: SkiAudio reads WallW125 / subscribes to the wall events (Sol)
        public float SkierDepth => mode == Mode.Sink || mode == Mode.DeepStart ? WaterDepth : 0f;
        public float VisLeanDbg => leanRightDeg;
        public float WaterLiftDbg => waterLift125;
        public int SkipCount { get; private set; }
        [Header("Audio (pass 18)")] public AudioClip ambientClip;   // per-lake baked ambient bed (lives in the lake's pack)
        public Vector3 BoatFwd => boatFwd;
        public float BoatS => boatS;

        // ---------- HUD ----------
        GUIStyle big, small, btn;
        void OnGUI()
        {
            if (!Application.isPlaying) return;
            var svui = SkiView.UI.SkiViewUI.Instance; if (svui != null || HudHidden) return;   // pass 19: the whole HUD is on Julia's kit now (IMGUI only without the UI resources)
            float k = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1));
            // pass 17: keep text and buttons inside the safe area (notch / cutout on either side in both landscape directions)
            Rect sa = Screen.safeArea;
            float insL = sa.xMin / k, insR = (Screen.width - sa.xMax) / k, insT = (Screen.height - sa.yMax) / k;
            float Wfull = Screen.width / k;
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                small = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                btn = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };
                big.normal.textColor = Color.white; small.normal.textColor = Color.white;
            }
            GUI.color = new Color(0, 0, 0, 0.45f);
            GUI.DrawTexture(new Rect(0, 0, Wfull, 64 + insT), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.matrix = Matrix4x4.TRS(new Vector3(insL * k, insT * k, 0), Quaternion.identity, new Vector3(k, k, 1));
            float W = Wfull - insL - insR;   // everything below is laid out in the safe width
            string title = lakeId == "skiview" ? SkiViewBranding.Title + "  " + SkiViewBranding.GreyboxTag : lakeName.ToUpperInvariant();   // pass 17: just the lake name away from home
            string left = $"{title}    {SkierSim.ROPE_LABEL[sim.ropeIndex]} · {MphTag}    Pass {passes + (mode == Mode.Pass ? 1 : 0)}";
            if (jumpMode || mode == Mode.Jump) left = $"{title}    JUMP · {RampRatio:0.000} · {jumpBoatKmh:0} km/h · 23 m    Jumps {passes}";
            GUI.Label(new Rect(16, 6, W * 0.6f, 28), left, small);
            string sc = mode == Mode.Jump ? $"Jump run · {jphase}" + (JumpDistance > 0f ? $"   {JumpDistance:0.0} m" : "") + JumpPrompt() : mode == Mode.Pass ? $"Buoys {sim.passBuoys:0.#}   {sim.message}" : (mode == Mode.Fallen ? sim.message : mode == Mode.DeepStart ? "Deep-water start" : mode == Mode.Sink ? "Settling in · tap to skip the turn" : "Island turn  ·  " + (sim.ropeM > ropeTarget + 0.01f ? "shortening rope" : $"Next: {SkierSim.ROPE_LABEL[sim.ropeIndex]} · {MphTag}"));
            GUI.Label(new Rect(16, 32, W * 0.7f, 28), sc, small);
            if (mode == Mode.Turn && jumpRamp != null && !jumpOnly && GUI.Button(new Rect(W - 570, 10, 130, 44), jumpMode ? "JUMP: ON" : "JUMP: OFF", btn)) ToggleJumpMode();
            if (mode == Mode.Turn && lakeScenes != null && lakeScenes.Length > 1 && GUI.Button(new Rect(W - 770, 10, 190, 44), "LAKE: " + lakeName.ToUpperInvariant(), btn)) NextLake();
            if (GUI.Button(new Rect(W - 290, 10, 130, 44), autopilot ? "AUTO: ON" : "AUTO: OFF", btn)) autopilot = !autopilot;
            if (svui != null) { if (GUI.Button(new Rect(W - 430, 10, 130, 44), "SETTINGS", btn)) svui.OpenSettings(); }   // pass 18: CAM moved to the UI Toolkit button / hint
            else if (GUI.Button(new Rect(W - 430, 10, 130, 44), CamLabel, btn)) CycleCamera();
            if (mode != Mode.Pass && GUI.Button(new Rect(W - 150, 10, 136, 44), turnaround ? "Skip turn >>" : (skipTurn ? ">> x3" : "Fast >>"), btn)) { if (turnaround) SkipToSetup(); else skipTurn = !skipTurn; }
            if (bannerT > 0) GUI.Label(new Rect(0, 90, W, 44), banner, big);
            GUI.Label(new Rect(16, 720 - 36, W - 200, 30), jumpMode ? "Jump: tap (or Space) on the far side to CUT - later = faster and steeper, too late = miss  ·  tap on the ramp to POP (last third)  ·  P autopilot"
                                                       : "Hold left / right side of the screen (or arrow keys, A / D) to cut  ·  P autopilot  ·  C camera  ·  Space skip turn", small);
        }
        void SyncPoseRope125()   // r6b7 P2
        {
            if (rig == null || rig.poses == null || sim == null) return;
            int best = 0; float d = float.PositiveInfinity;
            for (int i = 0; i < SkierSim.ROPE_M.Length; ++i) { float e = Mathf.Abs(sim.ropeM - SkierSim.ROPE_M[i]); if (e < d) { d = e; best = i; } }
            rig.poses.liveRopeIndex125 = best;
        }
        void ApplyToeRope125(Vector3 pyl)   // r6b7 B1: toe-hold rope to rear-foot loop, bar hidden
        {
            bool attached = mode == Mode.Trick && rig != null && rig.toeHandsFree125;
            if (handleRenderers != null && handleRendererOwner == handle) foreach (var hr in handleRenderers) if (hr != null) hr.enabled = !DropRopeHidden && !attached;
            if (!attached || rope == null) return;
            rope.positionCount = 2;
            rope.SetPosition(0, pyl);
            rope.SetPosition(1, rig.ToeLoopAnchorWorld125);
        }

        void SimLog125(Vector3 pyl)
        {
            if (!simLogOnRead125) { simLogOnRead125 = true; simLogOn125 = SkiViewArgs.On("simlog"); }
            if (!simLogOn125 || rig == null || sim == null) return;
            if (simLog125 == null)
            {
                simLog125 = new System.IO.StreamWriter("skiview-simlog.csv", false);
                simLog125.WriteLine("frame,t,rope,mph,autopilot,pylonX,pylonY,pylonZ,visLean,poseLean,rollLimit,waterLift,simLean,theta,latVel,rwSlack,handLX,handLY,handLZ,handRX,handRY,handRZ,visEdge,bodyLean,torsoWorld,hipDeg,kneeDeg,kneeRDeg,hipWant,kneeWant");   // POSE-206: + edge/body/hip/knee
            }
            float mph = path != null ? path.Speed(boatS) * 2.2369363f : 0f;
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            simLog125.WriteLine(string.Format(ic,
                "{0},{1:0.000},{2},{3:0.00},{4},{5:0.000},{6:0.000},{7:0.000},{8:0.00},{9:0.00},{10:0.00},{11:0.000},{12:0.000},{13:0.000},{14:0.000},{15:0.000},{16:0.000},{17:0.000},{18:0.000},{19:0.000},{20:0.000},{21:0.000},{22:0.00},{23:0.00},{24:0.00},{25:0.0},{26:0.0},{27:0.0},{28:0.0},{29:0.0}",
                simLogN125++, simTime, sim.ropeIndex, mph, autopilot ? 1 : 0,
                pyl.x, pyl.y, pyl.z, leanRightDeg, poseLean125, rollLimit, waterLift125, sim.lean, sim.theta, sim.LateralVel, sim.rwSlack,
                rig.HandL.x, rig.HandL.y, rig.HandL.z, rig.HandR.x, rig.HandR.y, rig.HandR.z,
                VisEdgeDeg206, rig.LeanTotalDeg, rig.TorsoWorldDeg, rig.HipDeg, rig.KneeDeg, rig.KneeRDeg, rig.HipWant, rig.KneeWant));
            if ((simLogN125 & 15) == 0) simLog125.Flush();
        }
    }
}
