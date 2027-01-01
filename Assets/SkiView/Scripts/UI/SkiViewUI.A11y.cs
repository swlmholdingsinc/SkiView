#if SKIVIEW_GAMEPAD_A11Y
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using SkiView.A11y;

namespace SkiView.UI
{
    /// <summary>W3-09 menus: D-pad / stick focus ring with wrap, A/Cross confirm, B/Circle back (same path as Esc), Start/Options pause,
    /// Settings > Audio sub-mix sliders and Settings > Controls touch sensitivity + high contrast. Called once per frame by SkiA11yDriver.LateUpdate.
    /// Allocation only on a menu / panel change (focus list rebuild, settings rows), never in steady state.</summary>
    public partial class SkiViewUI
    {
        const int A11yMax = 96;
        readonly List<VisualElement> a11yEls = new List<VisualElement>(A11yMax);
        readonly float[] a11yX = new float[A11yMax], a11yY = new float[A11yMax];
        int a11yN, a11yCur = -1, a11ySig = int.MinValue, a11yRowsTab = -1, a11yContrastShown = -1;
        VisualElement a11yRing, a11yRowsMark; Rect a11yRingAt;
        System.Action<VisualElement> a11yCollect;

        internal void A11yTick()
        {
            if (root == null) return;
            bool menu = MenuOpen;
            SkiView.SkiViewGame.A11yPoll(menu);
            var p = SkiView.SkiViewGame.A11yPadState;
            A11yContrast();
            A11yPips();
            if (p.Pause && !TitleOpen)
            {
                if (!menu) { if (game == null || !game.RopeChoiceOpen) OpenPause(); }
                else if (IsOpen(pause)) CloseMenus();
                return;
            }
            if (!menu) { A11yRingHide(); return; }
            A11ySettingsRows();
            if (p.Back)
            {
                if (!TitleEsc()) { if (game != null && game.RopeChoiceOpen) game.CancelRopeChoice(); else NavBack(); }
                a11ySig = int.MinValue; return;
            }
            int sig = A11ySignature();
            if (sig != a11ySig || a11yCur < 0 || a11yCur >= a11yN || a11yEls[a11yCur].panel == null) { a11ySig = sig; A11yRebuild(); }
            if (a11yN == 0) { A11yRingHide(); return; }
            var cur = a11yEls[a11yCur];
            if (p.NavDir != 0)
            {
                if (cur is Slider sl && (p.NavDir == 1 || p.NavDir == 2)) sl.value = A11yMath.Clamp01(sl.value + (p.NavDir == 2 ? 0.05f : -0.05f));
                else { A11yCenters(); a11yCur = A11yNav.Next(a11yX, a11yY, a11yN, a11yCur, p.NavDir); cur = a11yEls[a11yCur]; cur.Focus(); A11yScrollTo(cur); }
            }
            if (p.Confirm)
            {
                using (var e = NavigationSubmitEvent.GetPooled()) { e.target = cur; cur.SendEvent(e); }
                a11ySig = int.MinValue;   // a confirm may refill the panel or switch menus
            }
            A11yRingShow(cur);
        }

        int A11ySignature()
        {
            int h = 17;
            for (int i = 0; i < menus.Count; i++) h = h * 31 + (IsOpen(menus[i]) ? i + 1 : 0);
            return h * 31 + (panelBody != null ? panelBody.childCount : 0) + tab * 7919;
        }

        void A11yRebuild()
        {
            var prev = a11yCur >= 0 && a11yCur < a11yN ? a11yEls[a11yCur] : null;
            a11yEls.Clear(); a11yN = 0; a11yCur = -1;
            if (a11yCollect == null) a11yCollect = A11yAdd;
            for (int i = 0; i < menus.Count; i++) if (IsOpen(menus[i])) menus[i].Query<VisualElement>().ForEach(a11yCollect);
            a11yN = a11yEls.Count;
            if (a11yN == 0) return;
            a11yCur = prev != null ? a11yEls.IndexOf(prev) : -1;
            if (a11yCur < 0) { a11yCur = 0; a11yEls[0].Focus(); }
        }

        void A11yAdd(VisualElement e)
        {
            if (a11yEls.Count >= A11yMax) return;
            if (!(e is Button || e is Slider || e is Toggle || e.ClassListContains("sv-skipick"))) return;
            if (!e.enabledInHierarchy || e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden) return;
            var r = e.worldBound; if (!(r.width > 1f && r.height > 1f)) return;
            a11yEls.Add(e);
        }

        void A11yCenters() { for (int i = 0; i < a11yN; i++) { var r = a11yEls[i].worldBound; a11yX[i] = r.center.x; a11yY[i] = r.center.y; } }

        static void A11yScrollTo(VisualElement e)
        {
            for (var p = e.parent; p != null; p = p.parent) if (p is ScrollView sv) { sv.ScrollTo(e); return; }
        }

        void A11yRingShow(VisualElement e)
        {
            if (a11yRing == null)
            {
                a11yRing = new VisualElement { name = "sv-a11y-ring", pickingMode = PickingMode.Ignore };
                a11yRing.style.position = Position.Absolute; a11yContrastShown = -1;
                root.Add(a11yRing);
            }
            if (a11yRing.parent != root) root.Add(a11yRing);
            a11yRing.BringToFront();
            var w = e.worldBound; var tl = root.WorldToLocal(w.position);
            var r = new Rect(tl.x - 4f, tl.y - 4f, w.width + 8f, w.height + 8f);
            if (r != a11yRingAt) { a11yRingAt = r; a11yRing.style.left = r.x; a11yRing.style.top = r.y; a11yRing.style.width = r.width; a11yRing.style.height = r.height; }
            if (a11yRing.style.display != DisplayStyle.Flex) a11yRing.style.display = DisplayStyle.Flex;
        }
        void A11yRingHide() { if (a11yRing != null && a11yRing.style.display != DisplayStyle.None) a11yRing.style.display = DisplayStyle.None; }

