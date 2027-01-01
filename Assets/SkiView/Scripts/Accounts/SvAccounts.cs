using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace SkiView.Accounts
{
    /// <summary>
    /// Sign in with Apple / Google and the session with the skiview-accounts backend.
    ///  * Apple on iOS: native AuthenticationServices (Plugins/iOS/SvAuthIOS.mm) -> POST /auth/apple/native.
    ///  * Google everywhere, Apple on Android/Web: browser OAuth run by the backend (server-side PKCE with Google),
    ///    returned to the app with a one-shot handoff code that only this install's PKCE verifier can redeem.
    ///      iOS: ASWebAuthenticationSession · Android: browser + com.swlm.cutline:/auth deep link · WebGL: same-tab redirect
    ///      back to the game page with #sv_h=… (Plugins/WebGL/SvAuth.jslib keeps the verifier in sessionStorage).
    /// No Firebase or Google SDK. The refresh token is kept in PlayerPrefs (Keychain/Keystore storage is a follow-up).
    /// </summary>
    public sealed class SvAccounts : MonoBehaviour
    {
        const string RT_PREF = "sv.acct.rt", HANDLE_PREF = "sv.acct.handle", PROV_PREF = "sv.acct.provider", PKCE_PREF = "sv.acct.pkce", PROMPT_PREF = "sv.acct.prompted";
        static SvAccounts inst;
        public static SvAccounts Instance
        {
            get
            {
                if (inst == null && Application.isPlaying)
                {
                    var go = new GameObject("SvAccounts"); DontDestroyOnLoad(go);
                    inst = go.AddComponent<SvAccounts>();   // name matters: native plugins UnitySendMessage("SvAccounts", …)
                }
                return inst;
            }
        }

        public static event Action Changed;
        /// <summary>Raised with a short upper-case message for the UI (sign-in errors, handle saved, account deleted…).</summary>
        public static event Action<string> Notice;
        /// <summary>Raised when a brand-new account signs in for the first time (the UI asks for a handle).</summary>
        public static event Action NewAccount;

        string access; float accessExpiry; string refresh;
        public bool SignedIn => !string.IsNullOrEmpty(refresh);
        public bool Busy { get; private set; }
        public string Handle => PlayerPrefs.GetString(HANDLE_PREF, "");
        public string Provider => PlayerPrefs.GetString(PROV_PREF, "");
        public static bool PromptedOnce { get => PlayerPrefs.GetInt(PROMPT_PREF, 0) == 1; set { PlayerPrefs.SetInt(PROMPT_PREF, value ? 1 : 0); PlayerPrefs.Save(); } }

        void Awake()
        {
            if (inst != null && inst != this) { Destroy(gameObject); return; }
            inst = this; gameObject.name = "SvAccounts";
            refresh = PlayerPrefs.GetString(RT_PREF, "");
            Application.deepLinkActivated += OnDeepLink;
            if (!string.IsNullOrEmpty(Application.absoluteURL)) OnDeepLink(Application.absoluteURL);   // cold start from the deep link (Android / PC protocol)
#if UNITY_STANDALONE && !UNITY_EDITOR
            foreach (var a in Environment.GetCommandLineArgs())
                if (!string.IsNullOrEmpty(a) && a.StartsWith(SvAccountsConfig.AppScheme + ":", StringComparison.OrdinalIgnoreCase)) OnDeepLink(a);
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
            string w = SvWeb_TakeReturn();   // came back from a same-tab sign-in redirect
            if (!string.IsNullOrEmpty(w)) OnWebReturn(w);
#endif
        }
        void OnDestroy() { Application.deepLinkActivated -= OnDeepLink; StopLoopback(); if (inst == this) inst = null; }

        // ------------------------------------------------------------------ HTTP
        public IEnumerator Send(string method, string path, string body, bool auth, Action<long, string> done, bool retried = false)
        {
            if (SvLbLegal.On) { if (auth && SvAgeGate.NeedsRecord(method, path, Time.realtimeSinceStartup)) yield return SvAgeRecord.Co(this); string blockedJson; if (!SvNetGuard.Allow(method, path, body, auth, out blockedJson)) { SvAgeRecord.OnRefused(blockedJson); done?.Invoke(0, blockedJson); yield break; } }   // SKIVIEW_LB_LEGAL v2
            if (auth)
            {
                bool ok = false; yield return EnsureAccess(r => ok = r);
                if (!ok) { done?.Invoke(401, "{\"error\":\"signed_out\"}"); yield break; }
            }
            using (var req = new UnityWebRequest(SvAccountsConfig.ApiBase + path, method))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                if (body != null) { req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)); req.SetRequestHeader("Content-Type", "application/json"); }
                if (auth) req.SetRequestHeader("Authorization", "Bearer " + access);
                req.timeout = SvAccountsConfig.RequestTimeoutS;
                yield return req.SendWebRequest();
                long code = req.result == UnityWebRequest.Result.ConnectionError ? 0 : req.responseCode;
                string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                if (auth && code == 401 && !retried) { access = null; yield return Send(method, path, body, true, done, true); yield break; }
                done?.Invoke(code, text);
            }
        }

        IEnumerator EnsureAccess(Action<bool> done)
        {
            if (!string.IsNullOrEmpty(access) && Time.realtimeSinceStartup < accessExpiry) { done(true); yield break; }
            if (string.IsNullOrEmpty(refresh)) { done(false); yield break; }
            long code = 0; string text = null;
            yield return Send("POST", "/auth/refresh", JsonUtility.ToJson(new SvRefreshReq { refreshToken = refresh }), false, (c, t) => { code = c; text = t; });
            if (code == 200) { ApplySession(JsonUtility.FromJson<SvSessionResp>(text), null); done(true); }
            else
            {
                if (code == 401) ClearLocal();   // refresh token revoked/expired: signed out
                done(false);
            }
        }

        void ApplySession(SvSessionResp s, string provider)
        {
            if (SvLbLegal.On && provider != null) SvAgeGate.MarkServerRecorded(false);   // SKIVIEW_LB_LEGAL v2
            access = s.accessToken; refresh = s.refreshToken;
            accessExpiry = Time.realtimeSinceStartup + Mathf.Max(60, s.expiresIn - 60);
            PlayerPrefs.SetString(RT_PREF, refresh);
            if (provider != null) PlayerPrefs.SetString(PROV_PREF, provider);
            PlayerPrefs.Save();
        }

        void ClearLocal() { ClearLocal(false); }
        /// <summary>Signed-out state. <paramref name="accountDeleted"/> also forgets everything tied to the deleted account on this
        /// device: cached leaderboards (they hold the player's own "me" row and name), the in-flight run ticket and slalom ladder,
        /// and the "device key attested" flag (the server dropped the device key with the account).</summary>
        void ClearLocal(bool accountDeleted)
        {
            if (SvLbLegal.On) SvAgeGate.MarkServerRecorded(false);   // SKIVIEW_LB_LEGAL v2
            access = null; refresh = null;
            PlayerPrefs.DeleteKey(RT_PREF); PlayerPrefs.DeleteKey(HANDLE_PREF); PlayerPrefs.DeleteKey(PROV_PREF); PlayerPrefs.DeleteKey(PKCE_PREF);
            if (accountDeleted)
            {
                foreach (var ev in LB_EVENTS) PlayerPrefs.DeleteKey(LB_CACHE_PREF + ev);
                SvRuns.ForgetAccount();
                SvIntegrity.ForgetLocal();
            }
            PlayerPrefs.Save(); Changed?.Invoke();
        }
        const string LB_CACHE_PREF = "sv.lb.cache.";
        static readonly string[] LB_EVENTS = { "slalom", "trick", "jump" };

        static string ErrorOf(string text)
        {
            try { var e = JsonUtility.FromJson<SvErrorResp>(text); if (e != null && !string.IsNullOrEmpty(e.error)) return e.error; } catch { }
            return "network";
        }

        // ------------------------------------------------------------------ sign-in entry points
        public void SignInApple()
        {
            if (Busy) return;
            if (SvLbLegal.On && !SvAgeGate.Confirmed) { SvAgeGate.Request(SignInApple); return; }   // SKIVIEW_LB_LEGAL
            if (!SvAccountsConfig.SignInSupported) { Notice?.Invoke("SIGN-IN WORKS IN THE IOS, ANDROID, WEB AND PC BUILDS"); return; }
#if UNITY_IOS && !UNITY_EDITOR
            StartCoroutine(AppleNativeFlow());
#else
            StartBrowserFlow("apple");
#endif
        }
        public void SignInGoogle()
        {
            if (Busy) return;
            if (SvLbLegal.On && !SvAgeGate.Confirmed) { SvAgeGate.Request(SignInGoogle); return; }   // SKIVIEW_LB_LEGAL
            if (!SvAccountsConfig.SignInSupported) { Notice?.Invoke("SIGN-IN WORKS IN THE IOS, ANDROID, WEB AND PC BUILDS"); return; }
            StartBrowserFlow("google");
        }

        // ---- PKCE helpers
        static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        static string RandomB64Url(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return B64Url(b); }
        static byte[] Sha256(string s) { using (var h = SHA256.Create()) return h.ComputeHash(Encoding.ASCII.GetBytes(s)); }
        static string Hex(byte[] b) { var sb = new StringBuilder(b.Length * 2); foreach (var x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }

        void StartBrowserFlow(string provider)
        {
            string verifier = RandomB64Url(48), cs = RandomB64Url(12);
            string cc = B64Url(Sha256(verifier));
            PlayerPrefs.SetString(PKCE_PREF, provider + "|" + verifier + "|" + cs); PlayerPrefs.Save();
            string url = SvAccountsConfig.ApiBase + "/auth/" + provider + "/start?platform=" + SvAccountsConfig.Platform + "&cc=" + cc + "&cs=" + cs + SvLbLegal.AuthParams;
            Busy = true; Changed?.Invoke();
#if UNITY_IOS && !UNITY_EDITOR
            SvIos_WebAuthStart(url, SvAccountsConfig.AppScheme);
#elif UNITY_WEBGL && !UNITY_EDITOR
            SvWeb_SavePkce(provider, verifier, cs);
            SvWeb_Redirect(url + "&ret=" + Uri.EscapeDataString(SvWeb_ReturnUrl()));
#else
            RegisterDesktopScheme();
            string loop = StartLoopback();
            if (!string.IsNullOrEmpty(loop)) url += "&ret=" + Uri.EscapeDataString(loop);
            Application.OpenURL(url);
            StartCoroutine(BusyTimeout());
#endif
        }
        IEnumerator BusyTimeout() { yield return new WaitForSecondsRealtime(180f); if (Busy) { Busy = false; Changed?.Invoke(); } }

        /// <summary>Windows: register com.swlm.cutline: so the worker's existing app-scheme redirect can return to this install.
        /// macOS needs the URL type in the app Info.plist (build-time); runtime registration is Windows-only.
        /// Registry is accessed by reflection so this file still compiles on netstandard / non-Windows csc.</summary>
        static void RegisterDesktopScheme()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule != null
                    ? System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName : null;
                if (string.IsNullOrEmpty(exe)) return;
                string scheme = SvAccountsConfig.AppScheme;
                var regType = Type.GetType("Microsoft.Win32.Registry, mscorlib")
                    ?? Type.GetType("Microsoft.Win32.Registry, Microsoft.Win32.Registry");
                if (regType == null) return;
                var cu = regType.GetProperty("CurrentUser")?.GetValue(null, null);
                if (cu == null) return;
                var create = cu.GetType().GetMethod("CreateSubKey", new[] { typeof(string) });
                var key = create.Invoke(cu, new object[] { @"Software\Classes\" + scheme });
                if (key == null) return;
                try
                {
                    var setVal = key.GetType().GetMethod("SetValue", new[] { typeof(string), typeof(object) });
                    setVal.Invoke(key, new object[] { "", "URL:Ski View" });
                    setVal.Invoke(key, new object[] { "URL Protocol", "" });
                    var cmd = create.Invoke(key, new object[] { @"shell\open\command" });
                    if (cmd != null)
                    {
                        setVal.Invoke(cmd, new object[] { "", "\"" + exe + "\" \"%1\"" });
                        (cmd as IDisposable)?.Dispose();
                    }
                }
                finally { (key as IDisposable)?.Dispose(); }
            }
            catch (Exception e) { Debug.LogWarning("[SkiView] PC sign-in: could not register URL scheme: " + e.Message); }
#endif
        }

        System.Net.HttpListener loopback;
        volatile string pendingLoopbackUrl;
        void Update()
        {
            string u = pendingLoopbackUrl;
            if (string.IsNullOrEmpty(u)) return;
            pendingLoopbackUrl = null;
            if (u.Contains("sv_h=") || u.Contains("h="))
            {
                string q = u.Contains("?") ? u.Substring(u.IndexOf('?') + 1) : u;
                int hash = q.IndexOf('#'); if (hash >= 0) q = q.Substring(hash + 1) + "&" + q.Substring(0, hash);
                q = q.Replace("sv_h=", "h=").Replace("sv_cs=", "cs=").Replace("sv_err=", "err=");
                OnDeepLink(SvAccountsConfig.AppScheme + ":/auth?" + q);
            }
        }
        /// <summary>Desktop loopback for the OAuth return. The current worker only honours ret= when platform=web, so this is
        /// ready for the companion worker patch (platform=pc + loopback ret). Deep-link remains the primary return path.</summary>
        string StartLoopback()
        {
#if UNITY_WEBGL
            return null;
#else
            StopLoopback();
            for (int port = 47831; port < 47841; port++)
            {
                try
                {
                    var l = new System.Net.HttpListener();
                    string prefix = "http://127.0.0.1:" + port + "/";
                    l.Prefixes.Add(prefix);
                    l.Start();
                    loopback = l;
                    l.BeginGetContext(OnLoopback, l);
                    return prefix + "auth";
                }
                catch { }
            }
            return null;
#endif
        }
        void StopLoopback()
        {
#if !UNITY_WEBGL
            try { loopback?.Stop(); loopback?.Close(); } catch { }
            loopback = null;
#endif
        }
        void OnLoopback(IAsyncResult ar)
        {
#if !UNITY_WEBGL
            System.Net.HttpListener l = ar.AsyncState as System.Net.HttpListener;
            if (l == null || !l.IsListening) return;
            System.Net.HttpListenerContext ctx = null;
            try { ctx = l.EndGetContext(ar); } catch { return; }
            try
            {
                string url = ctx.Request.Url != null ? ctx.Request.Url.ToString() : "";
                byte[] ok = System.Text.Encoding.UTF8.GetBytes("<!doctype html><title>Ski View</title><body style='font-family:sans-serif;padding:2rem'>You can return to Ski View.</body>");
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.OutputStream.Write(ok, 0, ok.Length);
                ctx.Response.OutputStream.Close();
                // Reuse the deep-link parser: worker may return ?h=&cs= or #sv_h=
                if (url.Contains("sv_h=") || url.Contains("h=")) pendingLoopbackUrl = url;
            }
            catch (Exception e) { Debug.LogWarning("[SkiView] PC sign-in loopback: " + e.Message); }
            finally { StopLoopback(); }
#endif
        }

        /// <summary>Android/iOS/PC: com.swlm.cutline:/auth?h=…&amp;cs=… or ?err=…&amp;cs=…</summary>
        void OnDeepLink(string url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith(SvAccountsConfig.AppScheme + ":", StringComparison.OrdinalIgnoreCase)) return;
            int q = url.IndexOf('?'); if (q < 0) return;
            string h = null, cs = null, err = null;
            foreach (var kv in url.Substring(q + 1).Split('&'))
            {
                int e = kv.IndexOf('='); if (e <= 0) continue;
                string k = kv.Substring(0, e), v = Uri.UnescapeDataString(kv.Substring(e + 1));
                if (k == "h") h = v; else if (k == "cs") cs = v; else if (k == "err") err = v;
            }
            CompleteHandoff(h, cs, err, null);
        }

        /// <summary>Called by SvAuthIOS.mm when ASWebAuthenticationSession finishes ("" when cancelled).</summary>
        public void OnIosWebAuth(string url)
        {
            if (string.IsNullOrEmpty(url) || url.StartsWith("error:")) { Busy = false; Changed?.Invoke(); if (url != "error:cancelled") Notice?.Invoke("SIGN-IN DIDN'T COMPLETE"); return; }
            OnDeepLink(url);
        }

        /// <summary>WebGL: "h|cs|err|provider|verifier" from SvWeb_TakeReturn.</summary>
        void OnWebReturn(string packed)
        {
            var p = packed.Split('|');
            if (p.Length < 5) return;
            PlayerPrefs.SetString(PKCE_PREF, p[3] + "|" + p[4] + "|" + p[1]);
            CompleteHandoff(p[0], p[1], p[2], null);
        }

        void CompleteHandoff(string h, string cs, string err, string _)
        {
            var saved = PlayerPrefs.GetString(PKCE_PREF, "").Split('|');
            if (saved.Length != 3 || cs != saved[2]) { Busy = false; Changed?.Invoke(); return; }   // not ours / stale
            PlayerPrefs.DeleteKey(PKCE_PREF); PlayerPrefs.Save();
            if (!string.IsNullOrEmpty(err) || string.IsNullOrEmpty(h)) { Busy = false; Changed?.Invoke(); if (err != "cancelled") Notice?.Invoke("SIGN-IN DIDN'T COMPLETE"); return; }
            StartCoroutine(Redeem(h, saved[1], saved[0]));
        }

        IEnumerator Redeem(string h, string verifier, string provider)
        {
            Busy = true; Changed?.Invoke();
            long code = 0; string text = null;
            yield return Send("POST", "/auth/handoff", JsonUtility.ToJson(new SvHandoffReq { h = h, verifier = verifier }), false, (c, t) => { code = c; text = t; });
            Busy = false;
            if (code != 200) { Changed?.Invoke(); Notice?.Invoke(code == 0 ? "OFFLINE · TRY AGAIN" : "SIGN-IN DIDN'T COMPLETE"); yield break; }
            var s = JsonUtility.FromJson<SvSessionResp>(text);
            ApplySession(s, provider);
            yield return RefreshMe();
            if (s.isNew) NewAccount?.Invoke();
        }

