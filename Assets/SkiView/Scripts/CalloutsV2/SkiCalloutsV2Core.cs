#if SKIVIEW_CALLOUTS_V2
using System;

namespace SkiView.Callouts
{
    // SKI VIEW Pro Tour Pass & Split Callouts v2: pure C# core (no UnityEngine), so every rule runs in the box tests.
    // Data:
    //   Callout       one queued / shown item: kind, priority, tone, hold / ttl / age seconds, 3 string REFERENCES (from CoStrings).
    //   CoSlotState   one screen slot (Banner = upper-centre primary, Chip = upper-right split / trick chip). Max 1 visible per slot,
    //                 fixed 4-entry pending queue (preallocated), state machine Hidden -> In -> Hold -> Out -> Hidden.
    //   CoStrings     integer / content keyed string cache (256-entry ring, events only). A value seen before returns the same reference.
    //   CoDirector    game facts -> callouts: pass progression + PB, buoy-by-buoy PB split deltas (local prefs only), jump distance + PB,
    //                 trick popups with chain coalescing.
    // Cost: Tick() = 2 slot updates (~30 compares, <= 4 queue ages). Events (<= ~1 per second) do <= 256 compares in the cache.
    // Steady state: 0 B per frame. A string value never seen before allocates once, at the event, never per frame.
    // Invariants (asserted by the tests): 0 <= Alpha <= 1; State == Hidden <=> Cur.kind == None; Count in [0, QueueCap];
    // ReducedMotion => Offset == 0.

    /// <summary>Runtime switch. Default ON when compiled (only reached with SKIVIEW_CALLOUTS_V2 defined); env SKIVIEW_CALLOUTS_V2, then
    /// ?callouts= (last wins), the HUD v2 / SkiFeatureFlags order. Unknown values keep the previous value.</summary>
    public static class CalloutsV2Flag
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

    public enum CoKind : byte { None, Pass, Jump, Split, Trick }
    public enum CoTone : byte { Accent, Good, Warn, Neutral }

    /// <summary>Visual tokens, packed 0xRRGGBBAA. Glass / GlassEdge / Text / TextDim / Accent / Warn are the SKIVIEW_HUD_V2 HudTokens values
    /// (equality checked by the pairing test when both cores compile together); Good (emerald) is new. Panel px at 1920x1080.</summary>
    public static class CoTokens
    {
        public const uint Glass = 0x0B141CB8, GlassEdge = 0xFFFFFF29, Text = 0xF5FAFFFF, TextDim = 0xB8C7D1FF, Accent = 0x3FD8F2FF, Warn = 0xFFB547FF, Good = 0x34D399FF;
        public const float Radius = 18f, PadX = 18f, PadY = 8f, BannerFont = 34f, SubFont = 22f, BadgeFont = 22f, ChipFont = 26f;
        public static uint ToneColor(CoTone t) { return t == CoTone.Good ? Good : t == CoTone.Warn ? Warn : t == CoTone.Accent ? Accent : Text; }
        public static float R(uint c) { return ((c >> 24) & 0xFF) / 255f; }
        public static float G(uint c) { return ((c >> 16) & 0xFF) / 255f; }
        public static float B(uint c) { return ((c >> 8) & 0xFF) / 255f; }
        public static float A(uint c) { return (c & 0xFF) / 255f; }
    }

    /// <summary>Placement in panel px inside the safe box (.sv-safe, already notch-inset by SafeAreaRoot). Same 2:1 band rule as HUD v2
    /// (HudLayout.Band) so callouts stay over the HUD column on 21:9 / 32:9. Banner: upper centre. Standalone it sits at 12% (the legacy
    /// call plate is bottom-docked, pips top-left); with HUD v2 on it sits at 25%, under the HUD v2 toast (16%) and the centred pips.
    /// Chip: upper right of the band under the pause button (top 136 px), never over the skier / boat (lower-centre of the frame).</summary>
    public static class CoLayout
    {
        public const float MaxBandAspect = 2.0f, BannerTopStandalone = 0.12f, BannerTopHudV2 = 0.25f, ChipTopPx = 136f, ChipRightPx = 0f;
        public struct Rect { public float x, y, w, h; }
        public static Rect Band(float panelW, float panelH, float l, float t, float r, float b)
        {
            float w = Math.Max(0f, panelW - l - r), h = Math.Max(0f, panelH - t - b);
            float bw = Math.Min(w, h * MaxBandAspect);
            return new Rect { x = l + (w - bw) * 0.5f, y = t, w = bw, h = h };
        }
        public static float BannerTop(float bandH, bool hudV2) { return Math.Max(0f, bandH) * (hudV2 ? BannerTopHudV2 : BannerTopStandalone); }
        /// <summary>Phone floor: 14 dp, never under 20 panel px; desktop 18 px (HUD v2 MinFont rule).</summary>
        public static float Font(float want, float dpi, float scale, bool phone)
        {
            float min = phone ? Math.Max(20f, 14f * (dpi > 0f ? dpi / 160f : 1f) / Math.Max(1e-4f, scale)) : 18f;
            return Math.Max(want, min);
        }
    }

