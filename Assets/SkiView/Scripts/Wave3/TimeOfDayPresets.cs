using System;

namespace SkiView
{
    /// <summary>Which lakes offer a time-of-day preset in Run Setup, and when it applies. Keyed on the lake id (scene / save key), never the
    /// display name. A lake that is not listed, or a null / unknown id, offers nothing and keeps its normal look.</summary>
    public static class TimeOfDayPresets
    {
        public const string MorningFogPref = "SkiView_CedarMorning";
        static readonly string[] MorningFogLakes = { "cedarbend" };

        public static bool HasMorningFog(string lakeId) =>
            !string.IsNullOrEmpty(lakeId) && Array.Exists(MorningFogLakes, l => string.Equals(l, lakeId, StringComparison.OrdinalIgnoreCase));

        /// <summary>Why the fog is on, or null for the lake's normal look. A command-line off or on beats everything, then an explicit weather
        /// kind (it owns sun, sky and fog), then what the player picked.</summary>
        public static string MorningFogReason(bool available, bool forced, bool explicitWeather, bool picked) =>
            !available ? null : forced ? "force" : explicitWeather ? null : picked ? "player-preset" : null;
    }
}
