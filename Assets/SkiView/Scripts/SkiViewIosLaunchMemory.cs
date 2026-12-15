using UnityEngine;

namespace SkiView
{
    /// <summary>iOS launch-memory guard (Dec 15 2026, App Review rejected 2.0.6 build 214: "The app crashed after the initial launch").
    /// Fresh installs start on the High preset, and the Dec 11-12 waves added about 170 MB of Resources content (ski colourways,
    /// MH heads, ski W2 maps), so launch on a lower-RAM iPhone/iPad can be killed for memory (jetsam).
    /// On iOS devices with 4 GB RAM or less (3 GB devices report about 3 GB, 4 GB devices a bit under 4 GB, 6 GB devices about 5.5 GB):
    ///   - QualitySettings.globalTextureMipmapLimit = 1 (mipmapped textures load at half width/height: about a quarter of the texture memory),
    ///   - on a fresh install with no saved preset, the Low preset is selected (same path as the existing weak-GPU auto-Low).
    /// Runs BeforeSceneLoad, before the boot scene loads the home lake. Larger devices and all other platforms are untouched.
    /// Opt out for testing: -launchmem 0. No physics, SkierSim, scoring or Addressables link changes.</summary>
    public static class SkiViewIosLaunchMemory
    {
        public const int LowMemoryMb = 4608;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            if (Application.platform != RuntimePlatform.IPhonePlayer) return;
            try
            {
                if (SkiViewArgs.Get("launchmem") == "0") { Debug.Log("[SkiView] ios launchmem OFF (-launchmem 0)"); return; }
                int mem = SystemInfo.systemMemorySize;
                if (mem <= 0 || mem > LowMemoryMb)
                {
                    Debug.Log("[SkiView] ios launchmem: memMb=" + mem + " -> unchanged");
                    return;
                }
                QualitySettings.globalTextureMipmapLimit = 1;
                bool freshPreset = !PlayerPrefs.HasKey("sv.gfx.preset");
                if (freshPreset) PlayerPrefs.SetInt("sv.gfx.preset", (int)SkiViewQuality.Preset.Low);
                Debug.Log("[SkiView] ios launchmem: memMb=" + mem + " -> mipLimit=1 freshPresetLow=" + freshPreset);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[SkiView] ios launchmem skipped: " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}
