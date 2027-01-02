#if SKIVIEW_LOWER_THIRD
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using SkiView.UI;

namespace SkiView.LowerThird
{
    /// <summary>Wave 4 B2 Live Pro Tour Lower-Third (SKIVIEW_LOWER_THIRD compile define; runtime ?lowerthird=0|1 / env SKIVIEW_LOWER_THIRD=0|1,
    /// default on when compiled). Self-boots after scene load (no hook in any r12 file). Per frame (LateUpdate): read-only snapshot -> LtCore.Tick
    /// -> UI writes only on change. Bottom-left broadcast lower-third: name + rope pill + speed pill; slalom 6-segment buoy strip + live count
    /// (jump: pass / best + ramp pill; tricks: pass / clock / points + FWD/BACK). While it shows in slalom the legacy sv-pips19 and the HUD v2
    /// hv2-pips are hidden with style.visibility (neither HUD writes visibility, so there is no per-frame tug of war; display stays theirs).</summary>
    [DefaultExecutionOrder(10050)]
    public sealed class SkiLowerThirdOverlay : MonoBehaviour
    {
        public static bool Enabled; static bool parsed; static SkiLowerThirdOverlay inst;
        /// <summary>Left-handed HUD flip (bottom-right). ?lt_side=right sets it at boot; W3-09 may set it at runtime (re-anchors on the next cold poll).</summary>
        public static bool FlipRight;
        public const string ContrastPref = "skiview.a11y.contrast";   // W3-09 high-contrast key (read only, never written)

