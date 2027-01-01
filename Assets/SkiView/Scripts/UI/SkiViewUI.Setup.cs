using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.UI
{
    /// <summary>Run Setup: T28 ski picker (slalom); T31 Jump speed/ramp/rope note; Tricks speed/rope.</summary>
    public partial class SkiViewUI
    {
        VisualElement runSetup, runSetupBody; int suSki, suBind, suRope, suMph, suTrickKmh, suTrickRope, suJumpKmh, suJumpRamp, suAthlete, suTrickSki, suTrickBind, suJumpSki, suLake;
        /// <summary>skis-runsetup: a run started from Run Setup on another lake (0 none, 1 slalom, 2 tricks, 3 jump) - started once the lake has loaded.</summary>
        static int pendingStartMode;

        void BuildRunSetup()
        {
            runSetup = Menu(out var safe, "STEP 1 OF 3", "RUN SETUP", NavBack);
            var body = El("sv-body", safe);
            var plate = El("sv-plate sv-plate--card sv-panel", body); El("sv-strip", plate);
            var sv = MenuScroll(); sv.style.flexGrow = 1; plate.Add(sv); runSetupBody = sv.contentContainer;
        }

        static string RopeLen(int i)
        {
            float m = SkierSim.ROPE_M[i];
            return Kmh ? $"{m:0.00} M" : $"{m * 3.2808f:0.0} FT";
        }

        void OpenRunSetup()
        {
            if (runSetup == null) BuildRunSetup();
            suSki = SkiViewGame.SetupSki; suBind = SkiViewGame.SetupBinding; suRope = SkiViewGame.SetupRope; suMph = SkiViewGame.SetupMph;
            suTrickKmh = SkiViewGame.SetupTrickKmhIdx; suTrickRope = SkiViewGame.SetupTrickRopeIdx;
            suJumpKmh = SkiViewGame.SetupJumpKmhIdx; suJumpRamp = SkiViewGame.SetupJumpRampIdx;
            suAthlete = Mathf.Clamp(game != null ? game.AthleteIdx : UnityEngine.PlayerPrefs.GetInt("SkiView_AthleteIdx", 0), 0, 3);
            suTrickSki = SkiViewGame.SetupTrickSki; suTrickBind = SkiViewGame.SetupTrickBind; suJumpSki = SkiViewGame.SetupJumpSki;
            suLake = Mathf.Max(0, System.Array.FindIndex(LAKES, l => l.id == game?.lakeId));
            if (panelJump && !LAKES[suLake].jump) suLake = Mathf.Max(0, System.Array.FindIndex(LAKES, l => l.jump));
            bool fem = SkiViewGame.Athletes[suAthlete].female;
            var keep = panelBody; panelBody = runSetupBody; panelBody.Clear();
            if (panelTricks)
            {
                runSetup.Query(className: "sv-plate").First()?.AddToClassList("sv-panel--trick");
                AthleteSeg();
                LakeRow();
                GearPicker("Your trick ski", "Finless 42\" twin tip · pick a design", SkiViewGame.TRICK_SKI_NAMES, "trick", suTrickSki, k => { suTrickSki = k; SkiViewGame.SaveTrickSkiSetup(suTrickSki, suTrickBind); },
                    () => SkiViewGame.TRICK_SKI_NAMES[suTrickSki] + " · " + SkiViewGame.TRICK_BIND_NAMES[suTrickBind]);
                Seg(Row("BINDING", "REAR TOE STRAP FOR TOE-HOLD PASSES · OR DOUBLE BOOT"), SkiViewGame.TRICK_BIND_NAMES, suTrickBind, k => { suTrickBind = k; SkiViewGame.SaveTrickSkiSetup(suTrickSki, suTrickBind); });
                Seg(Row("BOAT SPEED", "CONSTANT FOR BOTH PASSES · IWWF SKIER-CHOSEN · DEF 31"), SkiViewGame.TRICK_KMH_LABEL, suTrickKmh, k => suTrickKmh = k);
                Seg(Row("ROPE LENGTH", "PICK YOUR LINE LENGTH FOR BOTH 20-SECOND PASSES"), SkiViewGame.TRICK_ROPE_LABEL, suTrickRope, k => suTrickRope = k);
                var ptsRow = El("srow", panelBody);
                Lb("POINT VALUES", "t-micro", ptsRow);
                Lb("S40 · TO200 · TWB150 · BFL500 · FFL800", "sv-pts-chip", ptsRow);
            }
            else if (panelJump)
            {
                AthleteSeg();
                Lb("JUMP ROUND", "t-label", panelBody);
                Lb("3 passes · longest jump counts · helmet on · two skis · key B cycles jumpers", "t-caption", panelBody);
                LakeRow();
                GearPicker("Your jump skis", "88\" pair · pick a design", SkiViewGame.JUMP_SKI_NAMES, "jump", suJumpSki, k => { suJumpSki = k; SkiViewGame.SaveJumpSki(suJumpSki); },
                    () => SkiViewGame.JUMP_SKI_NAMES[suJumpSki] + " · pair · horseshoe boots");
                int kMax = SkiViewGame.DivisionMaxKmhIdx(fem), rMax = SkiViewGame.DivisionMaxRampIdx(fem);
                suJumpKmh = Mathf.Min(suJumpKmh, kMax); suJumpRamp = Mathf.Min(suJumpRamp, rMax);
                var sr = Row("BOAT SPEED", fem ? "OPEN WOMEN · UP TO 54 km/h" : "OPEN MEN · UP TO 57.9 km/h");
                SegLimited(sr, SkiViewGame.JUMP_KMH_LABEL, suJumpKmh, k => suJumpKmh = k, i => i <= kMax); sr.AddToClassList("srow--wrap");
                SegLimited(Row("RAMP HEIGHT", fem ? "OPEN WOMEN · UP TO 1.65 m" : "OPEN MEN · UP TO 1.80 m"), SkiViewGame.JUMP_RAMP_LABEL, suJumpRamp, k => suJumpRamp = k, i => i <= rMax);
                var rk = Row("RANKING", "TOP 10 COUNTS JUMPS AT THE DIVISION TOP SETUP");
                Lb($"OPEN MEN {SkiViewGame.JUMP_KMH_CAP_OPEN_MEN:0.0} km/h · {SkiViewGame.JUMP_RAMP_CAP_OPEN_MEN:0.00} m  ·  OPEN WOMEN {SkiViewGame.JUMP_KMH_CAP_OPEN_WOMEN:0} km/h · {SkiViewGame.JUMP_RAMP_CAP_OPEN_WOMEN:0.00} m", "sv-pts-chip", rk);
                var rope = Row("ROPE", "FIXED FOR JUMP · IWWF / AWSA REGULATION");
                Lb("23.0 m", "t-label", rope);
                Lb("Pylon to handle · including bridle", "t-caption", rope);
            }
            else
            {
                AthleteSeg();
                LakeRow();
                SkiPicker();
                var labels = new string[SkiViewGame.SETUP_ROPES];
                for (int i = 0; i < labels.Length; i++) labels[i] = SkierSim.ROPE_LABEL[i] + "\n" + RopeLen(i);
                var rr = Row("STARTING ROPE", "PROGRESSION SHORTENS THE ROPE FROM HERE AFTER EACH FULL PASS");
                Seg(rr, labels, suRope, k => suRope = k); rr.AddToClassList("srow--wrap");
                Seg(Row("BOAT SPEED", "34 OR 36 MPH · FIXED FOR THE RUN · DEFAULT " + (fem ? "34 OPEN WOMEN" : "36 OPEN MEN")),
                    new[] { SpeedMph(34f).ToUpperInvariant(), SpeedMph(36f).ToUpperInvariant() }, suMph == 36 ? 1 : 0, k => suMph = k == 1 ? 36 : 34);
                var ch = Row("CHALLENGE", "LOCKED · SAME FOR EVERYONE · NOT EDITABLE");
                var chip = Lb("43 OFF · " + SpeedMph(36f).ToUpperInvariant() + " · NO ASSIST", "sv-pts-chip", ch); chip.SetEnabled(false);
            }
            var act = El("srow srow--setup-act", panelBody);
            // b10.27 T24 D1: phone Done/Choose lake ≥144 (sv-btn--start-tall under .sv-phone)
            Btn("ALL LAKES", "sv-btn sv-btn--start-tall", act, () => { Save(); lakesFromSetup = true; lakesFromEvent = false; Open(lakes); });
            Btn("START", "sv-btn sv-btn--primary sv-btn--start-tall", act, () => {
                Save();
                string lid = LAKES[Mathf.Clamp(suLake, 0, LAKES.Length - 1)].id;
                if (game != null && lid != game.lakeId)
                {   // skis-runsetup: other lake picked here - load it, then start this run (RunPendingStart, Title.cs)
                    pendingStartMode = panelTricks ? 2 : panelJump ? 3 : 1; titleReturn = false; Select(lid); return;
                }
                game?.ApplySetup();
                if (panelTricks) game?.BeginTrickRound();
                else if (panelJump) game?.BeginJumpRound();
                titleReturn = false; CloseMenus();
            }, "play");
            panelBody = keep;
            Open(runSetup);
        }

        /// <summary>Public for ?ui=setup deep link / capture.</summary>
        public void OpenSetupCapture() { panelTricks = false; panelJump = false; OpenRunSetup(); }
        /// <summary>Public for Jump Phase A / T31 setup capture.</summary>
        public void OpenJumpSetupCapture() { panelTricks = false; panelJump = true; OpenRunSetup(); }
        public void OpenTricksSetupCapture() { panelTricks = true; panelJump = false; OpenRunSetup(); }

        int suVest;
        void VestSeg()
        {
            suVest = SkiViewGame.SetupVest;
            Seg(Row("VEST", "ATHLETE COLOUR, OR A PLAIN COMPETITION VEST"), SkiViewGame.VEST_NAMES, suVest, k =>
            {
                suVest = k; SkiViewGame.SaveVestChoice(k); game?.SetAthlete(suAthlete);
            });
        }

        void AthleteSeg()
        {
            var labels = new string[SkiViewGame.Athletes.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                var a = SkiViewGame.Athletes[i];
                labels[i] = a.name + (a.female ? " · F" : " · M");
            }
            VestSeg();
            Seg(Row("SKIER", "MEN'S & WOMEN'S TOUR · DIVISION SETS SPEED / RAMP LIMITS"), labels, suAthlete, k =>
            {
                bool was = SkiViewGame.Athletes[suAthlete].female; suAthlete = k; game?.SetAthlete(k);
                bool fem = SkiViewGame.Athletes[k].female;
                if (fem == was) return;
                if (!panelTricks && !panelJump) suMph = SkiViewGame.DivisionSlalomMph(fem);   // slalom default follows the division
                Save(); root.schedule.Execute(OpenRunSetup).StartingIn(1);                  // redraw division limits / defaults
            });
        }

        /// <summary>skis-runsetup: inline lake chooser (all 10 lakes; lakes with no jump course are greyed out for jump).</summary>
        void LakeRow()
        {
            var labels = new string[LAKES.Length];
            for (int i = 0; i < labels.Length; i++) labels[i] = Title(LAKES[i].name);
#if SKIVIEW_NEW_LAKES
            var r = Row("LAKE", SkiNewLakes.SetupHint(LAKES.Length, panelJump));   // new lakes: same caption, count from LAKES (13)
#else
            var r = Row("LAKE", panelJump ? "10 LAKES · GREY = NO JUMP COURSE · ALL LAKES FOR DETAILS" : "10 LAKES · ALL LAKES FOR DETAILS");
#endif
            SegLimited(r, labels, suLake, k => { suLake = k; ShowTimeOfDayRow(); }, i => !panelJump || LAKES[i].jump); r.AddToClassList("srow--wrap"); TimeOfDayRow();
        }

        /// <summary>Seg with some items disabled (division limits, jump-only lakes).</summary>
        void SegLimited(VisualElement row, string[] items, int on, System.Action<int> pick, System.Func<int, bool> allowed)
        {
            var s = El("sv-seg", row); var bs = new System.Collections.Generic.List<Button>();
            for (int i = 0; i < items.Length; i++)
            {
                int k = i; var b = new Button(() => { for (int j = 0; j < bs.Count; j++) bs[j].EnableInClassList("sv-seg__item--on", j == k); pick(k); }) { text = items[i] };
                b.AddToClassList("sv-seg__item"); if (i == on) b.AddToClassList("sv-seg__item--on");
                if (!allowed(i)) { b.SetEnabled(false); b.style.opacity = 0.35f; }
                s.Add(b); bs.Add(b);
            }
        }

        /// <summary>skis-runsetup: trick / jump ski picker - same layout as the slalom picker, rendered 3/4 previews (SkiViewUI/Skis/{kind}_N, {kind}_thumb_N).</summary>
        void GearPicker(string title, string sub, string[] names, string kind, int sel, System.Action<int> pick, System.Func<string> caption)
        {
            var blk = El("sv-skipick", panelBody); blk.focusable = true;
            Lb("GEAR", "t-micro sv-skipick__kick", blk);
            Lb(title, "t-label sv-skipick__title", blk);
            Lb(sub, "t-caption", blk);
            var body = El("sv-skipick__body", blk);
            var list = El("sv-skipick__list", body);
            var hero = El("sv-skipick__hero", body);
            var hn = Lb("", "sv-skipick__name", hero);
            var img = El("sv-skipick__img", hero);
            var cap = Lb("", "t-caption sv-skipick__cap", hero);
            var items = new System.Collections.Generic.List<VisualElement>();
            int cur = sel;
            void Show()
            {
                var tex = Resources.Load<Texture2D>("SkiViewUI/Skis/" + kind + "_" + cur);
                img.style.backgroundImage = tex != null ? new StyleBackground(tex) : new StyleBackground();
                hn.text = names[cur]; cap.text = caption();
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].EnableInClassList("sv-skipick__it--on", i == cur);
                    var eq = items[i].Q<Label>("eq"); if (eq != null) eq.style.display = i == cur ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                var it = new Button(() => { cur = k; pick(k); Show(); }) { focusable = true };
                it.AddToClassList("sv-skipick__it");
                var sw = El("sv-skipick__sw", it);
                var th = Resources.Load<Texture2D>("SkiViewUI/Skis/" + kind + "_thumb_" + k);
                if (th != null) sw.style.backgroundImage = new StyleBackground(th);
                Lb(names[k], "sv-skipick__it-nm", it);
                var eq = Lb("Equipped", "sv-skipick__eq", it); eq.name = "eq";
                list.Add(it); items.Add(it);
            }
            Show();
        }

        /// <summary>skis-runsetup: called once the UI is up after a scene load; starts the run Run Setup asked for.</summary>
        void RunPendingStart()
        {
            int m = pendingStartMode; if (m == 0) return;
            if (game == null) { root.schedule.Execute(RunPendingStart).StartingIn(250); return; }
            pendingStartMode = 0;
            game.ApplySetup();
            if (m == 2) game.BeginTrickRound(); else if (m == 3) game.BeginJumpRound();
            titleReturn = false; CloseMenus();
        }

        /// <summary>210: save the slalom ski + binding as soon as they are picked, and show it on the skier behind the menu.</summary>
        void PickSki211()
        {
            SkiViewGame.SaveSkiChoice(suSki, suBind);
            if (game != null && !game.jumpMode && !game.trickMode) game.ApplySki(suSki);
        }

        /// <summary>b10.13 T28: Gear / Your ski — left colourway list with thumbs, large hero preview, Toe plate | Double boot.</summary>
        void SkiPicker()
        {
            var blk = El("sv-skipick", panelBody); blk.focusable = true;
            Lb("GEAR", "t-micro sv-skipick__kick", blk);
            Lb("Your ski", "t-label sv-skipick__title", blk);
            Lb("Pick a colourway · then binding", "t-caption", blk);

            var body = El("sv-skipick__body", blk);
            var list = El("sv-skipick__list", body);
            var hero = El("sv-skipick__hero", body);
            var hn = Lb("", "sv-skipick__name", hero);
            var img = El("sv-skipick__img", hero);
            var cap = Lb("", "t-caption sv-skipick__cap", hero);

            var items = new System.Collections.Generic.List<VisualElement>();
            void Show()
            {
                string path = suBind == 1 ? ("SkiViewUI/Skis/ski_" + suSki + "_db") : ("SkiViewUI/Skis/ski_" + suSki);
                var tex = Resources.Load<Texture2D>(path);
                if (tex == null) tex = Resources.Load<Texture2D>("SkiViewUI/Skis/ski_" + suSki);
                img.style.backgroundImage = tex != null ? new StyleBackground(tex) : new StyleBackground();
                hn.text = SkiViewGame.SKI_NAMES[suSki];
                cap.text = SkiViewGame.SKI_NAMES[suSki] + " · " + SkiViewGame.BIND_NAMES[suBind];
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].EnableInClassList("sv-skipick__it--on", i == suSki);
                    var eq = items[i].Q<Label>("eq");
                    if (eq != null) eq.style.display = i == suSki ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }

            for (int i = 0; i < SkiViewGame.SKI_NAMES.Length; i++)
            {
                int k = i;
                var it = new Button(() => { suSki = k; PickSki211(); Show(); }) { focusable = true };
                it.AddToClassList("sv-skipick__it");
                var sw = El("sv-skipick__sw", it);
                var th = Resources.Load<Texture2D>("SkiViewUI/Skis/thumb_" + k);
                if (th != null) sw.style.backgroundImage = new StyleBackground(th);
                Lb(SkiViewGame.SKI_NAMES[k], "sv-skipick__it-nm", it);
                var eq = Lb("Equipped", "sv-skipick__eq", it); eq.name = "eq";
                list.Add(it); items.Add(it);
            }

            var bindRow = El("sv-skipick__bind", hero);
            var bl = El("sv-skipick__bind-lab", bindRow);
            Lb("Rear binding", "sv-skipick__bind-t", bl);
            Lb("Front stays a single boot", "t-caption", bl);
            var op = El("sv-skipick__op", bindRow);
            var bs = new System.Collections.Generic.List<Button>();
            for (int i = 0; i < SkiViewGame.BIND_NAMES.Length; i++)
            {
                int k = i;
                var b = new Button(() =>
                {
                    suBind = k; PickSki211();
                    for (int j = 0; j < bs.Count; j++) bs[j].EnableInClassList("sv-skipick__op-on", j == k);
                    Show();
                }) { text = SkiViewGame.BIND_NAMES[i] };
                b.AddToClassList("sv-skipick__op-item");
                if (i == suBind) b.AddToClassList("sv-skipick__op-on");
                op.Add(b); bs.Add(b);
            }

            Show();
        }

        /// <summary>ui-206 verification hook (Win/Mac/Linux players and editor only; compiled out on iOS / Android / WebGL; inert without
        /// -svuitest &lt;dir&gt;). Opens the Slalom event panel, then SETUP, logs the Run Setup ScrollView range before / after scrolling to the
        /// end, checks wheel and focus scrolling, and writes screenshots to &lt;dir&gt;.</summary>
        static bool uiTestRan;
        void UiTest206()
        {
#if (UNITY_STANDALONE || UNITY_EDITOR) && !UNITY_IOS && !UNITY_ANDROID && !UNITY_WEBGL
            string dir = SkiViewArgs.Get("svuitest"); if (string.IsNullOrEmpty(dir) || uiTestRan) return; uiTestRan = true;
            System.IO.Directory.CreateDirectory(dir);
            void L(string m) => Debug.Log("[SkiView][ui206] " + m);
            void Shot(string n) { string p = System.IO.Path.Combine(dir, n); ScreenCapture.CaptureScreenshot(p); L("shot " + p); }
            ScrollView sv = null;
            void Metrics(string tag)
            {
                var safeEl = runSetup.Q(className: "sv-safe"); var plate = runSetup.Q(className: "sv-plate--card");
                var last = sv.contentContainer.childCount > 0 ? sv.contentContainer[sv.contentContainer.childCount - 1] : null;
                L($"{tag} screen={Screen.width}x{Screen.height} root={root.layout.size} safe={safeEl.layout} plate={plate.layout} sv={sv.layout} content.h={sv.contentContainer.layout.height:0} " +
                  $"viewport.h={sv.contentViewport.layout.height:0} highValue={sv.verticalScroller.highValue:0.0} scrollOffset.y={sv.scrollOffset.y:0.0} " +
                  $"lastChild.yMax={(last != null ? last.worldBound.yMax : -1):0} viewport.yMax={sv.contentViewport.worldBound.yMax:0} lastVisible={(last != null && last.worldBound.yMax <= sv.contentViewport.worldBound.yMax + 1)}");
            }
            var s = root.schedule;
            s.Execute(() =>
            {
                if (!TitleOpen) OpenTitle();
                OpenEventPanel(false, false);
                var acts = title.Q("event-panel").Query<Button>().ToList();
                foreach (var b in acts)
                {
                    bool vis = b.resolvedStyle.display != DisplayStyle.None;
                    var tw = b.MeasureTextSize(b.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    float inner = b.layout.width - b.resolvedStyle.paddingLeft - b.resolvedStyle.paddingRight - b.resolvedStyle.borderLeftWidth - b.resolvedStyle.borderRightWidth;
                    L($"panel button name={b.name} text='{b.text}' visible={vis} w={b.layout.width:0} inner={inner:0} textW={tw.x:0} fits={tw.x <= inner + 0.5f}");
                }
                L("panel focused=" + (root.panel.focusController.focusedElement as VisualElement)?.name);
            }).StartingIn(9000);
            s.Execute(() => Shot("ui206_home_panel.png")).StartingIn(10000);
            s.Execute(() => { StartEvent(); OpenRunSetup(); sv = runSetup.Q<ScrollView>(); }).StartingIn(11000);
            s.Execute(() => { Metrics("setup-open"); Shot("ui206_setup_top.png"); }).StartingIn(12500);
            s.Execute(() => { sv.scrollOffset = new Vector2(0, sv.verticalScroller.highValue); }).StartingIn(13500);
            s.Execute(() => { Metrics("setup-scrolled-end"); Shot("ui206_setup_bottom.png"); }).StartingIn(14500);
            s.Execute(() =>
            {
                sv.scrollOffset = Vector2.zero;
                var ev = new Event { type = EventType.ScrollWheel, delta = new Vector2(0, 6), mousePosition = sv.contentViewport.worldBound.center };
                using (var we = WheelEvent.GetPooled(ev)) { we.target = sv.contentViewport; sv.contentViewport.SendEvent(we); }
            }).StartingIn(15500);
            s.Execute(() => Metrics("setup-after-wheel")).StartingIn(16200);
            s.Execute(() =>
            {
                sv.scrollOffset = Vector2.zero;
                var btns = sv.contentContainer.Query<Button>().ToList(); var lastBtn = btns.Count > 0 ? btns[btns.Count - 1] : null;
                L("focus target=" + (lastBtn != null ? lastBtn.text + "/" + lastBtn.name : "none")); lastBtn?.Focus();
            }).StartingIn(17000);
            s.Execute(() => Metrics("setup-after-focus-last")).StartingIn(17800);
            s.Execute(() =>
            {
                tab = 2; Open(settings); var ssv = settings.Q<ScrollView>();
                s.Execute(() => L($"settings-controls highValue={ssv.verticalScroller.highValue:0.0} viewport.h={ssv.contentViewport.layout.height:0} content.h={ssv.contentContainer.layout.height:0} safe={settings.Q(className: "sv-safe").layout}")).StartingIn(800);
                s.Execute(() => Shot("ui206_settings_controls.png")).StartingIn(1000);
            }).StartingIn(18500);
            s.Execute(() => { L("done"); Application.Quit(); }).StartingIn(21500);
#endif
        }

        void Save()
        {
            SkiViewGame.SaveVestChoice(suVest);
            game?.SetAthlete(suAthlete);
            if (panelTricks)
            {
                SkiViewGame.SaveTrickSetup(suTrickKmh, suTrickRope);
                SkiViewGame.SaveTrickSkiSetup(suTrickSki, suTrickBind);
            }
            else if (panelJump)
            {
                SkiViewGame.SaveJumpSetup(suJumpKmh, suJumpRamp);
                SkiViewGame.SaveJumpSki(suJumpSki);
            }
            else SkiViewGame.SaveSetup(suSki, suBind, suRope, suMph);
        }

        string SetupSummaryTricks()
        {
            int k = SkiViewGame.SetupTrickKmhIdx, r = SkiViewGame.SetupTrickRopeIdx;
            return $"Last setup: {game?.lakeName ?? "Ski View"} · {SkiViewGame.TRICK_KMH[k]:0} km/h · {SkiViewGame.TRICK_ROPE_M[r]:0.0} m · trick-v1";
        }

        string SetupSummary(bool jump)
        {
            string ski = SkiViewGame.SKI_NAMES[SkiViewGame.SetupSki];
            string bind = SkiViewGame.BIND_NAMES[SkiViewGame.SetupBinding];
            if (jump)
            {
                int ki = SkiViewGame.SetupJumpKmhIdx, ri = SkiViewGame.SetupJumpRampIdx;
                bool f = SkiViewGame.SetupAthleteFemale;
                return $"Last setup: {game?.lakeName ?? "Ski View"} · {SkiViewGame.DivisionJumpKmh(f, ki):0.#} km/h · {SkiViewGame.DivisionRampM(f, ri):0.00} m · 23 m · {SkiViewGame.JUMP_SKI_NAMES[SkiViewGame.SetupJumpSki]}";
            }
            return $"Last setup: {game?.lakeName ?? "Ski View"} · {SkierSim.ROPE_LABEL[SkiViewGame.SetupRope]} · {SpeedMph(SkiViewGame.SetupMph)} · {ski} · {bind}";
        }
    }
}
