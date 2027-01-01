// SkiFeelV2Driver: runtime for the wake / jump feel and haptics engine (Sol, Wave 3 Deliverable #2, Dec 11 2026).
// Compiled only with SKIVIEW_FEEL_V2; runtime switch (PlayerPrefs skiview.feelv2 < env SKIVIEW_FEEL_V2 < ?feelv2=0|1), default 1 when compiled.
// Knobs: CameraIntensity (skiview.feelcam < ?feelcam=), HapticsIntensity (skiview.feelhap < ?feelhap=), 0..1, default 1.
// LateUpdate at order 31500 (after the game camera in SkiViewGame.Update, the replay controller at 31000 and every look component;
// before the Dev-only dumpers at 32000): drains SkiViewEvents read-only, steps FeelCore, adds the bounded camera offset.
// SkiFeelV2Restore (order -32000, Update) puts the camera back before SkiViewGame.Update runs Cams.cs, so the offset never
// accumulates and never feeds Cams.cs's SmoothDamp. Steady state: zero managed allocation (log lines only at boot and bind).
// Mutes (punch and motors exactly 0) on menu, pause / replay (Time.timeScale 0), focus loss, app pause, disable, destroy and quit.
// No network, no file I/O; PlayerPrefs writes only in the explicit Set* setters.
#if SKIVIEW_FEEL_V2
using UnityEngine;

namespace SkiView.FeelV2
{
    [DefaultExecutionOrder(31500)]
    public sealed class SkiFeelV2Driver : MonoBehaviour
    {
        public const string PREF = "skiview.feelv2", PREF_CAM = "skiview.feelcam", PREF_HAP = "skiview.feelhap";
        public static bool Enabled { get; private set; }
        public static float CameraIntensity { get; private set; } = 1f;
        public static float HapticsIntensity { get; private set; } = 1f;
        internal static SkiFeelV2Driver Instance;

        readonly FeelCore core = new FeelCore();
        SkiViewGame game; Camera cam; int bindWait;
        float sentLow, sentHigh;
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Gamepad pad;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Enabled = ReadFlag();
            CameraIntensity = ReadKnob(PREF_CAM, "feelcam"); HapticsIntensity = ReadKnob(PREF_HAP, "feelhap");
            Debug.Log("[SkiView] feelv2 flag=" + (Enabled ? 1 : 0) + " cam=" + CameraIntensity.ToString("0.00") + " hap=" + HapticsIntensity.ToString("0.00")
                      + " (compiled SKIVIEW_FEEL_V2; PlayerPrefs skiview.feelv2 < env SKIVIEW_FEEL_V2 < ?feelv2=)");
            if (!Enabled) return;
            var go = new GameObject("SkiFeelV2");
            DontDestroyOnLoad(go);
            go.AddComponent<SkiFeelV2Driver>();
            go.AddComponent<SkiFeelV2Restore>();
        }

        static bool ReadFlag()
        {
            bool v = PlayerPrefs.GetInt(PREF, 1) != 0;
            string ev = System.Environment.GetEnvironmentVariable("SKIVIEW_FEEL_V2");
            if (!string.IsNullOrEmpty(ev)) v = !(ev == "0" || ev == "off" || ev == "false");
            if (SkiViewArgs.Has("feelv2")) { string a = SkiViewArgs.Get("feelv2"); v = !(a == "0" || a == "off" || a == "false"); }
            return v;
        }

        static float ReadKnob(string pref, string arg) => FeelCore.Clamp01(SkiViewArgs.F(arg, PlayerPrefs.GetFloat(pref, 1f)));

        /// <summary>Settings hooks (optional, for a later menu row): persist and apply at once.</summary>
        public static void SetCameraIntensity(float k) { CameraIntensity = FeelCore.Clamp01(k); PlayerPrefs.SetFloat(PREF_CAM, CameraIntensity); PlayerPrefs.Save(); }
        public static void SetHapticsIntensity(float k) { HapticsIntensity = FeelCore.Clamp01(k); PlayerPrefs.SetFloat(PREF_HAP, HapticsIntensity); PlayerPrefs.Save(); }

        void Awake() { Instance = this; }

        void Bind()
        {
            if (++bindWait < 30) return;
            bindWait = 0;
            game = FindFirstObjectByType<SkiViewGame>();
            if (game == null || game.FeelV2Cam == null) { game = null; return; }
            cam = game.FeelV2Cam;
            core.Silence(); core.SkipToHead();
            Debug.Log("[SkiView] feelv2 bound: pulses=" + FeelCore.PulseCap + " kicks=" + FeelCore.KickCap + " spring=" + core.Tune.SpringHz.ToString("0.0") + "Hz maxPos="
                      + core.Tune.MaxPos.ToString("0.000") + "m maxAng=" + core.Tune.MaxAngle.ToString("0.0") + " maxFov=" + core.Tune.MaxFov.ToString("0.0"));
        }