    /// <summary>Number formatting into a preallocated char[]. Pure, positions returned. No string.Format, no ToString.</summary>
    public static class CoFmt
    {
        public const char Minus = '\u2212', Dash = '\u2014', Dot = '\u00B7', Times = '\u00D7';
        public static int Str(char[] b, int p, string s) { for (int i = 0; i < s.Length; i++) b[p++] = s[i]; return p; }
        public static int Int(char[] b, int p, int v)
        {
            if (v < 0) v = 0;
            int start = p;
            do { b[p++] = (char)('0' + v % 10); v /= 10; } while (v > 0);
            for (int i = start, j = p - 1; i < j; i++, j--) { char t = b[i]; b[i] = b[j]; b[j] = t; }
            return p;
        }
        /// <summary>Thousands-grouped non-negative integer: 1180 -> "1,180".</summary>
        public static int Grouped(char[] b, int p, int v)
        {
            if (v < 0) v = 0;
            if (v < 1000) return Int(b, p, v);
            p = Grouped(b, p, v / 1000); b[p++] = ',';
            int r = v % 1000; b[p++] = (char)('0' + r / 100); b[p++] = (char)('0' + r / 10 % 10); b[p++] = (char)('0' + r % 10);
            return p;
        }
        /// <summary>scaled / 10^dec with exactly dec decimals (dec 1 or 2).</summary>
        public static int Fixed(char[] b, int p, int scaled, int dec)
        {
            if (scaled < 0) scaled = 0;
            int pow = dec == 2 ? 100 : 10;
            p = Int(b, p, scaled / pow); b[p++] = '.';
            int f = scaled % pow;
            if (dec == 2) b[p++] = (char)('0' + f / 10);
            b[p++] = (char)('0' + f % 10);
            return p;
        }
        /// <summary>Half-buoy key, SkierSim.Fmt rule (1e-3 floor, 0.49 half threshold), clamped to 0..12 (6 buoys).</summary>
        public static int BuoyKey(float b)
        {
            if (!(b > 0f)) return 0;
            int w = (int)Math.Floor(b + 1e-3f);
            int k = w * 2 + (b - w >= 0.49f ? 1 : 0);
            return k > 12 ? 12 : k;
        }
        /// <summary>Metres -> whole feet, the game's jump banner rule floor(m / 0.3048 + 0.5). NaN / negative -> 0, capped at 9999.</summary>
        public static int Feet(float m) { if (!(m > 0f)) return 0; double f = Math.Floor(m / 0.3048 + 0.5); return f > 9999 ? 9999 : (int)f; }
        /// <summary>Metres -> decimetres, half away from zero. NaN / negative -> 0, capped at 9999 (999.9 m).</summary>
        public static int Decimetres(float m) { if (!(m > 0f)) return 0; double d = Math.Round(m * 10.0, MidpointRounding.AwayFromZero); return d > 9999 ? 9999 : (int)d; }
        /// <summary>Seconds -> centiseconds, half away from zero, clamped to +-999 (9.99 s). NaN -> 0.</summary>
        public static int Centis(float s)
        {
            if (float.IsNaN(s)) return 0;
            double c = Math.Round(s * 100.0, MidpointRounding.AwayFromZero);
            return c > 999 ? 999 : c < -999 ? -999 : (int)c;
        }
    }

    /// <summary>One callout. Strings are references from CoStrings (never built per frame).</summary>
    public struct Callout
    {
        public CoKind kind; public byte prio; public CoTone tone;
        public float hold, ttl, age;
        public string line1, line2, badge;
    }

