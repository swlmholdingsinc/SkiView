using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.UI
{
    /// <summary>Main-menu skier select with pre-rendered portrait slots (Scott / Justin item 5). Temporary LOD0
    /// stills in 210; strand-groom portraits in 211. Assets load from Resources when present.</summary>
    public partial class SkiViewUI
    {
        VisualElement rosterRow;

        void BuildTitleRoster()
        {
            if (title == null) return;
            // 211: 4-skier pack is not in this build. Keep the current-skier pill; do not show empty portrait slots.
            if (!SkiViewGame.RosterAssetsExist())
            {
                if (rosterRow != null) { rosterRow.RemoveFromHierarchy(); rosterRow = null; }
                return;
            }
            if (skierTitleBtn != null) skierTitleBtn.style.display = DisplayStyle.None;
            if (rosterRow != null) { rosterRow.RemoveFromHierarchy(); rosterRow = null; }
            rosterRow = new VisualElement { name = "roster-picker" };
            rosterRow.style.position = Position.Absolute;
            rosterRow.style.left = 24; rosterRow.style.right = 24; rosterRow.style.bottom = 118;
            rosterRow.style.flexDirection = FlexDirection.Row;
            rosterRow.style.justifyContent = Justify.Center;
            rosterRow.style.alignItems = Align.FlexEnd;
            rosterRow.style.height = 200;
            for (int i = 0; i < SkiViewGame.Athletes.Length; i++)
            {
                int k = i;
                var a = SkiViewGame.Athletes[k];
                var b = new Button(() => PickRoster(k)) { name = "roster-" + SkiViewGame.RosterIds[k], focusable = true };
                b.AddToClassList("sv-btn");
                b.style.width = 118; b.style.height = 160;
                b.style.marginLeft = b.style.marginRight = 8;
                b.style.paddingLeft = b.style.paddingRight = 0;
                b.style.overflow = Overflow.Hidden;
                b.style.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 0.92f);
                b.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
                var tex = SkiViewGame.RosterPortrait(k);
                if (tex != null) b.style.backgroundImage = new StyleBackground(tex);
                var cap = new Label(a.name + (a.female ? " · F" : " · M"));
                cap.pickingMode = PickingMode.Ignore;
                cap.style.position = Position.Absolute; cap.style.left = 4; cap.style.right = 4; cap.style.bottom = 6;
                cap.style.unityTextAlign = TextAnchor.MiddleCenter;
                cap.style.fontSize = 13; cap.style.color = Color.white;
                b.Add(cap);
                if (tex == null)
                {
                    var ph = new Label(a.name.Substring(0, 1));
                    ph.pickingMode = PickingMode.Ignore;
                    ph.style.position = Position.Absolute; ph.style.left = 0; ph.style.right = 0; ph.style.top = 28;
                    ph.style.unityTextAlign = TextAnchor.MiddleCenter;
                    ph.style.fontSize = 48; ph.style.color = new Color(1, 1, 1, 0.7f);
                    b.Add(ph);
                }
                rosterRow.Add(b);
            }
            title.Add(rosterRow);
            RefreshTitleRoster();
        }

        void PickRoster(int k)
        {
            k = Mathf.Clamp(k, 0, SkiViewGame.Athletes.Length - 1);
            suAthlete = k;
            game?.SetAthlete(k);
            UnityEngine.PlayerPrefs.SetInt("SkiView_AthleteIdx", k);
            UnityEngine.PlayerPrefs.Save();
            if (skierTitleBtn != null && game != null) skierTitleBtn.text = game.AthleteLabel;
            RefreshTitleRoster();
            SkiAudio.Instance?.UiClick();
        }

        void RefreshTitleRoster()
        {
            if (rosterRow == null) return;
            int cur = game != null ? Mathf.Clamp(game.AthleteIdx, 0, 3) : suAthlete;
            int i = 0;
            foreach (var child in rosterRow.Children())
            {
                bool on = i == cur;
                child.style.borderTopWidth = child.style.borderBottomWidth = child.style.borderLeftWidth = child.style.borderRightWidth = on ? 3 : 1;
                child.style.borderTopColor = child.style.borderBottomColor = child.style.borderLeftColor = child.style.borderRightColor =
                    on ? new Color(0.95f, 0.85f, 0.35f) : new Color(1, 1, 1, 0.25f);
                i++;
            }
        }
    }
}
