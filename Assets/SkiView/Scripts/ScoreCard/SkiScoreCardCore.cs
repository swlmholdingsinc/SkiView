#if SKIVIEW_SCORE_CARD
using System;
using System.Globalization;

namespace SkiView.ScoreCard
{
    // Wave 4 B3 Post-Run Official Score Card + PB / Record Banner (Mamta spec 03, md5 f180f712). Pure C#, no UnityEngine:
    // runtime flag, tokens, official notation (cold: the results-open frame only), banner eligibility, round ladder, banner
    // animation state machine, show / fill director and the Miles Brooks stinger contract.
    //
    // Data (hot = touched every rendered frame while the build has the define):
    //   ScFrame     hot   visible flag, result key (int), reduced flag, dt.
    //   ScBannerAnim hot  state (byte), T (s), Alpha (0..1), OffsetY (px, SlidePx..0), shimmer phase.
    //   ScDirector  hot   shown flag, last filled key, fill / cue counters.
    //   ScInput / ScLines / ScLadder cold: built on the results-open frame only (strings allocate there and nowhere else).
    //
    // Banner state machine: Hidden -> In -> Hold -> Hidden (Kill). Show(reduced): reduced = opacity fade (FadeS, OffsetY 0,
    // no shimmer); else slide-in from SlidePx over SlideS. ShowInstant (re-show of the same result) = Hold at once, no cue.
    // Invariants (asserted over a 300k-frame fuzz): 0 <= Alpha <= 1; Hidden => Alpha == 0; reduced => OffsetY == 0 and ShimmerQ == 0;
    // one fill and at most one stinger cue per distinct result key; never visible while the frame is not visible.
    // Eligibility gate: clinic / assisted / deep-link (session blocked) never yield PERSONAL BEST or COURSE RECORD.

