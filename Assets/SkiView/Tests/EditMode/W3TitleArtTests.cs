using NUnit.Framework;
using SkiView.Wave3;

namespace SkiView.Wave3.Tests
{
    /// <summary>Title-art hook fallback (fold-in-w123): missing / corrupt / switched-off art always leaves the boat title.</summary>
    public class W3TitleArtTests
    {
        const string SA = "C:/Game/SkiView_Data/StreamingAssets";
        static bool None(string p) => false;

        [Test] public void Default_is_auto() => Assert.AreEqual(TitleArtPolicy.Mode.Auto, TitleArtPolicy.ParseMode(null));
        [Test] public void Switch_values_parse()
        {
            Assert.AreEqual(TitleArtPolicy.Mode.Off, TitleArtPolicy.ParseMode("0"));
            Assert.AreEqual(TitleArtPolicy.Mode.On, TitleArtPolicy.ParseMode("1"));
            Assert.AreEqual(TitleArtPolicy.Mode.Auto, TitleArtPolicy.ParseMode("auto"));
        }
        [Test] public void Missing_file_keeps_boat_in_auto_and_on()
        {
            var p = TitleArtPolicy.ResolvePath(SA, None, false);
            Assert.IsNull(p);
            Assert.IsFalse(TitleArtPolicy.ShouldTry(TitleArtPolicy.Mode.Auto, p));
            Assert.AreEqual(TitleArtPolicy.Show.Boat, TitleArtPolicy.Decide(TitleArtPolicy.Mode.Auto, p, false, 0, 0));
            Assert.AreEqual(TitleArtPolicy.Show.Boat, TitleArtPolicy.Decide(TitleArtPolicy.Mode.On, p, false, 0, 0));
        }
        [Test] public void Corrupt_or_tiny_image_keeps_boat()
        {
            var p = SA + "/TitleArt/title.png";
            Assert.AreEqual(TitleArtPolicy.Show.Boat, TitleArtPolicy.Decide(TitleArtPolicy.Mode.Auto, p, false, 2, 2));
            Assert.AreEqual(TitleArtPolicy.Show.Boat, TitleArtPolicy.Decide(TitleArtPolicy.Mode.Auto, p, true, 8, 8));
        }
        [Test] public void Switch_off_keeps_boat_even_with_a_good_file()
        {
            var p = TitleArtPolicy.ResolvePath(SA, x => true, false);
            Assert.AreEqual(TitleArtPolicy.Show.Boat, TitleArtPolicy.Decide(TitleArtPolicy.Mode.Off, p, true, 1920, 1080));
        }
        [Test] public void Good_file_shows_art_png_before_jpg()
        {
            Assert.AreEqual(SA + "/TitleArt/title.png", TitleArtPolicy.ResolvePath(SA, x => true, false));
            Assert.AreEqual(SA + "/TitleArt/title.jpg", TitleArtPolicy.ResolvePath(SA, x => x.EndsWith(".jpg"), false));
            Assert.AreEqual(TitleArtPolicy.Show.Art, TitleArtPolicy.Decide(TitleArtPolicy.Mode.Auto, SA + "/TitleArt/title.jpg", true, 1920, 1080));
        }
        [Test] public void Log_line_names_state_and_path()
        {
            var s = TitleArtPolicy.Describe(TitleArtPolicy.Mode.Auto, null, TitleArtPolicy.Show.Boat, "no file");
            StringAssert.Contains("title art OFF (boat title)", s); StringAssert.Contains("switch=auto", s); StringAssert.Contains("path=(none)", s);
        }
    }
}
