using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Ski View Windows x64 release player (Diego, Dec 4 2026, r11). Same build body as SkiView210m6cR5Win (r5 Rel),
/// but writes to an absolute folder given by -svOut and restores every PlayerSettings value it touches.
/// Does not change bundleVersion or the Android versionCode. Editor-only, graphics on (never -nographics).
/// Refuses to overwrite a non-empty output folder.
/// Usage: Unity.exe -batchmode -quit -projectPath P -executeMethod SkiViewBuildWin.Release -svOut D:\SkiViewBuilds\r11\SkiView.exe</summary>
public static class SkiViewBuildWin
{
    public static void Release()
    {
        string outp = null; var a = Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-svOut") outp = a[i + 1];
        bool dev = Array.IndexOf(a, "-svDev") >= 0;   // bd12: opt-in Development player (dev-only diag files); default stays release
        if (string.IsNullOrEmpty(outp)) { Debug.LogError("[SkiView] -svOut missing"); if (Application.isBatchMode) EditorApplication.Exit(4); return; }
        var nt = UnityEditor.Build.NamedBuildTarget.Standalone;
        bool oldDev = EditorUserBuildSettings.development; bool oldFt = PlayerSettings.enableFrameTimingStats;
        var oldBackend = PlayerSettings.GetScriptingBackend(nt); var oldFs = PlayerSettings.fullScreenMode; bool oldRes = PlayerSettings.resizableWindow;
        string oldVer = PlayerSettings.bundleVersion; int oldCode = PlayerSettings.Android.bundleVersionCode;
        try
        {
            SkiViewBuild.EnsureRuntimeMaterials125();
            SkiViewBuilder.ConfigureProject();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            EditorUserBuildSettings.development = dev;
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.SetScriptingBackend(nt, ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            SkiViewContent.Setup(); SkiViewContent.SelectBuilder(false);
            string dir = Path.GetDirectoryName(outp);
            if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0) { Debug.LogError("[SkiView] refusing to overwrite " + outp); if (Application.isBatchMode) EditorApplication.Exit(3); return; }
            Directory.CreateDirectory(dir);
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = SkiViewBuilder.BuildScenes(), locationPathName = outp, target = BuildTarget.StandaloneWindows64, options = dev ? BuildOptions.Development : BuildOptions.None });
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " Win64 player r11 (" + PlayerSettings.bundleVersion + " / " + PlayerSettings.Android.bundleVersionCode + ", " + (dev ? "DEV" : "release") + "): " + r.summary.result + " | " + r.summary.totalTime.TotalSeconds.ToString("0") + "s | " + (r.summary.totalSize / 1048576.0).ToString("0.0") + " MB | errors " + r.summary.totalErrors + " | " + outp;
            Debug.Log("[SkiView] " + line);
            File.AppendAllText(Path.Combine(dir, "..", "build-log.txt"), line + "\n");
            if (r.summary.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(2);
        }
        finally
        {
            EditorUserBuildSettings.development = oldDev; PlayerSettings.enableFrameTimingStats = oldFt;
            PlayerSettings.SetScriptingBackend(nt, oldBackend); PlayerSettings.fullScreenMode = oldFs; PlayerSettings.resizableWindow = oldRes;
            PlayerSettings.bundleVersion = oldVer; PlayerSettings.Android.bundleVersionCode = oldCode;
            AssetDatabase.SaveAssets();
        }
    }
}
