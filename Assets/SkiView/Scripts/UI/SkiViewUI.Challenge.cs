using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.UI
{
    /// <summary>
    /// UI Toolkit views for:
    ///   1) Official Challenge Mode ("WIN A FREE SKI — BEAT 3 BUOYS @ 43 OFF · 36 MPH")
    ///   2) Interactive HUD Trick Controls Deck (surface spins, wake pop, Wake Backflip, Frontflip &amp; Flip 180)
    /// </summary>
    public partial class SkiViewUI
    {
        [System.NonSerialized] VisualElement challengeMenu;
        [System.NonSerialized] Label chalBestLbl, chalAttLbl, chalPrizeLbl;
        [System.NonSerialized] VisualElement trickDeck;

        void BuildChallenge()
        {
            challengeMenu = Menu(out var safe, "OFFICIAL TOURNAMENT CHALLENGE", SkiView.Accounts.SvAccountsConfig.PrizeEnabled ? "WIN A FREE SKI · 43 OFF" : "43 OFF · 36 MPH", NavBack);
            Btn("TITLE", "sv-btn sv-btn--ghost", challengeMenu.Q(className: "sv-header"), ToTitle, "back");

            var body = El("sv-body", safe);
            body.style.flexDirection = FlexDirection.Row;
            body.style.justifyContent = Justify.Center;
            body.style.alignItems = Align.Stretch;

            var card = El("sv-plate sv-plate--card", body);
            card.style.maxWidth = 980;
            card.style.flexGrow = 1;
            card.style.paddingLeft = 36; card.style.paddingRight = 36;
            card.style.paddingTop = 28; card.style.paddingBottom = 28;
            El("sv-strip", card);

            var badge = Lb("SWLM HOLDINGS OFFICIAL SHORTLINE CHALLENGE · 36 MPH · ZERO ASSISTS", "t-micro t-gold", card);
            badge.style.marginBottom = 6;

            var h = Lb(SkiView.Accounts.SvAccountsConfig.PrizeEnabled ? "BEAT 3 BUOYS @ 43 OFF — WIN A REAL FREE SKI" : "BEAT 3 BUOYS @ 43 OFF", "t-h1", card);
            h.style.marginBottom = 10;

            var desc = Lb(
                "At 43 OFF (9.75 m), the rope is 1.75 m narrower than the 11.5 m buoy line — only an elite edge change and horizontal reach past the boat pylon can carry past 3 ball. " +
                "All 9 line lengths are calibrated to real-world AWSA/IWWF tournament pass rates at 36 MPH (58 km/h) with autopilot disabled. " +
                (SkiView.Accounts.SvAccountsConfig.PrizeEnabled
                    ? "Score 3.5 or more buoys at 43 OFF to unlock your verified SWLM Free Ski Winner Claim Code."
                    : "Score 3.5 or more buoys at 43 OFF to beat the challenge."),
                "t-body", card);
            desc.style.whiteSpace = WhiteSpace.Normal;
            desc.style.marginBottom = 18;

            var statsRow = El(null, card);
            statsRow.style.flexDirection = FlexDirection.Row;
            statsRow.style.marginBottom = 20;

            VisualElement StatBox(string k, out Label val, bool gold = false)
            {
                var bx = El("sv-plate", statsRow);
                bx.style.flexGrow = 1;
                bx.style.marginRight = 14;
                bx.style.paddingLeft = 18; bx.style.paddingRight = 18;
                bx.style.paddingTop = 12; bx.style.paddingBottom = 12;
                Lb(k, "t-micro", bx);
                val = Lb("—", gold ? "t-h2 t-gold" : "t-h2", bx);
                return bx;
            }

            StatBox("CHALLENGE PERSONAL BEST", out chalBestLbl, true);
            var attBox = StatBox("OFFICIAL ATTEMPTS", out chalAttLbl, false);
            if (SkiView.Accounts.SvAccountsConfig.PrizeEnabled)
            {
                var pBox = StatBox("FREE SKI PRIZE STATUS", out chalPrizeLbl, true);
                pBox.style.marginRight = 0;
            }
            else
            {
                chalPrizeLbl = null;
                attBox.style.marginRight = 0;
            }

            var actRow = El(null, card);
            actRow.style.flexDirection = FlexDirection.Row;
            actRow.style.marginTop = 6;

            var bDirect = Btn("SKI 43 OFF NOW · 9.75 M · 36 MPH", "sv-btn sv-btn--primary", actRow, () =>
            {
                titleReturn = false;
                CloseMenus();
                EndTutorial();
                game?.BeginChallengeMode(direct43: true);
            }, "play");
            bDirect.style.flexGrow = 1;
            bDirect.style.marginRight = 14;

            var bLadder = Btn("TOURNAMENT LADDER · 28 - 43 OFF", "sv-btn", actRow, () =>
            {
                titleReturn = false;
                CloseMenus();
                EndTutorial();
                game?.BeginChallengeMode(direct43: false);
            }, "rope");
            bLadder.style.flexGrow = 1;
        }

        public void OpenChallengeModal()
        {
            if (challengeMenu == null) return;
            RefreshChallengeModal();
            Open(challengeMenu);
        }

        void RefreshChallengeModal()
        {
            if (chalBestLbl == null) return;
            chalBestLbl.text = SkiViewGame.FormatChallengeScore(SkiViewGame.ChallengeBestScore);
            chalAttLbl.text = SkiViewGame.ChallengeAttempts.ToString();
            if (chalPrizeLbl != null)
            {
                if (SkiViewGame.ChallengeWonFreeSki && !string.IsNullOrEmpty(SkiViewGame.ChallengeClaimCode))
                    chalPrizeLbl.text = "WON · " + SkiViewGame.ChallengeClaimCode;
                else
                    chalPrizeLbl.text = "BEAT 3.0 @ 43 OFF";
            }
        }

        void BuildTrickDeck(VisualElement safe)
        {
            trickDeck = El("sv-plate", safe, "trickDeck");
            trickDeck.style.position = Position.Absolute;
            trickDeck.style.bottom = 18;
            trickDeck.style.left = 24;
            trickDeck.style.right = 24;
            trickDeck.style.flexDirection = FlexDirection.Row;
            trickDeck.style.justifyContent = Justify.Center;
            trickDeck.style.alignItems = Align.Center;
            trickDeck.style.paddingTop = 8; trickDeck.style.paddingBottom = 8;
            trickDeck.style.paddingLeft = 12; trickDeck.style.paddingRight = 12;
            trickDeck.style.backgroundColor = new Color(0.05f, 0.09f, 0.14f, 0.84f);
            trickDeck.style.borderTopLeftRadius = trickDeck.style.borderTopRightRadius =
                trickDeck.style.borderBottomLeftRadius = trickDeck.style.borderBottomRightRadius = 10;
            trickDeck.pickingMode = PickingMode.Position;
            trickDeck.style.display = DisplayStyle.None;

            void AddChip(string key, string label, string pts, string actionId, bool highlight = false)
            {
                var b = new Button(() => game?.TriggerTrickAction(actionId)) { focusable = false };
                b.pickingMode = PickingMode.Position;
                b.style.flexDirection = FlexDirection.Column;
                b.style.alignItems = Align.Center;
                b.style.justifyContent = Justify.Center;
                b.style.marginLeft = 4; b.style.marginRight = 4;
                b.style.paddingLeft = 10; b.style.paddingRight = 10;
                b.style.paddingTop = 5; b.style.paddingBottom = 5;
                b.style.backgroundColor = highlight ? new Color(0.92f, 0.44f, 0.08f, 0.92f) : new Color(0.14f, 0.21f, 0.30f, 0.92f);
                b.style.borderTopLeftRadius = b.style.borderTopRightRadius =
                    b.style.borderBottomLeftRadius = b.style.borderBottomRightRadius = 7;

                var k = Lb($"[{key}] {label}", "t-micro", b);
                k.style.color = Color.white;
                k.pickingMode = PickingMode.Ignore;

                var p = Lb(pts, "t-micro", b);
                p.style.color = highlight ? new Color(1f, 0.95f, 0.82f, 1f) : new Color(0.68f, 0.84f, 0.98f, 1f);
                p.pickingMode = PickingMode.Ignore;

                trickDeck.Add(b);
            }

            AddChip("SPACE", "WAKE POP", "AIR", "pop");
            AddChip("Z", "SLIDE", "40", "slide");
            AddChip("Q", "180 L", "60/80", "spinL");
            AddChip("E", "180 R", "60/80", "spinR");
            AddChip("3", "360", "90/150", "spin360");
            AddChip("8", "WAKE 540", "310", "wake540");
            AddChip("W", "BACKFLIP", "500", "backflip", true);
            AddChip("F", "FRONTFLIP", "800", "frontflip", true);
            AddChip("7", "FLIP 180", "750", "flip180", true);
            AddChip("T", "TOE 360", "200", "toe360", true);
            AddChip("Y", "TOE WAKE B", "150", "toeWakeBack", true);
            AddChip("R", "REVERSE", "BONUS", "reverse");
        }

        void TickTrickDeck(bool trickOn)
        {
            if (trickDeck == null) return;
            bool show = trickOn && !MenuOpen && game != null && !game.TrickResultsOpen;
            trickDeck.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
