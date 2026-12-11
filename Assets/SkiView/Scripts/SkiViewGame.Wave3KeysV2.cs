using SkiView.Wave3;
using UnityEngine;

namespace SkiView
{
    /// <summary>w3_trick_keys v2 (only reachable when W3.TrickKeys): camera key V in Trick mode (C stays the side slide) and R reverse
    /// for the keyed codes the 2026 IWWF chart gives a reverse value (W3KeysRev). Switch off: none of this runs.</summary>
    public partial class SkiViewGame
    {
        bool w3KeyRev; string w3RevCode; int w3RevDir;

        /// <summary>SkiViewGame.cs camera hook. Trick mode: V (C is the side slide only). Other modes: C, as live.</summary>
        bool W3CamKeyDown() => Input.GetKeyDown(W3KeysCam.OnV(true, trickMode) ? KeyCode.V : KeyCode.C);

        /// <summary>A keyed basic was credited: remember code + spin direction for its reverse.</summary>
        void W3RevNote(string code, int dir) { w3RevCode = code; w3RevDir = dir; }

        /// <summary>R in W3KeysRead: start the reverse of the last keyed basic as one full chain (same chord and tap count, opposite
        /// direction). false = not a keyed reverse; the live R line (TryReversePrompt) then handles the starter codes as before.</summary>
        bool W3KeyReverseTry()
        {
            if (!w3RevDown) return false;   // store rebase: keyed reverse on Bindings (O, latched by W3KeysLatch); R stays the store deck reverse
            if (!W3KeysRev.Plan(trickLastBasicKey, trickPass, w3RevCode, w3RevDir, trickFacingBack, out int ri, out int dir)) return false;
            W3KeyRow row = W3TrickKeys.Rows[ri];
            if (W3.TrickCrestAir && W3AirOrTouchdown && W3AirStartRejected(180f * row.n)) return true;   // v3.2: late reverse start (whole chain at once), rejected: R consumed, nothing started
            w3Chain.Reset();
            w3Chain.active = true; w3Chain.dir = dir; w3Chain.n = 1; w3Chain.lastT = Time.time; w3Chain.mods = row.mods; w3Chain.startBack = trickFacingBack;
            W3KeyBegin(dir);
            if (!w3KeyActive) return true;                 // BeginSpin refused (phase): R consumed, nothing started
            w3KeyRev = true;
            while (w3Chain.n < row.n) { w3Chain.n++; W3KeyExtend(dir); }
            w3Chain.lastT = -99f;                          // a later Q/E tap is a new trick, not a chain extension
            return true;
        }
    }
}