    /// <summary>Content-keyed string cache: (form, k1, k2, s) -> string. 256-entry ring, linear probe (events only, never per frame).
    /// First use of a key formats into the scratch char[] and allocates the string once; later uses return the same reference.</summary>
    public sealed class CoStrings
    {
        public const byte PassLine = 1, PassSub = 2, JumpLine = 3, JumpPb = 4, Split = 5, TrickOne = 6, TrickChain = 7;
        public const int Cap = 256;
        public const string NewPb = "NEW PB", PbPace = "PB PACE";
        readonly byte[] form = new byte[Cap]; readonly int[] k1 = new int[Cap], k2 = new int[Cap];
        readonly string[] ks = new string[Cap], val = new string[Cap];
        readonly char[] sc = new char[96];
        int next;
        public readonly string[] Rope;
        public int Allocated { get; private set; }

        /// <summary>ropeLabels = SkierSim.ROPE_LABEL ("15 OFF" .. "43 OFF"), shown as "15 off" like the r12 / HUD v2 HUD.</summary>
        public CoStrings(string[] ropeLabels)
        {
            Rope = new string[ropeLabels.Length];
            for (int i = 0; i < ropeLabels.Length; i++) Rope[i] = ropeLabels[i].Replace(" OFF", " off");
        }
        public string RopeAt(int i) { return Rope[i < 0 ? 0 : i >= Rope.Length ? Rope.Length - 1 : i]; }

        public string Get(byte f, int a, int b, string s)
        {
            for (int i = 0; i < Cap; i++)
                if (form[i] == f && k1[i] == a && k2[i] == b && string.Equals(ks[i], s)) return val[i];
            int n = Build(f, a, b, s);
            string v = new string(sc, 0, n);
            int slot = next; next = (next + 1) & (Cap - 1);
            form[slot] = f; k1[slot] = a; k2[slot] = b; ks[slot] = s; val[slot] = v; Allocated++;
            return v;
        }

        int Build(byte f, int a, int b, string s)
        {
            int p = 0;
            switch (f)
            {
                case PassLine:   // a = rope index, b = -1 clean, else half-buoy key: "38 off — Clean Pass!" / "38 off — 4.5 buoys"
                    p = CoFmt.Str(sc, p, RopeAt(a)); sc[p++] = ' '; sc[p++] = CoFmt.Dash; sc[p++] = ' ';
                    if (b < 0) return CoFmt.Str(sc, p, "Clean Pass!");
                    p = CoFmt.Int(sc, p, b >> 1); if ((b & 1) != 0) { sc[p++] = '.'; sc[p++] = '5'; }
                    return CoFmt.Str(sc, p, b == 2 ? " buoy" : " buoys");
                case PassSub:    // a = speed (whole mph or km/h), b = next rope | 16 if km/h: "36 mph · Next: 39.5 off"
                    p = CoFmt.Int(sc, p, a); p = CoFmt.Str(sc, p, (b & 16) != 0 ? " km/h " : " mph "); sc[p++] = CoFmt.Dot;
                    p = CoFmt.Str(sc, p, " Next: "); return CoFmt.Str(sc, p, RopeAt(b & 15));
                case JumpLine:   // a = decimetres, b = 1 metric first: "214 ft · 65.2 m" / "65.2 m · 214 ft"
                {
                    int ft = CoFmt.Feet(a / 10f);
                    if (b != 0) { p = CoFmt.Fixed(sc, p, a, 1); p = CoFmt.Str(sc, p, " m "); sc[p++] = CoFmt.Dot; sc[p++] = ' '; p = CoFmt.Int(sc, p, ft); return CoFmt.Str(sc, p, " ft"); }
                    p = CoFmt.Int(sc, p, ft); p = CoFmt.Str(sc, p, " ft "); sc[p++] = CoFmt.Dot; sc[p++] = ' '; p = CoFmt.Fixed(sc, p, a, 1); return CoFmt.Str(sc, p, " m");
                }
                case JumpPb:     // a = delta (ft, or dm when b = 1): "NEW PB +6 ft" / "NEW PB +1.8 m"
                    p = CoFmt.Str(sc, p, "NEW PB +");
                    if (b != 0) { p = CoFmt.Fixed(sc, p, a, 1); return CoFmt.Str(sc, p, " m"); }
                    p = CoFmt.Int(sc, p, a); return CoFmt.Str(sc, p, " ft");
                case Split:      // a = buoy 1..6, b = centiseconds (+ behind): "B3  −0.14 s" / "B3  +0.09 s" / "B3  PB PACE"
                    sc[p++] = 'B'; p = CoFmt.Int(sc, p, a); sc[p++] = ' '; sc[p++] = ' ';
                    if (b >= -1 && b <= 1) return CoFmt.Str(sc, p, PbPace);
                    sc[p++] = b < 0 ? CoFmt.Minus : '+'; p = CoFmt.Fixed(sc, p, b < 0 ? -b : b, 2); return CoFmt.Str(sc, p, " s");
                case TrickOne:   // s = trick code, a = points: "WBB  +330"
                    p = CoFmt.Str(sc, p, s ?? "TRICK"); sc[p++] = ' '; sc[p++] = ' '; sc[p++] = '+'; return CoFmt.Grouped(sc, p, a);
                default:         // TrickChain: a = count, b = total: "3× CHAIN  +1,180"
                    p = CoFmt.Int(sc, p, a); sc[p++] = CoFmt.Times; p = CoFmt.Str(sc, p, " CHAIN  +"); return CoFmt.Grouped(sc, p, b);
            }
        }
    }

