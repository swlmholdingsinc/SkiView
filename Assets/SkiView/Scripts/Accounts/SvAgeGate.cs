using System;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// 13+ confirmation before an account is created or used (Spencer section 3.3; COPPA actual-knowledge position).
    /// An unchecked "I am at least 13" box in a blocking dialog. NO birthdate is asked for or stored (Spencer's ruling does not ask for one).
    /// Stored consent, on this device: PlayerPrefs "sv.age13.v1" = "13plus|v1|&lt;unix seconds UTC&gt;". The same fact is sent once to the
    /// server as age13=1 on the sign-in start request / Apple native body so the account row can store it (server/src/ageConsent.ts).
    /// Guests are never asked and upload nothing.
    /// Existing signed-in accounts (v2): when a guarded request is refused because the confirmation is missing, the gate dialog is shown
    /// (OnRefused); once confirmed, "POST /me/age13" records it on the server (SvAgeRecord), and the server refuses uploads from an account
    /// that has no record. This file is pure state and decisions (testable without Unity); SvAgeRecord does the network part.
    /// </summary>
    public static class SvAgeGate
    {
        public const string Pref = "sv.age13.v1";
        public const string Version = "v1";

        /// <summary>Set by SvModUi (or a test). (onConfirm, onCancel). If nothing is registered the gate fails closed.</summary>
        public static Action<Action, Action> Ui = null;

        public static bool Confirmed
        {
            get { string s = PlayerPrefs.GetString(Pref, ""); return s.StartsWith("13plus|" + Version + "|", StringComparison.Ordinal); }
        }

        /// <summary>Unix seconds (UTC) of the confirmation, 0 if none.</summary>
        public static long ConfirmedAt
        {
            get
            {
                string[] p = PlayerPrefs.GetString(Pref, "").Split('|');
                long t; return p.Length == 3 && p[0] == "13plus" && long.TryParse(p[2], out t) ? t : 0;
            }
        }

        public static void Confirm()
        {
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            PlayerPrefs.SetString(Pref, "13plus|" + Version + "|" + now); PlayerPrefs.Save();
        }

        public static void Clear() { PlayerPrefs.DeleteKey(Pref); PlayerPrefs.DeleteKey(SentPref); PlayerPrefs.Save(); }

        // ---- server record (v2). SentPref = "this install already told the server for the CURRENT account". Reset at every sign-in and sign-out.
        public const string SentPref = "sv.age13.sent.v1";
        const float RetrySeconds = 60f, PromptSeconds = 20f;
        public static bool ServerRecorded { get { return PlayerPrefs.GetString(SentPref, "") == "1"; } }
        public static void MarkServerRecorded(bool v) { if (v) PlayerPrefs.SetString(SentPref, "1"); else PlayerPrefs.DeleteKey(SentPref); PlayerPrefs.Save(); }
        public static bool Recording { get; private set; }
        static float nextTry = -1f, lastPrompt = -1000f;

        /// <summary>True when this guarded request should be preceded by "POST /me/age13": confirmed here, not yet recorded for this account, retry window open (or a record is already in flight: wait for it).</summary>
        public static bool NeedsRecord(string method, string path, float now)
        {
            if (!SvLbLegal.On || !Confirmed || ServerRecorded || !SvNetGuard.IsAgeGated(method, path)) return false;
            return Recording || now >= nextTry;
        }
        public static void BeginRecord() { Recording = true; }
        public static void EndRecord(bool ok, float now) { Recording = false; if (ok) MarkServerRecorded(true); else nextTry = now + RetrySeconds; }

        /// <summary>Called for every request the guard refused. Shows the 13+ dialog (at most once per 20 s) when the refusal is age_required.</summary>
        public static bool ShouldPrompt(string refusalJson, float now)
        {
            if (!SvLbLegal.On || Confirmed || refusalJson == null || refusalJson.IndexOf("age_required", StringComparison.Ordinal) < 0) return false;
            if (now - lastPrompt < PromptSeconds) return false;
            lastPrompt = now; return true;
        }
        public static void OnRefused(string refusalJson, float now, Action afterConfirm) { if (ShouldPrompt(refusalJson, now)) Request(afterConfirm); }
        public static void ResetTimers() { nextTry = -1f; lastPrompt = -1000f; Recording = false; }

        /// <summary>Run <paramref name="proceed"/> once the player has confirmed (immediately if they already did). Cancel does nothing and uploads nothing.</summary>
        public static void Request(Action proceed)
        {
            if (Confirmed) { proceed?.Invoke(); return; }
            var ui = Ui ?? SvModUi.ShowAgeGateDefault;
            ui(() => { Confirm(); proceed?.Invoke(); }, () => { });
        }
    }
}
