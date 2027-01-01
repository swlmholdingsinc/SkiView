#if SKIVIEW_INSTANT_RESTART
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using SkiView.InstantRestart;

namespace SkiView.UI
{
    /// <summary>Wave 4 U1 Results CTA row + post-fall quick bar (SKIVIEW_INSTANT_RESTART). New SkiViewUI partial, no hook line in any
    /// r12 file: driven each LateUpdate by SkiInstantRestart. The row is built once, inserted where the r12 action row sits, and the
    /// r12 row is hidden only while a spec-04 scenario owns the plate (Challenge ladder / Clinic / tutorial keep the r12 buttons).
    /// Buttons are focusable = false and keys are read once here, so a press can never fire twice. Hide is instant (DisplayStyle.None).</summary>
    public partial class SkiViewUI
    {
        VisualElement irRow, irAct, irBar; Button irP, irS, irB1, irB2;
        Label irPL, irPS, irPG, irSL, irSS, irSG, irB1L, irB1G, irB2L, irB2G;
        IrGameSnap irSnap; IrState irSt; IrFade irFade;
        IrScenario irSc; IrBar irBarKind; IrDevice irDev = IrDevice.Touch;
        IrAction irPA, irSA, irB1A, irB2A;
        bool irHidAct, irRowLive, irBarLive; float irRowT, irBarT; int irAq = -1, irStartRope = -1; byte irPrevMode = 255;
        int irKey = int.MinValue, irBarKey = int.MinValue;   // label cache keys (relabel only on change)

        internal bool IrAttached => irRow != null && irRow.panel != null && irBar != null && irBar.panel != null;
        bool IrResultsShown => results != null && results.panel != null && results.style.display.value == DisplayStyle.Flex;

        static Label IrLab(VisualElement p, string cls, float size)
        {
            var l = new Label(""); if (cls != null) l.AddToClassList(cls); l.pickingMode = PickingMode.Ignore; l.style.fontSize = size;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0; p.Add(l); return l;
        }
        static Button IrBtn(VisualElement parent, bool primary, System.Action onClick, out Label main, out Label sub, out Label glyph)
        {
            var b = new Button(onClick) { focusable = false }; b.AddToClassList("sv-btn"); if (primary) b.AddToClassList("sv-btn--primary");
            b.style.flexGrow = 1; b.style.flexBasis = 0; b.style.flexDirection = FlexDirection.Row; b.style.alignItems = Align.Center; b.style.justifyContent = Justify.Center;
            b.style.marginLeft = b.style.marginRight = 6;
            var col = new VisualElement { pickingMode = PickingMode.Ignore }; col.style.alignItems = Align.Center; b.Add(col);
            main = IrLab(col, "t-label", 26f); main.style.unityFontStyleAndWeight = FontStyle.Bold;
            sub = IrLab(col, "t-caption", 18f);
            glyph = IrLab(b, "t-micro", 16f); glyph.style.marginLeft = 12; glyph.style.paddingLeft = glyph.style.paddingRight = 6;
            glyph.style.borderTopWidth = glyph.style.borderBottomWidth = glyph.style.borderLeftWidth = glyph.style.borderRightWidth = 1;
            glyph.style.borderTopLeftRadius = glyph.style.borderTopRightRadius = glyph.style.borderBottomLeftRadius = glyph.style.borderBottomRightRadius = 4;
            parent.Add(b); return b;
        }

        /// <summary>Cold: build the CTA row (inside the Results plate) and the quick bar (bottom-right of the HUD safe box). False = UI not ready.</summary>
        internal bool IrAttach()
        {
            if (results == null || root == null) return false;
            var act = results.Q(className: "sv-results19__act"); if (act == null) return false;
            var hud = root.Q(className: "sv-hud"); var safe = hud != null ? hud.Q(className: "sv-safe") : null; if (safe == null) return false;
            irRow?.RemoveFromHierarchy(); irBar?.RemoveFromHierarchy();
            irAct = act; irHidAct = false; irRowLive = false; irBarLive = false; irKey = irBarKey = int.MinValue; irFade.Hide(); irAq = -1;
            irRow = new VisualElement { name = "ir-row" }; irRow.AddToClassList("sv-results19__act"); irRow.style.flexDirection = FlexDirection.Row;
            results.Insert(results.IndexOf(act), irRow);
            irP = IrBtn(irRow, true, () => IrDo(irPA), out irPL, out irPS, out irPG);
            irS = IrBtn(irRow, false, () => IrDo(irSA), out irSL, out irSS, out irSG);
            irRow.style.display = DisplayStyle.None;
            irBar = new VisualElement { name = "ir-bar", pickingMode = PickingMode.Ignore }; var s = irBar.style;
            s.position = Position.Absolute; s.right = 32; s.bottom = 132; s.flexDirection = FlexDirection.Row; s.display = DisplayStyle.None; s.opacity = 0f;
            safe.Add(irBar);   // appended last: above the HUD, inside the notch-safe box
            irB1 = IrBtn(irBar, true, () => IrDo(irB1A), out irB1L, out _, out irB1G);
            irB2 = IrBtn(irBar, false, () => IrDo(irB2A), out irB2L, out _, out irB2G);
            Debug.Log("[SkiView] instant restart: attached (CTA row in .sv-results19, quick bar bottom-right of .sv-safe)");
            return true;
        }

