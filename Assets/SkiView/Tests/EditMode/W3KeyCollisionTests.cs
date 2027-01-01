using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>Zero-collision inventory for w3_trick_keys (Karthik, 27 Nov 2026). For every mode, with keys ON and OFF
    /// (and with the menu open or closed), no KeyCode may map to two actions except documented store-exclusive ones.
    /// Store rebase (Diego, 27 Nov 2026; Karthik 11:52 PM ruling): the inventory is the REAL Booster store bindings (Trick Deck LatchTrickKeys,
    /// jump air trim, first-person look-down, drop, UI) and the store bindings win: every W3 role moved to keys free across the store and every
    /// mode, only under w3_trick_keys (W3TrickKeys.Bindings). Store_trick_deck_keys_are_in_the_inventory reads the live store source so the
    /// inventory cannot drift from the shipped LatchTrickKeys.</summary>
    public class W3KeyCollisionTests
    {
        enum M { Slalom, Jump, Trick, Turn, Drop }

        struct Bind
        {
            public string key, action;
            public bool? keysOn, trick, menu, drop;
            public M? mode;
            public Bind(string key, string action, bool? keysOn = null, bool? trick = null, bool? menu = null, M? mode = null, bool? drop = null)
            { this.key = key; this.action = action; this.keysOn = keysOn; this.trick = trick; this.menu = menu; this.mode = mode; this.drop = drop; }
            public bool Active(M m, bool keys, bool menuOpen, bool dropOpen)
            {
                if (keysOn != null && keysOn.Value != keys) return false;
                if (trick != null && trick.Value != (m == M.Trick)) return false;
                if (menu != null && menu.Value != menuOpen) return false;
                if (mode != null && mode.Value != m) return false;
                if (drop != null && drop.Value != dropOpen) return false;
                return true;
            }
        }

        // Documented store-exclusive exceptions (pre-existing in the shipped store build, not W3): in Jump flight S / DownArrow are both the
        // first-person look-down (Cams.cs) and the air-trim down (Jump.cs, 211); W / UpArrow are air-trim up in Jump and the back flip in Trick
        // (mode-exclusive, no clash). Main's C camera + side-slide clash does not exist on the store (the deck slides on Z / X / 1).
        static readonly string[] DocumentedExclusive = { "S|LookDown+AirTrimDown|Jump", "DownArrow|LookDown+AirTrimDown|Jump" };

        static Bind[] Inventory()
        {
            var list = new List<Bind>
            {
                new Bind("P", "Autopilot"),
                new Bind("Escape", "ToggleMenu"),
                new Bind("Tab", "EndTutorial"),
                new Bind("F3", "FpsOverlay"),
                new Bind("F6", "AudioDevFire1"),            // SkiAudio.cs DevFire(1), Dec 15 baseline
                new Bind("F7", "AudioDevFire2"),            // SkiAudio.cs DevFire(2), Dec 15 baseline
                new Bind("F8", "DebugSideCam211"),          // 6d2n SideCam211 (called from SkiViewGame.cs; file may land with 6d2n6)
                new Bind("F9", "FrameDump211"),
                new Bind("B", "CycleCurrentModeSki", menu: false),
                // Camera / athlete (store wins): C = CycleCamera and V = CycleAthlete in every mode, keys ON or OFF (store Trick does not read C,
                // so the camera no longer moves to V under w3_trick_keys: W3KeysCam.CameraMovesToV = false). Menus keep the live !MenuOpen guard.
                new Bind("C", "CycleCamera", menu: false),
                new Bind("V", "CycleAthlete", menu: false),
                // Store Trick Deck (SkiViewGame.Trick.cs LatchTrickKeys; Trick mode, no menu): read with keys ON or OFF (store wins)
                new Bind("Z", "DeckSlide", trick: true, menu: false),
                new Bind("X", "DeckSlide", trick: true, menu: false),
                new Bind("Alpha1", "DeckSlide", trick: true, menu: false),
                new Bind("Q", "DeckSpinL", trick: true, menu: false),
                new Bind("E", "DeckSpinR", trick: true, menu: false),
                new Bind("Alpha2", "DeckSpinR", trick: true, menu: false),
                new Bind("Alpha3", "DeckSpin360", trick: true, menu: false),
                new Bind("Alpha4", "DeckWake360", trick: true, menu: false),
                new Bind("Alpha8", "DeckWake540", trick: true, menu: false),
                new Bind("W", "DeckBackFlip", trick: true, menu: false),
                new Bind("UpArrow", "DeckBackFlip", trick: true, menu: false),
                new Bind("Alpha5", "DeckBackFlip", trick: true, menu: false),
                new Bind("F", "DeckFrontFlip", trick: true, menu: false),
                new Bind("Alpha6", "DeckFrontFlip", trick: true, menu: false),
                new Bind("Alpha7", "DeckFlip180", trick: true, menu: false),
                new Bind("R", "DeckReverse", trick: true, menu: false),
                new Bind("T", "DeckToe360", trick: true, menu: false),
                new Bind("Y", "DeckToeWakeBack", trick: true, menu: false),
                new Bind("Space", "TrickPop", trick: true),
                new Bind("Space", "JumpPress", mode: M.Jump, menu: false, drop: false),
                new Bind("Space", "SkipTurn", mode: M.Turn),
                new Bind("Space", "ChooseRope", drop: true),
                new Bind("Return", "ChooseRope", drop: true),
                new Bind("KeypadEnter", "ChooseRope", drop: true),
                new Bind("S", "ChooseRopeShort", drop: true),
                new Bind("S", "LookDown", drop: false),
                new Bind("DownArrow", "LookDown"),
                // Store jump flight air trim (SkiViewGame.Jump.cs, 211): W / UpArrow up, S / DownArrow down
                new Bind("W", "AirTrimUp", mode: M.Jump),
                new Bind("UpArrow", "AirTrimUp", mode: M.Jump),
                new Bind("S", "AirTrimDown", mode: M.Jump),
                new Bind("DownArrow", "AirTrimDown", mode: M.Jump),
                new Bind("A", "SteerLeft"),
                new Bind("D", "SteerRight"),
                new Bind("LeftArrow", "SteerLeft"),
                new Bind("RightArrow", "SteerRight"),
                new Bind("A", "DropHighlightLong", drop: true),
                new Bind("D", "DropHighlightShort", drop: true),
                new Bind("LeftArrow", "DropHighlightLong", drop: true),
                new Bind("RightArrow", "DropHighlightShort", drop: true),
                new Bind("Alpha1", "DropHighlightLong", drop: true),
                new Bind("Alpha2", "DropHighlightShort", drop: true),
                new Bind("L", "DropHighlightLong", drop: true),
                // w3_trick_keys (W3TrickKeys.Bindings, remapped 27 Nov 2026): only when keys ON and Trick mode; all free across the store
                new Bind("H", "W3ToeMod", keysOn: true, trick: true),
                new Bind("J", "W3SkiLineMod", keysOn: true, trick: true),
                new Bind("G", "W3BackFlipMod", keysOn: true, trick: true),
                new Bind("K", "W3FrontFlipMod", keysOn: true, trick: true),
                new Bind("U", "W3SpinCCW", keysOn: true, trick: true),
                new Bind("I", "W3SpinCW", keysOn: true, trick: true),
                new Bind("O", "W3KeyedReverse", keysOn: true, trick: true),
            };
            return list.ToArray();
        }

        static bool Active(Bind b, M m, bool keys, bool menu, bool drop) => b.Active(m, keys, menu, drop);

        [Test] public void No_KeyCode_maps_to_two_actions_in_any_mode_with_keys_on_or_off()
        {
            var inv = Inventory();
            var clashes = new List<string>();
            foreach (M m in Enum.GetValues(typeof(M)))
            foreach (bool keys in new[] { false, true })
            foreach (bool menu in new[] { false, true })
            foreach (bool drop in new[] { false, true })
            {
                if (drop && m != M.Drop) continue;
                if (!drop && m == M.Drop) continue;
                var byKey = new Dictionary<string, List<string>>();
                foreach (var b in inv)
                {
                    if (!Active(b, m, keys, menu, drop)) continue;
                    if (!byKey.TryGetValue(b.key, out var acts)) byKey[b.key] = acts = new List<string>();
                    if (!acts.Contains(b.action)) acts.Add(b.action);
                }
                foreach (var kv in byKey)
                {
                    if (kv.Value.Count < 2) continue;
                    string id = kv.Key + "|" + string.Join("+", kv.Value) + "|" + m + "|keys" + (keys ? "On" : "Off") + "|" + (menu ? "menu" : "!menu");
                    bool documented = Array.IndexOf(DocumentedExclusive, kv.Key + "|" + string.Join("+", kv.Value) + "|" + m) >= 0;
                    // Drop highlight shares A/D/arrows with steer while the rope choice is open (pre-existing, drop-only).
                    if (drop && (kv.Key == "A" || kv.Key == "D" || kv.Key == "LeftArrow" || kv.Key == "RightArrow")
                        && kv.Value.Count == 2 && kv.Value.Exists(a => a.StartsWith("Steer")) && kv.Value.Exists(a => a.StartsWith("DropHighlight")))
                        documented = true;
                    if (!documented) clashes.Add(id);
                }
            }
            Assert.IsEmpty(clashes, "unexpected KeyCode collisions:\n" + string.Join("\n", clashes));
        }

        [Test] public void W3_keys_remapped_off_every_store_binding_and_camera_stays_C_and_V_stays_athlete()
        {
            // Remap 27 Nov 2026 (store rebase; Karthik: store Trick.cs bindings win). Only under w3_trick_keys.
            Assert.AreEqual("H", W3TrickKeys.BindKey(W3KeyRole.Toe));
            Assert.AreEqual("J", W3TrickKeys.BindKey(W3KeyRole.SkiLine));
            Assert.AreEqual("G", W3TrickKeys.BindKey(W3KeyRole.BackFlip));
            Assert.AreEqual("K", W3TrickKeys.BindKey(W3KeyRole.FrontFlip));
            Assert.AreEqual("U", W3TrickKeys.BindKey(W3KeyRole.SpinCCW));
            Assert.AreEqual("I", W3TrickKeys.BindKey(W3KeyRole.SpinCW));
            Assert.AreEqual("O", W3TrickKeys.BindKey(W3KeyRole.Reverse));
            CollectionAssert.DoesNotContain(W3TrickKeys.NewKeys, "B");
            CollectionAssert.IsEmpty(W3TrickKeys.KnownFoldInClashes);
            var store = new HashSet<string>(W3TrickKeys.StoreKeys);
            foreach (var b in W3TrickKeys.Bindings)
                if (b.key.Length > 0) Assert.IsFalse(store.Contains(b.key), "W3 binding " + b.key + " (" + b.role + ") is a store key");
            // camera: the store Trick Deck does not read C, so the camera never moves to V; V stays CycleAthlete in every mode
            Assert.IsFalse(W3KeysCam.OnV(true, true));
            Assert.IsFalse(W3KeysCam.OnV(false, true));
            Assert.IsTrue(W3KeysCam.Cycles(true, true, true, false, false), "Trick + keys: C still cycles the camera");
            Assert.IsTrue(W3KeysCam.CyclesAthlete(true, true, true, false), "Trick + keys: V stays CycleAthlete (store wins)");
            Assert.IsTrue(W3KeysCam.CyclesAthlete(false, true, true, false));
            Assert.IsFalse(W3KeysCam.CyclesAthlete(true, false, true, true), "menus: live !MenuOpen guard");
        }

        static string ScriptsDirOrInconclusive()
        {
            string dir = Path.Combine(Application.dataPath, "SkiView", "Scripts");
            if (!Directory.Exists(dir)) Assert.Inconclusive("scripts folder not found: " + dir);
            return dir;
        }

        static string Method(string src, string sig)
        {
            int i = src.IndexOf(sig, StringComparison.Ordinal);
            if (i < 0) return null;
            int b = src.IndexOf('{', i), depth = 0;
            for (int j = b; j < src.Length; j++)
            {
                if (src[j] == '{') depth++;
                else if (src[j] == '}' && --depth == 0) return src.Substring(b, j - b + 1);
            }
            return null;
        }

        [Test] public void Store_trick_deck_and_jump_keys_are_in_the_inventory_and_never_W3_keys()
        {
            string dir = ScriptsDirOrInconclusive();
            var inv = Inventory();
            string deck = Method(File.ReadAllText(Path.Combine(dir, "SkiViewGame.Trick.cs")), "void LatchTrickKeys()");
            Assert.IsNotNull(deck, "store LatchTrickKeys not found in SkiViewGame.Trick.cs");
            var deckKeys = new HashSet<string>();
            foreach (Match m in Regex.Matches(deck, @"KeyCode\.(\w+)")) deckKeys.Add(m.Groups[1].Value);
            CollectionAssert.IsNotEmpty(deckKeys);
            CollectionAssert.AreEquivalent(W3TrickKeys.StoreTrickDeckKeys, deckKeys, "W3TrickKeys.StoreTrickDeckKeys drifted from the store LatchTrickKeys");
            foreach (string k in deckKeys)
            {
                bool both = false;
                foreach (var b in inv) if (b.key == k && b.Active(M.Trick, false, false, false) && b.Active(M.Trick, true, false, false)) both = true;
                Assert.IsTrue(both, "store deck key " + k + " must be active in Trick with keys OFF and ON (store wins)");
                foreach (var b in W3TrickKeys.Bindings) { Assert.AreNotEqual(k, b.key, "W3 role " + b.role + " on store deck key " + k); }
            }
            string jump = File.ReadAllText(Path.Combine(dir, "SkiViewGame.Jump.cs"));
            foreach (Match m in Regex.Matches(jump, @"KeyCode\.(\w+)"))
            {
                string k = m.Groups[1].Value; bool found = false;
                foreach (var b in inv) if (b.key == k && b.Active(M.Jump, false, false, false)) found = true;
                Assert.IsTrue(found, "store jump key " + k + " missing from the Jump inventory");
                foreach (var b in W3TrickKeys.Bindings) Assert.AreNotEqual(k, b.key);
            }
            foreach (string k in deckKeys) CollectionAssert.Contains(W3TrickKeys.StoreKeys, k);
        }

        [Test] public void Inventory_covers_every_script_KeyCode_and_the_Bindings_table()
        {
            string dir = Path.Combine(Application.dataPath, "SkiView", "Scripts");
            if (!Directory.Exists(dir)) Assert.Inconclusive("scripts folder not found: " + dir);
            var covered = new HashSet<string>();
            foreach (var b in Inventory()) covered.Add(b.key);
            foreach (var b in W3TrickKeys.Bindings)
            {
                if (b.key.Length > 0) Assert.IsTrue(covered.Contains(b.key), "Bindings key " + b.key + " missing from the collision inventory");
            }
            var found = new HashSet<string>();
            foreach (string f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                if (f.Contains(Path.DirectorySeparatorChar + "Wave3" + Path.DirectorySeparatorChar)
                    && !f.EndsWith("W3KeysV2.cs") && !f.EndsWith("W3TrickKeys.cs")) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(f), @"KeyCode\.(\w+)"))
                {
                    string k = m.Groups[1].Value;
                    if (k == "None" || k.StartsWith("Joystick")) continue;
                    found.Add(k);
                }
            }
            var missing = new List<string>();
            foreach (string k in found) if (!covered.Contains(k)) missing.Add(k);
            Assert.IsEmpty(missing, "script KeyCode not in the collision inventory: " + string.Join(",", missing));
        }
    }
}
