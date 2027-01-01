using System.Collections.Generic;
using SkiView.Accounts;
using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.UI
{
    /// <summary>
    /// Hold item 11 UI: sign-in screen (Sign in with Apple / Google / Play as guest), account screen (handle, sign out,
    /// delete account), the three-tab top-10 leaderboard, and the score toast. Entry points: LEADERBOARDS and the account pill
    /// on the title, ACCOUNT in Settings. First launch opens the sign-in screen once; guests can always play.
    /// </summary>
    public partial class SkiViewUI
    {
        VisualElement acctMenu, acctBody, lbMenu, lbList, acctToast; Label lbStatus, acctToastText; Button acctPill;
        readonly List<Button> lbTabs = new List<Button>();
        int lbTab; IVisualElementScheduledItem acctToastJob;
        // sol-210 delete flow: 0 = idle, 1 = first confirm (what gets deleted), 2 = second confirm (type DELETE), 3 = request in flight
        int acctDelStep; string acctDelError; bool acctFromSettings;
        const string DeleteWord = "DELETE";
        static readonly string[] LbEvents = { "slalom", "trick", "jump" };
        // sol-211 compliance: leaderboard report / local block (Spencer 04 §3). Eden owns SkiViewUI* — review required.
        int reportStep; // 0 idle, 1 pick reason, 2 confirm/sent
        string reportHandle, reportReason, reportComment, reportError;
        bool reportBusy;
        int hideStep; // 0 idle, 1 confirm hide
        string hideHandle, lastHiddenHandle;
        bool hideFromReport; // confirm opened from the report form — cancel/back returns there
        static readonly string[] ReportReasonLabels = {
            "PROFANITY", "HATE", "SEXUAL", "HARASSMENT", "IMPERSONATION", "CHEATING", "OTHER"
        };

        /// <summary>True while the guided tutorial runs (its passes are never ranked).</summary>
        public bool TutorialRunning => tutStep >= 0;

        void BuildAccounts()
        {
            if (!SvAccountsConfig.Enabled) return;
            var acc = SvAccounts.Instance;

            // ---- account / sign-in screen
            acctMenu = Menu(out var safe, "ACCOUNT", "SIGN IN", NavBack);
            var plate = El("sv-plate sv-plate--card sv-panel", safe); plate.style.flexGrow = 1; El("sv-strip", plate);
            var sv = MenuScroll(); sv.style.flexGrow = 1; plate.Add(sv); acctBody = sv.contentContainer;

            // ---- leaderboard screen
            lbMenu = Menu(out var lsafe, "TOP 10", "LEADERBOARDS", NavBack);
            var lbody = El("sv-body", lsafe); var tabs = El("sv-tabs", lbody);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                lbTabs.Add(Btn(i == 0 ? "SLALOM" : i == 1 ? "TRICK" : "JUMP", "sv-tab", tabs, () =>
                {
                    if (reportBusy) return;
                    if (reportStep != 0 || hideStep != 0)
                    {
                        reportStep = 0; reportBusy = false; reportError = null;
                        hideStep = 0; hideHandle = null; hideFromReport = false;
                    }
                    lbTab = k; RefreshLeaderboard();
                }, i == 0 ? "buoy" : i == 1 ? "retry" : "jump-distance"));
            }
            var lplate = El("sv-plate sv-plate--card sv-panel", lbody); lplate.style.flexGrow = 1; El("sv-strip", lplate);
            lbStatus = Lb("", "t-caption", lplate); lbStatus.style.marginLeft = 24; lbStatus.style.marginTop = 12;
            var lsv = MenuScroll(); lsv.style.flexGrow = 1; lplate.Add(lsv); lbList = lsv.contentContainer;

            // ---- toast for run results
            acctToast = El(null, root); acctToast.pickingMode = PickingMode.Ignore;
            var ts = acctToast.style; ts.position = Position.Absolute; ts.top = 110; ts.left = 0; ts.right = 0; ts.alignItems = Align.Center; ts.display = DisplayStyle.None;
            acctToastText = Lb("", "t-label", acctToast); acctToastText.pickingMode = PickingMode.Ignore;
            var tt = acctToastText.style; tt.backgroundColor = new Color(0.03f, 0.05f, 0.08f, 0.88f); tt.color = Color.white;
            tt.paddingLeft = tt.paddingRight = 28; tt.paddingTop = tt.paddingBottom = 14; tt.borderTopLeftRadius = tt.borderTopRightRadius = tt.borderBottomLeftRadius = tt.borderBottomRightRadius = 12;
            tt.unityTextAlign = TextAnchor.MiddleCenter; tt.fontSize = 30;

            // ---- title entry points (top-right, under the SKIER pill)
            if (title != null)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore }; var rs = row.style;
                rs.position = Position.Absolute; rs.top = 96; rs.right = 24; rs.flexDirection = FlexDirection.Row;   // r6b21: under the SKIER pill (top-left collided with the SKI VIEW wordmark)
                var lb = new Button(() => { titleReturn = true; OpenLeaderboards(); }) { text = "LEADERBOARDS" };
                lb.AddToClassList("sv-btn"); lb.AddToClassList("sv-btn--ghost"); lb.style.paddingLeft = lb.style.paddingRight = 14; lb.style.marginRight = 12;
                acctPill = new Button(() => { titleReturn = true; OpenAccount(); }) { text = "SIGN IN" };
                acctPill.AddToClassList("sv-btn"); acctPill.AddToClassList("sv-btn--ghost"); acctPill.style.paddingLeft = acctPill.style.paddingRight = 14;
                row.Add(lb); row.Add(acctPill); title.Add(row);
            }
            // ---- Settings tab row: ACCOUNT next to CREDITS
            var stabs = settings?.Q(className: "sv-tabs");
            if (stabs != null) Btn("ACCOUNT", "sv-tab", stabs, () => { OpenAccount(); acctFromSettings = true; }, "lock");

            SvAccounts.Changed += OnAccountsChanged;
            SvAccounts.Notice += ShowAcctToast;
            SvAccounts.NewAccount += () => { OpenAccount(); ShowAcctToast("WELCOME · PICK THE NAME SHOWN ON LEADERBOARDS"); };
            SvRuns.Status += (ev, msg) => ShowAcctToast(msg);
            OnAccountsChanged();

            // first launch: offer sign-in once, over the title (guests can close it and play)
            if (!SvAccounts.PromptedOnce && !acc.SignedIn && SvAccountsConfig.SignInSupported && !SkipTitle())
                root.schedule.Execute(() => { if (TitleOpen && !acc.SignedIn) { SvAccounts.PromptedOnce = true; titleReturn = true; OpenAccount(); } }).StartingIn(900);
        }

        void OnAccountsChanged()
        {
            var acc = SvAccounts.Instance; if (acc == null) return;
            if (acctPill != null) acctPill.text = acc.SignedIn ? (string.IsNullOrEmpty(acc.Handle) ? "ACCOUNT" : acc.Handle.ToUpperInvariant()) : acc.Busy ? "SIGNING IN…" : "SIGN IN";
            if (acctMenu != null && IsOpen(acctMenu)) FillAccount();
        }

        public void OpenAccount() { acctDelStep = 0; acctDelError = null; acctFromSettings = false; Open(acctMenu); FillAccount(); }
        /// <summary>Back from the account screen goes one step at a time: step 2 -> step 1 -> the account page -> Settings (if it came
        /// from Settings › ACCOUNT). Ignored while a delete is in flight. KEEP MY ACCOUNT (CancelDelete) is the full cancel.</summary>
        bool AccountNavBack()
        {
            if (LeaderboardFormNavBack()) return true;
            if (acctMenu == null || !IsOpen(acctMenu)) return false;
            if (acctDelStep == 3) return true;   // request in flight: stay put
            if (acctDelStep == 2) { acctDelStep = 1; acctDelError = null; FillAccount(); return true; }
            if (acctDelStep == 1) { acctDelStep = 0; acctDelError = null; FillAccount(); return true; }
            if (acctFromSettings) { acctFromSettings = false; Open(settings); return true; }
            return false;
        }

        /// <summary>sol-211: opens the web deletion page (or <paramref name="url"/>, e.g. SvAccountsConfig.PrivacyPolicyUrl) in the system browser.</summary>
        void WebDeleteBtn(string text, string url = null)
        {
            var w = Btn(text, "sv-btn sv-btn--ghost", acctBody, () => Application.OpenURL(url ?? SvAccountsConfig.AccountDeleteUrl));
            w.style.marginLeft = 24; w.style.marginRight = 24; w.style.marginBottom = 16;
            var wl = w.Q<Label>(); if (wl != null) wl.style.whiteSpace = WhiteSpace.Normal;
        }
        public void OpenLeaderboards() { Open(lbMenu); RefreshLeaderboard(); }

        void ShowAcctToast(string msg)
        {
            if (acctToast == null || string.IsNullOrEmpty(msg)) return;
            acctToastText.text = msg; acctToast.style.display = DisplayStyle.Flex;
            acctToastJob?.Pause(); acctToastJob = acctToast.schedule.Execute(() => acctToast.style.display = DisplayStyle.None).StartingIn(4500);
        }

        Label Para(string text, VisualElement parent, string cls = "t-caption")
        {
            var l = Lb(text, cls, parent); l.style.whiteSpace = WhiteSpace.Normal; l.style.marginBottom = 18; l.style.marginLeft = 24; l.style.marginRight = 24; return l;
        }
        Button BigBtn(string text, VisualElement parent, System.Action onClick, Color bg, Color fg)
        {
            var b = Btn(text, "sv-btn", parent, onClick); b.style.backgroundColor = bg; b.style.color = fg; b.style.marginLeft = 24; b.style.marginRight = 24; b.style.marginBottom = 16;
            b.style.justifyContent = Justify.Center; var l = b.Q<Label>(); if (l != null) l.style.color = fg; return b;
        }

        void FillAccount()
        {
            if (acctBody == null) return;
            acctBody.Clear();
            var acc = SvAccounts.Instance;
            var head = acctMenu.Q(className: "t-h1") as Label;
            if (head != null) head.text = acc.SignedIn ? "ACCOUNT" : "SIGN IN";
            if (!acc.SignedIn)
            {
                if (!string.IsNullOrEmpty(acctDelError))
                {
                    // r3 (Eden): a delete that hit 401 (sign-in expired) lands here signed out; offer the web route next to "sign in again".
                    Para(acctDelError, acctBody, "t-label");
                    WebDeleteBtn("DELETE ON THE WEB");
                }
                Para("SIGN IN TO SAVE YOUR BEST SLALOM, TRICK AND JUMP SCORES AND CLIMB THE TOP 10.", acctBody, "t-label");
                if (acc.Busy) { Para("SIGNING IN…", acctBody); return; }
                if (!SvAccountsConfig.SignInSupported) Para("SIGN-IN WORKS IN THE IOS, ANDROID, WEB AND PC BUILDS.", acctBody);
                // Apple first on iOS (App Review 4.8); both on every platform
                System.Action apple = () => BigBtn("SIGN IN WITH APPLE", acctBody, () => acc.SignInApple(), Color.black, Color.white);
                System.Action google = () => BigBtn("SIGN IN WITH GOOGLE", acctBody, () => acc.SignInGoogle(), Color.white, new Color(0.12f, 0.12f, 0.12f));
                if (Application.platform == RuntimePlatform.IPhonePlayer) { apple(); google(); } else { google(); apple(); }
                var guest = Btn("PLAY AS GUEST", "sv-btn sv-btn--ghost", acctBody, NavBack); guest.style.marginLeft = 24; guest.style.marginRight = 24; guest.style.justifyContent = Justify.Center;
                Para("GUESTS CAN PLAY EVERYTHING. ONLY SIGNED-IN SCORES ARE SAVED AND RANKED.", acctBody);
                Para("WE KEEP YOUR SIGN-IN ID, THE NAME YOU CHOOSE AND YOUR SCORES. NO EMAIL, NO REAL NAME. DELETE YOUR ACCOUNT ANY TIME IN SETTINGS › ACCOUNT.", acctBody);
                WebDeleteBtn("PRIVACY POLICY", SvAccountsConfig.PrivacyPolicyUrl);
                return;
            }
            Para("SIGNED IN WITH " + (acc.Provider == "apple" ? "APPLE" : acc.Provider == "google" ? "GOOGLE" : "YOUR ACCOUNT"), acctBody, "t-label");
            if (acctDelStep > 0 || acc.Deleting) { FillDelete(acc); return; }   // sol-210: the confirm steps get the whole page
            Para("LEADERBOARD NAME · SHOWN PUBLICLY, NEVER YOUR REAL NAME OR EMAIL", acctBody);
            var row = El(null, acctBody); row.style.flexDirection = FlexDirection.Row; row.style.marginLeft = 24; row.style.marginRight = 24; row.style.marginBottom = 8;
            var field = new TextField { value = acc.Handle, maxLength = 16 }; field.style.flexGrow = 1; field.style.fontSize = 32; field.style.marginRight = 12; row.Add(field);
            var msg = Para("", acctBody);
            Btn("SAVE", "sv-btn sv-btn--primary sv-btn--sm", row, () =>
            {
                msg.text = "SAVING…";
                acc.SetHandle(field.value, (ok, err) => msg.text = ok ? "SAVED" : err);
            });
            var lb = Btn("VIEW LEADERBOARDS", "sv-btn sv-btn--ghost", acctBody, OpenLeaderboards, "trophy"); lb.style.marginLeft = 24; lb.style.marginRight = 24; lb.style.marginBottom = 16;
            WebDeleteBtn("PRIVACY POLICY", SvAccountsConfig.PrivacyPolicyUrl);
            var so = Btn("SIGN OUT", "sv-btn sv-btn--ghost", acctBody, () => { acc.SignOut(); FillAccount(); }); so.style.marginLeft = 24; so.style.marginRight = 24; so.style.marginBottom = 40;
            FillDelete(acc);
        }

        /// <summary>sol-210: two confirms before DELETE /me. Step 1 says exactly what is removed; step 2 needs the word DELETE typed
        /// (case-insensitive) before the red button enables. Errors stay on screen with TRY AGAIN; success drops to the signed-out page.</summary>
        void FillDelete(SvAccounts acc)
        {
            Color red = new Color(0.55f, 0.08f, 0.08f), hot = new Color(0.75f, 0.1f, 0.1f);
            if (acc.Deleting) acctDelStep = 3;
            if (acctDelStep == 0)
            {
                BigBtn("DELETE ACCOUNT", acctBody, () => { acctDelStep = 1; acctDelError = null; FillAccount(); }, red, Color.white);
                Para("DELETES YOUR ACCOUNT, YOUR NAME AND EVERY SAVED SCORE AND RUN FOR GOOD.", acctBody);
                return;
            }
            if (acctDelStep == 1)
            {
                Para("DELETE YOUR ACCOUNT? (STEP 1 OF 2)", acctBody, "t-label");
                Para("THIS PERMANENTLY REMOVES YOUR SIGN-IN LINK, YOUR LEADERBOARD NAME" + (string.IsNullOrEmpty(acc.Handle) ? "" : " (" + acc.Handle.ToUpperInvariant() + ")") +
                     ", EVERY SAVED SCORE AND RUN, AND TAKES YOU OFF EVERY TOP 10. IT CAN'T BE UNDONE." +
                     (acc.Provider == "apple" ? " SKI VIEW ALSO STOPS USING YOUR SIGN IN WITH APPLE." : ""), acctBody);
                Para("PERSONAL BESTS SAVED ON THIS DEVICE STAY UNTIL YOU CLEAR THE APP'S DATA.", acctBody);
                Para("DELETING YOUR ACCOUNT DOES NOT REFUND THE $0.99 APP PURCHASE. STORE REFUNDS ARE HANDLED BY APPLE OR GOOGLE UNDER THEIR RULES.", acctBody);
                BigBtn("CONTINUE", acctBody, () => { acctDelStep = 2; acctDelError = null; FillAccount(); }, red, Color.white);
                var keep = Btn("KEEP MY ACCOUNT", "sv-btn sv-btn--ghost", acctBody, CancelDelete); keep.style.marginLeft = 24; keep.style.marginRight = 24; keep.style.marginBottom = 16;
                WebDeleteBtn("YOU CAN ALSO DELETE ON THE WEB");
                return;
            }
            if (acctDelStep == 2)
            {
                Para("TYPE " + DeleteWord + " TO CONFIRM (STEP 2 OF 2)", acctBody, "t-label");
                // Right under the step title so it sits near the top of the screen, above the soft keyboard. The account screen's MenuScroll
                // also scrolls a focused child into view. No autocorrect (it would "fix" DELETE); ASCII keyboard. UI Toolkit has no
                // autocapitalize switch, and the check is case-insensitive anyway.
                var field = new TextField { value = "", maxLength = 12 }; field.style.fontSize = 32; field.style.marginLeft = 24; field.style.marginRight = 24; field.style.marginBottom = 16;
                field.autoCorrection = false; field.keyboardType = TouchScreenKeyboardType.ASCIICapable;
                acctBody.Add(field);
                Button go = null;
                go = BigBtn("DELETE MY ACCOUNT FOREVER", acctBody, () =>
                {
                    if (!DeleteTyped(field.value) || acc.Deleting) return;
                    acctDelStep = 3; acctDelError = null; FillAccount();
                    acc.DeleteAccount((ok, err) =>
                    {
                        if (!ok && err == null) return;   // duplicate tap while a delete is in flight: the first call's callback updates the UI
                        if (ok) { acctDelStep = 0; acctDelError = null; ShowAcctToast("ACCOUNT DELETED · YOU'RE SIGNED OUT"); }
                        else { acctDelStep = acc.SignedIn ? 2 : 0; acctDelError = err; }
                        FillAccount();
                    });
                }, hot, Color.white);
                go.SetEnabled(false);
                field.RegisterValueChangedCallback(e => go.SetEnabled(DeleteTyped(e.newValue)));
                if (!string.IsNullOrEmpty(acctDelError)) Para(acctDelError, acctBody, "t-label");
                var keep = Btn("KEEP MY ACCOUNT", "sv-btn sv-btn--ghost", acctBody, CancelDelete); keep.style.marginLeft = 24; keep.style.marginRight = 24; keep.style.marginBottom = 16;
                if (!string.IsNullOrEmpty(acctDelError)) WebDeleteBtn("DELETE ON THE WEB");
                field.schedule.Execute(() => field.Focus()).StartingIn(50);
                return;
            }
            Para("DELETING YOUR ACCOUNT…", acctBody, "t-label");
        }
        static bool DeleteTyped(string v) => v != null && string.Equals(v.Trim(), DeleteWord, System.StringComparison.OrdinalIgnoreCase);
        void CancelDelete()
        {
            acctDelStep = 0; acctDelError = null;
            if (acctFromSettings) { acctFromSettings = false; Open(settings); return; }
            FillAccount();
        }

        void RefreshLeaderboard()
        {
            reportStep = 0; reportBusy = false; reportError = null;
            hideStep = 0; hideHandle = null; hideFromReport = false;
            for (int j = 0; j < lbTabs.Count; j++) lbTabs[j].EnableInClassList("sv-tab--on", j == lbTab);
            lbList.Clear(); lbStatus.text = "LOADING…";
            string ev = LbEvents[lbTab]; int tabAtCall = lbTab;
            SvAccounts.Instance.FetchLeaderboard(ev, (r, live) =>
            {
                if (tabAtCall != lbTab) return;
                if (reportStep != 0 || hideStep != 0) return;   // mid-report / hide-confirm UI owns the list
                lbList.Clear();
                if (r == null) { lbStatus.text = "OFFLINE · NO SAVED LEADERBOARD YET"; return; }
                lbStatus.text = (live ? "TOP 10 · " : "OFFLINE · LAST UPDATED ") + Ago(r.generatedAt) + (SvAccounts.Instance.SignedIn ? "" : " · SIGN IN TO RANK");
                if (!string.IsNullOrEmpty(lastHiddenHandle) && SvAccounts.Instance.IsHandleBlocked(lastHiddenHandle))
                {
                    Para("HIDDEN " + lastHiddenHandle.ToUpperInvariant() + " ON THIS DEVICE. YOU CAN UNHIDE.", lbList, "t-label");
                    var undo = Btn("UNHIDE " + lastHiddenHandle.ToUpperInvariant(), "sv-btn sv-btn--ghost", lbList, UndoLastHide);
                    undo.style.marginLeft = 24; undo.style.marginRight = 24; undo.style.marginBottom = 12;
                }
                // Always offer UNHIDE ALL when any local PlayerPrefs hides exist (after a second hide or a relaunch).
                bool anyLocalHidden = SvAccounts.Instance.HasLocalHiddenHandles();
                int shown = 0, hidden = 0;
                if (r.rows != null)
                {
                    foreach (var row in r.rows)
                    {
                        if (!row.me && !SvAccounts.Instance.IsOwnHandle(row.handle) && SvAccounts.Instance.IsHandleBlocked(row.handle)) { hidden++; continue; }
                        LbRow(row); shown++;
                    }
                }
                if (shown == 0 && hidden > 0)
                    Para("EVERY NAME ON THIS LIST IS HIDDEN ON THIS DEVICE.", lbList, "t-label");
                else if (shown == 0 && (r.rows == null || r.rows.Length == 0)) Para("NO SCORES YET. BE THE FIRST.", lbList, "t-label");
                if (anyLocalHidden)
                {
                    var all = Btn("UNHIDE ALL", shown == 0 && hidden > 0 ? "sv-btn sv-btn--primary" : "sv-btn sv-btn--ghost", lbList, UnhideAll);
                    all.style.marginLeft = 24; all.style.marginRight = 24; all.style.marginBottom = 12;
                }
                if (r.me != null && !string.IsNullOrEmpty(r.me.handle) && r.me.rank > 10) { Para("· · ·", lbList); r.me.me = true; LbRow(r.me); }
                Para("REPORT A NAME OR SCORE ANY TIME. CONTACT " + SvAccountsConfig.PrivacyContactEmail.ToUpperInvariant() + ".", lbList, "t-caption");
                if (!SvAccounts.Instance.SignedIn && SvAccountsConfig.SignInSupported)
                {
                    var b = Btn("SIGN IN TO RANK", "sv-btn sv-btn--primary sv-btn--sm", lbList, () => OpenAccount()); b.style.marginLeft = 24; b.style.marginTop = 12; b.style.alignSelf = Align.FlexStart;
                }
            });
        }

        void LbRow(SvLbRow r)
        {
            // Column layout so REPORT / HIDE wrap under the name on a phone-width row.
            var e = El("srow", lbList); e.style.flexDirection = FlexDirection.Column; e.style.alignItems = Align.Stretch;
            if (r.me) e.style.backgroundColor = new Color(0.18f, 0.48f, 1f, 0.22f);
            var top = El(null, e); top.style.flexDirection = FlexDirection.Row; top.style.alignItems = Align.Center;
            var rank = Lb("#" + r.rank, "t-label", top); rank.style.width = 70;
            var col = El(null, top); col.style.flexGrow = 1; col.style.flexShrink = 1;
            Lb((r.handle ?? "").ToUpperInvariant() + (r.me ? "  · YOU" : ""), "t-label", col);
            Lb(LakeLabel(r.lake) + " · " + Ago(r.achievedAt) + (r.review == "pending" ? " · UNDER REVIEW" : ""), "t-caption", col);
            Lb(r.display ?? "", "t-label", top);
            string handle = r.handle ?? "";
            if (!SkiView.Accounts.SvLbLegal.On)   // SKIVIEW_LB_LEGAL v2: legacy handle-keyed REPORT / HIDE (mailto) buttons stay as today when the flag is off
            {
                var actions = El(null, e); actions.style.flexDirection = FlexDirection.Row; actions.style.marginTop = 4; actions.style.marginLeft = 70;
                var rep = Btn("REPORT", "sv-btn sv-btn--ghost sv-btn--sm", actions, () => BeginReport(handle));
                rep.style.marginRight = 8; rep.style.paddingLeft = rep.style.paddingRight = 10;
                if (!r.me && !string.IsNullOrEmpty(handle) && !SvAccounts.Instance.IsOwnHandle(handle))
                {
                    var hide = Btn("HIDE", "sv-btn sv-btn--ghost sv-btn--sm", actions, () => BeginHide(handle));
                    hide.style.paddingLeft = hide.style.paddingRight = 10;
                }
            }
            e.Add(SkiView.Accounts.SvModUi.RowActions(LbEvents[lbTab], r, RefreshLeaderboard));   // SKIVIEW_LB_LEGAL row menu (Report / Block); empty element when the flag is off or on your own row
        }

        void BeginReport(string handle)
        {
            if (string.IsNullOrEmpty(handle)) return;
            reportStep = 1; reportHandle = handle; reportReason = null; reportComment = ""; reportError = null; reportBusy = false;
            FillReport();
        }

        void FillReport()
        {
            lbList.Clear();
            lbStatus.text = "REPORT · " + (reportHandle ?? "").ToUpperInvariant();
            string contact = SvAccountsConfig.PrivacyContactEmail.ToUpperInvariant();
            if (reportStep == 2)
            {
                if (SvAccountsConfig.ReportServerLive)
                {
                    Para("THANKS. WE RECEIVED YOUR REPORT.", lbList, "t-label");
                    Para("A NAME THAT BREAKS THE RULES IS HIDDEN FIRST, THEN REVIEWED. CONTACT " + contact + " IF YOU NEED TO FOLLOW UP.", lbList, "t-caption");
                }
                else
                {
                    Para("THANKS. YOUR EMAIL APP OPENED A MESSAGE TO " + contact + ".", lbList, "t-label");
                    Para("SEND IT TO FINISH THE REPORT. CONTACT " + contact + " IF YOU NEED TO FOLLOW UP.", lbList, "t-caption");
                }
                var done = Btn("BACK TO TOP 10", "sv-btn sv-btn--primary", lbList, () => { reportStep = 0; RefreshLeaderboard(); });
                done.style.marginLeft = 24; done.style.marginRight = 24; done.style.marginTop = 16;
                return;
            }
            Para("WHY ARE YOU REPORTING THIS NAME OR SCORE? GUESTS CAN REPORT TOO.", lbList, "t-caption");
            var reasons = SvAccounts.ReportReasonList;
            for (int i = 0; i < reasons.Length; i++)
            {
                int k = i; string code = reasons[k]; string label = ReportReasonLabels[k];
                var b = Btn(label + (reportReason == code ? "  · SELECTED" : ""), "sv-btn sv-btn--ghost", lbList, () => { reportReason = code; FillReport(); });
                b.style.marginLeft = 24; b.style.marginRight = 24; b.style.marginBottom = 8;
            }
            Para("OPTIONAL ONE-LINE COMMENT (200 CHARACTER MAX)", lbList, "t-caption");
            var field = new TextField { value = reportComment ?? "", maxLength = SvAccounts.ReportCommentMax };
            field.AddToClassList("sv-field"); field.style.marginLeft = 24; field.style.marginRight = 24; field.style.marginBottom = 12;
            field.RegisterValueChangedCallback(ev =>
            {
                string v = ev.newValue ?? "";
                if (v.Length > SvAccounts.ReportCommentMax) v = v.Substring(0, SvAccounts.ReportCommentMax);
                reportComment = v;
            });
            lbList.Add(field);
            if (!string.IsNullOrEmpty(reportError)) Para(reportError, lbList, "t-label");
            var send = Btn(reportBusy ? "SENDING…" : "SEND REPORT", "sv-btn sv-btn--primary", lbList, () =>
            {
                if (reportBusy) return;
                if (string.IsNullOrEmpty(reportReason)) { reportError = "PICK A REASON"; FillReport(); return; }
                if (SvAccounts.Instance.IsOwnHandle(reportHandle)) { reportError = "CANNOT REPORT YOUR OWN NAME"; FillReport(); return; }
                reportBusy = true; reportError = null; FillReport();
                SvAccounts.Instance.ReportHandle(reportHandle, reportReason, reportComment, LbEvents[lbTab], (ok, err) =>
                {
                    reportBusy = false;
                    if (ok)
                    {
                        reportStep = 2; FillReport();
                        ShowAcctToast(SvAccountsConfig.ReportServerLive ? "REPORT SENT" : "REPORT EMAILED · CONTACT " + contact);
                    }
                    else { reportError = err ?? "COULD NOT SEND REPORT"; FillReport(); }
                });
            });
            send.style.marginLeft = 24; send.style.marginRight = 24; send.style.marginBottom = 12;
            if (SvAccounts.Instance.IsOwnHandle(reportHandle))
                Para("YOU CAN'T HIDE YOUR OWN NAME ON THIS DEVICE.", lbList, "t-caption");
            else if (SvAccounts.Instance.IsHandleBlocked(reportHandle))
            {
                var unhide = Btn("UNHIDE ON THIS DEVICE", "sv-btn sv-btn--ghost", lbList, () =>
                {
                    SvAccounts.Instance.UnblockHandleLocal(reportHandle);
                    if (!string.IsNullOrEmpty(lastHiddenHandle) && !SvAccounts.Instance.IsHandleBlocked(lastHiddenHandle))
                        lastHiddenHandle = null;
                    ShowAcctToast("UNHIDDEN · " + (reportHandle ?? "").ToUpperInvariant());
                    FillReport();
                });
                unhide.style.marginLeft = 24; unhide.style.marginRight = 24; unhide.style.marginBottom = 12;
            }
            else
            {
                var hide = Btn("ALSO HIDE ON THIS DEVICE", "sv-btn sv-btn--ghost", lbList, () =>
                {
                    if (SvAccounts.Instance.IsOwnHandle(reportHandle)) { ShowAcctToast("CANNOT HIDE YOUR OWN NAME"); return; }
                    BeginHide(reportHandle, true);
                });
                hide.style.marginLeft = 24; hide.style.marginRight = 24; hide.style.marginBottom = 12;
            }
            Para("YOU CAN ALSO EMAIL " + contact + ".", lbList, "t-caption");
            var back = Btn("BACK", "sv-btn sv-btn--ghost", lbList, () => { reportStep = 0; RefreshLeaderboard(); });
            back.style.marginLeft = 24; back.style.marginRight = 24; back.style.marginBottom = 24;
        }

        // Hardware/chrome Back while the leaderboard is open: step out of hide-confirm or the report form
        // (step 2 → 1 → 0) without CloseMenus. Tab clicks cancel the form, then switch events.
        bool LeaderboardFormNavBack()
        {
            if (lbMenu == null || !IsOpen(lbMenu)) return false;
            if (reportBusy) return true;
            if (hideStep == 1) { EndHideConfirm(false); return true; }
            if (reportStep == 2) { reportStep = 1; reportError = null; FillReport(); return true; }
            if (reportStep == 1) { reportStep = 0; RefreshLeaderboard(); return true; }
            return false;
        }

        void BeginHide(string handle, bool fromReport = false)
        {
            if (string.IsNullOrEmpty(handle) || SvAccounts.Instance.IsOwnHandle(handle))
            {
                ShowAcctToast("CANNOT HIDE YOUR OWN NAME");
                return;
            }
            hideStep = 1; hideHandle = handle; hideFromReport = fromReport;
            FillHideConfirm();
        }

        void EndHideConfirm(bool apply)
        {
            string handle = hideHandle;
            bool fromReport = hideFromReport;
            hideStep = 0; hideHandle = null; hideFromReport = false;
            if (apply)
            {
                if (string.IsNullOrEmpty(handle) || SvAccounts.Instance.IsOwnHandle(handle))
                {
                    if (fromReport) FillReport();
                    else RefreshLeaderboard();
                    return;
                }
                SvAccounts.Instance.BlockHandleLocal(handle);
                lastHiddenHandle = handle;
                ShowAcctToast("HIDDEN ON THIS DEVICE · " + handle.ToUpperInvariant());
            }
            if (fromReport) FillReport();
            else RefreshLeaderboard();
        }

        void FillHideConfirm()
        {
            lbList.Clear();
            string name = (hideHandle ?? "").ToUpperInvariant();
            lbStatus.text = "HIDE · " + name;
            Para("HIDE " + name + " ON THIS DEVICE?", lbList, "t-label");
            Para("THEY'LL LEAVE YOUR TOP 10 ON THIS DEVICE ONLY. YOU CAN UNHIDE AFTER.", lbList, "t-caption");
            var go = Btn("HIDE ON THIS DEVICE", "sv-btn sv-btn--primary", lbList, () => EndHideConfirm(true));
            go.style.marginLeft = 24; go.style.marginRight = 24; go.style.marginBottom = 12;
            var cancel = Btn("CANCEL", "sv-btn sv-btn--ghost", lbList, () => EndHideConfirm(false));
            cancel.style.marginLeft = 24; cancel.style.marginRight = 24; cancel.style.marginBottom = 24;
        }

        void UndoLastHide()
        {
            if (string.IsNullOrEmpty(lastHiddenHandle)) return;
            SvAccounts.Instance.UnblockHandleLocal(lastHiddenHandle);
            ShowAcctToast("UNHIDDEN · " + lastHiddenHandle.ToUpperInvariant());
            lastHiddenHandle = null;
            RefreshLeaderboard();
        }

        void UnhideAll()
        {
            SvAccounts.Instance.UnblockAllLocal();
            lastHiddenHandle = null;
            ShowAcctToast("UNHIDDEN ALL ON THIS DEVICE");
            RefreshLeaderboard();
        }

        static string LakeLabel(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            foreach (var l in LAKES) if (l.id == id) return l.name;
            return id.Replace('_', ' ').Replace('-', ' ').ToUpperInvariant();
        }
        static string Ago(long ms)
        {
            if (ms <= 0) return "";
            var t = System.DateTimeOffset.FromUnixTimeMilliseconds(ms); var d = System.DateTimeOffset.UtcNow - t;
            if (d.TotalMinutes < 1) return "JUST NOW";
            if (d.TotalHours < 1) return (int)d.TotalMinutes + " MIN AGO";
            if (d.TotalDays < 1) return (int)d.TotalHours + " H AGO";
            return t.ToLocalTime().ToString("MMM d").ToUpperInvariant();
        }
    }
}
