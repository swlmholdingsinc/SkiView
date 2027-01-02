using System;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SkiView;

/// <summary>
/// Batchmode entry point for Blake's proxy perf gate v2:
///   Unity.exe -batchmode -projectPath ... -executeMethod SkiViewBenchRunner.Run -skiviewBench
/// Runs with graphics on (no -nographics), iOS build target, Mobile quality tier, 2868x1320 Game view,
/// enters Play Mode, runs the deterministic Bench route across all 13 lakes + cedarbend soak, flushes CSVs,
/// and exits with EditorApplication.Exit(0) (or Exit(1) on hard timeout).
/// </summary>
public static class SkiViewBenchRunner
{
    static double startedAt;
    static double hardTimeoutS = 3600.0;
    static bool exiting;

    static string GetArg(string flag)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return (i + 1 < args.Length) ? args[i + 1] : "1";
        return null;
    }

    static bool HasArg(string flag)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static void SetGameViewResolution(int width, int height)
    {
        try
        {
            var gvSizesType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizes");
            var singleType = typeof(ScriptableSingleton<>).MakeGenericType(gvSizesType);
            var instance = singleType.GetProperty("instance").GetValue(null, null);
            var currentGroup = gvSizesType.GetProperty("currentGroup").GetValue(instance, null);
            var groupType = currentGroup.GetType();
            var getTotalCount = groupType.GetMethod("GetTotalCount");
            var getGameViewSize = groupType.GetMethod("GetGameViewSize");
            int total = (int)getTotalCount.Invoke(currentGroup, null);
            int targetIdx = -1;
            for (int i = 0; i < total; i++)
            {
                var sz = getGameViewSize.Invoke(currentGroup, new object[] { i });
                int w = (int)sz.GetType().GetProperty("width").GetValue(sz, null);
                int h = (int)sz.GetType().GetProperty("height").GetValue(sz, null);
                if (w == width && h == height) { targetIdx = i; break; }
            }
            if (targetIdx < 0)
            {
                var gvSizeType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSize");
                var gvSizeTypeEnum = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizeType");
                var fixedRes = Enum.Parse(gvSizeTypeEnum, "FixedResolution");
                var newSize = Activator.CreateInstance(gvSizeType, fixedRes, width, height, $"iPhone_{width}x{height}");
                groupType.GetMethod("AddCustomSize").Invoke(currentGroup, new object[] { newSize });
                targetIdx = (int)getTotalCount.Invoke(currentGroup, null) - 1;
            }
            var gvType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            var gv = EditorWindow.GetWindow(gvType, false, null, false);
            var selProp = gvType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (selProp != null && gv != null) selProp.SetValue(gv, targetIdx, null);
            Debug.Log($"[SkiViewBenchRunner] Game view set to {width}x{height} (idx={targetIdx})");
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SkiViewBenchRunner] SetGameViewResolution fallback: " + ex.Message);
        }
    }

    public static void Run()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS)
        {
            Debug.Log("[SkiViewBenchRunner] Switching active build target to iOS...");
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS);
        }

        // Mobile quality tier (index 0) and URP renderScale = 1.0
        QualitySettings.SetQualityLevel(0, true);
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            urp.renderScale = 1.0f;

        SetGameViewResolution(2868, 1320);

        string toStr = GetArg("-skiviewTimeoutS") ?? Environment.GetEnvironmentVariable("SKIVIEW_BENCH_TIMEOUT_S");
        if (!string.IsNullOrEmpty(toStr) && double.TryParse(toStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double tv) && tv > 10.0)
            hardTimeoutS = tv;

        float soakS = -1f;
        string soakStr = GetArg("-skiviewSoakS") ?? Environment.GetEnvironmentVariable("SKIVIEW_BENCH_SOAK_S");
        if (!string.IsNullOrEmpty(soakStr) && float.TryParse(soakStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float sv) && sv > 0f)
            soakS = sv;

        bool cap60 = HasArg("-skiviewCapture60") || Environment.GetEnvironmentVariable("SKIVIEW_BENCH_CAPTURE60") == "1";
        string outDir = GetArg("-skiviewPerfDir") ?? Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_DIR");
        string prefix = GetArg("-skiviewPerfPrefix") ?? Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_PREFIX");

        SkiViewPerfLog.ArmBench(outDir, prefix, cap60, soakS);
        EditorSceneManager.OpenScene("Assets/SkiView/Scenes/SkiViewLake.unity");

        startedAt = EditorApplication.timeSinceStartup;
        exiting = false;
        EditorApplication.update += PollBench;
        Debug.Log($"[SkiViewBenchRunner] Entering Play Mode (timeout={hardTimeoutS:F0}s, capture60={cap60})");
        EditorApplication.isPlaying = true;
    }

    static void PollBench()
    {
        if (exiting) return;
        double elapsed = EditorApplication.timeSinceStartup - startedAt;
        if (SkiViewPerfLog.BenchCompleted)
        {
            exiting = true;
            EditorApplication.update -= PollBench;
            SkiViewPerfLog.FlushAndClose();
            EditorApplication.isPlaying = false;
            Debug.Log($"[SkiViewBenchRunner] Bench completed cleanly in {elapsed:F1}s -> Exit(0)");
            EditorApplication.Exit(0);
        }
        else if (elapsed >= hardTimeoutS)
        {
            exiting = true;
            EditorApplication.update -= PollBench;
            SkiViewPerfLog.FlushAndClose();
            EditorApplication.isPlaying = false;
            Debug.LogError($"[SkiViewBenchRunner] Hard timeout ({hardTimeoutS:F0}s) reached -> Exit(1)");
            EditorApplication.Exit(1);
        }
    }
}
