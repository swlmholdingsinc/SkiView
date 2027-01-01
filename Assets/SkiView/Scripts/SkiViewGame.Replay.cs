// SkiViewGame.Replay: read-only accessors for the broadcast replay controller (Sol, next-wave Deliverable #1, Dec 11 2026).
// Compiled only with SKIVIEW_REPLAY. Every member is a getter: nothing here writes a SkiViewGame, SkierSim or SkierRig field.
// It exists so SkiReplayCamera.cs needs no edit to any r12 file (hook footprint 0 lines).
#if SKIVIEW_REPLAY
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        internal float ReplaySimTime => simTime;
        internal Camera ReplayCam => cam;
        internal Transform ReplaySkier => skier;
        internal Transform ReplaySkierBody => skierBody;
        internal Transform ReplaySki => ski;
        internal Transform ReplayHandle => handle;
        internal Transform ReplayBoat => boat;
        internal LineRenderer ReplayRope => rope;
        /// <summary>Bind time only (GetComponent).</summary>
        internal Animator ReplayAnimator => rig != null ? rig.GetComponent<Animator>() : null;
        internal byte ReplayModeKind => trickMode ? (byte)2 : (jumpMode ? (byte)1 : (byte)0);
        /// <summary>Between scoring phases: the boat turnaround with no rope choice, challenge or fast-forward in flight.</summary>
        internal bool ReplaySafeWindow => mode == Mode.Turn && !skipTurn && !RopeChoiceOpen && !ChallengeActive;
        internal float ReplayLean01 => sim != null ? Mathf.Clamp01(Mathf.Abs(sim.lean)) : 0f;
        internal float ReplaySpray01 => spray != null ? Mathf.Clamp01(spray.WallW125) : 0f;
        internal int ReplayRopeIndex => sim != null ? sim.ropeIndex : 0;
        internal int ReplayNextBuoy => sim != null ? sim.nextBuoy : -1;
        internal float ReplaySpeed => skierVel.magnitude;
        internal Vector3 ReplayBoatFwd => boatFwd;
        internal static float ReplayWaterY(Vector3 p) => WaterY(p);
        internal static bool ReplayReducedMotion => ReducedMotion;
    }
}
#endif
