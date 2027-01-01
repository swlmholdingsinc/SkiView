#if SKIVIEW_PREPASS_INTRO
using System;
using System.Globalization;

namespace SkiView.PrePassIntro
{
    // Wave 4 B1 Pre-Pass Skier Intro Card (Mamta spec 01, md5 7e03b8a9). Pure C#, no UnityEngine: flag, tokens, layout math,
    // text mapping (cold path, once per run start), PB decode, card animation state machine and the show / suppress director.
    //
    // Data (hot = touched every rendered frame):
    //   IntroFrame  hot   ~10 bytes of bools + 1 byte event, built by the overlay from read-only game / UI state.
    //   IntroCard   hot   state (byte), T (s, 0..1.8), Elapsed (s), Alpha (0..1), OffsetX (px, -SlidePx..0), From (alpha at skip).
    //   IntroDirector hot armed flag + last event (-1 = none yet).
    //   IntroSetup / IntroLines cold: built once when the card fires (strings allocate here only).
    //
    // Card state machine: Hidden -> In -> Hold -> Out -> Hidden. Skip (any input, Elapsed >= SkipAfterS) jumps In/Hold -> Out with a
    // SkipS fade from the current alpha. Kill (menu / discipline switch / scene) -> Hidden at once.
    // Invariants (asserted by the tests over a 200k-frame fuzz): 0 <= Alpha <= 1; Hidden => Alpha == 0; reduced => OffsetX == 0;
    // Elapsed of one showing <= TotalS + last dt; one fire per arm; never visible on a menu frame.

