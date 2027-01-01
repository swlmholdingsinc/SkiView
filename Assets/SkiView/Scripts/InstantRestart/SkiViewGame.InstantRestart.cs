#if SKIVIEW_INSTANT_RESTART
using UnityEngine;
using SkiView.InstantRestart;

namespace SkiView
{
    /// <summary>Read-only per-frame snapshot of the game for Wave 4 U1 (filled by SkiViewGame.IrRead).</summary>
    public struct IrGameSnap
    {
        public byte mode; public bool jump, trick, jumpResultsOpen, trickResultsOpen, challenge, ropeChoiceOpen, camSnapPending, lastClean, hasRamp;
        public int jumpPassCount, lastRope, ropeIndex, passes;
    }

    /// <summary>Wave 4 U1 Instant Restart (SKIVIEW_INSTANT_RESTART). New partial, no hook line in any r12 file.
    /// IrRead is the hot per-frame getter and only assigns the ref snapshot. The Ir* actions run once per button press (cold) and
    /// only call the existing r12 restart paths (RetryPass = DropReset + SkipToSetup: in-place teleport to the run-in, skier up on the
    /// line, snapCamNext hard cut, no scene load, no asset unload) after clearing the previous attempt's visual residue.
    /// SkierSim / SkierRig code is not changed; sim is only touched the way r12 ChooseRope already does (ropeIndex + ropeTarget).</summary>
    public partial class SkiViewGame
    {
        internal void IrRead(ref IrGameSnap s)
        {
            s.mode = (byte)mode; s.jump = jumpMode; s.trick = trickMode;
            s.jumpResultsOpen = JumpResultsOpen; s.trickResultsOpen = TrickResultsOpen; s.jumpPassCount = JumpPassCount;
            s.challenge = challengeActive; s.ropeChoiceOpen = RopeChoiceOpen; s.camSnapPending = snapCamNext; s.hasRamp = jumpRamp != null;
            s.passes = passes;
            bool hasSim = sim != null;
            s.lastClean = hasSim && sim.last.clean; s.lastRope = hasSim ? sim.last.rope : 0; s.ropeIndex = hasSim ? sim.ropeIndex : 0;
        }

        /// <summary>RETRY PASS on the given rope (the rope of the pass just skied), from Results or the post-fall pill.</summary>
        internal void IrRetryPass(int rope)
        {
            IrClearResidue();
            if (!jumpMode && !trickMode && sim != null && rope >= 0)
            {
                sim.ropeIndex = IrRules.ClampRope(rope); ropeTarget = SkierSim.ROPE_M[sim.ropeIndex];
                ApplyRopeColor(sim.ropeIndex);
            }
            RetryPass();
        }

        /// <summary>RESTART ROUND: slalom = RETRY on the round's starting rope; jump = a fresh 3-pass round (r12 BeginJumpRound).</summary>
        internal void IrRestartRound(int startRope)
        {
            if (jumpMode) { IrClearResidue(); BeginJumpRound(); return; }
            IrRetryPass(startRope);
        }

        /// <summary>NEXT JUMP during a jump fall with passes left: the exact r12 fall-end call (BeginJumpRun), just without waiting out
        /// the rest of the 3.4 s fall. Same guard as the r12 fall end. False = not allowed now (nothing changed).</summary>
        internal bool IrNextJump()
        {
            if (!(jumpMode && mode == Mode.Fallen && !JumpResultsOpen && JumpPassCount < JUMP_PASSES && jumpRamp != null)) return false;
            IrClearResidue();
            BeginJumpRun(false);
            return true;
        }

        /// <summary>Zero residue from the previous attempt: water-shader splash sources, crash / plow particles, the floating ski and
        /// the latched fall presentation (the same reset r12 does at the natural fall end).</summary>
        void IrClearResidue()
        {
            for (int i = 0; i < splash.Length; i++) splash[i] = Vector4.zero;
            if (crashSheet != null) crashSheet.Clear(true);
            if (crashDrops != null) crashDrops.Clear(true);
            if (crashMist != null) crashMist.Clear(true);
            if (plowSpray != null) plowSpray.Clear(true);
            skiFloatDir = Vector3.zero; impactDone = false;
            if (fallPresentLatched) { fallPresentLatched = false; fallPresent = FallPresentMode.Generic; if (rig != null) rig.SetFallPresent(0); }
        }
    }
}
#endif
