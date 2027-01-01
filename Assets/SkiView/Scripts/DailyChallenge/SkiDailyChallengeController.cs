#if SKIVIEW_DAILY_CHALLENGE
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using SkiView.UI;

namespace SkiView.Daily
{
    /// <summary>Wave 4 R3 Daily Challenge (SKIVIEW_DAILY_CHALLENGE compile define; runtime ?daily=0|1 / env SKIVIEW_DAILY_CHALLENGE, default on
    /// when compiled). Self-boots after scene load (no hook in any r12 file). Shows the Daily Challenge card over the title screen, launches
    /// practice / the one official attempt on today's lake (loading it first when needed), shows the PRACTICE · UNSCORED / OFFICIAL pill in the
    /// HUD and persists history to persistentDataPath/daily_history_v1.json. Offline only: no network, no device ID, no rewards.</summary>
    [DefaultExecutionOrder(10060)]
    public sealed class SkiDailyChallengeController : MonoBehaviour
    {
        public static bool Enabled; static bool parsed; static SkiDailyChallengeController inst;
        sealed class Files : IDcFiles
        {
            readonly string dir; public Files(string d) { dir = d; }
            public string Read(string n) { string p = Path.Combine(dir, n); return File.Exists(p) ? File.ReadAllText(p) : null; }
            public void Write(string n, string t) { File.WriteAllText(Path.Combine(dir, n), t); }
            public void Move(string a, string b) { string pb = Path.Combine(dir, b); if (File.Exists(pb)) File.Delete(pb); File.Move(Path.Combine(dir, a), pb); }
        }

