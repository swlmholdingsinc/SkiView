using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Redesign P0/P1a Win64 players (210m). Editor-only, graphics on (never -nographics).
/// Writes only to new folders under Builds/; Win64-210 is never touched.</summary>
public static class SkiView210mWin
{
    public static void BaseDev() => Build("Builds/Win64-210m0-baseline-dev/SkiView.exe", true, "210m0-baseline-dev");
    public static void MotionDev() => Build("Builds/Win64-210m1-motionfix-dev/SkiView.exe", true, "210m1-motionfix-dev");
    public static void MotionRelease() => Build("Builds/Win64-210m1-motionfix/SkiView.exe", false, "210m1-motionfix");

    static void Build(string rel, bool dev, string tag)
    {
        bool oldDev = EditorUserBuildSettings.development; bool oldFt = PlayerSettings.enableFrameTimingStats;
        try
        {
            SkiViewBuild.EnsureRuntimeMaterials125();
            SkiViewBuilder.ConfigureProject();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            EditorUserBuildSettings.development = dev;
            PlayerSettings.enableFrameTimingStats = true;   // CPU/GPU frame time for P1aFrameStats (tiny cost)
            PlayerSettings.bundleVersion = SkiViewBuild.Version;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            SkiViewContent.Setup(); SkiViewContent.SelectBuilder(false);
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outp = Path.Combine(root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(outp));
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = SkiViewBuilder.BuildScenes(), locationPathName = outp, target = BuildTarget.StandaloneWindows64,
                options = dev ? BuildOptions.Development : BuildOptions.None
            });
            string line = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " Win64 player " + tag + " (" + SkiViewBuild.Version + " / " + SkiViewBuild.BuildCode + (dev ? ", Development+Profiler" : ", release") + "): " + r.summary.result + " | " + r.summary.totalTime.TotalSeconds.ToString("0") + "s | " + (r.summary.totalSize / 1048576.0).ToString("0.0") + " MB | errors " + r.summary.totalErrors + " | " + outp;
            Debug.Log("[SkiView] " + line);
            File.AppendAllText(Path.Combine(root, "Builds", "build-log.txt"), line + "\n");
            if (r.summary.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(2);
        }
        finally { EditorUserBuildSettings.development = oldDev; PlayerSettings.enableFrameTimingStats = oldFt; }
    }
}
