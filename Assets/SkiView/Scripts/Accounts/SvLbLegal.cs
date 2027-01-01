using System.Collections.Generic;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// Leaderboard legal controls (Spencer, Dec 10 2026, upgrade-audit-rulings.md section 3.7). ONE switch, OFF by default:
    /// the compile define SKIVIEW_LB_LEGAL (Player Settings > Scripting Define Symbols). It is a compile-time define on purpose:
    /// Apple 2.5.19 (section 3.7 item 7) says the feature App Review sees must be the feature that ships, so it is never flipped remotely.
    /// With the define absent every new code path below returns before it does anything and every hook in SvAccounts is a no-op,
    /// so the network bytes, PlayerPrefs writes and UI are exactly today's.
    /// Nothing here runs per frame: all work happens on a button press or a network response.
    /// </summary>
    public static class SvLbLegal
    {
#if SKIVIEW_LB_LEGAL
        public static readonly bool On = true;
#else
        public static readonly bool On = false;
#endif
        /// <summary>Appended to /auth/{provider}/start so the server can record the 13+ confirmation when it creates the account.</summary>
        public static readonly string AuthParams = On ? "&age13=1" : "";

        /// <summary>Published policy page (box copy: /workspace/swlm-site-static/ski-view/privacy/index.html).</summary>
        public const string PrivacyUrl = "https://swlmholdingsinc.com/ski-view/privacy/";
        /// <summary>Web account-deletion page (Play User Data policy). DRAFT FILE ONLY until Scott publishes it.</summary>
        public const string AccountDeleteUrl = "https://swlmholdingsinc.com/ski-view/account-delete/";
        /// <summary>Published contact for reports (Apple 1.2). Placeholder = the privacy contact already printed in the policy. Scott to confirm.</summary>
        public const string SupportEmail = "Scott@SWLMHoldingsInc.com";

        /// <summary>
        /// Applied to every leaderboard response (fresh or cached) before the UI sees it: drops rows the player blocked (by server player id),
        /// and replaces any name that fails the filter, or is a protected person's name (unless the server marked the row verified: vf),
        /// with a generated "Skier####", so a legacy or bypassed name is never shown. Identity when OFF.
        /// </summary>
        public static SvLbResp Sanitize(SvLbResp r)
        {
            if (!On || r == null) return r;
            if (r.rows != null)
            {
                var keep = new List<SvLbRow>(r.rows.Length);
                for (int i = 0; i < r.rows.Length; i++)
                {
                    var row = r.rows[i]; if (row == null) continue;
                    if (!row.me && SvBlockList.IsBlocked(row.pid)) continue;
                    Scrub(row);
                    keep.Add(row);
                }
                r.rows = keep.ToArray();
            }
            if (r.me != null) Scrub(r.me);
            return r;
        }

        static void Scrub(SvLbRow row)
        {
            if (row == null || string.IsNullOrEmpty(row.handle)) return;
            if (SvNameFilter.CheckDisplay(row.handle) != SvNameFilter.Verdict.Ok || (!row.vf && SvNameFilter.IsProtected(row.handle)))
                row.handle = SvNameFilter.FallbackName(string.IsNullOrEmpty(row.pid) ? row.handle : row.pid);
        }
    }
}

namespace SkiView.Accounts
{
    /// <summary>/auth/apple/native body when SKIVIEW_LB_LEGAL is on (adds only age13). The existing SvAppleNativeReq is untouched, so OFF sends exactly today's JSON.</summary>
    [System.Serializable] public class SvAppleNativeReqLb { public string idToken; public string code; public string nonce; public bool age13; }

    /// <summary>POST /me/age13 body: records on the server that this signed-in account confirmed "I am at least 13" (no birthdate, no age).</summary>
    [System.Serializable] public class SvLbAge13Req { public bool age13; public string ver; }
}