        static void IrShow(VisualElement e, bool on) { var d = on ? DisplayStyle.Flex : DisplayStyle.None; if (e.style.display.value != d || e.style.display.keyword != StyleKeyword.Undefined) e.style.display = d; }

        /// <summary>Per frame (hot, 0 B steady state): read state, run the latency clock, show / hide row and bar, map keys.</summary>
        internal void IrFrame(SkiViewGame g, in IrKeys k, bool touchBegan, bool keyDown, bool padDown, float dt, bool capture)
        {
            g.IrRead(ref irSnap);
            if (irSnap.mode == IrRules.ModePass && irPrevMode != IrRules.ModePass && irSnap.passes == 0 && !irSnap.jump && !irSnap.trick) irStartRope = irSnap.ropeIndex;
            irPrevMode = irSnap.mode;
            bool menu = MenuOpen, shown = IrResultsShown;
            irSt.disc = irSnap.trick ? IrDiscipline.Trick : irSnap.jump ? IrDiscipline.Jump : IrDiscipline.Slalom;
            irSt.resultsOpen = shown; irSt.fallen = irSnap.mode == IrRules.ModeFallen; irSt.lastClean = irSnap.lastClean;
            irSt.challenge = irSnap.challenge; irSt.clinic = SkiViewClinic.Active; irSt.tutorial = tutStep >= 0; irSt.menu = menu; irSt.capture = capture;
            irSt.dailyUsed = IrContext.DailyAttemptUsed; irSt.ropeChoiceOpen = irSnap.ropeChoiceOpen; irSt.jumpResultsOpen = irSnap.jumpResultsOpen;
            irSt.lastRope = irSnap.lastRope; irSt.jumpPassCount = irSnap.jumpPassCount; irSt.jumpPasses = SkiViewGame.JUMP_PASSES;
            irDev = IrRules.Device(irDev, touchBegan, keyDown, padDown);

            if (SkiInstantRestart.Latency.Tick(SkiInstantRestart.Now, Time.frameCount, !irSnap.camSnapPending, IrRules.Controllable(irSnap.mode, menu, shown)))
                SkiInstantRestart.LogLast();

            // Results CTA row
            irSc = shown ? IrRules.Classify(in irSt) : IrScenario.None;
            if (shown && irSc != IrScenario.None)
            {
                if (!irRowLive) { irRowLive = true; irRowT = 0f; IrShow(irRow, true); }
                else irRowT += dt;
                if (!irHidAct) { irAct.style.display = DisplayStyle.None; irHidAct = true; }
                int key = (int)irSc | irSt.lastRope << 4 | (irStartRope + 1) << 8 | irSnap.jumpPassCount << 12 | (int)irDev << 16;
                if (key != irKey) { irKey = key; IrLabelRow(); }
            }
            else
            {
                if (irRowLive) { irRowLive = false; IrShow(irRow, false); }
                if (irHidAct && shown) { irAct.style.display = StyleKeyword.Null; irHidAct = false; }   // r12 owns the plate (Challenge / Clinic / tutorial)
            }

            // Post-fall quick bar
            IrBar bar = IrRules.Bar(in irSt);
            if (bar != IrBar.None)
            {
                if (!irBarLive) { irBarLive = true; irBarT = 0f; irFade.Show(SkiViewGame.ReducedMotion); IrShow(irBar, true); }
                else irBarT += dt;
                int key = (int)bar | irSnap.jumpPassCount << 4 | (int)irDev << 8;
                if (key != irBarKey) { irBarKey = key; IrLabelBar(bar); }
            }
            else if (irBarLive) { irBarLive = false; irFade.Hide(); IrShow(irBar, false); }
            irBarKind = bar;
            irFade.Tick(dt, SkiViewGame.ReducedMotion);
            int aq = irFade.AlphaQ; if (aq != irAq) { irAq = aq; irBar.style.opacity = aq / 32f; }

            bool guardOk = irRowLive ? irRowT >= IrRules.InputGuardS : irBarLive && irBarT >= IrRules.InputGuardS;
            if (menu || !k.Any) return;
            IrAction a = IrRules.Resolve(irRowLive ? irSc : IrScenario.None, irRowLive, irBarKind, guardOk, in k);
            if (a != IrAction.None) IrDo(a);
        }

