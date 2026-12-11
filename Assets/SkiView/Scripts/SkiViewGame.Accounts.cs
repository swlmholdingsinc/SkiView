using SkiView.Accounts;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Hold item 11: score submission hooks. Called from the existing scoring points only:
    ///   slalom  sim.BeginPass() in FixedStep  -> AccountsSlalomBegin;  EndPass after sim.Finish -> AccountsSlalomEnd
    ///   trick   BeginTrickRound / RestartTrickPass(pass 1) -> AccountsTrickBegin;  FinishTrickPass (round over) -> AccountsTrickEnd
    ///   jump    BeginJumpRound -> AccountsJumpBegin;  RegisterJumpPass (third pass) -> AccountsJumpEnd
    /// Autopilot (at any moment), Challenge, Clinic, the tutorial, capture/debug URL options and a non-1 time scale make a run ineligible.
    /// </summary>
    public partial class SkiViewGame
    {
        // URL / command-line keys that change play (SkiViewArgs). Cosmetic keys are allowed; anything unknown counts as a test option.
        static readonly string[] AccountsCosmeticArgs = { "ui", "vol", "mute", "cam", "title", "tier", "quality", "preset", "refl", "music", "sfx", "hud", "fps", "dynres", "crest", "athlete", "skier", "lake", "trickski", "jumpski", "clean", "simlog", "jumplog" };

        static bool AccountsDebugArgs()
        {
            var s = SkiViewArgs.Summary();
            if (string.IsNullOrEmpty(s)) return false;
            foreach (var kv in s.Split(' '))
            {
                int e = kv.IndexOf('='); string k = e < 0 ? kv : kv.Substring(0, e);
                if (k.Length == 0 || k.StartsWith("utm_") || k == "fbclid" || k == "gclid" || k == "ref") continue;
                if (System.Array.IndexOf(AccountsCosmeticArgs, k) < 0) return true;
            }
            return false;
        }

        SvFlags AccountsFlags()
        {
            var ui = SkiView.UI.SkiViewUI.Instance;
            return new SvFlags
            {
                autopilot = autopilot,
                challenge = ChallengeActive,
                clinic = SkiViewClinic.Active,
                tutorial = ui != null && ui.TutorialRunning,
                debugArgs = AccountsDebugArgs(),
                timeScale = Mathf.Abs(timeScale - 1f) > 1e-3f,
            };
        }

        /// <summary>Every 60 Hz fixed step.</summary>
        void AccountsTick(float dt)
        {
            if (!Application.isPlaying) return;
            float x = sim != null ? sim.x : 0f, z = sim != null ? sim.z : 0f, th = sim != null ? sim.theta : 0f;
            if (mode == Mode.Jump || mode == Mode.Trick) { x = skierPos.x; z = skierPos.z; }
            SvRuns.Step(steerInput, th, x, z, autopilot);
            if (SvRuns.Active(SvRuns.Ev.Slalom) && (ChallengeActive || SkiViewClinic.Active)) SvRuns.Taint(f => { f.challenge |= ChallengeActive; f.clinic |= SkiViewClinic.Active; return f; });
        }

        void AccountsSlalomBegin()
        {
            SvRuns.Begin(SvRuns.Ev.Slalom, lakeId, new SvSetup { rope = sim.ropeIndex, mph = Mathf.RoundToInt(RunMph) }, AccountsFlags());
        }

        void AccountsSlalomEnd(SkierSim.PassResult res)
        {
            SvRuns.Finish(SvRuns.Ev.Slalom, new SvResult
            {
                rope = res.rope,
                buoys = res.buoys,
                mph = Mathf.RoundToInt(RunMph),
                clean = res.clean,
                entryGate = !sim.entryMissed,
            });
        }

        void AccountsTrickBegin()
        {
            SvRuns.Begin(SvRuns.Ev.Trick, lakeId, new SvSetup { kmh = trickBoatKmh, ropeM = trickRopeM }, AccountsFlags());
        }

        void AccountsTrickCredited(string key, bool repeat)
        {
            int idx = System.Array.IndexOf(System.Enum.GetNames(typeof(TrickCode)), key.StartsWith("R") ? key.Substring(1) : key);
            SvRuns.Mark(SvRunLog.EvtTrick, (key.StartsWith("R") ? 1000 : 0) + idx + (repeat ? 2000 : 0));
        }

        static string[] TrickKeys(System.Collections.Generic.List<string> seq)
        {
            // trickSeq entries are "S(40)", "RB(60)", "B(RPT)": the credited key is everything before '('
            var a = new string[seq.Count];
            for (int i = 0; i < seq.Count; i++) { string s = seq[i]; int p = s.IndexOf('('); a[i] = p >= 0 ? s.Substring(0, p) : s; }
            return a;
        }

        void AccountsTrickEnd(bool fell)
        {
            if (fell) SvRuns.Mark(SvRunLog.EvtFall, trickPass);
            SvRuns.Finish(SvRuns.Ev.Trick, new SvResult
            {
                points = trickScore,
                pass1 = TrickKeys(trickSeq1),
                pass2 = TrickKeys(trickSeq2),
                kmh = trickBoatKmh,
                ropeM = trickRopeM,
            });
        }

        void AccountsJumpBegin()
        {
            SvRuns.Begin(SvRuns.Ev.Jump, lakeId, new SvSetup { kmh = jumpBoatKmh, rampM = rampHeight }, AccountsFlags());
        }

        void AccountsJumpPass(string kind, float dist)
        {
            SvRuns.Mark(SvRunLog.EvtPass, kind == "SCORED" ? Mathf.RoundToInt(dist * 10f) : kind == "FALL" ? -1 : -2);
        }

        void AccountsJumpEnd()
        {
            var passes = new SvJumpPass[JumpPassCount];
            for (int i = 0; i < JumpPassCount; i++)
                passes[i] = new SvJumpPass { kind = jumpRound[i].kind, dist = jumpRound[i].kind == "SCORED" ? Mathf.Round(jumpRound[i].dist * 10f) / 10f : 0f };
            SvRuns.Finish(SvRuns.Ev.Jump, new SvResult
            {
                bestM = Mathf.Round(JumpBest * 10f) / 10f,
                passes = passes,
                kmh = jumpBoatKmh,
                rampM = rampHeight,
            });
        }
    }
}
