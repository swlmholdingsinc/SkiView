#if SKIVIEW_SCORE_CARD
namespace SkiView
{
    /// <summary>Score Card read-only per-frame snapshot (plain data, no references).</summary>
    public struct ScLive
    {
        public bool jumpOpen, trickOpen, challenge, hasSim; public int passId; public int lakeKey;
    }

    // SKIVIEW_SCORE_CARD (Wave 4 B3): new SkiViewGame partial with READ-ONLY getters for SkiScoreCardOverlay. Every assignment below
    // targets the out / ref snapshot or a local; nothing in SkierSim, SkierRig or any existing SkiViewGame*.cs changes.
    public partial class SkiViewGame
    {
        /// <summary>Hot: results-open flags, challenge flag, last slalom result id, lake identity (reference hash, no string work).</summary>
        internal void ScoreCardRead(ref ScLive l)
        {
            l.hasSim = sim != null;
            l.jumpOpen = jumpMode && JumpResultsOpen;
            l.trickOpen = trickMode && TrickResultsOpen;
            l.challenge = ChallengeActive;
            l.passId = l.hasSim ? sim.last.id : 0;
            l.lakeKey = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(lakeId);
        }

        /// <summary>Cold (results-open frame only): everything the card shows. ev 0 slalom, 1 jump, 2 trick.</summary>
        internal void ScoreCardInput(out ScoreCard.ScInput s, ScoreCard.ScEvent ev, bool metric)
        {
            s = default;
            s.ev = ev;
            s.lake = lakeName;
            s.division = AthleteDivision;
            s.metric = metric;
            s.clinic = SkiViewClinic.Active;
            s.sessionBlocked = RecordSessionBlocked;
            s.gateS = float.NaN;
            if (ev == ScoreCard.ScEvent.Slalom)
            {
                var r = sim != null ? sim.last : default;
                s.buoys = r.buoys; s.rope = r.rope; s.clean = r.clean; s.exitGate = r.exitGate; s.why = r.why;
                s.mph = RunMph;
                s.assisted = IsRunAssisted(RunEvent.Slalom);
                s.leaderboardEligible = !s.assisted && !s.sessionBlocked;
            }
            else if (ev == ScoreCard.ScEvent.Jump)
            {
                float best = JumpBestUnassisted(out int assisted);
                s.metres = best; s.jumpAssisted = assisted;
                s.assisted = best <= 0f && assisted > 0;
                s.kmh = jumpBoatKmh; s.rampM = rampHeight; s.ropeM = jumpRopeM;
                s.leaderboardEligible = JumpSetupRankEligible;
            }
            else
            {
                s.trickTotal = trickScore; s.trickP1 = trickPass1Score; s.trickP2 = trickPass2Score;
                s.assisted = IsRunAssisted(RunEvent.Trick);
                s.kmh = trickBoatKmh; s.ropeM = trickRopeM;
                s.leaderboardEligible = SkiView.Logic.RankRule.TrickEligible();
            }
        }
    }
}
#endif
