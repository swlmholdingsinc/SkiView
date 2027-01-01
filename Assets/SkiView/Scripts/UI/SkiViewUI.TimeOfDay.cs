using UnityEngine.UIElements;

namespace SkiView.UI
{
    /// <summary>Run Setup: TIME OF DAY row, shown only while the chosen lake offers a preset (TimeOfDayPresets). Hooked from LakeRow in
    /// SkiViewUI.Setup.cs. The choice is saved when tapped; MorningFogLook211 applies it, on this lake at once or when the lake loads.</summary>
    public partial class SkiViewUI
    {
        static readonly string[] TIME_OF_DAY = { "NORMAL", "EARLY MORNING FOG" };
        VisualElement timeOfDayRow;

        void TimeOfDayRow()
        {
            timeOfDayRow = Row("TIME OF DAY", "SAME WATER AND SCORING · CHANGES THE LIGHT ONLY");
            Seg(timeOfDayRow, TIME_OF_DAY, MorningFogLook211.PresetOn ? 1 : 0, k => MorningFogLook211.PresetOn = k == 1);
            ShowTimeOfDayRow();
        }

        void ShowTimeOfDayRow()
        {
            bool show = suLake >= 0 && suLake < LAKES.Length && TimeOfDayPresets.HasMorningFog(LAKES[suLake].id);
            timeOfDayRow.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