    /// <summary>One screen slot: max 1 visible callout + a fixed 4-entry pending queue.
    /// Push rules: same kind visible (In / Hold) -> replace in place (coalesce, hold restarts, no new slide); slot hidden -> show now;
    /// higher priority -> queue it and fade the current one out early; otherwise queue. Full queue sheds the lowest-priority, oldest entry
    /// (or the newcomer if it ranks lower). Queued entries older than their ttl are dropped (a stale split is noise).
    /// ReducedMotion: opacity only (Offset 0) and 0.12 s fades.</summary>
    public sealed class CoSlotState
    {
        public const byte Hidden = 0, In = 1, Hold = 2, Out = 3;
        public const int QueueCap = 4;
        public const float InS = 0.18f, OutS = 0.22f, ReducedS = 0.12f;
        public readonly float SlideX, SlideY;
        public byte State; public float T; public Callout Cur;
        public float Alpha, OffsetX, OffsetY;
        public int Count, Dropped, Shown;
        readonly Callout[] q = new Callout[QueueCap];
        bool reduced;

        public CoSlotState(float slideX, float slideY) { SlideX = slideX; SlideY = slideY; }
        public Callout Queued(int i) { return q[i]; }
        public int AlphaQ => (int)(Alpha * 32f + 0.5f);
        public bool Live => State == In || State == Hold;

        public void Push(in Callout c)
        {
            if (c.kind == CoKind.None) return;
            if (Live && Cur.kind == c.kind) { Cur = c; if (State == Hold) T = 0f; return; }
            if (State == Hidden) { Start(c); return; }
            if (Live && c.prio > Cur.prio)
            {   // early fade-out from the current alpha: invert the ease-out cubic (alpha = 1 - (1 - x)^3, x = 1 - T / fout)
                float a = Alpha < 0f ? 0f : Alpha > 1f ? 1f : Alpha;
                State = Out; T = (float)Math.Pow(1.0 - a, 1.0 / 3.0) * (reduced ? ReducedS : OutS);
            }
            Enqueue(c);
        }

        void Enqueue(in Callout c)
        {
            if (Count < QueueCap) { q[Count++] = c; return; }
            int lo = 0;
            for (int i = 1; i < Count; i++) if (q[i].prio < q[lo].prio) lo = i;
            Dropped++;
            if (c.prio < q[lo].prio) return;
            for (int i = lo; i < Count - 1; i++) q[i] = q[i + 1];
            q[Count - 1] = c;
        }

        void Start(in Callout c) { Cur = c; State = In; T = 0f; Shown++; }

        public void Clear() { State = Hidden; T = 0f; Cur = default; Count = 0; Alpha = 0f; OffsetX = OffsetY = 0f; }

