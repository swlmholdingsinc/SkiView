#if SKIVIEW_CALLOUTS_V2
using UnityEngine;

namespace SkiView
{
    /// <summary>Callouts v2 read-only snapshot of public / private game state, copied once per rendered frame. Plain data, no references.</summary>
    public struct CoLive
    {
        public int mode, passId, lastRope, rope, speedMph, jumpCount, trickCount, jumpKmh, rampCm;
        public float lastBuoys;
        public bool lastClean, trick, jump, assistedSlalom, assistedJump;
    }

    // SKIVIEW_CALLOUTS_V2: new SkiViewGame partial with READ-ONLY getters for SkiCalloutsV2Overlay. Every assignment below targets the
    // out / ref snapshot; nothing in SkierSim, SkierRig or any existing SkiViewGame*.cs changes, and no game field is written.
    public partial class SkiViewGame
    {
        internal void CalloutsReadLive(ref CoLive l)
        {
            bool hasSim = sim != null;
            l.mode = (int)mode;
            l.passId = hasSim ? sim.last.id : 0;
            l.lastRope = hasSim ? sim.last.rope : 0;
            l.lastBuoys = hasSim ? sim.last.buoys : 0f;
            l.lastClean = hasSim && sim.last.clean;
            l.rope = hasSim ? sim.ropeIndex : 0;
            l.speedMph = Mathf.RoundToInt(RunMph);
            l.jumpCount = JumpPassCount;
            l.trickCount = trickLog != null ? trickLog.Count : 0;
            l.trick = trickMode;
            l.jump = jumpMode;
            l.assistedSlalom = IsRunAssisted(RunEvent.Slalom) || autopilot || ChallengeActive || SkiViewClinic.Active;
            l.assistedJump = IsRunAssisted(RunEvent.Jump) || autopilot;
            l.jumpKmh = Mathf.RoundToInt(jumpBoatKmh);
            l.rampCm = Mathf.RoundToInt(rampHeight * 100f);
        }

        /// <summary>Jump pass i of the current round (0-based): scored = kind "SCORED" (ASSISTED / BALK / FALL never score).</summary>
        internal void CalloutsJumpPass(int i, out bool scored, out float dist)
        {
            scored = false; dist = 0f;
            if (i < 0 || i >= jumpRound.Length) return;
            scored = jumpRound[i].kind == "SCORED";
            dist = jumpRound[i].dist;
        }

        /// <summary>Trick log entry i: code, points, credited.</summary>
        internal void CalloutsTrick(int i, out string code, out int pts, out bool credited)
        {
            code = null; pts = 0; credited = false;
            if (trickLog == null || i < 0 || i >= trickLog.Count) return;
            var t = trickLog[i];
            code = t.code; pts = t.pts; credited = t.credited;
        }
    }
}
#endif
