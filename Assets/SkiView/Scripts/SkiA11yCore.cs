#if SKIVIEW_GAMEPAD_A11Y
// W3-09 Full Gamepad & Accessibility Suite: pure C# core (no UnityEngine). Every per-frame entry point is allocation free.
// Data: stick axes [-1,1] (NaN -> 0); deadzone [0,0.9]; curve expo [0,1] (0 linear, 1 cubic); slider values [0,1]; dB in [-40,0] (0 = mute);
// touch sensitivity 0 LOW / 1 NORMAL / 2 HIGH (NORMAL = live passthrough, bit for bit); contrast 0 OFF / 1 ON.
namespace SkiView.A11y
{
    public static class A11yMath
    {
        public const float StickDeadzone = 0.15f;   // brief: deadzone 0.15f
        public const float NavThreshold = 0.5f;     // stick / D-pad axis -> one digital direction
        public const float MinDb = -40f;            // slider 0.0+ maps to -40 dB, exactly 0 = mute

        public static float Finite(float v, float fallback) => float.IsNaN(v) || float.IsInfinity(v) ? fallback : v;
        public static float Clamp01(float v) { v = Finite(v, 0f); return v < 0f ? 0f : (v > 1f ? 1f : v); }
        static float Clamp11(float v) => v < -1f ? -1f : (v > 1f ? 1f : v);

        /// <summary>Radial-free 1D stick shaping: |x| at or under the deadzone is 0, then rescaled to 0..1 and blended linear -> cubic by expo.</summary>
        public static float Stick(float x, float deadzone, float expo)
        {
            x = Clamp11(Finite(x, 0f));
            deadzone = Finite(deadzone, StickDeadzone); if (deadzone < 0f) deadzone = 0f; if (deadzone > 0.9f) deadzone = 0.9f;
            expo = Clamp01(expo);
            float a = x < 0f ? -x : x;
            if (a <= deadzone) return 0f;
            float t = (a - deadzone) / (1f - deadzone);
            float y = t + (t * t * t - t) * expo;
            return x < 0f ? -y : y;
        }

        /// <summary>Slider 0..1 -> dB (0 -> MinDb floor; used for display).</summary>
        public static float SliderDb(float v) { v = Clamp01(v); return MinDb * (1f - v); }
        /// <summary>Slider 0..1 -> linear gain. 0 is exact mute, 1 is exactly unity (passthrough).</summary>
        public static float SliderGain(float v)
        {
            v = Clamp01(v);
            if (v <= 0f) return 0f;
            if (v >= 1f) return 1f;
            return (float)System.Math.Pow(10.0, SliderDb(v) / 20.0);
        }

        /// <summary>Combined steer: s already holds keys + touch + mouse; touch is the touch part of s. NORMAL with the pad at rest returns s untouched.</summary>
        public static float Steer(float s, float touch, float shapedTouch, float pad)
        {
            pad = Finite(pad, 0f); shapedTouch = Finite(shapedTouch, 0f);
            if (pad == 0f && shapedTouch == touch) return s;
            return Clamp11(s - touch + shapedTouch + pad);
        }

        /// <summary>Two axes -> one digital direction (0 none, 1 left, 2 right, 3 up, 4 down). The larger magnitude wins; ties go horizontal.</summary>
        public static int Dir(float x, float y)
        {
            x = Finite(x, 0f); y = Finite(y, 0f);
            float ax = x < 0f ? -x : x, ay = y < 0f ? -y : y;
            if (ax < NavThreshold && ay < NavThreshold) return 0;
            if (ax >= ay) return x < 0f ? 1 : 2;
            return y > 0f ? 3 : 4;
        }
    }

    /// <summary>Rising-edge detector for a held button.</summary>
    public struct A11yEdge
    {
        bool prev;
        public bool Step(bool now) { bool d = now && !prev; prev = now; return d; }
        public void Reset(bool now) { prev = now; }
    }

