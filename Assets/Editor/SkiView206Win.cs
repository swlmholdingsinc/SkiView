using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>206 full Win64 release player (all build scenes, local Addressables content). Editor-only.</summary>
public static class SkiView206Win
{
    public static void Build()
    {
        SkiViewBuild.EnsureRuntimeMaterials125();
        SkiViewBuilder.ConfigureProject();
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        EditorUserBuildSettings.development = false;
        PlayerSettings.bundleVersion = SkiViewBuild.Version;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        SkiViewContent.Setup(); SkiViewContent.SelectBuilder(false);
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string outp = Path.Combine(root, "Builds/Win64-206/SkiView.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(outp));
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = SkiViewBuilder.BuildScenes(), locationPathName = outp, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
        string line = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " Win64 player 206 (" + SkiViewBuild.Version + "): " + r.summary.result + " | " + r.summary.totalTime.TotalSeconds.ToString("0") + "s | " + (r.summary.totalSize / 1048576.0).ToString("0.0") + " MB | errors " + r.summary.totalErrors + " | " + outp;
        Debug.Log("[SkiView] " + line);
        File.AppendAllText(Path.Combine(root, "Builds", "build-log.txt"), line + "\n");
        if (r.summary.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(2);
    }
}