        void IrLabelRow()
        {
            irPA = IrRules.Primary(irSc); irSA = IrRules.Secondary(irSc);
            int start = irSnap.jump ? -1 : IrRules.StartRope(irStartRope, SkiViewGame.SetupRope);
            IrSet(irPL, irPS, irPG, irPA, true, start); IrSet(irSL, irSS, irSG, irSA, false, start);
        }
        void IrSet(Label main, Label sub, Label glyph, IrAction a, bool primary, int start)
        {
            main.text = IrText.Label(a);
            string s = IrText.Sub(a, irSnap.lastRope, start, irSnap.jumpPassCount, SkiViewGame.JUMP_PASSES);
            if (sub != null) { sub.text = s ?? ""; sub.style.display = s == null ? DisplayStyle.None : DisplayStyle.Flex; }
            string gl = IrText.Glyph(irDev, primary);
            glyph.text = gl ?? ""; glyph.style.display = gl == null ? DisplayStyle.None : DisplayStyle.Flex;
        }
        void IrLabelBar(IrBar bar)
        {
            if (bar == IrBar.SlalomRetry)
            {
                irB1A = IrAction.RetryPass; irB2A = IrAction.None;
                irB1L.text = IrText.Label(IrAction.RetryPass); irB1G.text = IrText.PillGlyph;
                irB1G.style.display = irDev == IrDevice.Touch ? DisplayStyle.None : DisplayStyle.Flex; irB2.style.display = DisplayStyle.None;
                return;
            }
            irB1A = IrAction.NextJump; irB2A = IrAction.RestartRound;
            irB1L.text = IrText.Label(IrAction.NextJump) + " \u00B7 " + IrText.Sub(IrAction.NextJump, 0, -1, irSnap.jumpPassCount, SkiViewGame.JUMP_PASSES);
            irB2L.text = IrText.Label(IrAction.RestartRound);
            string g1 = IrText.Glyph(irDev, true), g2 = IrText.Glyph(irDev, false);
            irB1G.text = g1 ?? ""; irB1G.style.display = g1 == null ? DisplayStyle.None : DisplayStyle.Flex;
            irB2G.text = g2 ?? ""; irB2G.style.display = g2 == null ? DisplayStyle.None : DisplayStyle.Flex;
            irB2.style.display = DisplayStyle.Flex;
        }

        /// <summary>Cold (one press). Dismiss first (0 tween), then the r12 action, timestamps around each step for Mateo.</summary>
        void IrDo(IrAction a)
        {
            if (a == IrAction.None || game == null) return;
            var lat = SkiInstantRestart.Latency;
            bool measure = a == IrAction.RetryPass || a == IrAction.RestartRound || a == IrAction.NextJump || a == IrAction.RetryRound;
            if (measure) lat.Begin(a, SkiInstantRestart.Now, Time.frameCount);
            bool jump = irSnap.jump, trick = irSnap.trick;
            if (results != null) results.style.display = DisplayStyle.None;
            irRowLive = false; IrShow(irRow, false); irBarLive = false; irFade.Hide(); IrShow(irBar, false); irAq = -1;
            if (measure) lat.Dismissed(SkiInstantRestart.Now, Time.frameCount);
            switch (a)
            {
                case IrAction.NextPass: game.NextPassFromResults(); break;
                case IrAction.RetryPass: if (irSnap.challenge) game.ChallengeNextOrRetry(false); else game.IrRetryPass(irSnap.lastRope); break;
                case IrAction.RestartRound: game.IrRestartRound(jump ? -1 : IrRules.StartRope(irStartRope, SkiViewGame.SetupRope)); break;
                case IrAction.NextJump: if (!game.IrNextJump()) lat.Cancel(); break;
                case IrAction.RetryRound:
                    if (jump) { results.RemoveFromClassList("sv-results19--jump"); game.BeginJumpRound(); }
                    else if (trick) { results.RemoveFromClassList("sv-results19--trick"); game.BeginTrickRound(); }
                    else lat.Cancel();
                    break;
                case IrAction.ChangeLake:
                    if (jump) { results.RemoveFromClassList("sv-results19--jump"); game.CloseJumpResults(); }
                    else if (trick) { results.RemoveFromClassList("sv-results19--trick"); game.CloseTrickResults(); }
                    OpenLakes(); break;
                case IrAction.PracticeRun: IrContext.OnPracticeRun?.Invoke(); break;
                case IrAction.Standings: IrContext.OnStandings?.Invoke(); break;
            }
            if (measure) lat.ResetDone(SkiInstantRestart.Now, Time.frameCount);
            Debug.Log("[SkiView] instant restart: " + IrText.Label(a));
        }
    }

