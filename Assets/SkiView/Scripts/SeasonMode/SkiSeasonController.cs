#if SKIVIEW_SEASON_MODE
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using SkiView.UI;

namespace SkiView.Season
{
    /// <summary>Read-only season context for other overlays (B1 intro round / seed, B2 "LEADER TO BEAT"). Written only by SkiSeasonController.</summary>
    public static class SeasonContext
    {
        public static bool Armed; public static string Round; public static int Seed; public static string LeaderName; public static string LeaderScore;
    }

    /// <summary>File store under Application.persistentDataPath (offline, local only).</summary>
    sealed class SeasonFileStore : ISeasonStore
    {
        readonly string dir; public SeasonFileStore(string d) { dir = d; }
        string P(string n) { return Path.Combine(dir, n); }
        public string Read(string n) { var p = P(n); return File.Exists(p) ? File.ReadAllText(p) : null; }
        public void Write(string n, string t) { File.WriteAllText(P(n), t); }
        public void Move(string a, string b) { var pb = P(b); if (File.Exists(pb)) File.Delete(pb); File.Move(P(a), pb); }
        public bool Exists(string n) { return File.Exists(P(n)); }
    }

    /// <summary>Wave 4 R1 Pro Tour Season Mode (SKIVIEW_SEASON_MODE compile define; runtime ?season=0|1 / env SKIVIEW_SEASON_MODE, default on when
    /// compiled). Self-boots after scene load (no hook line in any r12 file). Adds PRO TOUR SEASON to the title menu, owns 3 screens (Season Hub,
    /// Stop Standings / Cut Line, Season Finale), arms one stop at a time and turns the next eligible round at that lake into a season result.
    /// Reads game state through the read-only SkiViewGame.Season.cs partial; per frame 0 B (text is written only when a screen opens).</summary>
    [DefaultExecutionOrder(10050)]
    public sealed class SkiSeasonController : MonoBehaviour
    {
        public static bool Enabled; static bool parsed; static SkiSeasonController inst;
        SkiViewGame game; ISeasonStore store; SeasonState[] slots = new SeasonState[3]; SeasonTrack track = SeasonTrack.Slalom;
        readonly SeasonObserver obs = new SeasonObserver(); readonly SeasonWipe wipe = new SeasonWipe(); SeasonFrame frame;
        bool reSkiArmed, lakeOk; string lakeRef; int seekT, attachT, aq = -1; float ox = float.NaN, showIn = -1f;
        VisualElement root, hub, rail, top5, stand, standRows, finale, cur, titleBtn, chip; Label hubTitle, hubSub, chipL, standHead, standSub, finL, msgL;
        Button hubCta, standA, standB, standC, finCta; readonly Button[] tabs = new Button[3]; readonly int[] order = new int[SeasonTables.Field];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!parsed)
            {
                parsed = true;
                Enabled = SeasonFlag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_SEASON_MODE"), SkiViewArgs.Get("season"));
                Debug.Log("[SkiView] pro tour season " + (Enabled ? "on" : "off (?season=0 / SKIVIEW_SEASON_MODE=0)"));
            }
            if (!Enabled || inst != null) return;
            var go = new GameObject("SkiSeasonMode"); DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiSeasonController>();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (inst != null) { inst.game = null; inst.root = null; inst.lakeRef = null; } }
        void OnDestroy() { if (inst == this) inst = null; SceneManager.sceneLoaded -= OnScene; }

        void Awake()
        {
            store = new SeasonFileStore(Application.persistentDataPath);
            slots = SeasonSave.Load(store, out string from);
            Debug.Log("[SkiView] season: loaded " + SeasonSave.File + " (" + from + ")");
        }

        void LateUpdate()
        {
            if (game == null && !Seek()) return;
            if ((root == null || root.panel == null) && --attachT <= 0) { attachT = 30; Attach(); }
            var ui = SkiViewUI.Instance;
            if (!ReferenceEquals(lakeRef, game.lakeId)) { lakeRef = game.lakeId; lakeOk = LakeMatches(); }
            game.SeasonRead(ref frame);
            frame.title = ui != null && ui.TitleOpen; frame.lakeOk = lakeOk;
            bool elig = false, ch = false;
            if (obs.NeedsEligibility(in frame)) { elig = game.SeasonEligible(frame.ev); ch = game.ChallengeActive; if (frame.ev == 1) frame.jumpSecond = game.SeasonJumpSecond(); }
            var sig = obs.Tick(in frame, elig, ch);
            if (sig != SeasonSignal.None) OnRoundEnd(sig);
            if (showIn >= 0f) { showIn -= Time.unscaledDeltaTime; if (showIn < 0f) OpenStandings(); }
            wipe.Tick(Time.unscaledDeltaTime, SkiViewGame.ReducedMotion);
            Apply(ui);
        }
        bool Seek() { if (--seekT > 0) return false; seekT = 30; game = FindFirstObjectByType<SkiViewGame>(); return game != null; }

        SeasonState Cur => slots[(int)track];
        bool LakeMatches()
        {
            var s = Cur; if (s == null || s.Done) return false;
            return game.lakeId == SeasonTables.LakeIds[PlayLake(s.Lake)];
        }
        /// <summary>The lake the stop is skied at: the real lake when its scene is in the build, else the stand-in (brief 04 scenes not yet installed).</summary>
        static int PlayLake(int lake)
        {
            if (lake < SeasonTables.R12Lakes) return lake;
            return Application.CanStreamedLevelBeLoaded("SkiViewLake_" + SeasonTables.LakeIds[lake]) ? lake : SeasonTables.StandIn(lake);
        }

        // ---------------- flow ----------------
        void OnRoundEnd(SeasonSignal sig)
        {
            var s = Cur; obs.Disarm(); SeasonContext.Armed = false; SetIntro(null, 0);
            if (s == null) return;
            if (sig == SeasonSignal.NotCounted) { Msg(WhyText(obs.Why)); return; }
            bool ok = s.Phase == StopPhase.Ready ? s.SubmitPrelim(obs.Score, obs.Tie1)
                    : s.Phase == StopPhase.PrelimDone && reSkiArmed ? s.ReSki(obs.Score, obs.Tie1)
                    : s.Phase == StopPhase.FinalArmed && s.SubmitFinal(obs.Score, obs.Tie1);
            reSkiArmed = false;
            if (!ok) return;
            Persist();
            Debug.Log("[SkiView] season: stop " + (s.Stop + 1) + " round scored " + SeasonState.FormatScore(s.Track, obs.Score));
            showIn = 1.2f;
        }
        static string WhyText(NotCountedWhy w)
        {
            return w == NotCountedWhy.Assisted ? "ASSISTED ROUND · NOT COUNTED FOR THE SEASON" : w == NotCountedWhy.WrongLake ? "WRONG LAKE · SKI THIS STOP AT ITS LAKE"
                 : w == NotCountedWhy.Speed ? "BELOW TOUR SPEED · NOT COUNTED" : w == NotCountedWhy.Challenge ? "CHALLENGE LADDER RUN · NOT COUNTED" : "NOT COUNTED";
        }
        void Persist() { if (!SeasonSave.Save(store, slots)) Debug.LogWarning("[SkiView] season: save failed (progress kept in memory, retried on the next change)"); }

        void ArmStop(bool final)
        {
            var s = Cur; if (s == null || s.Done) return;
            obs.Arm(s.Track, SeasonTables.TourMph(s.Female));
            string round = (s.Championship ? "CHAMPIONSHIP " : "") + (final ? "FINAL" : reSkiArmed ? "RE-SKI QUALIFIER" : "PRELIM · STOP " + (s.Stop + 1));
            int seed = final ? s.PrelimPlace(0) : 0;
            SeasonContext.Armed = true; SeasonContext.Round = round; SeasonContext.Seed = seed;
            SeasonContext.LeaderName = null; SeasonContext.LeaderScore = null;
            if (final && s.LeaderToBeat(out int le, out int ls)) { SeasonContext.LeaderName = SeasonTables.RivalName(s.Female, le); SeasonContext.LeaderScore = SeasonState.FormatScore(s.Track, ls); }
            SetIntro(round, seed);
            int play = PlayLake(s.Lake); string id = SeasonTables.LakeIds[play];
            Close();
            if (game.lakeId == id) { lakeOk = true; SkiViewUI.Instance?.OpenTitle(); Msg("PRO TOUR · " + round + " · START " + TrackEvent(s.Track)); return; }
            lakeOk = false;
            if (SkiViewBoot.Active && (id == "skiview" || SkiViewBoot.PackInfo(id).size == 0)) { SkiViewBoot.Load(SkiViewBoot.SceneKey(id)); return; }
            Msg("INSTALL " + SeasonTables.LakeNames[play] + " IN LAKES, THEN SKI STOP " + (s.Stop + 1));   // offline-first: never starts a download itself
        }
        static string TrackEvent(SeasonTrack t) { return t == SeasonTrack.Jump ? "JUMP" : t == SeasonTrack.Tricks ? "TRICKS" : "SLALOM"; }
        static void SetIntro(string round, int seed)
        {
#if SKIVIEW_PREPASS_INTRO
            SkiView.PrePassIntro.IntroContext.Round = round; SkiView.PrePassIntro.IntroContext.Seed = seed;
#endif
        }

        // ---------------- UI ----------------
        static VisualElement Box(VisualElement p, string name, string cls = null) { var e = new VisualElement { name = name }; if (cls != null) e.AddToClassList(cls); p.Add(e); return e; }
        static Label Lab(VisualElement p, string text, float size, Color c, bool bold)
        {
            var l = new Label(text); l.style.fontSize = size; l.style.color = c; if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold; p.Add(l); return l;
        }
        static Button Btn(VisualElement p, string text, bool primary, System.Action a)
        {
            var b = new Button(a) { text = text }; b.AddToClassList("sv-btn"); if (primary) b.AddToClassList("sv-btn--primary"); p.Add(b); return b;
        }
        static readonly Color Ink = new Color(0.04f, 0.07f, 0.13f, 0.96f), Gold = new Color(1f, 0.79f, 0.24f), Crimson = new Color(0.78f, 0.10f, 0.20f), Text = Color.white, Text2 = new Color(0.78f, 0.83f, 0.90f);
        VisualElement MakeScreen(string name)
        {
            var e = Box(root, name); var s = e.style; s.position = Position.Absolute; s.left = s.right = s.top = s.bottom = 0; s.backgroundColor = Ink;
            s.paddingLeft = s.paddingRight = 36; s.paddingTop = s.paddingBottom = 28; s.display = DisplayStyle.None; return e;
        }

        void Attach()
        {
            var ui = SkiViewUI.Instance; if (ui == null) return;
            var doc = ui.GetComponent<UIDocument>(); if (doc == null || doc.rootVisualElement == null) return;
            root = doc.rootVisualElement;
            var tricks = root.Q<Button>("ev-tricks");
            if (tricks != null && tricks.parent != null && (titleBtn == null || titleBtn.panel == null))
            {
                var b = new Button(() => OpenHub()) { text = "PRO TOUR SEASON", name = "season-title-btn" };
                foreach (var c in tricks.GetClasses()) b.AddToClassList(c);
                tricks.parent.Insert(tricks.parent.IndexOf(tricks) + 1, b); titleBtn = b;
            }
            hub = MakeScreen("season-hub");
            var head = Box(hub, null); head.style.flexDirection = FlexDirection.Row; head.style.alignItems = Align.Center;
            hubTitle = Lab(head, "SKI VIEW™ PRO TOUR SEASON", 30, Text, true); Box(head, null).style.flexGrow = 1;
            for (int i = 0; i < 3; i++) { int k = i; tabs[i] = Btn(head, TrackEvent((SeasonTrack)i) + " TOUR", false, () => { track = (SeasonTrack)k; lakeRef = null; FillHub(); }); }
            Btn(head, "BACK", false, Close);
            hubSub = Lab(hub, "", 16, Text2, false);
            var body = Box(hub, null); body.style.flexDirection = FlexDirection.Row; body.style.flexGrow = 1; body.style.marginTop = 16;
            var sv = new ScrollView(ScrollViewMode.Horizontal); sv.style.flexGrow = 1; body.Add(sv); rail = sv.contentContainer; rail.style.flexDirection = FlexDirection.Row;
            top5 = Box(body, "season-top5"); top5.style.width = 300; top5.style.marginLeft = 20; top5.style.backgroundColor = new Color(0.08f, 0.12f, 0.20f, 1f);
            top5.style.paddingLeft = top5.style.paddingRight = top5.style.paddingTop = top5.style.paddingBottom = 14;
            hubCta = Btn(hub, "SKI STOP 1", true, HubCta);

            stand = MakeScreen("season-standings");
            standHead = Lab(stand, "", 26, Text, true); standSub = Lab(stand, "", 15, Text2, false);
            var sv2 = new ScrollView(ScrollViewMode.Vertical); sv2.style.flexGrow = 1; sv2.style.marginTop = 10; stand.Add(sv2); standRows = sv2.contentContainer;
            var cta = Box(stand, null); cta.style.flexDirection = FlexDirection.Row; cta.style.marginTop = 12;
            standA = Btn(cta, "ENTER FINAL", true, () => { if (Cur != null && Cur.EnterFinal()) { Persist(); ArmStop(true); } });
            standB = Btn(cta, "NEXT STOP", true, () => { var s = Cur; if (s != null && s.NextStop()) { Persist(); if (s.Done) OpenFinale(); else OpenHub(); } });
            standC = Btn(cta, "RE-SKI QUALIFIER", false, () => { if (Cur != null && Cur.CanReSki) { reSkiArmed = true; ArmStop(false); } });
            Btn(cta, "SEASON HUB", false, OpenHub);

            finale = MakeScreen("season-finale");
            Lab(finale, "SEASON FINALE", 30, Gold, true); finL = Lab(finale, "", 20, Text, false); finL.style.whiteSpace = WhiteSpace.Normal; finL.style.marginTop = 14;
            finCta = Btn(finale, "START NEW SEASON", true, () => { NewSeason(); OpenHub(); }); Btn(finale, "SEASON HUB", false, OpenHub);

            var hud = root.Q(className: "sv-hud"); var safe = hud != null ? hud.Q(className: "sv-safe") : null;
            chip = Box(safe ?? root, "season-chip"); chip.pickingMode = PickingMode.Ignore; var cs = chip.style;
            cs.position = Position.Absolute; cs.top = 10; cs.left = Length.Percent(50); cs.translate = new Translate(Length.Percent(-50), 0); cs.backgroundColor = new Color(0.04f, 0.07f, 0.13f, 0.85f);
            cs.paddingLeft = cs.paddingRight = 12; cs.paddingTop = cs.paddingBottom = 4; cs.display = DisplayStyle.None;
            chipL = Lab(chip, "", 14, Gold, true); chipL.pickingMode = PickingMode.Ignore;
            msgL = Lab(root, "", 16, Gold, true); msgL.pickingMode = PickingMode.Ignore; msgL.style.position = Position.Absolute; msgL.style.bottom = 90; msgL.style.left = 0; msgL.style.right = 0;
            msgL.style.unityTextAlign = TextAnchor.MiddleCenter; msgL.style.display = DisplayStyle.None;
            cur = null; aq = -1; ox = float.NaN;
            Debug.Log("[SkiView] season: attached (title button " + (titleBtn != null ? "added" : "missing: open with ?season-hub") + ")");
        }

        float msgT; sbyte chipVis = -1;
        void Msg(string t) { if (msgL == null) return; msgL.text = t; msgL.style.display = DisplayStyle.Flex; msgT = 4f; }
        void Apply(SkiViewUI ui)
        {
            if (root == null) return;
            sbyte cv = (sbyte)(obs.Armed && cur == null && (ui == null || !ui.MenuOpen) ? 1 : 0);
            if (cv != chipVis) { chipVis = cv; chip.style.display = cv == 1 ? DisplayStyle.Flex : DisplayStyle.None; if (cv == 1) chipL.text = "PRO TOUR · " + SeasonContext.Round; }
            if (msgT > 0f) { msgT -= Time.unscaledDeltaTime; if (msgT <= 0f) msgL.style.display = DisplayStyle.None; }
            if (cur == null) return;
            int q = wipe.AlphaQ; if (q != aq) { aq = q; cur.style.opacity = q / 32f; }
            if (wipe.OffsetX != ox) { ox = wipe.OffsetX; cur.style.translate = new Translate(ox, 0f); }
        }
        void Show(VisualElement e)
        {
            if (cur != null && cur != e) cur.style.display = DisplayStyle.None;
            cur = e; e.style.display = DisplayStyle.Flex; e.BringToFront(); wipe.Show(SkiViewGame.ReducedMotion); aq = -1; ox = float.NaN;
        }
        void Close() { if (cur != null) cur.style.display = DisplayStyle.None; cur = null; wipe.Hide(); }

        void NewSeason()
        {
            bool female = game != null && game.AthleteDivision == "open-women";
            uint seed = (uint)(System.DateTime.UtcNow.Ticks / 10000000L) * 2654435761u ^ (uint)Time.frameCount;   // time-based, never a device id
            var roster = SkiViewGame.Athletes; string name = game != null && game.AthleteIdx >= 0 && game.AthleteIdx < roster.Length ? roster[game.AthleteIdx].name : SkiViewBranding.SkierName;
            slots[(int)track] = SeasonState.New(track, female, seed, name); Persist();
        }
        void HubCta()
        {
            var s = Cur;
            if (s == null || s.Done) { NewSeason(); FillHub(); return; }
            if (s.Phase == StopPhase.Ready) ArmStop(false);
            else if (s.Phase == StopPhase.FinalArmed) ArmStop(true);
            else OpenStandings();
        }

        void OpenHub() { if (root == null) return; FillHub(); Show(hub); }
        void FillHub()
        {
            var s = Cur;
            for (int i = 0; i < 3; i++) tabs[i].EnableInClassList("sv-btn--primary", i == (int)track);
            rail.Clear(); top5.Clear();
            if (s == null) { hubSub.text = TrackEvent(track) + " TOUR · 9 STOPS · TOP-8 FINALS · FLOODLIGHT ARENA CHAMPIONSHIP (1.5x POINTS)"; hubCta.text = "START " + TrackEvent(track) + " SEASON"; return; }
            hubSub.text = (s.Female ? "OPEN WOMEN" : "OPEN MEN") + " · " + s.PlayerName + " · " + SeasonTables.FormatPoints(s.Points[0]) + " PTS · TOUR RANK #" + s.PlayerTourRank()
                        + (s.Track == SeasonTrack.Slalom ? " · QUALIFYING ROPE " + SeasonState.RopeLabel[SeasonTables.StartRope(s.Female)] + " @ " + SeasonTables.TourMph(s.Female) + " MPH" : "");
            for (int k = 0; k < SeasonTables.Stops; k++)
            {
                var c = Box(rail, null); var st = c.style; st.width = 170; st.marginRight = 10; st.paddingLeft = st.paddingRight = st.paddingTop = st.paddingBottom = 10;
                bool active = k == s.Stop && !s.Done; st.backgroundColor = active ? new Color(0.12f, 0.18f, 0.30f, 1f) : new Color(0.07f, 0.10f, 0.17f, 1f);
                if (active) { st.borderTopWidth = st.borderBottomWidth = st.borderLeftWidth = st.borderRightWidth = 2; st.borderTopColor = st.borderBottomColor = st.borderLeftColor = st.borderRightColor = Gold; }
                int l = s.Lakes[k];
                Lab(c, k == 8 ? "STOP 9 · CHAMPIONSHIP" : "STOP " + (k + 1), 12, k == 8 ? Gold : Text2, true);
                Lab(c, SeasonTables.LakeNames[l], 17, Text, true); Lab(c, SeasonTables.CondLabel[(int)SeasonTables.LakeCond[l]], 12, Text2, false);
                if (PlayLake(l) != l) Lab(c, "AT " + SeasonTables.LakeNames[PlayLake(l)] + " (SCENE PENDING)", 11, Text2, false);
                if (k == 8) Lab(c, "1.5x POINTS", 12, Gold, true);
                if (s.StopFinish[k] > 0) Lab(c, (s.StopFinish[k] <= 3 ? "TROPHY · " : "") + "P" + s.StopFinish[k], 14, s.StopFinish[k] <= 3 ? Gold : Text, true);
            }
            Lab(top5, "TOUR STANDINGS · TOP 5", 14, Gold, true);
            s.Standings(order);
            for (int i = 0; i < 5; i++) { int e = order[i]; Lab(top5, (i + 1) + ". " + EntrantName(s, e) + "  " + SeasonTables.FormatPoints(s.Points[e]), 14, e == 0 ? Gold : Text, e == 0); }
            hubCta.text = s.Done ? "START NEW SEASON" : s.Phase == StopPhase.Ready ? "SKI STOP " + (s.Stop + 1) : s.Phase == StopPhase.FinalArmed ? "SKI FINAL" : "STOP STANDINGS";
        }
        static string EntrantName(SeasonState s, int e) { return e == 0 ? s.PlayerName : SeasonTables.RivalName(s.Female, e) + " (" + SeasonTables.RivalNation(s.Female, e) + ")"; }

        void OpenStandings()
        {
            var s = Cur; if (root == null || s == null) return;
            if (s.Done) { OpenFinale(); return; }
            standRows.Clear();
            bool fin = s.Phase == StopPhase.FinalDone;
            standHead.text = "STOP " + (s.Stop + 1) + " · " + SeasonTables.LakeNames[s.Lake] + (fin ? " · FINAL RESULTS" : " · PRELIMINARY ROUND");
            standSub.text = s.Championship ? "PRO TOUR CHAMPIONSHIP · 1.5x POINTS" : SeasonTables.CondLabel[(int)SeasonTables.LakeCond[s.Lake]];
            for (int i = 0; i < SeasonTables.Field; i++)
            {
                int e = fin ? (i < 8 ? s.FinalOrder[i] : s.PrelimOrder[i]) : s.PrelimOrder[i];
                int sc = fin && i < 8 ? s.Final[e] : s.Prelim[e];
                var r = Box(standRows, null); r.style.flexDirection = FlexDirection.Row; r.style.paddingTop = r.style.paddingBottom = 4; r.style.paddingLeft = 8;
                if (e == 0) r.style.backgroundColor = new Color(1f, 0.79f, 0.24f, 0.22f);
                var a = Lab(r, (i + 1).ToString(), 15, Text2, true); a.style.width = 40;
                var n = Lab(r, EntrantName(s, e), 15, e == 0 ? Gold : Text, e == 0); n.style.flexGrow = 1;
                Lab(r, SeasonState.FormatScore(s.Track, sc), 15, Text, true);
                if (i == SeasonTables.FinalSize - 1)
                {
                    var bar = Box(standRows, "season-cutline"); bar.style.backgroundColor = Crimson; bar.style.borderBottomWidth = 3; bar.style.borderBottomColor = Gold; bar.style.paddingTop = bar.style.paddingBottom = 4;
                    var t = Lab(bar, fin ? "TOP 8 CUT LINE" : "CUT LINE — TOP 8 TO FINAL", 15, Text, true); t.style.unityTextAlign = TextAnchor.MiddleCenter;
                }
            }
            standA.style.display = s.Phase == StopPhase.PrelimDone && s.PlayerQualified ? DisplayStyle.Flex : DisplayStyle.None;
            standB.style.display = s.CanNextStop ? DisplayStyle.Flex : DisplayStyle.None;
            standC.style.display = s.CanReSki ? DisplayStyle.Flex : DisplayStyle.None;
            Show(stand);
        }
        void OpenFinale()
        {
            var s = Cur; if (root == null || s == null) return;
            finL.text = "FINAL TOUR RANK #" + s.PlayerTourRank() + " OF 16\nTOTAL POINTS " + SeasonTables.FormatPoints(s.Points[0])
                      + "\nBEST PASS OF SEASON " + SeasonState.FormatScore(s.Track, s.BestScore) + (s.BestStop >= 0 ? " · " + SeasonTables.LakeNames[s.Lakes[s.BestStop]] : "")
                      + "\nPODIUMS " + s.Podiums[0] + " · WINS " + s.Wins[0];
            Show(finale);
        }
    }
}
#endif
