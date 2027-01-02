using System;
using System.Globalization;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SkiView;

/// <summary>
/// Headless batchmode entry point for Blake's proxy perf gate v2:
///   Unity.exe -batchmode -projectPath ... -executeMethod SkiViewBenchRunner.Run -skiviewBench
/// Zero visible Editor windows (never calls EditorWindow.GetWindow); renders the bench camera to an
/// offscreen 2868x1320 RenderTexture so MainWindowHandle stays 0 and IsWindowVisible stays false.
/// Jump route for lakes whose bake left jumpRamp unset (cedarbend, villaserena, saguaro) is applied at
/// runtime by SkiViewPerfLog.EnsureBenchJumpRoute so BeginJumpRound can enter Mode.Jump on all 13 lakes.
/// Editor batchmode cannot supply GPU / render-thread FrameTimingManager samples; the perf log writes
/// gpu_ms/cpu_render_ms = -1 with gpu_src=unavailable_batchmode and keeps cpu_main_ms as the proxy.
/// </summary>
[InitializeOnLoad]
public static class SkiViewBenchRunner
{
    static SkiViewBenchRunner()
    {
        if (SessionState.GetBool("SkiViewBench_Active", false))
        {
            startedAt = double.Parse(SessionState.GetString("SkiViewBench_Start", "0"), CultureInfo.InvariantCulture);
            hardTimeoutS = double.Parse(SessionState.GetString("SkiViewBench_Timeout", "3600"), CultureInfo.InvariantCulture);
            EditorApplication.update += PollBench;
        }
    }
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

    static float ParseFloatArg(string flag, string envVar, float fallback)
    {
        string s = GetArg(flag) ?? (envVar != null ? Environment.GetEnvironmentVariable(envVar) : null);
        if (!string.IsNullOrEmpty(s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
            return v;
        return fallback;
    }

    static int ParseIntArg(string flag, string envVar, int fallback)
    {
        string s = GetArg(flag) ?? (envVar != null ? Environment.GetEnvironmentVariable(envVar) : null);
        if (!string.IsNullOrEmpty(s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
            return v;
        return fallback;
    }

    public static void Run()
    {
        // Keep headless Unity log compact (<50 KB) by suppressing verbose stack traces on LogType.Log
        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS);

        // Frame Timing Stats must stay on so FrameTimingManager / ProfilerRecorder GPU + render-thread counters
        // report non-zero values in the headless editor bench and in iOS Metal players.
        PlayerSettings.enableFrameTimingStats = true;

        // Mobile quality tier (index 0) and URP renderScale = 1.0
        QualitySettings.SetQualityLevel(0, true);
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            urp.renderScale = 1.0f;

        double toVal = ParseFloatArg("-skiviewTimeoutS", "SKIVIEW_BENCH_TIMEOUT_S", 3600f);
        if (toVal > 10.0) hardTimeoutS = toVal;

        float soakS   = ParseFloatArg("-skiviewSoakS",   "SKIVIEW_BENCH_SOAK_S",   -1f);
        float idleS   = ParseFloatArg("-skiviewIdleS",   "SKIVIEW_BENCH_IDLE_S",   -1f);
        float slalomS = ParseFloatArg("-skiviewSlalomS", "SKIVIEW_BENCH_SLALOM_S", -1f);
        float trickS  = ParseFloatArg("-skiviewTrickS",  "SKIVIEW_BENCH_TRICK_S",  -1f);
        float jumpS   = ParseFloatArg("-skiviewJumpS",   "SKIVIEW_BENCH_JUMP_S",   -1f);
        int maxLakes  = ParseIntArg("-skiviewLakes",     "SKIVIEW_BENCH_LAKES",    -1);

        bool cap60 = HasArg("-skiviewCapture60") || Environment.GetEnvironmentVariable("SKIVIEW_BENCH_CAPTURE60") == "1";
        string outDir = GetArg("-skiviewPerfDir") ?? Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_DIR");
        string prefix = GetArg("-skiviewPerfPrefix") ?? Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_PREFIX");

        SkiViewPerfLog.ArmBench(outDir, prefix, cap60, soakS, idleS, slalomS, trickS, jumpS, maxLakes);
        EditorSceneManager.OpenScene("Assets/SkiView/Scenes/SkiViewLake.unity");

        startedAt = EditorApplication.timeSinceStartup;
        SessionState.SetBool("SkiViewBench_Active", true);
        SessionState.SetString("SkiViewBench_Start", startedAt.ToString("R", CultureInfo.InvariantCulture));
        SessionState.SetString("SkiViewBench_Timeout", hardTimeoutS.ToString("R", CultureInfo.InvariantCulture));
        exiting = false;
        EditorApplication.update += PollBench;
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
            SessionState.SetBool("SkiViewBench_Active", false);
            EditorApplication.Exit(0);
        }
        else if (elapsed >= hardTimeoutS)
        {
            exiting = true;
            EditorApplication.update -= PollBench;
            SkiViewPerfLog.FlushAndClose();
            EditorApplication.isPlaying = false;
            Debug.LogError($"[SkiViewBenchRunner] Hard timeout ({hardTimeoutS:F0}s) reached -> Exit(1)");
            SessionState.SetBool("SkiViewBench_Active", false);
            EditorApplication.Exit(1);
        }
    }
}