#if UNITY_IOS && !UNITY_EDITOR
        IEnumerator AppleNativeFlow()
        {
            Busy = true; Changed?.Invoke();
            long code = 0; string text = null;
            yield return Send("POST", "/auth/nonce", "{}", false, (c, t) => { code = c; text = t; });
            if (code != 200) { Busy = false; Changed?.Invoke(); Notice?.Invoke(code == 0 ? "OFFLINE · TRY AGAIN" : "SIGN-IN DIDN'T COMPLETE"); yield break; }
            pendingAppleNonce = JsonUtility.FromJson<SvNonceResp>(text).nonce;
            SvIos_AppleSignIn(Hex(Sha256(pendingAppleNonce)));   // Apple puts SHA256(nonce) in the ID token
        }
        string pendingAppleNonce;
#endif
        /// <summary>Called by SvAuthIOS.mm with {"idToken","code"} or {"error"}.</summary>
        public void OnAppleNative(string json)
        {
#if UNITY_IOS && !UNITY_EDITOR
            var r = JsonUtility.FromJson<SvAppleNativeResult>(json ?? "{}");
            string n = pendingAppleNonce; pendingAppleNonce = null;
            if (r == null || string.IsNullOrEmpty(r.idToken) || string.IsNullOrEmpty(n)) { Busy = false; Changed?.Invoke(); if (r == null || r.error != "cancelled") Notice?.Invoke("SIGN-IN DIDN'T COMPLETE"); return; }
            StartCoroutine(AppleNativeFinish(r, n));
#endif
        }
