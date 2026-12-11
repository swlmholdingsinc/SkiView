namespace SkiView.Wave3
{
    /// <summary>One chart row. bas/rev in points; rev == bas follows the live Chart convention (SkiViewGame.Trick.cs:70-79). rev == 0 =
    /// the IWWF chart lists no reverse value ("-"): Judge denies a true reverse (NoReverseValue). v2: TWLF (IWWF 2026 9.22 1-ski REV "-").</summary>
    public readonly struct TrickRow
    {
        public readonly string code; public readonly short bas, rev; public readonly bool wake, flip, toe; public readonly TrickPoseMode pose;
        public TrickRow(string code, short bas, short rev, bool wake, bool flip, bool toe, TrickPoseMode pose)
        { this.code = code; this.bas = bas; this.rev = rev; this.wake = wake; this.flip = flip; this.toe = toe; this.pose = pose; }
        public bool Airborne => wake || flip;
    }

    public enum TrickReason : byte
    {
        None, UnknownCode, OutOfTime, OutOfTimeAirborne, RotationIncomplete, NoWakeLift, Repeat, ReverseNeedsBasicSamePass, FlipCap, FellAfterFinish,
        NoReverseValue   // v2: the chart lists no reverse value (rev == 0), e.g. TWLF
    }

    public struct TrickAttempt
    {
        public int row;              // index into W3TrickRules.Table (-1 = unknown)
        public bool reverse;         // the skier asked for the reverse
        public bool rotationOk;      // live CompleteSpin yaw check (<= 25 deg)
        public bool wasAirborne;     // the trick left the water (crest launch)
        public float airPeakM;       // peak height of that air (m); +inf when crest air is off (legacy wake semantics)
        public float clockAtFinish;  // TrickClock when the ski is back on the water (surface: at completion)
    }

    public struct TrickVerdict
    {
        public int row; public bool credited, asReverse; public short pts; public TrickReason reason;
    }

    /// <summary>Wave 3 IWWF 9.08 / 9.15-9.22 trick validation for one 2-pass round. Judge() is pure (reads state, no mutation);
    /// Commit() is the single mutation point. Zero allocation after construction (bitsets over Table rows, &lt;= 64 rows).
    /// State: basRound / revRound (credited anywhere in the round), basPass (basic credited in the current pass), flips, pass.
    /// Invariants: revRound bit set =&gt; basRound bit set; flips &lt;= FlipCap; basPass is a subset of basRound.</summary>
    public sealed class W3TrickRules
    {
        public const int FlipCap = 6;            // IWWF 9.19 (p. 41): max 6 credited flips per round
        public const float ConfirmS = 0.45f;     // [DESIGN TARGET] IWWF 9.16-9.17 post-landing stability confirm

        /// <summary>Live starter 7 (SkiViewGame.Trick.cs ChartPoints, equal to IWWF 9.22 1-ski) + store-deck codes transcribed
        /// 28 Nov 2026 from IWWF Waterski Rules 2026 (Version 1, 1 Mar 2026) rule 9.22 Trick Value Chart Pag. 44-46, 1 SKI columns
        /// (see STORE_CODE_VALUES.md; 10c-store-rules) + the 2026 Amendments 9.22 table (effective 31 Mar 2027; the March 2026
        /// book printed those as "from 1 Nov 2026" on Pag. 47). None of the store-deck add-on rows appear in the amendments table,
        /// so they are the same before and after 31 Mar 2027. Codes still without a cited 9.22 1-ski row (e.g. 5F/5B, W5F, BFLSL..)
        /// stay out of the table: Judge() returns UnknownCode (never guessed).</summary>
        public static readonly TrickRow[] Table =
        {
            new TrickRow("S",       40,   40, false, false, false, TrickPoseMode.SideSlide),
            new TrickRow("B",       60,   60, false, false, false, TrickPoseMode.SurfaceSpin),
            new TrickRow("F",       60,   60, false, false, false, TrickPoseMode.SurfaceSpin),
            new TrickRow("O",       90,   90, false, false, false, TrickPoseMode.HandleWrap),
            new TrickRow("BB",      90,   90, false, false, false, TrickPoseMode.HandleWrap),
            new TrickRow("WB",      80,   80, true,  false, false, TrickPoseMode.WakeSpin),
            new TrickRow("WF",      80,   80, true,  false, false, TrickPoseMode.WakeSpin),
            // 10c-store-rules: store-deck codes, IWWF 9.22 1-ski (Rules 2026 Version 1, Pag. 44-46). Unchanged 31 Mar 2027.
            new TrickRow("WO",     150,  150, true,  false, false, TrickPoseMode.HandleWrap),  // Pag. 45 WAKE TURNS No. 16 360 F-F, 1 SKI 150/150
            new TrickRow("WBB",    150,  150, true,  false, false, TrickPoseMode.HandleWrap),  // Pag. 45 WAKE TURNS No. 17 B-B, 1 SKI 150/150
            new TrickRow("W5B",    310,  310, true,  false, false, TrickPoseMode.HandleWrap),  // Pag. 45 WAKE TURNS No. 18 540 F-B, 1 SKI 310/310
            new TrickRow("TS",     130,  130, false, false, true,  TrickPoseMode.ToeHold),     // Pag. 44 SURFACE TURNS No. 2 Toehold side slide, 1 SKI 130/130
            new TrickRow("TB",     100,  100, false, false, true,  TrickPoseMode.ToeHold),     // Pag. 44 SURFACE TURNS No. 8 180 F-B Toehold, 1 SKI 100/100
            new TrickRow("TF",     100,  100, false, false, true,  TrickPoseMode.ToeHold),     // Pag. 44 SURFACE TURNS No. 9 B-F Toehold, 1 SKI 100/100
            new TrickRow("TO",     200,  200, false, false, true,  TrickPoseMode.ToeHold),     // Pag. 44 SURFACE TURNS No. 10 360 F-F Toehold, 1 SKI 200/200
            new TrickRow("TBB",    200,  200, false, false, true,  TrickPoseMode.ToeHold),     // Pag. 44 SURFACE TURNS No. 11 B-B Toehold, 1 SKI 200/200
            new TrickRow("TWB",    150,  150, true,  false, true,  TrickPoseMode.ToeHold),     // Pag. 45 WAKE TURNS No. 29 180 F-B Toehold, 1 SKI 150/150 (row printed twice, identical)
            new TrickRow("TWF",    150,  150, true,  false, true,  TrickPoseMode.ToeHold),     // Pag. 45 WAKE TURNS No. 30 B-F Toehold, 1 SKI 150/150
            new TrickRow("TWO",    300,  300, true,  false, true,  TrickPoseMode.ToeHold),     // Pag. 45 WAKE TURNS No. 31 360 F-F Toehold, 1 SKI 300/300
            new TrickRow("TWBB",   330,  330, true,  false, true,  TrickPoseMode.ToeHold),     // Pag. 45 WAKE TURNS No. 32 B-B Toehold, 1 SKI 330/330
            new TrickRow("BFL",    500,  500, true,  true,  false, TrickPoseMode.Flip),        // Pag. 46 FLIPS No. 52 BFL/WFLIPB Backward Somersault, 1 SKI 500/500
            new TrickRow("FFL",    800,  800, true,  true,  false, TrickPoseMode.Flip),        // Pag. 46 FLIPS No. 59 FFL/WFLIPF Forward Somersault, 1 SKI 800/800
            new TrickRow("BFLB",   750,  750, true,  true,  false, TrickPoseMode.Flip),        // Pag. 46 FLIPS No. 53 180 Wake Flip Half Twist F-B, 1 SKI 750/750 (2 SKI is "-")
            new TrickRow("W7B",    500,  500, true,  false, false, TrickPoseMode.HandleWrap),
            new TrickRow("TWLF",   400,    0, true,  false, true,  TrickPoseMode.ToeHold),   // v2: IWWF 2026 9.22 1-ski REV "-" (no reverse); was 400
            new TrickRow("SL7F",   900,  900, true,  false, false, TrickPoseMode.WakeSpin),
            new TrickRow("BFLO",   850,  850, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("BFL5B",  950,  950, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("BFL5F",  900,  900, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("FFLB",   900,  900, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("FFLBB", 1050, 1050, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("FFL5F", 1100, 1100, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("BFLSLBB", 950, 950, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("BFLSLO",  950, 950, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("BFLSL5F",1030,1030, true,  true,  false, TrickPoseMode.Flip),
            new TrickRow("FFLSL5F",1150,1150, true,  true,  false, TrickPoseMode.Flip),
        };

        public static int IndexOf(string code)
        {
            for (int i = 0; i < Table.Length; i++) if (Table[i].code == code) return i;
            return -1;
        }

        ulong basRound, revRound, basPass;
        public int Pass { get; private set; } = 1;
        public int CreditedFlips { get; private set; }

        public void BeginRound() { basRound = revRound = basPass = 0UL; Pass = 1; CreditedFlips = 0; }
        public void BeginPass(int pass) { Pass = pass; basPass = 0UL; }   // IWWF 9.19: basic-before-reverse is per pass
        public bool BasicInRound(int row) => Bit(basRound, row);
        public bool ReverseInRound(int row) => Bit(revRound, row);
        public bool BasicThisPass(int row) => Bit(basPass, row);
        static bool Bit(ulong m, int i) => i >= 0 && (m & (1UL << i)) != 0UL;

        /// <summary>Pure verdict for an attempt against the current round state.</summary>
        public TrickVerdict Judge(in TrickAttempt a)
        {
            var v = new TrickVerdict { row = a.row, asReverse = a.reverse };
            if (a.row < 0 || a.row >= Table.Length) { v.reason = TrickReason.UnknownCode; return v; }
            TrickRow r = Table[a.row];
            // IWWF 9.15: in time only if the ski is on the water by 0.00 (TrickClock >= 0 at touchdown / completion)
            if (a.clockAtFinish < 0f) { v.reason = a.wasAirborne ? TrickReason.OutOfTimeAirborne : TrickReason.OutOfTime; return v; }
            if (!a.rotationOk) { v.reason = TrickReason.RotationIncomplete; return v; }
            if (r.Airborne && a.airPeakM < W3Trick.AirMinM(r.flip)) { v.reason = TrickReason.NoWakeLift; return v; }
            // IWWF 9.19 same-pass reverse + no repeat across the round
            if (!a.reverse)
            {
                if (Bit(basRound, a.row)) { v.reason = TrickReason.Repeat; return v; }
            }
            else if (Bit(revRound, a.row)) { v.reason = TrickReason.Repeat; return v; }
            else if (!Bit(basPass, a.row))
            {
                if (Bit(basRound, a.row)) { v.reason = TrickReason.ReverseNeedsBasicSamePass; return v; }
                v.asReverse = false;   // basic not credited anywhere yet: the reverse scores as the basic
            }
            if (v.asReverse && r.rev <= 0) { v.reason = TrickReason.NoReverseValue; return v; }   // v2: chart "-" = no reverse credit
            if (r.flip && CreditedFlips >= FlipCap) { v.reason = TrickReason.FlipCap; return v; }
            v.credited = true; v.pts = v.asReverse ? r.rev : r.bas;
            return v;
        }

        /// <summary>Record a credited verdict (the only state mutation). Non-credited verdicts are ignored.</summary>
        public void Commit(in TrickVerdict v)
        {
            if (!v.credited || v.row < 0 || v.row >= Table.Length) return;
            ulong bit = 1UL << v.row;
            if (v.asReverse) revRound |= bit; else { basRound |= bit; basPass |= bit; }
            if (Table[v.row].flip) CreditedFlips++;
        }

        /// <summary>IWWF 9.08 (Karthik ruling 27 Nov 2026): a fall ends the current pass only; Pass 2 is still skied.
        /// Returns the pass to ski next, or 0 when the round is over.</summary>
        public static int NextPassAfter(int pass, bool fell) => pass == 1 ? 2 : 0;
        /// <summary>[LIVE store] SkiViewGame.Trick.cs:751 (main :552) behaviour (switch off): a Pass 1 fall ends the whole round.</summary>
        public static int NextPassAfterLegacy(int pass, bool fell) => pass == 1 && !fell ? 2 : 0;

        public static string ReasonText(TrickReason r)
        {
            switch (r)
            {
                case TrickReason.UnknownCode: return "No chart value";
                case TrickReason.OutOfTime: return "Out of time";
                case TrickReason.OutOfTimeAirborne: return "Out of time — airborne at horn";
                case TrickReason.RotationIncomplete: return "Rotation incomplete";
                case TrickReason.NoWakeLift: return "No wake lift";
                case TrickReason.Repeat: return "Repeat";
                case TrickReason.ReverseNeedsBasicSamePass: return "Reverse needs basic in same pass";
                case TrickReason.FlipCap: return "6-flip cap";
                case TrickReason.FellAfterFinish: return "Fell after finish";
                case TrickReason.NoReverseValue: return "No reverse value";
                default: return "";
            }
        }
    }

    /// <summary>IWWF 9.16-9.17 pending credit: a landed trick stands only after ConfirmS of clean ski-away; a fall inside the
    /// window zeros it (even after the clock). States: Idle -&gt; Waiting -&gt; (Confirmed | Zeroed) -&gt; Idle.</summary>
    public struct W3PendingCredit
    {
        public enum Outcome : byte { Idle, Waiting, Confirmed, Zeroed }
        public bool Active; public float T; public TrickVerdict Verdict;

        public void Start(in TrickVerdict v) { Active = true; T = 0f; Verdict = v; }
        /// <summary>Advance by dt; fell = the skier fell this step.</summary>
        public Outcome Step(float dt, bool fell)
        {
            if (!Active) return Outcome.Idle;
            if (fell) { Active = false; return Outcome.Zeroed; }
            T += dt;
            if (T < W3TrickRules.ConfirmS) return Outcome.Waiting;
            Active = false; return Outcome.Confirmed;
        }
        /// <summary>Skier started another trick: the previous one evidently stood.</summary>
        public Outcome ForceConfirm() { if (!Active) return Outcome.Idle; Active = false; return Outcome.Confirmed; }
    }
}
