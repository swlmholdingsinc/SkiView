// REF211-POSE-FIX-210m2 + QAFIX-210m4: Development-build / Editor-only debug side camera for Blake's side-on grading (apex lean, hip in the water, pull)
// against Ray's side-view tables. The WHOLE file is compiled out of Release players: no field, method, enum value or serialized data exists
// there. CamMode (SkiViewGame.cs:1033) is untouched; this view is a separate override that runs before the normal camera modes.
#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        // F8 toggles (no existing binding: P/C/V/B/F3/Esc/Tab/Space/Enter/WASD/arrows/QERTYZXFL/1-8 are taken). Arg sidecam211=1 starts with it on.
        public const KeyCode SIDECAM211_KEY = KeyCode.F8;
        // Fixed lens: 46 deg VERTICAL (Unity Camera.fieldOfView) = 74 deg horizontal at 16:9. From 45 m off the centreline the near buoy line
        // (11.5 m) is 33.5 m away and the frame half-width there is 33.5 * tan(37.05) = 25.3 m, so B3 and B4 (+/-20.5 m along the course from
        // the B3/B4 midpoint) plus ~5 m of apex travel past each ball fit with the skier on either side of the course; the far buoy line is 56.5 m.
        public const float SIDECAM211_VFOV_DEG = 14f,   // POSE-210m6b #5 (Blake QA-210m5 D-02, Karthik): 14 deg at 45 m (was 20, ~1.44x skier size); -sidecam211-vfov overrides
            SIDECAM211_VFOV_SPEC_DEG = 46f, SIDECAM211_DIST_M = 45f, SIDECAM211_HEIGHT_M = 1.5f, SIDECAM211_MIN_DIST_M = 20f;
        [System.NonSerialized] bool sideCamOn211, sideCamArgRead211, sideCamLocked211;
        [System.NonSerialized] int sideCamDir211;
        [System.NonSerialized] Vector3 sideCamPos211; [System.NonSerialized] Quaternion sideCamRot211;

        void SideCamKeys211()
        {
            if (!Input.GetKeyDown(SIDECAM211_KEY)) return;
            sideCamOn211 = !sideCamOn211; sideCamLocked211 = false;
            if (!sideCamOn211) BeginCamBlend();   // smooth hand-back to the normal view (close-chase 0.07 s smoothing untouched)
            Debug.Log($"[SkiView] sidecam211 {(sideCamOn211 ? "ON" : "OFF")} (F8, dev only)");
        }

        // QAFIX-210m4 (D-02): the camera is anchored to the ACTIVE lake's baked course, not to the world origin. The B3/B4 midpoint is the
        // course centre in the sim frame (BuoyZ(2), BuoyZ(3) = -109 / -150, mid -129.5 = -COURSE_LENGTH/2) and on the centreline laterally
        // (B3 +11.5, B4 -11.5). The centre is measured from BoatPath's baked straight (xs/zs/along, |along| < 130, read only) as
        // mean(p - CourseFwd(1) * along), so a lake whose course is not at the origin is still framed. Dev args (defaults = Justin's spec):
        // -sidecam211-dist <m> (>= 20), -sidecam211-vfov <deg>, -sidecam211-track 0|1 (yaw-only follow of the skier from the fixed spot; 210m4b default 1). 210m6b defaults: 45 m, 14 deg, follow on.
        [System.NonSerialized] Vector3 sideCamMid211; [System.NonSerialized] bool sideCamTrack211; [System.NonSerialized] float sideCamLogT211, sideCamMinD211, sideCamVfov211, sideCamDist211;
        [System.NonSerialized] int sideCamLockN211;

        // CourseCentre211() lives in SkiViewGame.Gaze211.cs (always compiled; the gaze uses it in Release too).

        /// <summary>B3/B4 midpoint of the active course for this pass direction, in world space, on the water.</summary>
        Vector3 SideCamMid211(int dir, out Vector3 cf, out Vector3 rt, out int n, out float offErr)
        {
            cf = path != null ? path.CourseFwd(dir) : Vector3.forward; cf.y = 0f; cf = cf.sqrMagnitude > 1e-6f ? cf.normalized : Vector3.forward;
            rt = Vector3.Cross(Vector3.up, cf).normalized;
            Vector3 c = CourseCentre211(out n, out offErr);
            float zMid = 0.5f * (SkierSim.BuoyZ(2) + SkierSim.BuoyZ(3)), xMid = 0.5f * (SkierSim.BuoyX(2) + SkierSim.BuoyX(3));   // sim (TS) frame
            float along = -(zMid + SkierSim.COURSE_LENGTH * 0.5f);   // same mapping as CheckCourse / GateDebug P()
            Vector3 mid = c + cf * along + rt * xMid; mid.y = WaterY(mid);
            return mid;
        }

        void LockSideCam211()
        {
            if (sideCamVfov211 <= 0f) { sideCamVfov211 = Mathf.Clamp(SkiViewArgs.F("sidecam211-vfov", SIDECAM211_VFOV_DEG), 5f, 90f); sideCamDist211 = Mathf.Max(SIDECAM211_MIN_DIST_M, SkiViewArgs.F("sidecam211-dist", SIDECAM211_DIST_M)); sideCamTrack211 = !SkiViewArgs.Has("sidecam211-track") || SkiViewArgs.On("sidecam211-track"); }   // QAFIX-210m4b: yaw-follow ON by default; -sidecam211-track 0 = fixed
            Vector3 mid = SideCamMid211(passDir, out Vector3 cf, out Vector3 rt, out int n, out float offErr);
            Vector3 eye0 = mid + Vector3.up * SIDECAM211_HEIGHT_M;
            // pick the side with open water (terrain / trees / docks would block the view); keep the lens, pull in only if blocked (>= 20 m)
            float best = -1f, side = 1f;
            for (int si = 0; si < 2; si++)
            {
                float sgn = si == 0 ? 1f : -1f;
                float free = sideCamDist211;
                if (RaycastClosest(eye0, rt * sgn, out RaycastHit hit, sideCamDist211 + 2f, ~((1 << PlanarReflection.SKIER_BODY_LAYER) | (1 << PlanarReflection.FP_LAYER))))
                    free = Mathf.Max(SIDECAM211_MIN_DIST_M, hit.distance - 2f);
                if (free > best + 0.01f) { best = free; side = sgn; }
            }
            float dist = Mathf.Min(sideCamDist211, best);
            sideCamPos211 = eye0 + rt * (side * dist);
            Vector3 look = mid + Vector3.up * SIDECAM211_HEIGHT_M - sideCamPos211;   // level, square to the centreline, at the midpoint
            sideCamRot211 = Quaternion.LookRotation(look.sqrMagnitude > 1e-6f ? look : -rt * side, Vector3.up);
            sideCamDir211 = passDir; sideCamLocked211 = true; sideCamMid211 = mid; sideCamMinD211 = float.MaxValue; sideCamLogT211 = 0f; sideCamLockN211++;
            float sk = Vector3.Distance(sideCamPos211, skierPos);
            Debug.Log($"[SkiView] sidecam211 locked #{sideCamLockN211}: lake {SceneManagerName211()} pos {sideCamPos211} mid(B3/B4) {mid} courseCentre n {n} off-origin {offErr:0.00} m dist {dist:0.0} m side {side} passDir {passDir} vfov {sideCamVfov211:0.#} track {(sideCamTrack211 ? 1 : 0)} skierDist {sk:0.0} m");
            if (n == 0) Debug.LogWarning("[SkiView] sidecam211: BoatPath has no course samples (|along| < 130); midpoint from the scoring frame (origin)");
            else if (offErr > 1f) Debug.LogWarning($"[SkiView] sidecam211: course centre is {offErr:0.0} m from the origin that CheckCourse assumes");
        }

        static string SceneManagerName211() => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;

        bool DebugSideCam211()
        {
            if (!sideCamArgRead211) { sideCamArgRead211 = true; if (SkiViewArgs.On("sidecam211")) sideCamOn211 = true; }
            if (!sideCamOn211 || cam == null) return false;
            if (!sideCamLocked211 || sideCamDir211 != passDir) LockSideCam211();
            Quaternion rot = sideCamRot211;
            if (sideCamTrack211) { Vector3 d = skierPos + Vector3.up * 1.0f - sideCamPos211; d.y = 0f; if (d.sqrMagnitude > 1f) rot = Quaternion.LookRotation(d, Vector3.up); }   // yaw only (default on since 210m4b)
            cam.transform.SetPositionAndRotation(sideCamPos211, rot);
            cam.fieldOfView = sideCamVfov211 > 0f ? sideCamVfov211 : SIDECAM211_VFOV_DEG; cam.nearClipPlane = 0.3f; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 400f);
            // framing log: skier distance every 1 s of real time, plus the closest approach per lock (Blake's grading check)
            float sk = Vector3.Distance(sideCamPos211, skierPos); if (sk < sideCamMinD211) sideCamMinD211 = sk;
            sideCamLogT211 += Time.unscaledDeltaTime;
            if (sideCamLogT211 >= 1f)
            {
                sideCamLogT211 = 0f; Vector3 rt = Vector3.Cross(Vector3.up, sideCamMid211 - sideCamPos211).normalized, toS = skierPos - sideCamMid211;
                float pxH = 1.8f / (2f * Mathf.Max(1f, sk) * Mathf.Tan(0.5f * cam.fieldOfView * Mathf.Deg2Rad)) * cam.pixelHeight;   // 1.8 m skier, upright
                Debug.Log($"[SkiView] sidecam211 skier dist {sk:0.0} m (min {sideCamMinD211:0.0}) along-mid {Vector3.Dot(toS, rt):+0.0;-0.0} m skier~{pxH:0} px tall mid {sideCamMid211}");
            }
            return true;
        }
    }
}
#endif
