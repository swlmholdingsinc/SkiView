// SkiCamPolishRestore: puts the camera back to the pose Cams.cs wrote, before SkiViewGame.Update runs the next camera update
// (Sol, W3-07, Fri Dec 11 2026 CT). Order -31900: after SkiFeelV2Restore (-32000, so the two packs unwind last-in first-out) and
// before every game script. Compiled only with SKIVIEW_CAM_POLISH. Own file so Unity maps the class to its MonoScript.
#if SKIVIEW_CAM_POLISH
using UnityEngine;

namespace SkiView.CamPolish
{
    [DefaultExecutionOrder(-31900)]
    public sealed class SkiCamPolishRestore : MonoBehaviour
    {
        void Update() { var c = SkiCamPolishController.Instance; if (c != null) c.RestoreCam(); }
    }
}
#endif
