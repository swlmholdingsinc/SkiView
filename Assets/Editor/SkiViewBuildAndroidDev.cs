// Diego r12 Android Development APK (Dec 10 2026). Editor-only. Builds a side-loadable DEV APK with a temporary
// applicationId/product name and the Unity debug keystore; restores every PlayerSettings value it touched.
// The outer runner also md5-checks ProjectSettings and restores the bytes if Unity rewrote them.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class SkiViewBuildAndroidDev
{
    public static void Apk()
    {
        string outp = Environment.GetEnvironmentVariable("SV_APK_OUT") ?? @"D:\SkiViewBuilds\r12android_dev1\SkiViewDev.apk";
        if (File.Exists(outp)) { Debug.LogError("[SkiView] androiddev refusing to overwrite " + outp); EditorApplication.Exit(4); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(outp));
        var tgt = NamedBuildTarget.Android;
        string oldId = PlayerSettings.GetApplicationIdentifier(tgt), oldName = PlayerSettings.productName, oldDef = PlayerSettings.GetScriptingDefineSymbols(tgt);
        bool oldKs = PlayerSettings.Android.useCustomKeystore, oldDev = EditorUserBuildSettings.development, oldAab = EditorUserBuildSettings.buildAppBundle, oldSplit = PlayerSettings.Android.splitApplicationBinary;
        int rc = 0;
        try
        {
            if (oldDef.Contains("SKIVIEW_PRIZE")) { Debug.LogError("[SkiView] androiddev: SKIVIEW_PRIZE is defined for Android; refusing"); rc = 5; return; }
            SkiViewBuild.EnsureRuntimeMaterials125();
            SkiViewBuilder.ConfigureProject();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            PlayerSettings.SetApplicationIdentifier(tgt, "com.swlm.cutline.dev");
            PlayerSettings.productName = "SKI VIEW DEV";
            PlayerSettings.Android.useCustomKeystore = false;   // Unity debug keystore; the release/upload keystore is never touched
            EditorUserBuildSettings.development = true;
            SkiViewContent.Setup();
            SkiViewContent.SelectBuilder(false);                // all Addressables content inside the APK (same as SkiViewBuild.Android sideload APK)
            EditorUserBuildSettings.buildAppBundle = false; PlayerSettings.Android.splitApplicationBinary = false;
            Debug.Log($"[SkiView] androiddev id={PlayerSettings.GetApplicationIdentifier(tgt)} name={PlayerSettings.productName} versionCode={PlayerSettings.Android.bundleVersionCode} version={PlayerSettings.bundleVersion} defines='{PlayerSettings.GetScriptingDefineSymbols(tgt)}' customKeystore={PlayerSettings.Android.useCustomKeystore} backend={PlayerSettings.GetScriptingBackend(tgt)} arch={PlayerSettings.Android.targetArchitectures}");
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = SkiViewBuilder.BuildScenes(), locationPathName = outp, target = BuildTarget.Android, options = BuildOptions.Development });
            var s = r.summary;
            Debug.Log($"[SkiView] androiddev result={s.result} errors={s.totalErrors} warnings={s.totalWarnings} secs={s.totalTime.TotalSeconds:0} size={(File.Exists(outp) ? new FileInfo(outp).Length : 0)} out={outp}");
            if (s.result != BuildResult.Succeeded) rc = 2;
        }
        catch (Exception e) { Debug.LogError("[SkiView] androiddev exception: " + e); rc = 3; }
        finally
        {
            PlayerSettings.SetApplicationIdentifier(tgt, oldId); PlayerSettings.productName = oldName; PlayerSettings.Android.useCustomKeystore = oldKs;
            PlayerSettings.SetScriptingDefineSymbols(tgt, oldDef);
            EditorUserBuildSettings.development = oldDev; EditorUserBuildSettings.buildAppBundle = oldAab; PlayerSettings.Android.splitApplicationBinary = oldSplit;
            try { SkiViewContent.SelectBuilder(false); } catch { }
            AssetDatabase.SaveAssets();
            Debug.Log($"[SkiView] androiddev restored id={PlayerSettings.GetApplicationIdentifier(tgt)} name={PlayerSettings.productName} customKeystore={PlayerSettings.Android.useCustomKeystore}");
        }
        if (Application.isBatchMode) EditorApplication.Exit(rc);
    }
}
