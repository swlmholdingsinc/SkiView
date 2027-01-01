using System.Collections;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// Network half of the 13+ record for accounts that exist already (Spencer review G1-G3). Hooked into SvAccounts.Send (see DIEGO-APPLY.md).
    ///   Co(): sends "POST /me/age13" {age13:true, ver} once per sign-in (idempotent on the server) before the first guarded request.
    ///   OnRefused(): the guard refused a request with age_required -> show the 13+ dialog; on confirm, record it.
    /// Runs on a button press or a run end, never per frame.
    /// </summary>
    public static class SvAgeRecord
    {
        public static IEnumerator Co(SvAccounts acc)
        {
            if (SvAgeGate.Recording) { while (SvAgeGate.Recording) yield return null; yield break; }
            SvAgeGate.BeginRecord(); long code = 0;
            yield return acc.Send("POST", "/me/age13", JsonUtility.ToJson(new SvLbAge13Req { age13 = true, ver = SvAgeGate.Version }), true, (c, t) => code = c);
            SvAgeGate.EndRecord(code == 200 || code == 204, Time.realtimeSinceStartup);
        }

        public static void OnRefused(string refusalJson)
        {
            SvAgeGate.OnRefused(refusalJson, Time.realtimeSinceStartup, () =>
            {
                var a = SvAccounts.Instance; if (a != null && a.SignedIn) a.StartCoroutine(Co(a));
            });
        }
    }
}
