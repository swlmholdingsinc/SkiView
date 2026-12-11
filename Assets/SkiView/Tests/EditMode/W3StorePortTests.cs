using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace SkiView.Wave3.Tests
{
    /// <summary>Store port 10c-store (Q-RAY-T1): the W3 trick layer on the store Trick Deck. Source-level guards that (1) every hook in the store
    /// SkiViewGame.Trick.cs is switch-guarded and, with the hooks removed, the file is byte-identical to the fold-in base b09e21b1 (switch OFF = store
    /// OFF path), (2) the deck engine keeps main's order and the v3.4 hooks verbatim, (3) the bridge flip passes the switches through without
    /// turning any on. The behaviour (S-4 / S-5 / Blake criteria / over-block) is graded by W3AirTapTests / W3AirSpinTests on the same pipeline.</summary>
    public class W3StorePortTests
    {
        static string Dir() { string d = Path.Combine(Application.dataPath, "SkiView", "Scripts"); if (!Directory.Exists(d)) Assert.Inconclusive("scripts folder not found"); return d; }
        static string Read(string f) => File.ReadAllText(Path.Combine(Dir(), f));

        // the whole-line hooks the port adds to the store Trick.cs (trimmed text, each exactly once)
        static readonly string[] AddedLines =
        {
            "if (W3.TrickCrestAir) W3DeckAirStep(dt); else   // Wave 3 (w3_trick_crest_air): crest window + W3 parabola replace the store ballistic (trickAirY = w3AirY)",
            "if (W3DeckEngine) ReadTrickInput(dt);   // Wave 3 store port (w3_trick_crest_air / w3_trick_keys): w3AirDt + latched keys, after the air step (main order)",
            "if (W3DeckEngine) W3DeckAction(act); else   // Wave 3 store port: deck action -> W3 spin engine (BeginSpin's first statement is the v3.4 gate)",
            "if (W3DeckEngine) W3DeckAdvance(dt);   // Wave 3 store port: AdvanceTrickSpin (hang-synced air rate / 420 surface, credit on the water), slide hold",
            "if (W3.TrickRules) W3PendingStep(dt);   // Wave 3 IWWF 9.16-9.17 confirm window",
            "if (W3.TrickRules && !W3DeckEngine) { W3DeckStoreCredit(c, rev); return; }   // Wave 3 (w3_trick_rules) on the store deck engine: IWWF 9.15-9.22",
        };
        const string HornNew = "if (trickClock <= 0f && !(W3.TrickRules && W3TrickHoldAtHorn()))   // Wave 3 (w3_trick_rules): 9.15 airborne at horn, 9.17 hold";
        const string HornBase = "if (trickClock <= 0f)";
        const string LatchNew = "if (W3.TrickKeys) W3KeysLatch();   // Wave 3 (w3_trick_keys): latch the remapped chords/spin chain (keys free of every store binding) for TrickStep; store keys below unchanged";
        const string LatchBase = "if (W3.TrickKeys) W3KeysRead(Time.deltaTime);   // Wave 3 (w3_trick_keys): remapped chords/spin chain on keys free of every store binding; store keys below unchanged";
        const string BaseTrickSha256 = "89a21f44dcc0dc702ff55d58768e0a7bec4069eedb2ccd1c0f81a3357bb2e247";   // b09e21b1 Assets/SkiView/Scripts/SkiViewGame.Trick.cs

        static string Sha256(string s)
        {
            using (var h = System.Security.Cryptography.SHA256.Create())
                return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(s)).Select(b => b.ToString("x2")));
        }

        [Test] public void Store_Trick_cs_hooks_are_guarded_and_removing_them_gives_the_b09e21b1_bytes()
        {
            string trick = Read("SkiViewGame.Trick.cs");
            string[] lines = trick.Split('\n');
            var kept = new StringBuilder(); int[] seen = new int[AddedLines.Length]; int horn = 0, latch = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim(), l = lines[i];
                int k = System.Array.IndexOf(AddedLines, t);
                if (k >= 0) { seen[k]++; continue; }
                if (t == HornNew) { horn++; l = l.Replace(HornNew, HornBase); }
                if (t == LatchNew) { latch++; l = l.Replace(LatchNew, LatchBase); }
                kept.Append(l); if (i < lines.Length - 1) kept.Append('\n');
            }
            for (int k = 0; k < AddedLines.Length; k++) Assert.AreEqual(1, seen[k], AddedLines[k]);
            Assert.AreEqual(1, horn, "horn hook"); Assert.AreEqual(1, latch, "keys latch hook");
            foreach (string a in AddedLines.Concat(new[] { HornNew, LatchNew }))
                Assert.IsTrue(a.StartsWith("if (W3.") || a.StartsWith("if (W3DeckEngine)") || a.StartsWith("if (trickClock <= 0f && !(W3.TrickRules && "), "switch-guarded: " + a);
            Assert.AreEqual(BaseTrickSha256, Sha256(kept.ToString()), "with the guarded hooks removed, Trick.cs is byte-identical to the store base b09e21b1");
        }

        [Test] public void Deck_engine_switch_is_crest_air_or_keys_and_off_by_default()
        {
            string eng = Read("SkiViewGame.Wave3DeckEngine.cs");
            StringAssert.Contains("bool W3DeckEngine => W3.TrickCrestAir || W3.TrickKeys;", eng);
            string bridge = Read("SkiViewGame.Wave3DeckBridge.cs");
            StringAssert.Contains("public const bool W3TrickDeckPorted = true;", bridge);
            // the gate passes the flags through unchanged (never sets one ON), and the not-ported branch still forces all four OFF
            StringAssert.Contains("if (W3TrickDeckPorted || over) { w3DeckNote = \"trick_deck=\" + (W3TrickDeckPorted ? \"ported\" : \"bridge-override\"); return f; }", bridge);
            StringAssert.Contains("f.TrickCrestAir = false; f.TrickPoses = false; f.TrickRules = false; f.TrickKeys = false;", bridge);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(bridge + eng, @"f\.Trick\w+\s*=\s*true"), "no path turns a w3_trick_* switch ON");
        }

        [Test] public void Deck_engine_keeps_main_order_and_v34_hooks_verbatim()
        {
            string eng = Read("SkiViewGame.Wave3DeckEngine.cs");
            // BeginSpin: v3.4 gate is the first statement
            int bs = eng.IndexOf("void BeginSpin(float degrees, float dirSign, bool wake, bool asReverse = false)"); Assert.Greater(bs, 0);
            string body = eng.Substring(eng.IndexOf('{', bs) + 1).TrimStart();
            StringAssert.StartsWith("if (W3.TrickCrestAir && W3AirOrTouchdown && W3AirStartRejected(degrees)) return;", body);
            // ReadTrickInput: w3AirDt first
            int rt = eng.IndexOf("void ReadTrickInput(float dt)"); StringAssert.StartsWith("w3AirDt = dt;", eng.Substring(eng.IndexOf('{', rt) + 1).TrimStart());
            // CompleteSpin: airborne guard before the keyed completion, keyed completion before any credit
            int cs = eng.IndexOf("void CompleteSpin()"); Assert.Greater(cs, 0);
            int g = eng.IndexOf("if (W3.TrickCrestAir && w3Airborne) return;", cs), kc = eng.IndexOf("if (W3.TrickKeys && W3KeysComplete())", cs), cr = eng.IndexOf("W3DeckCredit(code, rev, wake, ok);", cs);
            Assert.Greater(g, cs); Assert.Less(g, kc); Assert.Less(kc, cr);
            // FailTrick keeps the pinned keys line and ends the pass as a fall
            string bridge = Read("SkiViewGame.Wave3DeckBridge.cs");
            int ft = bridge.IndexOf("void FailTrick(string reason)");
            Assert.Less(bridge.IndexOf("if (W3.TrickKeys && W3KeysFailLog(reason)) trickSpinCode = null;", ft), bridge.IndexOf("FinishTrickPass(fell: true);", ft));
            // the W3 air replaces the store ballistic only under crest_air, and writes trickAirY only (no double lift)
            string air = Read("SkiViewGame.Wave3Trick.cs");
            StringAssert.Contains("trickAirY = w3AirY; trickAirV = 0f;", air);
        }

        [Test] public void Keys_latch_in_Update_consume_in_TrickStep_and_bindings_only_via_W3TrickKeys()
        {
            string keys = Read("SkiViewGame.Wave3Keys.cs");
            int la = keys.IndexOf("void W3KeysLatch()"), rd = keys.IndexOf("void W3KeysRead(float dt)"); Assert.Greater(la, 0); Assert.Greater(rd, 0);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(keys, @"KeyCode\.(?!None\b)\w+"), "bindings only through W3TrickKeys.Bindings (no literal key in the keys partial)");
            Assert.Less(keys.IndexOf("W3KeyHeld(W3KeyRole.Toe)", la), rd, "mods are sampled in the Update latch");
            StringAssert.Contains("if (!w3RevDown) return false;", Read("SkiViewGame.Wave3KeysV2.cs"));
        }
    }
}
