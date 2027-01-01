using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.Accounts
{
    /// <summary>
    /// UI Toolkit dialogs for the leaderboard legal controls: the 13+ gate, the per-row Report / Block menu, the report reasons and the
    /// blocked-players list. Self-contained on purpose: it owns its own UIDocument (same PanelSettings as SkiViewUI, sorting order 40,
    /// above every game menu) so it needs no edit to the account/leaderboard screens beyond ONE line in the row builder
    /// (see DIEGO-APPLY.md "UI hook"): row.Add(SvModUi.RowActions(ev, rowData, refresh)).
    /// Every dialog is a modal scrim that swallows input. Built on a button press only; no Update loop, no per-frame allocation.
    /// If the panel asset is missing the age gate FAILS CLOSED (cancel) and Report falls back to email.
    /// </summary>
    public static class SvModUi
    {
        /// <summary>True while any dialog is open. Optional one-line hook: SkiViewUI.Blocks() { if (SvModUi.AnyOpen) return true; ... } so the game ignores taps behind a dialog.</summary>
        public static bool AnyOpen { get; private set; }

        static UIDocument doc; static VisualElement modal;
        static readonly Color Scrim = new Color(0f, 0f, 0f, 0.74f), Card = new Color(0.055f, 0.11f, 0.17f, 1f), Line = new Color(0.18f, 0.29f, 0.40f, 1f),
            Accent = new Color(0.18f, 0.62f, 0.95f, 1f), Btn = new Color(0.10f, 0.19f, 0.28f, 1f), Dim = new Color(0.72f, 0.80f, 0.88f, 1f);

        static bool EnsureRoot()
        {
            if (!Application.isPlaying) return false;
            if (doc != null) return true;
            var ps = Resources.Load<PanelSettings>("SkiViewUI/SV_Panel");
            if (ps == null) { Debug.LogWarning("[SkiView] SvModUi: Resources/SkiViewUI/SV_Panel missing"); return false; }
            var go = new GameObject("SvModUi"); UnityEngine.Object.DontDestroyOnLoad(go);
            doc = go.AddComponent<UIDocument>(); doc.panelSettings = ps; doc.sortingOrder = 40;
            return true;
        }

        public static void Close()
        {
            if (modal != null) { modal.RemoveFromHierarchy(); modal = null; }
            AnyOpen = false;
        }

        // ------------------------------------------------------------------ building blocks
        static VisualElement Open(string title)
        {
            Close();
            var root = doc.rootVisualElement;
            var scrim = new VisualElement(); scrim.pickingMode = PickingMode.Position;
            var ss = scrim.style; ss.position = Position.Absolute; ss.left = 0; ss.top = 0; ss.right = 0; ss.bottom = 0;
            ss.backgroundColor = Scrim; ss.alignItems = Align.Center; ss.justifyContent = Justify.Center;
            var card = new VisualElement(); var cs = card.style;
            cs.width = Length.Percent(88); cs.maxWidth = 700; cs.maxHeight = Length.Percent(90); cs.backgroundColor = Card;
            cs.paddingTop = 28; cs.paddingBottom = 24; cs.paddingLeft = 28; cs.paddingRight = 28;
            cs.borderTopLeftRadius = 14; cs.borderTopRightRadius = 14; cs.borderBottomLeftRadius = 14; cs.borderBottomRightRadius = 14;
            cs.borderTopWidth = 1; cs.borderBottomWidth = 1; cs.borderLeftWidth = 1; cs.borderRightWidth = 1;
            cs.borderTopColor = Line; cs.borderBottomColor = Line; cs.borderLeftColor = Line; cs.borderRightColor = Line;
            var t = Text(title, 26, Color.white, true); t.style.marginBottom = 14; card.Add(t);
            scrim.Add(card); root.Add(scrim); modal = scrim; AnyOpen = true;
            return card;
        }

        static Label Text(string s, int size, Color c, bool bold = false)
        {
            var l = new Label(s); var st = l.style; st.fontSize = size; st.color = c; st.whiteSpace = WhiteSpace.Normal;
            if (bold) st.unityFontStyleAndWeight = FontStyle.Bold;
            st.marginBottom = 10; l.pickingMode = PickingMode.Ignore; return l;
        }

        static Button AddBtn(VisualElement parent, string label, bool primary, Action click)
        {
            var b = new Button(click) { text = label }; var st = b.style;
            st.height = 56; st.minWidth = 160; st.marginTop = 8; st.fontSize = 20; st.color = Color.white;
            st.backgroundColor = primary ? Accent : Btn; st.unityFontStyleAndWeight = FontStyle.Bold;
            st.borderTopLeftRadius = 10; st.borderTopRightRadius = 10; st.borderBottomLeftRadius = 10; st.borderBottomRightRadius = 10;
            parent.Add(b); return b;
        }

        static bool Ready(Action onFail) { if (EnsureRoot()) return true; onFail?.Invoke(); return false; }

        // ------------------------------------------------------------------ 13+ gate
        /// <summary>Default for SvAgeGate.Ui. Blocking: the box starts unchecked and CONTINUE stays disabled until it is checked.</summary>
        public static void ShowAgeGateDefault(Action onConfirm, Action onCancel)
        {
            if (!Ready(onCancel)) return;
            var card = Open("BEFORE YOU SIGN IN");
            card.Add(Text("The online leaderboard is for players aged 13 and over. You can always play as a guest: guest play stays on your device and uploads nothing.", 20, Dim));
            var box = new Toggle("I am at least 13 years old"); box.value = false;
            box.style.marginTop = 10; box.style.marginBottom = 10; box.style.fontSize = 22; box.style.color = Color.white;
            card.Add(box);
            card.Add(Text("We keep only that you confirmed, and when. We do not ask for or store your birthdate.", 16, Dim));
            Button go = null;
            go = AddBtn(card, "CONTINUE", true, () => { Close(); onConfirm?.Invoke(); });
            go.SetEnabled(false);
            box.RegisterValueChangedCallback(e => go.SetEnabled(e.newValue));
            AddBtn(card, "PLAY AS A GUEST", false, () => { Close(); onCancel?.Invoke(); });
            AddBtn(card, "PRIVACY POLICY", false, () => Application.OpenURL(SvLbLegal.PrivacyUrl));
        }

        // ------------------------------------------------------------------ per-row Report / Block
        /// <summary>
        /// The small button for a leaderboard row (nothing for the player's own row). Add it to every row the account screen builds.
        /// <paramref name="ev"/> = "slalom" | "trick" | "jump". <paramref name="changed"/> runs after a block / unblock so the screen can re-draw.
        /// </summary>
        public static VisualElement RowActions(string ev, SvLbRow row, Action changed)
        {
            var spacer = new VisualElement();
            if (!SvLbLegal.On || row == null || row.me || string.IsNullOrEmpty(row.handle) || SvBlockList.Key(row.pid) == null) return spacer;   // no server player id (older Worker) = no Report/Block: they must target the id, never the name
            var b = new Button(() => ShowRowMenu(ev, row, changed)) { text = "..." };
            b.name = "svRowActions"; var st = b.style;
            st.minWidth = 56; st.minHeight = 48; st.fontSize = 22; st.color = Color.white; st.backgroundColor = Btn; st.marginLeft = 8;
            return b;
        }

        public static void ShowRowMenu(string ev, SvLbRow row, Action changed)
        {
            if (row == null || !Ready(null)) return;
            var card = Open(row.handle ?? "PLAYER");
            card.Add(Text("Hide this name from your boards, or tell us it breaks the rules.", 18, Dim));
            AddBtn(card, "REPORT THIS NAME", false, () => ShowReasons(ev, row, changed));
            bool blocked = SvBlockList.IsBlocked(row.pid);
            AddBtn(card, blocked ? "UNBLOCK" : "BLOCK (HIDE FOR ME)", false, () => { if (blocked) SvBlockList.Unblock(row.pid); else SvBlockList.Block(row.pid, row.handle); Close(); changed?.Invoke(); });
            AddBtn(card, "CANCEL", false, Close);
        }

        static void ShowReasons(string ev, SvLbRow row, Action changed)
        {
            var card = Open("REPORT " + (row.handle ?? ""));
            card.Add(Text("Why are you reporting this name?", 18, Dim));
            foreach (SvReports.Reason r in Enum.GetValues(typeof(SvReports.Reason)))
            {
                var reason = r;
                AddBtn(card, SvReports.Label(r), false, () => SendReport(ev, row, reason, changed));
            }
            AddBtn(card, "CANCEL", false, Close);
        }

        static void SendReport(string ev, SvLbRow row, SvReports.Reason reason, Action changed)
        {
            if (SvAccounts.Instance != null && SvAccounts.Instance.SignedIn && !SvAgeGate.Confirmed) { SvAgeGate.Request(() => SendReport(ev, row, reason, changed)); return; }   // signed in before the 13+ gate existed: ask once, then send
            if (!SvReports.CanSend)
            {   // guest (or no 13+ confirmation yet): no upload; offer the published contact
                var g = Open("SIGN IN TO REPORT");
                g.Add(Text("Reports go to the moderators from your account. As a guest you can email us instead: " + SvLbLegal.SupportEmail, 18, Dim));
                AddBtn(g, "EMAIL A REPORT", true, () => { SvReports.OpenMail(ev, row); Close(); });
                AddBtn(g, "BLOCK THIS PLAYER", false, () => { SvBlockList.Block(row.pid, row.handle); Close(); changed?.Invoke(); });
                AddBtn(g, "CLOSE", false, Close);
                return;
            }
            var wait = Open("SENDING REPORT");
            wait.Add(Text("One moment…", 18, Dim));
            SvReports.Send(ev, row, reason, (ok, msg) =>
            {
                if (!Ready(null)) return;
                var done = Open(ok ? "REPORT SENT" : "COULDN'T SEND");
                done.Add(Text(msg, 18, Dim));
                if (ok) done.Add(Text("A moderator will review it. Hateful, sexual or threatening names are hidden within 24 hours.", 16, Dim));
                AddBtn(done, "BLOCK THIS PLAYER TOO", false, () => { SvBlockList.Block(row.pid, row.handle); Close(); changed?.Invoke(); });
                AddBtn(done, "CLOSE", true, Close);
            });
        }

        // ------------------------------------------------------------------ blocked players
        public static void ShowBlockedList(Action changed)
        {
            if (!Ready(null)) return;
            var card = Open("BLOCKED PLAYERS");
            var pids = new List<string>(); var names = new List<string>(); SvBlockList.Snapshot(pids, names);
            if (pids.Count == 0) card.Add(Text("You haven't blocked anyone.", 18, Dim));
            var sv = new ScrollView(); sv.style.maxHeight = 360; card.Add(sv);
            for (int i = 0; i < pids.Count; i++)
            {
                string id = pids[i], nm = names[i]; var line = new VisualElement(); line.style.flexDirection = FlexDirection.Row; line.style.alignItems = Align.Center; line.style.justifyContent = Justify.SpaceBetween;
                var l = Text(string.IsNullOrEmpty(nm) ? "PLAYER" : nm, 20, Color.white); l.style.marginBottom = 0; line.Add(l);
                var u = AddBtn(line, "UNBLOCK", false, null); u.style.minWidth = 140;
                u.clicked += () => { SvBlockList.Unblock(id); line.RemoveFromHierarchy(); changed?.Invoke(); };
                sv.Add(line);
            }
            AddBtn(card, "CLOSE", true, Close);
        }
    }
}