    /// <summary>Self-booting driver (RuntimeInitializeOnLoadMethod AfterSceneLoad, DontDestroyOnLoad, after the game and UI updates).
    /// Runtime switch when compiled in: env SKIVIEW_INSTANT_RESTART, then ?irestart= (last wins), default on. ?irlog=0 silences the
    /// one-line-per-restart latency log. Reads legacy Input Manager keys only (r12 activeInputHandler 0).</summary>
    [DefaultExecutionOrder(10050)]
    public sealed class SkiInstantRestart : MonoBehaviour
    {
        public static bool Enabled, LogLatency = true; static bool parsed, capture; static SkiInstantRestart inst;
        public static readonly IrLatency Latency = new IrLatency();
        internal static double Now => Time.realtimeSinceStartupAsDouble;
        SkiViewGame game; int seekT, attachT; IrKeys keys;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!parsed)
            {
                parsed = true;
                Enabled = IrFlag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_INSTANT_RESTART"), SkiViewArgs.Get("irestart"));
                LogLatency = SkiViewArgs.Get("irlog") != "0";
                capture = SkiViewArgs.Get("clean") != null || SkiViewArgs.Get("title") == "0";
                Debug.Log("[SkiView] instant restart " + (Enabled ? (capture ? "on (capture: suppressed)" : "on") : "off (?irestart=0 / SKIVIEW_INSTANT_RESTART=0)"));
            }
            if (!Enabled || inst != null) return;
            var go = new GameObject("SkiInstantRestart"); DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiInstantRestart>();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (inst != null) { inst.game = null; Latency.Cancel(); } }
        void OnDestroy() { if (inst == this) inst = null; SceneManager.sceneLoaded -= OnScene; }

        void LateUpdate()
        {
            if (game == null && !Seek()) return;
            var ui = SkiViewUI.Instance; if (ui == null) return;
            if (!ui.IrAttached) { if (--attachT > 0) return; attachT = 30; if (!ui.IrAttach()) return; }
            keys.enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            keys.r = Input.GetKeyDown(KeyCode.R); keys.y = Input.GetKeyDown(KeyCode.Y);
            keys.padA = Input.GetKeyDown(KeyCode.JoystickButton0); keys.padX = Input.GetKeyDown(KeyCode.JoystickButton2); keys.padY = Input.GetKeyDown(KeyCode.JoystickButton3);
            bool touch = false; for (int i = 0; i < Input.touchCount; i++) if (Input.GetTouch(i).phase == TouchPhase.Began) { touch = true; break; }
            ui.IrFrame(game, in keys, touch, keys.enter || keys.r || keys.y, keys.padA || keys.padX || keys.padY, Time.unscaledDeltaTime, capture);
        }

        bool Seek()
        {
            if (--seekT > 0) return false;
            seekT = 30; game = FindFirstObjectByType<SkiViewGame>();
            return game != null;
        }

        /// <summary>Cold: one log line per completed restart measurement (Mateo greps "instant restart latency").</summary>
        internal static void LogLast()
        {
            if (!LogLatency) return;
            var l = Latency; int b = l.Bottleneck();
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[SkiView] instant restart latency {0}: total {1:0.000} s ({2} frames) | dismiss {3:0.000} reset {4:0.000} camera {5:0.000} control {6:0.000} | median {7:0.000} p95 {8:0.000} n={9} over1s={10} | {11}",
                IrText.Label(l.Action), l.LastTotal, l.LastFrames, l.Last[0], l.Last[1], l.Last[2], l.Last[3], l.Median, l.P95, l.Count, l.OverBudget,
                l.LastTotal < IrLatency.TotalBudget ? "within 0.95 s budget" : "OVER BUDGET, bottleneck " + IrLatency.PhaseName[b]));
        }
    }
}
#endif
