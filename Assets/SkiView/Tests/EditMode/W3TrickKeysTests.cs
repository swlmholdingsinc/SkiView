using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>w3_trick_keys decoder tests: each combo maps to exactly one code, no collision with the 7 starter codes, the old
    /// decoder is unchanged with the switch off, and no new binding collides with an existing GetKey/GetAxis/GetButton use.</summary>
    public class W3TrickKeysTests
    {
        static readonly string[] Starter7 = { "S", "B", "F", "O", "BB", "WB", "WF" };
        static readonly string[] The13 = { "W7B", "TWLF", "SL7F", "BFLO", "BFL5B", "BFL5F", "FFLB", "FFLBB", "FFL5F", "BFLSLBB", "BFLSLO", "BFLSL5F", "FFLSL5F" };
        static readonly W3KeyMods[] AllMods =
        {
            W3KeyMods.None, W3KeyMods.Toe, W3KeyMods.SkiLine, W3KeyMods.BackFlip, W3KeyMods.FrontFlip,
            W3KeyMods.BackFlip | W3KeyMods.SkiLine, W3KeyMods.FrontFlip | W3KeyMods.SkiLine,
        };

        // ---------------- mirrors of the LIVE (10465f88) Trick.cs decoder, used for switch-off parity ----------------
        // Trick.cs:361  int dir = Input.GetKeyDown(KeyCode.Q) ? 1 : -1;   Trick.cs:439-449 BeginSpin classification
        static string LiveBeginSpinCode(bool back, float degrees, bool wake)
        {
            if (Mathf.Abs(degrees - 360f) < 1f) return back ? "BB" : "O";
            if (wake) return back ? "WF" : "WB";
            return back ? "F" : "B";
        }
        // Trick.cs:376-386 swipe classifier (first two branches; the third is the 180 spin)
        static string LiveSwipe(float dx, float dy, float dur, out int dir)
        {
            dir = 0;
            if (Mathf.Sqrt(dx * dx + dy * dy) > 80f)   // Vector2.magnitude = (float)Math.Sqrt(x*x + y*y)
            {
                dir = dx < 0f ? 1 : -1;
                if (dur < 0.35f && Mathf.Abs(dx) < 120f) return "slide";
                return "spin";
            }
            return "none";
        }

        // ---------------- table integrity ----------------
        [Test] public void Rows_are_exactly_the_13_nov2026_codes_and_all_exist_in_the_rules_table()
        {
            var codes = new List<string>(); foreach (var r in W3TrickKeys.Rows) codes.Add(r.code);
            CollectionAssert.AreEquivalent(The13, codes);
            foreach (var r in W3TrickKeys.Rows)
            {
                int row = W3TrickRules.IndexOf(r.code);
                Assert.GreaterOrEqual(row, 0, r.code);
                TrickRow t = W3TrickRules.Table[row];
                bool flipMods = (r.mods & (W3KeyMods.BackFlip | W3KeyMods.FrontFlip)) != 0;
                Assert.AreEqual(t.flip, flipMods, r.code + " flip flag");
                Assert.AreEqual(t.toe, (r.mods & W3KeyMods.Toe) != 0, r.code + " toe flag");
                Assert.IsTrue(t.wake, r.code + " is a wake trick in the table");
                Assert.IsTrue(W3TrickKeys.ValidMods(r.mods), r.code);
                Assert.That(r.n, Is.InRange(1, W3TrickKeys.MaxTaps));
            }
        }

        [Test] public void Code_letters_agree_with_the_combo_degrees_and_facing()
        {
            // IWWF 9.22 naming: O/BB 360, 5B/5F 540, 7F/7B 720, trailing B/F = ends back / front; flip prefix BFL/FFL; SL = ski line; TW = toe wake
            var deg = new Dictionary<string, int> { { "W7B", 720 }, { "TWLF", 180 }, { "SL7F", 720 }, { "BFLO", 360 }, { "BFL5B", 540 }, { "BFL5F", 540 }, { "FFLB", 180 },
                { "FFLBB", 360 }, { "FFL5F", 540 }, { "BFLSLBB", 360 }, { "BFLSLO", 360 }, { "BFLSL5F", 540 }, { "FFLSL5F", 540 } };
            foreach (var r in W3TrickKeys.Rows)
            {
                Assert.AreEqual(deg[r.code], r.Degrees, r.code);
                bool endsBack = W3TrickKeys.EndsBack(r.startBack, r.n);
                if (r.code.EndsWith("F") || r.code.EndsWith("O")) Assert.IsFalse(endsBack, r.code + " ends front");
                else Assert.IsTrue(endsBack, r.code + " ends back");     // ...B, ...BB
                Assert.AreEqual(r.code.StartsWith("BFL"), (r.mods & W3KeyMods.BackFlip) != 0, r.code);
                Assert.AreEqual(r.code.StartsWith("FFL"), (r.mods & W3KeyMods.FrontFlip) != 0, r.code);
                Assert.AreEqual(r.code.Contains("SL"), (r.mods & W3KeyMods.SkiLine) != 0, r.code);
                Assert.AreEqual(r.code.StartsWith("TW"), (r.mods & W3KeyMods.Toe) != 0, r.code);
            }
        }

        // ---------------- each combo -> exactly one code ----------------
        [Test] public void Every_valid_combo_decodes_to_one_result_and_each_of_the_13_codes_has_exactly_one_combo()
        {
            var perCode = new Dictionary<string, int>(); int combos = 0, charted = 0, legacy = 0, uncharted = 0;
            foreach (var m in AllMods) for (int n = 1; n <= W3TrickKeys.MaxTaps; n++) foreach (bool back in new[] { false, true })
            {
                combos++; var d = W3TrickKeys.Decode(m, n, back);
                switch (d.kind)
                {
                    case W3KeyKind.Charted: charted++; perCode[d.code] = perCode.TryGetValue(d.code, out int c) ? c + 1 : 1; Assert.GreaterOrEqual(d.row, 0); break;
                    case W3KeyKind.Legacy: legacy++; Assert.AreEqual(W3KeyMods.None, m); Assert.LessOrEqual(n, 2); break;
                    case W3KeyKind.Uncharted: uncharted++; Assert.IsNull(d.code); Assert.AreEqual(-1, d.row); break;
                    default: Assert.Fail("valid combo decoded Invalid: " + m + " n" + n); break;
                }
            }
            Assert.AreEqual(7 * 4 * 2, combos);
            Assert.AreEqual(13, charted); Assert.AreEqual(4, legacy); Assert.AreEqual(combos - 17, uncharted);
            foreach (string code in The13) Assert.AreEqual(1, perCode[code], code + " must have exactly one key combo");
            Assert.AreEqual(13, perCode.Count);
        }

        [Test] public void Each_row_round_trips_through_Decode()
        {
            foreach (var r in W3TrickKeys.Rows)
            {
                var d = W3TrickKeys.Decode(r.mods, r.n, r.startBack);
                Assert.AreEqual(W3KeyKind.Charted, d.kind, r.code); Assert.AreEqual(r.code, d.code); Assert.AreEqual(r.Degrees, d.degrees);
                Assert.AreEqual(W3TrickRules.IndexOf(r.code), d.row); Assert.AreEqual(W3TrickKeys.EndsBack(r.startBack, r.n), d.endsBack);
                float fd = (r.mods & W3KeyMods.FrontFlip) != 0 ? 1f : (r.mods & W3KeyMods.BackFlip) != 0 ? -1f : 0f;
                Assert.AreEqual(fd, d.flipDir); Assert.AreEqual(fd != 0f, d.flip);
            }
        }

        [Test] public void Invalid_chords_and_tap_counts_never_decode_to_a_code()
        {
            var bad = new[] { W3KeyMods.BackFlip | W3KeyMods.FrontFlip, W3KeyMods.Toe | W3KeyMods.SkiLine, W3KeyMods.Toe | W3KeyMods.BackFlip, W3KeyMods.Toe | W3KeyMods.FrontFlip,
                              W3KeyMods.BackFlip | W3KeyMods.FrontFlip | W3KeyMods.SkiLine };
            foreach (var m in bad) { Assert.IsFalse(W3TrickKeys.ValidMods(m), m.ToString()); for (int n = 1; n <= 4; n++) Assert.AreEqual(W3KeyKind.Invalid, W3TrickKeys.Decode(m, n, true).kind); }
            Assert.AreEqual(W3KeyKind.Invalid, W3TrickKeys.Decode(W3KeyMods.None, 0, false).kind);
            Assert.AreEqual(W3KeyKind.Invalid, W3TrickKeys.Decode(W3KeyMods.None, 5, false).kind);
        }

        [Test] public void Uncharted_combos_are_named_not_guessed_for_example_wake_540_and_wrong_start_facing()
        {
            var d = W3TrickKeys.Decode(W3KeyMods.None, 3, false);        // 540 from the front: W5B is not in the table
            Assert.AreEqual(W3KeyKind.Uncharted, d.kind); Assert.AreEqual(540, d.degrees);
            Assert.AreEqual(W3KeyKind.Uncharted, W3TrickKeys.Decode(W3KeyMods.BackFlip, 2, true).kind);   // BFLBB (B-B) is not one of the 13
            Assert.AreEqual(W3KeyKind.Uncharted, W3TrickKeys.Decode(W3KeyMods.None, 4, false).kind);      // W7F
            Assert.AreEqual(-1, W3TrickRules.IndexOf("W7F")); Assert.AreEqual(-1, W3TrickRules.IndexOf("BFLBB"));
        }

        // ---------------- no collision with the 7 starter codes ----------------
        [Test] public void No_charted_combo_produces_a_starter_code_and_starters_are_reached_only_by_legacy_combos()
        {
            foreach (var m in AllMods) for (int n = 1; n <= 4; n++) foreach (bool back in new[] { false, true })
            {
                var d = W3TrickKeys.Decode(m, n, back);
                if (d.kind == W3KeyKind.Charted) CollectionAssert.DoesNotContain(Starter7, d.code);
                if (d.kind == W3KeyKind.Legacy) { Assert.AreEqual(W3KeyMods.None, m); CollectionAssert.Contains(new[] { "B", "F", "O", "BB" }, d.code); }
            }
            // the four legacy combos are exactly B / F / O / BB, one each; wake just prefixes W on the 180s (live BeginSpin)
            var seen = new HashSet<string>();
            foreach (bool back in new[] { false, true }) foreach (int n in new[] { 1, 2 }) seen.Add(W3TrickKeys.Decode(W3KeyMods.None, n, back).code);
            CollectionAssert.AreEquivalent(new[] { "B", "F", "O", "BB" }, seen);
            Assert.AreEqual("WB", W3TrickKeys.LegacyCode(false, 1, true)); Assert.AreEqual("WF", W3TrickKeys.LegacyCode(true, 1, true));
            foreach (string code in The13) CollectionAssert.DoesNotContain(Starter7, code);
        }

        [Test] public void Side_slide_S_stays_on_Z_C_and_the_quick_flick_and_is_not_a_chain_code()
        {
            Assert.AreEqual(W3SwipeKind.Slide, W3TrickKeys.ClassifySwipe(-100f, 0f, 0.2f, out int dir)); Assert.AreEqual(1, dir);
            foreach (var r in W3TrickKeys.Rows) Assert.AreNotEqual("S", r.code);
            CollectionAssert.DoesNotContain(W3TrickKeys.NewKeys, "Z"); CollectionAssert.DoesNotContain(W3TrickKeys.NewKeys, "C");
        }

        // ---------------- switch off = the old decoder ----------------
        [Test] public void Switch_gate_requires_keys_and_rules()
        {
            Assert.IsFalse(W3TrickKeys.Enabled(false, false)); Assert.IsFalse(W3TrickKeys.Enabled(false, true));
            Assert.IsFalse(W3TrickKeys.Enabled(true, false), "keys without rules would feed uncharted codes to the legacy judge");
            Assert.IsTrue(W3TrickKeys.Enabled(true, true));
        }

        [Test] public void Legacy_decoder_parity_BeginSpin_classification_and_Q_E_direction()
        {
            foreach (bool back in new[] { false, true }) foreach (bool wake in new[] { false, true })
            {
                Assert.AreEqual(LiveBeginSpinCode(back, 180f, wake), W3TrickKeys.LegacyCode(back, 1, wake));
                Assert.AreEqual(LiveBeginSpinCode(back, 360f, wake), W3TrickKeys.LegacyCode(back, 2, wake));
            }
            Assert.AreEqual(1, W3TrickKeys.QeDir(true, false)); Assert.AreEqual(-1, W3TrickKeys.QeDir(false, true));
            Assert.AreEqual(1, W3TrickKeys.QeDir(true, true), "both in one frame: Q wins like the live ?: expression");
            Assert.AreEqual(0, W3TrickKeys.QeDir(false, false));
        }

        [Test] public void Legacy_swipe_classifier_parity_on_a_grid()
        {
            for (float dx = -300f; dx <= 300f; dx += 10f) for (float dy = -300f; dy <= 300f; dy += 25f) foreach (float dur in new[] { 0.05f, 0.34f, 0.35f, 0.6f })
            {
                string live = LiveSwipe(dx, dy, dur, out int ld);
                var k = W3TrickKeys.ClassifySwipe(dx, dy, dur, out int d);
                string mine = k == W3SwipeKind.None ? "none" : k == W3SwipeKind.Slide ? "slide" : "spin";
                Assert.AreEqual(live, mine, $"dx{dx} dy{dy} dur{dur}"); Assert.AreEqual(ld, d);
            }
        }

        [Test] public void First_plain_tap_begins_a_180_at_once_like_live_and_a_later_tap_is_a_new_trick()
        {
            var c = new W3Chain();
            Assert.AreEqual(W3TapResult.Begin, c.Tap(10f, 1, W3KeyMods.None, false, false));
            Assert.AreEqual(1, c.n);
            Assert.AreEqual(W3TapResult.Begin, c.Tap(10.31f, 1, W3KeyMods.None, false, false), "outside the 0.30 s window, not busy: a new chain");
            Assert.AreEqual(1, c.n);
        }

        // ---------------- chain state machine ----------------
        [Test] public void Chain_extends_inside_the_window_up_to_720_and_ignores_the_fifth_tap()
        {
            var c = new W3Chain(); float t = 5f;
            Assert.AreEqual(W3TapResult.Begin, c.Tap(t, -1, W3KeyMods.None, true, false));
            for (int k = 2; k <= 4; k++) { t += 0.2f; Assert.AreEqual(W3TapResult.Extend, c.Tap(t, -1, W3KeyMods.None, true, true), "tap " + k); Assert.AreEqual(k, c.n); }
            t += 0.2f; Assert.AreEqual(W3TapResult.Ignored, c.Tap(t, -1, W3KeyMods.None, true, true)); Assert.AreEqual(4, c.n);
        }

        [Test] public void Chain_window_edge_and_direction_rules()
        {
            var c = new W3Chain(); c.Tap(1f, 1, W3KeyMods.None, false, false);
            Assert.AreEqual(W3TapResult.Extend, c.Tap(1.25f, 1, W3KeyMods.None, false, true), "0.25 s gap is inside the live < 0.30 s window");
            Assert.AreEqual(W3TapResult.Ignored, c.Tap(1.60f, 1, W3KeyMods.None, false, true), "0.35 s after the last tap while still spinning: outside the window");
            var d = new W3Chain(); d.Tap(1f, 1, W3KeyMods.None, false, false);
            Assert.AreEqual(W3TapResult.Ignored, d.Tap(1.1f, -1, W3KeyMods.None, false, true), "opposite direction while the spin runs: ignored (live blocks input while spinning)");
            Assert.AreEqual(W3TapResult.Ignored, d.Tap(1.5f, 1, W3KeyMods.None, false, true), "expired chain + busy: ignored");
            Assert.AreEqual(W3TapResult.Begin, d.Tap(2.0f, -1, W3KeyMods.None, true, false));
            Assert.AreEqual(-1, d.dir);
        }

        [Test] public void Chord_is_latched_on_the_first_tap_and_start_facing_is_the_facing_at_tap_one()
        {
            var c = new W3Chain();
            Assert.AreEqual(W3TapResult.Begin, c.Tap(1f, 1, W3KeyMods.BackFlip, true, false));
            Assert.AreEqual(W3TapResult.Extend, c.Tap(1.2f, 1, W3KeyMods.None, false, true));      // later chord / facing do not matter
            Assert.AreEqual(W3KeyMods.BackFlip, c.mods); Assert.IsTrue(c.startBack); Assert.AreEqual(2, c.n);
            Assert.AreEqual(W3KeyKind.Uncharted, W3TrickKeys.Decode(c.mods, c.n, c.startBack).kind);
        }

        [Test] public void Invalid_chord_at_tap_one_starts_nothing()
        {
            var c = new W3Chain();
            Assert.AreEqual(W3TapResult.Ignored, c.Tap(1f, 1, W3KeyMods.BackFlip | W3KeyMods.FrontFlip, false, false));
            Assert.IsFalse(c.active);
        }

        [Test] public void Every_row_is_reachable_through_the_chain_in_both_spin_directions()
        {
            foreach (var r in W3TrickKeys.Rows) foreach (int dir in new[] { 1, -1 })
            {
                var c = new W3Chain(); float t = 3f;
                Assert.AreEqual(W3TapResult.Begin, c.Tap(t, dir, r.mods, r.startBack, false), r.code);
                for (int k = 2; k <= r.n; k++) { t += 0.25f; Assert.AreEqual(W3TapResult.Extend, c.Tap(t, dir, r.mods, r.startBack, true), r.code); }
                var d = W3TrickKeys.Decode(c.mods, c.n, c.startBack);
                Assert.AreEqual(r.code, d.code, r.code + " dir " + dir);
            }
        }

        [Test] public void Decoded_rows_judge_credited_in_a_fresh_round_and_need_lift()
        {
            foreach (var r in W3TrickKeys.Rows)
            {
                var d = W3TrickKeys.Decode(r.mods, r.n, r.startBack);
                var j = new W3TrickRules(); j.BeginRound(); j.BeginPass(1);
                var ok = j.Judge(new TrickAttempt { row = d.row, rotationOk = true, wasAirborne = true, airPeakM = 2f, clockAtFinish = 5f });
                Assert.IsTrue(ok.credited, r.code); Assert.AreEqual(W3TrickRules.Table[d.row].bas, ok.pts);
                var flat = j.Judge(new TrickAttempt { row = d.row, rotationOk = true, wasAirborne = true, airPeakM = 0f, clockAtFinish = 5f });
                Assert.AreEqual(TrickReason.NoWakeLift, flat.reason, r.code);
            }
        }

        [Test] public void Pose_family_follows_the_chord()
        {
            Assert.AreEqual(TrickPoseMode.Flip, W3TrickKeys.PoseFor(W3KeyMods.BackFlip | W3KeyMods.SkiLine));
            Assert.AreEqual(TrickPoseMode.Flip, W3TrickKeys.PoseFor(W3KeyMods.FrontFlip));
            Assert.AreEqual(TrickPoseMode.ToeHold, W3TrickKeys.PoseFor(W3KeyMods.Toe));
            Assert.AreEqual(TrickPoseMode.None, W3TrickKeys.PoseFor(W3KeyMods.None));
            Assert.AreEqual(TrickPoseMode.None, W3TrickKeys.PoseFor(W3KeyMods.SkiLine));
        }

        // ---------------- gamepad stick (legacy joystick axis) ----------------
        [Test] public void Stick_flick_is_a_rising_edge_with_left_equals_CCW()
        {
            Assert.AreEqual(1, W3TrickKeys.StickTap(0f, -0.6f)); Assert.AreEqual(-1, W3TrickKeys.StickTap(0f, 0.6f));
            Assert.AreEqual(0, W3TrickKeys.StickTap(-0.6f, -0.9f), "held stick is not a new tap");
            Assert.AreEqual(0, W3TrickKeys.StickTap(0f, 0.49f)); Assert.AreEqual(0, W3TrickKeys.StickTap(0f, -0.49f));
            Assert.AreEqual(-1, W3TrickKeys.StickTap(-0.9f, 0.9f), "snap from full left to full right");
            Assert.AreEqual(W3TrickKeys.StickThreshold, 0.5f);
            Assert.AreEqual("W3TrickX", W3TrickKeys.StickAxis);
        }

        [Test] public void ModsFrom_maps_each_held_key_to_one_flag()
        {
            Assert.AreEqual(W3KeyMods.Toe, W3TrickKeys.ModsFrom(true, false, false, false));
            Assert.AreEqual(W3KeyMods.SkiLine, W3TrickKeys.ModsFrom(false, true, false, false));
            Assert.AreEqual(W3KeyMods.BackFlip, W3TrickKeys.ModsFrom(false, false, true, false));
            Assert.AreEqual(W3KeyMods.FrontFlip, W3TrickKeys.ModsFrom(false, false, false, true));
            Assert.AreEqual(W3KeyMods.None, W3TrickKeys.ModsFrom(false, false, false, false));
        }

        // ---------------- no binding conflicts (greps the shipped sources) ----------------
        static string ScriptsDir()
        {
            string p = Path.Combine(Application.dataPath, "SkiView", "Scripts");
            if (!Directory.Exists(p)) Assert.Inconclusive("scripts folder not found: " + p);
            return p;
        }
        static IEnumerable<string> Sources(string dir) { foreach (string f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)) yield return f; }

                [Test] public void New_keys_do_not_collide_with_any_KeyCode_the_game_already_reads()
        {
            string dir = ScriptsDir(); var bound = new HashSet<string>();
            foreach (string f in Sources(dir))
            {
                if (Path.GetFileName(f) == "SkiViewGame.Wave3Keys.cs") continue;   // reads Bindings, not KeyCode literals
                if (f.Contains(Path.DirectorySeparatorChar + "Wave3" + Path.DirectorySeparatorChar)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(f), @"KeyCode\.(\w+)")) bound.Add(m.Groups[1].Value);
            }
            CollectionAssert.IsNotEmpty(bound, "the live Q/E/Space reads must be found");
            CollectionAssert.IsSupersetOf(bound, new[] { "Q", "E", "Z", "C", "Space", "R", "P", "S", "A", "D", "JoystickButton5" });
            // Wave3Keys is data-driven from W3TrickKeys.Bindings (Karthik may remap without touching Wave3Keys).
            string keysCs = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Wave3Keys.cs"));
            StringAssert.Contains("W3KeyBind", File.ReadAllText(Path.Combine(dir, "Wave3", "W3TrickKeys.cs")));
            StringAssert.Contains("W3KeyHeld(W3KeyRole.Toe)", keysCs);
            StringAssert.Contains("W3KeyDown(W3KeyRole.SpinCCW)", keysCs);
            var expected = new List<string>(W3TrickKeys.NewKeys);
            CollectionAssert.Contains(expected, "H"); CollectionAssert.Contains(expected, "G"); CollectionAssert.DoesNotContain(expected, "B");   // store remap: toe H
            CollectionAssert.Contains(expected, "JoystickButton0");
            var known = new HashSet<string>(W3TrickKeys.KnownFoldInClashes);
            foreach (string k in W3TrickKeys.NewKeys)
            {
                if (known.Contains(k))
                    CollectionAssert.Contains(bound, k, "KnownFoldInClashes entry " + k + " is not an existing KeyCode use (drop it if Karthik remaps)");
                else
                    CollectionAssert.DoesNotContain(bound, k, "new binding " + k + " collides with an existing KeyCode use");
            }
            foreach (string k in W3TrickKeys.ReservedKeys)
            {
                CollectionAssert.DoesNotContain(W3TrickKeys.NewKeys, k);
                foreach (var b in W3TrickKeys.Bindings) { Assert.AreNotEqual(k, b.key); Assert.AreNotEqual(k, b.pad); }
            }
            CollectionAssert.IsEmpty(known, "Karthik moved back flip off B to G; no remaining KnownFoldInClashes");
            // v2 + Karthik: V is never a trick chord. In Trick + keys ON it is the camera (W3CamKeyDown); CycleAthlete is disabled in that case only.
            foreach (string f in Sources(dir))
                foreach (string line in File.ReadAllLines(f))
                    if (line.Contains("KeyCode.V") && !line.TrimStart().StartsWith("//") && !line.Contains("CycleAthlete();"))
                        StringAssert.Contains("W3KeysCam.OnV(true, trickMode) ? KeyCode.V : KeyCode.C", line, Path.GetFileName(f));
        }

