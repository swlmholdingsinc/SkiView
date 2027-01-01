#if SKIVIEW_HUD_V2
using System;

namespace SkiView.UI
{
    /// <summary>Optional title-bar slots for features that live behind their own flags (Customization: SKIVIEW_CUSTOMIZE, Ghost: SKIVIEW_GHOST).
    /// The HUD v2 code never names those features: the owner registers a delegate from its own code (inside #if SKIVIEW_HUD_V2), and the
    /// button exists iff the delegate is set. Nothing registered -> no button, no cost.
    ///   SkiView.UI.SkiHudV2Slots.Customize = () => OpenCustomize();                       // Customization owner
    ///   SkiView.UI.SkiHudV2Slots.GhostGet = () => GhostOn; SkiView.UI.SkiHudV2Slots.GhostSet = v => GhostOn = v;   // Ghost owner</summary>
    public static class SkiHudV2Slots
    {
        public static Action Customize;
        public static Func<bool> GhostGet;
        public static Action<bool> GhostSet;
        public static bool HasCustomize => Customize != null;
        public static bool HasGhost => GhostGet != null && GhostSet != null;
        public static void Clear() { Customize = null; GhostGet = null; GhostSet = null; }
    }

    public enum BarItem : byte { Athlete, Lake, Settings, Customize, Ghost, Clinic, Tournament, Records, Credits }
    public enum ModeItem : byte { Slalom, Jump, Trick, Challenge }

    /// <summary>Title menu model: item order, labels, focus moves. Pure; SkiViewUI.HudV2.cs turns it into elements.</summary>
    public static class SkiHudV2Menu
    {
        public static readonly string[] ModeLabel = { "SLALOM", "JUMP", "TRICKS", "CHALLENGE" };
        public static readonly string[] BarLabel = { "ATHLETE", "LAKE", "SETTINGS", "CUSTOMIZE", "GHOST", "CLINIC", "TOURNAMENT", "RECORDS", "CREDITS" };
        public const int ModeCount = 4;

        /// <summary>Bar order: Athlete · Lake · Settings first (the compact core), then the optional slots, then the secondary entries.
        /// Writes into a caller-owned array (length >= 9); returns the count.</summary>
        public static int Bar(BarItem[] dst, bool customize, bool ghost, bool hasClinic, bool hasTournament, bool hasRecords)
        {
            int n = 0;
            dst[n++] = BarItem.Athlete; dst[n++] = BarItem.Lake; dst[n++] = BarItem.Settings;
            if (customize) dst[n++] = BarItem.Customize;
            if (ghost) dst[n++] = BarItem.Ghost;
            if (hasClinic) dst[n++] = BarItem.Clinic;
            if (hasTournament) dst[n++] = BarItem.Tournament;
            if (hasRecords) dst[n++] = BarItem.Records;
            dst[n++] = BarItem.Credits;
            return n;
        }

        /// <summary>Keyboard / controller focus move inside one group (rail: up/down, bar: left/right). Wraps; skips disabled items;
        /// returns cur when nothing else is enabled. enabledMask bit i = item i can take focus.</summary>
        public static int Move(int cur, int dir, int count, uint enabledMask)
        {
            if (count <= 0) return -1;
            for (int step = 1; step <= count; step++)
            {
                int i = ((cur + dir * step) % count + count) % count;
                if ((enabledMask & (1u << i)) != 0) return i;
            }
            return cur;
        }

        /// <summary>Ghost button caption from the slot state.</summary>
        public static string GhostCaption(bool on) { return on ? "GHOST · ON" : "GHOST · OFF"; }
    }
}
#endif
