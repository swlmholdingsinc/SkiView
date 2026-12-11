using UnityEngine;
using SkiView.Logic;

namespace SkiView.UI
{
    /// <summary>jump-control v3c: PlayerPrefs storage for the trick and jump personal bests, next to the slalom Pb / PbText helpers in
    /// SkiViewUI.P19.cs and saved the same way (on the results screen, PlayerPrefs.Save()). Slalom keys and existing device PBs are not touched.
    /// Leaderboard hook (karthik/accounts-leaderboard/PLAN.md §4 step 3): SaveEventPb is where a signed-in build would also queue the
    /// run for /runs/submit. It only runs for RecordEligible rounds, so assisted / deep-link / clinic rounds never reach it.</summary>
    public partial class SkiViewUI
    {
        /// <summary>Stored best for an event at a lake, -1 = none (same convention as Pb(lake)).</summary>
        static float EventPb(string ev, string lake) => PlayerPrefs.GetFloat(RecordKeys.Value(ev, lake), -1f);

        /// <summary>v3d/v3e: saves value + full record (LeaderboardEligible, AssistedPasses, setup fields, athlete division).</summary>
        static void SaveEventPb(string ev, string lake, float value, bool leaderboardEligible, int assistedPasses, float setupKmh, float setupRampM, float setupRopeM, string division)
        {
            var rec = EventRecord.Make(ev, value, System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(), lake, leaderboardEligible, assistedPasses, setupKmh, setupRampM, setupRopeM, division);
            PlayerPrefs.SetFloat(RecordKeys.Value(ev, lake), value);
            PlayerPrefs.SetString(RecordKeys.Record(ev, lake), rec.Serialize());
            PlayerPrefs.Save();
        }

        /// <summary>The full saved record (event, value, time, player id placeholder, lake, detail), for the future sign-in upload / leaderboard.</summary>
        public static bool TryLoadEventRecord(string ev, string lake, out EventRecord rec)
            => EventRecord.TryParse(PlayerPrefs.GetString(RecordKeys.Record(ev, lake), ""), out rec);
    }
}
