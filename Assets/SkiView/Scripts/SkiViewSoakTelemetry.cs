// Staged drop-in: lightweight 10-minute real-device soak telemetry.
// Destination (proposed): Assets/SkiView/Scripts/SkiViewSoakTelemetry.cs
// Offline staging only; not compiled or applied here. Does not replace
// P1aFrameStats (that script is not in box /workspace/SkiView; Nora's TOC
// lists historical copies under diego trees). This hook writes its own
// bounded JSONL (and a sidecar CSV) for analyze_soak_log.py.
//
// Enable with ?soak=1 / -soak 1 (SkiViewArgs), optional -soaklog PATH.
// Also records lake_ready when a "[SkiView] LAKE READY" path completes
// if hooked from SkiViewBoot, or when the first lake scene is loaded.
//
// GPU ms requires Player Frame Timing Stats. On this box,
// ProjectSettings/ProjectSettings.asset:160 has enableFrameTimingStats: 0
// (cited). Development builds still expose some timings; release soaks
// need this flag turned on or gpu_ms will be omitted (the analyzer
// treats missing GPU as n/a, not a crash).
//
// Owner-set gates are enforced by analyze_soak_log.py, not by this
// recorder. This script only captures: frame p-series inputs, GPU ms,
// managed (GC.GetTotalMemory), native (Profiler.GetTotalAllocatedMemoryLong),
// GC count, cold-start and lake-load timestamps.
//
// Spray is not sampled here and must not be disabled for a soak.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace SkiView
{
    public class SkiViewSoakTelemetry : MonoBehaviour
    {
        public const int ProposedMaxFrames = 72000;          // 20 min at 60 fps, proposed cap
        public const int ProposedMaxFileBytes = 8 * 1048576; // 8 MiB, proposed
        public const float ProposedMetaEveryS = 5.0f;        // memory / GC row cadence is every frame; this is unused except as a comment

        static SkiViewSoakTelemetry inst;
        StreamWriter jsonl;
        string jsonlPath;
        string csvPath;
        readonly FrameTiming[] timings = new FrameTiming[1];
        readonly StringBuilder sb = new StringBuilder(384);
        int framesWritten;
        long fileBytes;
        float t0;
        bool lakeReadyWritten;
        string tier;
        string platform;
        bool emulator;
        bool stopped;
        string lake = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            bool on = SkiViewArgs.Get("soak") == "1" || SkiFoldInSwitches.W1Soak;   // fold-in: SKIVIEW_W1SOAK=1
#if UNITY_EDITOR
            // Editor soaks are never a device PASS; still allow recording for hook tests.
#endif
            if (!on) return;
            if (inst != null) return;
            var go = new GameObject("SV_SoakTelemetry");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiViewSoakTelemetry>();
        }

        void Awake()
        {
            t0 = Time.realtimeSinceStartup;
            tier = SkiViewQuality.Current.ToString().ToLowerInvariant();
            platform = Application.platform == RuntimePlatform.WebGLPlayer ? "webgl"
                : Application.platform == RuntimePlatform.IPhonePlayer ? "ios"
                : Application.platform == RuntimePlatform.Android ? "android"
                : "pc";
            emulator = IsEmulator();
            lake = SkiViewArgs.Get("lake") ?? "";

            string overridePath = SkiViewArgs.Get("soaklog");
            string dir = string.IsNullOrEmpty(overridePath)
                ? Application.persistentDataPath
                : Path.GetDirectoryName(overridePath);
            if (string.IsNullOrEmpty(dir)) dir = Application.persistentDataPath;
            try { Directory.CreateDirectory(dir); } catch { /* persistentDataPath should exist */ }
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            jsonlPath = string.IsNullOrEmpty(overridePath)
                ? Path.Combine(dir, "skiview-soak-" + stamp + ".jsonl")
                : overridePath;
            csvPath = Path.ChangeExtension(jsonlPath, ".csv");

            FrameTimingManager.CaptureFrameTimings();
            jsonl = new StreamWriter(jsonlPath, false, new UTF8Encoding(false));
            WriteCsvHeader();
            WriteRecord("cold_start", 0f, null, null, null, null, null, extra: MetaObject(true));
            SceneManager.sceneLoaded += OnSceneLoaded;
            Debug.Log("[SkiView] soak telemetry on → " + jsonlPath + " (real_device=" + (!emulator) + ", emulator=" + emulator + ")");
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Close();
        }

        void OnApplicationQuit() { Close(); }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (lakeReadyWritten) return;
            if (scene.name == null) return;
            if (scene.name.StartsWith("SkiViewLake") || scene.name == "SkiViewLake")
            {
                float t = Time.realtimeSinceStartup - t0;
                WriteRecord("lake_ready", t, null, null, null, null, null,
                    extra: "\"lake\":" + Js(scene.name) + ",\"lake_load_ms\":" + (t * 1000.0).ToString("0.###"));
                lakeReadyWritten = true;
            }
        }

        void LateUpdate()
        {
            if (stopped || jsonl == null) return;
            if (framesWritten >= ProposedMaxFrames || fileBytes >= ProposedMaxFileBytes)
            {
                WriteRecord("session_end", Time.realtimeSinceStartup - t0, null, null, null, null, null,
                    extra: "\"reason\":\"cap\"");
                Close();
                return;
            }

            float frameMs = Time.unscaledDeltaTime * 1000f;
            double? gpu = null, cpu = null;
            FrameTimingManager.CaptureFrameTimings();
            uint n = FrameTimingManager.GetLatestTimings(1, timings);
            if (n > 0)
            {
                if (!double.IsNaN(timings[0].gpuFrameTime) && timings[0].gpuFrameTime > 0)
                    gpu = timings[0].gpuFrameTime;
                if (!double.IsNaN(timings[0].cpuMainThreadFrameTime) && timings[0].cpuMainThreadFrameTime > 0)
                    cpu = timings[0].cpuMainThreadFrameTime;
            }

            long managed = GC.GetTotalMemory(false);
            long native = Profiler.GetTotalAllocatedMemoryLong();
            int gcCount = GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2);
            float t = Time.realtimeSinceStartup - t0;
            WriteRecord("frame", t, frameMs, gpu, cpu, managed, native, gcCount, extra: null);
        }

        void WriteCsvHeader()
        {
            try
            {
                if (!File.Exists(csvPath))
                    File.WriteAllText(csvPath, "event,t_s,frame_ms,gpu_ms,cpu_main_ms,managed_bytes,native_bytes,gc_count,tier,platform,emulator,real_device,lod2_shadows_off,lake\n", new UTF8Encoding(false));
            }
            catch (Exception ex) { Debug.LogWarning("[SkiView] soak csv header: " + ex.Message); }
        }

        void WriteRecord(string ev, float t, float? frameMs, double? gpu, double? cpu, long? managed, long? native, int? gcCount = null, string extra = null)
        {
            if (jsonl == null) return;
            bool lod2Off = Lod2ShadowsOffSafe();

            sb.Length = 0;
            sb.Append('{');
            sb.Append("\"event\":").Append(Js(ev));
            sb.Append(",\"t_s\":").Append(t.ToString("0.###"));
            if (frameMs.HasValue) sb.Append(",\"frame_ms\":").Append(frameMs.Value.ToString("0.###"));
            if (gpu.HasValue) sb.Append(",\"gpu_ms\":").Append(gpu.Value.ToString("0.###"));
            if (cpu.HasValue) sb.Append(",\"cpu_main_ms\":").Append(cpu.Value.ToString("0.###"));
            if (managed.HasValue) sb.Append(",\"managed_bytes\":").Append(managed.Value);
            if (native.HasValue) sb.Append(",\"native_bytes\":").Append(native.Value);
            if (gcCount.HasValue) sb.Append(",\"gc_count\":").Append(gcCount.Value);
            sb.Append(",").Append(MetaObject(false, lod2Off));
            if (!string.IsNullOrEmpty(extra)) sb.Append(",").Append(extra);
            sb.Append("}\n");
            string line = sb.ToString();
            jsonl.Write(line);
            fileBytes += Encoding.UTF8.GetByteCount(line);
            framesWritten += ev == "frame" ? 1 : 0;
            if (framesWritten % 120 == 0) jsonl.Flush();

            try
            {
                File.AppendAllText(csvPath,
                    ev + "," + t.ToString("0.###") + "," +
                    F(frameMs) + "," + F(gpu) + "," + F(cpu) + "," +
                    (managed.HasValue ? managed.Value.ToString() : "") + "," +
                    (native.HasValue ? native.Value.ToString() : "") + "," +
                    (gcCount.HasValue ? gcCount.Value.ToString() : "") + "," +
                    tier + "," + platform + "," +
                    (emulator ? "true" : "false") + "," +
                    (emulator ? "false" : "true") + "," +
                    (lod2Off ? "true" : "false") + "," +
                    lake + "\n",
                    new UTF8Encoding(false));
            }
            catch { /* CSV is best-effort; JSONL is the source of truth */ }
        }

        string MetaObject(bool opening, bool? lod2Off = null)
        {
            bool off = lod2Off ?? false;
            return "\"tier\":" + Js(tier) +
                   ",\"platform\":" + Js(platform) +
                   ",\"device\":" + Js(SystemInfo.deviceModel) +
                   ",\"emulator\":" + (emulator ? "true" : "false") +
                   ",\"real_device\":" + (emulator ? "false" : "true") +
                   ",\"lod2_shadows_off\":" + (off ? "true" : "false") +
                   ",\"screen\":" + Js(Screen.width + "x" + Screen.height) +
                   ",\"lake\":" + Js(lake);
        }

        static string F(float? v) => v.HasValue ? v.Value.ToString("0.###") : "";
        static string F(double? v) => v.HasValue ? v.Value.ToString("0.###") : "";

        static string Js(string s)
        {
            if (s == null) return "\"\"";
            return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        static bool IsEmulator()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            string m = (SystemInfo.deviceModel + " " + SystemInfo.graphicsDeviceName).ToLowerInvariant();
            if (m.Contains("sdk") || m.Contains("emulator") || m.Contains("generic") || m.Contains("goldfish") || m.Contains("ranchu") || m.Contains("vbox"))
                return true;
#endif
#if UNITY_EDITOR
            return true; // editor is never a real-device PASS
#endif
            return false;
        }


        static bool Lod2ShadowsOffSafe()
        {
            // Reflection so this script compiles without the applier present.
            var typ = Type.GetType("SkiView.SkiViewQualityTierApplier, Assembly-CSharp")
                      ?? Type.GetType("SkiView.SkiViewQualityTierApplier");
            if (typ == null) return false;
            var mi = typ.GetMethod("Lod2ShadowsOffVerified");
            if (mi == null) return false;
            try { return (bool)mi.Invoke(null, null); }
            catch { return false; }
        }

        void Close()
        {
            if (stopped) return;
            stopped = true;
            try { jsonl?.Flush(); jsonl?.Close(); } catch { }
            jsonl = null;
            Debug.Log("[SkiView] soak telemetry closed " + jsonlPath + " frames=" + framesWritten);
        }
    }
}
