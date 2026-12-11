using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>210m6c-r5 Win64 players (210m6c + FACE-ZFIGHT-READABLE-210m6c-r5 scene flags); 210m6c Win64 players (store candidate: 210m6b + FACE-ZFIGHT-BLINKOFF-210m6c = Face125 head-region body cut (SKIVIEW_HEADHIDE211) + idle blink off by default;
/// 210m6b = 210m6 + POSE-210m6b + BLINK-210m6b + BLINK-210m6b-r2). Booster-only builder, not in the patch.
/// Editor-only, graphics on (never -nographics). Writes only to new folders under Builds/; earlier Builds/Win64-* folders are never touched. Same body as SkiView210m7Win.</summary>
public static class SkiView210m6cR5Win
{
    public static void Dev() => Build("Builds/Win64-210m6c-r5-dev/SkiView.exe", true, "210m6c-r5-dev");
    public static void Release() => Build("Builds/Win64-210m6c-r5/SkiView.exe", false, "210m6c-r5");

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