[Test] public void No_other_script_reads_axes_buttons_or_the_stick_axis()
        {
            string dir = ScriptsDir();
            foreach (string f in Sources(dir))
            {
                if (f.Contains(Path.DirectorySeparatorChar + "Wave3" + Path.DirectorySeparatorChar) || f.Contains(Path.DirectorySeparatorChar + "Tests" + Path.DirectorySeparatorChar)) continue;
                string s = File.ReadAllText(f), name = Path.GetFileName(f);
                if (name != "SkiViewGame.Wave3Keys.cs")
                {
                    Assert.IsFalse(Regex.IsMatch(s, @"Input\.GetAxis(Raw)?\("), name + " reads an axis");
                    Assert.IsFalse(Regex.IsMatch(s, @"Input\.GetButton(Down|Up)?\("), name + " reads a named button");
                    StringAssert.DoesNotContain("W3TrickX", s, name);
                }
                else
                {
                    Assert.AreEqual(1, Regex.Matches(s, @"Input\.GetAxisRaw\(").Count, "exactly one axis read, the stick");
                    Assert.IsFalse(Regex.IsMatch(s, @"Input\.GetButton(Down|Up)?\("));
                }
            }
        }

        [Test] public void Keys_code_hard_codes_no_toe_handle_geometry_so_the_toe_target_follows_the_rig_anchor()
        {
            // Diego folds Wave 3 onto the 6d2n rig and retargets the toe handle to the 6d2n toe-loop anchor: the keys patch must not
            // carry the old W3 anchor / foot / handle offsets. TWLF only selects the ToeHold pose; the rig owns where the foot goes.
            string dir = ScriptsDir();
            foreach (string f in new[] { Path.Combine(dir, "SkiViewGame.Wave3Keys.cs"), Path.Combine(dir, "Wave3", "W3TrickKeys.cs") })
            {
                string s = File.ReadAllText(f);
                Assert.IsFalse(Regex.IsMatch(s, @"W3ToeFoot|W3ToeAnchor|W3ToeHandle|ToeLoopAnchor|ToeFootLift|ToeHandleTransfer|ToeHandleRelease|ToeStandCrouch|legLen|0\.95f"), Path.GetFileName(f));
            }
        }

        [Test] public void Hooks_are_guarded_and_the_legacy_decoder_lines_are_intact()
        {
            string s = File.ReadAllText(Path.Combine(ScriptsDir(), "SkiViewGame.Trick.cs"));
            // Store rebase: the store Trick Deck (LatchTrickKeys) is the live decoder; W3KeysRead runs beside it and the store lines are unguarded (store wins).
            // store port 10c-store: Update latches the keys (store LatchTrickKeys pattern); TrickStep consumes them after the air step (ReadTrickInput)
            StringAssert.Contains("if (W3.TrickKeys) W3KeysLatch();", s);
            StringAssert.DoesNotContain("W3KeysRead(", s);
            Assert.Less(s.IndexOf("if (W3.TrickKeys) W3KeysLatch();"), s.IndexOf("void TrickStep(float dt)"), "latch in Update, before TrickStep");
            StringAssert.Contains("if (W3.TrickKeys) W3KeysRead(dt);", File.ReadAllText(Path.Combine(ScriptsDir(), "SkiViewGame.Wave3DeckEngine.cs")));
            StringAssert.Contains("if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.Alpha1)) trickPendingAction = \"slide\";", s);
            StringAssert.Contains("else if (Input.GetKeyDown(KeyCode.Q)) trickPendingAction = \"spinL\";", s);
            StringAssert.Contains("else if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Alpha2)) trickPendingAction = \"spinR\";", s);
            StringAssert.Contains("else if (Input.GetKeyDown(KeyCode.R)) trickPendingAction = \"reverse\";", s);
            // Sol's Wave 2 80 ms pop buffer wraps the store Space line. Keys must not take Space over.
            StringAssert.Contains("else if (Input.GetKeyDown(KeyCode.Space)) { if (W2PopBuffered()) return; trickPendingAction = \"pop\"; }", s);
            StringAssert.DoesNotContain("if (W3.TrickKeys && Input.GetKeyDown(KeyCode.Space))", s);
            StringAssert.DoesNotContain("!W3.TrickKeys", s);   // no store binding is switched off by w3_trick_keys
            string bridge = File.ReadAllText(Path.Combine(ScriptsDir(), "SkiViewGame.Wave3DeckBridge.cs"));
            StringAssert.Contains("if (W3.TrickKeys && W3KeysFailLog(reason)) trickSpinCode = null;", bridge);
            StringAssert.Contains("public const bool W3TrickDeckPorted = true;", bridge);   // 10c-store: ported; the switches still default OFF (W3SwitchesTests)
        }
    }
}
