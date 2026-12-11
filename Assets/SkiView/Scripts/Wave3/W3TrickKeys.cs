using System;

namespace SkiView.Wave3
{
    /// <summary>Held modifier chord latched on the FIRST spin tap of a chain (w3_trick_keys). Keyboard T / X / B / F, gamepad X / Y / B / LB.</summary>
    [Flags] public enum W3KeyMods : byte { None = 0, Toe = 1, SkiLine = 2, BackFlip = 4, FrontFlip = 8 }
    public enum W3KeyKind : byte { Legacy, Charted, Uncharted, Invalid }
    public enum W3TapResult : byte { Ignored, Begin, Extend }
    public enum W3SwipeKind : byte { None, Slide, Spin }

    /// <summary>One chart-code key combo: held mods + n same-direction spin taps (n x 180 deg) + the facing the trick starts from.</summary>
    public readonly struct W3KeyRow
    {
        public readonly string code, name; public readonly W3KeyMods mods; public readonly byte n; public readonly bool startBack;
        public W3KeyRow(string code, string name, W3KeyMods mods, int n, bool startBack)
        { this.code = code; this.name = name; this.mods = mods; this.n = (byte)n; this.startBack = startBack; }
        public int Degrees => n * 180;
    }

    public readonly struct W3KeyDecode
    {
        public readonly W3KeyKind kind; public readonly int row;      // row = index into W3TrickRules.Table (Charted only, else -1)
        public readonly string code, name; public readonly int degrees;
        public readonly float flipDir;                                 // -1 backflip, +1 frontflip, 0 none
        public readonly bool flip, endsBack;
        public W3KeyDecode(W3KeyKind kind, int row, string code, string name, int degrees, float flipDir, bool endsBack)
        { this.kind = kind; this.row = row; this.code = code; this.name = name; this.degrees = degrees; this.flipDir = flipDir; this.flip = flipDir != 0f; this.endsBack = endsBack; }
    }

    /// <summary>Key assignment roles. Karthik may still rule on the assignment; change W3TrickKeys.Bindings only.</summary>
    public enum W3KeyRole : byte { Toe, SkiLine, BackFlip, FrontFlip, PopPad, SpinCCW, SpinCW, Reverse }   // Reverse: store rebase (R is the store deck reverse)

    /// <summary>[DESIGN TARGET] One row of the key-assignment table. Empty string = not bound.</summary>
    public readonly struct W3KeyBind
    {
        public readonly W3KeyRole role; public readonly string key, pad;
        public W3KeyBind(W3KeyRole role, string key, string pad) { this.role = role; this.key = key ?? ""; this.pad = pad ?? ""; }
    }

    /// <summary>Pure decoder for the 13 IWWF 9.22 tricks (2026 Amendments table, effective 31 Mar 2027) that had no key input (w3_trick_keys). No Unity input, no state
    /// except the explicit W3Chain struct, so every combo is unit-testable. Code semantics (turn degrees / start-end facing / flip
    /// type) are the IWWF 9.22 trick chart descriptions (tricks-jump.md:82 values; chart text: 9.22 Trick Value Chart); the KEY
    /// ASSIGNMENT is a design choice (Raymond, 27 Nov 2026) and is labelled [DESIGN TARGET] in TRICK_KEYS_README.md. Karthik may
    /// still rule on the assignment: change Bindings only.</summary>
    public static class W3TrickKeys
    {
        public const float ChainWindowS = 0.30f;   // [LIVE] SkiViewGame.Trick.cs:360 Q/E chain window
        public const int MaxTaps = 4;              // 4 x 180 = 720: the longest charted combo (W7B, SL7F)
        public const float StickThreshold = 0.5f;  // [PLACEHOLDER] right-stick X rising-edge threshold (InputManager dead zone is 0.19); tune on a pad
        public const string StickAxis = "W3TrickX";   // new legacy InputManager axis (joystick axis index 3: right stick X on Windows / Linux XInput)

        /// <summary>V is never a trick chord. Karthik: with w3_trick_keys ON in Trick mode, V is the camera and CycleAthlete is disabled in Trick only; other modes and menus keep V as CycleAthlete.</summary>
        public static readonly string[] ReservedKeys = { "V" };

