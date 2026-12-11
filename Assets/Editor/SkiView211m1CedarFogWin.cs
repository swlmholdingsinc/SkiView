using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>211m1 Cedar Bend morning fog (-svfogm) Win64 players. Dedicated Builds/Win64-211m1-cedar-fog*; leaves lookfix* intact.
/// Editor-only, graphics on (never -nographics). Booster-only builder.</summary>
public static class SkiView211m1CedarFogWin
{
    public static void Dev() => Build("Builds/Win64-211m1-cedar-fog-dev/SkiView.exe", true, "211m1-cedar-fog-dev");
    public static void Release() => Build("Builds/Win64-211m1-cedar-fog/SkiView.exe", false, "211m1-cedar-fog");

    static void Build(string rel, bool dev, string tag)
    {
        bool oldDev = EditorUserBuildSettings.development; bool oldFt = PlayerSettings.enableFrameTimingStats;
        try
        {
            SkiViewBuild.EnsureRuntimeMaterials125();
            SkiViewBuilder.ConfigureProject();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            EditorUserBuildSettings.development = dev;
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.bundleVersion = SkiViewBuild.Version;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            SkiViewContent.Setup(); SkiViewContent.SelectBuilder(false);
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outp = Path.Combine(root, rel);
            if (Directory.Exists(Path.GetDirectoryName(outp)) && Directory.GetFiles(Path.GetDirectoryName(outp)).Length > 0) { Debug.LogError("[SkiView] refusing to overwrite " + outp); if (Application.isBatchMode) EditorApplication.Exit(3); return; }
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