    /// <summary>Held-direction auto repeat: fires on press, again after Delay, then every Rate (unscaled seconds, menus run at timeScale 0).</summary>
    public struct A11yRepeat
    {
        public const float Delay = 0.35f, Rate = 0.12f;
        int dir; float t;
        public int Step(int d, float dt)
        {
            dt = A11yMath.Finite(dt, 0f); if (dt < 0f) dt = 0f;
            if (d == 0) { dir = 0; t = 0f; return 0; }
            if (d != dir) { dir = d; t = Delay; return d; }
            t -= dt;
            if (t > 0f) return 0;
            t += Rate; if (t <= 0f) t = Rate;
            return d;
        }
    }

    /// <summary>Touch steer shaping. LOW: gain 0.60 with a 0.15 s attack (gentle). NORMAL: live passthrough. HIGH: full lock plus a 0.06 s
    /// gap bridge, so a quick lift-and-retap on the same side never drops the edge.</summary>
    public struct A11yTouch
    {
        public const int Low = 0, Normal = 1, High = 2;
        public const float LowGain = 0.60f, LowAttack = 0.15f, HighBridge = 0.06f;
        float val, hold; float last;
        public float Step(float touch, int sens, float dt)
        {
            touch = A11yMath.Finite(touch, 0f); dt = A11yMath.Finite(dt, 0f); if (dt < 0f) dt = 0f;
            if (sens == Normal || sens < Low || sens > High) { val = touch; hold = 0f; last = touch; return touch; }
            if (sens == High)
            {
                if (touch != 0f) { hold = HighBridge; last = touch; return touch; }
                hold -= dt;
                if (hold > 0f) return last;
                hold = 0f; last = 0f; return 0f;
            }
            float target = touch * LowGain, step = LowGain * dt / LowAttack;
            if (touch == 0f) { val = 0f; return 0f; }
            if (val < target) { val += step; if (val > target) val = target; }
            else if (val > target) { val -= step; if (val < target) val = target; }
            return val;
        }
        public void Reset() { val = 0f; hold = 0f; last = 0f; }
    }

