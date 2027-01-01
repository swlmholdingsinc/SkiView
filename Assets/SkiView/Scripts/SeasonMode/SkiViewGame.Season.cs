#if SKIVIEW_SEASON_MODE
namespace SkiView
{
    // SKIVIEW_SEASON_MODE (Wave 4 R1 Pro Tour Season): new SkiViewGame partial with READ-ONLY getters for SkiSeasonController.
    // Every assignment below targets the ref snapshot or a local; nothing in SkierSim, SkierRig or any existing SkiViewGame*.cs changes.
    public partial class SkiViewGame
    {
        /// <summary>Hot (per frame): plain values only, no strings, no allocation.</summary>
        internal void SeasonRead(ref Season.SeasonFrame l)
        {
            bool hasSim = sim != null;
            l.ev = (byte)(trickMode ? 2 : jumpMode ? 1 : 0);
            l.inPass = mode == Mode.Pass;
            l.lastRope = hasSim ? sim.last.rope : 0;
            l.lastBuoys = hasSim ? sim.last.buoys : 0f;
            l.lastClean = hasSim && sim.last.clean;
            l.jumpResults = JumpResultsOpen;
            l.jumpBest = JumpBest;
            l.trickResults = tphase == TPhase.Results;
            l.trick1 = trickPass1Score;
            l.trick2 = trickPass2Score;
            l.mph = RunMph;
        }

        /// <summary>Cold (edge frames only): the second-best scored jump of the round.</summary>
        internal float SeasonJumpSecond()
        {
            float a = 0f, b = 0f;
            for (int i = 0; i < JumpPassCount && i < JUMP_PASSES; i++)
            {
                if (jumpRound[i].kind != "SCORED") continue;
                float d = jumpRound[i].dist;
                if (d > a) { b = a; a = d; } else if (d > b) b = d;
            }
            return b;
        }

        /// <summary>Cold (edge frames only): counts for the season = not a deep link / clinic and not assisted (any assisted jump pass = not counted).</summary>
        internal bool SeasonEligible(byte ev)
        {
            if (RecordSessionBlocked) return false;
            if (ev == 1) return JumpAssistedCount == 0;
            return !IsRunAssisted(ev == 2 ? RunEvent.Trick : RunEvent.Slalom);
        }
    }
}
#endif