        public void Update(float dt, bool reducedMotion)
        {
            reduced = reducedMotion;
            if (!(dt >= 0f)) dt = 0f;   // NaN / negative dt: no time passes (never freezes T at NaN)
            if (dt > 1f) dt = 1f;
            int w = 0;
            for (int i = 0; i < Count; i++) { q[i].age += dt; if (q[i].age <= q[i].ttl) q[w++] = q[i]; else Dropped++; }
            for (int i = w; i < Count; i++) q[i] = default;
            Count = w;
            float fin = reduced ? ReducedS : InS, fout = reduced ? ReducedS : OutS;
            T += dt;
            if (State == In && T >= fin) { State = Hold; T = 0f; }
            if (State == Hold && T >= Cur.hold) { State = Out; T = 0f; }
            if (State == Out && T >= fout) { State = Hidden; T = 0f; Cur = default; }
            if (State == Hidden && Count > 0) Start(Pop());
            float x = State == In ? T / fin : State == Hold ? 1f : State == Out ? 1f - T / fout : 0f;
            x = x < 0f ? 0f : x > 1f ? 1f : x;
            float e = 1f - (1f - x) * (1f - x) * (1f - x);   // ease-out cubic on the way in, mirrored on the way out
            Alpha = e;   // Hidden -> x = 0 -> e = 0
            float off = reduced ? 0f : 1f - e;
            OffsetX = off * SlideX; OffsetY = off * SlideY;
        }

        Callout Pop()
        {
            int hi = 0;
            for (int i = 1; i < Count; i++) if (q[i].prio > q[hi].prio) hi = i;   // highest priority, FIFO among equals
            Callout c = q[hi];
            for (int i = hi; i < Count - 1; i++) q[i] = q[i + 1];
            q[--Count] = default;
            return c;
        }
    }

    /// <summary>Local key/value store (Unity glue: PlayerPrefs). Get returns null when missing. Either call may throw; the director survives.</summary>
    public interface ICoPrefs { string Get(string key); void Set(string key, string value); }

    /// <summary>Slalom pass end facts, read from the game by the glue (read-only).</summary>
    public struct CoPassEnd
    {
        public int rope, nextRope, speed; public float buoys; public bool clean, kmh, assisted;
    }

    public sealed class CoDirector
    {
        public const byte PrioTrick = 1, PrioSplit = 2, PrioPass = 3, PrioJump = 3;
        public const float HoldPass = 3.0f, HoldJump = 3.2f, HoldSplit = 1.1f, HoldTrick = 1.4f, TtlBanner = 2.5f, TtlSplit = 0.5f, TtlTrick = 0.8f;
                public const int MaxSplitMs = 60000;
        public const string KeyRoot = "skiview.co2.";
        public readonly CoSlotState Banner = new CoSlotState(0f, -14f), Chip = new CoSlotState(18f, 0f);
        public readonly CoStrings Str;
        readonly ICoPrefs prefs;
        // splits: cumulative ms from ball 1 (B1 = 0) on the live pass and the stored PB pass
        readonly int[] live = new int[6], pb = new int[6];
        int liveN, pbN; float t0; bool passOpen, fell;
        string splitKey, passKey, lake = "x";
        int keySpeed = -1, keyRope = -1;
        // trick chain
        int chainN, chainPts;
        public float Now;
        public int PrefErrors;

        public CoDirector(string[] ropeLabels, ICoPrefs store) { Str = new CoStrings(ropeLabels); prefs = store; }

        public int LiveSplits => liveN;
        public int PbSplits => pbN;
        public int PbSplitMs(int i) { return pb[i]; }

        /// <summary>Lake id -> key-safe [a-z0-9_-], max 24 chars; anything else -> "x". Cold path (pass / jump start).</summary>
        public static string SafeLake(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 24) return "x";
            for (int i = 0; i < id.Length; i++) { char c = id[i]; if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')) return "x"; }
            return id;
        }

        public void SetLake(string id) { string s = SafeLake(id); if (s != lake) { lake = s; keySpeed = keyRope = -1; } }

        /// <summary>Slalom pass entered (mode -> Pass). speedKey = whole mph of the run. Loads the PB splits for (lake, speed, rope).</summary>
        public void BeginPass(int speedKey, int rope)
        {
            if (speedKey != keySpeed || rope != keyRope)
            {
                keySpeed = speedKey; keyRope = rope;
                splitKey = KeyRoot + "split." + lake + "." + speedKey + "." + rope;
                passKey = KeyRoot + "pass." + lake + "." + speedKey;
            }
            pbN = DecodeSplits(Read(splitKey), pb);
            liveN = 0; passOpen = true; fell = false;
        }

