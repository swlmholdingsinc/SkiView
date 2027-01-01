#if SKIVIEW_LOWER_THIRD
using SkiView.LowerThird;

namespace SkiView
{
    // SKIVIEW_LOWER_THIRD (Wave 4 B2): new SkiViewGame partial with ONE read-only getter for SkiLowerThirdOverlay. Every assignment below
    // targets the ref snapshot; nothing in SkierSim, SkierRig or any existing SkiViewGame*.cs changes and no game field is written.
    public partial class SkiViewGame
    {
        internal void LowerThirdRead(ref LtLive l)
        {
            bool has = sim != null;
            l.mode = (int)mode;
            l.jump = jumpMode || mode == Mode.Jump;
            l.trick = trickMode || mode == Mode.Trick;
            l.hasSim = has;
            l.ropeIndex = has ? sim.ropeIndex : 0;
            l.passBuoys = has ? sim.passBuoys : 0f;
            l.entryMissed = has && sim.entryMissed;
            l.runMph = RunMph;
            l.jumpPassCount = JumpPassCount;
            l.jumpBest = JumpBest;
            l.jumpResults = JumpResultsOpen;
            l.rampH = rampHeight;
            l.jumpKmh = jumpBoatKmh;
            l.tphase = (int)tphase;
            l.trickPass = trickPass;
            l.trickClock = TrickClock;
            l.trickScore = TrickScore;
            l.trickRopeM = trickRopeM;
            l.trickKmh = trickBoatKmh;
            l.back = W3DeckEngine ? trickFacingBack : trickStance == TrickStance.Back;
        }
    }
}
#endif
