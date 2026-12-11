using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>210m7 Win64 players (210m6b + HOLLY-V5-LIDS-210m7; 210m6 + POSE-210m6b + BLINK-210m6b + BLINK-210m6b-r2; 210m6 = 210m5-final + Ray runin-210m6 + Sol r3-privacy; was 210m5: HANDLE-LIMIT-210m5 + 210m5b + QAFIX-210m5c on the 210m4 stack: 210m3 stack + FRAMEDUMP + Raymond 211-wake-drop + QAFIX-210m4/4b).
/// Editor-only, graphics on (never -nographics). Writes only to new folders under Builds/; earlier Builds/Win64-* folders are never touched. Same body as SkiView210m4Win.</summary>
public static class SkiView210m7Win
{
    public static void Dev() => Build("Builds/Win64-210m7-dev/SkiView.exe", true, "210m7-dev");
    public static void Release() => Build("Builds/Win64-210m7/SkiView.exe", false, "210m7");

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
