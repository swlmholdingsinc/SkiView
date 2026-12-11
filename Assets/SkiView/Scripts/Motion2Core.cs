// STAGED, NOT APPLIED. motion2 (Sol; Karthik GO 7:24 PM CT Fri Dec 4 2026; Justin rank 2). Presentation-only motion smoothness. Default OFF.
// Flag: env SKIVIEW_MOTION2, read once and cached. "1" or "on" = ON. Unset or anything else = OFF = legacy bit-exact: every helper below
// returns its legacy argument unchanged and touches no state.
// Pure C# (no UnityEngine), deterministic, zero allocation per call. SkierSim never reads anything here, and nothing here writes sim state,
// step order, RNG or anything scoring reads. Base: r11 (reconstructed) SkiViewGame.cs aba5efba / SkiViewGame.Cams.cs b1a0ec5d.
namespace SkiView
{
    public static class Motion2
    {
        static int on = -1;
        /// <summary>Cached SKIVIEW_MOTION2 ("1" / "on"). Read on first use, then a plain int compare per call.</summary>
        public static bool On { get { if (on < 0) { on = SkiR12Defaults.Resolve(SkiR12Defaults.MOTION2); if (on < 0) on = Parse(System.Environment.GetEnvironmentVariable("SKIVIEW_MOTION2")) ? 1 : 0; } return on == 1; } }   // SOL r12-defaults; -1 = legacy
        public static bool Parse(string v) { return v == "1" || v == "on"; }
        /// <summary>Box tests only: 0 = off, 1 = on, -1 = re-read the env on next use.</summary>
        public static void SetForTests(int v) { on = v; if (v < 0) SkiR12Defaults.Reread(); }

        /// <summary>(a)(b) ONE smoothing authority. While the frame is presenting, use the render-interpolated sim value (the same
        /// accumulator alpha as skierPos / boatPos, so the sway and the rig move with the skier the player sees) instead of the latest
        /// 60 Hz step value. No extra filter, no velocity lookahead, no shake. Off, or not presenting (init, -nointerp) = raw.</summary>
        public static float Pick(bool presenting, float interpolated, float raw) { return On && presenting ? interpolated : raw; }

        /// <summary>(c) Edge-change onset blend. RATE_ACCEL_DEG_S2: the most the visual roll SPEED may rise per second (deg/s^2).
        /// 6600 = 0 -> 220 deg/s in 2 frames at 60 Hz, so the worst travel deficit is 220^2 / (2 x 6600) = 3.7 deg = one frame at
        /// 220 deg/s: the edge change is at most 1 frame later (measured in [E]). After a pause (dt = 0 frames, a long frame) the ramp
        /// restarts from the speed actually shown, so it needs no separate reset.</summary>
        public const float RATE_ACCEL_DEG_S2 = 6600f;

        /// <summary>(c) Slalom visual lean-rate cap. Off = raw (state untouched). On = min(raw, last frame's roll speed + RATE_ACCEL x dt):
        /// asymmetric, speed-ups are ramped over 2 frames (at the edge-change onset the roll went 45 -> 220 deg/s in one frame), slow-downs
        /// stay exactly legacy (no release smoothing: holding speed after the window can carry the roll the wrong way). Never above the raw
        /// window rate, so the b9.1 ceiling (220 deg/s = 3.7 deg/frame at 60 fps) holds and the flip / pre-ball windows open on the same
        /// frame. lean = leanRightDeg before this frame's update.</summary>
        public static float LeanRate(ref Motion2RateBlend b, float raw, float dt, float lean) { return On ? b.Step(raw, dt, lean) : raw; }

        /// <summary>Unity Mathf.SmoothDamp (Game Programming Gems 4, 1.10) with maxSpeed = infinity, float math.</summary>
        public static float SmoothDamp(float current, float target, ref float vel, float smoothTime, float dt)
        {
            smoothTime = System.Math.Max(0.0001f, smoothTime);
            float omega = 2f / smoothTime, x = omega * dt, exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
            float change = current - target, temp = (vel + omega * change) * dt;
            vel = (vel - omega * temp) * exp;
            float output = target + (change + temp) * exp;
            if (target - current > 0f == output > target) { output = target; vel = (output - target) / dt; }
            return output;
        }
    }

    /// <summary>(c) State of the lean-speed ramp (a value type: no allocation).</summary>
    public struct Motion2RateBlend
    {
        float lastLean, lastDt; bool live;
        public bool Live { get { return live; } }
        public void Reset() { lastLean = 0f; lastDt = 0f; live = false; }
        public float Step(float raw, float dt, float lean)
        {
            if (!(dt > 0f)) return raw;                                                                   // dt = 0 re-evaluation: the lean holds anyway (DT0-HOLD)
            if (!live) { lastLean = lean; lastDt = dt; live = true; return raw; }                         // first use: legacy rate
            float speed = System.Math.Abs(lean - lastLean) / lastDt;                                       // roll speed the player saw last frame
            lastLean = lean; lastDt = dt;
            return System.Math.Min(raw, speed + Motion2.RATE_ACCEL_DEG_S2 * dt);
        }
    }
}
