#if SKIVIEW_TRICK_HUD
using SkiView.TrickHud;

namespace SkiView
{
    // SKIVIEW_TRICK_HUD (W3-08): new SkiViewGame partial with READ-ONLY getters for SkiTrickHudOverlay. Every assignment below targets the
    // ref snapshot or an out parameter / local; nothing in SkierSim, SkierRig or any existing SkiViewGame*.cs changes and no game field is written.
    public partial class SkiViewGame
    {
        internal void TrickHudRead(ref ThLive l)
        {
            bool deck = W3DeckEngine;
            l.trickMode = trickMode && mode == Mode.Trick;
            l.tphase = (int)tphase;
            l.pass = trickPass;
            l.back = deck ? trickFacingBack : trickStance == TrickStance.Back;
            l.hasLast = trickLast.HasValue;
            l.lastCode = trickLast.HasValue ? (int)trickLast.Value : -1;
            l.lastHadRev = trickLastHadRev;
            l.revChart = true;
            if (W3.TrickRules && trickLast.HasValue)
            {
                int c = (int)trickLast.Value;
                int row = c < W3RowOfCode.Length ? W3RowOfCode[c] : -1;
                l.revChart = row >= 0 && SkiView.Wave3.W3TrickRules.Table[row].rev > 0;
            }
            l.seqCount = trickSeq1.Count + trickSeq2.Count;
            l.logCount = trickLog.Count;
            l.crestW3 = W3.TrickCrestAir;
            l.crestRemain = trickCrestWindow;
            l.crestWindowS = SkiView.Wave3.W3Trick.CrestWindowS;
            l.theta = sim != null ? sim.theta : float.NaN;
            l.airY = trickAirY;
            l.busy = TrickSpinning || trickSlideT > 0f;
        }

        /// <summary>Store sequence entry i over pass 1 then pass 2 ("WBB(150)", "RWBB(150)", "WBB(RPT)"); null when out of range.</summary>
        internal string TrickHudSeq(int i)
        {
            int n1 = trickSeq1.Count;
            if (i < 0) return null;
            if (i < n1) return trickSeq1[i];
            int j = i - n1;
            return j < trickSeq2.Count ? trickSeq2[j] : null;
        }

        /// <summary>Trick log entry i (W3 rules path): label without the R prefix, points, credited, reverse, repeat.</summary>
        internal bool TrickHudLog(int i, out string code, out int pts, out bool credited, out bool reverse, out bool repeat)
        {
            code = null; pts = 0; credited = reverse = repeat = false;
            if (i < 0 || i >= trickLog.Count) return false;
            var t = trickLog[i];
            code = t.code; pts = t.pts; credited = t.credited; reverse = t.reverse; repeat = !t.credited && t.reason == "Repeat";
            return true;
        }

        /// <summary>True while the W3 keyed trick inputs (w3_trick_keys) are live: the sheet then lists their pad / key chords.</summary>
        internal static bool TrickHudW3Keys => W3.TrickKeys;
    }
}
#endif
