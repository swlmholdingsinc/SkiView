using System;
using System.Collections;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// One scored run (a slalom pass, a two-pass trick round, a three-jump round): a server ticket at the start, a compact run log
    /// while it runs, then result + log + flags at the end. Guests and ineligible runs are never ranked.
    /// Results reach the UI through <see cref="Status"/>.
    /// </summary>
    public static class SvRuns
    {
        public enum Ev { Slalom, Trick, Jump }
        public static string Name(Ev e) => e == Ev.Slalom ? "slalom" : e == Ev.Trick ? "trick" : "jump";
        public static string Title(Ev e) => e == Ev.Slalom ? "SLALOM" : e == Ev.Trick ? "TRICK" : "JUMP";

        /// <summary>(event, message) for a toast, e.g. "SAVED · NEW BEST · #3 IN SLALOM".</summary>
        public static event Action<Ev, string> Status;

        sealed class Run
        {
            public Ev ev; public string lake; public SvSetup setup; public SvRunLog log; public SvFlags flags = new SvFlags();
            public string ticket, seed; public bool ticketFailed, ticketDone, finished, submitted; public SvResult result;
            public int sampleDiv;
        }
        static Run cur;
        // the slalom ladder: the last clean pass's ticket, so a 43 OFF pass can prove the 41 OFF before it
        static string lastSlalomTicket; static int lastSlalomRope = -9, lastSlalomMph; static bool lastSlalomClean;
        static bool guestNoticeShown;

        static long UnixNow() => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

        /// <summary>Begin a run. <paramref name="ineligible"/> carries flags known at the start (autopilot, tutorial, challenge…).</summary>
        public static void Begin(Ev ev, string lake, SvSetup setup, SvFlags ineligible)
        {
            cur = null;
            if (!SvAccountsConfig.Enabled || !Application.isPlaying) return;
            var acc = SvAccounts.Instance; if (acc == null) return;
            var r = new Run { ev = ev, lake = SafeLake(lake), setup = setup, flags = ineligible ?? new SvFlags() };
            r.log = new SvRunLog(ev == Ev.Slalom ? SvRunLog.EvSlalom : ev == Ev.Trick ? SvRunLog.EvTrick : SvRunLog.EvJump, 20, UnixNow());
            r.log.Event(SvRunLog.EvtBegin, ev == Ev.Slalom ? setup.rope : 0);
            if (ev == Ev.Slalom && setup.rope == lastSlalomRope + 1 && lastSlalomClean && setup.mph == lastSlalomMph) setup.prev = lastSlalomTicket;
            cur = r;
            if (!acc.SignedIn) { r.ticketDone = true; r.ticketFailed = true; return; }
            acc.StartCoroutine(RequestTicket(acc, r));
        }

        static string SafeLake(string s)
        {
            if (string.IsNullOrEmpty(s)) return "skiview";
            var sb = new System.Text.StringBuilder();
            foreach (char c in s.ToLowerInvariant()) if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-') sb.Append(c);
            string t = sb.ToString(); if (t.Length == 0) t = "skiview"; if (t.Length > 32) t = t.Substring(0, 32); return t;
        }

        static IEnumerator RequestTicket(SvAccounts acc, Run r)
        {
            yield return SvIntegrity.EnsureAttested(acc);
            SvIntegrityBody integ = null;
            yield return SvIntegrity.ChallengeAndPrepare(acc, p => integ = p);
            var req = new SvStartReq { @event = Name(r.ev), lake = r.lake, platform = SvAccountsConfig.Platform, build = SvAccountsConfig.Build, mode = r.flags != null && r.flags.challenge ? "challenge" : "normal", setup = r.setup, integrity = integ };
            long code = 0; string text = null;
            yield return acc.Send("POST", "/runs/start", JsonUtility.ToJson(req), true, (c, t) => { code = c; text = t; });
            if (code == 200)
            {
                var tr = JsonUtility.FromJson<SvTicketResp>(text);
                r.ticket = tr.ticket;
                r.seed = tr.seed;
                r.log.WriteSeed(tr.seed);
            }
            else r.ticketFailed = true;
            r.ticketDone = true;
            if (r.finished && !r.submitted) acc.StartCoroutine(Submit(acc, r));
        }

        /// <summary>Called every 60 Hz fixed step while a run is active; samples at 20 Hz.</summary>
        public static void Step(float steer, float theta, float x, float z, bool autopilot)
        {
            var r = cur; if (r == null || r.finished) return;
            r.log.Step();
            if (autopilot && !r.flags.autopilot) { r.flags.autopilot = true; r.log.Event(SvRunLog.EvtAutopilot, 1); }
            if (++r.sampleDiv >= 3) { r.sampleDiv = 0; r.log.Sample(steer, theta, x, z); }
        }
        public static void Mark(byte code, int arg = 0) { cur?.log.Event(code, arg); }
        public static void Taint(Func<SvFlags, SvFlags> f) { if (cur != null) cur.flags = f(cur.flags); }
        public static bool Active(Ev ev) => cur != null && cur.ev == ev && !cur.finished;
        public static void Cancel() { cur = null; }
        /// <summary>sol-210: account deleted on this device. Drop the in-flight run (its ticket belongs to the deleted account) and the
        /// slalom ladder ticket so nothing from the old account is submitted or chained under a new sign-in.</summary>
        public static void ForgetAccount() { cur = null; lastSlalomTicket = null; lastSlalomRope = -9; lastSlalomMph = 0; lastSlalomClean = false; }

        public static void Finish(Ev ev, SvResult result)
        {
            var r = cur; if (r == null || r.ev != ev || r.finished) return;
            r.finished = true; r.result = result; cur = null;
            r.log.Event(SvRunLog.EvtEnd, 0);
            var acc = SvAccounts.Instance;
            if (ev == Ev.Slalom) { lastSlalomRope = result.rope; lastSlalomMph = result.mph; lastSlalomClean = result.clean; lastSlalomTicket = null; }
            if (acc == null || !acc.SignedIn)
            {
                if (!guestNoticeShown) { guestNoticeShown = true; Status?.Invoke(ev, "SIGN IN TO SAVE YOUR SCORES AND RANK"); }
                return;
            }
            if (r.ticketDone) acc.StartCoroutine(Submit(acc, r));   // else RequestTicket submits when the ticket lands
        }

        static IEnumerator Submit(SvAccounts acc, Run r)
        {
            r.submitted = true;
            if (r.ticketFailed || string.IsNullOrEmpty(r.ticket)) { Status?.Invoke(r.ev, "OFFLINE · THIS SCORE ISN'T RANKED"); yield break; }
            SvIntegrityBody integ = null;
            if (!string.IsNullOrEmpty(r.ticket) && !string.IsNullOrEmpty(r.seed))
                yield return SvIntegrity.Prepare(acc, r.ticket + ":" + r.seed, p => integ = p);
            var req = new SvSubmitReq { ticket = r.ticket, result = r.result, log = r.log.ToBase64(), flags = r.flags, seed = r.seed, integrity = integ };
            long code = 0; string text = null;
            yield return acc.Send("POST", "/runs/submit", JsonUtility.ToJson(req), true, (c, t) => { code = c; text = t; });
            if (code != 200) { Status?.Invoke(r.ev, code == 0 ? "OFFLINE · THIS SCORE ISN'T RANKED" : "SCORE NOT SAVED"); yield break; }
            var s = JsonUtility.FromJson<SvSubmitResp>(text);
            if (r.ev == Ev.Slalom && s.verdict == "accepted" && r.result.clean) lastSlalomTicket = r.ticket;
            Status?.Invoke(r.ev, Describe(r.ev, s, r.flags));
        }

        public static string Describe(Ev ev, SvSubmitResp s, SvFlags f)
        {
            if (s.verdict == "accepted")
            {
                if (s.integrity == "unverified")
                    return "SAVED · UNVERIFIED · NOT ON THE TOP 10 · " + (s.display ?? "");
                string rank = s.rank > 0 ? " · #" + s.rank + " IN " + Title(ev) : "";
                string review = s.review == "pending" ? " · UNDER REVIEW" : "";
                return (s.newBest ? "NEW BEST · " : "SAVED · ") + s.display + rank + review;
            }
            if (s.verdict == "unranked")
            {
                if (f.autopilot) return "AUTOPILOT RUN · NOT RANKED";
                if (f.tutorial) return "TUTORIAL · NOT RANKED";
                if (f.challenge) return "CHALLENGE RUN · NOT ON THE TOP 10";
                if (f.clinic) return "CLINIC · NOT RANKED";
                if (f.debugArgs || f.timeScale) return "TEST OPTIONS ON · NOT RANKED";
                return "NOT RANKED";
            }
            return "SCORE NOT ACCEPTED";
        }

#if SKIVIEW_PRIZE
        /// <summary>r6b22: submit a prize claim for an already-accepted Challenge 43 OFF ticket. The server re-simulates the
        /// log and, even if it matches, only opens a manual-review row when prize.enabled is on. The client never treats a
        /// response as an approved prize.</summary>
        public static IEnumerator Claim(string ticket, Action<long, SvClaimResp> done)
        {
            var acc = SvAccounts.Instance;
            if (acc == null || !acc.SignedIn || string.IsNullOrEmpty(ticket) || !SvAccountsConfig.Enabled)
            {
                done?.Invoke(0, new SvClaimResp { error = "unavailable" });
                yield break;
            }
            SvIntegrityBody integ = null;
            yield return SvIntegrity.Prepare(acc, "claim:" + ticket, p => integ = p);
            long code = 0; string text = null;
            yield return acc.Send("POST", "/claims", JsonUtility.ToJson(new SvClaimReq { ticket = ticket, integrity = integ }), true, (c, t) => { code = c; text = t; });
            SvClaimResp r = null;
            if (!string.IsNullOrEmpty(text)) { try { r = JsonUtility.FromJson<SvClaimResp>(text); } catch { } }
            if (r == null) r = new SvClaimResp { error = code == 0 ? "offline" : "claim_failed" };
            done?.Invoke(code, r);
        }
#endif
    }
}
