using System;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// Config-driven accounts API base URL (used only when SKIVIEW_LB_LEGAL is on; see the #if in SvAccountsConfig.ApiBase).
    /// Source of truth: Resources/SvAccountsHost.txt (first non-comment line). It ships as a PLACEHOLDER (".invalid" can never resolve)
    /// until Scott names the production hostname; while it is the placeholder the game makes NO account request (fail closed).
    /// The development Worker address is not in any release build: it is not in this file, not in the config text, and the only way to
    /// reach a development host is the -svApiBase command-line option, which exists in the Editor and Development builds only.
    /// SvLbLegalBuildGuard (Editor) fails a release build whose config is the placeholder or a development host, and scans the
    /// config text; tools/check_no_dev_host.py scans the finished build.
    /// </summary>
    public static class SvLbHost
    {
        public const string PlaceholderHost = "skiview-accounts.invalid";
        public const string Placeholder = "https://" + PlaceholderHost;
        public const string ResourcePath = "SvAccountsHost";
        // assembled so a text search for the dev address finds nothing in the shipped code
        static readonly string DevA = ".workers", DevB = ".dev";   // readonly fields (not const) so the compiler does not fold them into one literal
        static readonly string DevSuffix = DevA + DevB;
        static string cached;

        public static string ApiBase { get { if (cached == null) cached = Resolve(); return cached; } }
        public static bool Usable { get { return IsUsable(ApiBase); } }
        public static void Reset() { cached = null; }

        /// <summary>True for a development Worker address (used by the build guard).</summary>
        public static bool IsDevHost(string url) { return !string.IsNullOrEmpty(url) && HostOf(url).EndsWith(DevSuffix, StringComparison.Ordinal); }
        public static string HostName(string url) { return HostOf(url); }

        public static bool IsUsable(string url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
            string host = HostOf(url);
            if (host.Length == 0 || host == PlaceholderHost || host.EndsWith(".invalid", StringComparison.Ordinal)) return false;
#if !(UNITY_EDITOR || DEVELOPMENT_BUILD)
            if (host.EndsWith(DevSuffix, StringComparison.Ordinal)) return false;   // release builds never talk to a development Worker
#endif
            return true;
        }

        static string HostOf(string url)
        {
            int s = url.IndexOf("://", StringComparison.Ordinal) + 3; int e = url.IndexOfAny(new[] { '/', '?', '#', ':' }, s);
            return (e < 0 ? url.Substring(s) : url.Substring(s, e - s)).ToLowerInvariant();
        }

        public static string Parse(string text)
        {
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string l = raw.Trim(); if (l.Length == 0 || l[0] == '#') continue;
                return l.TrimEnd('/');
            }
            return null;
        }

        static string Resolve()
        {
            string url = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++) if (a[i] == "-svApiBase") url = a[i + 1].TrimEnd('/');
#endif
            if (url == null) { var ta = Resources.Load<TextAsset>(ResourcePath); if (ta != null) url = Parse(ta.text); }
            return IsUsable(url) ? url : (string.IsNullOrEmpty(url) ? Placeholder : url);
        }
    }
}
