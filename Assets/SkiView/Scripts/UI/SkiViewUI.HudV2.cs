#if SKIVIEW_HUD_V2
using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.UI
{
    /// <summary>HUD v2 + title v2 (SKIVIEW_HUD_V2 compile define, runtime ?hudv2=0|1 / env SKIVIEW_HUD_V2=0|1, default on when compiled).
    /// Two hooks in SkiViewUI.P19.cs (BuildHud19 / Tick19) and one in SkiViewUI.Title.cs (BuildTitle). The legacy scorebug, pips and call
    /// plate are still built (every legacy reference stays valid) and only hidden. Title: the legacy SLALOM / JUMP / TRICKS / CHALLENGE
    /// buttons are moved into a frosted left rail (bottom dock on 4:3 / portrait) and the secondary buttons into a bottom bar: same Button
    /// objects, so every click handler, enable state and focus call in SkiViewUI.Title.cs keeps working unchanged.
    /// Per frame (TickHudV2): game values -> HudModel (cached string refs) -> UI writes only where a reference / bit / byte changed. 0 B/frame
    /// steady state in this file; HudCall (game code, builds "SET UP · ..." strings) is sampled every 8th frame outside jump runs.</summary>
    public partial class SkiViewUI
    {
        bool hudV2;
        VisualElement v2Band, v2Pill, v2Crest, v2Pips, v2ToastBox, v2Trick, v2ComboBox;
        Label v2A, v2B, v2C, v2Score, v2Clock, v2Buoys, v2ToastText, v2ComboText, v2LakeLabel;
        readonly VisualElement[] v2PipEl = new VisualElement[7];
        readonly byte[] v2PipLast = { 255, 255, 255, 255, 255, 255, 255 };
        HudStrings v2Str; HudInput v2In; HudOutput v2Out, v2Last; ToastState v2Toast;
        HudEl v2Mask = (HudEl)0xFFFF; int v2AlphaQ = -1, v2PrefT, v2CallFrame = -1000, v2LogCount = -1; float v2Off = float.NaN;
        bool v2Kmh, v2Hints; string v2CallRaw, v2CallUp, v2CallSample, v2ComboName, v2Coach, v2Lake;
        sbyte v2sKeysJump = -1, v2sSkip = -1, v2sTut = -1, v2sTrick = -1, v2sCoach = -1;

        static Color Col(uint c) { return new Color(HudTokens.R(c), HudTokens.G(c), HudTokens.B(c), HudTokens.A(c)); }
        static void GlassStyle(VisualElement e, float radius)
        {
            var s = e.style; s.backgroundColor = Col(HudTokens.Glass);
            s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = Col(HudTokens.GlassEdge);
            s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 1;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = radius;
        }
        static Label V2Label(VisualElement parent, float size, uint color, bool tabular)
        {
            var l = new Label(""); if (tabular) l.AddToClassList("t-hud-val");
            l.style.fontSize = size; l.style.color = Col(color); l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.marginLeft = l.style.marginRight = 0; l.style.paddingLeft = l.style.paddingRight = 0;
            l.pickingMode = PickingMode.Ignore; parent.Add(l); return l;
        }
        static VisualElement V2Sep(VisualElement parent)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = 1; e.style.height = 26; e.style.marginLeft = e.style.marginRight = HudTokens.Gap; e.style.backgroundColor = Col(HudTokens.GlassEdge);
            parent.Add(e); return e;
        }
        static void Show(VisualElement e, ref sbyte last, bool on)
        {
            if (e == null) return; sbyte v = (sbyte)(on ? 1 : 0); if (v == last) return;
            last = v; e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }
        static void SetText(Label l, ref string last, string v)
        {
            if (ReferenceEquals(last, v)) return;
            last = v; l.text = v ?? "";
        }
        static bool HudV2Enabled() { return HudV2Flag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_HUD_V2"), SkiViewArgs.Get("hudv2")); }

        // ---------------- HUD ----------------
        void BuildHudV2(VisualElement safe)
        {
            hudV2 = HudV2Enabled();
            Debug.Log("[SkiView] hudv2 " + (hudV2 ? "on" : "off (?hudv2=0 / SKIVIEW_HUD_V2=0): legacy HUD"));
            if (!hudV2) return;
            v2Str = new HudStrings(SkierSim.ROPE_LABEL, SkiViewGame.JUMP_PASSES);
            bug.style.display = DisplayStyle.None; pips.style.display = DisplayStyle.None; call.style.display = DisplayStyle.None;

            v2Band = new VisualElement { name = "hv2-band", pickingMode = PickingMode.Ignore };
            v2Band.style.position = Position.Absolute; v2Band.style.top = 0; v2Band.style.bottom = 0; v2Band.style.left = 0; v2Band.style.right = 0;
            safe.Add(v2Band);
            safe.RegisterCallback<GeometryChangedEvent>(e =>
            {   // ultrawide: keep the HUD inside a centred 2:1 band (the safe box is already notch-inset by SafeAreaRoot)
                var r = HudLayout.Band(e.newRect.width, e.newRect.height, 0f, 0f, 0f, 0f);
                v2Band.style.left = r.x; v2Band.style.width = r.w; v2Band.style.right = StyleKeyword.Null;
            });

            v2Pill = new VisualElement { name = "hv2-pill", pickingMode = PickingMode.Ignore };
            GlassStyle(v2Pill, HudTokens.Radius); v2Pill.style.position = Position.Absolute; v2Pill.style.left = 0; v2Pill.style.top = 0;
            v2Pill.style.flexDirection = FlexDirection.Row; v2Pill.style.alignItems = Align.Center;
            v2Pill.style.paddingLeft = v2Pill.style.paddingRight = HudTokens.PillPadX; v2Pill.style.paddingTop = v2Pill.style.paddingBottom = HudTokens.PillPadY;
            v2Band.Add(v2Pill);
            var tex = Resources.Load<Texture2D>("Branding/SeeleyCrest");   // r6b7 crest stays on the pill (pre-run / results); hidden mid-run
            if (tex != null)
            {
                v2Crest = new Image { image = tex, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                v2Crest.style.width = v2Crest.style.height = 40; v2Crest.style.marginRight = HudTokens.Gap; v2Pill.Add(v2Crest);
            }
            v2A = V2Label(v2Pill, HudTokens.ValueFont, HudTokens.Text, true); V2Sep(v2Pill);
            v2B = V2Label(v2Pill, HudTokens.ValueFont, HudTokens.Text, true); V2Sep(v2Pill);
            v2C = V2Label(v2Pill, HudTokens.ValueFont, HudTokens.Accent, true);
            v2Trick = new VisualElement { pickingMode = PickingMode.Ignore }; v2Trick.style.flexDirection = FlexDirection.Row; v2Trick.style.alignItems = Align.Center; v2Pill.Add(v2Trick);
            V2Sep(v2Trick); v2Score = V2Label(v2Trick, HudTokens.ValueFont, HudTokens.Text, true); V2Sep(v2Trick); v2Clock = V2Label(v2Trick, HudTokens.ValueFont, HudTokens.TextDim, true);
            v2ComboBox = new VisualElement { pickingMode = PickingMode.Ignore };
            GlassStyle(v2ComboBox, HudTokens.Radius); v2ComboBox.style.position = Position.Absolute; v2ComboBox.style.left = 0; v2ComboBox.style.top = 78;
            v2ComboBox.style.paddingLeft = v2ComboBox.style.paddingRight = HudTokens.PillPadX; v2ComboBox.style.paddingTop = v2ComboBox.style.paddingBottom = 4;
            v2ComboText = V2Label(v2ComboBox, HudTokens.LabelFont + 4, HudTokens.Accent, false); v2Band.Add(v2ComboBox);

            v2Pips = new VisualElement { name = "hv2-pips", pickingMode = PickingMode.Ignore };
            v2Pips.style.position = Position.Absolute; v2Pips.style.left = 0; v2Pips.style.right = 0; v2Pips.style.top = 0;
            v2Pips.style.flexDirection = FlexDirection.Row; v2Pips.style.justifyContent = Justify.Center; v2Band.Add(v2Pips);
            var row = new VisualElement { pickingMode = PickingMode.Ignore }; GlassStyle(row, HudTokens.Radius);
            row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center;
            row.style.paddingLeft = row.style.paddingRight = HudTokens.PillPadX; row.style.paddingTop = row.style.paddingBottom = 10; v2Pips.Add(row);
            for (int i = 0; i < 7; i++)
            {
                var p = new VisualElement { pickingMode = PickingMode.Ignore }; float sz = i == 0 ? HudTokens.PipSize + 6 : HudTokens.PipSize;
                p.style.width = p.style.height = sz; p.style.marginRight = i == 0 ? HudTokens.Gap + 4 : 8;
                p.style.borderTopLeftRadius = p.style.borderTopRightRadius = p.style.borderBottomLeftRadius = p.style.borderBottomRightRadius = i == 0 ? 4 : sz * 0.5f;
                p.style.borderTopWidth = p.style.borderBottomWidth = p.style.borderLeftWidth = p.style.borderRightWidth = 2;
                p.style.borderTopColor = p.style.borderBottomColor = p.style.borderLeftColor = p.style.borderRightColor = Col(HudTokens.TextDim);
                row.Add(p); v2PipEl[i] = p;
            }
            v2Buoys = V2Label(row, HudTokens.LabelFont + 6, HudTokens.Text, true); v2Buoys.style.marginLeft = 4;

            v2ToastBox = new VisualElement { name = "hv2-toast", pickingMode = PickingMode.Ignore };
            v2ToastBox.style.position = Position.Absolute; v2ToastBox.style.left = 0; v2ToastBox.style.right = 0; v2ToastBox.style.top = Length.Percent(16);
            v2ToastBox.style.flexDirection = FlexDirection.Row; v2ToastBox.style.justifyContent = Justify.Center; v2Band.Add(v2ToastBox);
            var tp = new VisualElement { pickingMode = PickingMode.Ignore }; GlassStyle(tp, HudTokens.Radius + 6);
            tp.style.paddingLeft = tp.style.paddingRight = 28; tp.style.paddingTop = tp.style.paddingBottom = 10;
            tp.style.borderBottomColor = Col(HudTokens.Accent); tp.style.borderBottomWidth = 3; v2ToastBox.Add(tp);
            v2ToastText = V2Label(tp, HudTokens.ToastFont, HudTokens.Text, false);
            v2ToastBox.style.opacity = 0f; v2ToastBox.style.display = DisplayStyle.None;
        }

        /// <summary>Called from Tick19 instead of the legacy scorebug / pips / call writes. Keeps every other Tick19 duty (trick deck, skip pill,
        /// tutorial skip, coach line, lake list refresh, jump bar, tutorial, results).</summary>
        void TickHudV2(SkierSim sim, bool jump, bool trick)
        {
            if (--v2PrefT <= 0) { v2PrefT = 30; v2Kmh = Kmh; v2Hints = Hints; }   // PlayerPrefs twice a second, not every frame
            var m = HudRules.ModeOf(trick, jump, game.ChallengeActive && sim != null);
            v2In.mode = m; v2In.phase = HudRules.PhaseOf(m, (int)game.mode, (int)game.tphase, game.JumpResultsOpen);
            v2In.kmh = v2Kmh; v2In.prize = SkiView.Accounts.SvAccountsConfig.PrizeEnabled; v2In.inPass = game.mode == SkiViewGame.Mode.Pass;
            v2In.runMph = game.RunMph; v2In.jumpKmh = game.jumpBoatKmh; v2In.rampH = game.rampHeight; v2In.jumpDist = game.JumpDistance; v2In.jumpBest = game.JumpBest;
            v2In.jumpResults = game.JumpResultsOpen; v2In.jumpPassCount = game.JumpPassCount; v2In.jumpPasses = SkiViewGame.JUMP_PASSES; v2In.passes = game.passes;
            v2In.trickKmh = game.trickBoatKmh; v2In.trickRopeM = game.trickRopeM; v2In.trickClock = game.TrickClock; v2In.trickScore = game.TrickScore;
            v2In.trickPass = game.trickPass; v2In.tphase = (int)game.tphase;
            bool hasSim = sim != null;
            v2In.ropeIndex = hasSim ? sim.ropeIndex : 0; v2In.passBuoys = hasSim ? sim.passBuoys : 0f; v2In.gatesCleared = hasSim && sim.gatesCleared;
            v2In.entryMissed = hasSim && sim.entryMissed; v2In.nextBuoy = hasSim ? sim.nextBuoy : -1;
            HudModel.Update(ref v2Out, in v2In, v2Str);
            if (!hasSim && m == HudMode.Slalom) v2Out.a = null;   // r12: empty rope cell before the sim exists

            // callout: banner first, then HudCall. Jump prompts are literals (read every frame: CUT NOW timing); other calls build strings, so sample them.
            string raw = game.bannerT > 0f && !string.IsNullOrEmpty(game.banner) ? game.banner : null;
            if (raw == null)
            {
                if (game.mode == SkiViewGame.Mode.Jump || Time.frameCount - v2CallFrame >= 8) { v2CallFrame = Time.frameCount; v2CallSample = game.HudCall; }
                raw = v2CallSample;
            }
            if (!string.Equals(raw, v2CallRaw)) { v2CallRaw = raw; v2CallUp = string.IsNullOrEmpty(raw) ? null : raw.ToUpperInvariant(); }   // once per new text
            v2Toast.Update(v2CallUp, Time.unscaledDeltaTime, SkiViewGame.ReducedMotion);

            if (trick)
            {
                var log = game.TrickLog; int n = log != null ? log.Count : 0;
                if (n != v2LogCount) { v2LogCount = n; v2ComboName = null; for (int k = n - 1; k >= 0; k--) if (log[k].credited) { v2ComboName = log[k].name; break; } }
            }
            var mask = HudRules.Mask(m, v2In.phase, v2Hints, tutStep >= 0, v2Toast.State != ToastState.Hidden, trick && v2ComboName != null, MenuOpen);

            // ---- apply: only what changed ----
            if (mask != v2Mask)
            {
                v2Mask = mask;
                v2Pill.style.display = (mask & HudEl.Pill) != 0 ? DisplayStyle.Flex : DisplayStyle.None;
                v2Pips.style.display = (mask & HudEl.Pips) != 0 ? DisplayStyle.Flex : DisplayStyle.None;
                v2ToastBox.style.display = (mask & HudEl.Toast) != 0 ? DisplayStyle.Flex : DisplayStyle.None;
                v2ComboBox.style.display = (mask & HudEl.Combo) != 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (v2Crest != null) v2Crest.style.display = (mask & HudEl.Crest) != 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (keyStrip != null) keyStrip.style.display = (mask & HudEl.KeyStrip) != 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (steerL != null) steerL.style.display = steerR.style.display = (mask & HudEl.Steer) != 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (keysJump != null) { sbyte want = (sbyte)(jump ? 1 : 0); if (want != v2sKeysJump) { v2sKeysJump = want; foreach (var e in keysJump) e.style.display = jump ? DisplayStyle.Flex : DisplayStyle.None; } }
            SetText(v2A, ref v2Last.a, v2Out.a); SetText(v2B, ref v2Last.b, v2Out.b); SetText(v2C, ref v2Last.c, v2Out.c);
            Show(v2Trick, ref v2sTrick, v2Out.score != null);
            if (v2Out.score != null) { SetText(v2Score, ref v2Last.score, v2Out.score); SetText(v2Clock, ref v2Last.clock, v2Out.clock); }
            if (trick) SetText(v2ComboText, ref v2CacheCombo, v2ComboName);
            if ((mask & HudEl.Pips) != 0)
            {
                SetText(v2Buoys, ref v2Last.buoys, v2Out.buoys);
                Pip(0, v2Out.gate == 1 ? (byte)1 : (byte)0); Pip(1, v2Out.p0); Pip(2, v2Out.p1); Pip(3, v2Out.p2); Pip(4, v2Out.p3); Pip(5, v2Out.p4); Pip(6, v2Out.p5);
            }
            if ((mask & HudEl.Toast) != 0)
            {
                SetText(v2ToastText, ref v2CacheToast, v2Toast.Shown);
                int q = v2Toast.AlphaQ; if (q != v2AlphaQ) { v2AlphaQ = q; v2ToastBox.style.opacity = q / 32f; }
                if (v2Toast.OffsetY != v2Off) { v2Off = v2Toast.OffsetY; v2ToastBox.style.translate = new Translate(0, v2Off); }
            }

            // ---- the rest of Tick19, unchanged in meaning, dirty-checked ----
            TickTrickDeck(trick);
            string coachNow = game.CoachOn ? game.CoachLine : null;
            if (!ReferenceEquals(coachNow, v2Coach)) { v2Coach = coachNow; coach.text = coachNow ?? ""; }
            Show(coach, ref v2sCoach, game.CoachOn);
            Show(skipPill, ref v2sSkip, game.InTurnaround);
            Show(tutSkip, ref v2sTut, tutStep >= 0);
            if (lakes != null && lakes.ClassListContains("sv-menu--open") && Time.frameCount % 15 == 0 && forcedPack == null) RefreshLakes(false);
            TickJumpBar(); TickTutorial(); TickResults();
        }
        string v2CacheCombo, v2CacheToast;

        void Pip(int i, byte s)
        {
            if (v2PipLast[i] == s) return; v2PipLast[i] = s;
            var st = v2PipEl[i].style;
            st.backgroundColor = s == 1 ? Col(HudTokens.Accent) : s == 2 ? Col(HudTokens.Warn) : new Color(0f, 0f, 0f, 0f);
            st.borderTopColor = st.borderBottomColor = st.borderLeftColor = st.borderRightColor = Col(s == 3 ? HudTokens.Text : s == 0 ? HudTokens.TextDim : HudTokens.Accent);
            st.scale = new Scale(new Vector3(s == 3 ? 1.25f : 1f, s == 3 ? 1.25f : 1f, 1f));
        }

        // ---------------- title ----------------
        VisualElement v2Rail, v2Bar; readonly BarItem[] v2BarItems = new BarItem[9];

        void BuildTitleV2(VisualElement tr)
        {
            if (!hudV2 || title == null || tr == null) return;
            v2Rail = new VisualElement { name = "hv2-rail" }; GlassStyle(v2Rail, 24f);
            v2Rail.style.position = Position.Absolute; v2Rail.style.paddingLeft = v2Rail.style.paddingRight = 16; v2Rail.style.paddingTop = v2Rail.style.paddingBottom = 16;
            tr.Add(v2Rail);
            var modes = new[] { title.Q<Button>("ev-slalom"), title.Q<Button>("ev-jump"), title.Q<Button>("ev-tricks"), title.Q<Button>("sec-beat") };
            foreach (var b in modes) if (b != null) { v2Rail.Add(b); V2Focusable(b, true); }

            v2Bar = new VisualElement { name = "hv2-bar" }; GlassStyle(v2Bar, 22f);
            v2Bar.style.position = Position.Absolute; v2Bar.style.flexDirection = FlexDirection.Row; v2Bar.style.justifyContent = Justify.Center; v2Bar.style.alignItems = Align.Center;
            v2Bar.style.paddingLeft = v2Bar.style.paddingRight = 10; tr.Add(v2Bar);
            var clinic = title.Q<Button>("sec-clinic"); var tour = title.Q<Button>("sec-tournament"); var rec = title.Q<Button>("sec-records");
            int n = SkiHudV2Menu.Bar(v2BarItems, SkiHudV2Slots.HasCustomize, SkiHudV2Slots.HasGhost, clinic != null, tour != null, rec != null);
            for (int i = 0; i < n; i++)
            {
                Button b = null;
                switch (v2BarItems[i])
                {
                    case BarItem.Athlete: b = skierTitleBtn; if (b != null) { b.style.position = Position.Relative; b.style.top = StyleKeyword.Null; b.style.right = StyleKeyword.Null; } break;
                    case BarItem.Lake:
                        b = new Button(() => { lakesFromSetup = false; lakesFromEvent = true; Open(lakes); }) { name = "hv2-lake" };
                        b.AddToClassList("sv-sec"); v2LakeLabel = new Label(""); v2LakeLabel.pickingMode = PickingMode.Ignore; b.Add(v2LakeLabel); break;
                    case BarItem.Settings: b = title.Q<Button>("sec-settings"); break;
                    case BarItem.Customize: b = new Button(() => SkiHudV2Slots.Customize?.Invoke()) { name = "hv2-customize", text = SkiHudV2Menu.BarLabel[(int)BarItem.Customize] }; b.AddToClassList("sv-sec"); break;
                    case BarItem.Ghost:
                    {
                        var g = new Button { name = "hv2-ghost" }; g.AddToClassList("sv-sec");
                        g.text = SkiHudV2Menu.GhostCaption(SkiHudV2Slots.GhostGet());
                        g.clicked += () => { if (!SkiHudV2Slots.HasGhost) return; bool v = !SkiHudV2Slots.GhostGet(); SkiHudV2Slots.GhostSet(v); g.text = SkiHudV2Menu.GhostCaption(v); };
                        b = g; break;
                    }
                    case BarItem.Clinic: b = clinic; break;
                    case BarItem.Tournament: b = tour; break;
                    case BarItem.Records: b = rec; break;
                    case BarItem.Credits: b = title.Q<Button>("sec-credits"); break;
                }
                if (b == null) continue;
                v2Bar.Add(b); V2Focusable(b, false);
            }
            var left = title.Q("left"); if (left != null) left.style.display = DisplayStyle.None;   // its buttons now live in the rail / bar
            tr.RegisterCallback<GeometryChangedEvent>(e => LayoutTitleV2(tr, e.newRect.width, e.newRect.height));
            title.schedule.Execute(RefreshTitleV2).Every(500);   // lake name after a scene change (text written only on change)
            RefreshTitleV2();
        }

        void RefreshTitleV2()
        {
            if (v2LakeLabel == null || game == null || ReferenceEquals(game.lakeName, v2Lake)) return;
            v2Lake = game.lakeName; v2LakeLabel.text = "LAKE · " + (v2Lake ?? "").ToUpperInvariant();
        }

        void V2Focusable(Button b, bool mode)
        {
            float scale = HudLayout.PanelScale(Screen.width, Screen.height);
            float touch = HudLayout.TouchMin(Screen.dpi, scale);
            bool phone = Application.isMobilePlatform || Mathf.Min(Screen.width, Screen.height) <= 520;
            b.focusable = true;
            b.style.minHeight = touch; b.style.minWidth = touch;
            b.style.marginLeft = b.style.marginRight = mode ? 0 : 6; b.style.marginBottom = mode ? 12 : 0; b.style.marginTop = 0;
            b.style.fontSize = Mathf.Max(HudLayout.MinFont(Screen.dpi, scale, phone), mode ? 24f : 20f);
            b.style.borderTopLeftRadius = b.style.borderTopRightRadius = b.style.borderBottomLeftRadius = b.style.borderBottomRightRadius = 16;
            b.style.borderTopWidth = b.style.borderBottomWidth = b.style.borderLeftWidth = b.style.borderRightWidth = HudTokens.FocusRing;
            var idle = new Color(0f, 0f, 0f, 0f); var ring = Col(HudTokens.Focus);
            b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = idle;
            b.RegisterCallback<FocusInEvent>(_ =>
            {   // crisp ring for keyboard / controller; touch players never see it (SafeAreaRoot sets .input-touch on touch)
                if (root != null && root.ClassListContains("input-touch")) return;
                b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = ring;
            });
            b.RegisterCallback<FocusOutEvent>(_ => { b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = idle; });
        }

        void LayoutTitleV2(VisualElement tr, float w, float h)
        {
            if (v2Rail == null || w <= 0f || h <= 0f) return;
            float scale = HudLayout.PanelScale(Screen.width, Screen.height);
            var sa = Screen.safeArea; bool phone = Application.isMobilePlatform; float min = phone ? 24f : 48f, minX = phone ? 88f : 48f;
            float l = Mathf.Max(minX, sa.xMin / scale), r = Mathf.Max(minX, (Screen.width - sa.xMax) / scale);
            float t = Mathf.Max(min, (Screen.height - sa.yMax) / scale), b = Mathf.Max(min, sa.yMin / scale);
            l = r = Mathf.Max(l, r);   // same as SafeAreaRoot.symmetricHorizontal
            var m = HudLayout.Menu(w, h, l, t, r, b, HudLayout.TouchMin(Screen.dpi, scale), SkiHudV2Menu.ModeCount);
            v2Rail.style.left = m.modes.x; v2Rail.style.top = m.modes.y; v2Rail.style.width = m.modes.w;
            v2Rail.style.flexDirection = m.rail ? FlexDirection.Column : FlexDirection.Row;
            foreach (var c in v2Rail.Children()) { c.style.minHeight = m.item; c.style.flexGrow = m.rail ? 0 : 1; c.style.marginRight = m.rail ? 0 : 8; c.style.marginBottom = m.rail ? 12 : 0; }
            v2Bar.style.left = m.bar.x; v2Bar.style.width = m.bar.w; v2Bar.style.top = m.bar.y; v2Bar.style.height = m.bar.h;
            var g = tr.Q("swlm-graffiti"); if (g != null) g.style.bottom = (h - m.bar.y) + 12f;   // keep the graffiti mark above the bar
        }
    }
}
#endif
