namespace SkiView.Wave3
{
    /// <summary>w3_trick_keys v2: camera key (Karthik ruling 27 Nov 2026). With the switch on, Trick mode reads C as the side slide
    /// only and the camera cycle moves to V; every other mode keeps C as the camera cycle. With the switch off the hook is not
    /// taken and SkiViewGame.cs runs its 10465f88 line (C = CycleCamera everywhere). Pure: tested as a truth table.</summary>
    public static class W3KeysCam
    {
        public const string LiveKey = "C";    // [LIVE] SkiViewGame.cs:210 CycleCamera
        public const string TrickKey = "V";   // [DESIGN TARGET] Karthik 27 Nov 2026: Trick mode + w3_trick_keys only

        /// <summary>True = the camera cycle reads V this frame (keys on AND Trick mode); false = it reads C.</summary>
        /// <summary>Store rebase (Karthik 11:52 PM, store bindings win): the store Trick Deck does not read C and V is the store CycleAthlete in every
        /// mode, so the camera stays on C. Kept as a switch so a later ruling can restore the main-tree behaviour (C = side slide in Trick).</summary>
        public const bool CameraMovesToV = false;
        public static bool OnV(bool keysOn, bool trickMode) => CameraMovesToV && keysOn && trickMode;

        public static string Key(bool keysOn, bool trickMode) => OnV(keysOn, trickMode) ? TrickKey : LiveKey;

        /// <summary>Does this frame cycle the camera? Switch off = the 10465f88 line exactly: C pressed and no menu open.</summary>
        public static bool Cycles(bool keysOn, bool trickMode, bool cDown, bool vDown, bool menuOpen)
            => (OnV(keysOn, trickMode) ? vDown : cDown) && !menuOpen;
        /// <summary>CycleAthlete stays on V except when keys are ON and the game is in Trick mode (then V is the camera). Menus keep the live !MenuOpen guard.</summary>
        public static bool AthleteOnV(bool keysOn, bool trickMode) => !OnV(keysOn, trickMode);
        public static bool CyclesAthlete(bool keysOn, bool trickMode, bool vDown, bool menuOpen)
            => vDown && !menuOpen && AthleteOnV(keysOn, trickMode);
    }

    /// <summary>One row of the IWWF 9.22 one-ski columns for the 13 keyed codes. rev1 == 0 is the chart's "-" (no reverse value).</summary>
    public readonly struct W3RevChartRow
    {
        public readonly string code; public readonly short bas1, rev1; public readonly byte chartNo;
        public W3RevChartRow(string code, byte chartNo, short bas1, short rev1) { this.code = code; this.chartNo = chartNo; this.bas1 = bas1; this.rev1 = rev1; }
        public bool HasReverse => rev1 > 0;
    }

    /// <summary>w3_trick_keys v2: reverse (R) for the 13 keyed codes, wired ONLY where the 2026 IWWF chart lists a one-ski reverse value.
    /// Source: IWWF World Waterski Council, "2026 World Waterski Rule Amendments" (approved 27 Apr 2026), rule 9.22 Trick Value Chart
    /// table, Pag. 1 (http://iwsf.com/dbheadlines/headlinefiles/2026%20IWWF%20World%20Waterski%20Rule%20Amendments.pdf; mirror
    /// http://www.internationalwaterskiandwakeboardfederation.com/dbheadlines/headlinefiles/2026%20IWWF%20World%20Waterski%20Rule%20Amendments.pdf).
    /// Columns: code | description | No. | 2 skis BAS | 2 skis REV | 1 ski BAS | 1 ski REV. Values below are the 1-ski columns, verbatim.
    /// NOTE: that table is headed "Starting from March 31st 2027, the following trick values will be effective": the values are effective 31 Mar 2027
    /// (Karthik ruling 27 Nov 2026; earlier notes said 1 Nov 2026). The values are identical either way, so there is no code change (TRICK_KEYS_README.md section 0.2).</summary>
    public static class W3KeysRev
    {
        public static readonly W3RevChartRow[] Chart2026 =
        {
            new W3RevChartRow("W7B",     21,  500,  500),
            new W3RevChartRow("TWLF",    38,  400,    0),   // chart: 1 ski REV "-"  -> no reverse
            new W3RevChartRow("SL7F",    50,  900,  900),
            new W3RevChartRow("BFLO",    56,  850,  850),
            new W3RevChartRow("BFL5B",   57,  950,  950),
            new W3RevChartRow("BFL5F",   58,  900,  900),
            new W3RevChartRow("FFLB",    60,  900,  900),
            new W3RevChartRow("FFLBB",   62, 1050, 1050),
            new W3RevChartRow("FFL5F",   63, 1100, 1100),
            new W3RevChartRow("BFLSLBB", 66,  950,  950),
            new W3RevChartRow("BFLSLO",  67,  950,  950),
            new W3RevChartRow("BFLSL5F", 68, 1030, 1030),
            new W3RevChartRow("FFLSL5F", 69, 1150, 1150),
        };

        public static int ChartIndex(string code)
        {
            for (int i = 0; i < Chart2026.Length; i++) if (Chart2026[i].code == code) return i;
            return -1;
        }

        public static bool HasReverse(string code) { int i = ChartIndex(code); return i >= 0 && Chart2026[i].HasReverse; }

        public static int KeyRowIndex(string code)
        {
            for (int i = 0; i < W3TrickKeys.Rows.Length; i++) if (W3TrickKeys.Rows[i].code == code) return i;
            return -1;
        }

        /// <summary>R pressed: may it start the keyed reverse of the last keyed basic? Yes only if (a) that basic is still the last
        /// credited basic of THIS pass (lastBasicKey == "pass:code", IWWF 9.19 same pass), (b) the 2026 chart lists a reverse value
        /// for the code, (c) the skier faces the code's start direction again (180s in between are allowed), (d) the basic's spin
        /// direction is known. The reverse is the same combo turned the other way: dir = -basicDir, same chord, same tap count.</summary>
        public static bool Plan(string lastBasicKey, int pass, string lastKeyedCode, int basicDir, bool facingBack, out int keyRow, out int dir)
        {
            keyRow = -1; dir = 0;
            if (string.IsNullOrEmpty(lastKeyedCode) || basicDir == 0) return false;
            if (lastBasicKey != pass + ":" + lastKeyedCode) return false;
            if (!HasReverse(lastKeyedCode)) return false;
            int r = KeyRowIndex(lastKeyedCode);
            if (r < 0 || W3TrickKeys.Rows[r].startBack != facingBack) return false;
            keyRow = r; dir = basicDir > 0 ? -1 : 1;
            return true;
        }
    }
}
