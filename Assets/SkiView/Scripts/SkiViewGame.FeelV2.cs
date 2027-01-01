// SkiViewGame.FeelV2: read-only accessors for the wake / jump feel driver (Sol, Wave 3 Deliverable #2, Dec 11 2026).
// Compiled only with SKIVIEW_FEEL_V2. Every member is a getter: nothing here writes a SkiViewGame, SkierSim or SkierRig field.
// It exists so SkiFeelV2Driver.cs needs no edit to any r12 file (hook footprint 0 lines).
#if SKIVIEW_FEEL_V2
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        internal Camera FeelV2Cam => cam;
        internal bool FeelV2CameraFollow => cameraFollow;
        /// <summary>Only the two player cameras (close chase, high chase, including their jump shore cam) get the micro punch.</summary>
        internal bool FeelV2PlayerCam => camMode == CamMode.CloseChase || camMode == CamMode.SkierChase;
        /// <summary>Deep-water start progress 0..1 (actionT / dwsDuration), -1 when not in DeepStart.</summary>
        internal float FeelV2DwsProgress => mode == Mode.DeepStart ? Mathf.Clamp01(actionT / Mathf.Max(1e-3f, dwsDuration)) : -1f;
        internal float FeelV2Speed => skierVel.magnitude;
        internal float FeelV2SprayEdge => SprayEdge;
        internal float FeelV2Depth => SkierDepth;
        internal static float FeelV2WaterY(Vector3 p) => WaterY(p);
        internal static bool FeelV2ReducedMotion => ReducedMotion;
    }
}
#endif
