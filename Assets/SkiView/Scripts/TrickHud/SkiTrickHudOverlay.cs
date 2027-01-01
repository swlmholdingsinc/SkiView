#if SKIVIEW_TRICK_HUD
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using SkiView.UI;

namespace SkiView.TrickHud
{
    /// <summary>W3-08 Trick Readability HUD overlay (SKIVIEW_TRICK_HUD compile define; runtime ?trickhud=0|1 / env SKIVIEW_TRICK_HUD=0|1, default on
    /// when compiled). Self-boots after scene load (no hook in any r12 file). Per frame (LateUpdate): read-only snapshot -> TrickHudCore.Tick ->
    /// ticker feed from new log entries -> UI writes only on change (quantised). Draws, top-left under the trick pass timer: FWD/BACK pill,
    /// gold REV bar (1.2 s), cyan wake-crest pip; a 3-chip credited-trick ticker under it. Quick Trick Sheet: a TRICK SHEET button injected into
    /// Pause > Controls and Tricks Setup (cold path, polled only while a menu is open) opens a modal over the menus.</summary>
    [DefaultExecutionOrder(10040)]
    public sealed class SkiTrickHudOverlay : MonoBehaviour
    {
        public static bool Enabled; static bool parsed; static SkiTrickHudOverlay inst;
        SkiViewGame game; readonly TrickHudCore core = new TrickHudCore(); readonly TrickTicker ticker = new TrickTicker(); ThLive live;
        string[] codes; int seqSeen, logSeen, clearSeen, seekT, attachT, pollT; bool hudV2, primed;
        VisualElement root, layer, row, revBox, revFill, pip, sheet, sheetW3; Label stance; readonly VisualElement[] chip = new VisualElement[TrickTicker.Slots]; readonly Label[] chipL = new Label[TrickTicker.Slots];
        VisualElement hostHelp, hostSetup; SheetState sheetState;
        // dirty caches
        sbyte cVis = -1, cBack = -1, cRev = -1, cPip = -1, cSheet = -1; int cRevQ = -1, cPipA = -1, cPipS = -1, cTickV = -1;
        static readonly string FWD = "FWD", BACK = "BACK";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!parsed)
            {
                parsed = true;
                Enabled = TrickHudFlag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_TRICK_HUD"), SkiViewArgs.Get("trickhud"));
                Debug.Log("[SkiView] trick hud " + (Enabled ? "on" : "off (?trickhud=0 / SKIVIEW_TRICK_HUD=0)"));
            }
            if (!Enabled || inst != null) return;
            var go = new GameObject("SkiTrickHud"); DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiTrickHudOverlay>();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (inst != null) inst.Detach(); }
        void Awake() { codes = System.Enum.GetNames(typeof(SkiViewGame.TrickCode)); }
        void OnDestroy() { if (inst == this) inst = null; SceneManager.sceneLoaded -= OnScene; }
        void Detach() { game = null; primed = false; core.Reset(); ticker.Clear(); sheetState.Close(); }

        void LateUpdate()
        {
            if (game == null && !Seek()) return;
            if ((layer == null || layer.panel == null) && --attachT <= 0) { attachT = 30; Attach(); }
            if (layer == null) return;
            var ui = SkiViewUI.Instance;
            bool menu = ui != null && ui.MenuOpen;
            game.TrickHudRead(ref live);
            if (!primed) { primed = true; seqSeen = live.seqCount; logSeen = live.logCount; clearSeen = core.ClearSerial; }
            core.Tick(in live, Time.unscaledDeltaTime, SkiViewGame.ReducedMotion, menu);
            if (core.ClearSerial != clearSeen) { clearSeen = core.ClearSerial; ticker.Clear(); }
            Feed();
            if (menu && --pollT <= 0) { pollT = 15; PollMenus(); }
            else if (!menu && sheetState.Open) sheetState.Close();
            Apply();
        }

        bool Seek()
        {
            if (--seekT > 0) return false;
            seekT = 30; game = FindFirstObjectByType<SkiViewGame>(); primed = false;
            return game != null;
        }

        /// <summary>New attempts since the last frame: store deck sequence entries, then W3 rules log entries (credited / repeat only).</summary>
        void Feed()
        {
            if (live.seqCount < seqSeen) seqSeen = 0;
            if (live.logCount < logSeen) logSeen = 0;
            for (; seqSeen < live.seqCount; seqSeen++)
                if (SeqParse.Try(game.TrickHudSeq(seqSeen), codes, out int c, out int p, out ChipKind k)) ticker.Push(codes[c], p, k);
            for (; logSeen < live.logCount; logSeen++)
            {
                if (!game.TrickHudLog(logSeen, out string code, out int p, out bool credited, out bool rev, out bool rep) || code == null) continue;
                int skip = rev && code.Length > 1 && code[0] == 'R' ? 1 : 0;
                if (credited) ticker.Push(code, p, rev ? ChipKind.Reverse : ChipKind.New, skip);
                else if (rep) ticker.Push(code, 0, ChipKind.Repeat, skip);
            }
        }

        // ---------------- UI (cold: Attach / sheet build / menu poll) ----------------
        static Color Col(uint c) { return new Color(TrickHudTokens.R(c), TrickHudTokens.G(c), TrickHudTokens.B(c), TrickHudTokens.A(c)); }
        static void Glass(VisualElement e, float radius)
        {
            var s = e.style; s.backgroundColor = Col(TrickHudTokens.Glass);
            s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = Col(TrickHudTokens.GlassEdge);
            s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 1;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = radius;
        }
        static Label Lab(VisualElement parent, string text, float size, uint color)
        {
            var l = new Label(text); l.AddToClassList("t-hud-val");
            l.style.fontSize = size; l.style.color = Col(color); l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0; l.style.paddingLeft = l.style.paddingRight = 0;
            l.pickingMode = PickingMode.Ignore; parent.Add(l); return l;
        }
        static VisualElement Box(VisualElement parent, string name) { var e = new VisualElement { name = name, pickingMode = PickingMode.Ignore }; parent.Add(e); return e; }

        void Attach()
        {
            var ui = SkiViewUI.Instance; if (ui == null) return;
            var doc = ui.GetComponent<UIDocument>(); if (doc == null || doc.rootVisualElement == null) return;
            var hud = doc.rootVisualElement.Q(className: "sv-hud"); var safe = hud != null ? hud.Q(className: "sv-safe") : null;
            if (safe == null) return;
            if (layer != null) layer.RemoveFromHierarchy();
            if (sheet != null) sheet.RemoveFromHierarchy();
            root = doc.rootVisualElement;
            hudV2 = safe.Q("hv2-band") != null;   // HUD v2 built and runtime-on: pair with its layout (no compile dependency)
            float scale = TrickHudLayout.PanelScale(Screen.width, Screen.height);
            bool phone = Application.isMobilePlatform || Mathf.Min(Screen.width, Screen.height) <= 520;
            float fBadge = TrickHudLayout.Font(TrickHudTokens.BadgeFont, Screen.dpi, scale, phone), fChip = TrickHudLayout.Font(TrickHudTokens.ChipFont, Screen.dpi, scale, phone);

            layer = Box(safe, "th-layer");   // appended last: above the HUD v2 band / legacy plates; inherits SafeAreaRoot insets and panel scale
            layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.top = 0; layer.style.right = 0; layer.style.bottom = 0;
            layer.RegisterCallback<GeometryChangedEvent>(OnGeom);

            row = Box(layer, "th-row"); row.style.position = Position.Absolute; row.style.left = 0; row.style.top = TrickHudLayout.RowTop(hudV2);
            row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center;
            var pill = Box(row, "th-stance"); Glass(pill, TrickHudTokens.Radius); pill.style.paddingLeft = pill.style.paddingRight = TrickHudTokens.PillPadX; pill.style.paddingTop = pill.style.paddingBottom = TrickHudTokens.PillPadY;
            stance = Lab(pill, FWD, fBadge, TrickHudTokens.Text);
            revBox = Box(row, "th-rev"); Glass(revBox, TrickHudTokens.Radius); revBox.style.marginLeft = TrickHudTokens.Gap; revBox.style.flexDirection = FlexDirection.Row; revBox.style.alignItems = Align.Center;
            revBox.style.paddingLeft = revBox.style.paddingRight = 14; revBox.style.paddingTop = revBox.style.paddingBottom = TrickHudTokens.PillPadY;
            Lab(revBox, "REV", fChip, TrickHudTokens.Gold).style.marginRight = 10;
            var track = Box(revBox, "th-rev-track"); track.style.width = TrickHudTokens.BarW; track.style.height = TrickHudTokens.BarH; track.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            track.style.borderTopLeftRadius = track.style.borderTopRightRadius = track.style.borderBottomLeftRadius = track.style.borderBottomRightRadius = TrickHudTokens.BarH * 0.5f;
            revFill = Box(track, "th-rev-fill"); revFill.style.height = TrickHudTokens.BarH; revFill.style.backgroundColor = Col(TrickHudTokens.Gold);
            revFill.style.borderTopLeftRadius = revFill.style.borderTopRightRadius = revFill.style.borderBottomLeftRadius = revFill.style.borderBottomRightRadius = TrickHudTokens.BarH * 0.5f;
            pip = Box(row, "th-crest"); float ps = TrickHudTokens.PipSize; pip.style.width = pip.style.height = ps; pip.style.marginLeft = TrickHudTokens.Gap;
            pip.style.backgroundColor = Col(TrickHudTokens.Accent);
            pip.style.borderTopLeftRadius = pip.style.borderTopRightRadius = pip.style.borderBottomLeftRadius = pip.style.borderBottomRightRadius = ps * 0.5f;
            pip.style.borderTopWidth = pip.style.borderBottomWidth = pip.style.borderLeftWidth = pip.style.borderRightWidth = 2;
            pip.style.borderTopColor = pip.style.borderBottomColor = pip.style.borderLeftColor = pip.style.borderRightColor = new Color(0.75f, 0.97f, 1f, 0.9f);

            for (int i = 0; i < TrickTicker.Slots; i++)
            {
                var b = Box(layer, "th-chip" + i); Glass(b, 14f); b.style.position = Position.Absolute; b.style.left = 0; b.style.top = TrickHudLayout.ChipTop(hudV2, i);
                b.style.paddingLeft = b.style.paddingRight = 14; b.style.paddingTop = b.style.paddingBottom = 5; b.style.borderLeftWidth = 4;
                b.style.opacity = 1f - 0.22f * i;   // newest brightest
                chip[i] = b; chipL[i] = Lab(b, "", fChip, TrickHudTokens.Text);
            }
            BuildSheet(phone ? Mathf.Max(fChip, 22f) : TrickHudTokens.SheetFont);
            cVis = cBack = cRev = cPip = cSheet = -1; cRevQ = cPipA = cPipS = cTickV = -1;
            Debug.Log("[SkiView] trick hud: attached hudv2=" + (hudV2 ? "on" : "off") + " row=" + TrickHudLayout.RowTop(hudV2) + "px");
        }

        void OnGeom(GeometryChangedEvent e)
        {
            var r = TrickHudLayout.Band(e.newRect.width, e.newRect.height);
            row.style.left = r.x; for (int i = 0; i < chip.Length; i++) chip[i].style.left = r.x;
        }

        void BuildSheet(float font)
        {
            sheet = new VisualElement { name = "th-sheet" }; sheet.style.position = Position.Absolute; sheet.style.left = 0; sheet.style.top = 0; sheet.style.right = 0; sheet.style.bottom = 0;
            sheet.style.backgroundColor = new Color(0f, 0f, 0f, 0.72f); sheet.style.alignItems = Align.Center; sheet.style.justifyContent = Justify.Center; sheet.style.display = DisplayStyle.None;
            var card = Box(sheet, "th-sheet-card"); card.pickingMode = PickingMode.Position; Glass(card, 24f); card.style.backgroundColor = new Color(0.04f, 0.08f, 0.12f, 0.97f);
            card.style.width = Length.Percent(88); card.style.maxWidth = 1500; card.style.maxHeight = Length.Percent(88); card.style.paddingLeft = card.style.paddingRight = 28; card.style.paddingTop = card.style.paddingBottom = 20;
            var head = Box(card, "th-sheet-head"); head.style.flexDirection = FlexDirection.Row; head.style.alignItems = Align.Center; head.style.justifyContent = Justify.SpaceBetween;
            Lab(head, "QUICK TRICK SHEET", font + 10, TrickHudTokens.Text);
            var close = new Button(() => sheetState.Close()) { name = "th-sheet-close", text = "CLOSE" }; close.AddToClassList("sv-btn"); close.AddToClassList("sv-btn--sm"); head.Add(close);
            var cols = Box(card, "th-sheet-cols"); cols.style.flexDirection = FlexDirection.Row; cols.style.marginTop = 10; cols.style.marginBottom = 4;
            HeadRow(cols, font);
            var sv = new ScrollView(ScrollViewMode.Vertical); sv.style.flexGrow = 1; sv.style.flexShrink = 1; card.Add(sv);
            var c = sv.contentContainer; byte g = 255;
            for (int i = 0; i < TrickSheet.Rows.Length; i++)
            {
                var r = TrickSheet.Rows[i];
                if (r.group != g) { g = r.group; Lab(c, TrickSheet.GroupName[g], font - 2, TrickHudTokens.Accent).style.marginTop = 12; }
                Row(c, font, r.name, r.code, r.pts > 0 ? r.pts.ToString() : "\u2014", r.touch, r.keys, "\u2014");
            }
            sheetW3 = Box(c, "th-sheet-w3"); sheetW3.style.display = DisplayStyle.None;
            Lab(sheetW3, "PRO CHORDS (W3 TRICK KEYS ON)", font - 2, TrickHudTokens.Accent).style.marginTop = 12;
            for (int i = 0; i < SkiView.Wave3.W3TrickKeys.Rows.Length; i++)
            {
                var k = SkiView.Wave3.W3TrickKeys.Rows[i]; int ti = SkiView.Wave3.W3TrickRules.IndexOf(k.code);
                string pts = ti >= 0 ? SkiView.Wave3.W3TrickRules.Table[ti].bas.ToString() : "\u2014";
                Row(sheetW3, font, k.name.ToUpperInvariant(), k.code, pts, "\u2014", Chord(k, false), Chord(k, true));
            }
            Lab(c, "Reverse: same trick turned the other way, right after the basic lands (gold REV bar). Repeats score 0 (grey chip).", font - 4, TrickHudTokens.TextDim).style.marginTop = 14;
            root.Add(sheet);   // last child of the panel root: above every menu
        }
        static string Chord(SkiView.Wave3.W3KeyRow k, bool pad)
        {
            var R = SkiView.Wave3.W3KeyRole.Toe; string s = "";
            void M(SkiView.Wave3.W3KeyMods m, SkiView.Wave3.W3KeyRole role) { if ((k.mods & m) == 0) return; string b = pad ? PadName(SkiView.Wave3.W3TrickKeys.BindPad(role)) : SkiView.Wave3.W3TrickKeys.BindKey(role); s += (s.Length > 0 ? " + " : "HOLD ") + b; }
            M(SkiView.Wave3.W3KeyMods.Toe, R); M(SkiView.Wave3.W3KeyMods.SkiLine, SkiView.Wave3.W3KeyRole.SkiLine);
            M(SkiView.Wave3.W3KeyMods.BackFlip, SkiView.Wave3.W3KeyRole.BackFlip); M(SkiView.Wave3.W3KeyMods.FrontFlip, SkiView.Wave3.W3KeyRole.FrontFlip);
            string spin = pad ? "R-STICK" : SkiView.Wave3.W3TrickKeys.BindKey(SkiView.Wave3.W3KeyRole.SpinCCW) + "/" + SkiView.Wave3.W3TrickKeys.BindKey(SkiView.Wave3.W3KeyRole.SpinCW);
            return (s.Length > 0 ? s + " \u00B7 " : "") + spin + " \u00D7" + k.n;
        }
        static string PadName(string jb)
        {
            switch (jb) { case "JoystickButton0": return "A"; case "JoystickButton1": return "B"; case "JoystickButton2": return "X"; case "JoystickButton3": return "Y"; case "JoystickButton4": return "LB"; default: return jb; }
        }
        static void HeadRow(VisualElement p, float font)
        {
            Cell(p, "TRICK", font - 4, 34, TrickHudTokens.TextDim); Cell(p, "CODE", font - 4, 10, TrickHudTokens.TextDim); Cell(p, "PTS", font - 4, 8, TrickHudTokens.TextDim);
            Cell(p, "TOUCH (DECK)", font - 4, 18, TrickHudTokens.TextDim); Cell(p, "KEYBOARD", font - 4, 18, TrickHudTokens.TextDim); Cell(p, "GAMEPAD", font - 4, 12, TrickHudTokens.TextDim);
        }
        static void Row(VisualElement p, float font, string name, string code, string pts, string touch, string keys, string pad)
        {
            var r = Box(p, null); r.style.flexDirection = FlexDirection.Row; r.style.paddingTop = r.style.paddingBottom = 4;
            r.style.borderBottomWidth = 1; r.style.borderBottomColor = new Color(1f, 1f, 1f, 0.08f);
            Cell(r, name, font, 34, TrickHudTokens.Text); Cell(r, code, font, 10, TrickHudTokens.Accent); Cell(r, pts, font, 8, TrickHudTokens.Gold);
            Cell(r, touch, font - 2, 18, TrickHudTokens.TextDim); Cell(r, keys, font - 2, 18, TrickHudTokens.TextDim); Cell(r, pad, font - 2, 12, TrickHudTokens.TextDim);
        }
        static void Cell(VisualElement p, string t, float font, float pct, uint color)
        {
            var l = Lab(p, t, font, color); l.style.width = Length.Percent(pct); l.style.whiteSpace = WhiteSpace.Normal; l.style.paddingRight = 8;
        }

        /// <summary>Cold path (menu open, every 15 frames): inject TRICK SHEET into Pause > Controls (help header) and Tricks Setup (POINT VALUES row);
        /// close the sheet when its host menu closes (Esc / back / resume).</summary>
        void PollMenus()
        {
            if (root == null) return;
            var table = root.Q(className: "sv-help19__table");
            var helpMenu = Ancestor(table, "sv-menu");
            if (helpMenu != null && helpMenu.Q("th-sheet-btn-help") == null)
            {
                var right = helpMenu.Q(className: "sv-header__right");
                if (right != null) { var b = new Button(() => sheetState.Toggle(SheetState.FromControls)) { name = "th-sheet-btn-help", text = "TRICK SHEET" }; b.AddToClassList("sv-btn"); b.AddToClassList("sv-btn--sm"); right.Add(b); }
            }
            hostHelp = helpMenu;
            hostSetup = null;
            root.Query<Label>(className: "sv-pts-chip").ForEach(l => { var m = Ancestor(l, "sv-menu"); if (m != null && m.ClassListContains("sv-menu--open") && l.text != null && l.text.StartsWith("S40")) { hostSetup = m; var rowEl = l.parent; if (rowEl != null && rowEl.Q("th-sheet-btn-setup") == null) { var b = new Button(() => sheetState.Toggle(SheetState.FromSetup)) { name = "th-sheet-btn-setup", text = "TRICK SHEET" }; b.AddToClassList("sv-btn"); b.AddToClassList("sv-btn--sm"); rowEl.Add(b); } } });
            var host = sheetState.Host == SheetState.FromControls ? hostHelp : sheetState.Host == SheetState.FromSetup ? hostSetup : null;
            sheetState.Follow(host != null && host.ClassListContains("sv-menu--open"));
            if (sheetW3 != null) sheetW3.style.display = SkiViewGame.TrickHudW3Keys ? DisplayStyle.Flex : DisplayStyle.None;
        }
        static VisualElement Ancestor(VisualElement e, string cls) { for (var p = e; p != null; p = p.parent) if (p.ClassListContains(cls)) return p; return null; }

        // ---------------- per frame: writes only on change ----------------
        static void Show(VisualElement e, ref sbyte last, bool on) { sbyte v = (sbyte)(on ? 1 : 0); if (v == last) return; last = v; e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; }

        void Apply()
        {
            Show(layer, ref cVis, core.Visible);
            Show(sheet, ref cSheet, sheetState.Open);
            if (!core.Visible) return;
            sbyte b = (sbyte)(core.Back ? 1 : 0);
            if (b != cBack) { cBack = b; stance.text = core.Back ? BACK : FWD; stance.style.color = Col(core.Back ? TrickHudTokens.Warn : TrickHudTokens.Text); }
            Show(revBox, ref cRev, core.RevActive);
            int q = (int)(core.RevFrac * 64f + 0.5f); if (q != cRevQ) { cRevQ = q; revFill.style.width = TrickHudTokens.BarW * q / 64f; }
            Show(pip, ref cPip, core.CrestOpen || core.CrestAlpha > 0.01f);
            int a = (int)(core.CrestAlpha * 32f + 0.5f); if (a != cPipA) { cPipA = a; pip.style.opacity = a / 32f; }
            int s = (int)(core.CrestScale * 64f + 0.5f); if (s != cPipS) { cPipS = s; float f = s / 64f; pip.style.scale = new Scale(new Vector3(f, f, 1f)); }
            if (ticker.Version != cTickV)
            {
                cTickV = ticker.Version;
                for (int i = 0; i < TrickTicker.Slots; i++)
                {
                    bool on = i < ticker.Count; chip[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None; if (!on) continue;
                    chipL[i].text = ticker.Text(i); var col = Col(TrickHudTokens.ChipColor(ticker.Kind(i)));
                    chip[i].style.borderLeftColor = col; chipL[i].style.color = col;
                }
            }
        }
    }
}
#endif
