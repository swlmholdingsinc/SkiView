using System;
using System.Collections;
using UnityEngine;

namespace SkiView.Accounts
{
    [Serializable] public class SvLbReportReq { public string @event; public string lake; public string pid; public string reason; public string platform; public string build; }

    /// <summary>
    /// "Report" on a leaderboard row (Apple 1.2 / Play UGC). POST /reports (server/src/reports.ts) lands in the moderation queue
    /// (server/MODERATION-QUEUE.md). Needs a signed-in account (the server rate-limits per account); a guest is offered an email to the
    /// published contact instead, so guest play still uploads nothing. The report carries no free text (nothing to moderate, nothing
    /// personal to collect): event, lake, the reported player's server id (pid, not the name: a rename or a duplicate name cannot mis-target the report), a reason code, platform and build.
    /// </summary>
    public static class SvReports
    {
        public enum Reason { Offensive, Hateful, Sexual, Threat, PersonalInfo, Impersonation, Other }
        static readonly string[] Codes = { "offensive", "hate", "sexual", "threat", "personal_info", "impersonation", "other" };
        public static string Code(Reason r) { return Codes[(int)r]; }
        public static string Label(Reason r)
        {
            switch (r)
            {
                case Reason.Offensive: return "OFFENSIVE OR RUDE";
                case Reason.Hateful: return "HATEFUL";
                case Reason.Sexual: return "SEXUAL";
                case Reason.Threat: return "THREAT OR HARASSMENT";
                case Reason.PersonalInfo: return "SHOWS PERSONAL INFO";
                case Reason.Impersonation: return "PRETENDS TO BE SOMEONE ELSE";
                default: return "SOMETHING ELSE";
            }
        }

        public static bool CanSend { get { return SvLbLegal.On && SvAccounts.Instance != null && SvAccounts.Instance.SignedIn && SvAgeGate.Confirmed; } }

        /// <summary>done(ok, message for the UI).</summary>
        public static void Send(string ev, SvLbRow row, Reason reason, Action<bool, string> done)
        {
            var acc = SvAccounts.Instance;
            if (!SvLbLegal.On || row == null || SvBlockList.Key(row.pid) == null) { done?.Invoke(false, "COULDN'T SEND THE REPORT"); return; }
            if (acc == null || !acc.SignedIn) { done?.Invoke(false, "SIGN IN TO REPORT · OR EMAIL " + SvLbLegal.SupportEmail); return; }
            acc.StartCoroutine(Post(acc, ev, row, reason, done));
        }

        static IEnumerator Post(SvAccounts acc, string ev, SvLbRow row, Reason reason, Action<bool, string> done)
        {
            var body = new SvLbReportReq
            {
                @event = ev ?? "", lake = row.lake ?? "", pid = row.pid.Trim(), reason = Code(reason),
                platform = SvAccountsConfig.Platform, build = SvAccountsConfig.Build,
            };
            long code = 0;
            yield return acc.Send("POST", "/reports", JsonUtility.ToJson(body), true, (c, t) => code = c);
            if (code == 200 || code == 202) done?.Invoke(true, "REPORT SENT · THANK YOU");
            else if (code == 429) done?.Invoke(false, "TOO MANY REPORTS · TRY LATER");
            else if (code == 401) done?.Invoke(false, "SIGN IN TO REPORT");
            else done?.Invoke(false, code == 0 ? "OFFLINE · TRY AGAIN" : "COULDN'T SEND THE REPORT");
        }

        /// <summary>mailto: for guests and for anyone who prefers email. Opens the player's own mail app; we receive only what they send.</summary>
        public static void OpenMail(string ev, SvLbRow row)
        {
            string subj = Uri.EscapeDataString("SKI VIEW report: " + (row != null ? row.handle : "") + " (" + (ev ?? "") + ")");
            string body = Uri.EscapeDataString("Player ID: " + (row != null ? row.pid : "") + "\nName shown: " + (row != null ? row.handle : "") + "\nBoard: " + (ev ?? "") + "\nWhat is wrong with it:\n");
            Application.OpenURL("mailto:" + SvLbLegal.SupportEmail + "?subject=" + subj + "&body=" + body);
        }
    }
}
