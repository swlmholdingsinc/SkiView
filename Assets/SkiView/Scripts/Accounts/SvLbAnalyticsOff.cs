using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// Belt and braces for the "Unity analytics off" ruling (Spencer section 3.7 item 4). The authoritative switches are build settings
    /// (see docs/ANALYTICS-OFF.md: ProjectSettings.asset submitAnalytics 0, UnityConnectSettings.asset all disabled, no analytics / services /
    /// diagnostics packages); SvLbLegalBuildGuard fails a flag-ON build if any of them is on. This runs once at startup, only when
    /// SKIVIEW_LB_LEGAL is defined, and turns the runtime switches off in case a package or an old setting turned them back on.
    /// </summary>
    public static class SvLbAnalyticsOff
    {
#pragma warning disable CS0618   // the Analytics statics are marked obsolete in newer Unity; they still exist and still switch collection off
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            if (!SvLbLegal.On) return;
            try
            {
#if SKIVIEW_UNITY_ANALYTICS_MODULE   // Diego r12: the Unity Analytics module is not in this project (CS1069), so there is nothing to switch off; define this only if the module is ever added
                UnityEngine.Analytics.Analytics.enabled = false;
                UnityEngine.Analytics.Analytics.deviceStatsEnabled = false;
                UnityEngine.Analytics.Analytics.limitUserTracking = true;
                UnityEngine.Analytics.PerformanceReporting.enabled = false;
#endif
            }
            catch (System.Exception e) { Debug.LogWarning("[SkiView] analytics off: " + e.Message); }
        }
#pragma warning restore CS0618
    }
}