    public static class IntroFlag
    {
        /// <summary>Runtime switch when compiled in: env SKIVIEW_PREPASS_INTRO, then ?intro= / -intro (last wins). Default on.</summary>
        public static bool Resolve(string env, string arg) { return Apply(Apply(true, env), arg); }
        static bool Apply(bool v, string s)
        {
            if (s == null) return v;
            s = s.Trim();
            if (s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "no", StringComparison.OrdinalIgnoreCase)) return false;
            if (s == "1" || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "yes", StringComparison.OrdinalIgnoreCase)) return true;
            return v;
        }
    }

    public enum IntroEvent : byte { Slalom = 0, Jump = 1, Trick = 2 }

    /// <summary>Broadcast look. Colours are the r12 sv-tokens.uss values (ink-800 plate, ink-700 pill, gold, text / text-2 / text-3), RGBA8888.</summary>
    public static class IntroTokens
    {
        public const uint Plate = 0x0B1622EBu, Pill = 0x132235FFu, Gold = 0xFFC93CFFu, Text = 0xF4F6F8FFu, Text2 = 0xB4BFCBFFu, Text3 = 0x7F8C9AFFu;
        public const float LeftPx = 32f, BottomPx = 36f, StripPx = 6f, PadX = 22f, PadY = 14f, RowGap = 6f, PillGap = 12f, PillPadX = 14f, PillPadY = 6f, PillBorder = 2f;
        public const float MicroFont = 18f, TitleFont = 48f, CaptionFont = 22f, PillFont = 24f, MinTitleFont = 28f;
        public const float CompactBelowPx = 900f, CompactFontScale = 0.88f, CompactMaxWidthPct = 78f, WideMaxWidthPct = 46f, SlidePx = 28f;
        public static float R(uint c) { return ((c >> 24) & 0xFF) / 255f; }
        public static float G(uint c) { return ((c >> 16) & 0xFF) / 255f; }
        public static float B(uint c) { return ((c >> 8) & 0xFF) / 255f; }
        public static float A(uint c) { return (c & 0xFF) / 255f; }
    }

    public static class IntroLayout
    {
        /// <summary>Phone-L / small screens: panel width under 900 px.</summary>
        public static bool Compact(float panelW) { return !(panelW >= IntroTokens.CompactBelowPx); }
        public static float FontScale(bool compact) { return compact ? IntroTokens.CompactFontScale : 1f; }
        /// <summary>Max card width, % of the safe box: 78% compact (spec), 46% wide so the card stays left of the centred skier.</summary>
        public static float MaxWidthPct(bool compact) { return compact ? IntroTokens.CompactMaxWidthPct : IntroTokens.WideMaxWidthPct; }
        /// <summary>Bottom offset: 36 px, lifted above the desktop key-prompt strip (.sv-keys19, bottom 8 px) when it is shown.</summary>
        public static float Bottom(float keysStripH) { return keysStripH > 0f && !float.IsNaN(keysStripH) && !float.IsInfinity(keysStripH) ? 8f + keysStripH + 12f : IntroTokens.BottomPx; }
        /// <summary>Phone-L: when the name cannot fit beside the PB caption even at the title floor, the PB drops under the name (no truncation).</summary>
        public static bool StackPb(int nameChars, int pbChars, float rowPx, float scale)
        {
            float side = rowPx - 32f - TextWidth(pbChars, IntroTokens.CaptionFont * scale);
            return TextWidth(nameChars, IntroTokens.MinTitleFont * scale) > side;
        }
        /// <summary>Conservative width of an all-caps condensed line (0.56 em per char), for the no-truncation checks.</summary>
        public static float TextWidth(int chars, float font) { return chars * font * 0.56f; }
        /// <summary>Title font that fits the name in availPx without truncation (never above base, never under MinTitleFont * scale).</summary>
        public static float FitTitle(int chars, float availPx, float scale)
        {
            float bas = IntroTokens.TitleFont * scale, min = IntroTokens.MinTitleFont * scale;
            if (chars <= 0 || !(availPx > 0f)) return bas;
            float fit = availPx / (chars * 0.56f);
            return fit >= bas ? bas : fit <= min ? min : fit;
        }
    }

    /// <summary>Everything the card text needs, gathered once at the fire frame (cold).</summary>
    public struct IntroSetup
    {
        public IntroEvent ev;
        public string lake, name, division, round;   // lake upper-case display name; division id (open-men / open-women); round null = "PRO TOUR"
        public int seed, trickPass, ropeIdx, mph;      // seed 0 = omit (outside Season)
        public float ropeM, kmh, rampM, jumpRopeM;
        public bool metric;                            // Settings units = km/h: active unit first
    }

    /// <summary>Stored local PB for the event at this lake. has = false: FIRST RUN. ok = false: prefs read failed (caption hidden).</summary>
    public struct IntroPb
    {
        public bool has, ok; public int rope; public float buoys, metres, points;
    }

    public struct IntroLines
    {
        public string topLeft, topRight, name, pb, pill1, pill2Primary, pill2Secondary;
    }

    public interface IIntroPrefs
    {
        bool Has(string key);
        int GetInt(string key, int def);
        float GetFloat(string key, float def);
    }

    public static class IntroText
    {
        public const string DefaultRound = "PRO TOUR", FirstRun = "FIRST RUN", Sep = " · ";
        public static readonly string[] RopeLabel = { "15 OFF", "22 OFF", "28 OFF", "32 OFF", "35 OFF", "38 OFF", "39.5 OFF", "41 OFF", "43 OFF" };
        public static readonly float[] RopeM = { 18.25f, 16.0f, 14.25f, 13.0f, 12.0f, 11.25f, 10.75f, 10.25f, 9.75f };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static int ClampRope(int r) { return r < 0 ? 0 : r > 8 ? 8 : r; }
        public static string Division(string id) { return id == "open-women" ? "OPEN WOMEN" : "OPEN MEN"; }
        /// <summary>Same half-ball rule as Logic.SlalomBest.Balls.</summary>
        public static string Balls(float b)
        {
            if (float.IsNaN(b) || b < 0f) b = 0f; if (b > 6f) b = 6f;
            int w = (int)Math.Floor(b + 1e-3f);
            return (b - w >= 0.49f) ? w.ToString(Inv) + ".5" : w.ToString(Inv);
        }
        public static int Feet(float m) { return (int)Math.Floor(m / 0.3048 + 0.5); }
        public static int MphToKmh(int mph) { return (int)Math.Round(mph * 1.609344, MidpointRounding.AwayFromZero); }

        /// <summary>Same decode as Logic.SlalomBest.FormatPacked: exact multiple of 6 = full pass at the previous rope.</summary>
        public static bool DecodePacked(float score, out int rope, out float balls)
        {
            rope = 0; balls = 0f;
            if (!(score >= 0f)) return false;
            balls = (score % 6f < 0.01f && score > 0f) ? 6f : score % 6f;
            rope = ClampRope((int)Math.Floor((score - 0.01f) / 6f));
            return true;
        }

        /// <summary>Reads the r12 PB keys (UI/SkiViewUI.P19.cs sv.pb.lake[.rope|.buoys], Logic/RecordBest.cs sv.best.event.lake). Never throws.</summary>
        public static IntroPb LoadPb(IIntroPrefs p, IntroEvent ev, string lake)
        {
            var r = new IntroPb();
            if (p == null || lake == null) return r;
            try
            {
                if (ev == IntroEvent.Slalom)
                {
                    string k = "sv.pb." + lake;
                    if (p.Has(k + ".rope")) { r.rope = ClampRope(p.GetInt(k + ".rope", 0)); r.buoys = p.GetFloat(k + ".buoys", 0f); r.has = true; }
                    else r.has = DecodePacked(p.GetFloat(k, -1f), out r.rope, out r.buoys);
                }
                else if (ev == IntroEvent.Jump) { r.metres = p.GetFloat("sv.best.jump." + lake, -1f); r.has = r.metres > 0f && !float.IsInfinity(r.metres); }
                else { r.points = p.GetFloat("sv.best.trick." + lake, -1f); r.has = r.points > 0f && !float.IsInfinity(r.points); }
                r.ok = true;
            }
            catch (Exception) { r = new IntroPb(); }
            return r;
        }

        public static string PbLine(IntroEvent ev, in IntroPb pb)
        {
            if (!pb.ok) return null;
            if (!pb.has) return FirstRun;
            if (ev == IntroEvent.Slalom)
            {
                int r = ClampRope(pb.rope);
                return "PB: " + Balls(pb.buoys) + " @ " + RopeM[r].ToString("0.00", Inv) + " m (" + RopeLabel[r] + ")";
            }
            if (ev == IntroEvent.Jump) return "PB: " + pb.metres.ToString("0.0", Inv) + " m (" + Feet(pb.metres).ToString(Inv) + " ft)";
            return "PB: " + ((int)Math.Round(pb.points, MidpointRounding.AwayFromZero)).ToString("N0", Inv) + " PTS";
        }

        /// <summary>Field mapping by discipline (spec table). Cold: called once when the card fires.</summary>
        public static void Build(in IntroSetup s, in IntroPb pb, ref IntroLines o)
        {
            string lake = string.IsNullOrEmpty(s.lake) ? "SKI VIEW" : s.lake, div = Division(s.division);
            string round = string.IsNullOrEmpty(s.round) ? DefaultRound : s.round;
            o.name = string.IsNullOrEmpty(s.name) ? "SKIER" : s.name.ToUpperInvariant();
            o.pb = PbLine(s.ev, pb);
            if (s.ev == IntroEvent.Slalom)
            {
                int r = ClampRope(s.ropeIdx), kmh = MphToKmh(s.mph);
                o.topLeft = round + Sep + lake;
                o.topRight = s.seed > 0 ? "SEED #" + s.seed.ToString(Inv) + Sep + div : div;
                o.pill1 = RopeM[r].ToString("0.00", Inv) + " m" + Sep + RopeLabel[r];
                string k = kmh.ToString(Inv) + " km/h", m = s.mph.ToString(Inv) + " MPH";
                o.pill2Primary = s.metric ? k : m; o.pill2Secondary = Sep + (s.metric ? m : k);
            }
            else if (s.ev == IntroEvent.Jump)
            {
                o.topLeft = round + Sep + lake; o.topRight = div;
                o.pill1 = s.rampM.ToString("0.00", Inv) + " m RAMP" + Sep + s.jumpRopeM.ToString("0.0", Inv) + " m";
                string k = s.kmh.ToString("0.0", Inv) + " km/h", m = ((int)Math.Round(s.kmh / 1.609344, MidpointRounding.AwayFromZero)).ToString(Inv) + " MPH";
                o.pill2Primary = s.metric ? k : m; o.pill2Secondary = Sep + (s.metric ? m : k);
            }
            else
            {
                int p = s.trickPass < 1 ? 1 : s.trickPass > 2 ? 2 : s.trickPass;
                o.topLeft = "PASS " + p.ToString(Inv) + " OF 2" + Sep + lake; o.topRight = div;
                o.pill1 = s.ropeM.ToString("0.0", Inv) + " m ROPE";
                string k = s.kmh.ToString("0", Inv) + " km/h", m = (s.kmh / 1.609344).ToString("0.0", Inv) + " MPH";
                o.pill2Primary = s.metric ? k : m; o.pill2Secondary = Sep + (s.metric ? m : k);
            }
        }
    }

    /// <summary>Card animation. Times in seconds of unscaled time. Total 1.8 s: 0.22 in, 1.36 hold, 0.22 out (reduced: 0.18 / 1.44 / 0.18).</summary>
    public sealed class IntroCard
    {
        public const byte Hidden = 0, In = 1, Hold = 2, Out = 3;
        public const float InS = 0.22f, HoldS = 1.36f, OutS = 0.22f, TotalS = InS + HoldS + OutS;
        public const float ReducedS = 0.18f, ReducedHoldS = TotalS - 2f * ReducedS, SkipAfterS = 0.5f, SkipS = 0.12f;
        public byte State; public float T, Elapsed, Alpha, OffsetX; float from = 1f, outLen = OutS; bool reducedAtStart;
        public bool Visible => State != Hidden;
        public int AlphaQ => (int)(Alpha * 32f + 0.5f);

        public void Show(bool reduced) { State = In; T = 0f; Elapsed = 0f; Alpha = 0f; from = 1f; outLen = reduced ? ReducedS : OutS; reducedAtStart = reduced; OffsetX = reduced ? 0f : -IntroTokens.SlidePx; }
        public void Kill() { State = Hidden; T = 0f; Elapsed = 0f; Alpha = 0f; OffsetX = 0f; }

        /// <summary>One rendered frame. skip = any player input this frame. Never allocates.</summary>
        public void Tick(float dt, bool reduced, bool skip)
        {
            if (State == Hidden) return;
            if (!(dt >= 0f)) dt = 0f;   // NaN / negative
            if (dt > 1f) dt = 1f;
            reduced |= reducedAtStart;
            if (skip && State != Out && Elapsed >= SkipAfterS) { from = Alpha; State = Out; T = 0f; outLen = SkipS; }
            T += dt; Elapsed += dt;
            float fin = reduced ? ReducedS : InS, hold = reduced ? ReducedHoldS : HoldS;
            for (int guard = 0; guard < 3; guard++)
            {
                if (State == In && T >= fin) { T -= fin; State = Hold; from = 1f; outLen = reduced ? ReducedS : OutS; continue; }
                if (State == Hold && T >= hold) { T -= hold; State = Out; from = 1f; continue; }
                if (State == Out && T >= outLen) { Kill(); return; }
                break;
            }
            if (State == In)
            {
                float x = T / fin; if (x > 1f) x = 1f;
                float e = reduced ? x : 1f - (1f - x) * (1f - x) * (1f - x);   // reduced: pure linear cross-fade
                Alpha = e; OffsetX = reduced ? 0f : -IntroTokens.SlidePx * (1f - e);
            }
            else if (State == Hold) { Alpha = 1f; OffsetX = 0f; }
            else
            {
                float x = T / outLen; if (x > 1f) x = 1f;
                Alpha = from * (1f - x); OffsetX = 0f;   // fade-out never slides (spec: fade aligned to the bow-rise)
            }
            if (Alpha < 0f) Alpha = 0f; else if (Alpha > 1f) Alpha = 1f;
        }
    }

    /// <summary>One rendered frame of read-only inputs.</summary>
    public struct IntroFrame
    {
        public IntroEvent ev;
        public bool menu, title, atRunStart, tutorial, clinic, capture, input, reduced;
        public float dt;
    }

    /// <summary>When the card fires. Armed at boot / scene load, whenever the title screen is open, and on a discipline switch.
    /// The first gameplay (no menu) frame after arming consumes the arm: it fires only if the run is at its first pass (slalom
    /// pre-pass, jump pass 1 approach, trick pass 1 armed) and nothing suppresses it (capture args, tutorial, clinic).
    /// RETRY PASS / RESTART chains never re-arm (no title, same discipline), so retries stay card-free.</summary>
    public sealed class IntroDirector
    {
        public readonly IntroCard Card = new IntroCard();
        public bool Armed { get; private set; } = true;
        public int Fires { get; private set; }
        int lastEv = -1;

        public void Reset() { Armed = true; lastEv = -1; Card.Kill(); }

        /// <summary>Returns true on the frame the card must be (re)built and shown. Card is already in In when it returns true.</summary>
        public bool Tick(in IntroFrame f)
        {
            if (f.title) Armed = true;
            int ev = (int)f.ev;
            if (ev != lastEv) { if (lastEv >= 0) Armed = true; lastEv = ev; Card.Kill(); }
            if (f.menu) { Card.Kill(); return false; }
            bool fire = false;
            if (Armed)
            {
                Armed = false;
                if (f.atRunStart && !f.capture && !f.tutorial && !f.clinic) { Card.Show(f.reduced); fire = true; Fires++; }
            }
            if (!fire) Card.Tick(f.dt, f.reduced, f.input);
            return fire;
        }
    }
}
#endif