        /// <summary>Store rebase: every KeyCode the Booster store build reads in any mode (SkiViewGame.cs, Trick Deck LatchTrickKeys, Jump air trim,
        /// Cams look-down, Drop, UI, FPS overlay, frame dump, side cam). W3 bindings must avoid all of them (W3KeyCollisionTests).</summary>
        public static readonly string[] StoreKeys = { "A", "D", "LeftArrow", "RightArrow", "UpArrow", "DownArrow", "W", "S", "P", "C", "V", "B", "Space",
            "Return", "KeypadEnter", "L", "Escape", "Tab", "F3", "F8", "F9", "Z", "X", "Q", "E", "R", "T", "Y", "F",
            "Alpha1", "Alpha2", "Alpha3", "Alpha4", "Alpha5", "Alpha6", "Alpha7", "Alpha8" };

        /// <summary>Store Trick Deck keys exactly as read by SkiViewGame.Trick.cs LatchTrickKeys (asserted against the live source).</summary>
        public static readonly string[] StoreTrickDeckKeys = { "Z", "X", "Alpha1", "Q", "E", "Alpha2", "Alpha3", "Alpha4", "Alpha8", "W", "UpArrow", "Alpha5",
            "F", "Alpha6", "Alpha7", "R", "T", "Y", "Space" };

        /// <summary>[DESIGN TARGET] Key assignment (Raymond, 27 Nov 2026) with Karthik 27 Nov 2026 rulings under w3_trick_keys only:
        /// back flip is G (B stays CycleCurrentModeSki in every mode). Q/E are the live spin keys, listed so a ruling can remap them here and in Wave3Keys together.</summary>
        public static readonly W3KeyBind[] Bindings =
        {
            // Store rebase remap (27 Nov 2026, Karthik: store Trick.cs bindings win). Was T / X / G / F / Q / E / R on main; the store Trick Deck
            // reads T (toe 360), X (slide), F (front flip), Q / E (spins) and R (reverse) itself, so every W3 role moved to a key no store mode reads.
            new W3KeyBind(W3KeyRole.Toe,       "H", "JoystickButton2"),
            new W3KeyBind(W3KeyRole.SkiLine,   "J", "JoystickButton3"),
            new W3KeyBind(W3KeyRole.BackFlip,  "G", "JoystickButton1"),
            new W3KeyBind(W3KeyRole.FrontFlip, "K", "JoystickButton4"),
            new W3KeyBind(W3KeyRole.PopPad,    "",  "JoystickButton0"),
            new W3KeyBind(W3KeyRole.SpinCCW,   "U", ""),
            new W3KeyBind(W3KeyRole.SpinCW,    "I", ""),
            new W3KeyBind(W3KeyRole.Reverse,   "O", ""),
        };

        /// <summary>New bindings only (not the live Q/E spin keys). Derived from Bindings so a ruling cannot drift the test list.</summary>
        public static string[] NewKeys
        {
            get
            {
                var list = new System.Collections.Generic.List<string>();
                foreach (var b in Bindings)
                {
                    if (b.role == W3KeyRole.SpinCCW || b.role == W3KeyRole.SpinCW) continue;
                    if (b.key.Length > 0) list.Add(b.key);
                    if (b.pad.Length > 0) list.Add(b.pad);
                }
                return list.ToArray();
            }
        }

        /// <summary>Empty after Karthik's B ruling (back flip is G; CycleCurrentModeSki keeps B in every mode).</summary>
        public static readonly string[] KnownFoldInClashes = { };

        public static string BindKey(W3KeyRole r) { foreach (var b in Bindings) if (b.role == r) return b.key; return ""; }
        public static string BindPad(W3KeyRole r) { foreach (var b in Bindings) if (b.role == r) return b.pad; return ""; }

