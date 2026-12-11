namespace SkiView.Logic
{
    /// <summary>jump-control v3c: runs without Unity, like PassRulesHarness. Returns the number of failed checks.</summary>
    public static class RecordBestHarness
    {
        public static int Run(System.Action<string> fail)
        {
            int n = 0;
            System.Action<bool, string> F = (ok, m) => { if (!ok) { n++; if (fail != null) fail(m); } };

            F(TrickBest.IsBetter(-1f, 120), "first trick round with points is a best");
            F(!TrickBest.IsBetter(-1f, 0), "a zero-point trick round is never a best");
            F(!TrickBest.IsBetter(2340f, 2340), "equal trick points are not a new best");
            F(TrickBest.IsBetter(2340f, 2341), "one more point is a new best");
            F(TrickBest.Format(2340f) == "2,340 PTS" && TrickBest.Format(-1f) == "—", "trick display matches PLAN.md");

            F(JumpDistanceBest.Round(61.26f) == 61.3f && JumpDistanceBest.Round(-2f) == 0f && JumpDistanceBest.Round(float.NaN) == 0f, "jump rounds to 0.1 m");
            F(JumpDistanceBest.IsBetter(-1f, 30.0f), "first scored jump is a best");
            F(!JumpDistanceBest.IsBetter(-1f, 0f), "no scored pass (JumpBest 0) is never a best");
            F(!JumpDistanceBest.IsBetter(61.3f, 61.32f), "same distance to 0.1 m is not a new best");
            F(JumpDistanceBest.IsBetter(61.3f, 61.36f), "0.1 m further is a new best");
            F(JumpDistanceBest.Format(61.3f, true) == "61.3 m · 201 ft" && JumpDistanceBest.Format(61.3f, false) == "201 ft · 61.3 m", "jump display matches JumpDistFmt");
            F(JumpDistanceBest.Format(-1f, true) == "—", "no jump best shows a dash");

            F(RecordKeys.Value(EventRecord.Trick, "skiview") == "sv.best.trick.skiview" && RecordKeys.Record(EventRecord.Jump, "skiview") == "sv.best.jump.skiview.rec", "keys");
            F(!RecordKeys.Value(EventRecord.Jump, "x").StartsWith("sv.pb."), "never the slalom prefix");

            var rec = EventRecord.Make(EventRecord.Jump, 61.3f, 1793000000L, "lake|a", "54 km/h · 1.65 m ramp");
            EventRecord back;
            F(EventRecord.TryParse(rec.Serialize(), out back), "record round-trips");
            F(back.Event == "jump" && back.Value == 61.3f && back.AchievedAtUnix == 1793000000L && back.PlayerId == EventRecord.PlayerIdPlaceholder
              && back.LakeId == "lake/a" && back.Detail == "54 km/h · 1.65 m ramp", "record fields survive (separator cleaned)");
            F(!EventRecord.TryParse("", out back) && !EventRecord.TryParse("2|jump|1|1|local|x|", out back) && !EventRecord.TryParse("1|jump|abc|1|local|x|", out back), "bad strings are rejected");

            // jump-control v3d (Karthik, Nov 10): mixed passes stand alone
            int asst;
            F(JumpRoundBest.BestUnassisted(new[] { "ASSISTED", "SCORED", "SCORED" }, new[] { 70f, 52.4f, 55.1f }, 3, out asst) == 55.1f && asst == 1,
              "mixed round: the assisted 70 m scores 0, the best unassisted 55.1 m is the PB value, assistedPasses=1");
            F(JumpRoundBest.BestUnassisted(new[] { "SCORED", "ASSISTED", "FALL" }, new[] { 48f, 80f, 0f }, 3, out asst) == 48f && asst == 1, "assisted pass in the middle is skipped");
            F(JumpRoundBest.BestUnassisted(new[] { "ASSISTED", "ASSISTED", "ASSISTED" }, new[] { 60f, 61f, 62f }, 3, out asst) == 0f && asst == 3
              && !JumpDistanceBest.IsBetter(-1f, 0f), "all passes assisted: value 0, nothing saved");
            F(JumpRoundBest.BestUnassisted(new[] { "BALK", "FALL", "BALK" }, new[] { 0f, 0f, 0f }, 3, out asst) == 0f && asst == 0, "no scored pass: nothing saved");
            F(JumpRoundBest.BestUnassisted(new[] { "SCORED", "SCORED", "SCORED" }, new[] { 40f, 45f, 99f }, 2, out asst) == 45f, "only the passes jumped so far count");
            F(JumpRoundBest.BestUnassisted(null, null, 3, out asst) == 0f && asst == 0, "null round is safe");

            // ranking rule: one global top 10 per event, no divisions; jump only at the standard open setup (max JUMP_KMH 57.9, max JUMP_RAMP_M 1.80)
            float[] kmh = { 45f, 48f, 51f, 54f, 57.9f }, ramp = { 1.50f, 1.65f, 1.80f };   // SkiViewGame.Setup.cs:14, :19
            F(RankRule.Max(kmh) == 57.9f && RankRule.Max(ramp) == 1.80f, "top setup is read from the setup tables");
            F(RankRule.JumpEligible(57.9f, 1.80f, RankRule.Max(kmh), RankRule.Max(ramp)), "57.9 km/h + 1.80 m ramp ranks");
            F(!RankRule.JumpEligible(54f, 1.80f, 57.9f, 1.80f), "54 km/h (incl. the Open Women cap) does not rank");
            F(!RankRule.JumpEligible(57.9f, 1.65f, 57.9f, 1.80f), "1.65 m ramp does not rank");
            F(!RankRule.JumpEligible(45f, 1.50f, 57.9f, 1.80f), "lowest setup does not rank");
            F(RankRule.TrickEligible(), "every saved trick run ranks");

            var r2 = EventRecord.Make(EventRecord.Jump, 55.1f, 1793000000L, "skiview", false, 1, 54f, 1.65f, 23f);
            EventRecord b2;
            F(EventRecord.TryParse(r2.Serialize(), out b2) && !b2.LeaderboardEligible && b2.AssistedPasses == 1 && b2.SetupKmh == 54f && b2.SetupRampM == 1.65f
              && b2.SetupRopeM == 23f && b2.Value == 55.1f && b2.Detail.StartsWith("assistedPasses=1"), "v2 record keeps eligibility, assistedPasses and setup");
            var r3 = EventRecord.Make(EventRecord.Trick, 2340f, 1793000000L, "skiview", true, 0, 34f, 0f, 14f);
            F(EventRecord.TryParse(r3.Serialize(), out b2) && b2.LeaderboardEligible && b2.Event == "trick" && b2.SetupKmh == 34f, "trick record is eligible with its setup");
            F(EventRecord.TryParse("1|jump|61.3|1793000000|local|skiview|x", out b2) && !b2.LeaderboardEligible && b2.Value == 61.3f, "v3c (v1) record still parses, not eligible");
            F(!EventRecord.TryParse("2|jump|1|1|local|x|2|0|57.9|1.8|23|d", out b2), "bad eligibility flag is rejected");

            // results lines
            F(ResultLines.Jump(true, false, 61.3f, 58f, 0, true) == "ASSISTED · NOT SAVED · PB 58.0 m", "deep link / clinic jump line");
            F(ResultLines.Jump(false, false, 0f, -1f, 3, true) == "ASSISTED · NOT SAVED", "all-assisted jump line");
            F(ResultLines.Jump(false, true, 55.1f, 52f, 1, false) == "NEW PB 181 ft · WAS 171 ft", "mixed round new PB line");
            F(ResultLines.Jump(false, false, 50f, 58f, 1, true) == "1 ASSISTED SKIPPED · PB 58.0 m", "mixed round, no PB");
            F(ResultLines.Trick(true, false, 900, 2340f, false) == "ASSISTED · NOT SAVED · PB 2,340 PTS", "assisted trick line");
            F(ResultLines.SlalomAssisted(null) == "ASSISTED · NOT SAVED", "slalom assisted, no PB yet");

            // jump-control v3e (Karthik, Nov 10): per-division jump eligibility; tables as in SkiViewGame.Setup.cs:14 / :19, caps as in RunAssist.cs
            var divs = new[] { new JumpDivision(JumpDivisions.OpenMen, 0f, 0f), new JumpDivision(JumpDivisions.OpenWomen, 54.0f, 0f) };
            float tk, tr;
            F(JumpDivisions.IdFor(false) == "open-men" && JumpDivisions.IdFor(true) == "open-women", "division ids from Athlete.female");
            F(JumpDivisions.TryTop(divs, JumpDivisions.OpenMen, kmh, ramp, out tk, out tr) && tk == 57.9f && tr == 1.80f, "Open Men top = 57.9 km/h, 1.80 m");
            F(JumpDivisions.TryTop(divs, JumpDivisions.OpenWomen, kmh, ramp, out tk, out tr) && tk == 54f && tr == 1.80f, "Open Women top = 54 km/h (table entry under the cap), 1.80 m");
            F(JumpDivisions.Eligible(divs, JumpDivisions.OpenMen, 57.9f, 1.80f, kmh, ramp), "Open Men at 57.9 / 1.80 ranks");
            F(!JumpDivisions.Eligible(divs, JumpDivisions.OpenMen, 54f, 1.80f, kmh, ramp), "Open Men at 54 does not rank");
            F(!JumpDivisions.Eligible(divs, JumpDivisions.OpenMen, 57.9f, 1.65f, kmh, ramp), "Open Men at 1.65 m does not rank");
            F(JumpDivisions.Eligible(divs, JumpDivisions.OpenWomen, 54f, 1.80f, kmh, ramp), "Open Women at 54 / 1.80 ranks (v3e)");
            F(!JumpDivisions.Eligible(divs, JumpDivisions.OpenWomen, 51f, 1.80f, kmh, ramp), "Open Women at 51 does not rank");
            F(!JumpDivisions.Eligible(divs, JumpDivisions.OpenWomen, 54f, 1.65f, kmh, ramp), "Open Women at 1.65 m does not rank while 1.80 is offered");
            F(!JumpDivisions.Eligible(divs, "junior-boys", 57.9f, 1.80f, kmh, ramp) && !JumpDivisions.Eligible(divs, "", 57.9f, 1.80f, kmh, ramp), "unknown / empty division never ranks");
            var divs2 = new[] { new JumpDivision(JumpDivisions.OpenWomen, 54.0f, 1.65f), new JumpDivision("u14", 48.0f, 1.50f) };
            F(JumpDivisions.Eligible(divs2, JumpDivisions.OpenWomen, 54f, 1.65f, kmh, ramp), "with the T31 women ramp cap, Open Women top ramp becomes 1.65");
            F(JumpDivisions.TryTop(divs2, "u14", kmh, ramp, out tk, out tr) && tk == 48f && tr == 1.50f && JumpDivisions.Eligible(divs2, "u14", 48f, 1.50f, kmh, ramp)
              && !JumpDivisions.Eligible(divs2, "u14", 45f, 1.50f, kmh, ramp), "any other capped division gets its own top from the same tables");
            F(!JumpDivisions.TryTop(new[] { new JumpDivision("x", 40f, 0f) }, "x", kmh, ramp, out tk, out tr), "a cap below every table entry has no top (never ranks)");
            F(RankRule.TrickEligible(), "trick stays all-eligible");

            // record formats: v3 (division) round-trips; v1 (v3c) and v2 (v3d) still load
            var r4 = EventRecord.Make(EventRecord.Jump, 52.3f, 1793000000L, "skiview", true, 0, 54f, 1.80f, 23f, JumpDivisions.OpenWomen);
            F(r4.Serialize().StartsWith("3|") && EventRecord.TryParse(r4.Serialize(), out b2) && b2.Division == "open-women" && b2.LeaderboardEligible
              && b2.SetupKmh == 54f && b2.SetupRampM == 1.80f && b2.Value == 52.3f && b2.Detail.StartsWith("assistedPasses=0"), "v3 record keeps the division");
            F(EventRecord.TryParse("2|jump|55.1|1793000000|local|skiview|0|1|54|1.65|23|assistedPasses=1 · 54.0 km/h", out b2) && b2.Division == "" && !b2.LeaderboardEligible
              && b2.AssistedPasses == 1 && b2.SetupRampM == 1.65f && b2.Detail.StartsWith("assistedPasses=1"), "v3d (v2) record still loads, division empty");
            F(EventRecord.TryParse("1|trick|2340|1793000000|local|skiview|34.0 km/h · 14.0 m rope", out b2) && b2.Division == "" && b2.Value == 2340f, "v3c (v1) record still loads");
            F(!EventRecord.TryParse("3|jump|1|1|local|x|1|0|57.9|1.8|23|d", out b2) && !EventRecord.TryParse("3|jump|1|1|local|x|9|0|57.9|1.8|23|open-men|d", out b2),
              "v3 with a missing field or bad flag is rejected");

            // jump setup line (rsRope) without the rope
            F(ResultLines.JumpSetup(57.9f, 1.80f) == "58 km/h · 36.0 mph · 1.80 m ramp" && ResultLines.JumpSetup(54f, 1.65f) == "54 km/h · 33.6 mph · 1.65 m ramp", "jump setup line");

            return n;
        }

        /// <summary>v3d: the longest rsPb strings each card can show (widest digits), for tools/width_check_v3d.py. "card|text".</summary>
        public static string[] WorstCaseLines()
        {
            var l = new System.Collections.Generic.List<string>();
            foreach (bool metric in new[] { true, false })
            {
                l.Add("jump|" + ResultLines.Jump(true, false, 0f, 99.9f, 3, metric));
                l.Add("jump|" + ResultLines.Jump(false, false, 0f, 99.9f, 3, metric));
                l.Add("jump|" + ResultLines.Jump(false, false, 0f, 99.9f, 0, metric));
                l.Add("jump|" + ResultLines.Jump(false, true, 99.9f, 98.8f, 2, metric));
                l.Add("jump|" + ResultLines.Jump(false, false, 88.8f, 99.9f, 2, metric));
                l.Add("jump|" + ResultLines.Jump(false, false, 88.8f, 99.9f, 0, metric));
            }
            l.Add("trick|" + ResultLines.Trick(true, false, 0, 99999f, false));
            l.Add("trick|" + ResultLines.Trick(false, true, 99999, 99998f, false));
            l.Add("trick|" + ResultLines.Trick(false, true, 99999, 99998f, true));
            l.Add("trick|" + ResultLines.Trick(false, false, 0, 99999f, true));
            l.Add("trick|" + ResultLines.Trick(false, false, 0, 99999f, false));
            l.Add("trick|" + ResultLines.Trick(false, false, 500, 99999f, false));
            l.Add("slalom|" + ResultLines.SlalomAssisted(SlalomBest.FormatPass(6, 5.5f)));
            l.Add("slalom-r6b20|PERSONAL BEST " + SlalomBest.FormatPass(6, 5.5f) + " · WAS " + SlalomBest.FormatPass(6, 4.5f));
            // v3e: every jump setup line the tables can produce (Setup.cs:14 speeds, the 54 women cap, Setup.cs:19 ramps)
            foreach (float k in new[] { 45f, 48f, 51f, 54f, 57.9f })
                foreach (float r in new[] { 1.50f, 1.65f, 1.80f })
                    l.Add("jumpsetup|" + ResultLines.JumpSetup(k, r));
            l.Add("jumpsetup-r6b20|58 km/h · 36.0 mph · 1.80 m ramp · 23 m rope");
            l.Add("v3c-old-jump|NEW PB 99.9 m · 328 ft · WAS 98.8 m · 324 ft · LONGEST SCORED · 2 ASSISTED (UNSCORED)");
            l.Add("v3c-old-trick|ROUND OVER · FALL IN PASS 1 · ASSISTED (AUTOPILOT) · NOT SAVED AS A PB · PERSONAL BEST 99,999 PTS");
            return l.ToArray();
        }
    }
}
