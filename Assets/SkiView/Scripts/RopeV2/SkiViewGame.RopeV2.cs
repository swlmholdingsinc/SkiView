// SKI VIEW Rope V2 - SkiViewGame.RopeV2.cs. New partial: READ-ONLY getters for the Rope V2 renderer. No edit to any existing file,
// no hook line in r12 code. Writes nothing on SkiViewGame, SkierSim or SkierRig (zero-touch audit: verify/zero-touch.sh).
// Compiles to nothing unless SKIVIEW_ROPE_V2 is defined.
#if SKIVIEW_ROPE_V2
using UnityEngine;

namespace SkiView
{
    internal struct RopeV2Live
    {
        public bool valid, ropeHidden, released, jump, w1Bridle, hasHandle;
        public Vector3 pylon, apex, handleC, handleBar, boatFwd;
        public float nominalM, tension01, legacyWidth;
        public int simRopeIndex;
        public LineRenderer legacy;
    }

    public partial class SkiViewGame
    {
        /// <summary>Rope V2: this frame's rope inputs, recomputed with the same formulas as the legacy rope block in SkiViewGame.cs
        /// (pylon :825, apex :1070-1072, slack :1077-1086). Reads only; assigns only fields of the snapshot l. No allocation.</summary>
        internal void RopeV2Read(ref RopeV2Live l)
        {
            l.valid = sim != null;
            if (!l.valid) return;
            l.legacy = rope;
            l.legacyWidth = rope != null ? rope.startWidth * rope.widthMultiplier : 0.009f;
            l.pylon = boatTow != null ? boatTow.position : Pylon() + Vector3.up * SkierSim.PYLON_Y;
            l.hasHandle = handle != null;
            l.handleC = handle != null ? handle.position : skierPos + Vector3.up;
            l.handleBar = handleBar;
            l.boatFwd = boatFwd;
            Vector3 toP = (l.pylon - l.handleC).normalized;
            l.apex = Handle13W1TowOr(l.handleC + toP * 0.45f);
            l.w1Bridle = Handle13W1DrawsBridle;
            l.ropeHidden = DropRopeHidden;
            l.released = mode == Mode.Fallen && actionT >= fallGripBreakT;
            l.jump = jumpMode;
            l.simRopeIndex = sim.ropeIndex;
            l.nominalM = sim.ropeM - 0.45f;
            float loadR = path != null ? Mathf.InverseLerp(5f, 14f, path.Speed(boatS)) : 0f;
            float reachR = mode == Mode.Pass ? Mathf.InverseLerp(0.72f, 0.95f, Mathf.Abs(sim.Lateral) / SkierSim.BUOY_OFFSET) * Mathf.InverseLerp(1.2f, 0.3f, Mathf.Abs(sim.omega)) : 0f;
            float shortR = mode == Mode.Pass ? RopeSlackByRope125[Mathf.Clamp(sim.ropeIndex, 0, RopeSlackByRope125.Length - 1)] : 1f;
            float slack = l.released ? 1f : Mathf.Clamp01(1f - loadR * (1f - 0.8f * reachR * shortR));
            if (mode == Mode.Sink) slack = Mathf.Max(slack, Mathf.Clamp01(actionT / 1.2f) * 0.85f);
            if (SkierSim.W2Slack && mode == Mode.Pass) slack = Mathf.Max(slack, sim.Slack01);
            if (mode == Mode.Jump) slack = Mathf.Max(slack, JumpSlack());
            l.tension01 = 1f - slack;
        }

        /// <summary>Rope V2 palette: the game's own colour for sim rope index i (IWWF W1 table, or legacy with SKIVIEW_W1ROPECOLOR=0). Cold path.</summary>
        internal static Color RopeV2Color(int i) => RopeColorW1(i, RopeColors[Mathf.Clamp(i, 0, RopeColors.Length - 1)]);

        /// <summary>Rope V2 material shader: the same LineRenderer-safe unlit the legacy rope uses (vertex colour x _BaseColor).</summary>
        internal static Shader RopeV2Shader() => FindRopeUnlit211();
    }
}
#endif