        public static readonly W3KeyRow[] Rows =
        {
            new W3KeyRow("W7B",     "Wake 720 B-B",                              W3KeyMods.None,                              4, true),
            new W3KeyRow("TWLF",    "Toehold stepover 180 B-F",                  W3KeyMods.Toe,                               1, true),
            new W3KeyRow("SL7F",    "Ski line 720 F-F",                          W3KeyMods.SkiLine,                           4, false),
            new W3KeyRow("BFLO",    "Wake flip full twist 360 F-F",              W3KeyMods.BackFlip,                          2, false),
            new W3KeyRow("BFL5B",   "Wake flip twist 540 F-B",                   W3KeyMods.BackFlip,                          3, false),
            new W3KeyRow("BFL5F",   "Wake flip twist 540 B-F",                   W3KeyMods.BackFlip,                          3, true),
            new W3KeyRow("FFLB",    "Forward somersault 180 F-B",                W3KeyMods.FrontFlip,                         1, false),
            new W3KeyRow("FFLBB",   "Forward somersault 360 B-B",                W3KeyMods.FrontFlip,                         2, true),
            new W3KeyRow("FFL5F",   "Forward somersault 540 B-F",                W3KeyMods.FrontFlip,                         3, true),
            new W3KeyRow("BFLSLBB", "Wake flip ski line 360 B-B",                W3KeyMods.BackFlip | W3KeyMods.SkiLine,      2, true),
            new W3KeyRow("BFLSLO",  "Wake flip ski line 360 F-F",                W3KeyMods.BackFlip | W3KeyMods.SkiLine,      2, false),
            new W3KeyRow("BFLSL5F", "Wake flip ski line 540 B-F",                W3KeyMods.BackFlip | W3KeyMods.SkiLine,      3, true),
            new W3KeyRow("FFLSL5F", "Forward somersault ski line 540 B-F",       W3KeyMods.FrontFlip | W3KeyMods.SkiLine,     3, true),
        };

        /// <summary>Gate: the decoder is consulted only with w3_trick_keys AND w3_trick_rules (the new codes are judged by W3TrickRules).</summary>
        public static bool Enabled(bool keysSwitch, bool rulesSwitch) => keysSwitch && rulesSwitch;

        public static W3KeyMods ModsFrom(bool toe, bool skiLine, bool back, bool front)
            => (toe ? W3KeyMods.Toe : 0) | (skiLine ? W3KeyMods.SkiLine : 0) | (back ? W3KeyMods.BackFlip : 0) | (front ? W3KeyMods.FrontFlip : 0);

        /// <summary>Allowed chords: none, Toe, SkiLine, Back, Front, Back+SkiLine, Front+SkiLine. Back+Front and Toe+anything are invalid.</summary>
        public static bool ValidMods(W3KeyMods m)
        {
            bool toe = (m & W3KeyMods.Toe) != 0, sl = (m & W3KeyMods.SkiLine) != 0, bf = (m & W3KeyMods.BackFlip) != 0, ff = (m & W3KeyMods.FrontFlip) != 0;
            if (bf && ff) return false;
            if (toe && (sl || bf || ff)) return false;
            return true;
        }

        /// <summary>[LIVE] Trick.cs:359-361 Q/E: Q = CCW (+1), E = CW (-1); both in one frame = Q. 0 = no tap.</summary>
        public static int QeDir(bool qDown, bool eDown) => qDown ? 1 : eDown ? -1 : 0;

        /// <summary>Right-stick X rising edge across +-StickThreshold. Stick left = CCW (+1) like swipe-left / Q; right = CW (-1).</summary>
        public static int StickTap(float prevX, float x)
        {
            if (x <= -StickThreshold && prevX > -StickThreshold) return 1;
            if (x >= StickThreshold && prevX < StickThreshold) return -1;
            return 0;
        }

        /// <summary>[LIVE] Trick.cs:372-390 swipe classifier: travel &gt; 80 px; a quick (&lt; 0.35 s), narrow (|dx| &lt; 120) flick is the side
        /// slide, anything else a spin; swipe left = CCW (+1). dir is meaningful for Slide and Spin.</summary>
        public static W3SwipeKind ClassifySwipe(float dx, float dy, float dur, out int dir)
        {
            dir = 0;
            if ((float)Math.Sqrt(dx * dx + dy * dy) <= 80f) return W3SwipeKind.None;   // Vector2.magnitude semantics
            dir = dx < 0f ? 1 : -1;
            return dur < 0.35f && Math.Abs(dx) < 120f ? W3SwipeKind.Slide : W3SwipeKind.Spin;
        }

        /// <summary>[LIVE] BeginSpin classification (Trick.cs:439-449) for the starter 180 / 360 codes.</summary>
        public static string LegacyCode(bool startBack, int n, bool wake)
        {
            if (n == 2) return startBack ? "BB" : "O";
            return wake ? (startBack ? "WF" : "WB") : (startBack ? "F" : "B");
        }

