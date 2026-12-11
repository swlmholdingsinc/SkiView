using UnityEngine;

namespace SkiView
{
    /// <summary>jump-control v3: ONE place that says whether the current / last run in each event was assisted, so local PBs, Challenge
    /// Mode and the planned sign-in / leaderboard submit (karthik/accounts-leaderboard/PLAN.md D6) all read the same flag.
    /// Assisted = something other than the player drove the scored part of the run:
    ///   * slalom: autopilot on at any point of the pass (mode Pass, from SkierSim.BeginPass to the result);
    ///   * trick: autopilot on at any point of the round (both passes; trick points are a round total);
    ///   * jump: jumpAssist, autopilot or a capture mark (jumpCutAt / jumpPopAt) on at any point of the pass (SkiViewGame.Jump.cs).
    /// NOT assisted: the default easy-play rules (SkierSim ROPE_GATE_EXTRA_M / ROPE_BUOY_GRACE_M (209: the gate angled bonus is gone), the Mamta P1 product call
    /// in ray/SKIVIEW-TOURNAMENT-RULES-TOGGLE-DRAFT-SPEC.md) and the turn / run-in steering blend outside the course (SkiViewGame.cs:369-370).
    /// A future tap-assist (raymond/SKIVIEW-TRICK-INPUT-CONTROLS-SPEC-DRAFT.md 2.6, assist=true, no record submit) has no code yet:
    /// call MarkRunAssisted() from it on each step it is used. Flags latch per run and only reset when the next run of that event starts.</summary>
    public partial class SkiViewGame
    {
        public enum RunEvent { Slalom, Trick, Jump }
        [System.NonSerialized] bool slalomPassAssisted, trickRoundAssisted, slalomPassDeepLink;
        /// <summary>jump-control v3b: the session was opened with a ?at= deep link (SkiViewArgs "at", SkiViewGame.Args.cs:56, test /
        /// capture shortcut). Read from the URL / command line itself, so it holds for every run of the session whatever order
        /// ApplyArgs starts them in. Every run started while it is set is assisted (never a PB or record).</summary>
        public static bool DeepLinkRun => !string.IsNullOrEmpty(SkiViewArgs.Get("at"));
        /// <summary>The current / last slalom pass had autopilot on at some point.</summary>
        public bool SlalomPassAssisted => slalomPassAssisted;
        /// <summary>The current / last trick round had autopilot on at some point.</summary>
        public bool TrickRoundAssisted => trickRoundAssisted;
        /// <summary>Single source of truth for PB / leaderboard eligibility. JumpPassAssisted lives in SkiViewGame.Jump.cs.</summary>
        public bool IsRunAssisted(RunEvent e) => e == RunEvent.Slalom ? slalomPassAssisted || slalomPassDeepLink : e == RunEvent.Trick ? trickRoundAssisted : jumpPassAssisted;
        /// <summary>v3b: the slalom pass was started from a ?at= deep link. Kept apart from SlalomPassAssisted (autopilot) so Challenge Mode,
        /// which reads SlalomPassAssisted, counts exactly as before v3b; PB / records read IsRunAssisted, which includes it.</summary>
        public bool SlalomPassDeepLink => slalomPassDeepLink;
        /// <summary>The event the player is in now (trick / jump mode, else slalom).</summary>
        public RunEvent CurrentRunEvent => trickMode ? RunEvent.Trick : jumpMode ? RunEvent.Jump : RunEvent.Slalom;
        /// <summary>IsRunAssisted(CurrentRunEvent).</summary>
        public bool RunAssisted => IsRunAssisted(CurrentRunEvent);
        /// <summary>Marks the run in progress as assisted (for assists other than autopilot / jumpAssist, e.g. a future tap-assist).</summary>
        public void MarkRunAssisted()
        {
            switch (CurrentRunEvent)
            {
                case RunEvent.Trick: trickRoundAssisted = true; break;
                case RunEvent.Jump: jumpPassAssisted = true; break;
                default: slalomPassAssisted = true; break;
            }
        }
        /// <summary>jump-control v3c: may the round that just finished write a local trick / jump best (sv.best.*, and later be submitted)?
        /// Never for a ?at= deep-link session, a clinic, an assisted round (IsRunAssisted), or, for jump, a round with ANY ASSISTED pass.</summary>
        /// v3d (Karthik, Nov 10): jump passes stand alone - the round saves when it has at least one SCORED (unassisted) pass; ASSISTED passes score 0.
        public bool RecordEligible(RunEvent e) => !RecordSessionBlocked && (e == RunEvent.Jump ? JumpBestUnassisted(out _) > 0f : !IsRunAssisted(e));
        /// <summary>v3d: deep-link sessions and clinics never save, in any event.</summary>
        public bool RecordSessionBlocked => DeepLinkRun || SkiViewClinic.Active;
        /// <summary>v3d: best SCORED distance of the current jump round via SkiView.Logic.JumpRoundBest (ASSISTED / BALK / FALL = 0), and the ASSISTED count.</summary>
        public float JumpBestUnassisted(out int assistedPasses)
        {
            int n = Mathf.Min(JumpPassCount, jumpRound.Length);
            var kinds = new string[n]; var dists = new float[n];
            for (int i = 0; i < n; i++) { kinds[i] = jumpRound[i].kind; dists[i] = jumpRound[i].dist; }
            return SkiView.Logic.JumpRoundBest.BestUnassisted(kinds, dists, n, out assistedPasses);
        }
        /// <summary>v3e jump divisions (Karthik, Nov 10). Division from the athlete table: Athlete.female (SkiViewGame.Athletes.cs:7, rows :9-12);
        /// no athlete picked (AthleteIdx -1) runs men's speeds (Setup.cs:95), so it is Open Men. Tops are read from the setup tables at run time:
        ///   Open Men:   speed = max JUMP_KMH (57.9, Setup.cs:14), no cap (Setup.cs:96, :98); ramp = max JUMP_RAMP_M (1.80, Setup.cs:19).
        ///   Open Women: speed = highest JUMP_KMH entry under the Open Women cap = 54 (Setup.cs:14 entry 3). The 54.0 cap is not in a table in r6b20:
        ///               it is a literal at Setup.cs:96-97, Jump.cs:176 and Athletes.cs:218, mirrored once here (Setup.cs is left untouched).
        ///               Ramp = max JUMP_RAMP_M (1.80): women are not limited yet ("Women grey 1.80 deferred", Setup.cs:18) - set RampCap 1.65 when T31 lands.</summary>
        /// skis-runsetup (Karthik, Nov 10): ONE jump division table. Every jump speed / ramp limit reads it (Setup.cs ApplySetup, Jump.cs
        /// BeginJumpRound, Athletes.cs SetAthlete, the run setup UI and JumpSetupRankEligible). Open Men 57.9 km/h on the 1.80 m ramp;
        /// Open Women 54 km/h with the ramp capped at 1.65 m (women rank at 54 km/h + 1.65 m).
        public const float JUMP_KMH_CAP_OPEN_MEN = 57.9f, JUMP_RAMP_CAP_OPEN_MEN = 1.80f;
        public const float JUMP_KMH_CAP_OPEN_WOMEN = 54.0f, JUMP_RAMP_CAP_OPEN_WOMEN = 1.65f;
        public static readonly SkiView.Logic.JumpDivision[] JUMP_DIVISIONS =
        {
            new SkiView.Logic.JumpDivision(SkiView.Logic.JumpDivisions.OpenMen, JUMP_KMH_CAP_OPEN_MEN, JUMP_RAMP_CAP_OPEN_MEN),
            new SkiView.Logic.JumpDivision(SkiView.Logic.JumpDivisions.OpenWomen, JUMP_KMH_CAP_OPEN_WOMEN, JUMP_RAMP_CAP_OPEN_WOMEN),
        };
        /// <summary>Division row for men / women (falls back to Open Men).</summary>
        public static SkiView.Logic.JumpDivision JumpDivisionFor(bool female)
        {
            string id = SkiView.Logic.JumpDivisions.IdFor(female);
            foreach (var d in JUMP_DIVISIONS) if (d.Id == id) return d;
            return JUMP_DIVISIONS[0];
        }
        /// <summary>Boat speed actually run: the chosen JUMP_KMH entry, capped by the division table (cap 0 = none).</summary>
        public static float DivisionJumpKmh(bool female, int kmhIdx)
        {
            var d = JumpDivisionFor(female); float v = JUMP_KMH[Mathf.Clamp(kmhIdx, 0, JUMP_KMH.Length - 1)];
            return d.KmhCap > 0f ? Mathf.Min(v, d.KmhCap) : v;
        }
        /// <summary>Highest JUMP_RAMP_M index the division may run (women 1.65 m).</summary>
        public static int DivisionMaxRampIdx(bool female)
        {
            var d = JumpDivisionFor(female); int best = 0;
            for (int i = 0; i < JUMP_RAMP_M.Length; i++) if (d.RampCap <= 0f || JUMP_RAMP_M[i] <= d.RampCap + 0.001f) best = i;
            return best;
        }
        /// <summary>Highest JUMP_KMH index the division may run (women 54).</summary>
        public static int DivisionMaxKmhIdx(bool female)
        {
            var d = JumpDivisionFor(female); int best = 0;
            for (int i = 0; i < JUMP_KMH.Length; i++) if (d.KmhCap <= 0f || JUMP_KMH[i] <= d.KmhCap + 0.001f) best = i;
            return best;
        }
        /// <summary>Division top boat speed (what SetAthlete puts the boat at in jump mode).</summary>
        public static float DivisionTopJumpKmh(bool female) => JUMP_KMH[DivisionMaxKmhIdx(female)];
        public static float DivisionRampM(bool female, int rampIdx) => JUMP_RAMP_M[Mathf.Clamp(rampIdx, 0, DivisionMaxRampIdx(female))];
        /// <summary>v3e: the current athlete's division id (stored in every record).</summary>
        public string AthleteDivision => SkiView.Logic.JumpDivisions.IdFor(AthleteIdx >= 0 && AthleteIdx < Athletes.Length && Athletes[AthleteIdx].female);
        /// <summary>v3e ranking rule: this jump was skied at the athlete's division top setup (boat speed actually run, Setup.cs:96-98 / Jump.cs:176).</summary>
        public bool JumpSetupRankEligible => SkiView.Logic.JumpDivisions.Eligible(JUMP_DIVISIONS, AthleteDivision, jumpBoatKmh, rampHeight, JUMP_KMH, JUMP_RAMP_M);
        /// <summary>v3c: why RecordEligible is false, for the results line.</summary>
        public string RecordIneligibleReason(RunEvent e) => DeepLinkRun ? "DEEP LINK" : SkiViewClinic.Active ? "CLINIC" : RunAssistReason(e);
        /// <summary>Short reason for results screens. Slalom / trick are only flagged by autopilot today (MarkRunAssisted callers should
        /// extend this when they add an assist).</summary>
        public string RunAssistReason(RunEvent e) => DeepLinkRun ? "DEEP LINK" : e != RunEvent.Jump ? "AUTOPILOT" : jumpAssist ? "JUMP ASSIST" : "AUTOPILOT / CAPTURE MARK";
    }
}
