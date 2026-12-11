using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>Guards the LiveMirror formulas (and the cited live constants) against drift in the shipped store scripts (Q-RAY-J3 re-mirror).</summary>
    public class W3LiveDriftTests
    {
        static string Src(string file)
        {
            string p = Path.Combine(Application.dataPath, "SkiView", "Scripts", file);
            if (!File.Exists(p)) Assert.Inconclusive("source not found: " + p);
            return File.ReadAllText(p);
        }

        [Test] public void Jump_live_lines_match_mirror()
        {
            string s = Src("SkiViewGame.Jump.cs");
            foreach (var line in new[] { LiveMirror.RampExtendSrc, LiveMirror.RampKneeSrc, LiveMirror.RampTorsoSrc, LiveMirror.RampCrouchSrc,
                                         LiveMirror.FlightPoseSrc, LiveMirror.FlightSrc, LiveMirror.FlightPitchSrc, LiveMirror.VYawSrc,
                                         LiveMirror.AbsorbSrc, LiveMirror.LandingKneeSrc, LiveMirror.LandingCrouchSrc, LiveMirror.LandingPitchSrc, LiveMirror.LandingEndSrc,
                                         LiveMirror.CrashSrc, LiveMirror.PopNoneSrc, LiveMirror.PopLateSrc, LiveMirror.PopEarlySrc, LiveMirror.PopRampUpSrc, LiveMirror.PopSweetSrc, LiveMirror.PopLipSrc })
                StringAssert.Contains(line, s);
            // the mirrored PopEffect branches are the whole function, in order
            int a = s.IndexOf("void PopEffect(float tau, out float dv, out float pitch)"); Assert.Greater(a, 0);
            string[] order = { LiveMirror.PopNoneSrc, LiveMirror.PopLateSrc, LiveMirror.PopEarlySrc, LiveMirror.PopRampUpSrc, LiveMirror.PopSweetSrc, LiveMirror.PopLipSrc };
            for (int i = 1; i < order.Length; i++) Assert.Less(s.IndexOf(order[i - 1], a), s.IndexOf(order[i], a), order[i]);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(s, System.Text.RegularExpressions.Regex.Escape(LiveMirror.CrashSrc)).Count, "one live crash test");
        }

        [Test] public void Jump_touchdown_bursts_switch_off_match_mirror_and_W3_live_constants()
        {
            string s = Src("SkiViewGame.Jump.cs");
            foreach (var line in new[] { LiveMirror.RingSrc, LiveMirror.SheetSrc, LiveMirror.DropsSrc, LiveMirror.MistSrc }) StringAssert.Contains(line, s);
            Assert.Less(s.IndexOf("if (W3.JumpShock) W3TouchdownBursts(hv);"), s.IndexOf(LiveMirror.RingSrc), "store bursts are the else branch of the w3_jump_shock hook");
            Assert.AreEqual(LiveMirror.SheetN, W3Jump.LiveSheetN); Assert.AreEqual(LiveMirror.DropsN, W3Jump.LiveDropsN); Assert.AreEqual(LiveMirror.MistN, W3Jump.LiveMistN);
            Assert.AreEqual(LiveMirror.RingW, W3Jump.LiveRingW);
            Assert.AreEqual(16.5f, W3Jump.PitchBackDeg); Assert.AreEqual(2f, W3Jump.PitchOtfDeg);
        }

        [Test] public void Trick_live_lines_match_mirror()
        {
            string s = Src("SkiViewGame.Trick.cs");
            StringAssert.Contains(LiveMirror.Pass1FallSrc, s);
            StringAssert.Contains(LiveMirror.ReverseOnceSrc, s);
            StringAssert.Contains(LiveMirror.ReverseTableSrc, s);
            foreach (var row in LiveMirror.ChartSrc) StringAssert.Contains(row, s);
            int c = s.IndexOf("public static int ChartPoints(TrickCode c) => c switch"); Assert.Greater(c, 0);
            for (int i = 1; i < LiveMirror.ChartSrc.Length; i++) Assert.Less(s.IndexOf(LiveMirror.ChartSrc[i - 1], c), s.IndexOf(LiveMirror.ChartSrc[i], c), LiveMirror.ChartSrc[i]);
            Assert.Less(s.IndexOf(LiveMirror.ChartSrc[LiveMirror.ChartSrc.Length - 1], c), s.IndexOf("_ => 0", c), "the 22 store rows are the whole chart");
        }

        [Test] public void Audio_heavy_landing_threshold_is_live_7()
        {
            StringAssert.Contains(LiveMirror.HeavySrc, Src("SkiAudio.cs"));
            Assert.AreEqual(7f, W3Jump.HeavyVz);
        }

        [Test] public void W3_table_starter_rows_equal_live_chart()
        {
            for (int i = 0; i < LiveMirror.StarterCodes.Length; i++)
            {
                string code = LiveMirror.StarterCodes[i]; short pts = LiveMirror.StarterPts[i];
                StringAssert.StartsWith("TrickCode." + code + " ", LiveMirror.ChartSrc[i]); StringAssert.EndsWith("=> " + pts + ",", LiveMirror.ChartSrc[i]);
                int r = W3TrickRules.IndexOf(code);
                Assert.GreaterOrEqual(r, 0, code);
                Assert.AreEqual(pts, W3TrickRules.Table[r].bas, code);
                Assert.AreEqual(pts, W3TrickRules.Table[r].rev, code);
                Assert.AreEqual(code == "WB" || code == "WF", W3TrickRules.Table[r].wake, code);
            }
        }
    }
}
