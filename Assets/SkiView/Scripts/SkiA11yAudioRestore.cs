#if SKIVIEW_GAMEPAD_A11Y
using UnityEngine;

namespace SkiView
{
    /// <summary>W3-09: Update at -32000 (before SkiAudio and SkiViewGame) puts back the raw volume of every source the driver scaled,
    /// unless something else wrote that source since (then its value is kept). Own file so Unity applies the execution order.</summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class SkiA11yAudioRestore : MonoBehaviour
    {
        void Update() { RestoreAll(); }
        internal static void RestoreAll()
        {
            int n = SkiA11yDriver.Count;
            for (int i = 0; i < n; i++)
            {
                var s = SkiA11yDriver.Src[i];
                if (s != null && s.volume == SkiA11yDriver.Out[i]) s.volume = SkiA11yDriver.Raw[i];
                SkiA11yDriver.Src[i] = null;
            }
            SkiA11yDriver.Count = 0;
        }
    }
}
#endif
