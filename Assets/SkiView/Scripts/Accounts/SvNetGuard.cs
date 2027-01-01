using System;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// Single choke point for every request SvAccounts.Send makes while SKIVIEW_LB_LEGAL is on (hooked at the top of Send).
    ///  1. Allow-list: only the routes in docs/PAYLOAD-AUDIT.md may be called. Anything new (or the removed prize route /claims) is refused,
    ///     so a future change cannot add traffic that the privacy manifest and the Data-safety answers do not describe.
    ///  2. Guest local name: the name typed at first launch (PlayerPrefs "sv.player.name", SkiViewRecords.PlayerNamePref) must never leave
    ///     the device. Unauthenticated requests and leaderboard reads that mention it are refused. The only authenticated request that may
    ///     carry a name is PUT /me, where the player explicitly chooses their leaderboard name.
    ///  3. Host: while the configured host is the placeholder (or a development host in a release build) nothing is sent.
    ///  4. 13+ gate: writes and run uploads need the stored confirmation (a session that pre-dates the gate cannot upload until confirmed).
    /// Pure string checks, only on a button press or a run end, no per-frame work.
    /// </summary>
    public static class SvNetGuard
    {
        public const string LocalNamePref = "sv.player.name";

        /// <summary>(method, path) of each request that was allowed to go out. Tests and the dev HUD subscribe.</summary>
        public static event Action<string, string> Sent;

        static readonly string[] Exact =
        {
            "POST /auth/refresh", "POST /auth/signout", "POST /auth/handoff", "POST /auth/nonce", "POST /auth/apple/native",
            "GET /me", "PUT /me", "DELETE /me", "POST /me/age13",
            "POST /runs/start", "POST /runs/submit", "POST /integrity/challenge", "POST /integrity/attest", "POST /reports",
        };

        /// <summary>Requests that need the 13+ confirmation: name change, run tickets/uploads, integrity, reports. (Sign-out, /me read, /me delete and /me/age13 itself never do.)</summary>
        public static bool IsAgeGated(string method, string path)
        {
            string p = PathOnly(path ?? "");
            return (method == "PUT" && p == "/me") || p.StartsWith("/runs/", StringComparison.Ordinal) || p.StartsWith("/integrity/", StringComparison.Ordinal) || (method == "POST" && p == "/reports");
        }

        public static string PathOnly(string path) { int q = path.IndexOf('?'); return q >= 0 ? path.Substring(0, q) : path; }

        public static bool Allow(string method, string path, string body, bool auth, out string errorJson)
        {
            errorJson = null;
            if (!SvLbLegal.On) return true;
            if (!SvLbHost.Usable) { errorJson = "{\"error\":\"host_not_configured\"}"; return false; }   // placeholder / development host: no request leaves the device
            string p = PathOnly(path ?? ""); string key = method + " " + p;
            bool lb = method == "GET" && p.StartsWith("/leaderboard/", StringComparison.Ordinal) && p.IndexOf('/', 13) < 0;
            bool known = lb; for (int i = 0; !known && i < Exact.Length; i++) known = Exact[i] == key;
            if (!known) { errorJson = "{\"error\":\"route_not_allowed\"}"; return false; }

            string local = PlayerPrefs.GetString(LocalNamePref, "").Trim();
            bool nameOk = key == "PUT /me";
            if (local.Length >= 3 && !nameOk && (!auth || lb))
            {
                if (p.IndexOf(local, StringComparison.OrdinalIgnoreCase) >= 0 || (path != null && path.IndexOf(local, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (body != null && body.IndexOf(local, StringComparison.OrdinalIgnoreCase) >= 0))
                { errorJson = "{\"error\":\"guest_name_blocked\"}"; return false; }
            }
            if (IsAgeGated(method, p) && !SvAgeGate.Confirmed) { errorJson = "{\"error\":\"age_required\"}"; return false; }
            Sent?.Invoke(method, p);
            return true;
        }
    }
}
