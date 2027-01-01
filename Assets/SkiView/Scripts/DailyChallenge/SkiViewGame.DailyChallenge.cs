#if SKIVIEW_DAILY_CHALLENGE
using SkiView.Daily;

namespace SkiView
{
    // SKIVIEW_DAILY_CHALLENGE (Wave 4 R3): new SkiViewGame partial. DailyRead is read-only (every assignment targets the ref snapshot).
    // DailyLaunch / DailyDivision only call existing public run-setup entry points and mirror ApplySetup / BeginJumpRound / BeginTrickRound field
    // writes for the day's fixed preset (rope, boat speed, ramp). Nothing in SkierSim, SkierRig or any existing SkiViewGame*.cs changes.
    public partial class SkiViewGame
    {
        internal void DailyRead(ref DcLive l)
        {
            bool has = sim != null;
            l.hasGame = true;
            l.hasSim = has;
            l.mode = (int)mode;
            l.jump = jumpMode || mode == Mode.Jump;
            l.trick = trickMode || mode == Mode.Trick;
            l.gatesCleared = has && sim.gatesCleared;
            l.passId = has ? sim.last.id : 0;
            l.lastRope = has ? sim.last.rope : 0;
            l.lastBuoys = has ? sim.last.buoys : 0f;
            l.lastClean = has && sim.last.clean;
            l.jphase = (int)jphase;
            l.jumpPassCount = JumpPassCount;
            l.jumpBest = JumpBest;
            l.jumpResults = JumpResultsOpen;
            l.tphase = (int)tphase;
            l.trickScore = TrickScore;
            l.assisted = autopilot || jumpAssist || SlalomPassAssisted || TrickRoundAssisted || ChallengeActive || SkiViewClinic.Active;
            l.lake = DcLakes.IndexOf(lakeId);
        }

        bool DailyFemale => AthleteIdx >= 0 && AthleteIdx < Athletes.Length && Athletes[AthleteIdx].female;

        /// <summary>Division numbers for the card (cold): Open Men 36 mph / Open Women 34 mph; jump speed / ramp with the division caps.</summary>
        internal void DailyDivision(in DcPreset p, out int mph, out float jumpKmh, out float rampM, out float trickKmh, out float trickRope)
        {
            bool f = DailyFemale;
            mph = DivisionSlalomMph(f);
            jumpKmh = DivisionJumpKmh(f, p.JumpKmhIdx);
            rampM = DivisionRampM(f, p.RampIdx);
            trickKmh = TRICK_KMH[UnityEngine.Mathf.Clamp(p.TrickKmhIdx, 0, TRICK_KMH.Length - 1)];
            trickRope = TRICK_ROPE_M[UnityEngine.Mathf.Clamp(p.TrickRopeIdx, 0, TRICK_ROPE_M.Length - 1)];
        }

        /// <summary>Starts today's preset on the current lake (the controller loads the lake first). Same entry points as Title QuickStart /
        /// Run Setup START, then the preset overrides the player's saved setup for this run only (no PlayerPrefs write).</summary>
        internal void DailyLaunch(in DcPreset p)
        {
            if (!inited) Init();
            ChallengeCancel(); SkiViewClinic.ClearActive(); autopilot = false;
            DailyDivision(in p, out int mph, out float jKmh, out float ramp, out float tKmh, out float tRope);
            if (p.Disc == DcDisc.Trick)
            {
                if (jumpMode) ToggleJumpMode();
                BeginTrickRound();
                trickBoatKmh = tKmh; trickRopeM = tRope;
                if (sim != null) { sim.ropeM = trickRopeM; ropeTarget = trickRopeM; }
                return;
            }
            if (trickMode) ToggleTrickMode();
            if (p.Disc == DcDisc.Jump)
            {
                BeginJumpRound();
                jumpBoatKmh = jKmh; rampHeight = ramp; FixRampVisualHeight(); JumpGeometry();
                return;
            }
            if (jumpMode && jumpRamp != null) ToggleJumpMode();
            RetryPass();
            ApplySetup();
            int rope = UnityEngine.Mathf.Clamp(p.Rope, 0, SkierSim.ROPE_M.Length - 1);
            runMph = mph;
            if (sim != null) { sim.ropeIndex = rope; sim.ropeM = SkierSim.ROPE_M[rope]; ropeTarget = sim.ropeM; ApplyRopeColor(rope); }
        }
    }
}
#endif