        SkiViewGame game; LtCore core; LtLive live;
        int seekT, attachT, prefT; bool kmh, contrast, flipped; string nameRaw, nameUp;
        VisualElement layer, stack, panel, chip, strip, row2, trickBox, deck, pipsLegacy, pipsV2;
        Label nameL, rope, speed, read, clock, pts, stance, chipL;
        readonly VisualElement[] seg = new VisualElement[6], segFill = new VisualElement[6]; readonly Label[] segMark = new Label[6];
        readonly byte[] segLast = new byte[6];
        float deckH, panelW; LtLayout.Rect band;
        // dirty caches
        sbyte cVis = -1, cHide = -1, cChip = -1, cBeat = -1, cStrip = -1, cTrick = -1; byte cDisc = 255; int cPulse = -1;
        string cName, cRope, cSpeed, cRead, cClock, cPts, cStance, cChipT;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!parsed)
            {
                parsed = true;
                Enabled = LtFlag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_LOWER_THIRD"), SkiViewArgs.Get("lowerthird"));
                FlipRight = LtFlag.Side(FlipRight, SkiViewArgs.Get("lt_side"));
                if (LtTarget.TryParse(SkiViewArgs.Get("lt_target"), SkierSim.ROPE_LABEL, out var k, out int h, out int r)) LtTarget.Set(k, h * 0.5f, r);
                Debug.Log("[SkiView] lower third " + (Enabled ? "on" : "off (?lowerthird=0 / SKIVIEW_LOWER_THIRD=0)"));
            }
            if (!Enabled || inst != null) return;
            var go = new GameObject("SkiLowerThird"); DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiLowerThirdOverlay>();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (inst != null) inst.Detach(); }
        void Awake() { core = new LtCore(SkierSim.ROPE_LABEL, SkierSim.ROPE_M); }
        void OnDestroy() { if (inst == this) inst = null; SceneManager.sceneLoaded -= OnScene; RestorePips(); }
        void Detach() { RestorePips(); game = null; core.Reset(); }

        void LateUpdate()
        {
            SkiView.SkiViewGcTrace.Begin("SkiView.LowerThird");
            LateUpdateLower();
            SkiView.SkiViewGcTrace.End("SkiView.LowerThird");
        }

        void LateUpdateLower()
        {
            if (game == null && !Seek()) return;
            if ((layer == null || layer.panel == null) && --attachT <= 0) { attachT = 30; Attach(); }
            if (layer == null) return;
            if (--prefT <= 0) { prefT = 30; Prefs(); }
            var ui = SkiViewUI.Instance;
            game.LowerThirdRead(ref live);
            live.menu = ui != null && ui.MenuOpen; live.kmh = kmh; live.contrast = contrast;
            core.Tick(in live, Time.unscaledDeltaTime, SkiViewGame.ReducedMotion);
            Apply();
        }

        bool Seek()
        {
            if (--seekT > 0) return false;
            seekT = 30; game = FindFirstObjectByType<SkiViewGame>();
            return game != null;
        }

        /// <summary>Cold, twice a second: units / contrast prefs (read only), skier name (upper-cased only when it changes), side flip.</summary>
        void Prefs()
        {
            kmh = SkiViewUI.Kmh; contrast = PlayerPrefs.GetInt(ContrastPref, 0) == 1;
            string n = SkiViewBranding.SkierName;
            if (!ReferenceEquals(n, nameRaw)) { nameRaw = n; nameUp = string.IsNullOrEmpty(n) ? "" : n.ToUpperInvariant(); }
            if (FlipRight != flipped) { flipped = FlipRight; Place(); }
        }

        // ---------------- UI (cold: Attach) ----------------
        static Color Col(uint c) { return new Color(LtTokens.R(c), LtTokens.G(c), LtTokens.B(c), LtTokens.A(c)); }
        static void Radius(VisualElement e, float r) { var s = e.style; s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = r; }
        static void Border(VisualElement e, float w, Color c)
        {
            var s = e.style; s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = w;
            s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = c;
        }
        static Label Lab(VisualElement parent, float size, uint color)
        {
            var l = new Label(""); l.AddToClassList("t-hud-val");
            l.style.fontSize = size; l.style.color = Col(color); l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0; l.style.paddingLeft = l.style.paddingRight = 0;
            l.pickingMode = PickingMode.Ignore; parent.Add(l); return l;
        }
        static VisualElement Box(VisualElement parent, string n) { var e = new VisualElement { name = n, pickingMode = PickingMode.Ignore }; parent.Add(e); return e; }
        static Label Pill(VisualElement parent, string n, float font)
        {
            var p = Box(parent, n); p.style.marginLeft = LtTokens.Gap; p.style.paddingLeft = p.style.paddingRight = 12; p.style.paddingTop = p.style.paddingBottom = 3;
            p.style.backgroundColor = new Color(1f, 1f, 1f, 0.10f); Border(p, 1, Col(LtTokens.GlassEdge)); Radius(p, 12f);
            return Lab(p, font, LtTokens.Text);
        }

        void Attach()
        {
            var ui = SkiViewUI.Instance; if (ui == null) return;
            var doc = ui.GetComponent<UIDocument>(); if (doc == null || doc.rootVisualElement == null) return;
            var hud = doc.rootVisualElement.Q(className: "sv-hud"); var safe = hud != null ? hud.Q(className: "sv-safe") : null;
            if (safe == null) return;
            RestorePips();
            if (layer != null) layer.RemoveFromHierarchy();
            pipsLegacy = safe.Q(className: "sv-pips19"); pipsV2 = safe.Q("hv2-pips"); deck = safe.Q("trickDeck"); deckH = 0f;
            float scale = LtLayout.PanelScale(Screen.width, Screen.height);
            bool phone = Application.isMobilePlatform || Mathf.Min(Screen.width, Screen.height) <= 520;
            float fName = LtLayout.Font(LtTokens.NameFont, Screen.dpi, scale, phone), fPill = LtLayout.Font(LtTokens.PillFont, Screen.dpi, scale, phone);
            float fRead = LtLayout.Font(LtTokens.ReadFont, Screen.dpi, scale, phone), fChip = LtLayout.Font(LtTokens.ChipFont, Screen.dpi, scale, phone);

            layer = Box(safe, "lt-layer");   // appended last: above the HUD plates; inherits SafeAreaRoot insets and panel scale
            layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.top = 0; layer.style.right = 0; layer.style.bottom = 0;
            layer.RegisterCallback<GeometryChangedEvent>(OnGeom);
            if (deck != null) deck.RegisterCallback<GeometryChangedEvent>(OnDeck);

            stack = Box(layer, "lt-stack"); stack.style.position = Position.Absolute; stack.style.maxWidth = LtLayout.MaxW;
            stack.style.flexDirection = FlexDirection.Column;
            chip = Box(stack, "lt-chip"); chip.style.marginBottom = LtLayout.ChipGap; chip.style.paddingLeft = chip.style.paddingRight = 12; chip.style.paddingTop = chip.style.paddingBottom = 3;
            chip.style.backgroundColor = Col(LtTokens.Glass); Border(chip, 1, Col(LtTokens.GlassEdge)); Radius(chip, 12f);
            chipL = Lab(chip, fChip, LtTokens.Text);

            panel = Box(stack, "lt-panel"); panel.style.flexDirection = FlexDirection.Row; panel.style.backgroundColor = Col(LtTokens.Glass);
            Border(panel, 1, Col(LtTokens.GlassEdge)); Radius(panel, LtTokens.Radius); panel.style.overflow = Overflow.Hidden;
            var bar = Box(panel, "lt-bar"); bar.style.width = LtTokens.BarW; bar.style.backgroundColor = Col(LtTokens.Gold);
            var body = Box(panel, "lt-body"); body.style.flexShrink = 1; body.style.paddingLeft = 14; body.style.paddingRight = 16; body.style.paddingTop = body.style.paddingBottom = 6;
            var row1 = Box(body, "lt-row1"); row1.style.flexDirection = FlexDirection.Row; row1.style.alignItems = Align.Center;
            nameL = Lab(row1, fName, LtTokens.Text); nameL.style.flexShrink = 1; nameL.style.overflow = Overflow.Hidden; nameL.style.textOverflow = TextOverflow.Ellipsis; nameL.style.whiteSpace = WhiteSpace.NoWrap;
            rope = Pill(row1, "lt-rope", fPill); speed = Pill(row1, "lt-speed", fPill);
            row2 = Box(body, "lt-row2"); row2.style.flexDirection = FlexDirection.Row; row2.style.alignItems = Align.Center; row2.style.marginTop = 4;
            strip = Box(row2, "lt-strip"); strip.style.flexDirection = FlexDirection.Row; strip.style.marginRight = LtTokens.Gap;
            for (int i = 0; i < 6; i++)
            {
                var s = Box(strip, "lt-seg" + i); s.style.width = LtTokens.SegW; s.style.height = LtTokens.SegH; s.style.marginRight = i < 5 ? LtTokens.SegGap : 0;
                Radius(s, 4f); Border(s, 2, Col(LtTokens.SegOutline)); s.style.overflow = Overflow.Hidden; s.style.alignItems = Align.Center; s.style.justifyContent = Justify.Center;
                var f = Box(s, null); f.style.position = Position.Absolute; f.style.left = 0; f.style.top = 0; f.style.bottom = 0; f.style.width = 0;
                var m = Lab(s, LtTokens.MarkFont, LtTokens.Text); m.style.unityTextAlign = TextAnchor.MiddleCenter;
                seg[i] = s; segFill[i] = f; segMark[i] = m; segLast[i] = 255;
            }
            read = Lab(row2, fRead, LtTokens.Text);
            trickBox = Box(row2, "lt-trick"); trickBox.style.flexDirection = FlexDirection.Row; trickBox.style.alignItems = Align.Center;
            clock = Pill(trickBox, "lt-clock", fPill); pts = Pill(trickBox, "lt-pts", fPill); stance = Pill(trickBox, "lt-stance", fPill);
            cVis = cHide = cChip = cBeat = cStrip = cTrick = -1; cDisc = 255; cPulse = -1;
            cName = cRope = cSpeed = cRead = cClock = cPts = cStance = cChipT = null;
            flipped = FlipRight; Place();
            Debug.Log("[SkiView] lower third: attached hudv2=" + (pipsV2 != null ? "on" : "off") + " side=" + (FlipRight ? "right" : "left"));
        }

        void OnGeom(GeometryChangedEvent e) { panelW = e.newRect.width; band = LtLayout.Band(e.newRect.width, e.newRect.height); Place(); }
        void OnDeck(GeometryChangedEvent e) { deckH = deck != null && deck.resolvedStyle.display == DisplayStyle.Flex ? e.newRect.height : 0f; Place(); }
        void Place()
        {
            if (stack == null) return;
            float side = LtLayout.Side(FlipRight, band, panelW);
            if (FlipRight) { stack.style.right = side; stack.style.left = StyleKeyword.Null; stack.style.alignItems = Align.FlexEnd; }
            else { stack.style.left = side; stack.style.right = StyleKeyword.Null; stack.style.alignItems = Align.FlexStart; }
            stack.style.bottom = LtLayout.Bottom(core.Disc, deckH);
        }

        void HidePips(bool hide)
        {
            var v = hide ? new StyleEnum<Visibility>(Visibility.Hidden) : new StyleEnum<Visibility>(StyleKeyword.Null);
            if (pipsLegacy != null) pipsLegacy.style.visibility = v;
            if (pipsV2 != null) pipsV2.style.visibility = v;
        }
        void RestorePips() { if (cHide == 1) HidePips(false); cHide = -1; }

        // ---------------- per frame: writes only on change ----------------
        static void Show(VisualElement e, ref sbyte last, bool on) { sbyte v = (sbyte)(on ? 1 : 0); if (v == last) return; last = v; e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; }
        static void Text(Label l, ref string last, string v) { if (ReferenceEquals(last, v)) return; last = v; l.text = v ?? ""; }

        void Apply()
        {
            Show(layer, ref cVis, core.Visible);
            sbyte hide = (sbyte)(core.HidePips ? 1 : 0); if (hide != cHide) { cHide = hide; HidePips(hide == 1); }
            if (!core.Visible) return;
            if (core.Disc != cDisc) { cDisc = core.Disc; Place(); }
            Show(strip, ref cStrip, core.Disc == LtDisc.Slalom);
            Show(trickBox, ref cTrick, core.Disc == LtDisc.Trick);
            Text(nameL, ref cName, nameUp); Text(rope, ref cRope, core.RopeText); Text(speed, ref cSpeed, core.SpeedText); Text(read, ref cRead, core.ReadText);
            if (core.Disc == LtDisc.Trick) { Text(clock, ref cClock, core.ClockText); Text(pts, ref cPts, core.PtsText); Text(stance, ref cStance, core.StanceText); }
            if (core.Disc == LtDisc.Slalom) for (int i = 0; i < 6; i++) if (core.Seg[i] != segLast[i]) { segLast[i] = core.Seg[i]; Seg(i, core.Seg[i]); }
            int pq = (int)(core.Pulse * 32f + 0.5f);
            if (pq != cPulse) { cPulse = pq; float f = 1f + 0.12f * pq / 32f; strip.style.scale = new Scale(new Vector3(f, f, 1f)); strip.style.opacity = 1f - 0.35f * pq / 32f; }
            Show(chip, ref cChip, core.ChipOn);
            if (core.ChipOn)
            {
                Text(chipL, ref cChipT, core.ChipText);
                sbyte b = (sbyte)(core.ChipBeat ? 1 : 0);
                if (b != cBeat) { cBeat = b; chip.style.backgroundColor = b == 1 ? Col(LtTokens.Emerald) : Col(LtTokens.Glass); chipL.style.color = Col(b == 1 ? 0x06140CFFu : LtTokens.Text); }
            }
        }

        /// <summary>One segment from its cached state byte (only on change).</summary>
        void Seg(int i, byte s)
        {
            int st = s & 3; bool hc = (s & LtSeg.Contrast) != 0, clean = (s & LtSeg.Clean) != 0;
            var f = segFill[i].style; var m = segMark[i];
            uint full = hc ? LtTokens.Accent : clean ? LtTokens.Gold : LtTokens.Emerald;
            f.width = Length.Percent(st == LtSeg.Full || st == LtSeg.Missed ? 100f : st == LtSeg.Half ? 50f : 0f);
            f.backgroundColor = Col(st == LtSeg.Full ? full : st == LtSeg.Half ? LtTokens.Amber : LtTokens.SegMissed);
            Border(seg[i], 2, Col(st == LtSeg.Full ? full : st == LtSeg.Half ? LtTokens.Amber : st == LtSeg.Missed ? LtTokens.SegMissed : LtTokens.SegOutline));
            m.text = hc ? LtCore.Marks[st] : "";
            m.style.color = Col(st == LtSeg.Full ? 0x041016FFu : LtTokens.Text);
        }
    }
}
#endif
