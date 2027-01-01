#if SKIVIEW_SCORE_CARD
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using SkiView.UI;

namespace SkiView.ScoreCard
{
    /// <summary>Wave 4 B3 Post-Run Official Score Card + PB / Record Banner (SKIVIEW_SCORE_CARD compile define; runtime ?scorecard=0|1 /
    /// env SKIVIEW_SCORE_CARD=0|1, default on when compiled; ?b3sting=0 turns the built-in SkiAudio stinger bridge off).
    /// Self-boots after scene load (no hook line in any r12 file). Finds the r12 results plate (.sv-results19 with .sv-results19__pb),
    /// inserts one VisualElement "sv-official-card" (banner + official notation + round ladder + lake / division + Ski View(TM) wordmark,
    /// the block W3-14 SAVE CARD captures) right under the plate strip and, while it shows, takes the legacy banner / PASS COMPLETE /
    /// score row / rope line / PB line out of the flow (visibility + position only; r12 owns their display and keeps writing it).
    /// The CTA rows, details and next-pass caption are untouched (spec 04 owns the CTAs). Challenge runs keep the legacy plate.
    /// Text is written on the results-open frame only; per frame 0 B (style writes only on quantised change).</summary>
    [DefaultExecutionOrder(10060)]
    public sealed class SkiScoreCardOverlay : MonoBehaviour
    {
        public static bool Enabled; static bool parsed, bridge = true; static SkiScoreCardOverlay inst;
        SkiViewGame game; readonly ScDirector dir = new ScDirector(); readonly ScLadder ladder = new ScLadder(); readonly ScLines lines = new ScLines();
        ScLive live; ScFrame frame; ScPbSnapshotClock clock; ScPb pbSlalom, pbJump, pbTrick; int seekT, attachT, jumpRound, trickRound, aq = -1, sq = -1, lakeKey;
        bool jumpWas, trickWas; float oy = float.NaN; sbyte vis = -1, bannerVis = -1;
        string lakeKeys, kPb, kRope, kBuoys, kJump, kTrick;
        VisualElement plate, card, banner, shimmer, heroRow, ladderRow; Label ladderHead, bannerL, topL, heroL, hero2L, deltaL, subL, breakdownL, prevL, wordL;
        readonly VisualElement[] legacy = new VisualElement[5]; readonly VisualElement[] pills = new VisualElement[ScLadder.Cap]; readonly Label[] pillL = new Label[ScLadder.Cap];
        const string PbCls = "sv-results19__pb", JumpCls = "sv-results19--jump", TrickCls = "sv-results19--trick";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!parsed)
            {
                parsed = true;
                Enabled = ScoreCardFlag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_SCORE_CARD"), SkiViewArgs.Get("scorecard"));
                bridge = ScoreCardFlag.Apply(true, SkiViewArgs.Get("b3sting"));
                Debug.Log("[SkiView] score card " + (Enabled ? "on" + (bridge ? "" : " (stinger bridge off)") : "off (?scorecard=0 / SKIVIEW_SCORE_CARD=0)"));
            }
            if (!Enabled || inst != null) return;
            var go = new GameObject("SkiScoreCard"); DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiScoreCardOverlay>();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (inst != null) inst.Detach(); }
        void OnDestroy() { if (inst == this) inst = null; SceneManager.sceneLoaded -= OnScene; }
        void Detach() { game = null; plate = null; card = null; dir.Reset(); ladder.Reset(); }

        void LateUpdate()
        {
            if (game == null && !Seek()) return;
            if ((card == null || card.panel == null) && --attachT <= 0) { attachT = 30; Attach(); }
            game.ScoreCardRead(ref live);
            if (live.jumpOpen && !jumpWas) jumpRound++;
            if (live.trickOpen && !trickWas) trickRound++;
            jumpWas = live.jumpOpen; trickWas = live.trickOpen;
            if (live.lakeKey != lakeKey) { lakeKey = live.lakeKey; ladder.Reset(); }
            var ui = SkiViewUI.Instance;
            bool shown = plate != null && plate.style.display.value == DisplayStyle.Flex;
            ScEvent ev = plate == null ? ScEvent.Slalom : plate.ClassListContains(JumpCls) ? ScEvent.Jump : plate.ClassListContains(TrickCls) ? ScEvent.Trick : ScEvent.Slalom;
            bool applies = shown && card != null && !live.challenge && !(ui != null && ui.TutorialRunning) && !SkiViewClinic.Active && (ev != ScEvent.Slalom || live.hasSim);
            if (clock.Due(shown, live.lakeKey)) Snapshot();
            frame.visible = applies;
            frame.key = ev == ScEvent.Slalom ? live.passId : ((int)ev << 28) ^ (ev == ScEvent.Jump ? jumpRound : trickRound);
            frame.reduced = SkiViewGame.ReducedMotion;
            frame.dt = Time.unscaledDeltaTime;
            if (dir.Tick(in frame)) Fill(ev);
            Apply(applies);
        }

        bool Seek()
        {
            if (--seekT > 0) return false;
            seekT = 30; game = FindFirstObjectByType<SkiViewGame>();
            return game != null;
        }

        /// <summary>Cold, every 15 frames while the results are hidden: the stored PB before r12 saves a new one. Keys cached per lake.</summary>
        void Snapshot()
        {
            if (game == null || game.lakeId == null) return;
            if (!ReferenceEquals(lakeKeys, game.lakeId))
            {
                lakeKeys = game.lakeId; kPb = "sv.pb." + lakeKeys; kRope = kPb + ".rope"; kBuoys = kPb + ".buoys";
                kJump = SkiView.Logic.RecordKeys.Value(SkiView.Logic.EventRecord.Jump, lakeKeys); kTrick = SkiView.Logic.RecordKeys.Value(SkiView.Logic.EventRecord.Trick, lakeKeys);
            }
            if (PlayerPrefs.HasKey(kRope)) { pbSlalom.has = true; pbSlalom.rope = ScRules.ClampRope(PlayerPrefs.GetInt(kRope, 0)); pbSlalom.buoys = PlayerPrefs.GetFloat(kBuoys, 0f); }
            else
            {
                float p = PlayerPrefs.GetFloat(kPb, -1f); pbSlalom.has = p >= 0f;
                if (pbSlalom.has) { pbSlalom.buoys = (p % 6f < 0.01f && p > 0f) ? 6f : p % 6f; pbSlalom.rope = ScRules.ClampRope((int)System.Math.Floor((p - 0.01f) / 6f)); }
            }
            pbJump.metres = PlayerPrefs.GetFloat(kJump, -1f); pbJump.has = pbJump.metres > 0f && !float.IsInfinity(pbJump.metres);
            pbTrick.points = PlayerPrefs.GetFloat(kTrick, -1f); pbTrick.has = pbTrick.points > 0f && !float.IsInfinity(pbTrick.points);
        }

        // ---------------- UI ----------------
        static Color Col(uint c) { return new Color(ScTokens.R(c), ScTokens.G(c), ScTokens.B(c), ScTokens.A(c)); }
        static VisualElement Box(VisualElement parent, string name)
        {
            var e = new VisualElement { name = name, pickingMode = PickingMode.Ignore }; parent.Add(e); return e;
        }
        static Label Lab(VisualElement parent, string cls, float size, uint color, bool bold)
        {
            var l = new Label(""); if (cls != null) l.AddToClassList(cls); l.pickingMode = PickingMode.Ignore;
            l.style.fontSize = size; l.style.color = Col(color); l.style.whiteSpace = WhiteSpace.NoWrap; l.style.unityTextAlign = TextAnchor.MiddleCenter;
            if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0; l.style.paddingLeft = l.style.paddingRight = 0;
            parent.Add(l); return l;
        }
        static VisualElement Row(VisualElement parent, float gapTop)
        {
            var r = Box(parent, null); r.style.flexDirection = FlexDirection.Row; r.style.alignItems = Align.Center; r.style.justifyContent = Justify.Center;
            r.style.flexWrap = Wrap.Wrap; r.style.marginTop = gapTop; return r;
        }
        static void Radius(IStyle s, float r) { s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = r; }

        void Attach()
        {
            var ui = SkiViewUI.Instance; if (ui == null) return;
            var doc = ui.GetComponent<UIDocument>(); if (doc == null || doc.rootVisualElement == null) return;
            VisualElement found = null;
            foreach (var e in doc.rootVisualElement.Query<VisualElement>(className: "sv-results19").ToList()) if (e.Q(className: PbCls) != null) { found = e; break; }
            if (found == null) return;
            if (card != null) card.RemoveFromHierarchy();
            plate = found;
            // legacy blocks the card replaces: banner, PASS COMPLETE (first t-micro), score row, rope line (first t-label), PB line (first t-caption)
            legacy[0] = plate.Q(className: PbCls); legacy[2] = plate.Q(className: "sv-results19__row"); legacy[1] = legacy[3] = legacy[4] = null;
            foreach (var c in plate.Children())
            {
                if (legacy[1] == null && c.ClassListContains("t-micro")) legacy[1] = c;
                else if (legacy[3] == null && c.ClassListContains("t-label")) legacy[3] = c;
                else if (legacy[4] == null && c.ClassListContains("t-caption")) legacy[4] = c;
            }

            card = new VisualElement { name = "sv-official-card", pickingMode = PickingMode.Ignore }; card.AddToClassList("sv-official-card");
            int at = 0; for (int i = 0; i < plate.childCount; i++) if (plate[i].ClassListContains("sv-strip")) { at = i + 1; break; }
            plate.Insert(at, card);
            var cs = card.style; cs.flexDirection = FlexDirection.Column; cs.alignItems = Align.Stretch; cs.position = Position.Relative;
            cs.paddingBottom = 18f; cs.marginBottom = 6f; cs.display = DisplayStyle.None; cs.overflow = Overflow.Hidden;

            banner = Box(card, "sv-official-card__banner"); banner.AddToClassList("sv-official-card__banner");
            var bs = banner.style; bs.overflow = Overflow.Hidden; bs.paddingTop = bs.paddingBottom = 8f; bs.marginBottom = 10f; Radius(bs, 6f);
            shimmer = Box(banner, "sv-official-card__shimmer"); var ss = shimmer.style; ss.position = Position.Absolute; ss.top = 0; ss.bottom = 0; ss.width = Length.Percent(18);
            ss.backgroundColor = new Color(1f, 1f, 1f, 0.28f); ss.display = DisplayStyle.None;
            bannerL = Lab(banner, "t-h2", ScTokens.BannerFont, ScTokens.Ink, true);

            topL = Lab(card, "t-micro", ScTokens.MicroFont, ScTokens.Text2, false);
            heroRow = Row(card, 6f);
            heroL = Lab(heroRow, "t-num-xl", ScTokens.HeroFont, ScTokens.Text, true);
            hero2L = Lab(heroRow, "t-num-xl", ScTokens.HeroFont * 0.62f, ScTokens.Text2, false); hero2L.style.marginLeft = 14f;
            deltaL = Lab(heroRow, "t-caption", ScTokens.CaptionFont, ScTokens.Gold, true); deltaL.style.marginLeft = 14f;
            var ds = deltaL.style; ds.backgroundColor = Col(ScTokens.Pill); ds.paddingLeft = ds.paddingRight = 10f; ds.paddingTop = ds.paddingBottom = 3f; Radius(ds, 12f);
            subL = Lab(card, "t-caption", ScTokens.CaptionFont, ScTokens.Text2, false); subL.style.marginTop = 2f;
            breakdownL = Lab(card, "t-caption", ScTokens.CaptionFont, ScTokens.Text, false); breakdownL.style.marginTop = 6f;
            ladderHead = Lab(card, "t-micro", ScTokens.MicroFont, ScTokens.Text2, false); ladderHead.text = "ROUND LADDER:"; ladderHead.style.marginTop = 12f;
            ladderRow = Row(card, 4f);
            for (int i = 0; i < ScLadder.Cap; i++)
            {
                var p = pills[i] = Box(ladderRow, null); var ps = p.style; ps.backgroundColor = Col(ScTokens.Pill); Radius(ps, 4f);
                ps.paddingLeft = ps.paddingRight = 8f; ps.paddingTop = ps.paddingBottom = 2f; ps.marginLeft = ps.marginRight = 3f; ps.marginTop = 3f;
                ps.borderTopWidth = ps.borderBottomWidth = ps.borderLeftWidth = ps.borderRightWidth = 1f;
                ps.borderTopColor = ps.borderBottomColor = ps.borderLeftColor = ps.borderRightColor = Col(ScTokens.Slate);
                pillL[i] = Lab(p, "t-hud-val", ScTokens.PillFont, ScTokens.Text, true); ps.display = DisplayStyle.None;
            }
            prevL = Lab(card, "t-caption", ScTokens.CaptionFont, ScTokens.Text2, false); prevL.style.marginTop = 12f;
            wordL = Lab(card, "t-micro", ScTokens.WordmarkFont, ScTokens.Text2, false); wordL.text = ScText.Wordmark;
            var ws = wordL.style; ws.position = Position.Absolute; ws.right = 4f; ws.bottom = 0f; ws.opacity = 0.7f;
            aq = -1; sq = -1; oy = float.NaN; vis = -1; bannerVis = -1;
            Debug.Log("[SkiView] score card: attached (sv-official-card inside the results plate)");
        }

        /// <summary>Cold: the results-open frame of a new result only. Builds the lines, writes the labels, raises the stinger cue.</summary>
        void Fill(ScEvent ev)
        {
            if (card == null) return;
            bool metric = SkiViewUI.Kmh;
            game.ScoreCardInput(out ScInput s, ev, metric);
            s.pb = ev == ScEvent.Slalom ? pbSlalom : ev == ScEvent.Jump ? pbJump : pbTrick;
            if (ev == ScEvent.Slalom) ladder.Push(live.passId, s.rope, s.buoys, s.clean);
            ScText.Build(in s, ev == ScEvent.Slalom ? ladder : null, lines);
            bannerL.text = lines.banner ?? string.Empty;
            banner.style.backgroundColor = Col(ScTokens.BannerFill(lines.header)); bannerL.style.color = Col(ScTokens.BannerText(lines.header));
            topL.text = lines.top; heroL.text = lines.hero;
            hero2L.text = lines.heroSecondary ?? string.Empty; hero2L.style.display = lines.heroSecondary != null ? DisplayStyle.Flex : DisplayStyle.None;
            deltaL.text = lines.delta ?? string.Empty; deltaL.style.display = lines.delta != null ? DisplayStyle.Flex : DisplayStyle.None;
            subL.text = lines.sub;
            breakdownL.text = lines.breakdown ?? string.Empty; breakdownL.style.display = lines.breakdown != null ? DisplayStyle.Flex : DisplayStyle.None;
            bool lad = lines.ladderCount > 0;
            ladderHead.style.display = ladderRow.style.display = lad ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < ScLadder.Cap; i++)
            {
                bool on = i < lines.ladderCount; pills[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None; if (!on) continue;
                pillL[i].text = lines.ladder[i]; var c = Col(lines.ladderClean[i] ? ScTokens.Emerald : ScTokens.Gold);
                pills[i].style.borderTopColor = pills[i].style.borderBottomColor = pills[i].style.borderLeftColor = pills[i].style.borderRightColor = c;
            }
            prevL.text = lines.prev; prevL.style.color = Col(lines.prevIsFall ? ScTokens.Gold : ScTokens.Text2);
            var cue = dir.SetHeader(lines.header, ev, frame.reduced);
            if (bridge && ScoreCardStingers.DefaultBridge && cue.Stinger != ScoreCardStinger.None) Bridge(cue);
            Debug.Log("[SkiView] score card: " + ev + " | " + (lines.banner ?? "-") + " | " + lines.hero);
        }

        /// <summary>Built-in SkiAudio cues (DefaultBridge). Course record: "ui_course_record" when the bank has it, else PersonalBest().</summary>
        static void Bridge(ScoreCardCue cue)
        {
            var a = SkiAudio.Instance; if (a == null) return;
            if (cue.Stinger == ScoreCardStinger.PersonalBest) a.PersonalBest();
            else if (cue.Stinger == ScoreCardStinger.CourseRecord && a.Play("ui_course_record", null, -3f, -2f, 1f, 0f, 0f, 2f) == null) a.PersonalBest();
        }

        void Apply(bool applies)
        {
            if (card == null) return;
            sbyte v = (sbyte)(applies ? 1 : 0);
            if (v != vis) { vis = v; card.style.display = v == 1 ? DisplayStyle.Flex : DisplayStyle.None; SetLegacy(v == 1); }
            if (v == 0) return;
            if (legacy[0] != null && legacy[0].style.visibility.value != Visibility.Hidden) SetLegacy(true);   // r12 rewrote it: re-assert
            var b = dir.Banner;
            sbyte bv = (sbyte)(b.Visible && lines.banner != null ? 1 : 0);
            if (bv != bannerVis) { bannerVis = bv; banner.style.display = bv == 1 ? DisplayStyle.Flex : DisplayStyle.None; }
            if (bv == 0) return;
            int q = b.AlphaQ; if (q != aq) { aq = q; banner.style.opacity = q / 32f; }
            if (b.OffsetY != oy) { oy = b.OffsetY; banner.style.translate = new Translate(0f, oy); }
            int s = b.ShimmerQ; if (s != sq)
            {
                sq = s; bool on = b.Shimmer && !b.Reduced && b.State == ScBannerAnim.Hold;
                shimmer.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                shimmer.style.left = Length.Percent(-20f + s * (140f / 32f));
            }
        }

        /// <summary>Takes the replaced legacy blocks out of the flow (visibility + position only, never display, which r12 owns), or restores them.</summary>
        void SetLegacy(bool hide)
        {
            for (int i = 0; i < legacy.Length; i++)
            {
                var e = legacy[i]; if (e == null) continue;
                if (hide) { e.style.visibility = Visibility.Hidden; e.style.position = Position.Absolute; }
                else { e.style.visibility = StyleKeyword.Null; e.style.position = StyleKeyword.Null; }
            }
        }
    }
}
#endif