        /// <summary>BallPass event (SkiViewEvents, fixed-step sim time). Balls must arrive in order 0..5. ghostBehindS = SkiGhostDriver delta
        /// (+ = behind the ghost) or NaN when no ghost. Chip from B2 on: local PB split first, else the ghost delta.</summary>
        public void OnBall(int index, float simT, float ghostBehindS)
        {
            if (!passOpen || index != liveN || index < 0 || index > 5 || float.IsNaN(simT)) return;
            if (index == 0) t0 = simT;
            double ms = Math.Round((simT - t0) * 1000.0);
            int m = ms < 0 ? 0 : ms > MaxSplitMs ? MaxSplitMs : (int)ms;
            if (index > 0 && m < live[index - 1]) m = live[index - 1];
            live[index] = m; liveN++;
            if (index == 0) return;
            int cs;
            if (index < pbN) { double d = Math.Round((m - pb[index]) / 10.0, MidpointRounding.AwayFromZero); cs = d > 999 ? 999 : d < -999 ? -999 : (int)d; }
            else if (!float.IsNaN(ghostBehindS)) cs = CoFmt.Centis(ghostBehindS);
            else return;
            var c = new Callout { kind = CoKind.Split, prio = PrioSplit, hold = HoldSplit, ttl = TtlSplit,
                tone = cs >= -1 && cs <= 1 ? CoTone.Accent : cs < 0 ? CoTone.Good : CoTone.Warn,
                line1 = Str.Get(CoStrings.Split, index + 1, cs, null) };
            Chip.Push(c);
        }

        /// <summary>Fall: everything on screen and queued clears at once; this pass will only call out a new PB.</summary>
        public void OnFall() { fell = true; Banner.Clear(); Chip.Clear(); chainN = 0; }

        /// <summary>Menu / restart / scene change: clear everything, forget the open pass.</summary>
        public void Clear() { Banner.Clear(); Chip.Clear(); passOpen = false; fell = false; chainN = 0; liveN = 0; }

