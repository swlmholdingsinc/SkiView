#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SkiView.Accounts.EditorTools
{
    /// <summary>
    /// Fails a build made WITH the SKIVIEW_LB_LEGAL define unless every ruling-related setting is in place (Spencer section 3.7):
    ///  - the accounts host is a named https host (not the shipped placeholder; a development Worker host only in a Development build)
    ///  - no development Worker address in any Resources text
    ///  - the name wordlist is present
    ///  - Unity analytics / services / diagnostics / crash reporting are OFF (ProjectSettings.asset, UnityConnectSettings.asset, Packages)
    ///  - iOS: Assets/Plugins/iOS/PrivacyInfo.xcprivacy exists, tracking false, the declared data types present
    /// Without the define it does nothing (today's builds are unaffected). Check() is pure file reading so tools/tests can run it on any tree.
    /// </summary>
    public sealed class SvLbLegalBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder { get { return 0; } }

        public void OnPreprocessBuild(BuildReport report)
        {
#if SKIVIEW_LB_LEGAL
            bool dev = (report.summary.options & BuildOptions.Development) != 0;
            var errs = Check(Path.GetDirectoryName(Application.dataPath), dev, report.summary.platform == BuildTarget.iOS);
            if (errs.Count > 0) throw new BuildFailedException("SKIVIEW_LB_LEGAL build blocked (docs: leaderboard-legal/SPENCER-CHECKLIST.md):\n - " + string.Join("\n - ", errs));
            Debug.Log("[SkiView] SKIVIEW_LB_LEGAL build guard: all checks passed");
#endif
        }

        static string Read(string root, string rel) { string p = Path.Combine(root, rel); return File.Exists(p) ? File.ReadAllText(p) : null; }

        public static List<string> Check(string root, bool development, bool ios)
        {
            var e = new List<string>();
            // ---- host
            string host = Read(root, "Assets/SkiView/Resources/SvAccountsHost.txt");
            string url = host == null ? null : SvLbHost.Parse(host);
            if (url == null) e.Add("Resources/SvAccountsHost.txt is missing or empty");
            else
            {
                if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) e.Add("accounts host is not https: " + url);
                else if (SvLbHost.HostName(url).EndsWith(".invalid", StringComparison.Ordinal)) e.Add("accounts host is still the PLACEHOLDER (" + url + "): name the production hostname in Resources/SvAccountsHost.txt");
                else if (SvLbHost.IsDevHost(url) && !development) e.Add("accounts host is a development Worker (" + url + ") in a release build");
            }
            if (!development)
            {
                string assets = Path.Combine(root, "Assets");
                if (Directory.Exists(assets))
                    foreach (var f in Directory.GetFiles(assets, "*.txt", SearchOption.AllDirectories))
                    {
                        if (f.IndexOf("Resources", StringComparison.Ordinal) < 0) continue;
                        string t = File.ReadAllText(f);
                        if (t.IndexOf("skiview-accounts-dev", StringComparison.OrdinalIgnoreCase) >= 0) e.Add("development host name found in " + f.Substring(root.Length + 1));
                    }
            }
            // ---- wordlist
            string wl = Read(root, "Assets/SkiView/Resources/SvNameFilter/wordlist.txt");
            int terms = 0; if (wl != null) foreach (var l in wl.Split('\n')) { string s = l.Trim(); if (s.Length > 0 && s[0] != '#' && s[0] != '[') terms++; }
            if (terms < 50) e.Add("name wordlist missing or too small (" + terms + " terms)");
            // ---- analytics
            string ps = Read(root, "ProjectSettings/ProjectSettings.asset");
            if (ps == null) e.Add("ProjectSettings/ProjectSettings.asset not found");
            else { var m = Regex.Match(ps, @"^\s*submitAnalytics:\s*(\d)\s*$", RegexOptions.Multiline); if (!m.Success) e.Add("submitAnalytics not found in ProjectSettings.asset"); else if (m.Groups[1].Value != "0") e.Add("ProjectSettings.asset: submitAnalytics must be 0 (is " + m.Groups[1].Value + ")"); }
            string uc = Read(root, "ProjectSettings/UnityConnectSettings.asset");
            if (uc != null) foreach (Match m in Regex.Matches(uc, @"^\s*(m_Enabled|m_EnableCloudDiagnosticsReporting|m_EngineDiagnosticsEnabled):\s*1\s*$", RegexOptions.Multiline)) e.Add("UnityConnectSettings.asset: " + m.Groups[1].Value + " is 1");
            foreach (var rel in new[] { "Packages/manifest.json", "Packages/packages-lock.json" })
            {
                string pk = Read(root, rel); if (pk == null) continue;
                foreach (Match m in Regex.Matches(pk, "\"(com\\.unity\\.(services\\.[a-z.]+|analytics[a-z.]*|purchasing|ads|cloud\\.[a-z.]+|performance\\.reporting|diagnostics[a-z.]*|crash[a-z.]*|ugs[a-z.]*))\""))
                    e.Add(rel + ": package " + m.Groups[1].Value + " (analytics / services / diagnostics) must not be present");
            }
            // ---- iOS privacy manifest
            if (ios)
            {
                string pm = Read(root, "Assets/Plugins/iOS/PrivacyInfo.xcprivacy");
                if (pm == null) e.Add("Assets/Plugins/iOS/PrivacyInfo.xcprivacy is missing");
                else
                {
                    if (!Regex.IsMatch(pm, @"<key>NSPrivacyTracking</key>\s*<false/>")) e.Add("PrivacyInfo.xcprivacy: NSPrivacyTracking must be false");
                    foreach (var t in new[] { "UserID", "OtherUserContent", "GameplayContent", "DeviceID", "OtherDataTypes" })
                        if (pm.IndexOf("NSPrivacyCollectedDataType" + t, StringComparison.Ordinal) < 0) e.Add("PrivacyInfo.xcprivacy: data type " + t + " not declared");
                }
            }
            return e;
        }

        // batch use: Unity -batchmode -executeMethod SkiView.Accounts.EditorTools.SvLbLegalBuildGuard.RunCheck
        public static void RunCheck()
        {
            var errs = Check(Path.GetDirectoryName(Application.dataPath), false, true);
            foreach (var x in errs) Debug.LogError("[SkiView] LB legal check: " + x);
            Debug.Log("[SkiView] LB legal check: " + (errs.Count == 0 ? "PASS" : "FAIL (" + errs.Count + ")"));
            EditorApplication.Exit(errs.Count == 0 ? 0 : 1);
        }
    }
}
#endif
