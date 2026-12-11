using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using UnityEditor;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Fold-in W3 (Diego): turns Raymond's real-Unity test results into the shipped w3_* defaults.
    ///   -executeMethod SkiView.FoldInW3TestGate.FromResults -w3EditXml &lt;EditMode.xml&gt; -w3PlayXml &lt;PlayMode.xml&gt;
    ///                            [-w3BlakeSignoff &lt;file&gt;]
    /// Core PASS (exit 0, w3_all_default=1) = EditMode core cases all pass (the original 92, plus W3JumpBandTests x5 when present;
    ///   W3TrickKeysTests, W3KeysV2Tests, and W3KeyCollisionTests are isolated and never fail this gate) AND PlayMode total 9, failed 0.
    /// An uncleared Inconclusive turns OFF only its mapped sub-switch (see ProbeSwitch), never all of w3_all. Inconclusive is
    /// never treated as a PASS for that sub-switch. Blake's sign-off clears a probe (`clear=&lt;name&gt;`) or a whole switch
    /// (`clear=w3_trick_rules`).
    /// w3_trick_keys (not in w3_all) turns ON only if all keys tests (W3TrickKeysTests + W3KeysV2Tests + W3KeyCollisionTests, 39) pass AND the sign-off file has `clear=w3_trick_keys`.
    /// Keys failures or a missing sign-off leave it OFF and never block the update.
    /// FAIL (exit 4) = a failed core case or a wrong PlayMode/EditMode core total. Missing/unreadable XML = exit 5.
    /// Writes Assets/SkiView/Resources/FoldIn/w3_tests_gate.txt (result, w3_all_default, off=, w3_trick_keys, unverified, stamp).
    /// Verify() (from FoldInEditorHooks.Batch) forces w3_all_default=0 if any stamped W3 source changed, and logs [W3SWITCHES].
    /// </summary>
    public static class FoldInW3TestGate
    {
        public const string GATE = "Assets/SkiView/Resources/FoldIn/w3_tests_gate.txt";
        public const int EDIT_CORE_MIN = 92, EDIT_JUMPBAND = 5, EDIT_KEYS = 39, PLAY_PROBES = 9;
        static readonly string[] STAMPED = {
            "Assets/SkiView/Scripts/Wave3", "Assets/SkiView/Tests/EditMode", "Assets/SkiView/Tests/PlayMode",
            "Assets/SkiView/Scripts/SkiViewGame.Wave3.cs", "Assets/SkiView/Scripts/SkiViewGame.Wave3Jump.cs", "Assets/SkiView/Scripts/SkiViewGame.Wave3Trick.cs",
            "Assets/SkiView/Scripts/SkiViewGame.Wave3Keys.cs", "Assets/SkiView/Scripts/SkiViewGame.Wave3KeysV2.cs", "Assets/SkiView/Scripts/SkiViewGame.Wave3AirSpin.cs", "Assets/SkiView/Scripts/SkiViewGame.Wave3DeckBridge.cs", "Assets/SkiView/Scripts/SkiViewGame.Wave3FoldIn.cs", "Assets/SkiView/Scripts/SkiFoldInSwitches.cs",
            "Assets/SkiView/Scripts/SkierRig.Wave3.cs", "Assets/SkiView/Scripts/SkiViewGame.Jump.cs", "Assets/SkiView/Scripts/SkiViewGame.Trick.cs",
            "Assets/SkiView/Scripts/SkiViewGame.cs", "Assets/SkiView/Scripts/SkierRig.cs", "Assets/SkiView/Scripts/SkiAudio.cs" };

        /// <summary>Karthik: an uncleared inconclusive probe turns OFF only this sub-switch, not w3_all. Unmapped names are logged and do not trip w3_all.</summary>
        public static readonly string[][] ProbeSwitchMap = {
            new[] { "PMJMP01", "PM-JMP-01", "w3_jump_pose" },
            new[] { "PMJMP02", "PM-JMP-02", "w3_jump_release" },
            new[] { "PMTRK01", "PM-TRK-01", "w3_trick_poses" },
            new[] { "PMTRK02", "PM-TRK-02", "w3_trick_poses" },
            new[] { "PMTRK03", "PM-TRK-03", "w3_trick_rules" },
            new[] { "TRKEVT", "TRK-EVT", "w3_trick_rules" },
        };

        public static string ProbeSwitch(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string u = name.ToUpperInvariant().Replace("-", "").Replace("_", "").Replace(" ", "");
            foreach (var row in ProbeSwitchMap)
            {
                string a = row[0].ToUpperInvariant().Replace("-", "");
                string b = row[1].ToUpperInvariant().Replace("-", "");
                if (u.Contains(a) || u.Contains(b)) return row[2];
            }
            return null;
        }

        struct Case { public string name, fullname, classname, result; }
        struct Run
        {
            public bool ok;
            public int total, passed, failed, inconclusive, skipped;
            public string err;
            public List<string> inconclusiveNames;
            public List<Case> cases;
        }

        static Run Read(string path)
        {
            var r = new Run { inconclusiveNames = new List<string>(), cases = new List<Case>() };
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { r.err = "missing " + path; return r; }
            try
            {
                var d = new XmlDocument(); d.Load(path);
                var n = d.SelectSingleNode("/test-run") as XmlElement;
                if (n == null) { r.err = "no <test-run> in " + path; return r; }
                int I(string a) => int.TryParse(n.GetAttribute(a), out int v) ? v : -1;
                r.total = I("total"); r.passed = I("passed"); r.failed = I("failed"); r.inconclusive = I("inconclusive"); r.skipped = I("skipped"); r.ok = true;
                foreach (XmlElement c in d.SelectNodes("//test-case"))
                {
                    var k = new Case {
                        name = c.GetAttribute("name"), fullname = c.GetAttribute("fullname"),
                        classname = c.GetAttribute("classname"), result = c.GetAttribute("result") ?? ""
                    };
                    r.cases.Add(k);
                    if (k.result.Equals("Inconclusive", System.StringComparison.OrdinalIgnoreCase))
                    {
                        string id = !string.IsNullOrEmpty(k.name) ? k.name : k.fullname;
                        if (!string.IsNullOrEmpty(id)) r.inconclusiveNames.Add(id);
                    }
                }
            }
            catch (System.Exception e) { r.err = e.GetType().Name + " " + e.Message; r.ok = false; }
            return r;
        }

        static bool IsKeys(Case c)
        {
            string s = (c.classname ?? "") + " " + (c.fullname ?? "");
            return s.IndexOf("W3TrickKeysTests", System.StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("W3KeysV2Tests", System.StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("W3KeyCollisionTests", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string Arg(string k)
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == k) return a[i + 1];
            return null;
        }

        static HashSet<string> ReadSignoff(string path, out string note)
        {
            var set = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            note = "missing";
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return set;
            note = "present " + path;
            foreach (var raw in File.ReadAllLines(path))
            {
                string l = raw.Trim();
                if (l.StartsWith("#") || l.Length == 0) continue;
                if (l.StartsWith("clears=")) foreach (var n in l.Substring(7).Split(',')) { var t = n.Trim(); if (t.Length > 0) set.Add(t); }
                else if (l.StartsWith("clear=")) { var t = l.Substring(6).Trim(); if (t.Length > 0) set.Add(t); }
            }
            return set;
        }

        static bool NamedClear(HashSet<string> signed, string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (signed.Contains(name)) return true;
            int slash = name.LastIndexOf('.');
            return slash >= 0 && signed.Contains(name.Substring(slash + 1));
        }

        public static string Stamp()
        {
            var sb = new StringBuilder();
            foreach (var p in STAMPED)
            {
                var files = Directory.Exists(p) ? Directory.GetFiles(p, "*.cs", SearchOption.AllDirectories) : File.Exists(p) ? new[] { p } : new string[0];
                System.Array.Sort(files, System.StringComparer.Ordinal);
                foreach (var f in files) sb.Append(f.Replace('\\', '/')).Append(':').Append(Md5(File.ReadAllBytes(f))).Append('\n');
            }
            return Md5(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        static string Md5(byte[] b) { using (var m = MD5.Create()) { var h = m.ComputeHash(b); var s = new StringBuilder(); foreach (var x in h) s.Append(x.ToString("x2")); return s.ToString(); } }

        static void Write(int allDefault, string result, string summary, string off, string unverified, int keysOn, string extras)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(GATE));
            File.WriteAllText(GATE, "w3_all_default=" + allDefault + "\nresult=" + result + "\nsummary=" + summary
                + "\noff=" + (off ?? "") + "\nunverified=" + (unverified ?? "")
                + "\nw3_trick_keys=" + keysOn + "\n" + (extras ?? "")
                + "stamp=" + Stamp() + "\nwritten=" + System.DateTime.UtcNow.ToString("o") + "\n");
            AssetDatabase.ImportAsset(GATE, ImportAssetOptions.ForceSynchronousImport);
        }

        public static void FromResults()
        {
            string ep = Arg("-w3EditXml"), pp = Arg("-w3PlayXml"), sp = Arg("-w3BlakeSignoff");
            Run e = Read(ep), p = Read(pp);
            int code, allDefault = 0, keysOn = 0;
            string result, summary, off = "", unverified = "", extras = "";
            if (!e.ok || !p.ok) { code = 5; result = "FAIL"; summary = "results unreadable: " + (e.err ?? "") + " " + (p.err ?? ""); }
            else
            {
                int coreN = 0, corePass = 0, coreFail = 0, coreInc = 0, keysN = 0, keysPass = 0, keysFail = 0, bandN = 0, bandFail = 0;
                foreach (var c in e.cases)
                {
                    bool keys = IsKeys(c);
                    bool band = ((c.classname ?? "") + " " + (c.fullname ?? "")).IndexOf("W3JumpBandTests", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    string res = c.result ?? "";
                    if (keys) { keysN++; if (res.Equals("Passed", System.StringComparison.OrdinalIgnoreCase)) keysPass++; else if (res.Equals("Failed", System.StringComparison.OrdinalIgnoreCase)) keysFail++; }
                    else
                    {
                        coreN++;
                        if (res.Equals("Passed", System.StringComparison.OrdinalIgnoreCase)) corePass++;
                        else if (res.Equals("Failed", System.StringComparison.OrdinalIgnoreCase)) coreFail++;
                        else if (res.Equals("Inconclusive", System.StringComparison.OrdinalIgnoreCase)) coreInc++;
                        if (band) { bandN++; if (res.Equals("Failed", System.StringComparison.OrdinalIgnoreCase)) bandFail++; }
                    }
                }
                // Fallback when the XML has totals but no test-case nodes (should not happen on Unity)
                if (e.cases.Count == 0) { coreN = e.total; corePass = e.passed; coreFail = e.failed; coreInc = e.inconclusive; }
                bool eOk = coreFail == 0 && coreInc == 0 && coreN >= EDIT_CORE_MIN && corePass == coreN && bandFail == 0;
                bool pOk = p.total == PLAY_PROBES && p.failed == 0;
                string snote; var signed = ReadSignoff(sp, out snote);
                bool keysAllPass = keysFail == 0 && (keysN == 0 || keysPass == keysN);
                bool keysSigned = NamedClear(signed, "w3_trick_keys");
                keysOn = (keysAllPass && keysN >= EDIT_KEYS && keysSigned) ? 1 : 0;
                extras = "core_edit=" + corePass + "/" + coreN + " failed " + coreFail
                       + "\nkeys_edit=" + keysPass + "/" + keysN + " failed " + keysFail
                       + "\nkeys_pass=" + (keysAllPass && keysN >= EDIT_KEYS ? 1 : 0)
                       + "\nkeys_signoff=" + (keysSigned ? 1 : 0)
                       + "\nplay=" + p.passed + "/" + p.total + " failed " + p.failed + " inconclusive " + p.inconclusive + "\n";

                var offSet = new SortedSet<string>();
                var uv = new List<string>();
                foreach (var n in p.inconclusiveNames)
                {
                    if (NamedClear(signed, n)) continue;
                    string sw = ProbeSwitch(n);
                    if (sw != null && NamedClear(signed, sw)) continue;
                    if (sw == null) { uv.Add(n + "->(unmapped, not forcing w3_all off)"); continue; }
                    offSet.Add(sw);
                    uv.Add(n + "->" + sw);
                }
                foreach (var n in e.inconclusiveNames)
                {
                    if (IsKeys(new Case { fullname = n, classname = n })) continue; // keys never block
                    if (NamedClear(signed, n)) continue;
                    string sw = ProbeSwitch(n);
                    if (sw != null && NamedClear(signed, sw)) continue;
                    if (sw == null) { uv.Add(n + "->(unmapped, not forcing w3_all off)"); continue; }
                    offSet.Add(sw);
                    uv.Add(n + "->" + sw);
                }
                off = string.Join(",", offSet);
                unverified = string.Join(",", uv);

                if (!eOk || !pOk)
                {
                    code = 4; result = "FAIL"; allDefault = 0;
                    summary = "editmode core " + corePass + "/" + coreN + " failed " + coreFail + " inconclusive " + coreInc + (eOk ? " OK" : " FAIL")
                            + "; keys " + keysPass + "/" + keysN + " failed " + keysFail + " (isolated, never blocks)"
                            + "; playmode total " + p.total + " passed " + p.passed + " failed " + p.failed + " inconclusive " + p.inconclusive + " FAIL";
                }
                else
                {
                    code = 0; result = "PASS"; allDefault = 1;
                    summary = "editmode core " + corePass + "/" + coreN + " OK; keys " + keysPass + "/" + keysN
                            + (keysOn == 1 ? " signed ON" : " stay OFF (need pass + clear=w3_trick_keys)")
                            + "; playmode total " + p.total + " passed " + p.passed + " failed 0 inconclusive " + p.inconclusive
                            + (offSet.Count > 0 ? "; sub-switches OFF: " + off + " (uncleared inconclusive; not w3_all)" : " OK")
                            + "; signoff " + snote;
                }
            }
            Write(allDefault, result, summary, off, unverified, keysOn, extras);
            Debug.Log("[SkiView] foldin w3 test gate " + result + " w3_all_default=" + allDefault + " off=" + off + " w3_trick_keys=" + keysOn + " (" + summary + ") -> " + GATE);
            Debug.Log(SkiViewGame.W3SwitchesLine());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Before a player build: a gate whose stamp no longer matches the W3 sources is forced to w3_all_default=0.</summary>
        public static bool Verify()
        {
            if (!File.Exists(GATE)) { Debug.Log("[SkiView] foldin w3 test gate absent -> w3_all ships OFF"); Debug.Log(SkiViewGame.W3SwitchesLine()); return false; }
            string t = File.ReadAllText(GATE), stamp = "", sum = "", result = ""; bool pass = false;
            foreach (var raw in t.Split('\n'))
            {
                var l = raw.Trim();
                if (l.StartsWith("stamp=")) stamp = l.Substring(6);
                else if (l.StartsWith("summary=")) sum = l.Substring(8);
                else if (l.StartsWith("result=")) result = l.Substring(7);
                else if (l.StartsWith("w3_all_default=")) pass = l == "w3_all_default=1";
            }
            string now = Stamp();
            if (stamp != now) { Write(0, "FAIL", "STALE (W3 sources changed since the test run; was: " + sum + ")", "", "", 0, ""); Debug.LogWarning("[SkiView] foldin w3 test gate STALE -> w3_all_default=0 (rerun the tests)"); Debug.Log(SkiViewGame.W3SwitchesLine()); return false; }
            Debug.Log("[SkiView] foldin w3 test gate " + result + " stamp ok w3_all_default=" + (pass ? 1 : 0) + " (" + sum + ")");
            Debug.Log(SkiViewGame.W3SwitchesLine());
            return pass;
        }
    }
}
