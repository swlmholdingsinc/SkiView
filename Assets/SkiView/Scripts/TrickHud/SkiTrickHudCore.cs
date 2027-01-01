#if SKIVIEW_TRICK_HUD
using System;

namespace SkiView.TrickHud
{
    /// <summary>W3-08 Trick Readability HUD, pure C# (no UnityEngine). Compile define SKIVIEW_TRICK_HUD (OFF by default);
    /// runtime: env SKIVIEW_TRICK_HUD then ?trickhud= / -trickhud (SkiViewArgs), last one set wins, default on when compiled.</summary>
    public static class TrickHudFlag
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
    }

    /// <summary>Tokens copied from HUD v2 HudTokens (asserted equal by the paired test build) plus the W3-08 accents.</summary>
    public static class TrickHudTokens
    {
        public const uint Glass = 0x0B141CB8, GlassEdge = 0xFFFFFF29, Text = 0xF5FAFFFF, TextDim = 0xB8C7D1FF, Accent = 0x3FD8F2FF, Warn = 0xFFB547FF;
        public const uint Gold = 0xFFC83DFF, Good = 0x34D399FF, Muted = 0x8A97A3FF;
        public const float Radius = 18f, PillPadX = 18f, PillPadY = 8f, Gap = 12f, LabelFont = 20f;
        public const float BadgeFont = 26f, ChipFont = 22f, SheetFont = 24f, PipSize = 22f, BarW = 96f, BarH = 8f;
        public static float R(uint c) { return ((c >> 24) & 0xFF) / 255f; }
        public static float G(uint c) { return ((c >> 16) & 0xFF) / 255f; }
        public static float B(uint c) { return ((c >> 8) & 0xFF) / 255f; }
        public static float A(uint c) { return (c & 0xFF) / 255f; }
        public static uint ChipColor(ChipKind k) { return k == ChipKind.New ? Good : k == ChipKind.Reverse ? Gold : Muted; }
    }

    /// <summary>Layout: same 2:1 ultrawide band and phone font floor as HudLayout. Row sits under the trick pass timer (top-left):
    /// HUD v2 pill 0..~70 px + combo box at 78 px -> row at 132 px; legacy bug 0..~104 px (slalom pips at 116 are hidden in Trick) -> 116 px.</summary>
    public static class TrickHudLayout
    {
        public const float RefW = 1920f, RefH = 1080f, MaxBandAspect = 2.0f;
        public const float RowTopHudV2 = 132f, RowTopLegacy = 116f, TickerGap = 58f, ChipStep = 44f;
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
        public static float RowTop(bool hudV2) { return hudV2 ? RowTopHudV2 : RowTopLegacy; }
        public static float ChipTop(bool hudV2, int slot) { return RowTop(hudV2) + TickerGap + slot * ChipStep; }
    }

    /// <summary>Per-frame read-only snapshot of the game (filled by SkiViewGame.TrickHudRead). Plain data.</summary>
    public struct ThLive
    {
        public bool trickMode, back, hasLast, lastHadRev, revChart, crestW3, busy;
        public int tphase, pass, lastCode, seqCount, logCount;
        public float crestRemain, crestWindowS, theta, airY;
    }

    public enum ChipKind : byte { New, Reverse, Repeat }

    /// <summary>W3-08 state machine (one Tick per rendered frame, top to bottom).
    /// State: visible, back, revT (s left of the 1.2 s reverse window), crest level / pulse phase.
    /// Invariants: 0 &lt;= RevFrac &lt;= 1; 0 &lt;= CrestAlpha &lt;= 1; RevActive implies revT &gt; 0; no output is NaN; nothing visible outside Trick Armed/Active.</summary>
    public sealed class TrickHudCore
    {
        public const float RevWindowS = 1.2f;          // W3-08 brief / main Trick.cs:362 reverse window
        public const float StoreNearWakeRad = 0.34f;   // [LIVE r12] SkiViewGame.Trick.cs NearWake |theta| &lt; 0.34
        public const float StoreAirY = 0.05f;          // [LIVE r12] NearWake airborne term
        public const float ApproachRad = 0.30f;        // pre-glow band outside the wake zone
        public const float ApproachMaxAlpha = 0.35f, PulseHz = 2.5f, PulseAlpha = 0.35f, PulseScale = 0.12f;
        public const int TPhaseArmed = 1, TPhaseActive = 2;   // live TPhase { Off, Armed, Active, PassDone, Results }

        public bool Visible { get; private set; }
        public bool Back { get; private set; }
        public bool RevActive { get; private set; }
        public float RevFrac { get; private set; }
        public bool CrestOpen { get; private set; }
        public float CrestAlpha { get; private set; }
        public float CrestScale { get; private set; } = 1f;
        public int ClearSerial { get; private set; }   // bumps when the ticker must clear (pass / round change)

        float revT, pulse; bool primed; int lastCode, seqCount, logCount, pass, tphase; bool lastHadRev;

        public void Reset() { primed = false; revT = 0f; pulse = 0f; Visible = RevActive = CrestOpen = false; RevFrac = CrestAlpha = 0f; CrestScale = 1f; ClearSerial++; }

        static float Clamp01(float v) { return v > 0f ? (v < 1f ? v : 1f) : 0f; }   // NaN -> 0
        static float Finite(float v, float d) { return float.IsNaN(v) || float.IsInfinity(v) ? d : v; }

        public void Tick(in ThLive l, float dt, bool reduced, bool menuOpen)
        {
            dt = Finite(dt, 0f); if (dt < 0f) dt = 0f; if (dt > 0.25f) dt = 0.25f;
            bool live = l.trickMode && (l.tphase == TPhaseArmed || l.tphase == TPhaseActive);
            if (!primed) { primed = true; lastCode = l.lastCode; lastHadRev = l.lastHadRev; seqCount = l.seqCount; logCount = l.logCount; pass = l.pass; tphase = l.tphase; }
            bool landed = l.lastCode != lastCode || l.lastHadRev != lastHadRev || l.seqCount > seqCount || l.logCount > logCount;
            if (l.pass != pass || l.seqCount < seqCount || l.logCount < logCount || (!l.trickMode && tphase != 0)) { ClearSerial++; revT = 0f; landed = false; }
            lastCode = l.lastCode; lastHadRev = l.lastHadRev; seqCount = l.seqCount; logCount = l.logCount; pass = l.pass; tphase = l.trickMode ? l.tphase : 0;

            bool eligible = l.hasLast && !l.lastHadRev && l.revChart && l.tphase == TPhaseActive;
            if (landed && eligible) revT = RevWindowS;
            else revT -= dt;
            if (!eligible || revT < 0f) revT = 0f;
            RevActive = live && revT > 0f;
            RevFrac = RevActive ? Clamp01(revT / RevWindowS) : 0f;

            float level = 0f; bool open = false;
            if (l.crestW3) { float win = Finite(l.crestWindowS, 0f); open = win > 0f && Finite(l.crestRemain, 0f) > 0f; level = open ? Clamp01(l.crestRemain / win) : 0f; }
            else
            {
                float th = Math.Abs(Finite(l.theta, 99f)); bool air = Finite(l.airY, 0f) > StoreAirY;
                open = th < StoreNearWakeRad && !air && !l.busy;
                level = open ? 1f : (!air && !l.busy ? Clamp01(1f - (th - StoreNearWakeRad) / ApproachRad) * ApproachMaxAlpha : 0f);
            }
            open &= live; if (!live) level = 0f;
            if (open && !reduced) { pulse += dt * PulseHz; pulse -= (float)Math.Floor(pulse); } else pulse = 0f;
            float s = (float)Math.Sin(pulse * 2.0 * Math.PI);
            CrestOpen = open;
            CrestAlpha = open ? (reduced ? 1f : Clamp01(1f - PulseAlpha + PulseAlpha * s)) : Clamp01(level);
            CrestScale = open && !reduced ? 1f + PulseScale * s : 1f;
            if (l.crestW3 && open && !reduced) CrestAlpha = Clamp01(CrestAlpha * (0.5f + 0.5f * level));

            Back = l.back;
            Visible = live && !menuOpen;
        }
    }

    /// <summary>Chip text cache: 64-entry ring keyed by (label, pts, kind). A hit is 0 B; a value never seen before allocates once, at the event.</summary>
    public sealed class ChipStrings
    {
        public const int Cap = 64;
        readonly string[] lab = new string[Cap], val = new string[Cap]; readonly int[] pt = new int[Cap]; readonly byte[] kd = new byte[Cap], sk = new byte[Cap];
        readonly char[] buf = new char[64]; int next, used;
        public int Misses { get; private set; }

        /// <summary>skip = leading chars of label to drop (1 for a trick-log "R" + code reverse label), so no Substring is ever made.</summary>
        public string Get(string label, int pts, ChipKind k, int skip = 0)
        {
            if (label == null) label = "";
            if (skip < 0 || skip > label.Length) skip = 0;
            for (int i = 0; i < used; i++)
                if (pt[i] == pts && kd[i] == (byte)k && sk[i] == skip && (ReferenceEquals(lab[i], label) || string.Equals(lab[i], label))) return val[i];
            Misses++;
            string s = Format(label, skip, pts, k);
            lab[next] = label; pt[next] = pts; kd[next] = (byte)k; sk[next] = (byte)skip; val[next] = s;
            next = (next + 1) & (Cap - 1); if (used < Cap) used++;
            return s;
        }

        int Put(int p, string s) { for (int i = 0; i < s.Length && p < buf.Length; i++) buf[p++] = s[i]; return p; }
        int PutInt(int p, int v)
        {
            if (v < 0) v = 0; if (v > 99999) v = 99999;
            int n = v < 10 ? 1 : v < 100 ? 2 : v < 1000 ? 3 : v < 10000 ? 4 : 5;
            for (int i = n - 1; i >= 0; i--) { buf[p + i] = (char)('0' + v % 10); v /= 10; }
            return p + n;
        }
        /// <summary>"WBB +150" / "REV WBB +150" / "WBB · REPEAT (0)". Labels are clipped to 16 chars.</summary>
        string Format(string label, int skip, int pts, ChipKind k)
        {
            int p = 0;
            if (k == ChipKind.Reverse) p = Put(p, "REV ");
            int n = label.Length - skip; if (n > 16) n = 16; for (int i = 0; i < n; i++) buf[p++] = label[skip + i];
            if (k == ChipKind.Repeat) p = Put(p, " \u00B7 REPEAT (0)");
            else { buf[p++] = ' '; buf[p++] = '+'; p = PutInt(p, pts); }
            return new string(buf, 0, p);
        }
    }

    /// <summary>3-slot credited-trick ticker (newest first). Pooled: no allocation per push or frame.</summary>
    public sealed class TrickTicker
    {
        public const int Slots = 3;
        readonly string[] text = new string[Slots]; readonly ChipKind[] kind = new ChipKind[Slots];
        public int Count { get; private set; }
        public int Version { get; private set; }
        public readonly ChipStrings Str = new ChipStrings();

        public string Text(int i) { return i >= 0 && i < Count ? text[i] : null; }
        public ChipKind Kind(int i) { return i >= 0 && i < Count ? kind[i] : ChipKind.Repeat; }
        public void Clear() { if (Count == 0) return; for (int i = 0; i < Slots; i++) text[i] = null; Count = 0; Version++; }
        public void Push(string label, int pts, ChipKind k, int skip = 0)
        {
            for (int i = Slots - 1; i > 0; i--) { text[i] = text[i - 1]; kind[i] = kind[i - 1]; }
            text[0] = Str.Get(label, pts, k, skip); kind[0] = k;
            if (Count < Slots) Count++;
            Version++;
        }
    }

    /// <summary>Parses one live store sequence entry "WBB(150)" / "RWBB(150)" / "WBB(RPT)" (SkiViewGame.Trick.cs CreditTrick) without allocating.
    /// codes = the TrickCode names (index = enum value). No store code starts with 'R', so a leading R is the reverse prefix.</summary>
    public static class SeqParse
    {
        public static bool Try(string s, string[] codes, out int code, out int pts, out ChipKind kind)
        {
            code = -1; pts = 0; kind = ChipKind.New;
            if (string.IsNullOrEmpty(s) || codes == null) return false;
            int open = s.IndexOf('('); if (open <= 0 || s[s.Length - 1] != ')') return false;
            bool rev = s[0] == 'R'; int st = rev ? 1 : 0, len = open - st; if (len <= 0) return false;
            for (int c = 0; c < codes.Length; c++)
                if (codes[c] != null && codes[c].Length == len && string.CompareOrdinal(s, st, codes[c], 0, len) == 0) { code = c; break; }
            if (code < 0) return false;
            int body = s.Length - 1 - (open + 1);
            if (body == 3 && string.CompareOrdinal(s, open + 1, "RPT", 0, 3) == 0) { kind = ChipKind.Repeat; return true; }
            if (body <= 0 || body > 5) return false;
            int v = 0; for (int i = open + 1; i < s.Length - 1; i++) { char ch = s[i]; if (ch < '0' || ch > '9') return false; v = v * 10 + (ch - '0'); }
            pts = v; kind = rev ? ChipKind.Reverse : ChipKind.New; return true;
        }
    }

    /// <summary>Quick Trick Sheet rows (store Trick Deck, [LIVE r12] SkiViewGame.Trick.cs ChartPoints / LatchTrickKeys / UI Trick Deck chips).
    /// Gamepad: the store deck reads no pad buttons; pad inputs exist only with w3_trick_keys (W3TrickKeys.Bindings) and are filled in by the overlay.</summary>
    public struct SheetRow { public byte group; public string name, code, touch, keys; public short pts; }

    public static class TrickSheet
    {
        public const byte Surface = 0, Wake = 1, Flip = 2, ToeHold = 3, Moves = 4;
        public static readonly string[] GroupName = { "SURFACE", "WAKE", "FLIPS", "TOE-HOLD", "MOVES" };
        public static readonly SheetRow[] Rows =
        {
            R(Surface, "SIDE SLIDE", "S", 40, "SLIDE", "Z / X / 1"),
            R(Surface, "SURFACE 180", "B", 60, "180 L / 180 R", "Q / E / 2"),
            R(Surface, "FRONT 180", "F", 60, "180 L / 180 R (BACK)", "Q / E / 2"),
            R(Surface, "SURFACE 360", "O", 90, "360", "3"),
            R(Surface, "BACK 360", "BB", 90, "360 (BACK)", "3"),
            R(Wake, "WAKE 180", "WB", 80, "180 AT THE WAKE", "Q / E AT THE WAKE"),
            R(Wake, "WAKE FRONT 180", "WF", 80, "180 AT THE WAKE (BACK)", "Q / E AT THE WAKE"),
            R(Wake, "WAKE 360", "WO", 150, "360 AT THE WAKE", "4 (OR 3 AT THE WAKE)"),
            R(Wake, "WAKE BACK 360", "WBB", 150, "360 AT THE WAKE (BACK)", "4 (OR 3 AT THE WAKE)"),
            R(Wake, "WAKE 540", "W5B", 310, "WAKE 540", "8"),
            R(Flip, "WAKE BACKFLIP", "BFL", 500, "BACKFLIP", "W / UP / 5"),
            R(Flip, "WAKE FRONTFLIP", "FFL", 800, "FRONTFLIP", "F / 6"),
            R(Flip, "WAKE BACKFLIP 180", "BFLB", 750, "FLIP 180", "7"),
            R(ToeHold, "TOE 360", "TO", 200, "TOE 360", "T"),
            R(ToeHold, "TOE WAKE BACK", "TWB", 150, "TOE WAKE B", "Y"),
            R(Moves, "WAKE POP", "", 0, "WAKE POP", "SPACE"),
            R(Moves, "REVERSE (SAME TRICK, OTHER WAY)", "R", 0, "REVERSE", "R"),
        };
        static SheetRow R(byte g, string n, string c, int p, string t, string k) { return new SheetRow { group = g, name = n, code = c, pts = (short)p, touch = t, keys = k }; }
        public static int CountIn(byte g) { int n = 0; for (int i = 0; i < Rows.Length; i++) if (Rows[i].group == g) n++; return n; }
    }

    /// <summary>Sheet modal state. Opened from a host menu (Pause > Controls or Tricks Setup); closes itself when that host closes.</summary>
    public struct SheetState
    {
        public const byte None = 0, FromControls = 1, FromSetup = 2;
        public bool Open; public byte Host;
        public void Show(byte host) { if (host == None) return; Open = true; Host = host; }
        public void Close() { Open = false; Host = None; }
        public void Toggle(byte host) { if (Open && Host == host) Close(); else Show(host); }
        /// <summary>Per poll: hostOpen = the host menu still carries sv-menu--open. Returns true when it closed now.</summary>
        public bool Follow(bool hostOpen) { if (Open && !hostOpen) { Close(); return true; } return false; }
    }
}
#endif