        SkiViewGame game; DcDaily daily; DcLive live; int seekT, attachT, sceneSerial, launchWait; bool pendingLaunch, divSet;
        VisualElement layer, card, confirmPill, hudPill, logPanel; Label dateL, lakeL, pillL, resetL, streakL, statusL, rankL, noteL, confirmL, hudL, logL;
        Button bPractice, bOfficial, bLog;
        string cDate, cLake, cPill, cReset, cStreak, cStatus, cRank, cNote, cHud; sbyte cCard = -1, cConfirm = -1, cHudOn = -1, cMode = -1; int cIn = -1;
        readonly string[] logBuf = new string[30];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!parsed)
            {
                parsed = true;
                Enabled = DcFlag.Resolve(Environment.GetEnvironmentVariable("SKIVIEW_DAILY_CHALLENGE"), SkiViewArgs.Get("daily"));
                Debug.Log("[SkiView] daily challenge " + (Enabled ? "on" : "off (?daily=0 / SKIVIEW_DAILY_CHALLENGE=0)"));
            }
            if (!Enabled || inst != null) return;
            var go = new GameObject("SkiDailyChallenge"); DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiDailyChallengeController>();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (inst != null) { inst.sceneSerial++; inst.game = null; inst.layer = null; inst.seekT = 0; } }
        static long Now() { return DcCal.UnixFromTicks(DateTime.UtcNow.Ticks); }

        void Awake()
        {
            var shipped = new bool[DcLakes.Count];
            for (int i = 0; i < DcLakes.Count; i++) for (int j = 0; j < SkiViewUI.LAKES.Length; j++) if (SkiViewUI.LAKES[j].id == DcLakes.Ids[i]) shipped[i] = true;
            var rot = new DcRotation(shipped);
            daily = new DcDaily(rot, new DcStore(new Files(Application.persistentDataPath)), SkierSim.ROPE_LABEL, SkierSim.ROPE_M);
            daily.Boot(Now());
            var p = daily.Today_;
            Debug.Log("[SkiView] daily: " + DcCal.Iso(p.Day) + " lake=" + DcLakes.Ids[p.Lake] + (p.Substituted ? " (stands in for " + DcLakes.Ids[p.CanonLake] + ", not in this build)" : "") + " disc=" + p.Disc + " streak=" + daily.Book.StreakOn(daily.Today));
        }
        void OnApplicationQuit() { daily?.Quit(); }
        void OnDestroy() { if (inst == this) inst = null; SceneManager.sceneLoaded -= OnScene; }

        void LateUpdate()
        {
            if (game == null && !Seek()) { live.hasGame = false; }
            if (game != null && (layer == null || layer.panel == null) && --attachT <= 0) { attachT = 30; Attach(); }
            var ui = SkiViewUI.Instance;
            if (game != null) game.DailyRead(ref live); else live.hasGame = false;
            live.title = ui != null && ui.TitleOpen; live.scene = sceneSerial;
            if (pendingLaunch) TryLaunch();
            daily.Tick(Now(), Time.unscaledDeltaTime, SkiViewGame.ReducedMotion, in live);
            if (layer != null) Apply();
        }

        bool Seek()
        {
            if (--seekT > 0) return false;
            seekT = 30; game = FindFirstObjectByType<SkiViewGame>();
            if (game != null && !divSet) { divSet = true; game.DailyDivision(in daily.Today_, out int a, out float b, out float c, out float d, out float e); daily.SetDivision(a, b, c, d, e); }
            return game != null;
        }

        // ---------------- launch (cold) ----------------
        void Tap(bool official)
        {
            long now = Now();
            bool go = official ? daily.OfficialTap(now) : daily.PracticeTap(now);
            if (!go) return;
            pendingLaunch = true; launchWait = 0;
            string id = DcLakes.Ids[daily.Sess.Lake];
            if (game != null && game.lakeId != id && SkiViewBoot.Active) { SkiViewUI.Instance?.CloseMenus(); SkiViewBoot.Load(SkiViewBoot.SceneKey(id)); }
        }
        void TryLaunch()
        {
            if (daily.State == DcSession.Idle) { pendingLaunch = false; return; }
            if (game == null) return;
            if (game.lakeId != DcLakes.Ids[daily.Sess.Lake]) { if (++launchWait > 600 && !SkiViewBoot.Active) pendingLaunch = false; return; }   // editor without the boot loader: the DcDaily timeout releases the attempt
            pendingLaunch = false;
            SkiViewUI.Instance?.CloseMenus();
            game.DailyLaunch(in daily.Sess);
            game.DailyRead(ref live);
            daily.MarkStarted(sceneSerial, live.passId);
            Debug.Log("[SkiView] daily: " + (daily.State == DcSession.Practice ? "practice" : "official attempt armed") + " on " + game.lakeId);
        }

        // ---------------- UI (cold: Attach) ----------------
        static Label Lab(VisualElement parent, float size, Color c, bool bold)
        {
            var l = new Label(""); l.style.fontSize = size; l.style.color = c; l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0; l.pickingMode = PickingMode.Ignore; parent.Add(l); return l;
        }
        static void Radius(VisualElement e, float r) { var s = e.style; s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = r; }
        static Button Btn(VisualElement parent, string name, string text, bool primary, Action click)
        {
            var b = new Button(click) { name = name, text = text }; b.style.height = 48; b.style.marginTop = 8; b.style.fontSize = 18; b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.backgroundColor = primary ? new Color(1f, 0.784f, 0.239f, 1f) : new Color(1f, 1f, 1f, 0.10f); b.style.color = primary ? new Color(0.06f, 0.06f, 0.07f, 1f) : Color.white;
            Radius(b, 12f); parent.Add(b); return b;
        }
        void Attach()
        {
            var ui = SkiViewUI.Instance; if (ui == null) return;
            var doc = ui.GetComponent<UIDocument>(); if (doc == null || doc.rootVisualElement == null) return;
            var root = doc.rootVisualElement;
            if (layer != null) layer.RemoveFromHierarchy();
            layer = new VisualElement { name = "dc-layer", pickingMode = PickingMode.Ignore }; root.Add(layer);
            layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.top = 0; layer.style.right = 0; layer.style.bottom = 0;
            var white = Color.white; var dim = new Color(1f, 1f, 1f, 0.72f); var gold = new Color(1f, 0.784f, 0.239f, 1f);
            card = new VisualElement { name = "dc-card" }; layer.Add(card);
            card.style.position = Position.Absolute; card.style.right = 32; card.style.top = 96; card.style.width = 380;
            card.style.paddingLeft = card.style.paddingRight = 18; card.style.paddingTop = card.style.paddingBottom = 14;
            card.style.backgroundColor = new Color(0.04f, 0.06f, 0.09f, 0.86f); Radius(card, 18f);
            dateL = Lab(card, 15, gold, true); lakeL = Lab(card, 22, white, true); pillL = Lab(card, 16, white, true);
            var row = new VisualElement { pickingMode = PickingMode.Ignore }; row.style.flexDirection = FlexDirection.Row; row.style.justifyContent = Justify.SpaceBetween; row.style.marginTop = 6; card.Add(row);
            resetL = Lab(row, 14, dim, false); streakL = Lab(row, 14, gold, true);
            statusL = Lab(card, 15, white, true); statusL.style.marginTop = 8; statusL.style.whiteSpace = WhiteSpace.Normal;
            rankL = Lab(card, 14, gold, true); noteL = Lab(card, 13, dim, false); noteL.style.whiteSpace = WhiteSpace.Normal;
            confirmPill = new VisualElement { pickingMode = PickingMode.Ignore }; card.Add(confirmPill); confirmPill.style.marginTop = 8;
            confirmPill.style.paddingLeft = confirmPill.style.paddingRight = 12; confirmPill.style.paddingTop = confirmPill.style.paddingBottom = 4;
            confirmPill.style.backgroundColor = new Color(1f, 0.784f, 0.239f, 0.18f); Radius(confirmPill, 12f);
            confirmL = Lab(confirmPill, 15, gold, true); confirmL.text = DcDaily.ConfirmText;
            bPractice = Btn(card, "dc-practice", DcDaily.BtnPractice, false, () => Tap(false));
            bOfficial = Btn(card, "dc-official", DcDaily.BtnOfficial, true, () => Tap(true));
            bLog = Btn(card, "dc-log", DcDaily.BtnLog, false, ToggleLog);
            logPanel = new VisualElement { name = "dc-log-panel", pickingMode = PickingMode.Ignore }; card.Add(logPanel); logPanel.style.display = DisplayStyle.None; logPanel.style.marginTop = 8;
            logL = Lab(logPanel, 13, dim, false); logL.style.whiteSpace = WhiteSpace.Normal;
            hudPill = new VisualElement { name = "dc-hud-pill", pickingMode = PickingMode.Ignore }; layer.Add(hudPill);
            hudPill.style.position = Position.Absolute; hudPill.style.top = 64; hudPill.style.left = Length.Percent(50); hudPill.style.translate = new Translate(Length.Percent(-50), 0);
            hudPill.style.paddingLeft = hudPill.style.paddingRight = 14; hudPill.style.paddingTop = hudPill.style.paddingBottom = 4;
            hudPill.style.backgroundColor = new Color(0.04f, 0.06f, 0.09f, 0.78f); Radius(hudPill, 14f);
            hudL = Lab(hudPill, 16, white, true);
            cDate = cLake = cPill = cReset = cStreak = cStatus = cRank = cNote = cHud = null; cCard = cConfirm = cHudOn = cMode = -1; cIn = -1;
            Debug.Log("[SkiView] daily: card attached");
        }
        void ToggleLog()
        {
            bool open = logPanel.style.display != DisplayStyle.Flex;
            if (open) { int n = daily.LogLines(logBuf); logL.text = n == 0 ? "NO OFFICIAL ATTEMPTS IN THE LAST 30 DAYS" : string.Join("\n", logBuf, 0, n); }
            logPanel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ---------------- per frame: writes only on change ----------------
        static void Show(VisualElement e, ref sbyte last, bool on) { sbyte v = (sbyte)(on ? 1 : 0); if (v == last) return; last = v; e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; }
        static void Text(Label l, ref string last, string v) { if (ReferenceEquals(last, v)) return; last = v; l.text = v ?? ""; }
        void Apply()
        {
            Show(card, ref cCard, daily.CardIn > 0f);
            Show(hudPill, ref cHudOn, daily.HudPill.Length > 0);
            Text(hudL, ref cHud, daily.HudPill);
            if (daily.CardIn <= 0f) return;
            int q = (int)(daily.CardIn * 32f + 0.5f);
            if (q != cIn) { cIn = q; card.style.opacity = q / 32f; card.style.translate = new Translate(0, (32 - q) * 0.5f); }
            Text(dateL, ref cDate, daily.DateText); Text(lakeL, ref cLake, daily.LakeText); Text(pillL, ref cPill, daily.PillText);
            Text(resetL, ref cReset, daily.ResetText); Text(streakL, ref cStreak, daily.StreakText); Text(statusL, ref cStatus, daily.StatusText);
            Text(rankL, ref cRank, daily.RankText); Text(noteL, ref cNote, daily.Note);
            Show(confirmPill, ref cConfirm, daily.Confirming);
            sbyte mode = (sbyte)(daily.Done ? 1 : daily.CanOfficial ? 0 : 2);
            if (mode != cMode)
            {
                cMode = mode;
                bPractice.text = mode == 1 ? DcDaily.BtnPracticeAgain : DcDaily.BtnPractice;
                bOfficial.style.display = mode == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                bLog.style.display = mode == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
    }
}
#endif