#if UNITY_IOS && !UNITY_EDITOR
        IEnumerator AppleNativeFinish(SvAppleNativeResult r, string nonce)
        {
            long code = 0; string text = null;
            yield return Send("POST", "/auth/apple/native", SvLbLegal.On ? JsonUtility.ToJson(new SvAppleNativeReqLb { idToken = r.idToken, code = r.code, nonce = nonce, age13 = true }) : JsonUtility.ToJson(new SvAppleNativeReq { idToken = r.idToken, code = r.code, nonce = nonce }), false, (c, t) => { code = c; text = t; });
            Busy = false;
            if (code != 200) { Changed?.Invoke(); Notice?.Invoke("SIGN-IN DIDN'T COMPLETE"); yield break; }
            var s = JsonUtility.FromJson<SvSessionResp>(text);
            ApplySession(s, "apple");
            yield return RefreshMe();
            if (s.isNew) NewAccount?.Invoke();
        }
#endif

        // ------------------------------------------------------------------ account
        public IEnumerator RefreshMe()
        {
            long code = 0; string text = null;
            yield return Send("GET", "/me", null, true, (c, t) => { code = c; text = t; });
            if (code == 200)
            {
                var me = JsonUtility.FromJson<SvMeResp>(text);
                PlayerPrefs.SetString(HANDLE_PREF, me.handle ?? ""); PlayerPrefs.Save();
            }
            Changed?.Invoke();
        }

        public void SetHandle(string handle, Action<bool, string> done)
        {
            StartCoroutine(SetHandleCo(handle, done));
        }
        IEnumerator SetHandleCo(string handle, Action<bool, string> done)
        {
            if (SvLbLegal.On) { var nv = SvNameFilter.Check(handle); if (nv != SvNameFilter.Verdict.Ok && nv != SvNameFilter.Verdict.Protected) { done?.Invoke(false, SvNameFilter.Message(nv)); yield break; } }   // SKIVIEW_LB_LEGAL
            long code = 0; string text = null;
            yield return Send("PUT", "/me", JsonUtility.ToJson(new SvHandleReq { handle = handle }), true, (c, t) => { code = c; text = t; });
            if (code == 200) { PlayerPrefs.SetString(HANDLE_PREF, handle.Trim()); PlayerPrefs.Save(); Changed?.Invoke(); done?.Invoke(true, null); yield break; }
            string e = ErrorOf(text);
            string msg = e == "handle_taken" ? "THAT NAME IS TAKEN" : e == "handle_format" ? "3–16 LETTERS, NUMBERS, SPACES, . _ -" : e == "handle_reserved" || e == "handle_not_allowed" ? "PLEASE PICK ANOTHER NAME" : code == 0 ? "OFFLINE · TRY AGAIN" : "COULDN'T SAVE THE NAME";
            done?.Invoke(false, msg);
        }

        public void SignOut()
        {
            string rt = refresh;
            if (!string.IsNullOrEmpty(rt)) StartCoroutine(Send("POST", "/auth/signout", JsonUtility.ToJson(new SvRefreshReq { refreshToken = rt }), false, null));
            ClearLocal();
            Notice?.Invoke("SIGNED OUT");
        }

        /// <summary>True while a DELETE /me request is in flight (the UI disables its buttons and ignores repeat taps).</summary>
        public bool Deleting { get; private set; }

        /// <summary>Permanently deletes the account, its scores and run logs on the server (and revokes Sign in with Apple).</summary>
        public void DeleteAccount(Action<bool> done)
        {
            DeleteAccount((ok, err) => done?.Invoke(ok));
        }
        /// <summary>sol-210 delete: same DELETE /me call, plus a short upper-case error for the UI on failure (null on success).
        /// 200 and 404 (account already gone) both count as deleted and clear everything account-related on this device.
        /// A dead session (401 after the refresh retry) leaves the player signed out locally and asks them to sign in again,
        /// because the server could not confirm the delete.</summary>
        public void DeleteAccount(Action<bool, string> done)
        {
            // A second call while one is in flight reports (false, null): "not started, no error". The first call's callback still
            // reports the real outcome, so UIs should ignore (false, null) rather than show an error.
            if (Deleting) { done?.Invoke(false, null); return; }
            if (!SignedIn) { done?.Invoke(false, "YOU'RE NOT SIGNED IN"); return; }
            StartCoroutine(DeleteCo(done));
        }
        public const string FailedDeleteMsg = "COULDN'T DELETE · TRY AGAIN, DELETE ON THE WEB, OR EMAIL SCOTT@SWLMHOLDINGSINC.COM";
        public const string OfflineDeleteMsg = "OFFLINE · CHECK YOUR CONNECTION AND TRY AGAIN, OR DELETE ON THE WEB / EMAIL SCOTT@SWLMHOLDINGSINC.COM";
        IEnumerator DeleteCo(Action<bool, string> done)
        {
            Deleting = true; Changed?.Invoke();
            long code = 0; string text = null;
            yield return Send("DELETE", "/me", null, true, (c, t) => { code = c; text = t; });
            Deleting = false;
            if (code == 200 || code == 404)
            {
                ClearLocal(true);
                Notice?.Invoke("ACCOUNT DELETED");
                done?.Invoke(true, null);
                yield break;
            }
            string msg;
            if (code == 0) msg = OfflineDeleteMsg;
            else if (code == 401) { ClearLocal(); msg = "YOUR SIGN-IN EXPIRED · SIGN IN AGAIN, THEN DELETE"; }
            else if (code == 429) msg = "TOO MANY TRIES · WAIT A MINUTE AND TRY AGAIN";
            else { msg = FailedDeleteMsg; Debug.LogWarning("[SvAccounts] DELETE /me failed: HTTP " + code); }
            Changed?.Invoke();
            Notice?.Invoke(code == 0 ? "OFFLINE · TRY AGAIN" : "COULDN'T DELETE · TRY AGAIN");
            done?.Invoke(false, msg);
        }

        // ------------------------------------------------------------------ leaderboard

        // ---- sol-211 compliance: report + local hide/block (Spencer 04 §3; gap 6)
        const string BlockPref = "sv_lb_block_v1";
        static readonly string[] ReportReasons = { "profanity", "hate", "sexual", "harassment", "impersonation", "cheating", "other" };
        public static string[] ReportReasonList => ReportReasons;

        public bool IsHandleBlocked(string handle)
        {
            if (string.IsNullOrEmpty(handle)) return false;
            string n = NormHandle(handle);
            string raw = PlayerPrefs.GetString(BlockPref, "");
            if (string.IsNullOrEmpty(raw)) return false;
            foreach (var p in raw.Split('\n')) if (p == n) return true;
            return false;
        }

        public bool IsOwnHandle(string handle)
        {
            if (!SignedIn || string.IsNullOrEmpty(handle)) return false;
            string mine = Handle;
            if (string.IsNullOrEmpty(mine)) return false;
            return NormHandle(handle) == NormHandle(mine);
        }

        public void BlockHandleLocal(string handle)
        {
            if (string.IsNullOrEmpty(handle)) return;
            if (IsOwnHandle(handle)) return;
            string n = NormHandle(handle);
            if (IsHandleBlocked(n)) return;
            string raw = PlayerPrefs.GetString(BlockPref, "");
            PlayerPrefs.SetString(BlockPref, string.IsNullOrEmpty(raw) ? n : raw + "\n" + n);
            PlayerPrefs.Save();
        }

        public void UnblockHandleLocal(string handle)
        {
            if (string.IsNullOrEmpty(handle)) return;
            string n = NormHandle(handle);
            string raw = PlayerPrefs.GetString(BlockPref, "");
            if (string.IsNullOrEmpty(raw)) return;
            var keep = new System.Collections.Generic.List<string>();
            foreach (var p in raw.Split('\n')) if (!string.IsNullOrEmpty(p) && p != n) keep.Add(p);
            PlayerPrefs.SetString(BlockPref, string.Join("\n", keep));
            PlayerPrefs.Save();
        }

        public void UnblockAllLocal()
        {
            PlayerPrefs.DeleteKey(BlockPref);
            PlayerPrefs.Save();
        }

        public bool HasLocalHiddenHandles()
        {
            string raw = PlayerPrefs.GetString(BlockPref, "");
            if (string.IsNullOrEmpty(raw)) return false;
            foreach (var p in raw.Split('\n')) if (!string.IsNullOrEmpty(p)) return true;
            return false;
        }

        static string NormHandle(string h)
        {
            if (h == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (char c in h.Trim().ToLowerInvariant())
                if (!char.IsWhiteSpace(c)) sb.Append(c);
            return sb.ToString();
        }

        public const int ReportCommentMax = 200;

        static string TrimReportComment(string comment)
        {
            if (string.IsNullOrEmpty(comment)) return "";
            string t = comment.Trim();
            if (t.Length > ReportCommentMax) t = t.Substring(0, ReportCommentMax);
            return t;
        }

        /// <summary>When ReportServerLive is false, opens mailto and does not POST (ok is false if OpenURL fails). When true, POST /report
        /// (bearer if signed in; guests post without auth) with Spencer §2.4 mapping. done(ok, upperErrorOrNull).</summary>
        public void ReportHandle(string handle, string reason, string comment, string ev, System.Action<bool, string> done)
        {
            if (string.IsNullOrEmpty(handle) || string.IsNullOrEmpty(reason)) { done?.Invoke(false, "PICK A REASON"); return; }
            bool okReason = false;
            foreach (var r in ReportReasons) if (r == reason) { okReason = true; break; }
            if (!okReason) { done?.Invoke(false, "PICK A REASON"); return; }
            if (string.IsNullOrEmpty(ev)) { done?.Invoke(false, "PICK A REASON"); return; }
            if (IsOwnHandle(handle)) { done?.Invoke(false, "CANNOT REPORT YOUR OWN NAME"); return; }
            comment = TrimReportComment(comment);
            if (!SvAccountsConfig.ReportServerLive)
            {
                if (OpenReportMailto(handle.Trim(), reason, comment, ev))
                    done?.Invoke(true, null);
                else
                    done?.Invoke(false, "COULD NOT OPEN EMAIL · WRITE " + SvAccountsConfig.PrivacyContactEmail);
                return;
            }
            StartCoroutine(ReportCo(handle, reason, comment, ev, done));
        }

        // Returns false if OpenURL throws or the mailto could not be built. Callers must not treat failure as success.
        static bool OpenReportMailto(string handle, string reason, string comment, string ev)
        {
            string to = SvAccountsConfig.PrivacyContactEmail;
            if (string.IsNullOrEmpty(to)) return false;
            string subject = "Ski View report: " + handle;
            var sb = new StringBuilder();
            sb.Append("Handle: ").Append(handle).Append('\n');
            sb.Append("Reason: ").Append(reason).Append('\n');
            sb.Append("Event: ").Append(ev).Append('\n');
            sb.Append("Comment: ").Append(string.IsNullOrEmpty(comment) ? "(none)" : comment);
            string url = "mailto:" + to + "?subject=" + Uri.EscapeDataString(subject) + "&body=" + Uri.EscapeDataString(sb.ToString());
            return TryOpenUrl(url);
        }

        static bool TryOpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            try
            {
                Application.OpenURL(url);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SvAccounts] OpenURL failed: " + e.Message);
                return false;
            }
        }

        IEnumerator ReportCo(string handle, string reason, string comment, string ev, System.Action<bool, string> done)
        {
            if (string.IsNullOrEmpty(handle) || string.IsNullOrEmpty(reason)) { done?.Invoke(false, "PICK A REASON"); yield break; }
            bool okReason = false;
            foreach (var r in ReportReasons) if (r == reason) { okReason = true; break; }
            if (!okReason) { done?.Invoke(false, "PICK A REASON"); yield break; }
            // UI always passes the active leaderboard event (slalom/trick/jump). Empty comment is fine:
            // privacy-209 report.js does clean(comment) || null.
            if (string.IsNullOrEmpty(ev)) { done?.Invoke(false, "PICK A REASON"); yield break; }
            if (IsOwnHandle(handle)) { done?.Invoke(false, "CANNOT REPORT YOUR OWN NAME"); yield break; }
            var body = new SvReportReq
            {
                @event = ev,
                handle = handle.Trim(),
                reason = reason,
                comment = TrimReportComment(comment)
            };
            // signed-in: send bearer; guest: no auth (server accepts either)
            bool useAuth = SignedIn;
            long code = 0; string text = null;
            yield return Send("POST", SvAccountsConfig.ReportPath, JsonUtility.ToJson(body), useAuth, (c, t) => { code = c; text = t; });
            if (code == 200)
            {
                done?.Invoke(true, null);
                yield break;
            }
            string err = "COULD NOT SEND REPORT";
            if (code == 0) err = "OFFLINE · EMAIL " + SvAccountsConfig.PrivacyContactEmail;
            else if (text != null && text.Contains("handle_not_found")) err = "NAME NOT FOUND";
            else if (code == 404) err = "REPORT NOT ON SERVER YET · EMAIL " + SvAccountsConfig.PrivacyContactEmail;
            else if (code == 429) err = "TOO MANY REPORTS · TRY LATER";
            else if (code == 400 && text != null && text.Contains("cannot_report_self")) err = "CANNOT REPORT YOUR OWN NAME";
            else if (code == 401) err = "SIGN-IN EXPIRED · EMAIL " + SvAccountsConfig.PrivacyContactEmail;
            Debug.LogWarning("[SvAccounts] POST /report failed: HTTP " + code + " " + text);
            done?.Invoke(false, err);
        }

        public void FetchLeaderboard(string ev, Action<SvLbResp, bool> done) { StartCoroutine(FetchLb(ev, done)); }
        IEnumerator FetchLb(string ev, Action<SvLbResp, bool> done)
        {
            long code = 0; string text = null;
            bool auth = SignedIn;
            yield return Send("GET", "/leaderboard/" + ev + "?limit=10", null, auth, (c, t) => { code = c; text = t; });
            if (code == 401 && auth) yield return Send("GET", "/leaderboard/" + ev + "?limit=10", null, false, (c, t) => { code = c; text = t; });
            if (code == 200)
            {
                PlayerPrefs.SetString(LB_CACHE_PREF + ev, text); PlayerPrefs.Save();
                done?.Invoke(SvLbLegal.Sanitize(JsonUtility.FromJson<SvLbResp>(text)), true);
            }
            else
            {
                string cached = PlayerPrefs.GetString(LB_CACHE_PREF + ev, "");
                done?.Invoke(string.IsNullOrEmpty(cached) ? null : SvLbLegal.Sanitize(JsonUtility.FromJson<SvLbResp>(cached)), false);
            }
        }

        // ------------------------------------------------------------------ native bridges
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void SvIos_AppleSignIn(string nonceSha256Hex);
        [DllImport("__Internal")] static extern void SvIos_WebAuthStart(string url, string callbackScheme);
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void SvWeb_SavePkce(string provider, string verifier, string cs);
        [DllImport("__Internal")] static extern void SvWeb_Redirect(string url);
        [DllImport("__Internal")] static extern string SvWeb_ReturnUrl();
        [DllImport("__Internal")] static extern string SvWeb_TakeReturn();
#endif
    }
}