        /// <summary>Slalom pass end (EndPass ran). Returns true when it was a new local PB.</summary>
        public bool EndPass(in CoPassEnd e)
        {
            passOpen = false;
            int bk = CoFmt.BuoyKey(e.buoys);
            int rope = e.rope < 0 ? 0 : e.rope > 15 ? 15 : e.rope;
            int score = rope * 12 + bk;   // half buoys: 6 buoys per rope step
            bool pbNew = false;
            if (!e.assisted && passKey != null)
            {
                int prev = ParseInt(Read(passKey));
                if (score > 0 && score > prev) { pbNew = prev >= 0; Write(passKey, score.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
                if (liveN >= 2 && (liveN > pbN || (liveN == pbN && live[liveN - 1] < pb[pbN - 1])))
                {
                    Write(splitKey, EncodeSplits(live, liveN));
                    Array.Copy(live, pb, liveN); pbN = liveN;
                }
            }
            if (fell && !pbNew) return false;
            bool clean = e.clean && bk >= 12;
            int next = e.nextRope < 0 ? 0 : e.nextRope > 15 ? 15 : e.nextRope;
            var c = new Callout { kind = CoKind.Pass, prio = PrioPass, hold = HoldPass, ttl = TtlBanner,
                tone = pbNew ? CoTone.Good : clean ? CoTone.Accent : CoTone.Neutral,
                line1 = Str.Get(CoStrings.PassLine, rope, clean ? -1 : bk, null),
                line2 = Str.Get(CoStrings.PassSub, e.speed < 0 ? 0 : e.speed, next | (e.kmh ? 16 : 0), null),
                badge = pbNew ? CoStrings.NewPb : null };
            Banner.Push(c);
            return pbNew;
        }

        /// <summary>Jump pass registered. Only SCORED passes with a distance call out. PB per (lake, boat km/h, ramp cm), in decimetres.
        /// Returns true when it was a new local PB (the first ever jump at a key stores silently).</summary>
        public bool OnJump(float distM, bool scored, bool assisted, bool kmh, int boatKmh, int rampCm)
        {
            int dm = CoFmt.Decimetres(distM);
            if (!scored || dm <= 0) return false;
            bool pbNew = false; string badge = null;
            if (!assisted)
            {
                string key = KeyRoot + "jump." + lake + "." + boatKmh + "." + rampCm;
                int prev = ParseInt(Read(key));
                if (dm > prev)
                {
                    Write(key, dm.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    if (prev > 0)
                    {
                        pbNew = true;
                        int d = kmh ? dm - prev : CoFmt.Feet(dm / 10f) - CoFmt.Feet(prev / 10f);
                        badge = d > 0 ? Str.Get(CoStrings.JumpPb, d, kmh ? 1 : 0, null) : CoStrings.NewPb;
                    }
                }
            }
            var c = new Callout { kind = CoKind.Jump, prio = PrioJump, hold = HoldJump, ttl = TtlBanner, tone = pbNew ? CoTone.Good : CoTone.Accent,
                line1 = Str.Get(CoStrings.JumpLine, dm, kmh ? 1 : 0, null), badge = badge };
            Banner.Push(c);
            return pbNew;
        }

        /// <summary>Credited trick. While the trick chip is still up (In / Hold: 0.18 s + 1.4 s, restarted by each trick), it coalesces into
        /// "N× CHAIN  +total" in place instead of stacking.</summary>
        public void OnTrick(string code, int pts)
        {
            if (pts < 0) pts = 0;
            bool chain = Chip.Live && Chip.Cur.kind == CoKind.Trick;   // the chip's own life is the chain window
            if (chain) { chainN++; chainPts = Math.Min(chainPts + pts, 9999999); } else { chainN = 1; chainPts = pts; }
                        var c = new Callout { kind = CoKind.Trick, prio = PrioTrick, hold = HoldTrick, ttl = TtlTrick, tone = chainN > 1 ? CoTone.Good : CoTone.Accent,
                line1 = chainN > 1 ? Str.Get(CoStrings.TrickChain, chainN, chainPts, null) : Str.Get(CoStrings.TrickOne, pts, 0, code) };
            Chip.Push(c);
        }

        /// <summary>Once per rendered frame. Allocation-free.</summary>
        public void Tick(float dt, bool reduced)
        {
            if (dt >= 0f && dt <= 1f) Now += dt;
            Banner.Update(dt, reduced); Chip.Update(dt, reduced);
        }

        // ---- persistence (cold: pass start / end, jump end) ----
        string Read(string key)
        {
            if (prefs == null || key == null) return null;
            try { return prefs.Get(key); } catch (Exception) { PrefErrors++; return null; }
        }
        void Write(string key, string v)
        {
            if (prefs == null) return;
            try { prefs.Set(key, v); } catch (Exception) { PrefErrors++; }
        }

        /// <summary>Non-negative decimal int, max 9 digits; anything else (null, sign, junk, overflow) -> -1.</summary>
        public static int ParseInt(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 9) return -1;
            int v = 0;
            for (int i = 0; i < s.Length; i++) { char c = s[i]; if (c < '0' || c > '9') return -1; v = v * 10 + (c - '0'); }
            return v;
        }

        /// <summary>"1|n|ms1,ms2,.." (B1 = 0 is implicit). n in 2..6, values non-decreasing, each in 0..MaxSplitMs. Anything else -> 0 (no PB).</summary>
        public static int DecodeSplits(string s, int[] dst)
        {
            if (s == null || s.Length < 5 || s[0] != '1' || s[1] != '|' || s[3] != '|') return 0;
            int n = s[2] - '0';
            if (n < 2 || n > 6) return 0;
            int p = 4, prev = 0; dst[0] = 0;
            for (int i = 1; i < n; i++)
            {
                int v = 0, digits = 0;
                while (p < s.Length && s[p] >= '0' && s[p] <= '9') { if (++digits > 5) return 0; v = v * 10 + (s[p++] - '0'); }
                if (digits == 0 || v < prev || v > MaxSplitMs) return 0;
                if (i < n - 1) { if (p >= s.Length || s[p] != ',') return 0; p++; }
                dst[i] = v; prev = v;
            }
            return p == s.Length ? n : 0;
        }

        public static string EncodeSplits(int[] ms, int n)
        {
            var b = new char[4 + 6 * 6]; b[0] = '1'; b[1] = '|'; b[2] = (char)('0' + n); b[3] = '|';
            int p = 4;
            for (int i = 1; i < n; i++) { if (i > 1) b[p++] = ','; p = CoFmt.Int(b, p, ms[i]); }
            return new string(b, 0, p);
        }
    }
}
#endif
