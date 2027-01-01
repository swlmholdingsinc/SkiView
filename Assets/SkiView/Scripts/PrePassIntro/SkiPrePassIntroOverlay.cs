#if SKIVIEW_PREPASS_INTRO
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using SkiView.UI;

namespace SkiView.PrePassIntro
{
    /// <summary>Optional round / seed context for the top row. Pro Tour Season (Wave 4 R1) may set these before a round starts;
    /// default null / 0 = "PRO TOUR" and no seed. Nothing in r12 writes them.</summary>
    public static class IntroContext
    {
        public static string Round; public static int Seed;
    }

    sealed class IntroPlayerPrefs : IIntroPrefs
    {
        public bool Has(string key) { return PlayerPrefs.HasKey(key); }
        public int GetInt(string key, int def) { return PlayerPrefs.GetInt(key, def); }
        public float GetFloat(string key, float def) { return PlayerPrefs.GetFloat(key, def); }
    }

    /// <summary>Wave 4 B1 Pre-Pass Skier Intro Card (SKIVIEW_PREPASS_INTRO compile define; runtime ?intro=0|1 / env SKIVIEW_PREPASS_INTRO=0|1,
    /// default on when compiled). Self-boots after scene load (no hook line in any r12 file), reads game / UI state read-only in
    /// LateUpdate and draws one bottom-left broadcast card, appended LAST to the HUD safe box (.sv-safe): inherits notch insets and
    /// panel scale, PickingMode.Ignore everywhere so steering / taps pass straight through. Never pauses or delays the run.
    /// Built once at attach and hidden via DisplayStyle.None; text written only when the card fires (run start); per frame 0 B.</summary>
    [DefaultExecutionOrder(10040)]
    public sealed class SkiPrePassIntroOverlay : MonoBehaviour
    {
        public static bool Enabled; static bool parsed, capture; static SkiPrePassIntroOverlay inst;
        SkiViewGame game; readonly IntroDirector dir = new IntroDirector(); readonly IIntroPrefs prefs = new IntroPlayerPrefs();
        PpiLive live; IntroFrame frame; IntroLines lines; bool axes; int seekT, attachT, aq = -1; float ox = float.NaN; sbyte vis = -1, visPb = -1;
        VisualElement layer, card, titleEl, keyStrip, pill1, pill2, row2; Label tl, tr, nameL, pbL, pill1L, pill2a, pill2b;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!parsed)
            {
                parsed = true;
                Enabled = IntroFlag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_PREPASS_INTRO"), SkiViewArgs.Get("intro"));
                capture = SkiViewArgs.Get("clean") != null || SkiViewArgs.Get("title") == "0";   // automated captures: never shown
                Debug.Log("[SkiView] pre-pass intro " + (Enabled ? (capture ? "on (capture: suppressed)" : "on") : "off (?intro=0 / SKIVIEW_PREPASS_INTRO=0)"));
            }
            if (!Enabled || inst != null) return;
            var go = new GameObject("SkiPrePassIntro"); DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiPrePassIntroOverlay>();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (inst != null) inst.Detach(); }
        void OnDestroy() { if (inst == this) inst = null; SceneManager.sceneLoaded -= OnScene; }
        const string OpenCls = "sv-menu--open", AxH = "Horizontal", AxV = "Vertical";
        void Awake() { axes = HasAxis(AxH) && HasAxis(AxV); }
        static bool HasAxis(string a) { try { Input.GetAxisRaw(a); return true; } catch (System.ArgumentException) { return false; } }
        void Detach() { game = null; layer = null; dir.Reset(); }

        void LateUpdate()
        {
            if (game == null && !Seek()) return;
            if ((layer == null || layer.panel == null) && --attachT <= 0) { attachT = 30; Attach(); }
            var ui = SkiViewUI.Instance;
            game.PrePassIntroRead(ref live);
            frame.ev = (IntroEvent)live.ev; frame.atRunStart = live.atRunStart;
            frame.menu = ui != null && ui.MenuOpen;
            frame.title = titleEl != null && titleEl.ClassListContains(OpenCls);
            frame.tutorial = ui != null && ui.TutorialRunning;
            frame.clinic = SkiViewClinic.Active;
            frame.capture = capture || layer == null;   // no HUD to draw on yet: consume the arm silently, never pop late
            frame.reduced = SkiViewGame.ReducedMotion;
            frame.dt = Time.unscaledDeltaTime;
            frame.input = dir.Card.Visible && AnyInput();
            if (dir.Tick(in frame)) Fill();
            Apply();
        }

        bool Seek()
        {
            if (--seekT > 0) return false;
            seekT = 30; game = FindFirstObjectByType<SkiViewGame>();
            return game != null;
        }

        bool AnyInput()
        {
            if (Input.anyKeyDown) return true;   // keys, Space, mouse buttons, A / Cross (joystick buttons)
            for (int i = 0; i < Input.touchCount; i++) if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
            return axes && (Mathf.Abs(Input.GetAxisRaw(AxH)) > 0.5f || Mathf.Abs(Input.GetAxisRaw(AxV)) > 0.5f);
        }

        // ---------------- UI ----------------
        static Color Col(uint c) { return new Color(IntroTokens.R(c), IntroTokens.G(c), IntroTokens.B(c), IntroTokens.A(c)); }
        static VisualElement Box(VisualElement parent, string name)
        {
            var e = new VisualElement { name = name, pickingMode = PickingMode.Ignore }; parent.Add(e); return e;
        }
        static Label Lab(VisualElement parent, string cls, float size, uint color, bool bold)
        {
            var l = new Label(""); l.AddToClassList(cls); l.pickingMode = PickingMode.Ignore;
            l.style.fontSize = size; l.style.color = Col(color); l.style.whiteSpace = WhiteSpace.NoWrap;
            if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0; l.style.paddingLeft = l.style.paddingRight = 0;
            parent.Add(l); return l;
        }
        static VisualElement Row(VisualElement parent, float gapTop)
        {
            var r = Box(parent, null); r.style.flexDirection = FlexDirection.Row; r.style.alignItems = Align.Center; r.style.marginTop = gapTop; return r;
        }
        static void Spacer(VisualElement row) { var s = Box(row, null); s.style.flexGrow = 1; s.style.minWidth = 32; }
        static VisualElement Pill(VisualElement parent, float left)
        {
            var p = Box(parent, null); var s = p.style; p.style.flexDirection = FlexDirection.Row;
            s.backgroundColor = Col(IntroTokens.Pill); s.marginLeft = left;
            s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = Col(IntroTokens.Gold);
            s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = IntroTokens.PillBorder;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 4;
            s.paddingLeft = s.paddingRight = IntroTokens.PillPadX; s.paddingTop = s.paddingBottom = IntroTokens.PillPadY;
            return p;
        }

        void Attach()
        {
            var ui = SkiViewUI.Instance; if (ui == null) return;
            var doc = ui.GetComponent<UIDocument>(); if (doc == null || doc.rootVisualElement == null) return;
            var root = doc.rootVisualElement;
            var hud = root.Q(className: "sv-hud"); var safe = hud != null ? hud.Q(className: "sv-safe") : null;
            if (safe == null) return;
            if (layer != null) layer.RemoveFromHierarchy();
            titleEl = root.Q("title"); keyStrip = safe.Q(className: "sv-keys19");

            layer = Box(safe, "ppi-layer");   // appended last: above HUD v2 / legacy plates, inside the notch-safe box
            layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.right = 0; layer.style.top = 0; layer.style.bottom = 0;
            card = Box(layer, "ppi-card"); var cs = card.style;
            cs.position = Position.Absolute; cs.left = IntroTokens.LeftPx; cs.bottom = IntroTokens.BottomPx;
            cs.backgroundColor = Col(IntroTokens.Plate); cs.borderTopLeftRadius = cs.borderTopRightRadius = cs.borderBottomLeftRadius = cs.borderBottomRightRadius = 8;
            cs.paddingLeft = IntroTokens.StripPx + IntroTokens.PadX; cs.paddingRight = IntroTokens.PadX; cs.paddingTop = cs.paddingBottom = IntroTokens.PadY;
            cs.display = DisplayStyle.None; cs.opacity = 0f;
            var strip = Box(card, "ppi-strip"); strip.AddToClassList("sv-strip"); strip.AddToClassList("sv-strip--gold");
            strip.style.position = Position.Absolute; strip.style.left = 0; strip.style.top = 0; strip.style.bottom = 0; strip.style.width = IntroTokens.StripPx;
            strip.style.backgroundColor = Col(IntroTokens.Gold);

            var r1 = Row(card, 0); tl = Lab(r1, "t-micro", IntroTokens.MicroFont, IntroTokens.Text2, false); Spacer(r1); tr = Lab(r1, "t-micro", IntroTokens.MicroFont, IntroTokens.Text2, false);
            var r2 = row2 = Row(card, IntroTokens.RowGap); nameL = Lab(r2, "t-h2", IntroTokens.TitleFont, IntroTokens.Text, true); Spacer(r2); pbL = Lab(r2, "t-caption", IntroTokens.CaptionFont, IntroTokens.Gold, false); pbL.AddToClassList("t-gold");
            var r3 = Row(card, IntroTokens.RowGap + 4);
            pill1 = Pill(r3, 0); pill1L = Lab(pill1, "t-hud-val", IntroTokens.PillFont, IntroTokens.Text, true);
            pill2 = Pill(r3, IntroTokens.PillGap); pill2a = Lab(pill2, "t-hud-val", IntroTokens.PillFont, IntroTokens.Gold, true); pill2b = Lab(pill2, "t-hud-val", IntroTokens.PillFont, IntroTokens.Text2, false);
            aq = -1; ox = float.NaN; vis = -1; visPb = -1;
            Debug.Log("[SkiView] pre-pass intro: attached (bottom-left, appended last to .sv-safe)");
        }

        /// <summary>Cold: the fire frame only. Reads the setup and the local PB, writes the 7 labels, sizes for Phone-L.</summary>
        void Fill()
        {
            if (card == null) { dir.Card.Kill(); return; }
            game.PrePassIntroSetup(out IntroSetup s, SkiViewUI.Kmh);
            var pb = IntroText.LoadPb(prefs, s.ev, game.lakeId);
            IntroText.Build(in s, in pb, ref lines);
            float w = layer.layout.width; if (float.IsNaN(w) || w <= 0f) w = Screen.width;
            bool compact = IntroLayout.Compact(w); float k = IntroLayout.FontScale(compact);
            card.style.maxWidth = Length.Percent(IntroLayout.MaxWidthPct(compact));
            float kh = keyStrip != null && keyStrip.resolvedStyle.display == DisplayStyle.Flex ? keyStrip.layout.height : 0f;
            card.style.bottom = IntroLayout.Bottom(kh);
            float row = w * IntroLayout.MaxWidthPct(compact) / 100f - 2f * IntroTokens.PadX - IntroTokens.StripPx; int pbn = lines.pb != null ? lines.pb.Length : 0;
            bool stack = IntroLayout.StackPb(lines.name.Length, pbn, row, k);
            row2.style.flexDirection = stack ? FlexDirection.Column : FlexDirection.Row; row2.style.alignItems = stack ? Align.FlexStart : Align.Center;
            float avail = stack ? row : row - 32f - IntroLayout.TextWidth(pbn, IntroTokens.CaptionFont * k);
            tl.style.fontSize = tr.style.fontSize = IntroTokens.MicroFont * k;
            nameL.style.fontSize = IntroLayout.FitTitle(lines.name.Length, avail, k);
            pbL.style.fontSize = IntroTokens.CaptionFont * k;
            pill1L.style.fontSize = pill2a.style.fontSize = pill2b.style.fontSize = IntroTokens.PillFont * k;
            tl.text = lines.topLeft; tr.text = lines.topRight; nameL.text = lines.name; pill1L.text = lines.pill1; pill2a.text = lines.pill2Primary; pill2b.text = lines.pill2Secondary;
            pbL.text = lines.pb ?? string.Empty;
            sbyte p = (sbyte)(lines.pb != null ? 1 : 0); if (p != visPb) { visPb = p; pbL.style.display = p == 1 ? DisplayStyle.Flex : DisplayStyle.None; }
            Debug.Log("[SkiView] pre-pass intro: " + lines.topLeft + " | " + lines.name);
        }

        void Apply()
        {
            if (card == null) return;
            var c = dir.Card;
            sbyte v = (sbyte)(c.Visible ? 1 : 0);
            if (v != vis) { vis = v; card.style.display = v == 1 ? DisplayStyle.Flex : DisplayStyle.None; }
            if (v == 0) return;
            int q = c.AlphaQ; if (q != aq) { aq = q; card.style.opacity = q / 32f; }
            if (c.OffsetX != ox) { ox = c.OffsetX; card.style.translate = new Translate(ox, 0f); }
        }
    }
}
#endif
