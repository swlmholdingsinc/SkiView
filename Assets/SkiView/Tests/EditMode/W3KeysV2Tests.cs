using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>w3_trick_keys v2: camera key truth table (Karthik 27 Nov 2026: Trick mode C = side slide only, camera on V; other modes
    /// C = camera; switch off = 10465f88), reverse for the keyed codes per the IWWF 2026 9.22 chart, and the spin rate left unchanged.</summary>
    public class W3KeysV2Tests
    {
        enum GameMode { Slalom, Jump, Trick }
        static readonly GameMode[] Modes = { GameMode.Slalom, GameMode.Jump, GameMode.Trick };
        static readonly bool[] TF = { false, true };

        // 10465f88 SkiViewGame.cs:210  if (Input.GetKeyDown(KeyCode.C) && !(...MenuOpen...)) CycleCamera();
        static bool HeadCycles(bool cDown, bool menuOpen) => cDown && !menuOpen;

        // ---------------- camera key ----------------
        [Test] public void Camera_truth_table_per_mode_with_the_switch_on()
        {
            foreach (var m in Modes) foreach (bool c in TF) foreach (bool v in TF) foreach (bool menu in TF)
            {
                bool trick = m == GameMode.Trick;
                bool want = c && !menu;   // store rebase: camera stays C in every mode (W3KeysCam.CameraMovesToV = false)
                Assert.AreEqual(want, W3KeysCam.Cycles(true, trick, c, v, menu), $"{m} C={c} V={v} menu={menu}");
            }
            Assert.AreEqual("C", W3KeysCam.Key(true, true));
            Assert.AreEqual("C", W3KeysCam.Key(true, false));
        }

        [Test] public void Switch_off_is_the_head_line_in_every_mode()
        {
            foreach (var m in Modes) foreach (bool c in TF) foreach (bool v in TF) foreach (bool menu in TF)
                Assert.AreEqual(HeadCycles(c, menu), W3KeysCam.Cycles(false, m == GameMode.Trick, c, v, menu), $"{m} C={c} V={v} menu={menu}");
            foreach (var m in Modes) Assert.AreEqual("C", W3KeysCam.Key(false, m == GameMode.Trick));
        }

        [Test] public void Trick_mode_with_keys_C_never_cycles_and_V_never_cycles_outside_trick()
        {
            Assert.IsTrue(W3KeysCam.Cycles(true, true, true, false, false), "store: Trick + keys: C cycles (the deck does not read C)");
            Assert.IsFalse(W3KeysCam.Cycles(true, true, false, true, false), "store: V never cycles the camera (CycleAthlete)");
            Assert.IsFalse(W3KeysCam.Cycles(true, false, false, true, false), "slalom / jump + keys: V does nothing");
            Assert.IsFalse(W3KeysCam.Cycles(false, true, false, true, false), "switch off: V does nothing (as at HEAD)");
        }

        static string ScriptsDir()
        {
            string p = Path.Combine(Application.dataPath, "SkiView", "Scripts");
            if (!Directory.Exists(p)) Assert.Inconclusive("scripts folder not found: " + p);
            return p;
        }

        [Test] public void Camera_hook_is_guarded_and_the_side_slide_line_is_unchanged()
        {
            string game = File.ReadAllText(Path.Combine(ScriptsDir(), "SkiViewGame.cs"));
            StringAssert.Contains("if ((W3.TrickKeys ? W3CamKeyDown() : Input.GetKeyDown(KeyCode.C)) && !(SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false)) CycleCamera();", game);
            StringAssert.Contains("if (Input.GetKeyDown(KeyCode.V) && !(SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false) && SkiView.Wave3.W3KeysCam.AthleteOnV(W3.TrickKeys, trickMode)) CycleAthlete();", game);
            StringAssert.DoesNotContain("if (Input.GetKeyDown(KeyCode.C) && !(SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false)) CycleCamera();", game);
            Assert.AreEqual(1, Regex.Matches(game, @"GetKeyDown[^\n]*CycleCamera\(\);").Count, "one keyboard camera-cycle line (the GUI button and pad RB are not keys)");
            string trick = File.ReadAllText(Path.Combine(ScriptsDir(), "SkiViewGame.Trick.cs"));
            StringAssert.Contains("if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.Alpha1)) trickPendingAction = \"slide\";", trick);   // store deck slide line
            string v2 = File.ReadAllText(Path.Combine(ScriptsDir(), "SkiViewGame.Wave3KeysV2.cs"));
            StringAssert.Contains("bool W3CamKeyDown() => Input.GetKeyDown(W3KeysCam.OnV(true, trickMode) ? KeyCode.V : KeyCode.C);", v2);
        }

        // ---------------- reverse (IWWF 2026 9.22, 1-ski columns) ----------------
        [Test] public void Chart_rows_are_the_13_keyed_codes_and_agree_with_the_rules_table()
        {
            Assert.AreEqual(13, W3KeysRev.Chart2026.Length);
            var keyed = new HashSet<string>(); foreach (var r in W3TrickKeys.Rows) keyed.Add(r.code);
            foreach (var c in W3KeysRev.Chart2026)
            {
                Assert.IsTrue(keyed.Contains(c.code), c.code);
                int t = W3TrickRules.IndexOf(c.code);
                Assert.GreaterOrEqual(t, 0, c.code);
                Assert.AreEqual(c.bas1, W3TrickRules.Table[t].bas, c.code + " basic");
                Assert.AreEqual(c.rev1, W3TrickRules.Table[t].rev, c.code + " reverse (0 = chart '-')");
            }
        }

        [Test] public void Only_TWLF_has_no_reverse_value_in_the_2026_chart()
        {
            int with = 0;
            foreach (var c in W3KeysRev.Chart2026)
            {
                Assert.AreEqual(c.code != "TWLF", c.HasReverse, c.code);
                if (c.HasReverse) { with++; Assert.AreEqual(c.bas1, c.rev1, c.code + ": the chart lists REV == BAS"); }
            }
            Assert.AreEqual(12, with);
            Assert.AreEqual(0, W3TrickRules.Table[W3TrickRules.IndexOf("TWLF")].rev);
        }

        [Test] public void Plan_starts_the_opposite_direction_same_combo_only_for_chart_reverse_codes()
        {
            foreach (var r in W3TrickKeys.Rows)
                foreach (int bdir in new[] { 1, -1 })
                {
                    bool ok = W3KeysRev.Plan("1:" + r.code, 1, r.code, bdir, r.startBack, out int kr, out int dir);
                    if (r.code == "TWLF") { Assert.IsFalse(ok, "TWLF has no reverse"); continue; }
                    Assert.IsTrue(ok, r.code); Assert.AreEqual(-bdir, dir, r.code);
                    Assert.AreEqual(r.code, W3TrickKeys.Rows[kr].code);
                    var d = W3TrickKeys.Decode(W3TrickKeys.Rows[kr].mods, W3TrickKeys.Rows[kr].n, r.startBack);
                    Assert.AreEqual(W3KeyKind.Charted, d.kind); Assert.AreEqual(r.code, d.code, "the reverse decodes to the same code");
                }
        }

        [Test] public void Plan_refuses_other_pass_other_code_wrong_facing_and_unknown_direction()
        {
            Assert.IsFalse(W3KeysRev.Plan("1:W7B", 2, "W7B", 1, true, out _, out _), "basic was in pass 1");
            Assert.IsFalse(W3KeysRev.Plan("1:BFLO", 1, "W7B", 1, true, out _, out _), "a later basic replaced it");
            Assert.IsFalse(W3KeysRev.Plan("1:W7B", 1, "W7B", 1, false, out _, out _), "W7B starts back");
            Assert.IsFalse(W3KeysRev.Plan("1:W7B", 1, "W7B", 0, true, out _, out _));
            Assert.IsFalse(W3KeysRev.Plan(null, 1, "W7B", 1, true, out _, out _));
            Assert.IsFalse(W3KeysRev.Plan("1:B", 1, "B", 1, false, out _, out _), "starters stay on the live TryReversePrompt");
        }

        static int Row(string c) => W3TrickRules.IndexOf(c);
        static TrickAttempt A(string c, bool rev) => new TrickAttempt { row = Row(c), reverse = rev, rotationOk = true, wasAirborne = true, airPeakM = 2f, clockAtFinish = 5f };

        [Test] public void Judge_denies_the_TWLF_reverse_and_credits_a_charted_reverse()
        {
            var j = new W3TrickRules(); j.BeginRound(); j.BeginPass(1);
            var b = j.Judge(A("TWLF", false)); Assert.IsTrue(b.credited); j.Commit(b);
            var r = j.Judge(A("TWLF", true));
            Assert.IsFalse(r.credited); Assert.AreEqual(TrickReason.NoReverseValue, r.reason);
            Assert.AreEqual("No reverse value", W3TrickRules.ReasonText(TrickReason.NoReverseValue));
            var w = j.Judge(A("W7B", false)); j.Commit(w);
            var wr = j.Judge(A("W7B", true)); Assert.IsTrue(wr.credited); Assert.IsTrue(wr.asReverse); Assert.AreEqual(500, wr.pts);
            // a TWLF "reverse" with no basic anywhere still scores as the basic (IWWF 9.19 rule unchanged)
            var k = new W3TrickRules(); k.BeginRound(); k.BeginPass(1);
            var first = k.Judge(A("TWLF", true)); Assert.IsTrue(first.credited); Assert.IsFalse(first.asReverse); Assert.AreEqual(400, first.pts);
        }

        [Test] public void Reverse_is_wired_only_through_the_plan_and_the_flag_reaches_the_credit()
        {
            string dir = ScriptsDir();
            string v2 = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3KeysV2.cs"));
            StringAssert.Contains("if (!W3KeysRev.Plan(trickLastBasicKey, trickPass, w3RevCode, w3RevDir, trickFacingBack, out int ri, out int dir)) return false;", v2);
            string keys = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3Keys.cs"));
            StringAssert.Contains("if (!busy && W3KeyReverseTry()) return;", keys);
            StringAssert.Contains("W3CreditCore(d.row, d.code, d.name, rev, wake, ok); if (!rev) W3RevNote(d.code, cdir);", keys);
            StringAssert.Contains("void W3KeysReset() { w3Chain.Reset(); w3KeyActive = false; w3KeyRev = false; }", keys);
        }

        // ---------------- spin rate: the SURFACE rate is still 420 (v3 adds a hang-synced AIRBORNE rate, W3AirSpinTests) ----------------
        [Test] public void Surface_spin_rate_is_still_420_and_only_the_air_hook_reads_a_second_rate()
        {
            string dir = ScriptsDir();
            // store port 10c-store: the one declaration is the bridge field, the one reader the deck engine's AdvanceTrickSpin
            string bridge = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3DeckBridge.cs"));
            StringAssert.Contains("float trickSpinSpeed = 420f;", bridge);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(bridge, "trickSpinSpeed =").Count, "one declaration");
            StringAssert.Contains("float step = Mathf.Sign(trickSpinRemain) * (W3.TrickCrestAir && w3Airborne ? W3AirSpinRate(dt) : trickSpinSpeed) * dt;", File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3DeckEngine.cs")));
            foreach (string f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
                StringAssert.DoesNotContain("trickSpinSpeed =", Path.GetFileName(f) == "SkiViewGame.Wave3DeckBridge.cs" ? "" : File.ReadAllText(f), Path.GetFileName(f));
        }
    }
}
