#if SKIVIEW_PREPASS_INTRO
namespace SkiView
{
    /// <summary>Pre-Pass Intro read-only per-frame snapshot (plain data, no references).</summary>
    public struct PpiLive
    {
        public byte ev; public bool atRunStart;
    }

    // SKIVIEW_PREPASS_INTRO (Wave 4 B1): new SkiViewGame partial with READ-ONLY getters for SkiPrePassIntroOverlay. Every assignment
    // below targets the out / ref snapshot or a local; nothing in SkierSim, SkierRig or any existing SkiViewGame*.cs changes.
    public partial class SkiViewGame
    {
        /// <summary>Hot: discipline (0 slalom, 1 jump, 2 trick) and "the run is at its first pass, before the course".</summary>
        internal void PrePassIntroRead(ref PpiLive l)
        {
            bool hasSim = sim != null;
            l.ev = (byte)(trickMode ? 2 : jumpMode ? 1 : 0);
            if (trickMode) l.atRunStart = mode == Mode.Trick && trickPass <= 1 && tphase == TPhase.Armed;
            else if (jumpMode) l.atRunStart = mode == Mode.Jump && JumpPassCount == 0 && !JumpResultsOpen;
            else l.atRunStart = hasSim && passes == 0 && (mode == Mode.DeepStart || mode == Mode.Turn || mode == Mode.Sink);
        }

        /// <summary>Cold (fire frame only): the setup the card shows.</summary>
        internal void PrePassIntroSetup(out PrePassIntro.IntroSetup s, bool metric)
        {
            s = default;
            s.ev = (PrePassIntro.IntroEvent)(trickMode ? 2 : jumpMode ? 1 : 0);
            s.lake = string.IsNullOrEmpty(lakeName) ? null : lakeName.ToUpperInvariant();
            var roster = Athletes;
            s.name = AthleteIdx >= 0 && AthleteIdx < roster.Length ? roster[AthleteIdx].name : SkiViewBranding.SkierName;
            s.division = AthleteDivision;
            s.round = ChallengeActive ? "CHALLENGE LADDER" : PrePassIntro.IntroContext.Round;
            s.seed = PrePassIntro.IntroContext.Seed;
            s.trickPass = trickPass;
            s.ropeIdx = sim != null ? sim.ropeIndex : 0;
            s.mph = UnityEngine.Mathf.RoundToInt(RunMph);
            s.ropeM = trickRopeM;
            s.kmh = trickMode ? trickBoatKmh : jumpBoatKmh;
            s.rampM = rampHeight;
            s.jumpRopeM = jumpRopeM;
            s.metric = metric;
        }
    }
}
#endif