        void A11yContrast()
        {
            int row = A11y.A11yContrast.Row(SkiView.SkiViewGame.A11yCfg.Contrast);
            if (row == a11yContrastShown) return;
            a11yContrastShown = row;
            root.EnableInClassList("sv-a11y-hc", row == 1);   // USS hook for a stylesheet pass; inline tokens below need none
            if (a11yRing == null) return;
            uint c = A11y.A11yContrast.Ring[row]; var col = new Color(A11y.A11yContrast.R(c), A11y.A11yContrast.G(c), A11y.A11yContrast.B(c), A11y.A11yContrast.A(c));
            float bw = A11y.A11yContrast.RingWidth[row];
            a11yRing.style.borderTopColor = col; a11yRing.style.borderBottomColor = col; a11yRing.style.borderLeftColor = col; a11yRing.style.borderRightColor = col;
            a11yRing.style.borderTopWidth = bw; a11yRing.style.borderBottomWidth = bw; a11yRing.style.borderLeftWidth = bw; a11yRing.style.borderRightWidth = bw;
            a11yRing.style.borderTopLeftRadius = 10f; a11yRing.style.borderTopRightRadius = 10f; a11yRing.style.borderBottomLeftRadius = 10f; a11yRing.style.borderBottomRightRadius = 10f;
        }

        static readonly string[] A11yGlyph = { "", "\u2713", "\u00BD", "\u2022" };   // none / check (rounded) / half / dot (next)
        readonly Label[] a11yPipLb = new Label[8]; readonly int[] a11yPipCode = new int[8];

        /// <summary>High-contrast pip shapes on the kit HUD buoy pips (index 0 is the GATE pill, which already carries a check). Text set only on a change.</summary>
        void A11yPips()
        {
            bool hc = SkiView.SkiViewGame.A11yCfg.Contrast == 1;
            int n = pipEls.Count < a11yPipLb.Length ? pipEls.Count : a11yPipLb.Length;
            for (int i = 1; i < n; i++)
            {
                var e = pipEls[i];
                int code = A11yPipGlyph.Code(hc, e.ClassListContains("sv-pip--done"), e.ClassListContains("sv-pip--half"), e.ClassListContains("sv-pip--next"));
                var lb = a11yPipLb[i];
                if (code == 0 && (lb == null || a11yPipCode[i] == 0)) continue;
                if (lb == null || lb.parent != e)
                {
                    lb = new Label { pickingMode = PickingMode.Ignore }; lb.AddToClassList("sv-a11y-pipglyph");
                    lb.style.position = Position.Absolute; lb.style.left = 0; lb.style.right = 0; lb.style.top = 0; lb.style.bottom = 0;
                    lb.style.unityTextAlign = TextAnchor.MiddleCenter; lb.style.fontSize = 16; lb.style.color = Color.black; lb.style.unityFontStyleAndWeight = FontStyle.Bold;
                    e.Add(lb); a11yPipLb[i] = lb; a11yPipCode[i] = -1;
                }
                if (code != a11yPipCode[i]) { a11yPipCode[i] = code; lb.text = A11yGlyph[code]; }
            }
        }

        /// <summary>Appends the W3-09 rows after FillPanel built the live ones (detected by the row marker leaving panelBody): Audio tab 1, Controls tab 2.</summary>
        void A11ySettingsRows()
        {
            if (settings == null || panelBody == null || !IsOpen(settings)) return;
            if (a11yRowsMark != null && a11yRowsMark.parent == panelBody && a11yRowsTab == tab) return;
            if (tab != 1 && tab != 2) { a11yRowsMark = null; return; }
            var cfg = SkiView.SkiViewGame.A11yCfg; var prefs = new SkiView.A11yPrefsUnity(); VisualElement first = null;
            if (tab == 1)
            {
                for (int i = 0; i < A11ySettings.Channels; i++)
                {
                    int ch = i; var r = Row(A11ySettings.ChannelLabel[i], null); if (first == null) first = r;
                    var sl = new Slider(0f, 1f) { value = cfg.Volume[i] }; sl.AddToClassList("sv-slider"); sl.style.width = 520;
                    sl.RegisterValueChangedCallback(e => { cfg.SetVolume(ch, e.newValue); cfg.Save(prefs); PlayerPrefs.Save(); });
                    r.Add(sl);
                }
            }
            else
            {
                first = Row("TOUCH SENSITIVITY", "LOW EASES TOUCH STEERING IN; HIGH BRIDGES QUICK RE-TAPS");
                Seg(first, new[] { "LOW", "NORMAL", "HIGH" }, cfg.TouchSens, k => { cfg.TouchSens = A11ySettings.ClampSens(k); cfg.Save(prefs); PlayerPrefs.Save(); });
                var hc = Row("HIGH-CONTRAST BUOYS & HUD", "BOLDER FOCUS RING AND HIGH-VIS HUD TOKENS");
                Seg(hc, new[] { "OFF", "ON" }, cfg.Contrast, k => { cfg.Contrast = k == 1 ? 1 : 0; cfg.Save(prefs); PlayerPrefs.Save(); });
            }
            a11yRowsMark = first; a11yRowsTab = tab; a11ySig = int.MinValue;
        }
    }
}
#endif
