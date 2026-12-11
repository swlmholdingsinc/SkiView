// Wave 1 (Colin) — at most one scripted realtime ReflectionProbe.RenderProbe per frame.
// LookFix6d2n (skier follow probe) and BoatLookWave1 share this gate so we do not stack two
// 128^2 timesliced cubemap renders on the same frame (Mateo Rel p95 16.68 ms).
// Optional 3-line hook in LookFix6d2n.TickProbe is documented in LOOKFIX-PROBE-HOOK.md.
// Without the hook, BoatLookWave1 still staggers onto odd/offset frames and calls BeginBoat()
// so a same-frame render is skipped if the hook is present, and rare if it is not.
using UnityEngine;

namespace SkiView
{
    public static class Wave1ProbeGate
    {
        public static int LastFrame = -100;
        public static string LastOwner = "";

        /// <summary>True if no scripted probe has rendered yet this frame.</summary>
        public static bool CanRender() => Time.frameCount != LastFrame;

        public static bool BeginSkier()
        {
            if (!CanRender()) return false;
            LastFrame = Time.frameCount;
            LastOwner = "skier";
            return true;
        }

        public static bool BeginBoat()
        {
            if (!CanRender()) return false;
            LastFrame = Time.frameCount;
            LastOwner = "boat";
            return true;
        }
    }
}