    public static class ScoreCardFlag
    {
        /// <summary>Runtime switch when compiled in: env SKIVIEW_SCORE_CARD, then ?scorecard= / -scorecard (last wins). Default on.</summary>
        public static bool Resolve(string env, string arg) { return Apply(Apply(true, env), arg); }
        public static bool Apply(bool v, string s)
        {
            if (s == null) return v;
            s = s.Trim();
            if (s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "no", StringComparison.OrdinalIgnoreCase)) return false;
            if (s == "1" || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "yes", StringComparison.OrdinalIgnoreCase)) return true;
            return v;
        }
    }

    public enum ScEvent : byte { Slalom = 0, Jump = 1, Trick = 2 }

    /// <summary>Banner row, highest priority first. None = eligible run that is not cleared / PB / record (no banner row).</summary>
    public enum ScHeader : byte { None = 0, CourseRecord = 1, PersonalBest = 2, PassCleared = 3, Clinic = 4, Practice = 5 }

    // ---------------- Miles Brooks stinger contract ----------------
    /// <summary>Which stinger the card asks for. PassCleared is raised for completeness; spec 03 says "no fanfare" for it.</summary>
    public enum ScoreCardStinger : byte { None = 0, PassCleared = 1, PersonalBest = 2, CourseRecord = 3 }

    /// <summary>One cue, plain data (16 bytes, no references): raised once per new result, on the frame the banner starts.</summary>
    public struct ScoreCardCue
    {
        public ScoreCardStinger Stinger;
        public ScEvent Event;
        /// <summary>SkiViewGame.ReducedMotion at the cue: the banner fades instead of sliding (same start frame).</summary>
        public bool ReducedMotion;
        /// <summary>Seconds from the cue to the banner landing (slide end / fade end): sync a hit point to it.</summary>
        public float LandS;
        /// <summary>1-based cue counter since boot.</summary>
        public int Seq;
    }

    /// <summary>Subscribe to Cue for PB / Course Record / Pass Cleared stingers. Main thread, no allocation per raise (struct argument).
    /// DefaultBridge = true: the overlay also plays the built-in SkiAudio cues (PB -> PersonalBest(); CR -> "ui_course_record",
    /// falling back to PersonalBest() if the bank has no such clip; Pass Cleared -> nothing). Set DefaultBridge = false to own playback.</summary>
    public static class ScoreCardStingers
    {
        public static event Action<ScoreCardCue> Cue;
        public static bool DefaultBridge = true;
        public static int Raised { get; private set; }
        public static ScoreCardStinger For(ScHeader h)
        {
            return h == ScHeader.CourseRecord ? ScoreCardStinger.CourseRecord : h == ScHeader.PersonalBest ? ScoreCardStinger.PersonalBest
                 : h == ScHeader.PassCleared ? ScoreCardStinger.PassCleared : ScoreCardStinger.None;
        }
        /// <summary>Raises a cue for h (nothing for None / Clinic / Practice). Returns the cue raised (Stinger None if none).</summary>
        public static ScoreCardCue Raise(ScHeader h, ScEvent ev, bool reduced)
        {
            var c = new ScoreCardCue { Stinger = For(h), Event = ev, ReducedMotion = reduced, LandS = reduced ? ScTokens.FadeS : ScTokens.SlideS };
            if (c.Stinger == ScoreCardStinger.None) return c;
            Raised++; c.Seq = Raised;
            var hnd = Cue; if (hnd != null) hnd(c);
            return c;
        }
        /// <summary>Tests only.</summary>
        public static void ResetForTests() { Raised = 0; Cue = null; DefaultBridge = true; }
    }

    /// <summary>Broadcast look, RGBA8888. Plate / text from r12 sv-tokens (ink-800, text, text-2); banner colours per spec 03.</summary>
    public static class ScTokens
    {
        public const uint Plate = 0x0B1622F2u, Text = 0xF4F6F8FFu, Text2 = 0xB4BFCBFFu, Ink = 0x0B1622FFu;
        public const uint Gold = 0xFFC93CFFu, Platinum = 0xE6E8EBFFu, Crimson = 0xC8102EFFu, Emerald = 0x1FA971FFu, Slate = 0x5B6876FFu, Pill = 0x132235FFu, PillClean = 0x1FA97133u;
        public const float BannerFont = 30f, MicroFont = 18f, HeroFont = 64f, CaptionFont = 22f, PillFont = 20f, WordmarkFont = 14f;
        public const float SlideS = 0.35f, FadeS = 0.20f, SlidePx = -36f, ShimmerPeriodS = 1.6f;
        public static float R(uint c) { return ((c >> 24) & 0xFF) / 255f; }
        public static float G(uint c) { return ((c >> 16) & 0xFF) / 255f; }
        public static float B(uint c) { return ((c >> 8) & 0xFF) / 255f; }
        public static float A(uint c) { return (c & 0xFF) / 255f; }
        /// <summary>Banner fill: record = crimson with platinum shimmer, PB = gold, cleared = emerald, clinic / practice = slate.</summary>
        public static uint BannerFill(ScHeader h)
        {
            return h == ScHeader.CourseRecord ? Crimson : h == ScHeader.PersonalBest ? Gold : h == ScHeader.PassCleared ? Emerald : Slate;
        }
        /// <summary>Banner text colour: ink on gold, text elsewhere.</summary>
        public static uint BannerText(ScHeader h) { return h == ScHeader.PersonalBest ? Ink : Text; }
    }

    /// <summary>Stored local PB for the event at this lake, read before the results screen saves a new one. has = false: none yet.</summary>
    public struct ScPb
    {
        public bool has; public int rope; public float buoys, metres, points;
    }

    /// <summary>Everything the card needs, gathered once on the results-open frame (cold).</summary>
    public struct ScInput
    {
        public ScEvent ev;
        public float buoys; public int rope; public bool clean, exitGate; public string why;   // slalom (SkierSim.PassResult)
        public float metres; public int jumpAssisted;                                           // jump: best SCORED (unassisted) distance, assisted count
        public int trickTotal, trickP1, trickP2;                                                 // trick
        public float mph, kmh, rampM, ropeM, gateS;                                              // setup; gateS NaN = no boat time (B4)
        public string lake, division;                                                            // lake display name, division id
        public bool clinic, assisted, sessionBlocked, leaderboardEligible, metric;
        public ScPb pb;
    }

    public static class ScRules
    {
        public const float Eps = 0.01f;
        /// <summary>May this run set a PB at all (same gate r12 uses before it saves): not clinic, not deep link, not assisted.</summary>
        public static bool Eligible(in ScInput s) { return !s.clinic && !s.sessionBlocked && !s.assisted; }
        public static int ClampRope(int r) { return r < 0 ? 0 : r > 8 ? 8 : r; }
        public static float ClampBuoys(float b) { return float.IsNaN(b) || b < 0f ? 0f : b > 6f ? 6f : b; }
        /// <summary>Same as Logic.SlalomBest.Pack.</summary>
        public static float Pack(int rope, float buoys) { return ClampRope(rope) * 6f + ClampBuoys(buoys); }
        /// <summary>Same as Logic.JumpDistanceBest.Round.</summary>
        public static float RoundM(float m) { return float.IsNaN(m) || m < 0f ? 0f : (float)(Math.Round(m * 10.0, MidpointRounding.AwayFromZero) / 10.0); }
        /// <summary>The run's comparable score: slalom packed, jump metres (0.1 m), trick points.</summary>
        public static float Score(in ScInput s)
        {
            return s.ev == ScEvent.Slalom ? Pack(s.rope, s.buoys) : s.ev == ScEvent.Jump ? RoundM(s.metres) : s.trickTotal;
        }
        /// <summary>Stored best in the same unit, -1 = none.</summary>
        public static float PbValue(in ScPb p, ScEvent ev)
        {
            if (!p.has) return -1f;
            return ev == ScEvent.Slalom ? Pack(p.rope, p.buoys) : ev == ScEvent.Jump ? p.metres : p.points;
        }
        /// <summary>Same comparisons as r12 Logic (SlalomBest.IsBetter, JumpDistanceBest.IsBetter, TrickBest.IsBetter), eligibility first.</summary>
        public static bool NewPb(in ScInput s)
        {
            if (!Eligible(s)) return false;
            float prev = PbValue(s.pb, s.ev), v = Score(s);
            if (s.ev == ScEvent.Slalom) return v > prev + Eps;
            return v > 0f && v > prev + Eps;
        }
        /// <summary>Header for the banner row (spec 03 hierarchy). A course record also needs LeaderboardEligible and a known record.</summary>
        public static ScHeader Header(in ScInput s)
        {
            if (s.clinic) return ScHeader.Clinic;
            if (!Eligible(s)) return ScHeader.Practice;
            bool pb = NewPb(s);
            if (pb && s.leaderboardEligible && ScCourseRecords.TryGet(s.ev, s.lake, s.division, out float cr) && Score(s) > cr + Eps) return ScHeader.CourseRecord;
            if (pb) return ScHeader.PersonalBest;
            if (s.ev == ScEvent.Slalom && s.clean && ClampBuoys(s.buoys) >= 5.99f) return ScHeader.PassCleared;
            return ScHeader.None;
        }
    }

    /// <summary>Course records per event and division (local, offline). A record = beats max(this table, the stored PB): the PB is already
    /// the best local score, so no extra save is needed. VALUES ARE AUTHORED PLACEHOLDERS for Mamta's sign-off (a synced source can
    /// replace TryGet later; nothing here touches the network). Slalom = packed rope * 6 + buoys; jump = metres; trick = points.</summary>
    public static class ScCourseRecords
    {
        // [0] open-men, [1] open-women
        public static readonly float[] Slalom = { 8 * 6f + 2.5f, 7 * 6f + 4f };   // 2.5 @ 9.75 m (43 OFF) / 4 @ 10.25 m (41 OFF)
        public static readonly float[] Jump = { 68.0f, 52.0f };
        public static readonly float[] Trick = { 6000f, 5000f };
        public static int Div(string id) { return id == "open-women" ? 1 : 0; }
        public static bool TryGet(ScEvent ev, string lake, string division, out float value)
        {
            var t = ev == ScEvent.Slalom ? Slalom : ev == ScEvent.Jump ? Jump : Trick;
            value = t[Div(division)];
            return !string.IsNullOrEmpty(lake) && value > 0f;
        }
    }

    /// <summary>Round ladder: one pill per rope length skied this run (retry at the same rope replaces it; a shorter-to-longer rope = new run).</summary>
    public sealed class ScLadder
    {
        public const int Cap = 12;
        public readonly byte[] Rope = new byte[Cap];
        public readonly float[] Buoys = new float[Cap];
        public readonly bool[] Clean = new bool[Cap];
        public int Count { get; private set; }
        int lastId = int.MinValue;
        public void Reset() { Count = 0; lastId = int.MinValue; }
        /// <summary>Adds the pass with result id (SkierSim.PassResult.id). Same id twice = ignored (re-shown results). Returns true if added.</summary>
        public bool Push(int id, int rope, float buoys, bool clean)
        {
            if (id == lastId) return false;
            lastId = id;
            byte r = (byte)ScRules.ClampRope(rope);
            if (Count > 0 && r < Rope[Count - 1]) Count = 0;
            if (Count > 0 && Rope[Count - 1] == r) Count--;
            if (Count == Cap)
            {
                for (int i = 1; i < Cap; i++) { Rope[i - 1] = Rope[i]; Buoys[i - 1] = Buoys[i]; Clean[i - 1] = Clean[i]; }
                Count--;
            }
            Rope[Count] = r; Buoys[Count] = ScRules.ClampBuoys(buoys); Clean[Count] = clean && ScRules.ClampBuoys(buoys) >= 5.99f; Count++;
            return true;
        }
    }

    public sealed class ScLines
    {
        public string banner, top, hero, heroSecondary, delta, sub, breakdown, prev;
        public bool prevIsFall;
        public int ladderCount;
        public readonly string[] ladder = new string[ScLadder.Cap];
        public readonly bool[] ladderClean = new bool[ScLadder.Cap];
        public ScHeader header;
    }

    /// <summary>Official notation (spec 03). Cold: runs on the results-open frame only.</summary>
    public static class ScText
    {
        public const string Wordmark = "Ski View\u2122", Sep = " \u00B7 ", Check = "\u2713", Star = "\u2605";
        public static readonly string[] RopeLabel = { "15 OFF", "22 OFF", "28 OFF", "32 OFF", "35 OFF", "38 OFF", "39.5 OFF", "41 OFF", "43 OFF" };
        public static readonly float[] RopeM = { 18.25f, 16.0f, 14.25f, 13.0f, 12.0f, 11.25f, 10.75f, 10.25f, 9.75f };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Same half-ball rule as Logic.SlalomBest.Balls: whole buoys drop ".0", half buoys keep ".5".</summary>
        public static string Balls(float b)
        {
            b = ScRules.ClampBuoys(b);
            int w = (int)Math.Floor(b + 1e-3f);
            return (b - w >= 0.49f) ? w.ToString(Inv) + ".5" : w.ToString(Inv);
        }
        public static string Off(int rope) { string l = RopeLabel[ScRules.ClampRope(rope)]; return l.Substring(0, l.Length - 4); }
        /// <summary>"3 @ 10.25 m (41 OFF)".</summary>
        public static string Slalom(float buoys, int rope)
        {
            int r = ScRules.ClampRope(rope);
            return Balls(buoys) + " @ " + RopeM[r].ToString("0.00", Inv) + " m (" + RopeLabel[r] + ")";
        }
        public static int Feet(float m) { return float.IsNaN(m) || m <= 0f ? 0 : (int)Math.Floor(m / 0.3048f + 0.5f); }
        public static string Metres(float m) { return ScRules.RoundM(m).ToString("0.0", Inv) + " m"; }
        public static string FeetText(float m) { return Feet(m).ToString(Inv) + " ft"; }
        /// <summary>Active unit first: metric "70.7 m" + "232 ft", else "232 ft" + "70.7 m".</summary>
        public static void Jump(float m, bool metric, out string primary, out string secondary)
        {
            primary = metric ? Metres(m) : FeetText(m); secondary = metric ? FeetText(m) : Metres(m);
        }
        /// <summary>"+1.4 m vs PB" / "-3 ft vs PB" in the active unit. null when there is no previous PB or no scored jump.</summary>
        public static string JumpDelta(float m, in ScPb pb, bool metric)
        {
            if (!pb.has || !(pb.metres > 0f) || !(m > 0f)) return null;
            if (metric)
            {
                double d = Math.Round((ScRules.RoundM(m) - ScRules.RoundM(pb.metres)) * 10.0, MidpointRounding.AwayFromZero) / 10.0;
                return (d < 0 ? "-" : "+") + Math.Abs(d).ToString("0.0", Inv) + " m vs PB";
            }
            int f = Feet(m) - Feet(pb.metres);
            return (f < 0 ? "-" : "+") + Math.Abs(f).ToString(Inv) + " ft vs PB";
        }
        public static string Points(int p) { return (p < 0 ? 0 : p).ToString("N0", Inv) + " PTS"; }
        public static string Grouped(int p) { return (p < 0 ? 0 : p).ToString("N0", Inv); }
        public static int Kmh(float mph) { return float.IsNaN(mph) || mph < 0f ? 0 : (int)Math.Round(mph * 1.609344, MidpointRounding.AwayFromZero); }
        public static int Mph(float kmh) { return float.IsNaN(kmh) || kmh < 0f ? 0 : (int)Math.Round(kmh / 1.609344, MidpointRounding.AwayFromZero); }
        public static int MphI(float mph) { return float.IsNaN(mph) || mph < 0f ? 0 : (int)Math.Round(mph, MidpointRounding.AwayFromZero); }
        static string Speed(int mph, int kmh, bool metric)
        {
            string a = mph.ToString(Inv) + " MPH", b = kmh.ToString(Inv) + " km/h";
            return metric ? b + Sep + a : a + Sep + b;
        }
        public static string Division(string id) { return id == "open-women" ? "OPEN WOMEN" : "OPEN MEN"; }
        public static string Banner(ScHeader h)
        {
            switch (h)
            {
                case ScHeader.CourseRecord: return Star + "  COURSE RECORD  " + Star;
                case ScHeader.PersonalBest: return Star + "  NEW PERSONAL BEST  " + Star;
                case ScHeader.PassCleared: return "PASS CLEARED";
                case ScHeader.Clinic: return "CLINIC RESULT";
                case ScHeader.Practice: return "PRACTICE RESULT";
                default: return null;
            }
        }
        /// <summary>Fall reason for the "WHY YOU FELL" pill: upper-case, one line, at most 44 chars. null when empty.</summary>
        public static string Why(string why)
        {
            if (string.IsNullOrEmpty(why)) return null;
            var c = why.Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (c.Length == 0) return null;
            if (c.Length > 44) c = c.Substring(0, 43).TrimEnd() + "\u2026";
            return c.ToUpperInvariant();
        }
        public static string LadderPill(int rope, float buoys, bool clean) { return clean ? Off(rope) + Check : Off(rope) + ": " + Balls(buoys); }

        /// <summary>Builds every line for the card. ladder may be null (jump / trick).</summary>
        public static void Build(in ScInput s, ScLadder ladder, ScLines o)
        {
            o.header = ScRules.Header(s);
            o.banner = Banner(o.header);
            string lake = string.IsNullOrEmpty(s.lake) ? "SKI VIEW" : s.lake.ToUpperInvariant();
            o.top = "OFFICIAL SCORE" + Sep + lake + Sep + Division(s.division);
            o.heroSecondary = null; o.delta = null; o.breakdown = null; o.prevIsFall = false; o.ladderCount = 0;
            if (s.ev == ScEvent.Slalom)
            {
                o.hero = Slalom(s.buoys, s.rope);
                int mph = MphI(s.mph);
                o.sub = Speed(mph, Kmh(s.mph), s.metric);
                if (s.gateS > 0f && !float.IsInfinity(s.gateS)) o.sub += Sep + "GATE: " + s.gateS.ToString("0.00", Inv) + " s " + Check;
                string fell = !s.exitGate ? Why(s.why) : null;
                if (fell != null) { o.prev = "WHY YOU FELL: " + fell; o.prevIsFall = true; }
                else o.prev = s.pb.has ? "PREVIOUS PB: " + Slalom(s.pb.buoys, s.pb.rope) : "FIRST OFFICIAL SCORE";
                if (ladder != null)
                {
                    o.ladderCount = ladder.Count;
                    for (int i = 0; i < ladder.Count; i++) { o.ladder[i] = LadderPill(ladder.Rope[i], ladder.Buoys[i], ladder.Clean[i]); o.ladderClean[i] = ladder.Clean[i]; }
                }
            }
            else if (s.ev == ScEvent.Jump)
            {
                Jump(s.metres, s.metric, out o.hero, out o.heroSecondary);
                if (!(s.metres > 0f)) { o.hero = s.jumpAssisted > 0 ? "ASSISTED" : "NO SCORED JUMP"; o.heroSecondary = null; }
                o.delta = JumpDelta(s.metres, s.pb, s.metric);
                int kmh = (int)Math.Round(float.IsNaN(s.kmh) || s.kmh < 0f ? 0f : s.kmh, MidpointRounding.AwayFromZero);
                o.sub = Speed(Mph(s.kmh), kmh, s.metric) + Sep + (float.IsNaN(s.rampM) || s.rampM < 0f ? 0f : s.rampM).ToString("0.00", Inv) + " m RAMP";
                string pj = s.pb.has && s.pb.metres > 0f ? (s.metric ? Metres(s.pb.metres) + Sep + FeetText(s.pb.metres) : FeetText(s.pb.metres) + Sep + Metres(s.pb.metres)) : null;
                o.prev = pj != null ? "PREVIOUS PB: " + pj : "FIRST OFFICIAL SCORE";
            }
            else
            {
                o.hero = Points(s.trickTotal);
                o.breakdown = "P1: " + Grouped(s.trickP1) + Sep + "P2: " + Grouped(s.trickP2);
                int kmh = (int)Math.Round(float.IsNaN(s.kmh) || s.kmh < 0f ? 0f : s.kmh, MidpointRounding.AwayFromZero);
                o.sub = Speed(Mph(s.kmh), kmh, s.metric) + Sep + (float.IsNaN(s.ropeM) || s.ropeM < 0f ? 0f : s.ropeM).ToString("0.0", Inv) + " m ROPE";
                o.prev = s.pb.has && s.pb.points > 0f ? "PREVIOUS PB: " + Points((int)Math.Round(s.pb.points, MidpointRounding.AwayFromZero)) : "FIRST OFFICIAL SCORE";
            }
        }
    }

    /// <summary>Banner animation. Hidden -> In -> Hold. Per frame: no allocation, no branch on strings.</summary>
    public struct ScBannerAnim
    {
        public const byte Hidden = 0, In = 1, Hold = 2;
        public byte State; public float T, Alpha, OffsetY, HoldT; public bool Reduced, Shimmer;
        public bool Visible => State != Hidden;
        public int AlphaQ => (int)(Alpha * 32f + 0.5f);
        /// <summary>Shimmer phase 0..31 (record banner only, Hold only, never with Reduced Motion).</summary>
        public int ShimmerQ => Shimmer && !Reduced && State == Hold ? (int)(HoldT / ScTokens.ShimmerPeriodS * 32f) & 31 : 0;
        public void Show(bool reduced, bool shimmer)
        {
            State = In; T = 0f; HoldT = 0f; Reduced = reduced; Shimmer = shimmer; Alpha = 0f; OffsetY = reduced ? 0f : ScTokens.SlidePx;
        }
        public void ShowInstant(bool reduced, bool shimmer) { State = Hold; T = 0f; HoldT = 0f; Reduced = reduced; Shimmer = shimmer; Alpha = 1f; OffsetY = 0f; }
        public void Kill() { State = Hidden; T = 0f; HoldT = 0f; Alpha = 0f; OffsetY = 0f; }
        public void Tick(float dt, bool reduced)
        {
            if (State == Hidden) return;
            if (!(dt >= 0f)) dt = 0f;
            if (dt > 1f) dt = 1f;
            if (reduced && !Reduced) { Reduced = true; OffsetY = 0f; }
            if (State == Hold) { HoldT += dt; if (HoldT > 3600f) HoldT -= 3600f; Alpha = 1f; OffsetY = 0f; return; }
            T += dt;
            float len = Reduced ? ScTokens.FadeS : ScTokens.SlideS;
            if (T >= len) { State = Hold; HoldT = T - len; Alpha = 1f; OffsetY = 0f; return; }
            float x = T / len;
            float e = Reduced ? x : 1f - (1f - x) * (1f - x) * (1f - x);
            Alpha = e; OffsetY = Reduced ? 0f : ScTokens.SlidePx * (1f - e);
        }
    }

    /// <summary>One rendered frame as the overlay sees it (read-only game / UI state).</summary>
    public struct ScFrame
    {
        public bool visible;   // the r12 results plate is shown and B3 applies (not challenge / tutorial / clinic plate)
        public int key;        // result identity: slalom PassResult.id, jump / trick round counter (event in the top bits)
        public bool reduced; public float dt;
    }

    /// <summary>Decides when to fill (once per distinct result key) and drives the banner. Cold fill work is the caller's.</summary>
    public sealed class ScDirector
    {
        public ScBannerAnim Banner;
        public bool Shown { get; private set; }
        public int Fills { get; private set; }
        int lastKey = int.MinValue;
        bool shimmer;
        /// <summary>Returns true on the frame the caller must build and write the card (new result). Call SetHeader right after.</summary>
        public bool Tick(in ScFrame f)
        {
            if (!f.visible)
            {
                if (Shown) { Shown = false; Banner.Kill(); }
                return false;
            }
            if (!Shown)
            {
                Shown = true;
                if (f.key != lastKey) { lastKey = f.key; Fills++; Banner.Kill(); return true; }
                Banner.ShowInstant(f.reduced, shimmer);
                return false;
            }
            Banner.Tick(f.dt, f.reduced);
            return false;
        }
        /// <summary>After a fill: start the banner for the header (None = no banner row) and raise the stinger cue once.</summary>
        public ScoreCardCue SetHeader(ScHeader h, ScEvent ev, bool reduced)
        {
            shimmer = h == ScHeader.CourseRecord;
            if (h == ScHeader.None) Banner.Kill(); else Banner.Show(reduced, shimmer);
            return ScoreCardStingers.Raise(h, ev, reduced);
        }
        public void Reset() { Shown = false; lastKey = int.MinValue; Banner.Kill(); shimmer = false; }
    }

    /// <summary>When to re-read the stored PB snapshot: never while the results are shown (r12 saves the new PB on the open frame).</summary>
    public struct ScPbSnapshotClock
    {
        public const int Every = 15;
        int t; bool wasShown; int lakeHash; bool primed;
        public bool Due(bool shown, int lakeKey)
        {
            if (shown) { wasShown = true; return false; }
            bool edge = wasShown || !primed || lakeKey != lakeHash; wasShown = false; primed = true; lakeHash = lakeKey;
            if (edge) { t = Every; return true; }
            if (--t <= 0) { t = Every; return true; }
            return false;
        }
    }
}
#endif
