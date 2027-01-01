// SkiViewGame.CamPolish: read-only accessors for the W3-07 Camera Polish controller (Sol, Wave 3 P1, Fri Dec 11 2026 CT).
// Compiled only with SKIVIEW_CAM_POLISH. Every member is an expression-bodied getter: nothing here writes a SkiViewGame, SkierSim or
// SkierRig field. It exists so SkiCamPolishController.cs needs no edit to any r12 file (hook footprint 0 lines).
#if SKIVIEW_CAM_POLISH
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        internal Vector3 CamPolishSkierPos => skierPos;
        internal Vector3 CamPolishBoatPos => boatPos;
        internal Vector3 CamPolishBoatFwd => boatFwd;
        internal bool CamPolishFallen => mode == Mode.Fallen;
        internal bool CamPolishTrickRun => trickMode && mode != Mode.Fallen;
        /// <summary>Jump double-wake cut in progress (approach, cut input on).</summary>
        internal bool CamPolishJumpCut => mode == Mode.Jump && jphase == JPhase.Approach && cutOn;
        internal bool CamPolishSlalomLoad => mode == Mode.Pass || mode == Mode.Trick || (mode == Mode.Jump && jphase == JPhase.Approach);
        internal bool CamPolishHasRamp => jumpRamp != null;
        internal Vector3 CamPolishLip => jumpRamp != null ? jumpRamp.position : Vector3.zero;
        internal Vector3 CamPolishJumpAxis => jAxis;
        internal int CamPolishCam => (int)camMode;
        internal float CamPolishGroundY(Vector3 p) => GroundY(p);
        internal static float CamPolishWaterY(Vector3 p) => WaterY(p);
    }
}
#endif