    /// <summary>Spatial focus traversal over element centers (x right, y down, UI Toolkit space). Pure: arrays in, index out.</summary>
    public static class A11yNav
    {
        /// <summary>Next index from cur in dir (1 L, 2 R, 3 U, 4 D). Nearest in the half plane, off-axis distance weighted x2.
        /// Nothing that way: wrap to the far end on the same line (smallest off-axis distance, then farthest along). n 0 -> -1; bad cur -> 0.</summary>
        public static int Next(float[] cx, float[] cy, int n, int cur, int dir)
        {
            if (n <= 0) return -1;
            if (cur < 0 || cur >= n) return 0;
            if (dir < 1 || dir > 4) return cur;
            float px = cx[cur], py = cy[cur];
            int best = -1; float bestS = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (i == cur) continue;
                float along = Along(cx[i] - px, cy[i] - py, dir), off = Off(cx[i] - px, cy[i] - py, dir);
                if (along <= 0.5f) continue;
                float sc = along + 2f * off;
                if (sc < bestS) { bestS = sc; best = i; }
            }
            if (best >= 0) return best;
            float bestOff = float.MaxValue, bestAlong = 0f;
            for (int i = 0; i < n; i++)
            {
                if (i == cur) continue;
                float along = Along(cx[i] - px, cy[i] - py, dir), off = Off(cx[i] - px, cy[i] - py, dir);
                if (along >= -0.5f) continue;
                if (off < bestOff - 0.5f || (off <= bestOff + 0.5f && along < bestAlong)) { bestOff = off; bestAlong = along; best = i; }
            }
            return best >= 0 ? best : cur;
        }
        static float Along(float dx, float dy, int dir) => dir == 1 ? -dx : dir == 2 ? dx : dir == 3 ? -dy : dy;
        static float Off(float dx, float dy, int dir) { float v = dir <= 2 ? dy : dx; return v < 0f ? -v : v; }
    }

    /// <summary>High-contrast tokens (packed 0xRRGGBBAA). Row 0 = OFF (live look, no override), row 1 = ON.</summary>
    public static class A11yContrast
    {
        public static readonly uint[] Ring = { 0xFFFFFFE6u, 0xFFF200FFu };        // focus ring: soft white / neon yellow
        public static readonly float[] RingWidth = { 3f, 5f };
        public static readonly uint[] Text = { 0u, 0xFFFFFFFFu };                 // 0 = keep the stylesheet color
        public static readonly uint[] Plate = { 0u, 0x000000F2u };                // HUD / menu plate backing
        public static readonly uint[] Buoy = { 0u, 0xFFF200FFu };                 // course buoys: neon yellow
        public static readonly uint[] BuoyAlt = { 0u, 0x00E5FFFFu };              // gate / alt buoys: cyan
        public static int Row(int mode) => mode == 1 ? 1 : 0;
        public static float R(uint c) => ((c >> 24) & 0xFF) / 255f;
        public static float G(uint c) => ((c >> 16) & 0xFF) / 255f;
        public static float B(uint c) => ((c >> 8) & 0xFF) / 255f;
        public static float A(uint c) => (c & 0xFF) / 255f;
    }

    /// <summary>High-contrast pip shapes so color is never the only cue: 0 none (still to come), 1 check (rounded), 2 half (reached the line), 3 dot (next).
    /// Contrast OFF always 0 (live look). Done wins over half, half over next.</summary>
    public static class A11yPipGlyph
    {
        public const int None = 0, Check = 1, Half = 2, Dot = 3;
        public static int Code(bool contrast, bool done, bool half, bool next)
        {
            if (!contrast) return None;
            if (done) return Check;
            if (half) return Half;
            return next ? Dot : None;
        }
    }

    /// <summary>Runtime switch when compiled (default 1). Later sources override earlier: env SKIVIEW_GAMEPAD_A11Y, then ?a11y=. 0/1/on/off/true/false (any case).</summary>
    public static class A11yFlag
    {
        public static int Parse(string v)
        {
            if (v == null) return -1;
            v = v.Trim().ToLowerInvariant();
            if (v == "1" || v == "on" || v == "true") return 1;
            if (v == "0" || v == "off" || v == "false") return 0;
            return -1;
        }
        public static bool Resolve(string env, string arg)
        {
            int on = 1, e = Parse(env), a = Parse(arg);
            if (e >= 0) on = e;
            if (a >= 0) on = a;
            return on == 1;
        }
    }

    public interface IA11yPrefs { bool Has(string k); int GetInt(string k, int d); float GetFloat(string k, float d); void SetInt(string k, int v); void SetFloat(string k, float v); }

    /// <summary>All W3-09 settings. Audio channels: 0 BOAT & ENGINE, 1 WATER & SPRAY, 2 CROWD & AMBIENCE, 3 PA & UI (MASTER stays AudioListener.volume, live key).</summary>
    public sealed class A11ySettings
    {
        public const int Channels = 4;
        public static readonly string[] ChannelLabel = { "BOAT & ENGINE", "WATER & SPRAY", "CROWD & AMBIENCE", "PA & UI" };
        public static readonly string[] ChannelKey = { "skiview.a11y.vol.boat", "skiview.a11y.vol.water", "skiview.a11y.vol.crowd", "skiview.a11y.vol.paui" };
        public const string TouchKey = "skiview.a11y.touchsens", ContrastKey = "skiview.a11y.contrast";
        public readonly float[] Volume = { 1f, 1f, 1f, 1f };
        public readonly float[] Gain = { 1f, 1f, 1f, 1f };
        public int TouchSens = A11yTouch.Normal;
        public int Contrast;

        public void Load(IA11yPrefs p)
        {
            for (int i = 0; i < Channels; i++) SetVolume(i, p.Has(ChannelKey[i]) ? p.GetFloat(ChannelKey[i], 1f) : 1f);
            TouchSens = ClampSens(p.GetInt(TouchKey, A11yTouch.Normal));
            Contrast = p.GetInt(ContrastKey, 0) == 1 ? 1 : 0;
        }
        public void SetVolume(int ch, float v)
        {
            if (ch < 0 || ch >= Channels) return;
            v = A11yMath.Finite(v, 1f); v = A11yMath.Clamp01(v);
            Volume[ch] = v; Gain[ch] = A11yMath.SliderGain(v);
        }
        public void Save(IA11yPrefs p)
        {
            for (int i = 0; i < Channels; i++) p.SetFloat(ChannelKey[i], Volume[i]);
            p.SetInt(TouchKey, TouchSens); p.SetInt(ContrastKey, Contrast);
        }
        public static int ClampSens(int s) => s < A11yTouch.Low || s > A11yTouch.High ? A11yTouch.Normal : s;
    }

    /// <summary>Audio channel of a clip, from its name (read once per clip and cached by the driver). -1 = master only (music, title, unknown).</summary>
    public static class A11yAudioMap
    {
        static readonly string[] Pre = { "boat", "engine", "rpm", "hull", "wake_", "idle", "throttle",
                                         "skier", "spray", "water", "splash", "carve", "wind", "float", "trick_slide", "plow", "jump_",
                                         "amb_", "bird", "crowd", "shore", "spect",
                                         "pa_", "ui_" };
        static readonly sbyte[] Ch = { 0, 0, 0, 0, 0, 0, 0,  1, 1, 1, 1, 1, 1, 1, 1, 1, 1,  2, 2, 2, 2, 2,  3, 3 };
        public static int Channel(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return -1;
            for (int i = 0; i < Pre.Length; i++) if (clip.StartsWith(Pre[i], System.StringComparison.OrdinalIgnoreCase)) return Ch[i];
            return -1;
        }
        /// <summary>Scale for one source this frame. raw NaN -> 0.</summary>
        public static float Scaled(float raw, int ch, float[] gain)
        {
            raw = A11yMath.Finite(raw, 0f);
            if (ch < 0 || ch >= gain.Length) return raw;
            return raw * gain[ch];
        }
    }

    /// <summary>Per-frame pad state machine (one Step per frame, no allocation). Inputs: raw button levels and axes (y up = +1). Outputs: this frame's actions.</summary>
    public sealed class A11yPad
    {
        public float Deadzone = A11yMath.StickDeadzone, Expo = 0.35f;
        A11yEdge a, b, y, start, side; A11yRepeat nav;
        /// <summary>Steer in game convention (+1 = left). 0 while a menu is open (the stick moves focus instead).</summary>
        public float Steer;
        public bool Action, Confirm, Back, Skip, Pause; public int NavDir, SideDir;
        public void Step(bool menu, float lx, float dpx, float ly, float dpy, bool btnA, bool btnB, bool btnY, bool btnStart, float dt)
        {
            float st = A11yMath.Stick(lx, Deadzone, Expo);
            float dp = A11yMath.Finite(dpx, 0f); dp = dp > A11yMath.NavThreshold ? 1f : (dp < -A11yMath.NavThreshold ? -1f : 0f);
            float s = st != 0f ? st : dp;
            Steer = menu ? 0f : -s;
            bool ea = a.Step(btnA), eb = b.Step(btnB), ey = y.Step(btnY), es = start.Step(btnStart);
            float nx = A11yMath.Finite(lx, 0f) + A11yMath.Finite(dpx, 0f), ny = A11yMath.Finite(ly, 0f) + A11yMath.Finite(dpy, 0f);
            int d = A11yMath.Dir(nx, ny);
            NavDir = nav.Step(menu ? d : 0, dt);
            bool horiz = !menu && (d == 1 || d == 2);
            SideDir = side.Step(horiz) ? d : 0;   // rope choice: one highlight per push
            Action = !menu && ea; Confirm = menu && ea; Back = menu && eb; Skip = !menu && ey; Pause = es;
        }
    }
}
#endif
