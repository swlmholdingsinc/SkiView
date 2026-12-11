namespace SkiView.Logic
{
    /// <summary>
    /// jump-control v3c: trick and jump personal bests, built the same way as <see cref="SlalomBest"/> (pure, no engine
    /// references, unit-tested in <see cref="RecordBestHarness"/>). The UI keeps them in PlayerPrefs under the keys in
    /// <see cref="RecordKeys"/>, beside the untouched slalom keys sv.pb.&lt;lake&gt;, .rope and .buoys.
    /// Values match the leaderboard sort keys in karthik/accounts-leaderboard/PLAN.md §3.3: trick = round points, jump = metres to 0.1 m.
    /// </summary>
    public static class TrickBest
    {
        /// <summary>A round total beats the stored best (-1 = none). A zero-point round is never a best.</summary>
        public static bool IsBetter(float previous, int points)
        {
            return points > 0 && points > previous + 0.01f;
        }

        /// <summary>"2,340 PTS", the PLAN.md best_scores.display form. "—" when there is no best.</summary>
        public static string Format(float points)
        {
            if (points < 0f || float.IsNaN(points)) return "—";
            return ((int)System.Math.Round(points, System.MidpointRounding.AwayFromZero)).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " PTS";
        }
    }

    /// <summary>Jump distance best. Stored in metres (the unit SkiViewGame.JumpBest already uses), shown in m or ft by the units setting.</summary>
    public static class JumpDistanceBest
    {
        /// <summary>Metres rounded to 0.1 m (PLAN.md §3.3). NaN or negative = 0.</summary>
        public static float Round(float metres)
        {
            if (float.IsNaN(metres) || metres < 0f) return 0f;
            return (float)(System.Math.Round(metres * 10.0, System.MidpointRounding.AwayFromZero) / 10.0);
        }

        /// <summary>The round's best SCORED distance beats the stored best (-1 = none). 0 m (no scored pass) is never a best.</summary>
        public static bool IsBetter(float previous, float metres)
        {
            float m = Round(metres);
            return m > 0f && m > previous + 0.01f;
        }

        /// <summary>Same rounding as SkiViewGame.JumpDistFmt.</summary>
        public static int Feet(float metres)
        {
            return (int)System.Math.Floor(metres / 0.3048f + 0.5f);
        }

        /// <summary>Same order as SkiViewGame.JumpDistFmt: metric "61.3 m · 201 ft", else "201 ft · 61.3 m". "—" when there is no best.</summary>
        public static string Format(float metres, bool metric)
        {
            if (metres < 0f || float.IsNaN(metres)) return "—";
            string m = metres.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m";
            string ft = Feet(metres) + " ft";
            return metric ? m + " · " + ft : ft + " · " + m;
        }
    }

    /// <summary>PlayerPrefs keys for the v3c bests. A separate "sv.best." prefix, so no lake id can collide with sv.pb.&lt;lake&gt;[.rope|.buoys].</summary>
    public static class RecordKeys
    {
        /// <summary>Float best value: sv.best.trick.&lt;lake&gt; (points) / sv.best.jump.&lt;lake&gt; (metres). -1 / missing = none.</summary>
        public static string Value(string ev, string lake) { return "sv.best." + ev + "." + lake; }
        /// <summary>String <see cref="EventRecord"/> beside it: sv.best.&lt;event&gt;.&lt;lake&gt;.rec.</summary>
        public static string Record(string ev, string lake) { return Value(ev, lake) + ".rec"; }
    }

    /// <summary>
    /// One saved best: event, value, when, who. Shaped for the go-live sign-in and the global top 10 per event
    /// (PLAN.md D2 and table best_scores: event, sort_key, lake_id, detail_json, achieved_at, account_id).
    /// <see cref="PlayerId"/> is <see cref="PlayerIdPlaceholder"/> until sign-in exists; nothing is uploaded (PLAN.md §4 step 7: local PBs are not uploaded).
    /// Serialised as one PlayerPrefs string: "1|event|value|unixSeconds|playerId|lake|detail".
    /// </summary>
    public struct EventRecord
    {
        public const string Slalom = "slalom", Trick = "trick", Jump = "jump";
        public const string PlayerIdPlaceholder = "local";

        public string Event;
        public float Value;
        public long AchievedAtUnix;
        public string PlayerId;
        public string LakeId;
        public string Detail;
        /// <summary>jump-control v3d: may this record rank in the global top 10 for its event (RankRule)? Data only; nothing is uploaded.</summary>
        public bool LeaderboardEligible;
        /// <summary>v3d: ASSISTED passes in the round that set this best (jump; 0 for trick). They scored 0 for the PB.</summary>
        public int AssistedPasses;
        /// <summary>v3d: setup fields, kept in every record. Jump: boat km/h, ramp m, rope m. Trick: boat km/h, 0, rope m.</summary>
        public float SetupKmh, SetupRampM, SetupRopeM;
        /// <summary>v3e: athlete division (JumpDivisions.OpenMen / OpenWomen) the run was skied in, for jump and trick. "" in v3c/v3d records.</summary>
        public string Division;

        public static EventRecord Make(string ev, float value, long achievedAtUnix, string lake, string detail)
        {
            return new EventRecord { Event = ev, Value = value, AchievedAtUnix = achievedAtUnix, PlayerId = PlayerIdPlaceholder, LakeId = lake, Detail = detail };
        }

        /// <summary>v3d: full record with ranking flag, assisted-pass count and setup.</summary>
        public static EventRecord Make(string ev, float value, long achievedAtUnix, string lake, bool leaderboardEligible, int assistedPasses,
                                       float setupKmh, float setupRampM, float setupRopeM)
        {
            var r = Make(ev, value, achievedAtUnix, lake, "");
            r.LeaderboardEligible = leaderboardEligible; r.AssistedPasses = assistedPasses < 0 ? 0 : assistedPasses;
            r.SetupKmh = setupKmh; r.SetupRampM = setupRampM; r.SetupRopeM = setupRopeM;
            r.Detail = "assistedPasses=" + r.AssistedPasses + " · " + F(setupKmh, "0.0") + " km/h · " + F(setupRampM, "0.00") + " m ramp · " + F(setupRopeM, "0.0") + " m rope";
            r.Division = "";
            return r;
        }

        /// <summary>v3e: full record including the athlete division.</summary>
        public static EventRecord Make(string ev, float value, long achievedAtUnix, string lake, bool leaderboardEligible, int assistedPasses,
                                       float setupKmh, float setupRampM, float setupRopeM, string division)
        {
            var r = Make(ev, value, achievedAtUnix, lake, leaderboardEligible, assistedPasses, setupKmh, setupRampM, setupRopeM);
            r.Division = division ?? "";
            return r;
        }

        /// <summary>v3e format "3|event|value|unix|player|lake|eligible(0/1)|assistedPasses|kmh|rampM|ropeM|division|detail".
        /// v1 (v3c, 7 fields) and v2 (v3d, 12 fields) still parse, with Division "".</summary>
        public string Serialize()
        {
            return "3|" + Clean(Event) + "|" + F(Value, "R") + "|" + AchievedAtUnix + "|" + Clean(PlayerId) + "|" + Clean(LakeId)
                + "|" + (LeaderboardEligible ? "1" : "0") + "|" + AssistedPasses + "|" + F(SetupKmh, "R") + "|" + F(SetupRampM, "R") + "|" + F(SetupRopeM, "R")
                + "|" + Clean(Division) + "|" + Clean(Detail);
        }

        static string F(float v, string fmt) { return v.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture); }
        static bool PF(string s, out float v) { return float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v); }

        public static bool TryParse(string s, out EventRecord r)
        {
            r = default(EventRecord);
            if (string.IsNullOrEmpty(s)) return false;
            string[] p = s.Split('|');
            bool v1 = p.Length == 7 && p[0] == "1", v3 = p.Length == 13 && p[0] == "3", v2 = (p.Length == 12 && p[0] == "2") || v3;
            if (!v1 && !v2) return false;
            float v; long t;
            if (!PF(p[2], out v)) return false;
            if (!long.TryParse(p[3], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out t)) return false;
            r = new EventRecord { Event = p[1], Value = v, AchievedAtUnix = t, PlayerId = p[4], LakeId = p[5], Detail = p[v1 ? 6 : v3 ? 12 : 11], Division = v3 ? p[11] : "" };
            if (v2)
            {
                int a; float k, rm, ro;
                if ((p[6] != "0" && p[6] != "1") || !int.TryParse(p[7], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out a)
                    || !PF(p[8], out k) || !PF(p[9], out rm) || !PF(p[10], out ro)) { r = default(EventRecord); return false; }
                r.LeaderboardEligible = p[6] == "1"; r.AssistedPasses = a; r.SetupKmh = k; r.SetupRampM = rm; r.SetupRopeM = ro;
            }
            return true;
        }

        static string Clean(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : s.Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ');
        }
    }

    /// <summary>jump-control v3d (Karthik, Nov 10): each jump pass stands alone. An ASSISTED pass scores 0 for PB purposes;
    /// BALK / FALL score 0; the round's PB value is the best SCORED (unassisted) distance. All passes assisted = 0 = nothing saved.</summary>
    public static class JumpRoundBest
    {
        public static float BestUnassisted(string[] kinds, float[] dists, int count, out int assistedPasses)
        {
            assistedPasses = 0; float best = 0f;
            if (kinds == null || dists == null) return 0f;
            int n = System.Math.Min(count, System.Math.Min(kinds.Length, dists.Length));
            for (int i = 0; i < n; i++)
            {
                if (kinds[i] == "ASSISTED") { assistedPasses++; continue; }
                if (kinds[i] == "SCORED" && !float.IsNaN(dists[i]) && dists[i] > best) best = dists[i];
            }
            return best;
        }
    }

    /// <summary>jump-control v3d ranking rule (Karthik, Nov 10), data only: one global top 10 per event, no divisions.
    /// Every trick run that saves is eligible. A jump is eligible only at the standard open setup = the top boat speed AND the top ramp
    /// height the game offers (SkiViewGame.JUMP_KMH / JUMP_RAMP_M maxima, passed in by the caller). Other setups still save a per-lake PB.</summary>
    public static class RankRule
    {
        public static bool TrickEligible() { return true; }

        public static bool JumpEligible(float boatKmh, float rampM, float topKmh, float topRampM)
        {
            return boatKmh >= topKmh - 0.05f && rampM >= topRampM - 0.005f;
        }

        public static float Max(float[] a)
        {
            float m = float.MinValue;
            if (a != null) for (int i = 0; i < a.Length; i++) if (a[i] > m) m = a[i];
            return m;
        }
    }

    /// <summary>jump-control v3d: results-card PB lines (rsPb, t-caption 22px Barlow Medium), short enough for one line on the narrowest
    /// card (trick 484 panel px of content). Width check: tools/width_check_v3d.py over the worst cases RecordBestHarness.WorstCaseLines.</summary>
    public static class ResultLines
    {
        public const string AssistedNotSaved = "ASSISTED · NOT SAVED";

        /// <summary>One unit only, the player's: "61.3 m" or "201 ft".</summary>
        public static string JumpShort(float metres, bool metric)
        {
            return metric ? metres.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m" : JumpDistanceBest.Feet(metres) + " ft";
        }

        /// <summary>blocked = deep-link session or clinic. value = best unassisted distance (0 = none). prev = stored best before this round (-1 = none).</summary>
        public static string Jump(bool blocked, bool isNew, float value, float prev, int assistedPasses, bool metric)
        {
            string pb = prev < 0f ? "" : " · PB " + JumpShort(prev, metric);
            if (blocked || (value <= 0f && assistedPasses > 0)) return AssistedNotSaved + pb;
            if (value <= 0f) return "NO SCORED JUMP" + pb;
            if (isNew) return "NEW PB " + JumpShort(value, metric) + (prev < 0f ? "" : " · WAS " + JumpShort(prev, metric));
            return (assistedPasses > 0 ? assistedPasses + " ASSISTED SKIPPED" : "LONGEST OF 3") + pb;
        }

        public static string Trick(bool assisted, bool isNew, int points, float prev, bool roundOver)
        {
            string pb = prev < 0f ? "" : " · PB " + TrickBest.Format(prev);
            if (assisted) return AssistedNotSaved + pb;
            if (isNew) return "NEW PB " + TrickBest.Format(points) + (prev < 0f ? "" : " · WAS " + TrickBest.Format(prev));
            return (roundOver ? "FELL IN PASS 1" : points <= 0 ? "NO POINTS" : "BOTH PASSES") + pb;
        }

        /// <summary>v3e: jump card setup line (rsRope) without the fixed 23 m rope: "58 km/h · 36.0 mph · 1.80 m ramp". Same numbers as the r6b20 line.</summary>
        public static string JumpSetup(float boatKmh, float rampM)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return boatKmh.ToString("0", c) + " km/h · " + (boatKmh / 1.609344f).ToString("0.0", c) + " mph · " + rampM.ToString("0.00", c) + " m ramp";
        }

        /// <summary>Slalom assisted line (replaces v3's "ASSISTED (reason) · NOT SAVED AS A PB · PERSONAL BEST …"). bestText null = no PB yet.</summary>
        public static string SlalomAssisted(string bestText)
        {
            return AssistedNotSaved + (bestText == null ? "" : " · PB " + bestText);
        }
    }

    /// <summary>jump-control v3e: one jump division. A cap of 0 = none (the division may run every table entry).</summary>
    public struct JumpDivision
    {
        public string Id;
        public float KmhCap, RampCap;
        public JumpDivision(string id, float kmhCap, float rampCap) { Id = id; KmhCap = kmhCap; RampCap = rampCap; }
    }

    /// <summary>jump-control v3e (Karthik, Nov 10): jump top-10 eligibility uses the athlete's DIVISION top setup = the highest boat speed
    /// and the highest ramp height in the setup tables (SkiViewGame.JUMP_KMH / JUMP_RAMP_M) that the division is allowed to run.
    /// The division comes from the athlete table (Athlete.female). The game passes the tables and caps in (SkiViewGame.RunAssist.cs).</summary>
    public static class JumpDivisions
    {
        public const string OpenMen = "open-men", OpenWomen = "open-women";

        public static string IdFor(bool female) { return female ? OpenWomen : OpenMen; }

        /// <summary>Highest table entry at or under the cap (cap 0 = none). NaN if no entry qualifies.</summary>
        public static float TopOf(float[] table, float cap)
        {
            float best = float.NaN;
            if (table == null) return best;
            for (int i = 0; i < table.Length; i++)
                if ((cap <= 0f || table[i] <= cap + 0.001f) && (float.IsNaN(best) || table[i] > best)) best = table[i];
            return best;
        }

        public static bool TryTop(JumpDivision[] divisions, string id, float[] kmhTable, float[] rampTable, out float topKmh, out float topRampM)
        {
            topKmh = float.NaN; topRampM = float.NaN;
            if (divisions == null || string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < divisions.Length; i++)
            {
                if (divisions[i].Id != id) continue;
                topKmh = TopOf(kmhTable, divisions[i].KmhCap); topRampM = TopOf(rampTable, divisions[i].RampCap);
                return !float.IsNaN(topKmh) && !float.IsNaN(topRampM);
            }
            return false;
        }

        /// <summary>Eligible = skied at (or above) the division's top boat speed AND top ramp height. Unknown division = not eligible.</summary>
        public static bool Eligible(JumpDivision[] divisions, string id, float boatKmh, float rampM, float[] kmhTable, float[] rampTable)
        {
            float k, r;
            return TryTop(divisions, id, kmhTable, rampTable, out k, out r) && RankRule.JumpEligible(boatKmh, rampM, k, r);
        }
    }
}
