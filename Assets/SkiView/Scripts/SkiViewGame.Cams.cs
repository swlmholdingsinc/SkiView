using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Pass 17 / 210: player cameras, cycled with the CAM button or C and remembered between sessions (PlayerPrefs "skiview.cam"):
    /// close chase (the default: shoulder height, ~5 m back) and high chase (behind and above). First person is removed.
    /// A saved high-chase pref is kept; first person or any other saved value falls back to close chase. Switching blends
    /// over 0.7 s. No camera goes below 0.3 m over the water or inside the skier.
    /// </summary>
    public partial class SkiViewGame
    {
        const string CAM_PREF = "skiview.cam", CAM_DEFAULT_PREF = "skiview.camdefault", CAM_MOTION_PREF = "skiview.cammotion";
        /// <summary>Pass 18: Settings - camera motion Reduced (no first-person roll, slower follow, no boat-cam buzz, longer blends).</summary>
        public static bool ReducedMotion;
        /// <summary>Pass 18: Settings - camera at session start (-1 = the last one used).</summary>
        public static int DefaultCamera = -1;
        public static void LoadCameraSettings() { DefaultCamera = (int)ClampPlayerCam(PlayerPrefs.GetInt(CAM_DEFAULT_PREF, (int)CamMode.CloseChase)); ReducedMotion = PlayerPrefs.GetInt(CAM_MOTION_PREF, 0) == 1; }   // 210: default Close chase
        public static void SaveCameraSettings(int defaultCam, bool reduced)
        {
            var m = ClampPlayerCam(defaultCam);
            DefaultCamera = (int)m; ReducedMotion = reduced;
            PlayerPrefs.SetInt(CAM_DEFAULT_PREF, DefaultCamera); PlayerPrefs.SetInt(CAM_MOTION_PREF, reduced ? 1 : 0); PlayerPrefs.Save();
        }
        [Header("First-person rig (pass 18)")] public Transform fpRig, fpHandle, fpApex;
        [Header("First-person arms (pass 19)")] public Transform fpForearmL, fpForearmR, fpUpperL, fpUpperR, fpGloveL, fpGloveR;
        public float fpForearmLen = 0.265f, fpUpperLen = 0.30f, fpShoulderW = 0.19f, fpShoulderDrop = 0.25f, fpShoulderFwd = 0.05f;
        public Vector3 fpWristLocal = new Vector3(0f, -0.012f, -0.088f);
        float fpLeanX, fpLeanXVel, fpEdgePitch, fpEdgePitchVel, fpYawFix, fpYawFixVel;
        public Vector3 fpHandleLocal = new Vector3(0f, -0.30f, 0.56f);
        ParticleSystemRenderer plowR; float plowMax = 0.5f;
        float fpPitchCur = 24f, fpPitchVel, fpLookDown, fpLookDownVel; Vector3 skiTipLocal; bool skiTipSet;
        /// <summary>Front tip of the slalom ski in the ski's local frame (from its mesh bounds, cached).</summary>
        Vector3 SkiTipLocal()
        {
            if (skiTipSet || ski == null) return skiTipLocal;
            skiTipSet = true; float best = float.MinValue;
            foreach (var mf in ski.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.gameObject.layer != 0) continue;
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var l = ski.InverseTransformPoint(mf.transform.TransformPoint(c));
                    if (l.z > best) { best = l.z; skiTipLocal = new Vector3(0f, l.y, l.z); }
                }
            }
            return skiTipLocal;
        }
        Vector3 ropePyl, ropeApex; float fpTilt, fpTiltVel, fpReach, fpReachVel; bool fpShown;
        /// <summary>210 (Scott, Nov 12 evening: only high chase and close chase; close chase is the default).
        /// First person, athlete close-up and the boat cam stay in code for captures (?cam=face / ?cam=boat)
        /// but are not reachable from CAM / C / RB, Settings or the pause stepper. jumptrick-211 0.10 s cap is unchanged.</summary>
        public static readonly CamMode[] CamCycle = { CamMode.CloseChase, CamMode.SkierChase };
        public static bool PlayerCam(CamMode m) => System.Array.IndexOf(CamCycle, m) >= 0;
        public static CamMode ClampPlayerCam(CamMode m) => PlayerCam(m) ? m : CamMode.CloseChase;
        public static CamMode ClampPlayerCam(int c) => System.Enum.IsDefined(typeof(CamMode), c) ? ClampPlayerCam((CamMode)c) : CamMode.CloseChase;
        CamMode camModeLast = (CamMode)(-1); bool jcLast; public bool JumpCamOn => jcLast;   // pass 19: audio hook (boat_passby_fast)
        float camBlend = 1f; Vector3 camFromPos; Quaternion camFromRot; float camFromFov = 52f, camFromNear = 0.2f;
        const float CC_TURN_SMOOTH = 0.07f; Vector3 ccLook, ccLookVel;   // P1a close-chase turn smoothing
        Vector3 fpDir, fpDirVel, ccFwd, ccFwdVel, ccVel; float fpRoll, fpRollVel, fpEyeY, fpEyeYVel;
        Transform headBone; bool headLooked;
        [Header("Cameras (pass 17)")] public float camBlendTime = 0.7f, fpRollScale = 0.3f, fpRollMax = 9f, fpRollSmooth = 0.5f, fpFov = 80f, fpPitch = 24f, fpPitchMax = 40f, fpSkiYawShare = 0.35f, fpEyeBack = 0.14f, fpLookDownDeg = 26f,
                                       ccBack = 5.2f, ccHeight = 2.15f, ccFov = 60f, ccTurnSmooth = 0.07f, dynFovMax = 5.5f;
        float dynFovCur, dynFovVel;
        /// <summary>Wave 1: subtle dynamic speed/load FOV breathing (+3..6 deg, strictly 0 under ReducedMotion or Fallen/Sink).</summary>
        float DynamicFovBonus(float dt, bool hard, float maxDeg)
        {
            if (!SkiFeatureFlags.W1CamFeel) { dynFovCur = 0f; dynFovVel = 0f; return 0f; }   // fold-in SKIVIEW_W1CAM=0: no FOV breathing
            float target = 0f;
            if (!ReducedMotion && mode != Mode.Fallen && mode != Mode.Sink)
            {
                float smph = SkierSpeed * 2.237f;
                float speed01 = Mathf.InverseLerp(24f, 46f, smph);
                float load01 = (mode == Mode.Pass || mode == Mode.Jump) ? Mathf.Clamp01(Mathf.Abs(LeanDeg) / 52f) : 0f;
                if (mode == Mode.Jump && jphase == JPhase.Approach) load01 = Mathf.Max(load01, 0.55f);
                target = Mathf.Clamp(3.0f * speed01 + 2.6f * load01, 0f, Mathf.Min(maxDeg, dynFovMax));
            }
            if (hard) { dynFovCur = target; dynFovVel = 0f; return dynFovCur; }
            float smooth = target > dynFovCur ? 0.22f : 0.45f;
            dynFovCur = Mathf.SmoothDamp(dynFovCur, target, ref dynFovVel, smooth, Mathf.Infinity, dt);
            return dynFovCur;
        }

        public string CamLabel => camMode == CamMode.Broadcast ? "CAM: BOAT" : camMode == CamMode.FirstPerson ? "CAM: 1ST" : camMode == CamMode.CloseChase ? "CAM: CLOSE" : camMode == CamMode.FaceCloseUp ? "CAM: ATHLETE CLOSE-UP" : "CAM: HIGH";

        void LoadCameraPref()
        {
            if (!Application.isPlaying) return;   // editor captures keep the scene's camera
            LoadCameraSettings();
            int c = DefaultCamera >= 0 ? DefaultCamera : PlayerPrefs.GetInt(CAM_PREF, (int)CamMode.CloseChase);
            camMode = ClampPlayerCam(c);   // 210: kept if high or close; first person / invalid / boat / close-up -> close chase
            camModeLast = camMode;   // no blend on load
        }

        public void CycleCamera()
        {
            int i = System.Array.IndexOf(CamCycle, camMode);   // -1 (capture-only view) -> the first player view
            SetCamera(CamCycle[(i + 1) % CamCycle.Length]);
            SkiAudio.Instance?.UiClick();
            var ui = SkiView.UI.SkiViewUI.Instance;
            if (ui != null) ui.ShowCamToast(camMode); else { banner = CamLabel.Replace("CAM: ", "CAMERA: "); bannerT = 1.2f; }
        }

        public void SetCamera(CamMode m)
        {
            camMode = m; napeCamSide = 0;
            // pass 18 (kit §8): the CAM button changes the view for the current run only; runs start in Settings > Default camera
        }

        void BeginCamBlend()
        {
            if (cam == null || !Application.isPlaying) { camBlend = 1f; return; }
            camFromPos = cam.transform.position; camFromRot = cam.transform.rotation; camFromFov = cam.fieldOfView; camFromNear = cam.nearClipPlane;
            camBlend = 0f;
        }

        void ApplyCamBlend(bool snap)
        {
            if (snap || !Application.isPlaying) { camBlend = 1f; return; }
            if (camBlend >= 1f) return;
            camBlend = Mathf.Min(1f, camBlend + Time.deltaTime / Mathf.Max(0.05f, camBlendTime * (ReducedMotion ? 1.5f : 1f)));
            float t = camBlend * camBlend * (3f - 2f * camBlend);
            Vector3 p = Vector3.Lerp(camFromPos, cam.transform.position, t);
            p.y = Mathf.Max(p.y, WaterY(p) + 0.3f);
            cam.transform.SetPositionAndRotation(p, Quaternion.Slerp(camFromRot, cam.transform.rotation, t));
            cam.fieldOfView = Mathf.Lerp(camFromFov, cam.fieldOfView, t);
            cam.nearClipPlane = Mathf.Min(camFromNear, cam.nearClipPlane);   // never clip the near subject mid-blend
        }

        static float WaterY(Vector3 p) => 0f;

        Transform HeadBone()
        {
            if (!headLooked || headBone == null)
            {
                headLooked = true;
                var anim = rig != null ? rig.GetComponentInChildren<Animator>() : null;
                headBone = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            }
            return headBone;
        }

        /// <summary>First person: from just in front of the skier's eyes, looking up the rope at the handle, hands and boat with the
        /// ski tip at the bottom of the frame. Yaw follows the rope with a short lag; roll follows the lean at 30%, max 9 deg, slowly.</summary>
        void UpdateFirstPersonCamera(bool snap)
        {
            var hb = HeadBone();
            Vector3 tow = boatTow != null ? boatTow.position : boatPos + Vector3.up * SkierSim.PYLON_Y;
            Vector3 eye = hb != null ? hb.position + Vector3.up * 0.08f : skierPos + Vector3.up * 1.6f;
            bool fallen = mode == Mode.Fallen;
            Vector3 toBoat = tow - eye; toBoat.y = 0f;
            Vector3 dir = toBoat.sqrMagnitude > 1f ? toBoat.normalized : Flat(boatFwd);
            // pass 18: look a quarter of the way toward where the ski points (the tip comes into view in the cuts; boat stays in frame)
            if (ski != null && !fallen) { Vector3 sf = ski.forward; sf.y = 0f; if (sf.sqrMagnitude > 1e-3f) { sf.Normalize(); if (Vector3.Dot(sf, dir) > -0.2f) dir = Vector3.Slerp(dir, sf, fpSkiYawShare).normalized; } }
            bool hard = snap || !Application.isPlaying || fpDir == Vector3.zero;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            // pass 19: hard cuts - if the ski tip would sit within 9 deg of the frame's side edge, turn toward it by the excess
            if (ski != null && !fallen)
            {
                Vector3 tipW = ski.TransformPoint(SkiTipLocal()) - eye; tipW.y = 0f;
                float hHalf = Mathf.Atan(Mathf.Tan(fpFov * 0.5f * Mathf.Deg2Rad) * Mathf.Max(1f, cam.aspect)) * Mathf.Rad2Deg;
                float ang = tipW.sqrMagnitude > 0.01f ? Vector3.SignedAngle(dir, tipW, Vector3.up) : 0f;
                float lim = hHalf - 9f, want = Mathf.Abs(ang) > lim ? (Mathf.Abs(ang) - lim) * Mathf.Sign(ang) : 0f;
                want = Mathf.Clamp(want, ReducedMotion ? -10f : -18f, ReducedMotion ? 10f : 18f);
                fpYawFix = hard ? want : Mathf.SmoothDamp(fpYawFix, want, ref fpYawFixVel, ReducedMotion ? 0.35f : 0.15f, Mathf.Infinity, dt);
                dir = Quaternion.AngleAxis(fpYawFix, Vector3.up) * dir;
            }
            if (hard) { fpDir = dir; fpDirVel = Vector3.zero; fpRoll = 0f; fpRollVel = 0f; fpEyeY = eye.y; fpEyeYVel = 0f; }
            else
            {
                fpDir = Vector3.SmoothDamp(fpDir, dir, ref fpDirVel, ReducedMotion ? 0.3f : JtCam211(0.12f), Mathf.Infinity, dt);   // jumptrick-211
                fpEyeY = Mathf.SmoothDamp(fpEyeY, eye.y, ref fpEyeYVel, ReducedMotion ? 0.2f : 0.08f, Mathf.Infinity, dt);   // damp head bob
            }
            Vector3 d = fpDir; d.y = 0f; d = d.sqrMagnitude > 1e-4f ? d.normalized : dir;
            eye.y = fpEyeY;
            eye -= d * fpEyeBack;                               // helmet-cam: a little behind the eyes (the body layer is hidden from this camera)
            eye.y = Mathf.Max(eye.y, WaterY(eye) + (fallen ? 0.35f : 0.6f));
            float rollWant = fallen || ReducedMotion ? 0f : Mathf.Clamp(-LeanDeg * fpRollScale, -fpRollMax, fpRollMax);
            fpRoll = hard ? rollWant : Mathf.SmoothDamp(fpRoll, rollWant, ref fpRollVel, fpRollSmooth, 30f, dt);
            // pitch: at least fpPitch; tilt further (up to fpPitchMax) to bring the ski tip into the bottom of the frame, never
            // so far that the boat leaves the top. Smoothed (slower with Reduced motion).
            float pitchWant = fpPitch;
            if (!fallen && ski != null)
            {
                Vector3 tip = ski.TransformPoint(SkiTipLocal()); Vector3 v = tip - eye; float hz = new Vector2(v.x, v.z).magnitude;
                float tipDown = Mathf.Atan2(-v.y, Mathf.Max(0.05f, hz)) * Mathf.Rad2Deg;
                Vector3 vb = tow - eye; float boatDown = Mathf.Atan2(-vb.y, Mathf.Max(1f, new Vector2(vb.x, vb.z).magnitude)) * Mathf.Rad2Deg;
                float half = fpFov * 0.5f;
                // pass 19: the tip wins over the boat (the boat may ride up to the top edge), plus a small edge-driven pitch toward the
                // ski in hard cuts (Reduced motion: half of it, slower)
                float edge = Mathf.Clamp01((Mathf.Abs(LeanDeg) - 15f) / 30f) * (ReducedMotion ? 3f : 6f);
                fpEdgePitch = hard ? edge : Mathf.SmoothDamp(fpEdgePitch, edge, ref fpEdgePitchVel, ReducedMotion ? 0.6f : 0.25f, Mathf.Infinity, dt);
                float maxP = ReducedMotion ? fpPitchMax - 4f : fpPitchMax + 4f;
                pitchWant = Mathf.Clamp(Mathf.Max(tipDown - half + 8f, fpPitch + fpEdgePitch), fpPitch, Mathf.Min(maxP, Mathf.Max(fpPitch + fpEdgePitch, boatDown + half - 1f)));
            }
            if (hard || fallen) { fpPitchCur = fallen ? 4f : pitchWant; fpPitchVel = 0f; }
            else fpPitchCur = Mathf.SmoothDamp(fpPitchCur, pitchWant, ref fpPitchVel, ReducedMotion ? 0.8f : 0.4f, Mathf.Infinity, dt);
            // look down (S / down arrow held): eases the view down to the ski, and back up on release
            float ldWant = Application.isPlaying && (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) ? fpLookDownDeg : 0f;
            fpLookDown = hard ? ldWant : Mathf.SmoothDamp(fpLookDown, ldWant, ref fpLookDownVel, ReducedMotion ? 0.35f : 0.18f, Mathf.Infinity, dt);
            float pitch = fpPitchCur + fpLookDown;
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(d, Vector3.up) * Quaternion.Euler(pitch, 0f, fpRoll);
            cam.fieldOfView = fpFov + DynamicFovBonus(dt, hard, 4.5f); cam.nearClipPlane = 0.06f;
        }

        /// <summary>Close chase: shoulder height, ~5 m back, 62 deg, looking past the skier. 210 steering-feel patch
        /// (Scott, Nov 12: close-chase direction must feel like high chase). Place and aim on the boat/course axis like
        /// high chase, not the lagged rope line. The old 0.25 s (0.45 s out of the course) rope-yaw SmoothDamp hid the
        /// edge change and yawed the view ~40 deg inward at the balls, so screen left/right and the next buoy no longer
        /// matched high chase. Distance, height and FOV stay close; high chase is unchanged.</summary>
        // 210 (Scott 12:35 AM CT, 13 Nov): post-pass / turnaround camera stays at eye level (1.6-2.5 m
        // over the water), frames skier and boat, and never swings through trees or terrain. In-pass
        // placement is unchanged. Used by close chase and high chase.
        const float PostCamYMin = 1.6f, PostCamYMax = 2.5f, PostCamY = 2.1f;
        bool IsPostPassCam => !jumpMode && !trickMode && mode != Mode.Pass;

        void ClampPostPassCam(ref Vector3 want, Vector3 look)
        {
            float wy = WaterY(want);
            want.y = Mathf.Clamp(want.y, wy + PostCamYMin, wy + PostCamYMax);
            Vector3 mid = look; mid.y = 0f;
            Vector3 p = want;
            for (int i = 0; i < 18 && GroundY(p) > -0.3f; i++)
            {
                p = Vector3.Lerp(p, mid, 0.22f);
                p.y = wy + PostCamY;   // stay at eye level while sliding off terrain / trees
            }
            if (GroundY(p) > -0.3f)
            {
                Vector3 toOpen = new Vector3(-mid.x, 0f, -mid.z);
                if (toOpen.sqrMagnitude > 1f)
                {
                    Vector3 q = mid + toOpen.normalized * 16f;
                    q.y = wy + PostCamY;
                    if (GroundY(q) <= -0.3f) p = q;
                }
            }
            want = p;
            want.y = Mathf.Clamp(want.y, wy + PostCamYMin, wy + PostCamYMax);
            Vector3 origin = look;
            origin.y = Mathf.Max(origin.y, wy + 1.2f);
            Vector3 delta = want - origin;
            float dist = delta.magnitude;
            if (dist > 0.5f && RaycastClosest(origin, delta / dist, out RaycastHit hit, dist - 0.15f, ~((1 << PlanarReflection.SKIER_BODY_LAYER) | (1 << PlanarReflection.FP_LAYER) | (1 << PlanarReflection.NO_REFLECT_LAYER))))
            {
                want = hit.point - (delta / dist) * 0.6f;
                want.y = Mathf.Clamp(want.y, wy + PostCamYMin, wy + PostCamYMax);
                if ((want - origin).sqrMagnitude < 9f)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, delta); side.y = 0f;
                    if (side.sqrMagnitude > 1e-4f)
                    {
                        side.Normalize();
                        Vector3 a = origin + side * 12f; a.y = wy + PostCamY;
                        Vector3 b = origin - side * 12f; b.y = wy + PostCamY;
                        want = GroundY(a) <= GroundY(b) ? a : b;
                        want.y = Mathf.Clamp(want.y, wy + PostCamYMin, wy + PostCamYMax);
                    }
                }
            }
        }

        int napeCamSide;   // dev5 (Dev/Editor only; set from -cam nape|naper|napel): +1 rear-right 3/4, -1 rear-left 3/4, 0 off. Cleared by SetCamera.
        // Close rear 3/4 nape camera (r3.4/dev6, Holly: nape card edges + neck transition): ~1.2 m from the head, head-and-shoulders framing; bypasses the 3.5 m keep-out below, Dev/Editor only (napeCamSide is only set in Dev/Editor).
        const float NAPE_BACK = 0.95f, NAPE_SIDE = 0.55f, NAPE_H = 1.78f, NAPE_LOOK_H = 1.62f, NAPE_FOV = 34f;
        void UpdateCloseChaseCamera(bool snap)
        {
            Vector3 f = Flat(boatFwd);
            bool hard = snap || !Application.isPlaying || ccFwd == Vector3.zero;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            // P1a (Scott OK 2:46 AM CT): a tiny ~0.07 s yaw smoothing (207 used 0.25 s) so the 60 Hz heading steps don't become
            // camera rotation jumps at 5 m; short enough that the edge change stays readable
            // Wave 1 (Sol) on top: Pass uses the tunable ccTurnSmooth (0.06-0.08) and ReducedMotion slows the turn; other modes keep the store P1a 0.07 s.
            float turnTau = !SkiFeatureFlags.W1CamFeel ? CC_TURN_SMOOTH   // fold-in SKIVIEW_W1CAM=0: store P1a 0.07 s (the shipped 211 behaviour)
                          : mode == Mode.Pass ? (ReducedMotion ? 0.22f : Mathf.Clamp(ccTurnSmooth, 0.06f, 0.08f)) : (ReducedMotion ? 0.65f : CC_TURN_SMOOTH);
            if (hard) { ccFwd = f; ccFwdVel = Vector3.zero; }
            else { ccFwd = Vector3.SmoothDamp(ccFwd, f, ref ccFwdVel, turnTau, Mathf.Infinity, dt); ccFwd.y = 0f; ccFwd = ccFwd.sqrMagnitude > 1e-6f ? ccFwd.normalized : f; }
            Vector3 cf = ccFwd;
            bool fallen = mode == Mode.Fallen;
            Vector3 want, look;
            if (IsPostPassCam)
            {
                // post-pass: stay low (eye level), frame skier + boat, clamp off trees / terrain
                Vector3 mid = Vector3.Lerp(skierPos, boatPos, 0.4f);
                float span = Vector3.Distance(new Vector3(skierPos.x, 0f, skierPos.z), new Vector3(boatPos.x, 0f, boatPos.z));
                // 210: keep the post-pass swing short and low so the camera stays over
                // the water (eye level / a little higher) and does not arc through the
                // trees on tight lakes like Heron Marsh.
                float backM = Mathf.Clamp(Mathf.Max(ccBack + 2f, span * 0.4f), 7f, 14f);
                want = mid - cf * backM;
                want.y = WaterY(want) + Mathf.Clamp(ccHeight + 0.25f, PostCamYMin, PostCamYMax);
                look = mid + Vector3.up * 1.15f;
                ClampPostPassCam(ref want, look);
            }
            else
            {
                float back = fallen ? ccBack + 2f : ccBack, hgt = fallen ? 2.2f : ccHeight;
                want = skierPos - cf * back + Vector3.up * hgt;
                if (!fallen) want += Vector3.Cross(Vector3.up, cf) * M2Lat * 0.15f;
                want.y = Mathf.Max(want.y, WaterY(want) + 0.6f);
                look = skierPos + Vector3.up * (fallen ? 0.4f : 1.15f) + cf * (fallen ? 1f : 7f);
                if (napeCamSide != 0 && !fallen)
                {
                    want = skierPos - cf * NAPE_BACK + Vector3.Cross(Vector3.up, cf) * (NAPE_SIDE * napeCamSide) + Vector3.up * NAPE_H;
                    want.y = Mathf.Max(want.y, WaterY(want) + 0.6f);
                    look = skierPos + Vector3.up * NAPE_LOOK_H + cf * 0.3f;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    Diag11Nape(cf, ref want, ref look);   // dev11: anchor on mixamorig:Head every frame (head + ponytail centred through buoy turns)
#endif
                }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                else if (!fallen) Diag11Shorts(cf, ref want, ref look);   // dev11: -cam shorts|shortsr (fullbody|fullbodyr), no-op otherwise
#endif
            }
            // P1a: aim point smoothed ~0.07 s (the lateral shift above stays on the 0.14 s position damp only)
            if (hard || ccLook == Vector3.zero) { ccLook = look; ccLookVel = Vector3.zero; }
            else ccLook = Vector3.SmoothDamp(ccLook, look, ref ccLookVel, CC_TURN_SMOOTH, Mathf.Infinity, dt);
            look = ccLook;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (diag11Pin && !fallen && !IsPostPassCam) { look = diag11Look; hard = true; }   // dev11 diag cams: no aim / follow lag, the subject stays centred
#endif
            Vector3 cur = hard ? want : Vector3.SmoothDamp(cam.transform.position, want, ref ccVel, JtCam211(!SkiFeatureFlags.W1CamFeel ? 0.14f : ReducedMotion ? 0.18f : 0.08f), Mathf.Infinity, dt);   // jumptrick-211; Wave 1 follow 0.08 s (store 0.14 s)
            // keep out of the skier: at least 3.5 m from the body centre
            Vector3 body = skierPos + Vector3.up * 1.0f, off = cur - body;
            if (off.magnitude < 3.5f && !((napeCamSide != 0 || Diag11CloseCam) && !fallen)) cur = body + (off.sqrMagnitude > 1e-4f ? off.normalized : -cf) * 3.5f;
            cur.y = Mathf.Max(cur.y, WaterY(cur) + 0.6f);
            if (IsPostPassCam) ClampPostPassCam(ref cur, look);
            cam.transform.position = cur;
            cam.transform.rotation = Quaternion.LookRotation(look - cur, Vector3.up);
            cam.fieldOfView = napeCamSide != 0 && !fallen && !IsPostPassCam ? NAPE_FOV : ccFov + DynamicFovBonus(dt, hard, 5.5f); cam.nearClipPlane = 0.15f;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (!fallen && !IsPostPassCam && shortsCamSide11 != 0) cam.fieldOfView = SHORTS_FOV11;
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.View.Diag");
            Diag11CamPost(napeCamSide != 0 ? "nape" : shortsCamSide11 != 0 ? "shorts" : "close");
            SkiViewGcTrace.End("SkiView.Cam.Mode.View.Diag");
#endif
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // dev11 (Justin PASS captures, Dev/Editor only; Release compiles none of this and Diag11CloseCam is a const false):
        //  -nearclip <m> | SKIVIEW_NEARCLIP=<m>: override cam.nearClipPlane on the face / close / nape / shorts cams (Nora armslice near-clip proof)
        //  and log near + camera-to-mixamorig:LeftArm distance and view depth of LeftArm / LeftForeArm / LeftHand every 30 frames.
        //  -cam shorts|fullbody (front 3/4) / shortsr|fullbodyr (rear 3/4): 2.2 m from mixamorig:Hips, aimed at pelvis / thighs.
        //  -cam nape|napel: position and aim anchored on mixamorig:Head every frame, no smoothing lag.
        const float SHORTS_DIST11 = 2.2f, SHORTS_H11 = 0.10f, SHORTS_FOV11 = 42f;
        int diag11Read, diag11LogN, shortsCamSide11; float diag11Near = -1f; bool diag11Pin; Vector3 diag11Look;
        Transform diag11Head, diag11Hips, diag11LArm, diag11LFore, diag11LHand; Animator diag11Anim;
        bool Diag11CloseCam => shortsCamSide11 != 0;
        void Diag11Read()
        {
            if (diag11Read != 0) return; diag11Read = 1;
            string n = SkiViewArgs.Get("nearclip"); if (string.IsNullOrEmpty(n)) n = System.Environment.GetEnvironmentVariable("SKIVIEW_NEARCLIP");
            if (!string.IsNullOrEmpty(n) && float.TryParse(n, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) && v >= 0.005f && v <= 1f) diag11Near = v;
            string c = SkiViewArgs.Get("cam"); c = c == null ? "" : c.Trim().ToLowerInvariant();
            shortsCamSide11 = c == "shorts" || c == "fullbody" ? 1 : c == "shortsr" || c == "fullbodyr" ? -1 : 0;
            if (DiagLog) Debug.Log("[SkiView] diagcam11 cam=" + (c.Length > 0 ? c : "-") + " nearclip_override=" + (diag11Near > 0f ? diag11Near.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : "off") + " shorts=" + shortsCamSide11);
        }
        readonly System.Collections.Generic.List<Transform> diag11BoneBuf = new System.Collections.Generic.List<Transform>(64);
        Transform Diag11Bone(ref Transform t, string name)
        {
            var a = rig != null ? rig.animator : null;
            if (a != diag11Anim) { diag11Anim = a; diag11Head = diag11Hips = diag11LArm = diag11LFore = diag11LHand = null; }   // athlete swap respawns the rig
            if (t == null && a != null)
            {
                diag11BoneBuf.Clear();
                a.GetComponentsInChildren(true, diag11BoneBuf);
                for (int i = 0; i < diag11BoneBuf.Count; i++) if (diag11BoneBuf[i] != null && diag11BoneBuf[i].name == name) { t = diag11BoneBuf[i]; break; }
            }
            return t;
        }
        void Diag11Nape(Vector3 cf, ref Vector3 want, ref Vector3 look)
        {
            Diag11Read(); diag11Pin = false;
            var h = Diag11Bone(ref diag11Head, "mixamorig:Head"); if (h == null) return;
            Vector3 hp = h.position;
            want = hp - cf * NAPE_BACK + Vector3.Cross(Vector3.up, cf) * (NAPE_SIDE * napeCamSide) + Vector3.up * (NAPE_H - NAPE_LOOK_H);
            want.y = Mathf.Max(want.y, WaterY(want) + 0.6f);
            look = hp - Vector3.up * 0.04f; diag11Look = look; diag11Pin = true;
        }
        void Diag11Shorts(Vector3 cf, ref Vector3 want, ref Vector3 look)
        {
            Diag11Read(); diag11Pin = false; if (shortsCamSide11 == 0) return;
            var hips = Diag11Bone(ref diag11Hips, "mixamorig:Hips");
            Vector3 hp = hips != null ? hips.position : skierPos + Vector3.up * 0.95f;
            Vector3 right = Vector3.Cross(Vector3.up, cf);
            Vector3 dir = (cf * shortsCamSide11 + right).normalized;   // +1 front-right 3/4, -1 rear-right 3/4
            want = hp + dir * SHORTS_DIST11 + Vector3.up * SHORTS_H11;
            want.y = Mathf.Max(want.y, WaterY(want) + 0.35f);
            look = hp - Vector3.up * 0.12f; diag11Look = look; diag11Pin = true;   // pelvis / upper thighs
        }
        static string Diag11Dist(Transform t, Vector3 cp, System.Globalization.CultureInfo ci) => t == null ? "na" : Vector3.Distance(cp, t.position).ToString("0.000", ci);
        static string Diag11Depth(Transform t, Vector3 cp, Vector3 cfw, System.Globalization.CultureInfo ci) => t == null ? "na" : Vector3.Dot(t.position - cp, cfw).ToString("0.000", ci);
        void Diag11CamPost(string shot)
        {
            Diag11Read();
            if (shot == "close") diag11Pin = false;
            if (diag11Near > 0f) cam.nearClipPlane = diag11Near;
            if (DiagLog && (diag11LogN == 299 || diag11LogN == 1199))   // dev11 lowaa probe: which camera does Camera.main return after LAKE READY, and does it carry URP data?
            {
                var m = Camera.main; int tagged = 0;
                int camN = Camera.allCamerasCount;
                for (int i = 0; i < camN; i++) { var c = Camera.allCameras[i]; if (c != null && c.CompareTag("MainCamera")) tagged++; }
                Debug.Log("[SkiView] diagcam11 lowaaprobe f=" + Time.frameCount + " Camera.main=" + (m != null ? m.name + " id=" + m.GetInstanceID() + " urp=" + (m.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() != null) + " depth=" + m.depth : "null")
                    + " gameCam=" + cam.name + " id=" + cam.GetInstanceID() + " urp=" + (cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() != null)
                    + " aa=" + (cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() is var u && u != null ? u.antialiasing + "/" + u.antialiasingQuality : "na") + " taggedEnabled=" + tagged + " allCameras=" + camN);
            }
            if (++diag11LogN % 30 != 0) return;
            if (!DiagLog) return;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Vector3 cp = cam.transform.position, cfw = cam.transform.forward;
            var la = Diag11Bone(ref diag11LArm, "mixamorig:LeftArm"); var lf = Diag11Bone(ref diag11LFore, "mixamorig:LeftForeArm"); var lh = Diag11Bone(ref diag11LHand, "mixamorig:LeftHand");
            Debug.Log("[SkiView] diagcam11 shot=" + shot + " f=" + Time.frameCount + " near=" + cam.nearClipPlane.ToString("0.000", ci) + " fov=" + cam.fieldOfView.ToString("0.0", ci)
                + " camToLeftArm_m=" + Diag11Dist(la, cp, ci) + " depth_LeftArm=" + Diag11Depth(la, cp, cfw, ci) + " depth_LeftForeArm=" + Diag11Depth(lf, cp, cfw, ci) + " depth_LeftHand=" + Diag11Depth(lh, cp, cfw, ci) + " override=" + (diag11Near > 0f ? "on" : "off"));
        }
#else
        const bool Diag11CloseCam = false;
#endif
        bool fpBareArms207;
        /// <summary>207 (Scott, since Oct 29: board shorts, a vest and gloves only, bare wet skin, no shirt look under the vest).
        /// The baked first-person rig still carried a dark rash-guard sleeve and rolled hem on each upper arm. Re-skin the sleeve
        /// with the rig's own wet-skin material and hide the hem, so the 1ST camera shows bare arms like every other camera.</summary>
        void FpBareArms207()
        {
            fpBareArms207 = true;
            foreach (var ua in new[] { fpUpperL, fpUpperR })
            {
                if (ua == null) continue;
                Material skin = null;
                var sk = ua.Find("Skin"); if (sk != null) { var r = sk.GetComponent<Renderer>(); if (r != null) skin = r.sharedMaterial; }
                if (skin == null && fpForearmL != null) { var fs = fpForearmL.Find("Skin"); if (fs != null && fs.GetComponent<Renderer>() != null) skin = fs.GetComponent<Renderer>().sharedMaterial; }
                var hem = ua.Find("Hem"); if (hem != null) { var r = hem.GetComponent<Renderer>(); if (r != null) r.enabled = false; }
                var sl = ua.Find("Sleeve"); if (sl != null) { var r = sl.GetComponent<Renderer>(); if (r != null && skin != null) r.sharedMaterial = skin; else if (r != null) r.enabled = false; }
            }
            // the lake builder's merge pass bakes the sleeves into Merged_FP_Sleeve19 renderers: re-skin any FP material named *Sleeve*
            Material skin2 = null; int swapped = 0;
            if (fpForearmL != null) { var fs = fpForearmL.Find("Skin"); if (fs != null && fs.GetComponent<Renderer>() != null) skin2 = fs.GetComponent<Renderer>().sharedMaterial; }
            if (skin2 == null && fpRig != null) foreach (var r in fpRig.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (skin2 == null && m != null && m.name.Contains("FP_Skin")) skin2 = m;
            if (fpRig != null && skin2 != null)
                foreach (var r in fpRig.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = r.sharedMaterials; bool ch = false;
                    for (int i = 0; i < ms.Length; i++) if (ms[i] != null && ms[i].name.Contains("Sleeve")) { ms[i] = skin2; ch = true; swapped++; }
                    if (ch) r.sharedMaterials = ms;
                }
            Debug.Log("[SkiView] 207 first-person arms: bare skin (rash-guard sleeve/hem removed, " + swapped + " sleeve slots re-skinned)");
        }
        /// <summary>207: the #125 body, face, hair and gear are skinned meshes added at runtime on the default layer, so the
        /// first-person eye (which culls only SKIER_BODY_LAYER) sat inside the head and saw the inside of the face and hair.
        /// Put the rider's skinned meshes on the body layer when 1ST turns on (other cameras draw every layer, and the
        /// planar reflection keeps its own mask, so nothing else changes). The ski and handle are not skinned and stay put.</summary>
        void FpHideBody207()
        {
            if (rig == null) return;
            int n = 0;
            foreach (var r in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.gameObject.layer != PlanarReflection.SKIER_BODY_LAYER) { r.gameObject.layer = PlanarReflection.SKIER_BODY_LAYER; n++; }
            if (n > 0) Debug.Log("[SkiView] 207 first-person: " + n + " rider skinned meshes moved to the body layer");
        }
        /// <summary>Pass 18: first-person forearms, gloves and handle (camera-space rig, never reflected). The handle sits low in the
        /// frame, the bridle points up the real rope, the bar tilts with the real handle, and it reaches forward as the line slackens
        /// at the ball. The rope's near end is moved onto the rig's bridle apex, and the world handle is hidden while it shows.</summary>
        void FirstPersonRig()
        {
            if (!fpBareArms207) FpBareArms207();
            bool on = fpRig != null && camMode == CamMode.FirstPerson && !jcLast && mode != Mode.Fallen && camBlend >= 0.6f;
            if (fpRig != null && fpRig.gameObject.activeSelf != on) fpRig.gameObject.SetActive(on);
            if (handle != null)
            {
                if (handleRenderers == null || handleRendererOwner != handle) { handleRenderers = handle.GetComponentsInChildren<Renderer>(true); handleRendererOwner = handle; }
                for (int i = 0; i < handleRenderers.Length; i++) if (handleRenderers[i] != null) handleRenderers[i].enabled = !on;
            }
            if (on && !fpShown) FpHideBody207();
            fpShown = on;
            // DWS plow spray starts at the chest, right under a first-person eye: cap its on-screen size so drops near the lens
            // read as droplets, not blobs filling the frame
            if (plowSpray != null) { if (plowR == null) { plowR = plowSpray.GetComponent<ParticleSystemRenderer>(); plowMax = plowR.maxParticleSize; } plowR.maxParticleSize = camMode == CamMode.FirstPerson ? 0.018f : plowMax; }
            // the skier's body, boots, helmet and the world handle are on the body layer: hidden from the first-person eye (the
            // forearm rig stands in for the arms); the ski stays visible. The reflection camera has its own mask, so the
            // reflection still shows the skier.
            if (cam != null) cam.cullingMask = on ? ~(1 << PlanarReflection.SKIER_BODY_LAYER) : ~0;
            if (!on || fpHandle == null) return;
            float dt = Application.isPlaying ? Mathf.Max(1e-4f, Time.deltaTime) : 0f;
            Transform ct = cam.transform;
            // reach: the handle comes forward / down a little when the line goes slack at the ball, back in under load
            float reachWant = mode == Mode.Pass ? Mathf.InverseLerp(0.72f, 0.97f, Mathf.Abs(PresLateral) / SkierSim.BUOY_OFFSET) * Mathf.InverseLerp(1.2f, 0.3f, Mathf.Abs(PresOmega)) : 0f;
            fpReach = dt > 0f ? Mathf.SmoothDamp(fpReach, reachWant, ref fpReachVel, 0.18f, Mathf.Infinity, dt) : reachWant;
            // pass 19: lean-driven motion - the handle stays at the inside hip as the body tips (shifts across the frame toward the
            // rope side), and comes in a little under load; Reduced motion halves it
            float leanN = Mathf.Clamp(-LeanDeg / 45f, -1f, 1f) * (ReducedMotion ? 0.5f : 1f);
            fpLeanX = dt > 0f ? Mathf.SmoothDamp(fpLeanX, leanN, ref fpLeanXVel, 0.2f, Mathf.Infinity, dt) : leanN;
            float load = mode == Mode.Pass || mode == Mode.Turn ? Mathf.Clamp01(Mathf.Abs(LeanDeg) / 50f) : 0f;
            Vector3 lp = fpHandleLocal + new Vector3(0.055f * fpLeanX, -0.03f * fpReach - 0.02f * load, 0.07f * fpReach - 0.03f * load);
            fpHandle.localPosition = lp;
            // bridle up the rope (camera space), bar tilt from the real handle, limited
            Vector3 toP = ct.InverseTransformDirection((ropePyl - fpHandle.position).normalized);
            Vector3 bar = ct.InverseTransformDirection(handleBar.sqrMagnitude > 1e-4f ? handleBar : ct.right);
            if (bar.x < 0f) bar = -bar;
            float tiltWant = Mathf.Clamp(Mathf.Atan2(bar.y, Mathf.Max(1e-3f, bar.x)) * Mathf.Rad2Deg, -18f, 18f);
            fpTilt = dt > 0f ? Mathf.SmoothDamp(fpTilt, tiltWant, ref fpTiltVel, 0.15f, Mathf.Infinity, dt) : tiltWant;
            Vector3 fw = Vector3.Slerp(Vector3.forward, toP, 0.75f).normalized;
            fpHandle.localRotation = Quaternion.LookRotation(fw, Quaternion.AngleAxis(fpTilt, fw) * Vector3.up);
            PoseFpArms(ct);
            // rope: bend the near end onto the rig's bridle apex
            if (rope != null && fpApex != null && rope.positionCount >= 20)
            {
                Vector3 a = fpApex.position, dA = a - ropeApex; const int N = 16;
                for (int i = 0; i <= N; i++) { float t = i / (float)N; rope.SetPosition(i, rope.GetPosition(i) + dA * (t * t * t)); }
                rope.SetPosition(N + 1, a); rope.SetPosition(N + 2, a); rope.SetPosition(N + 3, a);
            }
        }
    
        /// <summary>Pass 19: two-bone IK for each arm from a fixed shoulder (camera position, yaw and roll; not the look pitch) to the
        /// glove's wrist. The elbow bends out and down; the forearm aims wrist -> elbow, the upper arm elbow -> shoulder.</summary>
        void PoseFpArms(Transform ct)
        {
            if (fpForearmL == null || fpGloveL == null) return;
            Vector3 fw = ct.forward; fw.y = 0f; fw = fw.sqrMagnitude > 1e-4f ? fw.normalized : Vector3.forward;
            Vector3 rt = Vector3.Cross(Vector3.up, fw), upv = Vector3.up;
            float roll = ct.eulerAngles.z; rt = Quaternion.AngleAxis(roll, fw) * rt; upv = Quaternion.AngleAxis(roll, fw) * upv;
            for (int k = -1; k <= 1; k += 2)
            {
                var g = k < 0 ? fpGloveL : fpGloveR; var fa = k < 0 ? fpForearmL : fpForearmR; var ua = k < 0 ? fpUpperL : fpUpperR;
                if (g == null || fa == null || ua == null) continue;
                Vector3 W = g.TransformPoint(fpWristLocal);
                Vector3 S = ct.position + fw * fpShoulderFwd - upv * fpShoulderDrop + rt * (k * fpShoulderW);
                float a = fpUpperLen, b = fpForearmLen; Vector3 sw = W - S; float d = Mathf.Clamp(sw.magnitude, 0.05f, (a + b) * 0.999f); Vector3 dn = sw.normalized;
                float x = (a * a - b * b + d * d) / (2f * d), h = Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
                Vector3 pole = rt * k * 1.0f - upv * 0.7f - fw * 0.25f; Vector3 pp = Vector3.ProjectOnPlane(pole, dn).normalized;
                Vector3 E = S + dn * x + pp * h;
                fa.position = W; fa.rotation = Quaternion.LookRotation(E - W, upv + fw * 0.3f);
                ua.position = E; ua.rotation = Quaternion.LookRotation(S - E, fw - upv * 0.2f);
            }
        }
}
}
