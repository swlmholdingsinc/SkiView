using System;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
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
///
/// GPU pass (hidden Win32 desktop, editor launched WITHOUT -batchmode):
///   Unity.exe -projectPath ... -executeMethod SkiViewBenchRunner.RunGpuPass -skiviewGpuPass
///     -accept-apiupdate -skipUpgradeDialogs -silent-crashes -logFile ...
///     -skiviewPerfDir ... -skiviewPerfPrefix gpupass
/// Do not pass -batchmode, -nographics, or -quit. Renders to the screen/backbuffer at 2868x1320
/// (existing PlayModeView only; never GameView GetWindow / never opens an EditorWindow).
/// Required flags: project scripts must compile (Safe Mode runs before executeMethod);
/// -accept-apiupdate answers API updater consent; -skipUpgradeDialogs answers project-upgrade /
/// script-updating prompts; -silent-crashes suppresses the crash dialog. Save-scene prompts are
/// cleared in-process before OpenScene / play / Exit.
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
        if (SessionState.GetBool("SkiViewGpuPass_Active", false))
        {
            gpuStartedAt = double.Parse(SessionState.GetString("SkiViewGpuPass_Start", "0"), CultureInfo.InvariantCulture);
            gpuTimeoutS = double.Parse(SessionState.GetString("SkiViewGpuPass_Timeout", "1800"), CultureInfo.InvariantCulture);
            gpuExiting = false;
            HookGpuPassGuards();
            EditorApplication.update += PollGpuPass;
        }
    }
    static double startedAt;
    static double hardTimeoutS = 3600.0;
    static bool exiting;
    static double gpuStartedAt;
    static double gpuTimeoutS = 1800.0;
    static bool gpuExiting;
    static bool gpuGuardsHooked;
    static int gpuResMisses;
    static MethodInfo clearSceneDirtiness;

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

    static float ParseFloatArgCliOnly(string flag, float fallback)
    {
        string s = GetArg(flag);
        if (!string.IsNullOrEmpty(s) && s[0] != '-' && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
            return v;
        return fallback;
    }

    static string GetArgCliValue(string flag)
    {
        string s = GetArg(flag);
        if (string.IsNullOrEmpty(s) || s[0] == '-') return null;
        return s;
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

    /// <summary>
    /// Non-batchmode GPU pass. Launch on a hidden Win32 desktop with a real graphics device.
    /// Does not call GameView GetWindow and does not open EditorWindows.
    /// </summary>
    public static void RunGpuPass()
    {
        try
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);

            if (Application.isBatchMode)
            {
                Debug.LogError("[SkiViewBenchRunner] -skiviewGpuPass requires the editor without -batchmode (FrameTimingManager GPU samples need a presented backbuffer).");
                EditorApplication.Exit(1);
                return;
            }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.LogError("[SkiViewBenchRunner] -skiviewGpuPass needs a real graphics device; do not pass -nographics.");
                EditorApplication.Exit(1);
                return;
            }
            if (SessionState.GetBool("SkiViewGpuPass_Active", false) && EditorApplication.isPlaying)
                return;

            ApplyGpuPassRuntimeGuards();
            HookGpuPassGuards();
            DiscardDirtyScenesWithoutPrompt();

            if (!PlayerSettings.enableFrameTimingStats)
                PlayerSettings.enableFrameTimingStats = true;

            QualitySettings.SetQualityLevel(0, true);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                urp.renderScale = 1.0f;

            double toVal = ParseFloatArgCliOnly("-skiviewTimeoutS", 1800f);
            if (toVal > 10.0) gpuTimeoutS = toVal;

            string outDir = GetArgCliValue("-skiviewPerfDir");
            string prefix = GetArgCliValue("-skiviewPerfPrefix");
            SkiViewPerfLog.ArmGpuPass(outDir, prefix);

            if (!TryApplyExistingPlayModeResolution(SkiViewPerfLog.BENCH_RT_W, SkiViewPerfLog.BENCH_RT_H))
                Debug.LogWarning("[SkiViewBenchRunner] No existing PlayModeView yet; GPU pass will retry 2868x1320 after play starts without opening a window.");

            DiscardDirtyScenesWithoutPrompt();
            EditorSceneManager.OpenScene("Assets/SkiView/Scenes/SkiViewLake.unity");
            DiscardDirtyScenesWithoutPrompt();

            gpuStartedAt = EditorApplication.timeSinceStartup;
            SessionState.SetBool("SkiViewGpuPass_Active", true);
            SessionState.SetBool("SkiViewGpuPass_Done", false);
            SessionState.SetBool("SkiViewGpuPass_Failed", false);
            SessionState.SetString("SkiViewGpuPass_Start", gpuStartedAt.ToString("R", CultureInfo.InvariantCulture));
            SessionState.SetString("SkiViewGpuPass_Timeout", gpuTimeoutS.ToString("R", CultureInfo.InvariantCulture));
            gpuExiting = false;
            EditorApplication.update -= PollGpuPass;
            EditorApplication.update += PollGpuPass;
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            Debug.LogError("[SkiViewBenchRunner] RunGpuPass fatal: " + e);
            SessionState.SetBool("SkiViewGpuPass_Active", false);
            DiscardDirtyScenesWithoutPrompt();
            EditorApplication.Exit(1);
        }
    }

    static void PollGpuPass()
    {
        if (gpuExiting) return;
        ApplyGpuPassRuntimeGuards();
        DiscardDirtyScenesWithoutPrompt();
        if (EditorApplication.isPlaying)
        {
            if (Screen.width != SkiViewPerfLog.BENCH_RT_W || Screen.height != SkiViewPerfLog.BENCH_RT_H)
                Screen.SetResolution(SkiViewPerfLog.BENCH_RT_W, SkiViewPerfLog.BENCH_RT_H, FullScreenMode.Windowed);
            if (!TryApplyExistingPlayModeResolution(SkiViewPerfLog.BENCH_RT_W, SkiViewPerfLog.BENCH_RT_H))
            {
                gpuResMisses++;
                if (gpuResMisses > 1800)
                {
                    gpuExiting = true;
                    EditorApplication.update -= PollGpuPass;
                    SkiViewPerfLog.FlushAndClose();
                    EditorApplication.isPlaying = false;
                    Debug.LogError("[SkiViewBenchRunner] GPU pass found no existing PlayModeView to size to 2868x1320 (will not open a GameView) -> Exit(1)");
                    SessionState.SetBool("SkiViewGpuPass_Active", false);
                    DiscardDirtyScenesWithoutPrompt();
                    EditorApplication.Exit(1);
                    return;
                }
            }
            else gpuResMisses = 0;
        }

        double elapsed = EditorApplication.timeSinceStartup - gpuStartedAt;
        bool done = SkiViewPerfLog.GpuPassCompleted || SessionState.GetBool("SkiViewGpuPass_Done", false);
        bool failed = SkiViewPerfLog.GpuPassFailed || SessionState.GetBool("SkiViewGpuPass_Failed", false);
        if (done || failed)
        {
            gpuExiting = true;
            EditorApplication.update -= PollGpuPass;
            SkiViewPerfLog.FlushAndClose();
            EditorApplication.isPlaying = false;
            SessionState.SetBool("SkiViewGpuPass_Active", false);
            DiscardDirtyScenesWithoutPrompt();
            int code = failed ? 1 : 0;
            if (failed) Debug.LogError("[SkiViewBenchRunner] GPU pass failed -> Exit(1)");
            EditorApplication.Exit(code);
        }
        else if (elapsed >= gpuTimeoutS)
        {
            gpuExiting = true;
            EditorApplication.update -= PollGpuPass;
            SkiViewPerfLog.FlushAndClose();
            EditorApplication.isPlaying = false;
            Debug.LogError("[SkiViewBenchRunner] GPU pass hard timeout (" + gpuTimeoutS.ToString("F0", CultureInfo.InvariantCulture) + "s) reached -> Exit(1)");
            SessionState.SetBool("SkiViewGpuPass_Active", false);
            DiscardDirtyScenesWithoutPrompt();
            EditorApplication.Exit(1);
        }
    }

    static void ApplyGpuPassRuntimeGuards()
    {
        Application.runInBackground = true;
        EditorApplication.isPaused = false;
        QualitySettings.SetQualityLevel(0, false);
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && Math.Abs(urp.renderScale - 1.0f) > 0.001f)
            urp.renderScale = 1.0f;
    }

    static void HookGpuPassGuards()
    {
        if (gpuGuardsHooked) return;
        gpuGuardsHooked = true;
        EditorApplication.wantsToQuit += OnGpuPassWantsToQuit;
        EditorSceneManager.sceneDirtied += OnGpuPassSceneDirtied;
    }

    static bool OnGpuPassWantsToQuit()
    {
        DiscardDirtyScenesWithoutPrompt();
        return true;
    }

    static void OnGpuPassSceneDirtied(Scene scene)
    {
        ClearDirtiness(scene);
    }

    static void DiscardDirtyScenesWithoutPrompt()
    {
        int n = SceneManager.sceneCount;
        for (int i = 0; i < n; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.IsValid() && s.isDirty) ClearDirtiness(s);
        }
    }

    static void ClearDirtiness(Scene scene)
    {
        if (!scene.IsValid()) return;
        try
        {
            if (clearSceneDirtiness == null)
            {
                clearSceneDirtiness = typeof(EditorSceneManager).GetMethod("ClearSceneDirtiness",
                    BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Scene) }, null);
            }
            if (clearSceneDirtiness != null)
                clearSceneDirtiness.Invoke(null, new object[] { scene });
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// Sets 2868x1320 on an already-open PlayModeView. Never calls EditorWindow.GetWindow,
    /// PlayModeWindow.SetCustomRenderingResolution (that path GetOrCreateWindow), or CreateWindow.
    /// </summary>
    static bool TryApplyExistingPlayModeResolution(int width, int height)
    {
        try
        {
            var asm = typeof(EditorWindow).Assembly;
            object view = null;
            Type playModeViewType = asm.GetType("UnityEditor.PlayModeView");
            if (playModeViewType != null)
            {
                MethodInfo getMain = playModeViewType.GetMethod("GetMainPlayModeView",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (getMain != null) view = getMain.Invoke(null, null);
            }
            if (view == null)
            {
                Type gvType = asm.GetType("UnityEditor.GameView");
                if (gvType != null)
                {
                    UnityEngine.Object[] found = Resources.FindObjectsOfTypeAll(gvType);
                    if (found != null && found.Length > 0) view = found[0];
                }
            }
            if (view == null) return false;

            Type vt = view.GetType();
            MethodInfo setCustom = vt.GetMethod("SetCustomResolution",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new[] { typeof(Vector2), typeof(string) }, null);
            if (setCustom != null)
            {
                setCustom.Invoke(view, new object[] { new Vector2(width, height), "SkiViewGpuPass" });
                return true;
            }
            PropertyInfo targetSize = vt.GetProperty("targetSize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (targetSize != null && targetSize.CanWrite)
            {
                targetSize.SetValue(view, new Vector2(width, height), null);
                return true;
            }
            return false;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SkiViewBenchRunner] existing PlayModeView resolution: " + e.Message);
            return false;
        }
    }
}
