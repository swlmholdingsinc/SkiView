using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.UI
{
    /// <summary>T22 main / title screen (Julia's 22_final: sv-title-t22.uxml/.uss + 9-slices in Resources/SkiViewUI/Title).
    /// Shown once at startup over the paused game. SLALOM / JUMP / TRICKS open the event panel (Quick start / Setup).
    /// b10.20 T29: Tricks enabled; SKI VIEW wordmark; no Wade logos on title. INTERNAL watermark until licence signed.
    /// Skipped for captures / deep links: ?clean, ?title=0, ?ui=, ?mode=, ?at=.</summary>
    public partial class SkiViewUI
    {
        VisualElement title, titlePanel, soonToast; Label soonText, panelName, lastSetup; bool titleReturn, panelJump, panelTricks;
        Button skierTitleBtn;
        IVisualElementScheduledItem soonJob; static bool skipTitleOnce;
        public bool TitleOpen => title != null && title.ClassListContains("sv-menu--open");

        static bool SkipTitle() => SkiViewArgs.Get("clean") != null || SkiViewArgs.Get("title") == "0" || SkiViewArgs.Get("ui") != null
                                   || SkiViewArgs.Get("mode") != null || SkiViewArgs.Get("at") != null || !Application.isPlaying;

        void BuildTitle()
        {
            var vta = Resources.Load<VisualTreeAsset>("SkiViewUI/Title/sv-title-t22");
            if (vta == null) { Debug.LogWarning("[SkiView] T22 title UXML missing"); return; }
            title = El("sv-screen sv-menu", root, "title"); menus.Add(title);
            vta.CloneTree(title);
            var tr = title.Q("title-root"); tr.style.position = Position.Absolute; tr.style.left = tr.style.right = tr.style.top = tr.style.bottom = 0;
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
            bool phone = Application.isMobilePlatform, four3 = aspect <= 1.45f;
            tr.EnableInClassList("sv-title--phone", phone); tr.EnableInClassList("sv-title--4x3", four3); tr.EnableInClassList("sv-title--phone-4x3", phone && four3);
            tr.EnableInClassList("sv-reduced-motion", SkiViewGame.ReducedMotion);

            var hero = title.Q("hero");
            var ht = Resources.Load<Texture2D>("SkiViewUI/Title/main_screen_bg") ?? Resources.Load<Texture2D>("SkiViewUI/Lakes/skiview");
            if (hero != null && ht != null)
            {
                hero.style.backgroundImage = new StyleBackground(ht);
                hero.style.display = DisplayStyle.Flex;
            }
            var rt = title.Q("rights-tag"); if (rt != null) rt.style.display = DisplayStyle.None;
            var wmk = title.Q("watermark"); if (wmk != null) wmk.style.display = DisplayStyle.None;
            var logoEl = title.Q("logo"); if (logoEl != null) logoEl.style.display = DisplayStyle.None;
            var wm = title.Q<Label>("ski-view-wordmark");
            if (wm != null) { wm.text = "SKI VIEW"; wm.style.display = DisplayStyle.Flex; }
            var wms = title.Q<Label>("ski-view-wordmark-shadow");
            if (wms != null) { wms.text = "SKI VIEW"; wms.style.display = DisplayStyle.Flex; }

            // 210: very minimal SWLM graffiti only (no hex badge, no "SWLM Holdings Inc." label).
            // Small (9% of screen width), ~22% opacity, soft-light if the UI Toolkit build supports it,
            // no shadow/glow/outline, bottom-left over the water and shoreline.
            var mark = Resources.Load<Texture2D>("Branding/SWLMGraffiti");
            var badge = new VisualElement { name = "swlm-graffiti", pickingMode = PickingMode.Ignore };
            badge.AddToClassList("sv-swlm-graffiti");
            if (mark != null)
            {
                badge.style.backgroundImage = new StyleBackground(mark);
                badge.style.position = Position.Absolute;
                float gw = Screen.width * 0.09f;   // 8–10% of screen width
                badge.style.left = phone ? 20 : 28;
                badge.style.bottom = phone ? 28 : 32;
                badge.style.width = gw;
                badge.style.height = gw * (mark.height / (float)Mathf.Max(1, mark.width));
                badge.style.opacity = 0.22f;
                // UITK in this Unity build has no mix-blend-mode; a cool tint keeps the mark blended into the water instead of a hard white stamp.
                badge.style.unityBackgroundImageTintColor = new Color(0.62f, 0.70f, 0.74f, 1f);
                badge.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
                // mix-blend-mode: soft-light is set in sv-title-t22.uss (no shadow/glow/outline).
            }
            else badge.style.display = DisplayStyle.None;
            tr.Add(badge);
            // Hex badge / crest and the "SWLM Holdings Inc." text label are gone.
            foreach (var n in new[] { "copyright", "swlm-name", "swlm-mark", "crest", "crest-tag", "logo" })
            {
                var el = title.Q(n);
                if (el != null) el.style.display = DisplayStyle.None;
            }
            titlePanel = title.Q("event-panel"); var pl = titlePanel.Query<Label>().ToList(); panelName = pl[0]; lastSetup = title.Q<Label>("last-setup");
            soonToast = title.Q("soon-toast"); soonText = soonToast.Q<Label>();
            title.Q<Button>("ev-slalom").clicked += () => OpenEventPanel(false, false);
            title.Q<Button>("ev-jump").clicked += () => OpenEventPanel(true, false);
            title.Q<Button>("ev-tricks").clicked += () => OpenEventPanel(false, true);
            // b10.17 Clinic Phase A: enable Clinic; Beat Wade stays Coming soon
            var clinicBtn = title.Q<Button>("sec-clinic");
            if (clinicBtn != null)
            {
                clinicBtn.text = SkiViewClinic.ModeName().ToUpperInvariant();
                clinicBtn.clicked += () => OpenClinicList();
                clinicBtn.SetEnabled(true);
            }
            var tourBtn = title.Q<Button>("sec-tournament");
            if (tourBtn == null)
            {
                var row = title.Q("sec-row");
                tourBtn = new Button() { name = "sec-tournament", text = "TOURNAMENT" };
                tourBtn.AddToClassList("sv-sec");
                var ring = new VisualElement(); ring.AddToClassList("sv-focus-ring"); ring.pickingMode = PickingMode.Ignore; tourBtn.Add(ring);
                if (row != null)
                {
                    var clinic = title.Q<Button>("sec-clinic");
                    if (clinic != null) row.Insert(row.IndexOf(clinic) + 1, tourBtn);
                    else row.Insert(0, tourBtn);
                }
            }
            tourBtn.clicked += () => SoonToast("NEXT TOURNAMENT TBD", tourBtn);

            var beatBtn = title.Q<Button>("sec-beat");
            if (beatBtn != null)
            {
#if SKIVIEW_PRIZE
                beatBtn.text = SkiView.Accounts.SvAccountsConfig.PrizeEnabled ? "CHALLENGE · WIN A SKI" : "CHALLENGE";
#else
                beatBtn.text = "CHALLENGE";
#endif
                beatBtn.RemoveFromClassList("sv-btn--disabled");
                beatBtn.SetEnabled(true);
                beatBtn.clicked += () => { titleReturn = true; OpenChallengeModal(); };
            }
            title.Q<Button>("sec-settings").clicked += () => { titleReturn = true; Open(settings); };
            title.Q<Button>("sec-credits").clicked += () => { titleReturn = true; Open(credits); };
            title.Q<Button>("quick-start").clicked += QuickStart;
            title.Q<Button>("setup").clicked += () => { StartEvent(); OpenRunSetup(); };   // b9: ski / rope / speed first
            var choose = title.Q<Button>("choose-lake");   // ui-206: removed from the UXML; hide it if an older layout still has one
            if (choose != null) { choose.style.display = DisplayStyle.None; choose.focusable = false; }
            if (game != null && game.jumpRamp == null) title.Q("ev-jump").SetEnabled(false);
            // b10.11 Phase A: enable Tricks (remove Coming soon)
            var trBtn = title.Q("ev-tricks");
            if (trBtn != null)
            {
                trBtn.RemoveFromClassList("sv-event--disabled");
                trBtn.SetEnabled(true);
                var soon = trBtn.Q(className: "sv-tag-soon"); if (soon != null) soon.style.display = DisplayStyle.None;
                var sub = trBtn.Q(className: "sv-event__sub"); if (sub is Label sl) sl.text = "20 s · two passes · 1 ski";
            }
            // b10.14 / T31: Jump subtitle
            var jBtn = title.Q("ev-jump");
            if (jBtn != null)
            {
                var jsub = jBtn.Q(className: "sv-event__sub"); if (jsub is Label jl) jl.text = "3 passes · longest jump";
            }
            // r5: clickable SKIER pill top-right on title
            skierTitleBtn = new Button(() => { game?.CycleAthlete(); if (skierTitleBtn != null && game != null) skierTitleBtn.text = game.AthleteLabel; RefreshTitleRoster(); }) { text = game != null ? game.AthleteLabel : "SKIER: COLE BENNETT · M" };
            skierTitleBtn.AddToClassList("sv-btn"); skierTitleBtn.AddToClassList("sv-btn--ghost");
            skierTitleBtn.style.position = Position.Absolute; skierTitleBtn.style.top = 18; skierTitleBtn.style.right = 24;
            skierTitleBtn.style.paddingLeft = 14; skierTitleBtn.style.paddingRight = 14;
            title.Add(skierTitleBtn);
            BuildTitleRoster();
#if SKIVIEW_HUD_V2
            BuildTitleV2(tr);   // title v2 (SkiViewUI.HudV2.cs): rail + bar from the same buttons
#endif
            if (!SkipTitle() && !skipTitleOnce) root.schedule.Execute(OpenTitle).StartingIn(50);
            skipTitleOnce = false;
            string titleCap = SkiViewArgs.Get("titlecap");
            if (!string.IsNullOrEmpty(titleCap))
            {
                // Instant event fade-in so the 1920x1080 title cap includes SLALOM/JUMP/TRICKS.
                tr.AddToClassList("sv-reduced-motion");
                tr.AddToClassList("sv-title--in");
                root.schedule.Execute(() => { if (!TitleOpen) OpenTitle(); tr.AddToClassList("sv-title--in"); }).StartingIn(80);
                root.schedule.Execute(() => ScreenCapture.CaptureScreenshot(titleCap)).StartingIn(1600);
                root.schedule.Execute(() => Application.Quit()).StartingIn(3000);
            }
            UiTest206();   // ui-206 desktop-only verification hook; inert unless the player is started with -svuitest <dir>
            if (pendingStartMode != 0) root.schedule.Execute(RunPendingStart).StartingIn(400);   // skis-runsetup: lake picked in Run Setup
        }

        public void OpenTitle()
        {
            if (title == null) return;
            titleReturn = false; Open(title); titlePanel.RemoveFromClassList("sv-event-panel--open");
            var tr = title.Q("title-root"); tr.RemoveFromClassList("sv-title--in");
            int i = 0; title.Query(className: "sv-event").ForEach(e => { e.style.transitionDelay = new System.Collections.Generic.List<TimeValue> { new TimeValue(SkiViewGame.ReducedMotion ? 0 : 50 * i++, TimeUnit.Millisecond) }; });
            tr.schedule.Execute(() => tr.AddToClassList("sv-title--in")).StartingIn(30);
            title.Q("ev-slalom").Focus();
            RefreshTitleRoster();
        }

        void OpenEventPanel(bool jump, bool tricks = false)
        {
            panelJump = jump && !tricks; panelTricks = tricks;
            title.Q("ev-slalom").EnableInClassList("sv-event--selected", !jump && !tricks);
            title.Q("ev-jump").EnableInClassList("sv-event--selected", jump && !tricks);
            title.Q("ev-tricks").EnableInClassList("sv-event--selected", tricks);
            panelName.text = tricks ? "TRICKS" : jump ? "JUMP" : "SLALOM";
            lastSetup.text = tricks ? SetupSummaryTricks() : SetupSummary(jump);
            titlePanel.AddToClassList("sv-event-panel--open");
            title.Q("quick-start").Focus();   // ui-206: default action (CHOOSE LAKE removed)
        }

        void StartEvent()
        {
            if (game == null) return;
            if (panelTricks)
            {
                if (game.jumpMode) game.ToggleJumpMode();
                game.trickMode = true;
                game.SetTrickGear(true);
                return;
            }
            if (game.trickMode) game.ToggleTrickMode();
            if (game.jumpRamp != null && game.jumpMode != panelJump) game.ToggleJumpMode();
        }
        void QuickStart() { game?.ChallengeCancel(); StartEvent(); game?.ApplySetup(); if (panelTricks) game?.BeginTrickRound(); else if (panelJump) game?.BeginJumpRound(); titleReturn = false; CloseMenus(); }   // b9 / b10.11 / b10.14

        void SoonToast(string text, VisualElement beside)
        {
            soonText.text = text;
            var wb = beside.worldBound; var tb = title.Q("title-root").worldBound;
            soonToast.style.left = wb.xMax - tb.xMin + 24; soonToast.style.top = wb.yMin - tb.yMin + (wb.height - 88) * 0.5f;
            soonToast.AddToClassList("sv-soon-toast--show");
            soonJob?.Pause(); soonJob = soonToast.schedule.Execute(() => soonToast.RemoveFromClassList("sv-soon-toast--show")).StartingIn(2000);
        }

        /// <summary>Esc on the title: close the event panel; nothing else (no quit prompt on WebGL).</summary>
        bool TitleEsc()
        {
            if (!TitleOpen) return false;
            if (titlePanel.ClassListContains("sv-event-panel--open")) { titlePanel.RemoveFromClassList("sv-event-panel--open"); title.Q(panelTricks ? "ev-tricks" : panelJump ? "ev-jump" : "ev-slalom").Focus(); }
            return true;
        }
    }
}
