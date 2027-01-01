// SOL next-wave #3: Customization UI (Ski | Vest | Boat) + boot + persistence glue. STAGED. Compiled only with SKIVIEW_CUSTOMIZE.
// Zero edits to existing files: boots from RuntimeInitializeOnLoadMethod + SceneManager.sceneLoaded, attaches SkiCustomizeApplier to the
// SkiViewGame object, and adds a "CUSTOMIZE" button to the title's secondary row (sec-row) when that element exists (copies sec-settings' classes).
// Runtime switch: ?customize=0 / -customize 0 / env SKIVIEW_CUSTOMIZE=0 -> nothing is created at all. ?ui=customize opens the picker on boot.
// UI Toolkit, built once in code on the shared SkiViewUI/SV_Panel PanelSettings (Julia's theme + Barlow), sortingOrder 60. Event-driven: no Update work.
// Persistence: persistentDataPath/customization.json (atomic tmp + replace + .bak); WebGL: PlayerPrefs "skiview.customize.v1" (IndexedDB-backed).
// No network, no analytics, no data leaves the device.
#if SKIVIEW_CUSTOMIZE
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SkiView
{
    public partial class SkiViewGame
    {
        const string CU_PREF = "skiview.customize.v1";
        static int cuOn = -1;
        static CustomizeCatalog cuCatalog;
        static CustomizeState cuState;
        SkiCustomizeApplier cuApplier;

        public static bool CustomizeOn
        {
            get
            {
                if (cuOn < 0) cuOn = SkiCustomizeCore.RuntimeOn(System.Environment.GetEnvironmentVariable("SKIVIEW_CUSTOMIZE"), SkiViewArgs.Get("customize")) ? 1 : 0;
                return cuOn == 1;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CustomizeBoot()
        {
            if (!CustomizeOn) { Debug.Log("[SkiView] customize OFF (SKIVIEW_CUSTOMIZE / ?customize=0)"); return; }
            SceneManager.sceneLoaded -= CuSceneLoaded; SceneManager.sceneLoaded += CuSceneLoaded;
            CuAttach();
            if (SkiViewArgs.Get("ui") == "customize") OpenCustomize();
        }
        static void CuSceneLoaded(Scene s, LoadSceneMode m) => CuAttach();

        static void CuAttach()
        {
            var g = FindFirstObjectByType<SkiViewGame>();
            if (g == null) return;
            CuEnsureState();
            if (g.cuApplier == null) g.cuApplier = g.GetComponent<SkiCustomizeApplier>() ?? g.gameObject.AddComponent<SkiCustomizeApplier>();
            g.cuApplier.Configure(g, cuCatalog);
            g.cuApplier.Show(cuState.Live, true);
            Debug.Log($"[SkiView] customize ON slots={g.cuApplier.SlotCount} ski={cuCatalog.Get(CustomizeSlot.Ski, cuState.Committed.Ski).Id} vest={cuCatalog.Get(CustomizeSlot.Vest, cuState.Committed.Vest).Id} boat={cuCatalog.Get(CustomizeSlot.Boat, cuState.Committed.Boat).Id} items={cuCatalog.Count(CustomizeSlot.Ski)}/{cuCatalog.Count(CustomizeSlot.Vest)}/{cuCatalog.Count(CustomizeSlot.Boat)} rejected={cuCatalog.Rejected.Count}");
            CuInjectTitleButton();
        }

        // ---- catalog + persistence -------------------------------------------------------------------------------------------------
        static string CuSavePath => Path.Combine(Application.persistentDataPath, SkiCustomizeCore.FileName);

        static string CuReadManifest()
        {
            // Nora drop-in order: Resources/SkiViewCustomize/nora-variants (TextAsset, every platform), then StreamingAssets on desktop/iOS
            // (Android/WebGL StreamingAssets need a web request: use Resources there), then persistentDataPath in dev builds (QA drop-in).
            var ta = Resources.Load<TextAsset>("SkiViewCustomize/nora-variants");
            if (ta != null) return ta.text;
#if !UNITY_ANDROID && !UNITY_WEBGL
            try { string p = Path.Combine(Application.streamingAssetsPath, SkiCustomizeCore.ManifestName); if (File.Exists(p)) return File.ReadAllText(p); } catch (System.Exception) { }
#endif
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            try { string p = Path.Combine(Application.persistentDataPath, SkiCustomizeCore.ManifestName); if (File.Exists(p)) return File.ReadAllText(p); } catch (System.Exception) { }
#endif
            return null;
        }

        static void CuEnsureState()
        {
            if (cuState != null) return;
            cuCatalog = SkiCustomizeCore.BuildCatalog(CuReadManifest());
            for (int i = 0; i < cuCatalog.Rejected.Count && i < 8; i++) Debug.LogWarning("[SkiView] customize manifest: " + cuCatalog.Rejected[i]);
            string saved = null;
#if !UNITY_WEBGL
            saved = SkiCustomizeCore.ReadWithBackup(CuSavePath, cuCatalog);
#endif
            if (saved == null) saved = PlayerPrefs.GetString(CU_PREF, null);
            var sel = SkiCustomizeCore.ParseSelection(saved, cuCatalog, out bool ok);
            if (!ok && saved != null) Debug.LogWarning("[SkiView] customize: saved selection unreadable -> defaults");
            cuState = new CustomizeState(cuCatalog, sel);
        }

        static void CuSave()
        {
            if (!cuState.Dirty) return;
            string json = SkiCustomizeCore.SerializeSelection(cuState.Committed, cuCatalog);
            bool ok = true;
#if !UNITY_WEBGL
            ok = SkiCustomizeCore.WriteAtomic(CuSavePath, json);
#endif
            PlayerPrefs.SetString(CU_PREF, json); PlayerPrefs.Save();   // WebGL primary, elsewhere the fallback copy
            cuState.Dirty = !ok;
            if (!ok) Debug.LogWarning("[SkiView] customize: file save failed, PlayerPrefs copy kept");
        }

        static void CuShow()
        {
            var g = FindFirstObjectByType<SkiViewGame>();
            if (g != null && g.cuApplier != null) g.cuApplier.Show(cuState.Live, false);
        }

        // ---- UI ---------------------------------------------------------------------------------------------------------------------
        static UIDocument cuDoc;
        static VisualElement cuRoot, cuPanel, cuSafe;
        static readonly Button[] cuTabs = new Button[3];
        static readonly VisualElement[] cuGrids = new VisualElement[3];
        static Button[][] cuSwatches;
        static Label cuInfo;
        static CustomizeSlot cuTab;
        static readonly Color CuBg = new Color(0.04f, 0.06f, 0.09f, 0.92f), CuLine = new Color(1f, 1f, 1f, 0.12f), CuHi = new Color(1f, 1f, 1f, 1f), CuDim = new Color(1f, 1f, 1f, 0.55f);

        public static void OpenCustomize()
        {
            if (!CustomizeOn) return;
            CuEnsureState(); CuBuild();
            if (cuRoot == null) return;
            cuState.BeginEdit();
            cuRoot.style.display = DisplayStyle.Flex; CuSafeArea(); CuSelectTab(cuTab); CuRefresh();
        }

        static void CuClose(bool commit)
        {
            if (commit) { cuState.Done(); CuSave(); } else cuState.Cancel();
            CuShow();
            if (cuRoot != null) cuRoot.style.display = DisplayStyle.None;
        }

        static void Border(IStyle s, float w, Color c) { s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = w; s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = c; }
        static void Radius(IStyle s, float r) { s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = r; }
        static Button CuButton(string text, System.Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.style.minHeight = 56; b.style.minWidth = 120; b.style.fontSize = 22; b.style.color = CuHi; b.style.backgroundColor = new Color(1f, 1f, 1f, 0.06f);
            Border(b.style, 2, CuLine); Radius(b.style, 10); b.style.marginLeft = b.style.marginRight = 6;
            return b;
        }

        static void CuBuild()
        {
            if (cuDoc != null) return;
            var ps = Resources.Load<PanelSettings>("SkiViewUI/SV_Panel");
            if (ps == null) { Debug.LogWarning("[SkiView] customize: SkiViewUI/SV_Panel missing, picker not built"); return; }
            var go = new GameObject("SkiViewCustomizeUI"); DontDestroyOnLoad(go);
            cuDoc = go.AddComponent<UIDocument>(); cuDoc.panelSettings = ps; cuDoc.sortingOrder = 60;
            var root = cuDoc.rootVisualElement;
            cuRoot = new VisualElement { name = "sv-customize" }; cuRoot.style.position = Position.Absolute; cuRoot.style.left = cuRoot.style.right = cuRoot.style.top = cuRoot.style.bottom = 0;
            cuRoot.style.flexDirection = FlexDirection.Row; cuRoot.style.justifyContent = Justify.FlexEnd; cuRoot.pickingMode = PickingMode.Position;
            root.Add(cuRoot);
            cuSafe = new VisualElement(); cuSafe.style.flexGrow = 1; cuSafe.style.flexDirection = FlexDirection.Row; cuSafe.style.justifyContent = Justify.FlexEnd; cuRoot.Add(cuSafe);
            // the panel sits on the right so the skier / boat stay visible as the live preview on the left
            cuPanel = new VisualElement(); cuPanel.style.width = Length.Percent(42); cuPanel.style.minWidth = 520; cuPanel.style.maxWidth = 760;
            cuPanel.style.backgroundColor = CuBg; Radius(cuPanel.style, 16); Border(cuPanel.style, 1, CuLine);
            cuPanel.style.paddingLeft = cuPanel.style.paddingRight = 24; cuPanel.style.paddingTop = cuPanel.style.paddingBottom = 20; cuPanel.style.flexDirection = FlexDirection.Column;
            cuSafe.Add(cuPanel);
            var title = new Label("CUSTOMIZE"); title.style.fontSize = 34; title.style.color = CuHi; title.style.unityFontStyleAndWeight = FontStyle.Bold; title.style.marginBottom = 12; cuPanel.Add(title);
            var tabs = new VisualElement(); tabs.style.flexDirection = FlexDirection.Row; tabs.style.marginBottom = 14; cuPanel.Add(tabs);
            string[] tn = { "SKI", "VEST", "BOAT" };
            for (int k = 0; k < 3; k++) { var slot = (CustomizeSlot)k; cuTabs[k] = CuButton(tn[k], () => CuSelectTab(slot)); cuTabs[k].style.flexGrow = 1; tabs.Add(cuTabs[k]); }
            var scroll = new ScrollView(ScrollViewMode.Vertical); scroll.style.flexGrow = 1; cuPanel.Add(scroll);
            cuSwatches = new Button[3][];
            for (int k = 0; k < 3; k++)
            {
                var slot = (CustomizeSlot)k; int cnt = cuCatalog.Count(slot);
                var grid = new VisualElement(); grid.style.flexDirection = FlexDirection.Row; grid.style.flexWrap = Wrap.Wrap; cuGrids[k] = grid; scroll.Add(grid);
                cuSwatches[k] = new Button[cnt];
                for (int i = 0; i < cnt; i++)
                {
                    var it = cuCatalog.Get(slot, i); int idx = i;
                    var b = new Button(() => { if (cuState.Select(slot, idx)) { CuShow(); CuRefresh(); } }) { text = "" };
                    b.style.width = 150; b.style.height = 132; b.style.marginLeft = b.style.marginRight = b.style.marginTop = b.style.marginBottom = 6;
                    b.style.paddingLeft = b.style.paddingRight = b.style.paddingTop = b.style.paddingBottom = 8; b.style.flexDirection = FlexDirection.Column;
                    b.style.backgroundColor = new Color(1f, 1f, 1f, 0.04f); Radius(b.style, 12); Border(b.style, 2, CuLine);
                    var chip = new VisualElement(); chip.style.height = 64; chip.style.flexDirection = FlexDirection.Row; Radius(chip.style, 8); chip.style.overflow = Overflow.Hidden; chip.pickingMode = PickingMode.Ignore;
                    var p = new VisualElement(); p.style.flexGrow = 3; p.style.backgroundColor = (Color)new Color32((byte)(it.Primary >> 16), (byte)(it.Primary >> 8), (byte)it.Primary, 255); p.pickingMode = PickingMode.Ignore;
                    var a = new VisualElement(); a.style.flexGrow = 1; a.style.backgroundColor = (Color)new Color32((byte)(it.Accent >> 16), (byte)(it.Accent >> 8), (byte)it.Accent, 255); a.pickingMode = PickingMode.Ignore;
                    chip.Add(p); chip.Add(a); b.Add(chip);
                    var nm = new Label(it.DisplayName); nm.style.fontSize = 18; nm.style.color = CuHi; nm.style.marginTop = 6; nm.pickingMode = PickingMode.Ignore; b.Add(nm);
                    var fn = new Label(it.IsStock ? "STOCK" : SkiCustomizeCore.FinishName(it.Finish).ToUpperInvariant()); fn.style.fontSize = 13; fn.style.color = CuDim; fn.pickingMode = PickingMode.Ignore; b.Add(fn);
                    cuSwatches[k][i] = b; grid.Add(b);
                }
            }
            cuInfo = new Label(""); cuInfo.style.fontSize = 16; cuInfo.style.color = CuDim; cuInfo.style.marginTop = 8; cuPanel.Add(cuInfo);
            var foot = new VisualElement(); foot.style.flexDirection = FlexDirection.Row; foot.style.justifyContent = Justify.FlexEnd; foot.style.marginTop = 12; cuPanel.Add(foot);
            foot.Add(CuButton("RESET", () => { cuState.ResetToDefault(); CuShow(); CuRefresh(); }));
            foot.Add(CuButton("CANCEL", () => CuClose(false)));
            var done = CuButton("DONE", () => CuClose(true)); done.style.backgroundColor = new Color(0.11f, 0.25f, 0.62f, 1f); foot.Add(done);
            // keyboard / gamepad: left/right = swatch, up/down = tab, submit = Done, cancel = Cancel (Esc / B)
            cuRoot.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Left || e.direction == NavigationMoveEvent.Direction.Right)
                { if (cuState.Step(cuTab, e.direction == NavigationMoveEvent.Direction.Right ? 1 : -1)) { CuShow(); CuRefresh(); } }
                else if (e.direction == NavigationMoveEvent.Direction.Up || e.direction == NavigationMoveEvent.Direction.Down)
                    CuSelectTab((CustomizeSlot)(((int)cuTab + (e.direction == NavigationMoveEvent.Direction.Down ? 1 : 2)) % 3));
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            cuRoot.RegisterCallback<NavigationCancelEvent>(e => { CuClose(false); e.StopPropagation(); }, TrickleDown.TrickleDown);
            cuRoot.RegisterCallback<NavigationSubmitEvent>(e => { CuClose(true); e.StopPropagation(); }, TrickleDown.TrickleDown);
            cuRoot.RegisterCallback<GeometryChangedEvent>(_ => CuSafeArea());
            cuRoot.style.display = DisplayStyle.None;
        }

        /// <summary>Safe area (notches, 21:9 bars) in panel px, never less than the kit minimums (phone 88/24, desktop 48), like SafeAreaRoot.</summary>
        static void CuSafeArea()
        {
            if (cuSafe == null || cuSafe.panel == null) return;
            var area = Screen.safeArea; float W = Screen.width, H = Screen.height; var p = cuSafe.panel;
            Vector2 tl = RuntimePanelUtils.ScreenToPanel(p, new Vector2(area.xMin, H - area.yMax));
            Vector2 br = RuntimePanelUtils.ScreenToPanel(p, new Vector2(area.xMax, H - area.yMin));
            Vector2 full = RuntimePanelUtils.ScreenToPanel(p, new Vector2(W, H));
            bool phone = Application.isMobilePlatform || Mathf.Min(W, H) <= 520;
            float mx = phone ? 88 : 48, my = phone ? 24 : 48;
            cuSafe.style.paddingLeft = Mathf.Max(tl.x, mx); cuSafe.style.paddingTop = Mathf.Max(tl.y, my);
            cuSafe.style.paddingRight = Mathf.Max(full.x - br.x, mx); cuSafe.style.paddingBottom = Mathf.Max(full.y - br.y, my);
            if (cuPanel != null) cuPanel.style.width = Length.Percent(phone ? 62 : 42);
        }

        static void CuSelectTab(CustomizeSlot s)
        {
            cuTab = s;
            for (int k = 0; k < 3; k++)
            {
                bool on = k == (int)s;
                cuGrids[k].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                Border(cuTabs[k].style, on ? 3 : 2, on ? CuHi : CuLine); cuTabs[k].style.color = on ? CuHi : CuDim;
            }
            CuRefresh();
            int i = cuState.Preview[s]; if (i >= 0 && i < cuSwatches[(int)s].Length) cuSwatches[(int)s][i].Focus();
        }

        static void CuRefresh()
        {
            if (cuSwatches == null) return;
            for (int k = 0; k < 3; k++)
            {
                int sel = cuState.Preview[(CustomizeSlot)k];
                for (int i = 0; i < cuSwatches[k].Length; i++) Border(cuSwatches[k][i].style, i == sel ? 4 : 2, i == sel ? CuHi : CuLine);
            }
            var it = cuCatalog.Get(cuTab, cuState.Preview[cuTab]);
            cuInfo.text = it.DisplayName;   // one short string per selection change, never per frame
        }

        internal static bool CuTitleInjected; internal static int CuInjectTries;
        internal static void CuInjectTitleButton()
        {
            if (CuTitleInjected || CuInjectTries++ > 40) return;   // the title UI may be built after sceneLoaded: the applier retries every 30 frames, 40 times max
            foreach (var d in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                if (d == null || d == cuDoc || d.rootVisualElement == null) continue;
                var row = d.rootVisualElement.Q("sec-row"); if (row == null || row.Q("sec-customize") != null) continue;
                var like = row.Q<Button>("sec-settings");
                var b = new Button(OpenCustomize) { name = "sec-customize", text = "CUSTOMIZE" };
                if (like != null) foreach (var c in like.GetClasses()) b.AddToClassList(c);
                row.Add(b); CuTitleInjected = true;
                Debug.Log("[SkiView] customize: title button added to sec-row");
            }
        }
    }
}
#endif
