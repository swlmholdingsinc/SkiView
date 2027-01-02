using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// 2.0.8 Perf Logger + per-frame mixamorig joint_world.csv + Deterministic Bench Autopilot.
    /// Compiled only when SKIVIEW_PERFLOG is defined (Release + SKIVIEW_PERFLOG, never Development Build).
    /// </summary>
    public static class SkiViewPerfLog
    {
#if SKIVIEW_PERFLOG
        public const int BENCH_SEED = 208217;

        static bool initialized;
        static bool benchActive;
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
        static int benchPhase; // 0=menu idle 10s, 1=slalom 60s, 2=trick 30s, 3=jump, 4=cedarbend soak
        static float soakDurationS = 1200f; // 20-min default soak (override via SKIVIEW_BENCH_SOAK_S)
        static readonly StringBuilder sb = new StringBuilder(2048);

        public static bool BenchActive => benchActive;

        public static void EnsureInit(SkiViewGame game)
        {
            if (initialized) return;
            initialized = true;

            Application.targetFrameRate = 60;
            captureFramerate60 = Environment.GetEnvironmentVariable("SKIVIEW_BENCH_CAPTURE60") == "1";
            if (float.TryParse(Environment.GetEnvironmentVariable("SKIVIEW_BENCH_SOAK_S"), NumberStyles.Float, CultureInfo.InvariantCulture, out float ov) && ov > 0f)
                soakDurationS = ov;

            string envDir = Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_DIR");
            outDir = !string.IsNullOrEmpty(envDir) ? envDir : Path.Combine(Application.persistentDataPath, "SkiViewPerf");
            Directory.CreateDirectory(outDir);

            prefix = Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_PREFIX");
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

            if (Environment.GetEnvironmentVariable("SKIVIEW_BENCH") == "1")
                StartBench(game, captureFramerate60);

            Application.quitting += FlushAndClose;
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

        public static void StartBench(SkiViewGame game, bool fixed60 = true)
        {
            EnsureInit(game);
            benchActive = true;
            benchPhase = 0;
            benchLakeIdx = 0;
            benchStageT = 0f;
            captureFramerate60 = fixed60;
            UnityEngine.Random.InitState(BENCH_SEED);
            if (captureFramerate60) Time.captureFramerate = 60;
            if (game != null) game.autopilot = true;
            LogEvent("bench_start", $"seed={BENCH_SEED};capture60={(captureFramerate60 ? 1 : 0)};soak_s={soakDurationS:F0}");
        }

        public static void StopBench()
        {
            if (!benchActive) return;
            benchActive = false;
            if (captureFramerate60) Time.captureFramerate = 0;
            LogEvent("bench_stop", $"frames={frameIndex}");
            WriteSummary();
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
            if (game == null) return;
            EnsureInit(game);

            if (mixamoBones == null || mixamoBones.Length == 0)
            {
                if (game.rig != null) InitJointWriter(game);
            }

            if (benchActive) TickBench(game);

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
                // Waterline z (height in Z-up overlay convention; Unity waterline Y = 0)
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

        static void TickBench(SkiViewGame game)
        {
            float dt = captureFramerate60 ? (1f / 60f) : Time.unscaledDeltaTime;
            benchStageT += dt;
            game.autopilot = true;

            if (benchPhase == 0 && benchStageT >= 10f)
            {
                benchPhase = 1;
                benchStageT = 0f;
                LogEvent("bench_phase", "slalom_start;lake=" + SceneManager.GetActiveScene().name);
            }
            else if (benchPhase == 1 && benchStageT >= 60f)
            {
                benchPhase = 2;
                benchStageT = 0f;
                LogEvent("bench_phase", "trick_start;lake=" + SceneManager.GetActiveScene().name);
            }
            else if (benchPhase == 2 && benchStageT >= 30f)
            {
                benchPhase = 3;
                benchStageT = 0f;
                LogEvent("bench_phase", "jump_start;lake=" + SceneManager.GetActiveScene().name);
            }
            else if (benchPhase == 3 && benchStageT >= 20f)
            {
                benchLakeIdx++;
                if (game.lakeScenes != null && benchLakeIdx < game.lakeScenes.Length)
                {
                    benchPhase = 1;
                    benchStageT = 0f;
                    LogEvent("bench_next_lake", "idx=" + benchLakeIdx);
                    game.NextLake();
                }
                else
                {
                    benchPhase = 4;
                    benchStageT = 0f;
                    LogEvent("bench_soak_start", "target=cedarbend;duration_s=" + soakDurationS.ToString("F0", CultureInfo.InvariantCulture));
                }
            }
            else if (benchPhase == 4 && benchStageT >= soakDurationS)
            {
                LogEvent("bench_complete", "frames=" + frameIndex);
                StopBench();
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
        public static void Tick(SkiViewGame game) { }
        public static void StartBench(SkiViewGame game, bool fixed60 = true) { }
        public static void StopBench() { }
#endif
    }
}
