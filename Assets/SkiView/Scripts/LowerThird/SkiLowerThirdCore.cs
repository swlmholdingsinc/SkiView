#if SKIVIEW_LOWER_THIRD
using System;

namespace SkiView.LowerThird
{
    /// <summary>Wave 4 B2 Live Pro Tour Lower-Third, pure C# (no UnityEngine). Compile define SKIVIEW_LOWER_THIRD (OFF by default);
    /// runtime: env SKIVIEW_LOWER_THIRD then ?lowerthird= / -lowerthird (SkiViewArgs), last one set wins, default on when compiled.</summary>
    public static class LtFlag
    {
        public static bool Apply(bool v, string s)
        {
            if (string.IsNullOrEmpty(s)) return v;
            s = s.Trim();
            if (s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
            if (s == "1" || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
            return v;
        }
        public static bool Resolve(string env, string arg) { return Apply(Apply(true, env), arg); }
        /// <summary>?lt_side=right|left (W3-09 left-handed HUD flip until W3-09 exposes its own switch). Unknown keeps v.</summary>
        public static bool Side(bool right, string s)
        {
            if (string.IsNullOrEmpty(s)) return right;
            s = s.Trim();
            if (string.Equals(s, "right", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "r", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "left", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "l", StringComparison.OrdinalIgnoreCase)) return false;
            return right;
        }
    }

    /// <summary>Tokens: HUD v2 HudTokens copies (asserted equal by the paired test build) plus Mamta's B2 broadcast colours.</summary>
    public static class LtTokens
    {
        public const uint Glass = 0x0B141CB8, GlassEdge = 0xFFFFFF29, Text = 0xF5FAFFFF, TextDim = 0xB8C7D1FF, Accent = 0x3FD8F2FF, Warn = 0xFFB547FF;
        public const uint Gold = 0xFFC83DFF;            // Pro Tour gold (6/6, accent bar)
        public const uint Emerald = 0x2ECC71FF;         // full buoy / BEAT!
        public const uint Amber = 0xF5B041FF;           // half buoy
        public const uint SegOutline = 0xFFFFFF2E;      // rgba(255,255,255,0.18) not yet reached
        public const uint SegMissed = 0xFFFFFF14;       // rgba(255,255,255,0.08) missed
        public const float Radius = 18f, PillPadX = 18f, PillPadY = 8f, Gap = 12f;
        public const float NameFont = 26f, PillFont = 21f, ReadFont = 24f, ChipFont = 20f, MarkFont = 14f, SegW = 34f, SegH = 20f, SegGap = 6f, BarW = 6f;
        public static float R(uint c) { return ((c >> 24) & 0xFF) / 255f; }
        public static float G(uint c) { return ((c >> 16) & 0xFF) / 255f; }
        public static float B(uint c) { return ((c >> 8) & 0xFF) / 255f; }
        public static float A(uint c) { return (c & 0xFF) / 255f; }
    }

    /// <summary>Layout (1920x1080 reference panel, inside the HUD .sv-safe box). Bottom-left by default:
    /// bottom 76 px clears the desktop key strip (bottom 8, ~58 tall) and the phone steer hints (bottom 8, ~40 tall); max width 500 px keeps it
    /// left of the centred jump bar (safe-x >= 520 at 16:9) and the call / coach lines. Trick: lifted above the bottom-docked Trick Deck.
    /// Right flip (left-handed HUD): right 152 px clears the 144 px CAM hit box, same as .sv-steer-hint--right.</summary>
    public static class LtLayout
    {
        public const float RefW = 1920f, RefH = 1080f, MaxBandAspect = 2.0f;
        public const float BaseBottom = 76f, DeckGap = 12f, DeckBottom = 18f, MaxW = 500f, FlipRight = 152f, ChipGap = 8f;
        public struct Rect { public float x, y, w, h; }
        public static Rect Band(float panelW, float panelH)
        {
            float w = Math.Max(0f, panelW), h = Math.Max(0f, panelH);
            float bw = Math.Min(w, h * MaxBandAspect);
            return new Rect { x = (w - bw) * 0.5f, y = 0f, w = bw, h = h };
        }
        public static float PanelScale(float sw, float sh) { return Math.Max(1e-4f, Math.Min(sw / RefW, sh / RefH)); }
        public static float DpToPanel(float dp, float dpi, float scale) { return dp * (dpi > 0f ? dpi / 160f : 1f) / scale; }
        public static float MinFont(float dpi, float scale, bool phone) { return phone ? Math.Max(20f, DpToPanel(14f, dpi, scale)) : 18f; }
        public static float Font(float want, float dpi, float scale, bool phone) { float min = MinFont(dpi, scale, phone); return Math.Max(want, min); }
        /// <summary>Bottom offset: base, or above the Trick Deck when it is showing (deckH = its laid-out height, 0 when hidden).</summary>
        public static float Bottom(byte disc, float deckH)
        {
            if (disc != LtDisc.Trick || !(deckH > 0f)) return BaseBottom;
            return Math.Max(BaseBottom, DeckBottom + deckH + DeckGap);
        }
        /// <summary>Horizontal anchor inside the band: left edge offset (left side) or right edge offset (flipped).</summary>
        public static float Side(bool right, Rect band, float panelW) { return right ? Math.Max(0f, panelW - (band.x + band.w)) + FlipRight : band.x; }
    }

    public static class LtDisc { public const byte None = 0, Slalom = 1, Jump = 2, Trick = 3; }
    /// <summary>Buoy segment states (2 bits) plus flags; the overlay caches the whole byte per segment.</summary>
    public static class LtSeg { public const byte NotReached = 0, Half = 1, Full = 2, Missed = 3, Contrast = 4, Clean = 8; }
    public enum LtTargetKind : byte { None, Leader, CutLine, Target }

    /// <summary>Per-frame read-only snapshot (game fields filled by SkiViewGame.LowerThirdRead; menu / reduced / prefs by the overlay). Plain data.</summary>
    public struct LtLive
    {
        public int mode;                // SkiViewGame.Mode { Turn, Pass, Fallen, DeepStart, Jump, Sink, Trick }
        public bool jump, trick, hasSim, entryMissed, menu, kmh, contrast;
        public int ropeIndex; public float passBuoys, runMph;
        public int jumpPassCount; public float jumpBest, rampH, jumpKmh; public bool jumpResults;
        public int tphase, trickPass, trickScore; public float trickClock, trickRopeM, trickKmh; public bool back;
    }

    /// <summary>Optional leader-to-beat target (Season stop / finals, Rival ghost, Daily). Nothing in r12 sets it, so the chip stays hidden
    /// unless a later pack calls Set or a dev passes ?lt_target=L:4@41. Cold API: call on target change, never per frame.</summary>
    public static class LtTarget
    {
        public static LtTargetKind Kind { get; private set; }
        public static int Halves { get; private set; }      // target buoys x2 (0..12)
        public static int Rope { get; private set; }        // ROPE_LABEL index
        public static int Version { get; private set; }
        public static void Set(LtTargetKind kind, float buoys, int ropeIndex)
        {
            Kind = kind; Halves = LtCore.HalvesOf(buoys); Rope = ropeIndex < 0 ? 0 : ropeIndex; Version++;
        }
        public static void Clear() { Kind = LtTargetKind.None; Halves = 0; Rope = 0; Version++; }

        /// <summary>Parse "[L:|C:|T:]buoys@rope" (rope = number in ROPE_LABEL, e.g. "41" or "39.5"). False on anything malformed.</summary>
        public static bool TryParse(string s, string[] ropeLabels, out LtTargetKind kind, out int halves, out int rope)
        {
            kind = LtTargetKind.None; halves = 0; rope = -1;
            if (string.IsNullOrEmpty(s) || ropeLabels == null || s.Length > 24) return false;
            s = s.Trim(); kind = LtTargetKind.Target;
            if (s.Length > 2 && s[1] == ':')
            {
                char k = char.ToUpperInvariant(s[0]);
                if (k == 'L') kind = LtTargetKind.Leader; else if (k == 'C') kind = LtTargetKind.CutLine; else if (k == 'T') kind = LtTargetKind.Target; else return false;
                s = s.Substring(2);
            }
            int at = s.IndexOf('@'); if (at <= 0 || at >= s.Length - 1 || s.IndexOf('@', at + 1) >= 0) return false;
            string b = s.Substring(0, at), r = s.Substring(at + 1);
            int whole = 0, i = 0; bool any = false;
            for (; i < b.Length && b[i] >= '0' && b[i] <= '9'; i++) { whole = whole * 10 + (b[i] - '0'); any = true; if (whole > 6) return false; }
            if (!any) return false;
            int h = whole * 2;
            if (i < b.Length)
            {
                if (b[i] != '.' || i + 2 != b.Length) return false;
                char f = b[i + 1]; if (f == '5') h++; else if (f != '0') return false;
            }
            if (h > 12) return false;
            string want = r + " OFF";
            for (int k = 0; k < ropeLabels.Length; k++) if (string.Equals(ropeLabels[k], want, StringComparison.Ordinal)) { rope = k; break; }
            if (rope < 0) return false;
            halves = h; return true;
        }
    }

    /// <summary>B2 state machine. One Tick per rendered frame, top to bottom; every output string is a cached reference (0 B steady state).
    /// State: seenPass (slalom stays up through Turn until the next pass), pulseT (6/6 flash), event memos (jump line, ramp, trick rope, points).
    /// Invariants: Halves in 0..12; Seg[i] low 2 bits in 0..3; 0 &lt;= Pulse &lt;= 1; Pulse == 0 when reduced; Visible implies Disc != None;
    /// nothing visible with a menu open; chip only in slalom with a target.</summary>
    public sealed class LtCore
    {
        public const float PulseS = 0.35f;                                   // Mamta: 6/6 gold flash
        public const int ModeTurn = 0, ModePass = 1, ModeFallen = 2, ModeDeepStart = 3, ModeJump = 4, ModeSink = 5, ModeTrick = 6;
        public const int TArmed = 1, TActive = 2, TPassDone = 3;
        public const int MaxSpeed = 160, MaxClockTenths = 300, JumpPasses = 3, TrickPasses = 2;
        public const string Fwd = "FWD", Back = "BACK", NoBest = "\u2014";
        public static readonly string[] Marks = { "\u00B7", "\u00BD", "\u2713", "\u00D7" };   // contrast marks: dot, half, check, x

        public bool Visible { get; private set; }
        public byte Disc { get; private set; }
        public bool HidePips { get; private set; }        // hide the legacy / HUD v2 buoy pips (zero duplication)
        public int Halves { get; private set; }
        public bool Clean { get; private set; }
        public float Pulse { get; private set; }
        public string RopeText { get; private set; }
        public string SpeedText { get; private set; }
        public string ReadText { get; private set; }      // slalom "3.5 BUOYS" / jump "PASS 2/3 · BEST 62.4 m (205 ft)" / trick "PASS 1/2"
        public string ClockText { get; private set; }     // trick "14.2 s"
        public string PtsText { get; private set; }       // trick "1,420 PTS"
        public string StanceText { get; private set; }    // trick FWD / BACK
        public bool ChipOn { get; private set; }
        public bool ChipBeat { get; private set; }
        public string ChipText { get; private set; }
        public readonly byte[] Seg = new byte[6];
        public int Misses { get; private set; }           // strings built since construction (events only)

        readonly string[] buoyStr = new string[13], ropeStr, mphStr = new string[MaxSpeed + 1], kmhStr = new string[MaxSpeed + 1];
        readonly string[] clockStr = new string[MaxClockTenths + 1], passStr = new string[TrickPasses + 1];
        readonly string[] ropeLabels; readonly char[] buf = new char[48];
        bool seenPass, wasClean; float pulseT;
        int jKey = int.MinValue, rKey = int.MinValue, tKey = int.MinValue, pKey = int.MinValue, chipVer = -1;
        string jStr, rStr, tStr, pStr, chipStr, chipBeatStr;

        public LtCore(string[] ropeLabels, float[] ropeM)
        {
            this.ropeLabels = ropeLabels ?? new string[0];
            int n = this.ropeLabels.Length; ropeStr = new string[Math.Max(1, n)];
            for (int i = 0; i < n; i++) { float m = ropeM != null && i < ropeM.Length ? ropeM[i] : 0f; ropeStr[i] = this.ropeLabels[i] + " \u00B7 " + Fixed(m, 2) + " m"; }
            if (n == 0) ropeStr[0] = "";
            for (int h = 0; h <= 12; h++) buoyStr[h] = h == 12 ? "6.0 \u00B7 PASS CLEAR" : (h / 2) + (h % 2 == 1 ? ".5" : ".0") + " BUOYS";
            for (int v = 0; v <= MaxSpeed; v++) { mphStr[v] = v + " MPH"; kmhStr[v] = v + " KM/H"; }
            for (int t = 0; t <= MaxClockTenths; t++) clockStr[t] = (t / 10) + "." + (t % 10) + " s";
            for (int p = 0; p <= TrickPasses; p++) passStr[p] = "PASS " + Math.Max(1, p) + "/" + TrickPasses;
        }

        public void Reset() { seenPass = false; wasClean = false; pulseT = 0f; Visible = HidePips = ChipOn = false; Pulse = 0f; }

        static float Finite(float v, float d) { return float.IsNaN(v) || float.IsInfinity(v) ? d : v; }
        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }
        /// <summary>Buoys -> halves, same rule as SkierSim.Fmt (whole = floor(b + 1e-3), half when b - whole &gt;= 0.49); clamped 0..12, NaN -> 0.</summary>
        public static int HalvesOf(float b)
        {
            b = Finite(b, 0f); if (b < 0f) b = 0f; if (b > 6f) b = 6f;
            int w = (int)Math.Floor(b + 1e-3f);
            int h = w * 2 + (b - w >= 0.49f ? 1 : 0);
            return Clamp(h, 0, 12);
        }
        /// <summary>Segment i (0..5) state from halves; post = pass over (Turn), gate = entry gates missed.</summary>
        public static byte SegState(int i, int halves, bool post, bool gate)
        {
            if (gate) return LtSeg.Missed;
            if (halves >= 2 * i + 2) return LtSeg.Full;
            if (halves == 2 * i + 1) return LtSeg.Half;
            return post ? LtSeg.Missed : LtSeg.NotReached;
        }
        /// <summary>Mathf.RoundToInt semantics (banker's rounding), clamped to the cache.</summary>
        public static int RoundSpeed(float v) { v = Finite(v, 0f); return Clamp((int)Math.Round(v), 0, MaxSpeed); }
        public static int ScoreHalves(int rope, int halves) { return rope * 12 + halves; }   // rope index x 6 buoys, in halves

        string Speed(float mph, float kmh, bool useMph, bool units)
        {
            if (useMph) return units ? kmhStr[RoundSpeed(mph * 1.609344f)] : mphStr[RoundSpeed(mph)];
            return units ? kmhStr[RoundSpeed(kmh)] : mphStr[RoundSpeed(kmh / 1.609344f)];
        }

        public void Tick(in LtLive l, float dt, bool reduced)
        {
            dt = Finite(dt, 0f); if (dt < 0f) dt = 0f; if (dt > 0.25f) dt = 0.25f;
            byte disc = l.trick ? LtDisc.Trick : l.jump ? LtDisc.Jump : LtDisc.Slalom;
            if (disc != LtDisc.Slalom || l.mode == ModeFallen || l.mode == ModeDeepStart || l.mode == ModeSink || !l.hasSim) seenPass = false;
            if (disc == LtDisc.Slalom && l.mode == ModePass && l.hasSim) seenPass = true;

            bool show;
            if (disc == LtDisc.Slalom) show = seenPass && (l.mode == ModePass || l.mode == ModeTurn);
            else if (disc == LtDisc.Jump) show = l.mode == ModeJump && !l.jumpResults;
            else show = l.tphase == TArmed || l.tphase == TActive || l.tphase == TPassDone;
            Disc = disc;
            Visible = show && !l.menu;
            HidePips = Visible && disc == LtDisc.Slalom;

            // slalom strip (computed unconditionally; cheap)
            int h = disc == LtDisc.Slalom ? HalvesOf(l.passBuoys) : 0;
            bool gate = disc == LtDisc.Slalom && l.entryMissed;
            if (gate) h = 0;
            bool clean = h == 12;
            if (clean && !wasClean && !reduced) pulseT = PulseS;
            wasClean = clean;
            pulseT -= dt; if (pulseT < 0f || reduced || !clean) pulseT = 0f;
            Pulse = pulseT > 0f ? (float)Math.Sin(Math.PI * (1f - pulseT / PulseS)) : 0f;
            if (Pulse < 0f) Pulse = 0f;
            Halves = h; Clean = clean;
            bool post = l.mode != ModePass;
            byte flags = (byte)((l.contrast ? LtSeg.Contrast : 0) | (clean ? LtSeg.Clean : 0));
            for (int i = 0; i < 6; i++) Seg[i] = (byte)(SegState(i, h, post, gate) | flags);

            int rope = l.ropeIndex; if (rope < 0) rope = 0; if (rope >= ropeStr.Length) rope = ropeStr.Length - 1;
            if (disc == LtDisc.Slalom)
            {
                RopeText = ropeStr[rope]; SpeedText = Speed(l.runMph, 0f, true, l.kmh); ReadText = buoyStr[h];
            }
            else if (disc == LtDisc.Jump)
            {
                RopeText = Ramp(l.rampH); SpeedText = Speed(0f, l.jumpKmh, false, l.kmh); ReadText = JumpLine(l.jumpPassCount, l.jumpBest);
            }
            else
            {
                RopeText = TrickRope(l.trickRopeM); SpeedText = Speed(0f, l.trickKmh, false, l.kmh);
                ReadText = passStr[Clamp(l.trickPass, 0, TrickPasses)];
                ClockText = clockStr[Clamp((int)Math.Floor(Finite(l.trickClock, 0f) * 10f + 0.5f), 0, MaxClockTenths)];
                PtsText = Pts(l.trickScore);
                StanceText = l.back ? Back : Fwd;
            }

            // leader-to-beat chip
            if (LtTarget.Version != chipVer) { chipVer = LtTarget.Version; BuildChip(); }
            ChipOn = Visible && disc == LtDisc.Slalom && LtTarget.Kind != LtTargetKind.None && chipStr != null;
            ChipBeat = ChipOn && ScoreHalves(l.ropeIndex, h) > ScoreHalves(LtTarget.Rope, LtTarget.Halves) && !gate;
            ChipText = ChipBeat ? chipBeatStr : chipStr;
        }

        // ---------------- event-time strings (built once per new value) ----------------
        void BuildChip()
        {
            chipStr = chipBeatStr = null;
            var k = LtTarget.Kind; if (k == LtTargetKind.None || ropeLabels.Length == 0) return;
            int r = Clamp(LtTarget.Rope, 0, ropeLabels.Length - 1);
            string score = Halves2(LtTarget.Halves) + " @ " + ropeLabels[r];
            chipStr = (k == LtTargetKind.Leader ? "LEADER: " : k == LtTargetKind.CutLine ? "CUT LINE: " : "TARGET: ") + score;
            chipBeatStr = "BEAT! " + score; Misses += 2;
        }
        static string Halves2(int h) { h = Clamp(h, 0, 12); return (h / 2) + (h % 2 == 1 ? ".5" : ".0"); }

        string JumpLine(int count, float best)
        {
            int pass = Clamp(count + 1, 1, JumpPasses);
            best = Finite(best, 0f); if (best < 0f) best = 0f; if (best > 999f) best = 999f;
            int dq = (int)Math.Floor(best * 10f + 0.5f);
            int key = pass * 100000 + dq;
            if (key == jKey) return jStr;
            jKey = key; Misses++;
            int p = Put(0, "PASS "); p = Int(p, pass); p = Put(p, "/"); p = Int(p, JumpPasses); p = Put(p, " \u00B7 BEST ");
            if (dq <= 0) p = Put(p, NoBest);
            else
            {
                int ft = (int)Math.Floor(best / 0.3048f + 0.5f);
                p = Int(p, dq / 10); p = Put(p, "."); p = Int(p, dq % 10); p = Put(p, " m ("); p = Int(p, ft); p = Put(p, " ft)");
            }
            return jStr = new string(buf, 0, p);
        }
        string Ramp(float hgt)
        {
            hgt = Finite(hgt, 0f); if (hgt < 0f) hgt = 0f; if (hgt > 9f) hgt = 9f;
            int cq = (int)Math.Floor(hgt * 100f + 0.5f);
            if (cq == rKey) return rStr;
            rKey = cq; Misses++;
            int p = Put(0, "RAMP "); p = Int(p, cq / 100); p = Put(p, "."); p = Int2(p, cq % 100); p = Put(p, " m");
            return rStr = new string(buf, 0, p);
        }
        string TrickRope(float m)
        {
            m = Finite(m, 0f); if (m < 0f) m = 0f; if (m > 99f) m = 99f;
            int dq = (int)Math.Floor(m * 10f + 0.5f);
            if (dq == tKey) return tStr;
            tKey = dq; Misses++;
            int p = Int(0, dq / 10); p = Put(p, "."); p = Int(p, dq % 10); p = Put(p, " m");
            return tStr = new string(buf, 0, p);
        }
        string Pts(int v)
        {
            v = Clamp(v, 0, 999999);
            if (v == pKey) return pStr;
            pKey = v; Misses++;
            int p = 0;
            if (v >= 1000) { p = Int(p, v / 1000); p = Put(p, ","); p = Int3(p, v % 1000); } else p = Int(p, v);
            p = Put(p, " PTS");
            return pStr = new string(buf, 0, p);
        }
        int Put(int p, string s) { for (int i = 0; i < s.Length && p < buf.Length; i++) buf[p++] = s[i]; return p; }
        int Int(int p, int v)
        {
            if (v < 0) v = 0;
            int n = v < 10 ? 1 : v < 100 ? 2 : v < 1000 ? 3 : v < 10000 ? 4 : v < 100000 ? 5 : 6;
            for (int i = n - 1; i >= 0; i--) { buf[p + i] = (char)('0' + v % 10); v /= 10; }
            return p + n;
        }
        int Int2(int p, int v) { buf[p] = (char)('0' + v / 10 % 10); buf[p + 1] = (char)('0' + v % 10); return p + 2; }
        int Int3(int p, int v) { buf[p] = (char)('0' + v / 100 % 10); buf[p + 1] = (char)('0' + v / 10 % 10); buf[p + 2] = (char)('0' + v % 10); return p + 3; }
        /// <summary>Invariant fixed-point text (cold: constructor only).</summary>
        static string Fixed(float v, int dec)
        {
            v = Finite(v, 0f); if (v < 0f) v = 0f;
            int scale = dec == 2 ? 100 : 10; int q = (int)Math.Floor(v * scale + 0.5f);
            string f = (q % scale).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(dec, '0');
            return (q / scale).ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + f;
        }
    }
}
#endif
