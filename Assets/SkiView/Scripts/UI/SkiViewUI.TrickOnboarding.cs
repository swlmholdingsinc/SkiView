#if SKIVIEW_TRICK_ONBOARDING
using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.UI
{
    /// <summary>W3-03 first-time Tricks micro-tutorial (SKIVIEW_TRICK_ONBOARDING compile define; runtime ?tricktut=0|1|2 / env SKIVIEW_TRICK_ONBOARDING,
    /// default on when compiled). Reuses the legacy tutorial card (tutCard, sv-tut19, PickingMode.Ignore on every child): this file creates no
    /// VisualElement and takes no input, so it never blocks controls. One hook in SkiViewUI.P19.cs (top of TickTutorial, which both the legacy
    /// Tick19 and HUD v2 TickHudV2 call every frame) and two in SkiViewLoadingUI.cs. The state machine is SkiTrickOnboardingCore.cs.
    /// Per frame: one struct of game reads, TrickOnboarding.Tick, and new TrickLog entries (index loop, no enumerator): 0 B steady state.
    /// The card is written only when TrickOnboarding.Version changes (3 times per tutorial). It only reads game state; it never writes it.</summary>
    public partial class SkiViewUI
    {
        sealed class TrickTutPrefsUnity : ITrickTutPrefs
        {
            public int GetInt(string key, int def) { return PlayerPrefs.GetInt(key, def); }
            public void SetInt(string key, int v) { PlayerPrefs.SetInt(key, v); }
            public void Save() { PlayerPrefs.Save(); }
        }

        static int trickTutMode = -1;
        public static int TrickTutMode
        {
            get
            {
                if (trickTutMode < 0) trickTutMode = TrickOnboardingFlag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_TRICK_ONBOARDING"), SkiViewArgs.Get("tricktut"));
                return trickTutMode;
            }
        }
        public static bool TrickTutOn { get { return TrickTutMode != TrickOnboardingFlag.Off; } }

        TrickOnboarding trickTut; int trickTutVer = -1; bool trickTutSuppressed;

        void InitTrickTut()
        {
            trickTut = new TrickOnboarding(); int mode = TrickTutMode;
            // same guards as the legacy tutorial start: no HUD, no ?at= capture run, no ?ui= preview (Replay mode ignores the last two)
            trickTutSuppressed = SkiViewGame.HudHidden || (mode != TrickOnboardingFlag.Replay && (SkiViewArgs.Has("at") || SkiViewArgs.Has("ui")));
            trickTut.Begin(new TrickTutPrefsUnity(), mode);
            Debug.Log(mode == TrickOnboardingFlag.Off ? "[SkiView] tricktut off" : "[SkiView] tricktut on");
        }

        /// <summary>Optional wiring point for a Pause / Controls "REPLAY TRICKS TUTORIAL" button: re-arms the 3 steps for the next Pass 1 (writes nothing).</summary>
        public void ReplayTrickTutorial()
        {
            if (TrickTutMode == TrickOnboardingFlag.Off) return;
            if (trickTut == null) InitTrickTut();
            trickTut.Begin(new TrickTutPrefsUnity(), TrickOnboardingFlag.Replay);
        }

        void TickTrickTut()
        {
            if (trickTut == null) InitTrickTut();
            var t = trickTut;
            if (t.State == TrickOnboarding.Off || game == null) return;
            if (!game.trickMode && !t.Visible) return;                  // every other mode: one branch, nothing else
            int n = game.TrickLog.Count;
            var f = new TrickTutFrame
            {
                trickMode = game.trickMode, phase = (byte)game.tphase, pass = game.trickPass, logCount = n,
                dt = t.Visible && !MenuOpen ? Time.unscaledDeltaTime : 0f,
                blocked = tutStep >= 0 || trickTutSuppressed,
            };
            t.Tick(in f);
            if (t.Visible) for (int i = t.LogSeen; i < n; i++) { var e = game.TrickLog[i]; t.OnEntry(i, e.code, e.credited, e.reverse, e.pass); }
            if (t.Version != trickTutVer) RenderTrickTut();
        }

        void RenderTrickTut()
        {
            var t = trickTut; trickTutVer = t.Version;
            if (tutCard == null) return;
            int dots = tutDots.childCount, s = t.Step;
            if (!t.Visible)
            {
                if (tutStep < 0) tutCard.style.display = DisplayStyle.None;   // never hide the legacy tutorial's card
                for (int i = 0; i < dots; i++) tutDots[i].style.display = StyleKeyword.Null;
                return;
            }
            tutCard.style.display = DisplayStyle.Flex;
            tutCrumb.text = TrickTutCopy.Crumb(s); tutTitle.text = TrickTutCopy.Title(s); tutText.text = TrickTutCopy.Body(s, Application.isMobilePlatform);
            tutKeys.Clear(); tutProg.text = "";
            for (int i = 0; i < dots; i++)
            {
                var d = tutDots[i];
                if (i < TrickTutCopy.Steps) d.style.display = StyleKeyword.Null; else d.style.display = DisplayStyle.None;
                d.EnableInClassList("sv-tut19__dot--on", i == s); d.EnableInClassList("sv-tut19__dot--done", i < s);
            }
        }
    }
}
#endif
