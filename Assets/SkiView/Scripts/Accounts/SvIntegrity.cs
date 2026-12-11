using System;
using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// Native App Attest (iOS) / Play Integrity (Android) bridge. Attest the device key once,
    /// then assert on /runs/start, /runs/submit and /claims. Failures are silent: the worker
    /// still accepts the score into the unverified bucket. WebGL and the editor never attest.
    /// </summary>
    public static class SvIntegrity
    {
        const string Receiver = "SvIntegrity";
        const float TimeoutSec = 8f;
        const string AttestedPref = "sv.integrity.attested";

        public static bool Available
        {
            get
            {
#if UNITY_EDITOR
                return false;
#elif UNITY_IOS
                try { return SvAppAttestAvailable() != 0; } catch { return false; }
#elif UNITY_ANDROID
                return true;
#else
                return false;
#endif
            }
        }

        static Host _host;
        static string _pending;
        static bool _busy;

        static Host EnsureHost()
        {
            if (_host != null) return _host;
            var go = new GameObject(Receiver);
            UnityEngine.Object.DontDestroyOnLoad(go);
            _host = go.AddComponent<Host>();
            return _host;
        }

        /// <summary>Generate + attest the App Attest key once per install. No-ops on Android/WebGL/editor.</summary>
        public static IEnumerator EnsureAttested(SvAccounts acc)
        {
            if (!Available || acc == null || !acc.SignedIn) yield break;
#if UNITY_IOS && !UNITY_EDITOR
            if (PlayerPrefs.GetInt(AttestedPref, 0) == 1 && !string.IsNullOrEmpty(CurrentKeyId())) yield break;
            string ch = null;
            yield return acc.Send("POST", "/integrity/challenge", "{}", true, (c, t) =>
            {
                if (c == 200 && !string.IsNullOrEmpty(t))
                {
                    try { ch = JsonUtility.FromJson<SvIntegrityChallenge>(t).challenge; } catch { }
                }
            });
            if (string.IsNullOrEmpty(ch)) yield break;
            string keyId = null;
            yield return Native("generate", null, v => keyId = v);
            if (string.IsNullOrEmpty(keyId) || keyId.StartsWith("error:")) yield break;
            string att = null;
            yield return Native("attest", ch, v => att = v);
            if (string.IsNullOrEmpty(att) || att.StartsWith("error:")) yield break;
            var body = JsonUtility.ToJson(new SvIntegrityAttestReq { keyId = keyId, attestation = att, challenge = ch });
            yield return acc.Send("POST", "/integrity/attest", body, true, (c, t) =>
            {
                if (c == 200) PlayerPrefs.SetInt(AttestedPref, 1);
            });
#endif
            yield break;
        }

        /// <summary>Build the integrity payload bound to <paramref name="bind"/> (a challenge, ticket:seed, or claim:ticket).</summary>
        public static IEnumerator Prepare(SvAccounts acc, string bind, Action<SvIntegrityBody> done)
        {
            SvIntegrityBody body = null;
            if (!Available || acc == null || string.IsNullOrEmpty(bind))
            {
                done?.Invoke(null);
                yield break;
            }
#if UNITY_IOS && !UNITY_EDITOR
            string assertion = null;
            yield return Native("assert", bind, v => assertion = v);
            if (!string.IsNullOrEmpty(assertion) && !assertion.StartsWith("error:"))
            {
                body = new SvIntegrityBody { typ = "app_attest", keyId = CurrentKeyId(), assertion = assertion, challenge = bind };
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            string token = null;
            yield return Native("play", bind, v => token = v);
            if (!string.IsNullOrEmpty(token) && !token.StartsWith("error:"))
            {
                body = new SvIntegrityBody { typ = "play_integrity", token = token, nonce = bind, challenge = bind };
            }
#endif
            done?.Invoke(body);
        }

        public static IEnumerator ChallengeAndPrepare(SvAccounts acc, Action<SvIntegrityBody> done)
        {
            if (!Available || acc == null)
            {
                done?.Invoke(null);
                yield break;
            }
            string ch = null;
            yield return acc.Send("POST", "/integrity/challenge", "{}", true, (c, t) =>
            {
                if (c == 200 && !string.IsNullOrEmpty(t))
                {
                    try { ch = JsonUtility.FromJson<SvIntegrityChallenge>(t).challenge; } catch { }
                }
            });
            if (string.IsNullOrEmpty(ch)) { done?.Invoke(null); yield break; }
            SvIntegrityBody body = null;
            yield return Prepare(acc, ch, p => body = p);
            if (body != null) body.challenge = ch;
            done?.Invoke(body);
        }

        static IEnumerator Native(string kind, string arg, Action<string> done)
        {
            EnsureHost();
            if (_busy) { done?.Invoke("error:busy"); yield break; }
            _busy = true;
            _pending = null;
#if UNITY_IOS && !UNITY_EDITOR
            if (kind == "generate") SvAppAttestGenerateKey(Receiver, "OnNative");
            else if (kind == "attest") SvAppAttestAttest(arg ?? "", Receiver, "OnNative");
            else SvAppAttestAssert(arg ?? "", Receiver, "OnNative");
#elif UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = unity.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var helper = new AndroidJavaClass("com.swlm.cutline.SvPlayIntegrity"))
                {
                    helper.CallStatic("request", act, arg ?? "", Receiver, "OnNative");
                }
            }
            catch (Exception e)
            {
                _busy = false;
                done?.Invoke("error:" + e.Message);
                yield break;
            }
#else
            _busy = false;
            done?.Invoke("error:unavailable");
            yield break;
#endif
            float t = 0f;
            while (_pending == null && t < TimeoutSec)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            string result = _pending;
            _pending = null;
            _busy = false;
            done?.Invoke(result ?? "error:timeout");
        }

        internal static void Receive(string msg) { _pending = msg ?? ""; }
        /// <summary>sol-210: account deleted. The server removed this device's key row with the account, so the next account must attest again.</summary>
        public static void ForgetLocal() { PlayerPrefs.DeleteKey(AttestedPref); }

        static string CurrentKeyId()
        {
#if UNITY_IOS && !UNITY_EDITOR
            var buf = new byte[256];
            try
            {
                int n = SvAppAttestGetKeyId(buf, buf.Length);
                if (n <= 0) return "";
                return System.Text.Encoding.UTF8.GetString(buf, 0, n);
            }
            catch { return ""; }
#else
            return "";
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int SvAppAttestAvailable();
        [DllImport("__Internal")] static extern int SvAppAttestGetKeyId(byte[] buf, int buflen);
        [DllImport("__Internal")] static extern void SvAppAttestGenerateKey(string gameObject, string method);
        [DllImport("__Internal")] static extern void SvAppAttestAttest(string challenge, string gameObject, string method);
        [DllImport("__Internal")] static extern void SvAppAttestAssert(string bind, string gameObject, string method);
#endif

        sealed class Host : MonoBehaviour
        {
            public void OnNative(string msg) { Receive(msg); }
        }
    }
}
