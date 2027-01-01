using NUnit.Framework;

namespace SkiView.Wave3.Tests
{
    /// <summary>Early morning fog is the player's choice on the lakes that offer it, off by default.</summary>
    public class TimeOfDayPresetTests
    {
        [Test] public void Only_listed_lakes_offer_it()
        {
            Assert.IsTrue(TimeOfDayPresets.HasMorningFog("cedarbend"));
            foreach (var id in new[] { "skiview", "heronmarsh", "a-lake-added-later", "Cedar Bend", "", null })
                Assert.IsFalse(TimeOfDayPresets.HasMorningFog(id), id ?? "null");
        }
        [Test] public void Normal_look_is_the_default() => Assert.IsNull(TimeOfDayPresets.MorningFogReason(true, false, false, false));
        [Test] public void Player_choice_turns_it_on() => Assert.IsNotNull(TimeOfDayPresets.MorningFogReason(true, false, false, true));
        [Test] public void Explicit_weather_beats_the_player_choice() => Assert.IsNull(TimeOfDayPresets.MorningFogReason(true, false, true, true));
        [Test] public void Command_line_beats_everything()
        {
            Assert.IsNotNull(TimeOfDayPresets.MorningFogReason(true, true, true, false));
            Assert.IsNull(TimeOfDayPresets.MorningFogReason(false, false, false, true));
        }
    }
}
