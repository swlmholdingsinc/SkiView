using System;

namespace SkiView.Wave3
{
    /// <summary>Title-art hook policy (Karthik 28 Nov 2026, fold-in-w123). Pure logic so EditMode can test the fallback.
    /// Switch SKIVIEW_TITLE_ART: "auto" (default) = ON only if StreamingAssets/TitleArt/title.png (or .jpg/.jpeg) exists; "1" = try it;
    /// "0" = never. Any missing / unreadable / corrupt image falls back to the boat title, which stays exactly as shipped.</summary>
    public static class TitleArtPolicy
    {
        public const string Switch = "SKIVIEW_TITLE_ART";
        public const string Folder = "TitleArt";
        public static readonly string[] Names = { "title.png", "title.jpg", "title.jpeg" };
        public const int MinSide = 16;   // anything smaller is treated as corrupt (LoadImage leaves a 2x2/8x8 placeholder on failure)

        public enum Mode { Auto, On, Off }
        public enum Show { Boat, Art }

        public static Mode ParseMode(string v)
        {
            if (string.IsNullOrEmpty(v)) return Mode.Auto;
            v = v.Trim().ToLowerInvariant();
            if (v == "0" || v == "off" || v == "false" || v == "no") return Mode.Off;
            if (v == "1" || v == "on" || v == "true" || v == "yes") return Mode.On;
            return Mode.Auto;
        }

        /// <summary>First existing candidate under streamingAssets/TitleArt, or null. remote = path cannot be probed (Android jar / WebGL URL):
        /// then the .png candidate is returned for a load attempt and the load result decides.</summary>
        public static string ResolvePath(string streamingAssets, Func<string, bool> exists, bool remote)
        {
            if (string.IsNullOrEmpty(streamingAssets)) return null;
            string dir = streamingAssets.TrimEnd('/', '\\') + "/" + Folder + "/";
            if (remote) return dir + Names[0];
            foreach (var n in Names) { var p = dir + n; if (exists != null && exists(p)) return p; }
            return null;
        }

        /// <summary>Should a load be attempted at all.</summary>
        public static bool ShouldTry(Mode m, string path) => m != Mode.Off && path != null;

        /// <summary>Final decision after the load: art only when the image decoded to a real size; everything else = boat.</summary>
        public static Show Decide(Mode m, string path, bool decoded, int width, int height)
        {
            if (!ShouldTry(m, path)) return Show.Boat;
            if (!decoded || width < MinSide || height < MinSide) return Show.Boat;
            return Show.Art;
        }

        public static string Describe(Mode m, string path, Show s, string why) =>
            "[SkiView] title art " + (s == Show.Art ? "ON" : "OFF (boat title)") + " switch=" + m.ToString().ToLowerInvariant()
            + " path=" + (path ?? "(none)") + " why=" + why;
    }
}
