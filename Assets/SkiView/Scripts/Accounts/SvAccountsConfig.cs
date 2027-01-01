using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>Hold item 11: accounts + top-10 leaderboards. Public values only; no secrets live in the client.</summary>
    public static class SvAccountsConfig
    {
        /// <summary>Dev backend (Cloudflare Worker skiview-accounts-dev). Swap for the production URL before any public build.</summary>
#if SKIVIEW_LB_LEGAL   // SKIVIEW_LB_LEGAL hook: base URL comes from Resources/SvAccountsHost.txt; no dev host in the code
        public static string ApiBase => SvLbHost.ApiBase;
#else
        public const string ApiBase = "https://skiview-accounts-dev.scott-d74.workers.dev";
#endif
        /// <summary>Custom URL scheme the backend redirects to after a browser sign-in (iOS ASWebAuthenticationSession, Android deep link).</summary>
        public const string AppScheme = "com.swlm.cutline";
        /// <summary>sol-211: web account-deletion page (Google Play), served by the accounts Worker since Nov 13, 2026. Derived from
        /// ApiBase so it moves to the production host with it.</summary>
#if SKIVIEW_LB_LEGAL   // SKIVIEW_LB_LEGAL v2: ApiBase is read from config when the flag is on, so this cannot be a const
        public static string AccountDeleteUrl => ApiBase + "/account/delete";
#else
        public const string AccountDeleteUrl = ApiBase + "/account/delete";
#endif
        /// <summary>sol-211 compliance: leaderboard report endpoint (privacy-209 report.js contract). Used only when ReportServerLive is true.</summary>
        public const string ReportPath = "/report";
        public static string ReportUrl => ApiBase + ReportPath;
        /// <summary>false until Scott approves a /report deploy to the accounts worker. When false, SEND REPORT opens a mailto to PrivacyContactEmail and does not POST. Flip to true only after that deploy — do not invent a Worker deploy from this package.</summary>
        public const bool ReportServerLive = false;
        /// <summary>Privacy policy (Spencer compliance / in-game link). Verified separately.</summary>
        public const string PrivacyPolicyUrl = "https://swlmholdingsinc.com/ski-view/privacy";
        /// <summary>Published contact for reports (Apple 1.2).</summary>
        public const string PrivacyContactEmail = "Scott@SWLMHoldingsInc.com";
        /// <summary>Master switch for the sign-in screen, leaderboards and score submission.</summary>
        public const bool Enabled = true;
#if SKIVIEW_PRIZE
        /// <summary>r6b22: the $2,500 / free-ski prize stays off until counsel clears it. Claims are never auto-approved.
        /// Dec 10 ruling: compiled out of every build that does not define SKIVIEW_PRIZE (the Play build never does).</summary>
        public const bool PrizeEnabled = false;
#endif
        public const int RequestTimeoutS = 15;

        public static string Platform
        {
            get
            {
#if UNITY_EDITOR
                return "editor";
#elif UNITY_IOS
                return "ios";
#elif UNITY_ANDROID
                return "android";
#elif UNITY_WEBGL
                return "web";
#elif UNITY_STANDALONE
                return "pc";
#else
                return "editor";
#endif
            }
        }

        /// <summary>Sign-in works on iOS, Android, the web build served from an allow-listed page, and the PC (Windows/Mac/Linux) standalone build.
        /// Failure found in code (no PC player log needed): this flag was false on UNITY_STANDALONE, so SignInGoogle/Apple returned immediately
        /// with "SIGN-IN WORKS IN THE IOS, ANDROID AND WEB BUILDS" and never opened the browser. Platform also reported "editor" on PC,
        /// which the accounts worker rejects (PLATFORMS = ios/android/web). PC now sends platform=pc and listens for the com.swlm.cutline
        /// handoff (plus a 127.0.0.1 loopback if the worker starts accepting ret= for pc). The worker must add "pc" to PLATFORMS; see NOTES.md.</summary>
        public static bool SignInSupported
        {
            get
            {
#if UNITY_EDITOR
                return false;
#elif UNITY_IOS || UNITY_ANDROID || UNITY_WEBGL || UNITY_STANDALONE
                return true;
#else
                return false;
#endif
            }
        }

        public static string Build
        {
            get
            {
                string v = Application.version ?? "0";
                if (v.Length > 24) v = v.Substring(0, 24);
                var sb = new System.Text.StringBuilder();
                foreach (char c in v) if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' || c == ' ') sb.Append(c);
                return sb.Length > 0 ? sb.ToString() : "0";
            }
        }
    }
}