        public static bool EndsBack(bool startBack, int n) => startBack ^ ((n & 1) == 1);

        /// <summary>Pose family implied by the chord (flip beats toe); None = the live surface / wrap fallback.</summary>
        public static TrickPoseMode PoseFor(W3KeyMods m)
            => (m & (W3KeyMods.BackFlip | W3KeyMods.FrontFlip)) != 0 ? TrickPoseMode.Flip : (m & W3KeyMods.Toe) != 0 ? TrickPoseMode.ToeHold : TrickPoseMode.None;

        /// <summary>Resolve a finished chain. Legacy = plain 1-2 taps (the live starter B/F/O/BB/WB/WF path, untouched).
        /// Charted = one of the 13 rows. Uncharted = a valid combo whose code is not in W3TrickRules.Table (denied "No chart value" /
        /// logged, never guessed). Invalid = bad chord or tap count.</summary>
        public static W3KeyDecode Decode(W3KeyMods mods, int n, bool startBack)
        {
            bool endsBack = n >= 1 ? EndsBack(startBack, n) : startBack;
            float fd = (mods & W3KeyMods.FrontFlip) != 0 ? 1f : (mods & W3KeyMods.BackFlip) != 0 ? -1f : 0f;
            if (n < 1 || n > MaxTaps || !ValidMods(mods)) return new W3KeyDecode(W3KeyKind.Invalid, -1, null, null, n * 180, fd, endsBack);
            if (mods == W3KeyMods.None && n <= 2) return new W3KeyDecode(W3KeyKind.Legacy, -1, LegacyCode(startBack, n, false), null, n * 180, 0f, endsBack);
            for (int i = 0; i < Rows.Length; i++)
            {
                W3KeyRow r = Rows[i];
                if (r.mods == mods && r.n == n && r.startBack == startBack)
                    return new W3KeyDecode(W3KeyKind.Charted, W3TrickRules.IndexOf(r.code), r.code, r.name, r.Degrees, fd, endsBack);
            }
            return new W3KeyDecode(W3KeyKind.Uncharted, -1, null, n * 180 + " deg" + (mods == 0 ? "" : " " + mods), n * 180, fd, endsBack);
        }
    }

    /// <summary>Q/E / swipe / stick chain: tap 1 begins an 180 immediately (live latency), further same-direction taps within
    /// ChainWindowS EXTEND the running spin (+180 each, up to 720). The chord is latched at tap 1. Pure state machine.</summary>
    public struct W3Chain
    {
        public bool active; public int dir, n; public float lastT; public W3KeyMods mods; public bool startBack;

        public W3TapResult Tap(float now, int tapDir, W3KeyMods held, bool facingBack, bool busy)
        {
            if (tapDir == 0) return W3TapResult.Ignored;
            if (active && tapDir == dir && now - lastT < W3TrickKeys.ChainWindowS)
            {
                if (n >= W3TrickKeys.MaxTaps) return W3TapResult.Ignored;
                n++; lastT = now; return W3TapResult.Extend;
            }
            if (busy) return W3TapResult.Ignored;                 // a spin / slide is running and this is not a chain tap
            if (!W3TrickKeys.ValidMods(held)) return W3TapResult.Ignored;
            active = true; dir = tapDir; n = 1; lastT = now; mods = held; startBack = facingBack;
            return W3TapResult.Begin;
        }
        /// <summary>true when Tap(now, tapDir, ...) would return Extend (same direction, inside the chain window, not at MaxTaps). Pure, no state change.</summary>
        public bool WouldExtend(float now, int tapDir) => tapDir != 0 && active && tapDir == dir && now - lastT < W3TrickKeys.ChainWindowS && n < W3TrickKeys.MaxTaps;
        /// <summary>true when Tap(now, tapDir, held, ..., busy) would return Begin (a fresh spin start: not a chain extension, not busy, valid chord). Pure, no state change.</summary>
        public bool WouldBegin(float now, int tapDir, W3KeyMods held, bool busy)
            => tapDir != 0 && !(active && tapDir == dir && now - lastT < W3TrickKeys.ChainWindowS) && !busy && W3TrickKeys.ValidMods(held);
        public void Reset() { this = default; }
    }
}
