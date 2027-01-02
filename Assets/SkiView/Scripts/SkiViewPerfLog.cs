using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace SkiView
{
    /// <summary>
    /// 2.0.8 Perf Logger + per-frame mixamorig joint_world.csv + Deterministic Bench Autopilot.
    /// Compiled in UNITY_EDITOR and when SKIVIEW_PERFLOG is defined; gated at runtime on -skiviewBench (or SKIVIEW_BENCH=1 in Editor).
    /// Zero getenv calls in shipping builds.
    /// </summary>
    public static class SkiViewPerfLog
    {
#if UNITY_EDITOR || SKIVIEW_PERFLOG
        public const int BENCH_SEED = 208217;

        public static readonly string[] All13LakeScenes = {
            "Assets/SkiView/Scenes/SkiViewLake.unity",
            "Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity",
            "Assets/SkiView/Scenes/SkiViewLake_saltwhite.unity",
            "Assets/SkiView/Scenes/SkiViewLake_villaserena.unity",
            "Assets/SkiView/Scenes/SkiViewLake_tallpine.unity",
            "Assets/SkiView/Scenes/SkiViewLake_heronmarsh.unity",
            "Assets/SkiView/Scenes/SkiViewLake_saguaro.unity",
            "Assets/SkiView/Scenes/SkiViewLake_harrowpond.unity",
            "Assets/SkiView/Scenes/SkiViewLake_gulfwind.unity",
            "Assets/SkiView/Scenes/SkiViewLake_marrowind.unity",
            "Assets/SkiView/Scenes/SkiViewLake_nightfire.unity",
            "Assets/SkiView/Scenes/SkiViewLake_glaciermirror.unity",
            "Assets/SkiView/Scenes/SkiViewLake_calderacove.unity",
        };

        static bool initialized;
        static bool runtimeEnabled;
        static bool enabledChecked;
        static bool benchActive;
        static bool benchCompleted;
        static bool benchArmed;
        static bool captureFramerate60;
        static int frameIndex;
        static double startTime;
        static string outDir;
        static string prefix;
        static string sessionId;

        static StreamWriter framesW;
        static StreamWriter eventsW;
        static StreamWriter jointsW;
        static Transform[] mixamoBones;
        static readonly FrameTiming[] timings = new FrameTiming[1];

        static ProfilerRecorder recTris, recVerts, recBatches, recSetPass, recGc;
        static readonly List<float> cpuMsSamples = new List<float>(4096);
        static readonly List<float> gpuMsSamples = new List<float>(4096);
        static readonly List<float> dtMsSamples = new List<float>(4096);
        static long maxTris, maxVerts, maxBatches, maxSetPass, maxGcB;
        static double maxTexMb, maxUnityMb;

        // Deterministic Bench route state
        static float benchStageT;
        static int benchLakeIdx;
        static int benchPhase; // 0=menu idle 10s, 1=slalom 60s, 2=trick 30s, 3=jump 20s, 4=cedarbend soak
        static float soakDurationS = 1200f; // 20-min default soak (override via -skiviewSoakS or SKIVIEW_BENCH_SOAK_S in Editor)
        static float slalomDurationS = 60f, trickDurationS = 30f, jumpDurationS = 20f, idleDurationS = 10f;
        static bool sceneLoading;
        static readonly StringBuilder sb = new StringBuilder(2048);

        public static bool BenchActive => benchActive;
        public static bool BenchCompleted => benchCompleted;
        public static string OutputDir => outDir;

        static string GetCliArg(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return (i + 1 < args.Length) ? args[i + 1] : "1";
            }
            return null;
        }

        static bool HasCliFlag(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool IsRuntimeEnabled()
        {
            if (enabledChecked) return runtimeEnabled;
            enabledChecked = true;
            if (benchArmed || HasCliFlag("-skiviewBench")) { runtimeEnabled = true; return true; }
#if UNITY_EDITOR
            if (Environment.GetEnvironmentVariable("SKIVIEW_BENCH") == "1" ||
                Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG") == "1")
            {
                runtimeEnabled = true;
                return true;
            }
#elif SKIVIEW_PERFLOG
            runtimeEnabled = true;
            return true;
#endif
            runtimeEnabled = false;
            return false;
        }

        /// <summary>Called by SkiViewBenchRunner before entering Play Mode.</summary>
        public static void ArmBench(string customOutDir = null, string customPrefix = null, bool fixed60 = false, float soakS = -1f)
        {
            benchArmed = true;
            benchCompleted = false;
            enabledChecked = true;
            runtimeEnabled = true;
            captureFramerate60 = fixed60;
            if (!string.IsNullOrEmpty(customOutDir)) outDir = customOutDir;
            if (!string.IsNullOrEmpty(customPrefix)) prefix = customPrefix;
            if (soakS > 0f) soakDurationS = soakS;
        }

        public static void EnsureInit(SkiViewGame game)
        {
            if (initialized) return;
            if (!IsRuntimeEnabled()) return;
            initialized = true;

            Application.targetFrameRate = 60;
            if (HasCliFlag("-skiviewCapture60")) captureFramerate60 = true;

            string cliSoak = GetCliArg("-skiviewSoakS");
            if (!string.IsNullOrEmpty(cliSoak) && float.TryParse(cliSoak, NumberStyles.Float, CultureInfo.InvariantCulture, out float sv) && sv > 0f)
                soakDurationS = sv;
            string cliDir = GetCliArg("-skiviewPerfDir");
            if (!string.IsNullOrEmpty(cliDir)) outDir = cliDir;
            string cliPrefix = GetCliArg("-skiviewPerfPrefix");
            if (!string.IsNullOrEmpty(cliPrefix)) prefix = cliPrefix;

#if UNITY_EDITOR
            if (!captureFramerate60 && Environment.GetEnvironmentVariable("SKIVIEW_BENCH_CAPTURE60") == "1")
                captureFramerate60 = true;
            if (float.TryParse(Environment.GetEnvironmentVariable("SKIVIEW_BENCH_SOAK_S"), NumberStyles.Float, CultureInfo.InvariantCulture, out float ov) && ov > 0f)
                soakDurationS = ov;
            if (string.IsNullOrEmpty(outDir))
            {
                string envDir = Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_DIR");
                if (!string.IsNullOrEmpty(envDir)) outDir = envDir;
            }
            if (string.IsNullOrEmpty(prefix))
            {
                string envPrefix = Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_PREFIX");
                if (!string.IsNullOrEmpty(envPrefix)) prefix = envPrefix;
            }
#endif
            if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Application.persistentDataPath, "SkiViewPerf");
            Directory.CreateDirectory(outDir);
            if (string.IsNullOrEmpty(prefix)) prefix = "skiview";

            sessionId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            startTime = Time.realtimeSinceStartupAsDouble;
            frameIndex = 0;

            recTris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            recVerts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            recBatches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            recSetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            recGc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");

            framesW = new StreamWriter(Path.Combine(outDir, $"{prefix}_{sessionId}_frames.csv"), false, Encoding.UTF8);
            framesW.WriteLine("frame,t_s,dt_ms,cpu_main_ms,cpu_render_ms,gpu_ms,tris,verts,batches,setpass,tex_mb,unity_mb,gc_b,lake,mode,phase");

            eventsW = new StreamWriter(Path.Combine(outDir, $"{prefix}_{sessionId}_events.csv"), false, Encoding.UTF8);
            eventsW.WriteLine("frame,t_s,event,detail");

            InitJointWriter(game);
            LogEvent("session_start", $"seed={BENCH_SEED};capture60={(captureFramerate60 ? 1 : 0)};scene={SceneManager.GetActiveScene().name}");

            bool autoBench = benchArmed || HasCliFlag("-skiviewBench");
#if UNITY_EDITOR
            if (Environment.GetEnvironmentVariable("SKIVIEW_BENCH") == "1") autoBench = true;
#endif
            if (autoBench)
                StartBench(game, captureFramerate60);

            Application.quitting += FlushAndClose;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            sceneLoading = false;
            mixamoBones = null;
            LogEvent("scene_loaded", scene.name);
        }

        static void InitJointWriter(SkiViewGame game)
        {
            var list = new List<Transform>();
            if (game != null && game.rig != null)
            {
                foreach (var t in game.rig.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name.IndexOf("mixamorig", StringComparison.OrdinalIgnoreCase) >= 0)
                        list.Add(t);
                }
            }
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            mixamoBones = list.ToArray();

            if (jointsW == null)
            {
                jointsW = new StreamWriter(Path.Combine(outDir, $"{prefix}_{sessionId}_joint_world.csv"), false, Encoding.UTF8);
                sb.Clear();
                sb.Append("frame,t_s,waterline_z");
                for (int i = 0; i < mixamoBones.Length; i++)
                {
                    string bn = mixamoBones[i].name.Replace(",", "_");
                    sb.Append(',').Append(bn).Append("_x,")
                      .Append(bn).Append("_y,")
                      .Append(bn).Append("_z");
                }
                jointsW.WriteLine(sb.ToString());
            }
        }

        public static void StartBench(SkiViewGame game, bool fixed60 = false)
        {
            EnsureInit(game);
            benchActive = true;
            benchCompleted = false;
            benchPhase = 0;
            benchLakeIdx = 0;
            benchStageT = 0f;
            sceneLoading = false;
            captureFramerate60 = fixed60;
            UnityEngine.Random.InitState(BENCH_SEED);
            if (captureFramerate60) Time.captureFramerate = 60;
            if (game != null) game.autopilot = true;
            LogEvent("bench_start", $"seed={BENCH_SEED};capture60={(captureFramerate60 ? 1 : 0)};soak_s={soakDurationS:F0};lakes={All13LakeScenes.Length}");
        }

        public static void StopBench()
        {
            if (!benchActive) return;
            benchActive = false;
            benchCompleted = true;
            if (captureFramerate60) Time.captureFramerate = 0;
            LogEvent("bench_stop", $"frames={frameIndex}");
            FlushAndClose();
        }

        public static void LogEvent(string evt, string detail = "")
        {
            if (eventsW == null) return;
            double t = Time.realtimeSinceStartupAsDouble - startTime;
            eventsW.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:F4},{2},{3}", frameIndex, t, evt, detail.Replace(",", ";")));
            eventsW.Flush();
        }

        public static void Tick(SkiViewGame game)
        {
            if (game == null || !IsRuntimeEnabled()) return;
            EnsureInit(game);
            if (!initialized) return;

            if (mixamoBones == null || mixamoBones.Length == 0)
            {
                if (game.rig != null) InitJointWriter(game);
            }

            if (benchActive && !sceneLoading) TickBench(game);
            if (!initialized) return; // StopBench -> FlushAndClose may have finished the run

            FrameTimingManager.CaptureFrameTimings();
            uint n = FrameTimingManager.GetLatestTimings(1, timings);
            double cpuMain = n > 0 ? timings[0].cpuMainThreadFrameTime : Time.unscaledDeltaTime * 1000.0;
            double cpuRender = n > 0 ? timings[0].cpuRenderThreadFrameTime : 0.0;
            double gpuMs = n > 0 ? timings[0].gpuFrameTime : 0.0;
            double dtMs = Time.unscaledDeltaTime * 1000.0;
            double tS = captureFramerate60 ? (frameIndex / 60.0) : (Time.realtimeSinceStartupAsDouble - startTime);

            long tris = recTris.Valid ? recTris.LastValue : 0;
            long verts = recVerts.Valid ? recVerts.LastValue : 0;
            long batches = recBatches.Valid ? recBatches.LastValue : 0;
            long setPass = recSetPass.Valid ? recSetPass.LastValue : 0;
            long gcB = recGc.Valid ? recGc.LastValue : 0;
            double texMb = Texture.currentTextureMemory / (1024.0 * 1024.0);
            double unityMb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024.0 * 1024.0);

            if (tris > maxTris) maxTris = tris;
            if (verts > maxVerts) maxVerts = verts;
            if (batches > maxBatches) maxBatches = batches;
            if (setPass > maxSetPass) maxSetPass = setPass;
            if (gcB > maxGcB) maxGcB = gcB;
            if (texMb > maxTexMb) maxTexMb = texMb;
            if (unityMb > maxUnityMb) maxUnityMb = unityMb;

            cpuMsSamples.Add((float)cpuMain);
            gpuMsSamples.Add((float)gpuMs);
            dtMsSamples.Add((float)dtMs);

            string lake = SceneManager.GetActiveScene().name;
            string modeStr = game.mode.ToString();

            if (framesW != null)
            {
                framesW.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0},{1:F4},{2:F3},{3:F3},{4:F3},{5:F3},{6},{7},{8},{9},{10:F2},{11:F2},{12},{13},{14},{15}",
                    frameIndex, tS, dtMs, cpuMain, cpuRender, gpuMs, tris, verts, batches, setPass, texMb, unityMb, gcB, lake, modeStr, benchPhase));
            }

            if (jointsW != null && mixamoBones != null && mixamoBones.Length > 0)
            {
                float waterlineZ = 0f;
                sb.Clear();
                sb.Append(frameIndex).Append(',')
                  .Append(tS.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                  .Append(waterlineZ.ToString("F4", CultureInfo.InvariantCulture));
                for (int i = 0; i < mixamoBones.Length; i++)
                {
                    var b = mixamoBones[i];
                    Vector3 p = b != null ? b.position : Vector3.zero;
                    sb.Append(',').Append(p.x.ToString("F4", CultureInfo.InvariantCulture))
                      .Append(',').Append(p.y.ToString("F4", CultureInfo.InvariantCulture))
                      .Append(',').Append(p.z.ToString("F4", CultureInfo.InvariantCulture));
                }
                jointsW.WriteLine(sb.ToString());
            }

            frameIndex++;
            if ((frameIndex & 255) == 0)
            {
                framesW?.Flush();
                jointsW?.Flush();
            }
        }

        static void LoadBenchScene(string scenePath)
        {
            sceneLoading = true;
            string sceneName = Path.GetFileNameWithoutExtension(scenePath);
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            if (SkiViewBoot.Active) SkiViewBoot.Load(sceneName);
            else SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
#endif
        }

        static void TickBench(SkiViewGame game)
        {
            float dt = captureFramerate60 ? (1f / 60f) : Time.unscaledDeltaTime;
            benchStageT += dt;
            game.autopilot = true;

            if (benchPhase == 0 && benchStageT >= idleDurationS)
            {
                benchPhase = 1;
                benchStageT = 0f;
                LogEvent("bench_phase", "slalom_start;lake=" + SceneManager.GetActiveScene().name);
            }
            else if (benchPhase == 1 && benchStageT >= slalomDurationS)
            {
                benchPhase = 2;
                benchStageT = 0f;
                LogEvent("bench_phase", "trick_start;lake=" + SceneManager.GetActiveScene().name);
                game.BeginTrickRound();
            }
            else if (benchPhase == 2 && benchStageT >= trickDurationS)
            {
                benchPhase = 3;
                benchStageT = 0f;
                LogEvent("bench_phase", "jump_start;lake=" + SceneManager.GetActiveScene().name);
                game.BeginJumpRound();
            }
            else if (benchPhase == 3 && benchStageT >= jumpDurationS)
            {
                benchLakeIdx++;
                if (benchLakeIdx < All13LakeScenes.Length)
                {
                    benchPhase = 1;
                    benchStageT = 0f;
                    string nextPath = All13LakeScenes[benchLakeIdx];
                    LogEvent("bench_next_lake", $"idx={benchLakeIdx};scene={Path.GetFileNameWithoutExtension(nextPath)}");
                    LoadBenchScene(nextPath);
                }
                else
                {
                    benchPhase = 4;
                    benchStageT = 0f;
                    LogEvent("bench_soak_start", $"target=SkiViewLake_cedarbend;duration_s={soakDurationS:F0}");
                    LoadBenchScene("Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity");
                }
            }
            else if (benchPhase == 4 && benchStageT >= soakDurationS)
            {
                LogEvent("bench_complete", "frames=" + frameIndex);
                StopBench();
#if !UNITY_EDITOR
                Application.Quit(0);
#endif
            }
        }

        static float Percentile(List<float> vals, float p)
        {
            if (vals == null || vals.Count == 0) return 0f;
            var copy = new List<float>(vals);
            copy.Sort();
            int idx = Mathf.Clamp((int)Mathf.Floor((copy.Count - 1) * p), 0, copy.Count - 1);
            return copy[idx];
        }

        static void WriteSummary()
        {
            if (string.IsNullOrEmpty(outDir)) return;
            var ci = CultureInfo.InvariantCulture;
            string json = string.Format(ci,
                "{{\n" +
                "  \"session\": \"{0}\",\n" +
                "  \"seed\": {1},\n" +
                "  \"captureFramerate60\": {2},\n" +
                "  \"frames\": {3},\n" +
                "  \"cpu_main_ms_p50\": {4:F3},\n" +
                "  \"cpu_main_ms_p95\": {5:F3},\n" +
                "  \"gpu_ms_p50\": {6:F3},\n" +
                "  \"gpu_ms_p95\": {7:F3},\n" +
                "  \"dt_ms_p95\": {8:F3},\n" +
                "  \"max_tris\": {9},\n" +
                "  \"max_verts\": {10},\n" +
                "  \"max_batches\": {11},\n" +
                "  \"max_setpass\": {12},\n" +
                "  \"max_gc_b\": {13},\n" +
                "  \"max_tex_mb\": {14:F2},\n" +
                "  \"max_unity_mb\": {15:F2}\n" +
                "}}\n",
                sessionId, BENCH_SEED, captureFramerate60 ? "true" : "false", frameIndex,
                Percentile(cpuMsSamples, 0.50f), Percentile(cpuMsSamples, 0.95f),
                Percentile(gpuMsSamples, 0.50f), Percentile(gpuMsSamples, 0.95f),
                Percentile(dtMsSamples, 0.95f),
                maxTris, maxVerts, maxBatches, maxSetPass, maxGcB, maxTexMb, maxUnityMb);
            File.WriteAllText(Path.Combine(outDir, $"{prefix}_{sessionId}_summary.json"), json, Encoding.UTF8);
        }

        public static void FlushAndClose()
        {
            if (!initialized) return;
            WriteSummary();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Application.quitting -= FlushAndClose;
            framesW?.Flush(); framesW?.Dispose(); framesW = null;
            eventsW?.Flush(); eventsW?.Dispose(); eventsW = null;
            jointsW?.Flush(); jointsW?.Dispose(); jointsW = null;
            if (recTris.Valid) recTris.Dispose();
            if (recVerts.Valid) recVerts.Dispose();
            if (recBatches.Valid) recBatches.Dispose();
            if (recSetPass.Valid) recSetPass.Dispose();
            if (recGc.Valid) recGc.Dispose();
            initialized = false;
        }
#else
        public static bool BenchActive => false;
        public static bool BenchCompleted => false;
        public static void Tick(SkiViewGame game) { }
        public static void StartBench(SkiViewGame game, bool fixed60 = false) { }
        public static void StopBench() { }
        public static void FlushAndClose() { }
#endif
    }
}
