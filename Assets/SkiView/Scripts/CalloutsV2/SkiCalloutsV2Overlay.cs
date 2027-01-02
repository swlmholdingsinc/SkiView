#if SKIVIEW_CALLOUTS_V2
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using SkiView.UI;

namespace SkiView.Callouts
{
    sealed class CoPlayerPrefs : ICoPrefs
    {
        public string Get(string key) { return PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key, null) : null; }
        public void Set(string key, string value) { PlayerPrefs.SetString(key, value); PlayerPrefs.Save(); }
    }

    sealed class CoView
    {
        public VisualElement box, pill; public Label l1, l2, badge;
        public string c1, c2, cb; public int aq = -1, tone = -1; public float ox = float.NaN, oy = float.NaN; public sbyte vis = -1, v2 = -1, vb = -1;
    }

    /// <summary>Pro Tour Pass &amp; Split Callouts v2 overlay (SKIVIEW_CALLOUTS_V2 compile define; runtime ?callouts=0|1 / env SKIVIEW_CALLOUTS_V2=0|1,
    /// default on when compiled). Self-boots after scene load (no hook in any r12 file), polls read-only game state in LateUpdate,
    /// reads SkiViewEvents with its own cursor (observe-only), and draws 1 banner + 1 chip as UI Toolkit elements appended LAST to the
    /// existing HUD safe box (.sv-safe), so they sit above HUD v2 / legacy HUD in z-order and inherit its notch insets and panel scale.
    /// Per frame: 0 B (UI writes only when a reference / quantised alpha / offset / tone changed).</summary>
    [DefaultExecutionOrder(10030)]
    public sealed class SkiCalloutsV2Overlay : MonoBehaviour
    {
        public static bool Enabled; static bool parsed; static SkiCalloutsV2Overlay inst;
        SkiViewGame game; CoDirector dir; CoLive live, prev; bool primed, kmh, menuWas, hudV2;
        int evCursor, seekT, attachT, prefT; sbyte visLayer = -1;
        VisualElement layer, band; readonly CoView vb = new CoView(), vc = new CoView();
#if SKIVIEW_GHOST
        SkiGhostDriver ghost;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!parsed)
            {
                parsed = true;
                Enabled = CalloutsV2Flag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_CALLOUTS_V2"), SkiViewArgs.Get("callouts"));
                Debug.Log("[SkiView] callouts v2 " + (Enabled ? "on" : "off (?callouts=0 / SKIVIEW_CALLOUTS_V2=0)"));
            }
            if (!Enabled || inst != null) return;
            var go = new GameObject("SkiCalloutsV2"); DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiCalloutsV2Overlay>();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (inst != null) inst.Detach(); }

        void Awake() { dir = new CoDirector(SkierSim.ROPE_LABEL, new CoPlayerPrefs()); }
        void OnDestroy() { if (inst == this) inst = null; SceneManager.sceneLoaded -= OnScene; }

        void Detach() { game = null; primed = false; dir.Clear(); }

        void LateUpdate()
        {
            SkiView.SkiViewGcTrace.Begin("SkiView.Callouts");
            LateUpdateCallouts();
            SkiView.SkiViewGcTrace.End("SkiView.Callouts");
        }

        void LateUpdateCallouts()
        {
            if (game == null && !Seek()) return;
            if ((layer == null || layer.panel == null) && --attachT <= 0) { attachT = 30; Attach(); }
            if (--prefT <= 0) { prefT = 30; kmh = SkiViewUI.Kmh; }
            var ui = SkiViewUI.Instance;
            bool menu = ui != null && ui.MenuOpen;
            game.CalloutsReadLive(ref live);
            if (!primed) { prev = live; primed = true; evCursor = SkiViewEvents.Head; }
            Step(menu);
            prev = live;
            dir.Tick(Time.unscaledDeltaTime, SkiViewGame.ReducedMotion);
            Apply(menu);
        }

        bool Seek()
        {
            if (--seekT > 0) return false;
            seekT = 30; game = FindFirstObjectByType<SkiViewGame>();
            primed = false;
            return game != null;
        }

        /// <summary>Transitions -> director. Order: restart, pass start, sim events (balls, fall), fall edge, pass end, jump, tricks, menu.</summary>
        void Step(bool menu)
        {
            const int ModePass = 1, ModeFallen = 2;
            if (live.passId < prev.passId || live.trick != prev.trick || live.jump != prev.jump) dir.Clear();
            if (live.mode == ModePass && prev.mode != ModePass) PassStart();
            if (SkiViewEvents.Head < evCursor) evCursor = SkiViewEvents.Head;   // SkiViewEvents.Reset (scene reload)
            while (SkiViewEvents.TryRead(ref evCursor, out SkiViewEvent e))
            {
                if (e.Src != SkiViewEventSrc.Sim) continue;
                if (e.Kind == SkiViewEventKind.BallPass) dir.OnBall(e.Index, e.T, GhostBehind());
                else if (e.Kind == SkiViewEventKind.Fall) dir.OnFall();
            }
            if (live.mode == ModeFallen && prev.mode != ModeFallen) dir.OnFall();
            if (live.passId > prev.passId) PassEnd();
            if (live.jumpCount > prev.jumpCount) JumpEnd(live.jumpCount - 1);
            for (int i = prev.trickCount; i < live.trickCount; i++)
            {
                game.CalloutsTrick(i, out string code, out int pts, out bool credited);
                if (credited) dir.OnTrick(code, pts);
            }
            if (menu && !menuWas) dir.Clear();
            menuWas = menu;
        }

        float GhostBehind()
        {
#if SKIVIEW_GHOST
            if (ghost != null && ghost.Delta.valid && !float.IsNaN(ghost.Delta.aheadS)) return -ghost.Delta.aheadS;
#endif
            return float.NaN;
        }

        void PassStart() { dir.SetLake(game.lakeId); dir.BeginPass(live.speedMph, live.rope); }

        void PassEnd()
        {
            var e = new CoPassEnd { rope = live.lastRope, nextRope = live.rope, buoys = live.lastBuoys, clean = live.lastClean, kmh = kmh,
                speed = kmh ? Mathf.RoundToInt(live.speedMph * 1.609344f) : live.speedMph, assisted = live.assistedSlalom };
            dir.EndPass(in e);
        }

        void JumpEnd(int i)
        {
            game.CalloutsJumpPass(i, out bool scored, out float dist);
            dir.SetLake(game.lakeId);
            dir.OnJump(dist, scored, live.assistedJump, kmh, live.jumpKmh, live.rampCm);
        }

        // ---------------- UI ----------------
        static Color Col(uint c) { return new Color(CoTokens.R(c), CoTokens.G(c), CoTokens.B(c), CoTokens.A(c)); }
        static void Glass(VisualElement e)
        {
            var s = e.style; s.backgroundColor = Col(CoTokens.Glass);
            s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = Col(CoTokens.GlassEdge);
            s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 1;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = CoTokens.Radius;
            s.paddingLeft = s.paddingRight = CoTokens.PadX; s.paddingTop = s.paddingBottom = CoTokens.PadY;
        }
        static Label Lab(VisualElement parent, float size, uint color)
        {
            var l = new Label(""); l.AddToClassList("t-hud-val");   // tabular numerals, the HUD v2 / r12 HUD value class
            l.style.fontSize = size; l.style.color = Col(color); l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0; l.style.paddingLeft = l.style.paddingRight = 0;
            l.pickingMode = PickingMode.Ignore; parent.Add(l); return l;
        }

        void Attach()
        {
            var ui = SkiViewUI.Instance; if (ui == null) return;
            var doc = ui.GetComponent<UIDocument>(); if (doc == null || doc.rootVisualElement == null) return;
            var hud = doc.rootVisualElement.Q(className: "sv-hud"); var safe = hud != null ? hud.Q(className: "sv-safe") : null;
            if (safe == null) return;
            if (layer != null) layer.RemoveFromHierarchy();
            hudV2 = safe.Q("hv2-band") != null;   // HUD v2 built and runtime-on: pair with its layout (no compile dependency)
            float scale = Mathf.Max(1e-4f, Mathf.Min(Screen.width / 1920f, Screen.height / 1080f));
            bool phone = Application.isMobilePlatform || Mathf.Min(Screen.width, Screen.height) <= 520;

            layer = new VisualElement { name = "co2-layer", pickingMode = PickingMode.Ignore };
            layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.right = 0; layer.style.top = 0; layer.style.bottom = 0;
            band = new VisualElement { name = "co2-band", pickingMode = PickingMode.Ignore };
            band.style.position = Position.Absolute; band.style.top = 0; band.style.bottom = 0; band.style.left = 0; band.style.right = 0;
            layer.Add(band); safe.Add(layer);   // appended last: above the HUD v2 band and the legacy plates

            vb.box = new VisualElement { name = "co2-banner", pickingMode = PickingMode.Ignore };
            vb.box.style.position = Position.Absolute; vb.box.style.left = 0; vb.box.style.right = 0; vb.box.style.top = Length.Percent(hudV2 ? 25 : 12);
            vb.box.style.flexDirection = FlexDirection.Row; vb.box.style.justifyContent = Justify.Center; band.Add(vb.box);
            vb.pill = new VisualElement { pickingMode = PickingMode.Ignore }; Glass(vb.pill); vb.pill.style.alignItems = Align.Center;
            vb.pill.style.borderBottomWidth = 3; vb.box.Add(vb.pill);
            vb.l1 = Lab(vb.pill, CoLayout.Font(CoTokens.BannerFont, Screen.dpi, scale, phone), CoTokens.Text);
            var row = new VisualElement { pickingMode = PickingMode.Ignore }; row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center; vb.pill.Add(row);
            vb.l2 = Lab(row, CoLayout.Font(CoTokens.SubFont, Screen.dpi, scale, phone), CoTokens.TextDim);
            vb.badge = Lab(row, CoLayout.Font(CoTokens.BadgeFont, Screen.dpi, scale, phone), CoTokens.Good); vb.badge.style.marginLeft = 12;

            vc.box = new VisualElement { name = "co2-chip", pickingMode = PickingMode.Ignore };
            vc.box.style.position = Position.Absolute; vc.box.style.right = CoLayout.ChipRightPx; vc.box.style.top = CoLayout.ChipTopPx; band.Add(vc.box);
            vc.pill = new VisualElement { pickingMode = PickingMode.Ignore }; Glass(vc.pill); vc.pill.style.borderLeftWidth = 4; vc.box.Add(vc.pill);
            vc.l1 = Lab(vc.pill, CoLayout.Font(CoTokens.ChipFont, Screen.dpi, scale, phone), CoTokens.Text);

            vb.c1 = vb.c2 = vb.cb = vc.c1 = null; vb.aq = vc.aq = vb.tone = vc.tone = -1; vb.vis = vb.v2 = vb.vb = vc.vis = -1; visLayer = -1;
            vb.ox = vb.oy = vc.ox = vc.oy = float.NaN;
            layer.RegisterCallback<GeometryChangedEvent>(OnGeom);
#if SKIVIEW_GHOST
            ghost = game != null ? game.GetComponent<SkiGhostDriver>() : null;
#endif
            Debug.Log("[SkiView] callouts v2: attached hudv2=" + (hudV2 ? "on" : "off") + " banner=" + (hudV2 ? "25%" : "12%"));
        }

        void OnGeom(GeometryChangedEvent e)
        {
            var r = CoLayout.Band(e.newRect.width, e.newRect.height, 0f, 0f, 0f, 0f);
            band.style.left = r.x; band.style.width = r.w; band.style.right = StyleKeyword.Null;
            vb.box.style.top = CoLayout.BannerTop(r.h, hudV2);
        }

        static void Show(VisualElement e, ref sbyte last, bool on)
        {
            sbyte v = (sbyte)(on ? 1 : 0); if (v == last) return;
            last = v; e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }
        static void SetText(Label l, ref string last, string v)
        {
            if (ReferenceEquals(last, v)) return;
            last = v; l.text = v ?? string.Empty;
        }

        void Apply(bool menu)
        {
            if (layer == null) return;
            Show(layer, ref visLayer, !menu);
            ApplySlot(dir.Banner, vb, true);
            ApplySlot(dir.Chip, vc, false);
        }

        static void ApplySlot(CoSlotState s, CoView v, bool banner)
        {
            bool on = s.State != CoSlotState.Hidden;
            Show(v.box, ref v.vis, on);
            if (!on) return;
            SetText(v.l1, ref v.c1, s.Cur.line1);
            if (banner)
            {
                Show(v.l2, ref v.v2, s.Cur.line2 != null); SetText(v.l2, ref v.c2, s.Cur.line2);
                Show(v.badge, ref v.vb, s.Cur.badge != null); SetText(v.badge, ref v.cb, s.Cur.badge);
            }
            int tone = (int)s.Cur.tone;
            if (tone != v.tone)
            {
                v.tone = tone; var c = Col(CoTokens.ToneColor(s.Cur.tone));
                if (banner) v.pill.style.borderBottomColor = c; else { v.pill.style.borderLeftColor = c; v.l1.style.color = s.Cur.tone == CoTone.Neutral ? Col(CoTokens.Text) : c; }
            }
            int q = s.AlphaQ; if (q != v.aq) { v.aq = q; v.box.style.opacity = q / 32f; }
            if (s.OffsetX != v.ox || s.OffsetY != v.oy) { v.ox = s.OffsetX; v.oy = s.OffsetY; v.box.style.translate = new Translate(v.ox, v.oy); }
        }
    }
}
#endif
