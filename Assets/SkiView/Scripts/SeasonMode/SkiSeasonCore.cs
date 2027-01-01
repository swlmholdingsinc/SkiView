#if SKIVIEW_SEASON_MODE
// Ski View™ Pro Tour Season Mode (Wave 4 R1, Mamta spec 05). Pure C#, no UnityEngine: 9-stop calendar, 16-skier preliminary,
// Top-8 cut, reverse-seed Final, season points (stop 9 = 1.5x), deterministic offline rival field, strict JSON save (season_v1.json).
// All scores are integers: slalom = packed buoys (rope * 6 + buoys) x 100, jump = centimetres, tricks = points. No floats in ranking.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SkiView.Season
{
    public enum SeasonTrack : byte { Slalom = 0, Jump = 1, Tricks = 2 }
    public enum StopPhase : byte { Ready = 0, PrelimDone = 1, FinalArmed = 2, FinalDone = 3, SeasonDone = 4 }
    public enum StopCond : byte { MorningGlass = 0, Midday = 1, GoldenHour = 2, NightFinals = 3 }

    public static class SeasonTables
    {
        public const int Stops = 9, Field = 16, FinalSize = 8, Rivals = 15, Player = 0;
        // 0..9 = r12 SkiViewLakeChoice.BuiltLakeIds order; jump flags = r12 LakeCopy.jump (tests check parity with r12).
        // 10..12 = the 3 hero lakes Scott greenlit Dec 11 (Mamta new-lakes brief 04, md5 9e295a32): ids / jump = true exactly as the brief's LAKES[] lines.
        public static readonly string[] LakeIds = { "skiview", "cedarbend", "saltwhite", "villaserena", "tallpine", "heronmarsh", "harrowpond", "gulfwind", "saguaro", "marrowind",
                                                    "nightfire", "glaciermirror", "calderacove" };
        /// <summary>Display names locked by Scott Dec 11 2026, with the TM-screen update (tallpine Rio Lindo Cut, nightfire Floodlight Arena) (internal ids above untouched; Home Lake stays Ski View). Upper case = r12 menu convention.</summary>
        public static readonly string[] LakeNames = { "SKI VIEW", "SAMMIS BEND", "TRI-SHOALS", "LUCERNE POINT", "RIO LINDO CUT", "LAUREL LANDING", "PANGARA CLUB", "SAN MARTEL CANAL", "HAVASKI", "OKEELANI BAY",
                                                      "FLOODLIGHT ARENA", "GLACIER MIRROR", "CALDERA COVE" };
        public static readonly bool[] LakeJump = { true, false, true, false, true, true, true, true, false, true, true, true, true };
        public static readonly StopCond[] LakeCond = { StopCond.Midday, StopCond.MorningGlass, StopCond.MorningGlass, StopCond.Midday, StopCond.GoldenHour,
                                                       StopCond.GoldenHour, StopCond.MorningGlass, StopCond.Midday, StopCond.MorningGlass, StopCond.MorningGlass,
                                                       StopCond.NightFinals, StopCond.MorningGlass, StopCond.GoldenHour };
        /// <summary>Rival score scale per lake, per mille (narrow / hazy lakes ski slightly harder).</summary>
        public static readonly int[] LakePermille = { 1000, 1005, 1000, 990, 1005, 985, 1000, 990, 995, 1005, 1000, 1005, 1000 };
        public static readonly int[] CondPermille = { 1005, 990, 1000, 1000 };
        public static readonly string[] CondLabel = { "MORNING GLASS", "MIDDAY", "GOLDEN HOUR", "NIGHT FINALS" };
        public const int Home = 0, Saltwhite = 2, Nightfire = 10, GlacierMirror = 11, CalderaCove = 12, R12Lakes = 10;
        /// <summary>Calendar slots (0-based) of the two mid-season showcase stops; stop 9 (slot 8) is the Floodlight Arena Championship Final (nightfire).</summary>
        public const int GlacierSlot = 3, CalderaSlot = 4, FinalSlot = 8;
        /// <summary>Until Diego's 3 new scenes are installed, a stop at a new lake is skied at a stand-in r12 venue (jump-capable, so every track works).
        /// The calendar and the save keep the real lake; only where the run happens changes.</summary>
        public static int StandIn(int lake) { return lake == Nightfire ? Saltwhite : lake == GlacierMirror ? TallPine : lake == CalderaCove ? HeronMarsh : lake; }
        public const int TallPine = 4, HeronMarsh = 5;
        public static int LakeIndex(string id) { for (int i = 0; i < LakeIds.Length; i++) if (LakeIds[i] == id) return i; return -1; }
        /// <summary>Spec table, in tenths of a point (stop 9 x1.5 stays exact: every entry is even).</summary>
        public static readonly int[] PointsTenths = { 1000, 800, 650, 550, 450, 400, 350, 300, 200, 200, 200, 200, 100, 100, 100, 100 };
        public static int Points(int place, bool championship)
        {
            if (place < 1 || place > Field) return 0;
            int p = PointsTenths[place - 1];
            return championship ? p * 3 / 2 : p;
        }
        public static string FormatPoints(int tenths)
        {
            if (tenths < 0) tenths = 0;
            int w = tenths / 10, f = tenths % 10;
            return f == 0 ? w.ToString(CultureInfo.InvariantCulture) : w.ToString(CultureInfo.InvariantCulture) + "." + f.ToString(CultureInfo.InvariantCulture);
        }
        /// <summary>Tour qualifying rope (index into the r12 ladder; never shorter-is-easier, the ladder is untouched) and boat speed.</summary>
        public static int StartRope(bool female) { return 2; }            // 28 OFF, both Open divisions (Mamta to confirm)
        public static int TourMph(bool female) { return female ? 34 : 36; } // = SkiViewGame.DivisionSlalomMph

        // 15 fictional Pro Tour rivals per division (distinct nations; no real athletes; reserved names excluded).
        public static readonly string[] MenNames = { "ANDERS VIK", "MATEUS CALDEIRA", "LUCA FONTANA", "KENJI ARAKAWA", "OWEN HARGREAVE", "JULIEN ROUSSEL", "TOMAS KREJCAR",
            "ANDRES SALVATIERRA", "LIAM OKAFOR", "NIKO VAARALA", "RHYS CALDER", "STEFAN BRANDL", "MAREK ZIELINSKI", "CARSON BLYTHE", "PIETER VAN DORP" };
        public static readonly string[] MenNations = { "NOR", "BRA", "ITA", "JPN", "GBR", "FRA", "CZE", "CHI", "CAN", "FIN", "AUS", "AUT", "POL", "USA", "NED" };
        public static readonly string[] WomenNames = { "ELIN SANDQVIST", "CAMILA ORTEGA", "SOPHIE LARCHER", "AIKO TSUDA", "GRACE PEMBERTON", "MARTINA ROSSETTI", "LENA HOFBAUER",
            "ZOE MCALLISTER", "PRIYA RAMAN", "KATRIN JONSDOTTIR", "ISABELA MOURA", "TESSA VANDERMEER", "MILA DRAGAN", "HARPER QUINLAN", "AVA TREMBLAY" };
        public static readonly string[] WomenNations = { "SWE", "MEX", "FRA", "JPN", "GBR", "ITA", "GER", "NZL", "IND", "ISL", "BRA", "BEL", "CRO", "USA", "CAN" };
        public static string RivalName(bool female, int entrant) { return entrant >= 1 && entrant <= Rivals ? (female ? WomenNames : MenNames)[entrant - 1] : null; }
        public static string RivalNation(bool female, int entrant) { return entrant >= 1 && entrant <= Rivals ? (female ? WomenNations : MenNations)[entrant - 1] : null; }

        // Rival distribution per track x division (score units): mean, rating spread, round noise (Irwin-Hall approx. sd), quantum, max.
        public static readonly int[] Mean = { 4000, 3500, 6400, 4800, 10000, 7800 };
        public static readonly int[] Spread = { 500, 500, 600, 500, 1500, 1200 };
        public static readonly int[] Noise = { 300, 300, 250, 220, 700, 600 };
        public static readonly int[] Quantum = { 25, 25, 10, 10, 10, 10 };
        public static readonly int[] MaxScore = { 5400, 5400, 9000, 9000, 14000, 14000 };
        public const int MissPermille = 60;   // a rival's off round (early miss / fall) scores 70 %
        public static int Row(SeasonTrack t, bool female) { return (int)t * 2 + (female ? 1 : 0); }
        public static int MaxFor(SeasonTrack t) { return MaxScore[(int)t * 2]; }
    }

    /// <summary>splitmix64: platform-independent integer RNG, keyed per (seed, stop, round, entrant, salt).</summary>
    public static class SeasonRng
    {
        public static ulong Mix(ulong z)
        {
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
        public static ulong Key(uint seed, int stop, int round, int entrant, int salt)
        {
            return Mix(Mix(Mix((ulong)seed * 0x100000001B3UL + (ulong)(uint)stop) ^ ((ulong)(uint)round << 20) ^ (ulong)(uint)entrant) ^ ((ulong)(uint)salt << 40));
        }
        /// <summary>Uniform int in [0, n).</summary>
        public static int Below(ulong h, int n) { return n <= 0 ? 0 : (int)((h >> 33) % (ulong)n); }
    }

    /// <summary>The 9-stop calendar: stops 1-8 regular season, stop 9 Championship at Ski View (home) or Saltwhite.</summary>
    public static class SeasonCalendar
    {
        /// <summary>Fills lakes[9] with lake indices (new-lakes brief 04): stop 4 Glacier Mirror and stop 5 Caldera Cove are the mid-season showcase stops,
        /// stop 9 is the Floodlight Arena Championship Final (nightfire) (1.5x). The other 6 stops are distinct r12 tournament lakes (never the home lake),
        /// seeded per season; Jump uses only jump-capable lakes (r12 has exactly 6, so every Jump season visits all 6 in a seeded order).</summary>
        public static void Build(uint seed, SeasonTrack track, int[] lakes)
        {
            int[] pool = new int[SeasonTables.R12Lakes]; int n = 0;
            for (int i = 1; i < SeasonTables.R12Lakes; i++)
                if (track != SeasonTrack.Jump || SeasonTables.LakeJump[i]) pool[n++] = i;
            for (int i = n - 1; i > 0; i--) { int j = SeasonRng.Below(SeasonRng.Key(seed, 98, (int)track, i, 2), i + 1); int t = pool[i]; pool[i] = pool[j]; pool[j] = t; }
            int k = 0;
            for (int s = 0; s < 8; s++) lakes[s] = s == SeasonTables.GlacierSlot ? SeasonTables.GlacierMirror : s == SeasonTables.CalderaSlot ? SeasonTables.CalderaCove : pool[k++];
            lakes[SeasonTables.FinalSlot] = SeasonTables.Nightfire;
        }
    }

    /// <summary>One round entry. Ranking: score, then tie1 (slalom hardest rope reached, jump 2nd-best jump, tricks best single pass),
    /// then tie2 (prior round score: Final = prelim score, prelim = season points before this stop), then entrant index. 100 % deterministic.</summary>
    public static class SeasonRank
    {
        public static bool Ahead(int a, int b, int[] score, int[] tie1, int[] tie2)
        {
            if (score[a] != score[b]) return score[a] > score[b];
            if (tie1[a] != tie1[b]) return tie1[a] > tie1[b];
            if (tie2[a] != tie2[b]) return tie2[a] > tie2[b];
            return a < b;
        }
        /// <summary>Insertion sort of order[0..n) (entrant ids), best first. No allocation.</summary>
        public static void Sort(int[] order, int n, int[] score, int[] tie1, int[] tie2)
        {
            for (int i = 1; i < n; i++)
            {
                int x = order[i], j = i - 1;
                while (j >= 0 && Ahead(x, order[j], score, tie1, tie2)) { order[j + 1] = order[j]; j--; }
                order[j + 1] = x;
            }
        }
    }

    /// <summary>Deterministic rival round score for one entrant.</summary>
    public static class SeasonField
    {
        public static int Rating(uint seed, SeasonTrack t, int entrant)
        {
            // personas: higher entrant number = slightly weaker on average, plus a seeded +/-250 so every season reshuffles the order
            int bas = 900 - entrant * 50;
            int jit = SeasonRng.Below(SeasonRng.Key(seed, 97, (int)t, entrant, 3), 501) - 250;
            int r = bas + jit; return r < 0 ? 0 : r > 1000 ? 1000 : r;
        }
        public static void Score(uint seed, SeasonTrack t, bool female, int stop, int round, int entrant, int rating, int lake, out int score, out int tie1)
        {
            int row = SeasonTables.Row(t, female);
            long u = 0; for (int k = 0; k < 4; k++) u += SeasonRng.Below(SeasonRng.Key(seed, stop, round, entrant, 10 + k), 1001);
            // u in [0, 4000], mean 2000, sd ~577 -> scale to Noise
            long v = SeasonTables.Mean[row] + (long)(rating - 500) * SeasonTables.Spread[row] / 500 + (u - 2000) * SeasonTables.Noise[row] / 577;
            v = v * SeasonTables.LakePermille[lake] / 1000 * SeasonTables.CondPermille[(int)SeasonTables.LakeCond[lake]] / 1000;
            if (SeasonRng.Below(SeasonRng.Key(seed, stop, round, entrant, 20), 1000) < SeasonTables.MissPermille) v = v * 7 / 10;
            int q = SeasonTables.Quantum[row], max = SeasonTables.MaxScore[row];
            if (v < 0) v = 0; if (v > max) v = max;
            score = (int)(v / q * q);
            int h = SeasonRng.Below(SeasonRng.Key(seed, stop, round, entrant, 21), 1000);
            if (t == SeasonTrack.Slalom) tie1 = score <= 0 ? 0 : (score - 1) / 600;                    // rope index of the last pass skied
            else if (t == SeasonTrack.Jump) tie1 = Math.Max(0, score - (h * 300 / 1000) / 10 * 10);     // second-best jump within 3 m
            else tie1 = (score * (520 + h * 80 / 1000) / 1000) / 10 * 10;                               // best single pass 52-60 %
        }
    }

    /// <summary>Season state for one track. All arrays fixed-size; every transition is a method; Validate() holds after each.</summary>
    public sealed class SeasonState
    {
        public SeasonTrack Track; public bool Female; public uint Seed; public string PlayerName = "SKIER";
        public int Stop; public StopPhase Phase; public bool ReSkiUsed;
        public readonly int[] Lakes = new int[SeasonTables.Stops];
        public readonly int[] Ratings = new int[SeasonTables.Field];
        public readonly int[] Points = new int[SeasonTables.Field], Wins = new int[SeasonTables.Field], Podiums = new int[SeasonTables.Field];
        public readonly int[] StopFinish = new int[SeasonTables.Stops], StopPrelim = new int[SeasonTables.Stops];
        public int BestScore = -1, BestStop = -1;
        public readonly int[] Prelim = new int[SeasonTables.Field], PrelimTie = new int[SeasonTables.Field], PrelimTie2 = new int[SeasonTables.Field];
        public readonly int[] Final = new int[SeasonTables.Field], FinalTie = new int[SeasonTables.Field];
        public readonly int[] PrelimOrder = new int[SeasonTables.Field], FinalOrder = new int[SeasonTables.FinalSize];
        readonly int[] seasonOrder = new int[SeasonTables.Field], zero = new int[SeasonTables.Field];

        public static SeasonState New(SeasonTrack track, bool female, uint seed, string name)
        {
            var s = new SeasonState { Track = track, Female = female, Seed = seed, PlayerName = SanitizeName(name) };
            SeasonCalendar.Build(seed, track, s.Lakes);
            for (int e = 1; e < SeasonTables.Field; e++) s.Ratings[e] = SeasonField.Rating(seed, track, e);
            for (int i = 0; i < SeasonTables.Stops; i++) { s.StopFinish[i] = 0; s.StopPrelim[i] = 0; }
            s.ClearRound(); return s;
        }
        public static string SanitizeName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "SKIER";
            var sb = new StringBuilder(24);
            foreach (char c in n) { if (sb.Length >= 24) break; if (c >= ' ' && c <= '~' && c != '"' && c != '\\') sb.Append(char.ToUpperInvariant(c)); }
            string r = sb.ToString().Trim(); return r.Length == 0 ? "SKIER" : r;
        }
        void ClearRound()
        {
            for (int e = 0; e < SeasonTables.Field; e++) { Prelim[e] = -1; PrelimTie[e] = 0; PrelimTie2[e] = 0; Final[e] = -1; FinalTie[e] = 0; PrelimOrder[e] = e; }
            for (int i = 0; i < SeasonTables.FinalSize; i++) FinalOrder[i] = -1;
        }
        public bool Championship => Stop == SeasonTables.Stops - 1;
        public int Lake => Stop < SeasonTables.Stops ? Lakes[Stop] : Lakes[SeasonTables.Stops - 1];
        public bool Done => Phase == StopPhase.SeasonDone;
        public int MaxScore => SeasonTables.MaxFor(Track);

        /// <summary>1-based prelim place of an entrant (0 if the prelim is not done).</summary>
        public int PrelimPlace(int e)
        {
            if (Phase == StopPhase.Ready || Phase == StopPhase.SeasonDone) return 0;
            for (int i = 0; i < SeasonTables.Field; i++) if (PrelimOrder[i] == e) return i + 1;
            return 0;
        }
        public bool PlayerQualified => PrelimPlace(SeasonTables.Player) is int p && p >= 1 && p <= SeasonTables.FinalSize;
        /// <summary>Prelim seed of the k-th Final skier in running order (reverse seed: #8 skis first, #1 last).</summary>
        public static int RunOrderSeed(int k) { return SeasonTables.FinalSize - k; }

        bool ValidScore(int score, int tie1) { return score >= 0 && score <= MaxScore && tie1 >= 0 && tie1 <= MaxScore; }

        public bool SubmitPrelim(int score, int tie1)
        {
            if (Phase != StopPhase.Ready || !ValidScore(score, tie1)) return false;
            for (int e = 1; e < SeasonTables.Field; e++) SeasonField.Score(Seed, Track, Female, Stop, 0, e, Ratings[e], Lake, out Prelim[e], out PrelimTie[e]);
            Prelim[0] = score; PrelimTie[0] = tie1;
            for (int e = 0; e < SeasonTables.Field; e++) PrelimTie2[e] = Points[e];
            NoteBest(score); RankPrelim(); Phase = StopPhase.PrelimDone; return true;
        }
        void RankPrelim() { for (int e = 0; e < SeasonTables.Field; e++) PrelimOrder[e] = e; SeasonRank.Sort(PrelimOrder, SeasonTables.Field, Prelim, PrelimTie, PrelimTie2); }
        void NoteBest(int score) { if (score > BestScore) { BestScore = score; BestStop = Stop; } }

        /// <summary>One optional Re-Ski Qualifier, only after missing the cut and before any Final. The better of the two rounds counts.</summary>
        public bool CanReSki => Phase == StopPhase.PrelimDone && !ReSkiUsed && !PlayerQualified;
        public bool ReSki(int score, int tie1)
        {
            if (!CanReSki || !ValidScore(score, tie1)) return false;
            ReSkiUsed = true; NoteBest(score);
            if ((score > Prelim[0] || (score == Prelim[0] && tie1 > PrelimTie[0]))) { Prelim[0] = score; PrelimTie[0] = tie1; }
            RankPrelim(); return true;
        }

        public bool EnterFinal()
        {
            if (Phase != StopPhase.PrelimDone || !PlayerQualified) return false;
            SimFinalRivals(); Phase = StopPhase.FinalArmed; return true;
        }
        void SimFinalRivals()
        {
            for (int i = 0; i < SeasonTables.FinalSize; i++)
            {
                int e = PrelimOrder[i]; if (e == SeasonTables.Player) continue;
                SeasonField.Score(Seed, Track, Female, Stop, 1, e, Ratings[e], Lake, out Final[e], out FinalTie[e]);
            }
        }
        /// <summary>Player's running slot in the Final (0 = first to ski), -1 if not a finalist.</summary>
        public int PlayerRunSlot { get { int p = PrelimPlace(0); return p >= 1 && p <= SeasonTables.FinalSize ? SeasonTables.FinalSize - p : -1; } }
        /// <summary>Best posted Final score among finalists who ski before the player (B2 "LEADER TO BEAT"). False if the player skis first.</summary>
        public bool LeaderToBeat(out int entrant, out int score)
        {
            entrant = -1; score = -1; int slot = PlayerRunSlot; if (Phase != StopPhase.FinalArmed || slot < 0) return false;
            for (int k = 0; k < slot; k++)
            {
                int e = PrelimOrder[RunOrderSeed(k) - 1];
                if (entrant < 0 || SeasonRank.Ahead(e, entrant, Final, FinalTie, Prelim)) { entrant = e; score = Final[e]; }
            }
            return entrant >= 0;
        }
        public bool SubmitFinal(int score, int tie1)
        {
            if (Phase != StopPhase.FinalArmed || !ValidScore(score, tie1)) return false;
            Final[0] = score; FinalTie[0] = tie1; NoteBest(score);
            RankFinalAndAward(); Phase = StopPhase.FinalDone; return true;
        }
        void RankFinalAndAward()
        {
            for (int i = 0; i < SeasonTables.FinalSize; i++) FinalOrder[i] = PrelimOrder[i];
            SeasonRank.Sort(FinalOrder, SeasonTables.FinalSize, Final, FinalTie, Prelim);
            bool ch = Championship;
            for (int i = 0; i < SeasonTables.Field; i++)
            {
                int e = i < SeasonTables.FinalSize ? FinalOrder[i] : PrelimOrder[i], place = i + 1;
                Points[e] += SeasonTables.Points(place, ch);
                if (place == 1) Wins[e]++;
                if (place <= 3) Podiums[e]++;
                if (e == SeasonTables.Player) StopFinish[Stop] = place;
            }
            StopPrelim[Stop] = PrelimPlace(0);
        }
        /// <summary>Final place of an entrant at the current stop after FinalDone (1..16), else 0.</summary>
        public int StopPlace(int e)
        {
            if (Phase != StopPhase.FinalDone) return 0;
            for (int i = 0; i < SeasonTables.Field; i++) if ((i < SeasonTables.FinalSize ? FinalOrder[i] : PrelimOrder[i]) == e) return i + 1;
            return 0;
        }
        /// <summary>NEXT STOP. After a missed cut the rival Final is simulated and the stop is scored first.</summary>
        public bool CanNextStop => Phase == StopPhase.FinalDone || (Phase == StopPhase.PrelimDone && !PlayerQualified);
        public bool NextStop()
        {
            if (!CanNextStop) return false;
            if (Phase == StopPhase.PrelimDone) { SimFinalRivals(); RankFinalAndAward(); }
            Stop++; ReSkiUsed = false; ClearRound();
            Phase = Stop >= SeasonTables.Stops ? StopPhase.SeasonDone : StopPhase.Ready;
            return true;
        }

        /// <summary>Season standings, best first: points, wins, podiums, entrant index.</summary>
        public int[] Standings(int[] order)
        {
            for (int e = 0; e < SeasonTables.Field; e++) order[e] = e;
            SeasonRank.Sort(order, SeasonTables.Field, Points, Wins, Podiums);
            return order;
        }
        public int PlayerTourRank() { Standings(seasonOrder); for (int i = 0; i < SeasonTables.Field; i++) if (seasonOrder[i] == 0) return i + 1; return 0; }
        public int PlayerPodiums => Podiums[0];
        /// <summary>Stops whose points are already awarded (the current stop counts once its Final is done).</summary>
        public int Scored => Stop + (Phase == StopPhase.FinalDone ? 1 : 0);
        /// <summary>After load: rebuild the derived running orders from the saved scores.</summary>
        public void RestoreDerived()
        {
            for (int e = 0; e < SeasonTables.Field; e++) PrelimOrder[e] = e;
            for (int i = 0; i < SeasonTables.FinalSize; i++) FinalOrder[i] = -1;
            if (Phase == StopPhase.Ready || Phase == StopPhase.SeasonDone) return;
            for (int e = 0; e < SeasonTables.Field; e++) if (Prelim[e] < 0) return;
            RankPrelim();
            if (Phase != StopPhase.FinalDone) return;
            for (int i = 0; i < SeasonTables.FinalSize; i++) FinalOrder[i] = PrelimOrder[i];
            SeasonRank.Sort(FinalOrder, SeasonTables.FinalSize, Final, FinalTie, Prelim);
        }
        public int CompletedStops => Phase == StopPhase.SeasonDone ? SeasonTables.Stops : Stop;

        /// <summary>Every invariant. Used after load (a save that fails is rejected) and by the fuzz tests after every step.</summary>
        public bool Validate()
        {
            if ((byte)Track > 2 || (byte)Phase > 4 || Stop < 0 || Stop > SeasonTables.Stops) return false;
            if ((Stop == SeasonTables.Stops) != (Phase == StopPhase.SeasonDone)) return false;
            if (Lakes[SeasonTables.FinalSlot] != SeasonTables.Nightfire || Lakes[SeasonTables.GlacierSlot] != SeasonTables.GlacierMirror || Lakes[SeasonTables.CalderaSlot] != SeasonTables.CalderaCove) return false;
            int seenL = 0;
            for (int s = 0; s < SeasonTables.Stops; s++)
            {
                int l = Lakes[s]; if (l < 0 || l >= SeasonTables.LakeIds.Length) return false;
                if (l == SeasonTables.Home || ((seenL >> l) & 1) != 0) return false;   // 9 distinct lakes, never the home lake
                seenL |= 1 << l;
                if (s != SeasonTables.GlacierSlot && s != SeasonTables.CalderaSlot && s != SeasonTables.FinalSlot && l >= SeasonTables.R12Lakes) return false;
                if (Track == SeasonTrack.Jump && !SeasonTables.LakeJump[l]) return false;
                if (StopFinish[s] < 0 || StopFinish[s] > 16 || StopPrelim[s] < 0 || StopPrelim[s] > 16) return false;
                if ((s < Scored) != (StopFinish[s] > 0)) return false;
            }
            int total = 0, expect = 0, wins = 0, pods = 0;
            for (int s = 0; s < Scored; s++) for (int p = 1; p <= 16; p++) expect += SeasonTables.Points(p, s == 8);
            for (int e = 0; e < SeasonTables.Field; e++)
            {
                if (Points[e] < 0 || Wins[e] < 0 || Podiums[e] < Wins[e] || Wins[e] > Scored || Podiums[e] > Scored) return false;
                if (e > 0 && (Ratings[e] < 0 || Ratings[e] > 1000)) return false;
                total += Points[e]; wins += Wins[e]; pods += Podiums[e];
            }
            if (total != expect || wins != Scored || pods != 3 * Scored) return false;
            if (BestScore < -1 || BestScore > MaxScore || BestStop < -1 || BestStop >= SeasonTables.Stops) return false;
            bool prelim = Phase != StopPhase.Ready && Phase != StopPhase.SeasonDone;
            for (int e = 0; e < SeasonTables.Field; e++)
            {
                if (prelim ? (Prelim[e] < 0 || Prelim[e] > MaxScore) : Prelim[e] != -1) return false;
                bool fin = Phase == StopPhase.FinalArmed || Phase == StopPhase.FinalDone;
                if (!fin && Final[e] != -1) return false;
                if (Final[e] < -1 || Final[e] > MaxScore) return false;
            }
            if (prelim)
            {
                int seen = 0; for (int i = 0; i < SeasonTables.Field; i++) { int e = PrelimOrder[i]; if (e < 0 || e >= 16 || ((seen >> e) & 1) != 0) return false; seen |= 1 << e; }
                for (int i = 1; i < SeasonTables.Field; i++) if (SeasonRank.Ahead(PrelimOrder[i], PrelimOrder[i - 1], Prelim, PrelimTie, PrelimTie2)) return false;
            }
            if ((Phase == StopPhase.FinalArmed || Phase == StopPhase.FinalDone) && !PlayerQualified) return false;
            if (Phase == StopPhase.FinalArmed && Final[0] != -1) return false;
            if (Phase == StopPhase.FinalDone && Final[0] < 0) return false;
            if (ReSkiUsed && Phase != StopPhase.PrelimDone && Phase != StopPhase.FinalArmed && Phase != StopPhase.FinalDone) return false;
            return true;
        }

        public static string FormatScore(SeasonTrack t, int score)
        {
            if (score < 0) return "—";
            var inv = CultureInfo.InvariantCulture;
            if (t == SeasonTrack.Jump) return (score / 10 / 10.0).ToString("0.0", inv) + " m";
            if (t == SeasonTrack.Tricks) return score.ToString("N0", inv) + " PTS";
            int rope = score <= 0 ? 0 : (score - 1) / 600; if (rope > 8) rope = 8;
            int b100 = score - rope * 600;   // rope = (score - 1) / 600, so a full pass shows as 6 @ that rope (never 0 @ the next)
            string balls = b100 % 100 == 0 ? (b100 / 100).ToString(inv) : (b100 / 100.0).ToString("0.##", inv);
            return balls + " @ " + RopeLabel[rope];
        }
        public static readonly string[] RopeLabel = { "15 OFF", "22 OFF", "28 OFF", "32 OFF", "35 OFF", "38 OFF", "39.5 OFF", "41 OFF", "43 OFF" };
        /// <summary>Slalom pass -> score units (packed x 100, buoys rounded to 0.25 like the r12 scorer's half / quarter buoys).</summary>
        public static int SlalomUnits(int rope, float buoys)
        {
            if (rope < 0) rope = 0; if (rope > 8) rope = 8;
            if (!(buoys >= 0f)) buoys = 0f; if (buoys > 6f) buoys = 6f;
            return rope * 600 + (int)Math.Floor(buoys * 4f + 0.5f) * 25;
        }
        public static int JumpUnits(float metres) { if (!(metres > 0f) || float.IsInfinity(metres)) return 0; double c = Math.Floor(metres * 10.0 + 0.5) * 10.0; return c > 9000 ? 9000 : (int)c; }
        public static int TrickUnits(int pts) { return pts < 0 ? 0 : pts > 14000 ? 14000 : pts; }
    }

    // ---------------------------------------------------------------- persistence ----------------------------------------------------------------
    /// <summary>Storage seam (Unity: File IO under Application.persistentDataPath). Any method may throw; Save / Load catch and report.</summary>
    public interface ISeasonStore
    {
        string Read(string name);                  // null = missing
        void Write(string name, string text);
        void Move(string from, string to);         // replaces 'to'
        bool Exists(string name);
    }

    public static class SeasonSave
    {
        public const string File = "season_v1.json", Tmp = "season_v1.json.tmp", Bak = "season_v1.json.bak", Format = "skiview.season";
        public const int Version = 1, MaxBytes = 65536;

        public static string Serialize(SeasonState[] slots)
        {
            var sb = new StringBuilder(4096);
            sb.Append("{\"format\":\"").Append(Format).Append("\",\"v\":").Append(Version).Append(",\"slots\":[");
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) sb.Append(',');
                var s = slots != null && i < slots.Length ? slots[i] : null;
                if (s == null || (int)s.Track != i) { sb.Append("null"); continue; }
                sb.Append("{\"track\":").Append((int)s.Track).Append(",\"female\":").Append(s.Female ? 1 : 0).Append(",\"seed\":").Append(s.Seed)
                  .Append(",\"name\":\"").Append(SeasonState.SanitizeName(s.PlayerName)).Append("\",\"stop\":").Append(s.Stop).Append(",\"phase\":").Append((int)s.Phase)
                  .Append(",\"reski\":").Append(s.ReSkiUsed ? 1 : 0).Append(",\"best\":").Append(s.BestScore).Append(",\"bestStop\":").Append(s.BestStop);
                Arr(sb, "lakes", s.Lakes); Arr(sb, "ratings", s.Ratings); Arr(sb, "points", s.Points); Arr(sb, "wins", s.Wins); Arr(sb, "podiums", s.Podiums);
                Arr(sb, "finish", s.StopFinish); Arr(sb, "prelimPlace", s.StopPrelim); Arr(sb, "prelim", s.Prelim); Arr(sb, "prelimTie", s.PrelimTie);
                Arr(sb, "prelimTie2", s.PrelimTie2); Arr(sb, "final", s.Final); Arr(sb, "finalTie", s.FinalTie);
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }
        static void Arr(StringBuilder sb, string k, int[] a)
        {
            sb.Append(",\"").Append(k).Append("\":[");
            for (int i = 0; i < a.Length; i++) { if (i > 0) sb.Append(','); sb.Append(a[i].ToString(CultureInfo.InvariantCulture)); }
            sb.Append(']');
        }

        /// <summary>Strict parse. Any syntax error, wrong format / version, wrong array length, or a slot that fails Validate() = false.</summary>
        public static bool TryParse(string text, out SeasonState[] slots)
        {
            slots = new SeasonState[3];
            if (text == null || text.Length > MaxBytes) return false;
            object root; int p = 0;
            try { if (!Json.Value(text, ref p, 0, out root)) return false; Json.Ws(text, ref p); if (p != text.Length) return false; }
            catch (Exception) { return false; }
            var o = root as Dictionary<string, object>; if (o == null) return false;
            if (!(Str(o, "format") == Format) || Long(o, "v", -1) != Version) return false;
            if (!o.TryGetValue("slots", out object so) || !(so is List<object> sl) || sl.Count != 3) return false;
            for (int i = 0; i < 3; i++)
            {
                if (sl[i] == null) continue;
                var d = sl[i] as Dictionary<string, object>; if (d == null) return false;
                var s = new SeasonState();
                long tr = Long(d, "track", -1), fe = Long(d, "female", -1), seed = Long(d, "seed", -1), st = Long(d, "stop", -1), ph = Long(d, "phase", -1), rs = Long(d, "reski", -1);
                if (tr != i || (fe != 0 && fe != 1) || seed < 0 || seed > uint.MaxValue || st < 0 || st > 9 || ph < 0 || ph > 4 || (rs != 0 && rs != 1)) return false;
                s.Track = (SeasonTrack)tr; s.Female = fe == 1; s.Seed = (uint)seed; s.Stop = (int)st; s.Phase = (StopPhase)ph; s.ReSkiUsed = rs == 1;
                string nm = Str(d, "name"); if (nm == null) return false; s.PlayerName = SeasonState.SanitizeName(nm);
                long b = Long(d, "best", -2), bs = Long(d, "bestStop", -2); if (b < -1 || b > int.MaxValue || bs < -1 || bs > 8) return false; s.BestScore = (int)b; s.BestStop = (int)bs;
                if (!Ints(d, "lakes", s.Lakes) || !Ints(d, "ratings", s.Ratings) || !Ints(d, "points", s.Points) || !Ints(d, "wins", s.Wins) || !Ints(d, "podiums", s.Podiums)
                    || !Ints(d, "finish", s.StopFinish) || !Ints(d, "prelimPlace", s.StopPrelim) || !Ints(d, "prelim", s.Prelim) || !Ints(d, "prelimTie", s.PrelimTie)
                    || !Ints(d, "prelimTie2", s.PrelimTie2) || !Ints(d, "final", s.Final) || !Ints(d, "finalTie", s.FinalTie)) return false;
                s.RestoreDerived();
                if (!s.Validate()) return false;
                slots[i] = s;
            }
            return true;
        }
        static string Str(Dictionary<string, object> d, string k) { return d.TryGetValue(k, out object v) ? v as string : null; }
        static long Long(Dictionary<string, object> d, string k, long def) { return d.TryGetValue(k, out object v) && v is long l ? l : def; }
        static bool Ints(Dictionary<string, object> d, string k, int[] dst)
        {
            if (!d.TryGetValue(k, out object v) || !(v is List<object> a) || a.Count != dst.Length) return false;
            for (int i = 0; i < dst.Length; i++) { if (!(a[i] is long l) || l < int.MinValue || l > int.MaxValue) return false; dst[i] = (int)l; }
            return true;
        }

        /// <summary>Atomic save: write .tmp, verify it reads back, keep the old file as .bak, move .tmp over. False on any failure (state in memory is untouched).</summary>
        public static bool Save(ISeasonStore st, SeasonState[] slots)
        {
            try
            {
                string text = Serialize(slots);
                st.Write(Tmp, text);
                if (st.Read(Tmp) != text) return false;
                if (st.Exists(File)) st.Move(File, Bak);
                st.Move(Tmp, File);
                return st.Read(File) == text;
            }
            catch (Exception) { return false; }
        }
        /// <summary>Main file, else the .bak, else empty slots. Never throws. 'from' = "main" | "bak" | "empty".</summary>
        public static SeasonState[] Load(ISeasonStore st, out string from)
        {
            from = "empty";
            try { if (TryParse(st.Read(File), out var a)) { from = "main"; return a; } } catch (Exception) { }
            try { if (TryParse(st.Read(Bak), out var b)) { from = "bak"; return b; } } catch (Exception) { }
            return new SeasonState[3];
        }
    }

    /// <summary>Minimal strict JSON reader: objects, arrays, integers, strings, true / false / null. Depth <= 8. Cold path only.</summary>
    static class Json
    {
        public static void Ws(string s, ref int p) { while (p < s.Length && (s[p] == ' ' || s[p] == '\n' || s[p] == '\r' || s[p] == '\t')) p++; }
        public static bool Value(string s, ref int p, int depth, out object v)
        {
            v = null; Ws(s, ref p); if (p >= s.Length || depth > 8) return false;
            char c = s[p];
            if (c == '{')
            {
                var o = new Dictionary<string, object>(); p++; Ws(s, ref p);
                if (p < s.Length && s[p] == '}') { p++; v = o; return true; }
                while (true)
                {
                    Ws(s, ref p); if (!Str(s, ref p, out string k)) return false; Ws(s, ref p);
                    if (p >= s.Length || s[p] != ':') return false; p++;
                    if (!Value(s, ref p, depth + 1, out object x) || o.ContainsKey(k)) return false; o[k] = x; Ws(s, ref p);
                    if (p >= s.Length) return false; if (s[p] == ',') { p++; continue; } if (s[p] == '}') { p++; v = o; return true; } return false;
                }
            }
            if (c == '[')
            {
                var a = new List<object>(); p++; Ws(s, ref p);
                if (p < s.Length && s[p] == ']') { p++; v = a; return true; }
                while (true)
                {
                    if (a.Count > 64 || !Value(s, ref p, depth + 1, out object x)) return false; a.Add(x); Ws(s, ref p);
                    if (p >= s.Length) return false; if (s[p] == ',') { p++; continue; } if (s[p] == ']') { p++; v = a; return true; } return false;
                }
            }
            if (c == '"') { bool ok = Str(s, ref p, out string str); v = str; return ok; }
            if (c == '-' || (c >= '0' && c <= '9'))
            {
                int st = p; if (c == '-') p++; int d0 = p; while (p < s.Length && s[p] >= '0' && s[p] <= '9') p++;
                if (p == d0 || p - d0 > 12) return false;
                v = long.Parse(s.Substring(st, p - st), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture); return true;
            }
            if (string.CompareOrdinal(s, p, "null", 0, 4) == 0) { p += 4; return true; }
            if (string.CompareOrdinal(s, p, "true", 0, 4) == 0) { p += 4; v = 1L; return true; }
            if (string.CompareOrdinal(s, p, "false", 0, 5) == 0) { p += 5; v = 0L; return true; }
            return false;
        }
        static bool Str(string s, ref int p, out string r)
        {
            r = null; if (p >= s.Length || s[p] != '"') return false; p++;
            var sb = new StringBuilder();
            while (p < s.Length)
            {
                char c = s[p++];
                if (c == '"') { r = sb.ToString(); return sb.Length <= 64; }
                if (c < ' ') return false;
                if (c == '\\') { if (p >= s.Length) return false; char e = s[p++]; if (e == '"' || e == '\\' || e == '/') sb.Append(e); else return false; }
                else sb.Append(c);
            }
            return false;
        }
    }

    // ---------------------------------------------------------------- per-frame observer ----------------------------------------------------------------
    /// <summary>Per-frame read-only game snapshot (plain data). ev: 0 slalom, 1 jump, 2 tricks.</summary>
    public struct SeasonFrame
    {
        public byte ev; public bool inPass, lastClean; public int lastRope; public float lastBuoys;
        public bool jumpResults; public float jumpBest, jumpSecond; public bool trickResults; public int trick1, trick2;
        public bool title, lakeOk;
        public float mph;
    }
    public enum SeasonSignal : byte { None = 0, Result = 1, NotCounted = 2 }
    public enum NotCountedWhy : byte { None = 0, Assisted = 1, WrongLake = 2, Speed = 3, Challenge = 4 }

    /// <summary>Turns game edges into one season round result. Eligibility (assist / deep link / clinic / challenge) is read by the caller only on
    /// edge frames and passed to Edge(). Tick is the hot path: 0 allocation, no strings.</summary>
    public sealed class SeasonObserver
    {
        public bool Armed; public SeasonTrack Track; public int TourMph;
        public int Score, Tie1, Passes; public NotCountedWhy Why;
        bool prevInPass, prevJump, prevTrick, invalid; int best = -1, hardest;
        public void Arm(SeasonTrack t, int tourMph) { Armed = true; Track = t; TourMph = tourMph; ResetSet(); }
        public void Disarm() { Armed = false; ResetSet(); }
        void ResetSet() { best = -1; hardest = 0; Passes = 0; invalid = false; Why = NotCountedWhy.None; }
        /// <summary>True when this frame is an edge the caller must classify (pass end / results open), so eligibility is read only then.</summary>
        public bool NeedsEligibility(in SeasonFrame f)
        {
            if (!Armed || f.ev != (byte)Track) return false;
            if (Track == SeasonTrack.Slalom) return prevInPass && !f.inPass;
            if (Track == SeasonTrack.Jump) return f.jumpResults && !prevJump;
            return f.trickResults && !prevTrick;
        }
        /// <summary>eligible: !RecordSessionBlocked && !assisted; challenge: ChallengeActive. Ignored on non-edge frames.</summary>
        public SeasonSignal Tick(in SeasonFrame f, bool eligible, bool challenge)
        {
            bool edge = NeedsEligibility(in f);
            bool armedTrack = Armed && f.ev == (byte)Track;
            prevInPass = f.inPass; prevJump = f.jumpResults; prevTrick = f.trickResults;
            if (!armedTrack) return SeasonSignal.None;
            if (!edge)
            {
                if (Track == SeasonTrack.Slalom && f.title && Passes > 0) return Close();   // left mid-set: best pass so far counts
                return SeasonSignal.None;
            }
            NotCountedWhy why = !eligible ? NotCountedWhy.Assisted : challenge ? NotCountedWhy.Challenge : !f.lakeOk ? NotCountedWhy.WrongLake : NotCountedWhy.None;
            if (Track == SeasonTrack.Slalom)
            {
                if (why == NotCountedWhy.None && f.mph < TourMph - 0.5f) why = NotCountedWhy.Speed;
                if (why != NotCountedWhy.None) { invalid = true; Why = why; }
                int u = SeasonState.SlalomUnits(f.lastRope, f.lastBuoys);
                if (u > best) best = u;
                if (f.lastRope > hardest) hardest = f.lastRope;
                Passes++;
                return f.lastClean ? SeasonSignal.None : Close();
            }
            if (why != NotCountedWhy.None) { Why = why; Passes = 0; return SeasonSignal.NotCounted; }
            if (Track == SeasonTrack.Jump) { Score = SeasonState.JumpUnits(f.jumpBest); Tie1 = Math.Min(Score, SeasonState.JumpUnits(f.jumpSecond)); }
            else { Score = SeasonState.TrickUnits(f.trick1 + f.trick2); Tie1 = Math.Min(Score, SeasonState.TrickUnits(Math.Max(f.trick1, f.trick2))); }
            Passes = 1; return SeasonSignal.Result;
        }
        SeasonSignal Close()
        {
            bool bad = invalid; Score = best < 0 ? 0 : best; Tie1 = hardest; var why = Why;
            ResetSet(); Why = why; Passes = 1;
            return bad ? SeasonSignal.NotCounted : SeasonSignal.Result;
        }
    }

    // ---------------------------------------------------------------- standings wipe animation ----------------------------------------------------------------
    /// <summary>B6-style standings wipe: 0.30 s ease-out slide (48 px) + fade; ReducedMotion = 0.18 s opacity only, 0 px every frame.</summary>
    public sealed class SeasonWipe
    {
        public const float InS = 0.30f, ReducedS = 0.18f, SlidePx = 48f;
        public float T, Alpha, OffsetX; public bool Active, Reduced;
        public void Show(bool reduced) { Active = true; Reduced = reduced; T = 0f; Alpha = 0f; OffsetX = reduced ? 0f : SlidePx; }
        public void Hide() { Active = false; T = 0f; Alpha = 0f; OffsetX = 0f; }
        public void Tick(float dt, bool reduced)
        {
            if (!Active) return;
            if (!(dt >= 0f)) dt = 0f; if (dt > 0.25f) dt = 0.25f;
            Reduced |= reduced;
            T += dt; float len = Reduced ? ReducedS : InS; float x = T >= len ? 1f : T / len;
            float e = Reduced ? x : 1f - (1f - x) * (1f - x) * (1f - x);
            Alpha = e; OffsetX = Reduced ? 0f : SlidePx * (1f - e);
        }
        public int AlphaQ => (int)(Alpha * 32f + 0.5f);
    }

    /// <summary>Runtime flag: env SKIVIEW_SEASON_MODE then ?season= (last wins); 0/off/false/no = off. Default on when compiled in.</summary>
    public static class SeasonFlag
    {
        public static bool Apply(bool v, string s)
        {
            if (s == null) return v; s = s.Trim();
            if (s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "no", StringComparison.OrdinalIgnoreCase)) return false;
            if (s == "1" || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "yes", StringComparison.OrdinalIgnoreCase)) return true;
            return v;
        }
        public static bool Resolve(string env, string arg) { return Apply(Apply(true, env), arg); }
    }
}
#endif
