using System;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace SkiView
{
    /// <summary>
    /// Wave 1 zero-allocation native mobile haptics bridge:
    /// - Android API 26+: pre-bakes immutable VibrationEffect one-shots &amp; double-crest waveforms once at lazy init,
    ///   then fires vibrator.Call("vibrate", prebakedEffect) with zero per-call heap allocations.
    /// - iOS: P/Invoke into cached static UIImpactFeedbackGenerator instances in Plugins/iOS/SkiHapticsIOS.mm.
    /// - Desktop / WebGL / Editor: clean no-op (optional TestSink for offline unit tests).
    /// - Persists toggle in PlayerPrefs ("skiview.haptics", default ON).
    /// </summary>
    public static class SkiHaptics
    {
        public const string PREF = "skiview.haptics";

        public enum EventKind
        {
            WakeThumpLight = 0,
            WakeThumpHeavy = 1,
            RopeSnap = 2,
            BuoyPass = 3,
            RampHit = 4,
            LandingSlap = 5,
            LandingHeavy = 6,
            EdgeLoadPeak = 7
        }

        static bool prefLoaded;
        static bool enabled = true;
        static readonly float[] nextAllowed = new float[8];

        /// <summary>Optional hook for offline simulation tests (null in production).</summary>
        public static Action<EventKind, float> TestSink;
#if UNITY_ANDROID
        // fold-in: Unity injects android.permission.VIBRATE only when Handheld.Vibrate is referenced (no custom manifest in the project);
        // the flag is never set, so this never vibrates.
        static bool vibratePermissionAnchor = false;
        static void VibratePermissionAnchor() { if (vibratePermissionAnchor) Handheld.Vibrate(); }
#endif

        public static bool Enabled
        {
            get
            {
                if (!prefLoaded)
                {
                    prefLoaded = true; enabled = PlayerPrefs.GetInt(PREF, 1) == 1 && System.Environment.GetEnvironmentVariable("SKIVIEW_W1HAPTICS") != "0";
                    Debug.Log("[SkiView] foldin w1haptics " + (enabled ? "ON" : "OFF") + " (PlayerPrefs skiview.haptics, SKIVIEW_W1HAPTICS)");
#if UNITY_ANDROID
                    VibratePermissionAnchor();
#endif
                }
                return enabled;
            }
        }

        public static void SetEnabled(bool on)
        {
            prefLoaded = true;
            enabled = on;
            PlayerPrefs.SetInt(PREF, on ? 1 : 0);
            PlayerPrefs.Save();
            if (on) Fire(EventKind.BuoyPass, 0.55f, 0f);
        }

        public static void ResetCooldowns()
        {
            for (int i = 0; i < nextAllowed.Length; i++) nextAllowed[i] = 0f;
        }

        // ---------- 5 Wave 1 Game-Feel Event Triggers ----------
        /// <summary>Twin-wake crossing double-crest micro-thump (cadence 118 ms heavy / 155 ms light, matching Miles's audio pack).</summary>
        public static void WakeThump(bool heavy, float intensity)
            => Fire(heavy ? EventKind.WakeThumpHeavy : EventKind.WakeThumpLight, Mathf.Clamp01(intensity), 0.28f);

        /// <summary>Buoy-exit slack-to-taut rope load-up snap.</summary>
        public static void RopeSnap(float intensity)
            => Fire(EventKind.RopeSnap, Mathf.Clamp01(intensity), 0.55f);

        /// <summary>Clean slalom buoy clearance tick.</summary>
        public static void BuoyPass()
            => Fire(EventKind.BuoyPass, 0.65f, 0.45f);

        /// <summary>Jump ramp surface contact thump.</summary>
        public static void RampHit(bool highSpeed)
            => Fire(EventKind.RampHit, highSpeed ? 1f : 0.72f, 0.40f);

        /// <summary>Jump / trick ski touchdown slap, scaled by TouchdownVz / JumpDistance.</summary>
        public static void LandingSlap(float intensity, bool heavy)
            => Fire(heavy ? EventKind.LandingHeavy : EventKind.LandingSlap, Mathf.Clamp01(intensity), 0.20f);

        /// <summary>Wave 2: Subtle fin-lock micro-tick when hitting peak carving edge load.</summary>
        public static void EdgeLoadPeak(float intensity)
            => Fire(EventKind.EdgeLoadPeak, Mathf.Clamp01(intensity), 0.45f);

        static void Fire(EventKind kind, float intensity, float cooldown)
        {
            if (!Enabled) return;
            int idx = (int)kind;
            float now = Time.unscaledTime;
            if (cooldown > 0f && now < nextAllowed[idx]) return;
            nextAllowed[idx] = now + cooldown;
            TestSink?.Invoke(kind, intensity);
#if UNITY_ANDROID && !UNITY_EDITOR
            FireAndroid(kind, intensity);
#elif UNITY_IOS && !UNITY_EDITOR
            FireIOS(kind, intensity);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool androidInit;
        static bool androidReady;
        static int androidSdk;
        static AndroidJavaObject vibrator;
        // Pre-baked immutable VibrationEffect objects (API 26+) — zero heap allocation per trigger!
        static AndroidJavaObject[] effects;
        static readonly object[] vibrateArgs = new object[1];

        static void InitAndroid()
        {
            if (androidInit) return;
            androidInit = true;
            try
            {
                using (var ver = new AndroidJavaClass("android.os.Build$VERSION"))
                    androidSdk = ver.GetStatic<int>("SDK_INT");
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (act == null) return;
                    if (androidSdk >= 31)
                    {
                        using (var vm = act.Call<AndroidJavaObject>("getSystemService", "vibrator_manager"))
                            if (vm != null) vibrator = vm.Call<AndroidJavaObject>("getDefaultVibrator");
                    }
                    if (vibrator == null)
                        vibrator = act.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (vibrator == null || !vibrator.Call<bool>("hasVibrator")) { vibrator = null; return; }
                if (androidSdk >= 26)
                {
                    effects = new AndroidJavaObject[8];
                    using (var ve = new AndroidJavaClass("android.os.VibrationEffect"))
                    {
                        // Twin-wake double-crest waveforms: [delay, crest1_ms, gap_ms, crest2_ms]
                        effects[(int)EventKind.WakeThumpLight] = ve.CallStatic<AndroidJavaObject>(
                            "createWaveform", new long[] { 0L, 12L, 143L, 10L }, new int[] { 0, 115, 0, 80 }, -1);
                        effects[(int)EventKind.WakeThumpHeavy] = ve.CallStatic<AndroidJavaObject>(
                            "createWaveform", new long[] { 0L, 16L, 102L, 12L }, new int[] { 0, 185, 0, 125 }, -1);
                        effects[(int)EventKind.RopeSnap]     = ve.CallStatic<AndroidJavaObject>("createOneShot", 14L, 170);
                        effects[(int)EventKind.BuoyPass]     = ve.CallStatic<AndroidJavaObject>("createOneShot", 10L, 95);
                        effects[(int)EventKind.RampHit]      = ve.CallStatic<AndroidJavaObject>("createOneShot", 22L, 200);
                        effects[(int)EventKind.LandingSlap]  = ve.CallStatic<AndroidJavaObject>("createOneShot", 20L, 175);
                        effects[(int)EventKind.LandingHeavy] = ve.CallStatic<AndroidJavaObject>("createOneShot", 32L, 240);
                        effects[(int)EventKind.EdgeLoadPeak] = ve.CallStatic<AndroidJavaObject>("createOneShot", 8L, 85);
                    }
                }
                androidReady = true;
            }
            catch { androidReady = false; vibrator = null; }
        }

        static void FireAndroid(EventKind kind, float intensity)
        {
            if (!androidInit) InitAndroid();
            if (!androidReady || vibrator == null) return;
            try
            {
                if (androidSdk >= 26 && effects != null)
                {
                    var fx = effects[(int)kind];
                    if (fx != null) { vibrateArgs[0] = fx; vibrator.Call("vibrate", vibrateArgs); }
                }
                else
                {
                    long ms = kind == EventKind.LandingHeavy ? 28L : kind == EventKind.BuoyPass ? 10L : 16L;
                    vibrator.Call("vibrate", ms);
                }
            }
            catch { /* ignore missing VIBRATE permission or OS restriction */ }
        }
#endif

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void SkiHaptics_Impact(int style, float intensity);
        [DllImport("__Internal")] static extern void SkiHaptics_DoubleImpact(int style, float intensity1, int delayMs, float intensity2);

        static void FireIOS(EventKind kind, float intensity)
        {
            float k = Mathf.Lerp(0.45f, 1f, intensity);
            switch (kind)
            {
                case EventKind.WakeThumpLight: SkiHaptics_DoubleImpact(1, k * 0.72f, 155, k * 0.50f); break;
                case EventKind.WakeThumpHeavy: SkiHaptics_DoubleImpact(2, k * 0.92f, 118, k * 0.65f); break;
                case EventKind.RopeSnap:       SkiHaptics_Impact(3, k * 0.85f); break; // Rigid
                case EventKind.BuoyPass:       SkiHaptics_Impact(0, 0.60f); break;     // Light
                case EventKind.RampHit:        SkiHaptics_Impact(2, k * 0.90f); break; // Heavy
                case EventKind.LandingSlap:    SkiHaptics_Impact(1, k * 0.85f); break; // Medium
                case EventKind.LandingHeavy:   SkiHaptics_Impact(2, 1.0f); break;      // Heavy
                case EventKind.EdgeLoadPeak:   SkiHaptics_Impact(3, Mathf.Lerp(0.32f, 0.50f, intensity)); break; // Rigid micro-tick
            }
        }
#endif
    }
}
