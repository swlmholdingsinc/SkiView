#if SKIVIEW_HUD_V2
using System;

namespace SkiView.UI
{
    // SKI VIEW HUD v2 core: pure C# (no UnityEngine), so every rule here runs in the box tests.
    // Data (hot = read every frame by SkiViewUI.HudV2.cs):
    //   HudInput   ~40 B of game values copied once per frame (floats in game units: mph, km/h, m, s; ints are indices / counts).
    //   HudOutput  string REFERENCES only. Every string comes from HudStrings, a lazy per-value cache, so a value that does not
    //              change returns the same reference and the glue's reference compare skips the UI write. Steady state: 0 B/frame.
    //   ToastState 3 floats + 1 ref.
    // Cost: Update() is ~60 compares/branches and <= 8 array reads: well under 1 us against a 16.67 ms frame.

    /// <summary>Runtime switch. Compiled default ON (only reached when SKIVIEW_HUD_V2 is defined); env SKIVIEW_HUD_V2 then ?hudv2= (last wins),
    /// the same order as SkiFeatureFlags. Unknown values keep the previous value.</summary>
    public static class HudV2Flag
    {
        public static bool Resolve(string env, string arg) { return Apply(Apply(true, env), arg); }
        static bool Apply(bool v, string s)
        {
            if (string.IsNullOrEmpty(s)) return v;
            if (s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
            if (s == "1" || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
            return v;
        }
    }

    public enum HudMode : byte { Slalom, Jump, Trick, Challenge }
    public enum HudPhase : byte { PreRun, Active, Fallen, Results }

    /// <summary>HUD element bits. Pill = top-left score / speed pill, Pips = gate + 6 buoy pips, Toast = callout, Combo = last credited trick,
    /// KeyStrip = desktop key hints, Crest = the crest on the pill, Steer = phone steer hints.</summary>
    [Flags] public enum HudEl : ushort { None = 0, Pill = 1, Pips = 2, Toast = 4, Combo = 8, KeyStrip = 16, Crest = 32, Steer = 64 }

    /// <summary>Clutter rules as one table [mode * 4 + phase]; then three overrides (prefs, tutorial, content present). No per-case ifs.</summary>
    public static class HudRules
    {
        const HudEl P = HudEl.Pill, B = HudEl.Pips, T = HudEl.Toast, C = HudEl.Combo, K = HudEl.KeyStrip, R = HudEl.Crest, S = HudEl.Steer;
        //                                   PreRun            Active       Fallen       Results
        public static readonly HudEl[] Table =
        {
            /* Slalom    */ P | R | K | S | T,   P | B | T,   P | R | T,   P | R,
            /* Jump      */ P | R | K | T,       P | T,       P | R | T,   P | R,
            /* Trick     */ P | R | T,           P | C | T,   P | R | T,   P | R,
            /* Challenge */ P | R | K | S | T,   P | B | T,   P | R | T,   P | R,
        };
        /// <summary>Elements to show this frame. Tutorial brings the key strip / steer hints back mid-run (the coach cards point at them);
        /// the key strip pref (Settings › KEY HINTS) and the toast / combo content gate their bits; a menu hides the HUD (legacy SetHudVisible
        /// already hides the whole screen; this keeps the model consistent).</summary>
        public static HudEl Mask(HudMode m, HudPhase p, bool hintsPref, bool tutorial, bool hasToast, bool hasCombo, bool menuOpen)
        {
            HudEl e = Table[(int)m * 4 + (int)p];
            if (tutorial && m != HudMode.Trick) e |= K | S;
            if (!hintsPref) e &= ~K;
            if (!hasToast) e &= ~T;
            if (!hasCombo) e &= ~C;
            return menuOpen ? HudEl.None : e;
        }

        // live enum ordinals (checked against the source by run_tests.sh): Mode { Turn, Pass, Fallen, DeepStart, Jump, Sink, Trick },
        // JPhase { None, Approach, Ramp, Flight, Landing, RideOut }, TPhase { Off, Armed, Active, PassDone, Results }
        public const int ModeTurn = 0, ModePass = 1, ModeFallen = 2, ModeDeepStart = 3, ModeJump = 4, ModeSink = 5, ModeTrick = 6;
        public const int TArmed = 1, TActive = 2, TResults = 4;

        public static HudMode ModeOf(bool trick, bool jump, bool challenge)
        {
            return trick ? HudMode.Trick : jump ? HudMode.Jump : challenge ? HudMode.Challenge : HudMode.Slalom;
        }

        public static HudPhase PhaseOf(HudMode m, int gameMode, int tphase, bool jumpResults)
        {
            if (m == HudMode.Trick) return tphase == TResults ? HudPhase.Results : (tphase == TActive || tphase == TArmed) ? HudPhase.Active : HudPhase.PreRun;
            if (gameMode == ModeFallen) return HudPhase.Fallen;
            if (m == HudMode.Jump) return jumpResults ? HudPhase.Results : gameMode == ModeJump ? HudPhase.Active : HudPhase.PreRun;
            return gameMode == ModePass ? HudPhase.Active : HudPhase.PreRun;
        }
    }

    /// <summary>Number formatting into a preallocated char[] (no string.Format, no ToString). Pure functions, positions returned.</summary>
    public static class HudFmt
    {
        public static int WriteStr(char[] b, int p, string s) { for (int i = 0; i < s.Length; i++) b[p++] = s[i]; return p; }
        /// <summary>Writes a non-negative integer.</summary>
        public static int WriteInt(char[] b, int p, int v)
        {
            if (v < 0) v = 0;
            int start = p;
            do { b[p++] = (char)('0' + v % 10); v /= 10; } while (v > 0);
            for (int i = start, j = p - 1; i < j; i++, j--) { char t = b[i]; b[i] = b[j]; b[j] = t; }
            return p;
        }
        /// <summary>scaled / 10^dec with exactly dec decimals: (1234, 2) -> "12.34", (5, 1) -> "0.5".</summary>
        public static int WriteFixed(char[] b, int p, int scaled, int dec)
        {
            if (scaled < 0) scaled = 0;
            if (dec <= 0) return WriteInt(b, p, scaled);
            int pow = Pow10[dec];
            p = WriteInt(b, p, scaled / pow); b[p++] = '.';
            int f = scaled % pow;
            for (int d = pow / 10; d > 0; d /= 10) { b[p++] = (char)('0' + f / d); f %= d; }
            return p;
        }
        public static readonly int[] Pow10 = { 1, 10, 100, 1000 };

        /// <summary>Mathf.RoundToInt (banker's rounding, Math.Round default).</summary>
        public static int RoundEven(float f) { return (int)Math.Round(f); }
        /// <summary>float.ToString("0"/"0.0"/"0.00") rounding: half away from zero on the decimal value.</summary>
        public static int RoundAway(float v, int dec)
        {
            if (!(v > 0f)) return 0;                     // NaN, 0, negative: "0" (the cache clamps; never an exception)
            if (v > 1e6f) return 1000000;                // huge / Inf: past every cache, so the cache's last slot
            double x = (double)(decimal)v * Pow10[dec];   // (decimal)float = 7 significant digits, as Mono's float.ToString sees them
            return (int)Math.Round(x, MidpointRounding.AwayFromZero);
        }
        /// <summary>SkierSim.Fmt as a key: whole buoys * 2 + 1 for a half (same 1e-3 floor and 0.49 threshold).</summary>
        public static int BuoyKey(float b)
        {
            int w = (int)Math.Floor(b + 1e-3f);
            int k = w * 2 + (b - w >= 0.49f ? 1 : 0);
            return k < 0 ? 0 : k > 12 ? 12 : k;
        }
    }

    public enum HudKind : byte { Mph, Kmh, Pass, Buoys, JumpFt, JumpM, BestFt, BestM, Ramp, JumpOf, Ladder, TrickScore, TrickClock, TrickPass, TrickRope, Total, Count }

    /// <summary>Lazy per-value string cache. First use of a value formats it into the scratch char[] and allocates its string ONCE;
    /// every later frame with that value returns the same reference. Keys are clamped into the table (defensive: a NaN / huge float
    /// becomes the last slot, never an exception).</summary>
    public sealed class HudStrings
    {
        // kind table: prefix, suffix, decimals (-1 = half-buoy form), slot count
        static readonly string[] Pre = { "", "", "Pass ", "", "", "", "BEST ", "BEST ", "", "Jump ", "LADDER ", "", "", "P", "", "TOTAL " };
        static readonly string[] Suf = { " mph", " km/h", "", " / 6", " ft", " m", " ft", " m", " m ramp", "/3", "/7", "", " s", "/2", " m", "" };
        static readonly sbyte[] Dec = { 0, 0, 0, -1, 0, 1, 0, 1, 2, 0, 0, 0, 1, 0, 1, 0 };
        static readonly int[] Size = { 400, 640, 100, 13, 1000, 3000, 1000, 3000, 1000, 10, 10, 30000, 1000, 4, 400, 30000 };
        readonly string[][] slots = new string[(int)HudKind.Count][];
        readonly char[] scratch = new char[64];
        readonly string[] suffix = (string[])Suf.Clone();
        public readonly string[] Rope, RopePrize;
        public const string Beat43 = "BEAT 3 @ 43 OFF";
        public int Allocated { get; private set; }

        /// <summary>ropeLabels = SkierSim.ROPE_LABEL ("15 OFF" ...); shown as "15 off" like the r12 HUD. jumpPasses = SkiViewGame.JUMP_PASSES.</summary>
        public HudStrings(string[] ropeLabels, int jumpPasses)
        {
            for (int k = 0; k < slots.Length; k++) slots[k] = new string[Size[k]];
            suffix[(int)HudKind.JumpOf] = "/" + jumpPasses;
            Rope = new string[ropeLabels.Length]; RopePrize = new string[ropeLabels.Length];
            for (int i = 0; i < ropeLabels.Length; i++) { Rope[i] = ropeLabels[i].Replace(" OFF", " off"); RopePrize[i] = Rope[i] + " · WIN A SKI"; }
        }
        public string RopeAt(int i, bool prize) { var a = prize ? RopePrize : Rope; return a[i < 0 ? 0 : i >= a.Length ? a.Length - 1 : i]; }

        public string Get(HudKind kind, int key)
        {
            var arr = slots[(int)kind];
            if (key < 0) key = 0; else if (key >= arr.Length) key = arr.Length - 1;
            var s = arr[key];
            if (s != null) return s;
            int k = (int)kind, p = HudFmt.WriteStr(scratch, 0, Pre[k]);
            if (Dec[k] < 0) { p = HudFmt.WriteInt(scratch, p, key >> 1); if ((key & 1) != 0) { scratch[p++] = '.'; scratch[p++] = '5'; } }
            else p = HudFmt.WriteFixed(scratch, p, key, Dec[k]);
            p = HudFmt.WriteStr(scratch, p, suffix[k]);
            s = new string(scratch, 0, p); arr[key] = s; Allocated++;
            return s;
        }
    }

    public struct HudInput
    {
        public HudMode mode; public HudPhase phase; public bool kmh, prize, inPass, jumpResults, gatesCleared, entryMissed;
        public float runMph, jumpKmh, rampH, jumpDist, jumpBest, passBuoys, trickKmh, trickRopeM, trickClock;
        public int ropeIndex, passes, jumpPassCount, jumpPasses, nextBuoy, trickScore, trickPass, tphase;
    }

    public struct HudOutput
    {
        public string a, b, c, score, clock, buoys;   // pill: a (rope / ramp), b (speed), c (pass / jump / ladder); trick: score + clock
        public byte gate;                              // 1 = gates cleared, 0 = pending
        public byte p0, p1, p2, p3, p4, p5;            // buoy pips: 0 empty, 1 done, 2 half, 3 next
    }

    public static class HudModel
    {
        /// <summary>One top-to-bottom pass: game values -> string refs + pip states. Mirrors r12 Tick19 (SkiViewUI.P19.cs) value for value;
        /// trick splits the r12 "P1/2 · 12.34 · 120" line into c / clock / score so each updates alone (clock at 10 Hz, not 100 Hz).</summary>
        public static void Update(ref HudOutput o, in HudInput i, HudStrings s)
        {
            o.score = o.clock = null;
            if (i.mode == HudMode.Trick)
            {
                o.a = s.Get(HudKind.TrickRope, HudFmt.RoundAway(i.trickRopeM, 1));
                o.b = SpeedKmh(s, i.trickKmh, i.kmh);
                bool live = i.tphase == HudRules.TActive || i.tphase == HudRules.TArmed;
                o.c = i.tphase == HudRules.TResults ? s.Get(HudKind.Total, i.trickScore) : s.Get(HudKind.TrickPass, Math.Max(1, i.trickPass));
                if (live) { o.score = s.Get(HudKind.TrickScore, i.trickScore); o.clock = s.Get(HudKind.TrickClock, HudFmt.RoundAway(i.trickClock, 1)); }
            }
            else if (i.mode == HudMode.Jump)
            {
                o.a = s.Get(HudKind.Ramp, HudFmt.RoundAway(i.rampH, 2));
                o.b = SpeedKmh(s, i.jumpKmh, i.kmh);
                o.c = i.jumpResults
                    ? (i.kmh ? s.Get(HudKind.BestM, HudFmt.RoundAway(i.jumpBest, 1)) : s.Get(HudKind.BestFt, (int)Math.Floor(i.jumpBest / 0.3048f + 0.5f)))
                    : i.jumpDist > 0f
                        ? (i.kmh ? s.Get(HudKind.JumpM, HudFmt.RoundAway(i.jumpDist, 1)) : s.Get(HudKind.JumpFt, HudFmt.RoundAway(i.jumpDist * 3.28084f, 0)))
                        : s.Get(HudKind.JumpOf, Math.Min(i.jumpPasses, i.jumpPassCount + 1));
            }
            else
            {
                bool chal = i.mode == HudMode.Challenge;
                o.a = s.RopeAt(i.ropeIndex, chal && i.prize);
                o.b = SpeedMph(s, i.runMph, i.kmh);
                o.c = !chal ? s.Get(HudKind.Pass, Math.Max(1, i.passes + (i.inPass ? 1 : 0)))
                    : i.ropeIndex == 8 ? HudStrings.Beat43 : s.Get(HudKind.Ladder, i.ropeIndex - 1);
            }
            o.buoys = s.Get(HudKind.Buoys, HudFmt.BuoyKey(i.passBuoys));
            o.gate = (byte)(i.gatesCleared && !i.entryMissed ? 1 : 0);
            o.p0 = Pip(i, 0); o.p1 = Pip(i, 1); o.p2 = Pip(i, 2); o.p3 = Pip(i, 3); o.p4 = Pip(i, 4); o.p5 = Pip(i, 5);
        }
        static byte Pip(in HudInput i, int k)
        {
            float got = i.passBuoys - k;
            return (byte)(got >= 1f ? 1 : got > 0f ? 2 : (i.nextBuoy == k && i.gatesCleared) ? 3 : 0);
        }
        /// <summary>r12 SpeedMph / SpeedKmh (Mathf.RoundToInt, 1.609344).</summary>
        public static string SpeedMph(HudStrings s, float mph, bool kmh) { return kmh ? s.Get(HudKind.Kmh, HudFmt.RoundEven(mph * 1.609344f)) : s.Get(HudKind.Mph, HudFmt.RoundEven(mph)); }
        public static string SpeedKmh(HudStrings s, float kph, bool kmh) { return kmh ? s.Get(HudKind.Kmh, HudFmt.RoundEven(kph)) : s.Get(HudKind.Mph, HudFmt.RoundEven(kph / 1.609344f)); }
    }

    /// <summary>Callout toast: Hidden -> In -> Hold -> Out -> Hidden. Hold lasts while the source text is present (the game's bannerT /
    /// HudCall already time it). A new text restarts In. ReducedMotion: opacity only (offset 0) and shorter fades.
    /// Invariants: 0 &lt;= Alpha &lt;= 1; Shown == null only in Hidden.</summary>
    public struct ToastState
    {
        public const byte Hidden = 0, In = 1, Hold = 2, Out = 3;
        public const float InS = 0.18f, OutS = 0.22f, ReducedS = 0.12f, SlidePx = 14f;
        public byte State; public float T; public string Shown;
        public float Alpha, OffsetY;

        public void Update(string text, float dt, bool reduced)
        {
            bool has = !string.IsNullOrEmpty(text);
            if (has && (State == Hidden || State == Out || !string.Equals(text, Shown))) { Shown = text; State = In; T = 0f; }
            else if (!has && (State == In || State == Hold)) { State = Out; T = 0f; }
            float fin = reduced ? ReducedS : InS, fout = reduced ? ReducedS : OutS;
            if (!(dt >= 0f)) dt = 0f;   // NaN / negative dt (fault): would freeze T at NaN and the toast forever; treat as no time passed
            if (dt > 1f) dt = 1f;
            T += dt;
            if (State == In && T >= fin) { State = Hold; T = 0f; }
            if (State == Out && T >= fout) { State = Hidden; T = 0f; Shown = null; }
            float a = State == In ? T / fin : State == Hold ? 1f : State == Out ? 1f - T / fout : 0f;
            Alpha = a;   // in [0,1] by construction: T in [0, fin) for In, [0, fout) for Out, dt sanitised above
            OffsetY = reduced ? 0f : (1f - Alpha) * -SlidePx;
        }
        /// <summary>Alpha in 1/32 steps: the glue writes style.opacity only when this changes.</summary>
        public int AlphaQ => (int)(Alpha * 32f + 0.5f);
    }

    /// <summary>Layout math in panel px (PanelSettings: Scale With Screen Size, 1920x1080, Expand -> scale = min(sw/1920, sh/1080)).</summary>
    public static class HudLayout
    {
        public const float RefW = 1920f, RefH = 1080f, MaxBandAspect = 2.0f, TouchDp = 44f, MinTouchPx = 48f;
        public static float PanelScale(float sw, float sh) { return Math.Max(1e-4f, Math.Min(sw / RefW, sh / RefH)); }
        /// <summary>dp -> panel px. dpi 0 (WebGL / unknown) counts as 160 (1 dp = 1 px).</summary>
        public static float DpToPanel(float dp, float dpi, float scale) { return dp * (dpi > 0f ? dpi / 160f : 1f) / scale; }
        /// <summary>Touch target: 44 dp, never under 48 panel px.</summary>
        public static float TouchMin(float dpi, float scale) { return Math.Max(MinTouchPx, DpToPanel(TouchDp, dpi, scale)); }
        /// <summary>Legible minimum font: 18 panel px on desktop (18 px at 1080p), 14 dp on phones but never under 20 panel px.</summary>
        public static float MinFont(float dpi, float scale, bool phone) { return phone ? Math.Max(20f, DpToPanel(14f, dpi, scale)) : 18f; }

        public struct Rect { public float x, y, w, h; }
        /// <summary>Content area: the panel minus the safe-area insets, then (ultrawide) a centred band no wider than 2:1 so the score pill
        /// and the pips stay near the player's eye line on 21:9 / 32:9.</summary>
        public static Rect Band(float panelW, float panelH, float l, float t, float r, float b)
        {
            float w = Math.Max(0f, panelW - l - r), h = Math.Max(0f, panelH - t - b);
            float bw = Math.Min(w, h * MaxBandAspect);
            return new Rect { x = l + (w - bw) * 0.5f, y = t, w = bw, h = h };
        }

        public struct MenuRects { public bool rail; public Rect modes, bar; public float item; }
        /// <summary>Title layout. Landscape wider than 3:2 -> left rail of mode buttons; 4:3 / portrait -> mode buttons docked at the bottom.
        /// The secondary bar (athlete / lake / settings ...) is always bottom-docked, inside the safe area.</summary>
        public static MenuRects Menu(float panelW, float panelH, float l, float t, float r, float b, float touch, int modeCount)
        {
            var m = new MenuRects();
            float w = Math.Max(0f, panelW - l - r), h = Math.Max(0f, panelH - t - b);
            float barH = Math.Max(touch, 64f);
            m.bar = new Rect { x = l, y = t + h - barH, w = w, h = barH };
            m.rail = w >= h * 1.5f;
            if (m.rail)
            {
                m.item = Math.Max(touch, 96f);
                float rw = Math.Min(560f, Math.Max(420f, w * 0.28f));
                float rh = modeCount * (m.item + 12f);
                float top = Math.Max(t, t + (h - barH - rh) * 0.5f);
                m.modes = new Rect { x = l, y = top, w = Math.Min(rw, w), h = rh };
            }
            else
            {
                m.item = Math.Max(touch, 88f);
                m.modes = new Rect { x = l, y = m.bar.y - 16f - m.item, w = w, h = m.item };
            }
            return m;
        }
    }

    /// <summary>Visual tokens (packed 0xRRGGBBAA, panel px). Dark frosted pill, white tabular numbers, one cyan water accent.</summary>
    public static class HudTokens
    {
        public const uint Glass = 0x0B141CB8, GlassEdge = 0xFFFFFF29, Text = 0xF5FAFFFF, TextDim = 0xB8C7D1FF, Accent = 0x3FD8F2FF, Focus = 0x7FE9FFFF, Warn = 0xFFB547FF;
        public const float Radius = 18f, PillPadX = 18f, PillPadY = 8f, Gap = 12f, ValueFont = 34f, LabelFont = 20f, ToastFont = 30f, PipSize = 18f, FocusRing = 3f;
        public static float R(uint c) { return ((c >> 24) & 0xFF) / 255f; }
        public static float G(uint c) { return ((c >> 16) & 0xFF) / 255f; }
        public static float B(uint c) { return ((c >> 8) & 0xFF) / 255f; }
        public static float A(uint c) { return (c & 0xFF) / 255f; }
    }
}
#endif