        static FeelPose Read(Camera c)
        {
            Transform t = c.transform; Vector3 p = t.position; Quaternion q = t.rotation;
            FeelPose f; f.Px = p.x; f.Py = p.y; f.Pz = p.z; f.Qx = q.x; f.Qy = q.y; f.Qz = q.z; f.Qw = q.w; f.Fov = c.fieldOfView;
            return f;
        }

        static void Write(Camera c, in FeelPose f)
        {
            c.transform.SetPositionAndRotation(new Vector3(f.Px, f.Py, f.Pz), new Quaternion(f.Qx, f.Qy, f.Qz, f.Qw));
            c.fieldOfView = f.Fov;
        }

        /// <summary>Put the camera back to the pose Cams.cs left (SkiFeelV2Restore.Update, and every mute path).</summary>
        internal void RestoreCam()
        {
            if (!core.Applied) return;
            if (cam == null) { FeelPose none = default; core.Restore(ref none); return; }
            FeelPose f = Read(cam);
            if (core.Restore(ref f) == 1) Write(cam, f);
        }

        void LateUpdate()
        {
            RestoreCam();   // safety: SkiFeelV2Restore did not run since the last apply
            if (game == null) { cam = null; Mute(); Bind(); return; }
            var ui = SkiView.UI.SkiViewUI.Instance;
            bool menu = ui != null && ui.MenuOpen;
            if (menu || Time.timeScale <= 0f) { core.SkipToHead(); Mute(); return; }   // pause menu, replay playback: nothing is felt late
            core.Master = true; core.ReducedMotion = SkiViewGame.FeelV2ReducedMotion;
            core.CameraIntensity = CameraIntensity; core.HapticsIntensity = SkiHaptics.Enabled ? HapticsIntensity : 0f;   // the Settings HAPTICS row also gates rumble
            core.Drain(game.FeelV2Speed, game.FeelV2SprayEdge, game.FeelV2Depth);
            FeelOut o = core.Step(Time.unscaledDeltaTime, game.FeelV2DwsProgress);
            cam = game.FeelV2Cam;
            if (cam != null && game.FeelV2CameraFollow && game.FeelV2PlayerCam && core.CameraGain > 0f)
            {
                FeelPose f = Read(cam);
                Vector3 p = cam.transform.position;
                core.Apply(ref f, o, SkiViewGame.FeelV2WaterY(p) + 0.3f);
                Write(cam, f);
            }
            Motors(o.MotorLow, o.MotorHigh);
            for (int i = 0; i < core.MobileCount; i++)
            {
                float a = core.MobileAmp(i);
                if (core.MobileKind(i) == FeelKind.StartPull) SkiHaptics.RopeSnap(a);   // rope load-up as he rises onto plane
                else SkiHaptics.LandingSlap(a, true);                                     // fall: the heavy impact one-shot
            }
            core.ClearMobile();
        }

        void Motors(float low, float high)
        {
#if ENABLE_INPUT_SYSTEM
            var cur = UnityEngine.InputSystem.Gamepad.current;
            if (cur != pad) { if (pad != null) pad.SetMotorSpeeds(0f, 0f); pad = cur; sentLow = -1f; sentHigh = -1f; }
            if (pad == null) return;
            bool stop = low == 0f && high == 0f && (sentLow != 0f || sentHigh != 0f);
            if (!stop && System.Math.Abs(low - sentLow) < 0.01f && System.Math.Abs(high - sentHigh) < 0.01f) return;
            pad.SetMotorSpeeds(low, high); sentLow = low; sentHigh = high;
#else
            sentLow = low; sentHigh = high;   // no Input System package: phones use the SkiHaptics bridge, desktop pads have no rumble API
#endif
        }

        /// <summary>Punch and motors exactly 0 now: camera restored, springs and pulses cleared, rumble stopped.</summary>
        void Mute()
        {
            RestoreCam();
            core.Silence();
            Motors(0f, 0f);
        }

        void OnApplicationPause(bool paused) { if (paused) Mute(); }
        void OnApplicationFocus(bool focus) { if (!focus) Mute(); }
        void OnDisable() { Mute(); }
        void OnApplicationQuit() { Mute(); }
        void OnDestroy() { Mute(); if (Instance == this) Instance = null; }
    }
}
#endif
