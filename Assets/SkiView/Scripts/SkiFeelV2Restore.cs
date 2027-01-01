// SkiFeelV2Restore: puts the camera back to the pose Cams.cs wrote, before SkiViewGame.Update runs the next camera update
// (Sol, Wave 3 Deliverable #2, Dec 11 2026). Order -32000 = before every game script. Compiled only with SKIVIEW_FEEL_V2.
// Own file so Unity maps the class to its MonoScript and honours DefaultExecutionOrder.
#if SKIVIEW_FEEL_V2
using UnityEngine;

namespace SkiView.FeelV2
{
    [DefaultExecutionOrder(-32000)]
    public sealed class SkiFeelV2Restore : MonoBehaviour
    {
        void Update() { var d = SkiFeelV2Driver.Instance; if (d != null) d.RestoreCam(); }
    }
}
#endif
