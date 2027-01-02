using System.Text;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
using UnityEngine.Profiling;
#endif

namespace SkiView
{
    /// <summary>Opt-in steady-state GC attribution for editor and development players.
    /// Enable with -gctrace 1 or SKIVIEW_GCTRACE=1. -gctraceFrom N (default 300) skips startup.
    /// -gctraceFrames M (default 120) is the capture window. One summary is logged after the window.
    /// Release players compile the calls out.</summary>
    public static class SkiViewGcTrace
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const int MaxSys = 160;
        const int MaxFrames = 600;
        static bool resolved, on, frameOpen, completed, summaryDone;
        static int fromFrame = 300, windowFrames = 120, seenFrames, captured;
        static ProfilerRecorder gcAlloc, gcBytes;
        static readonly string[] names = new string[MaxSys];
        static readonly long[] deltas = new long[MaxSys];
        static readonly long[] starts = new long[MaxSys];
        static readonly string[] stack = new string[MaxSys];
        static readonly string[] aggName = new string[MaxSys];
        static readonly long[] aggSum = new long[MaxSys];
        static readonly long[] aggMax = new long[MaxSys];
        static readonly int[] aggFrames = new int[MaxSys];
        static int depth, sysN, aggN;
        static readonly long[] frameBytes = new long[MaxFrames];
        static long sumBytes, maxBytes;
        static int zeroFrames;
        static readonly StringBuilder sb = new StringBuilder(2048);

        public static bool On
        {
            get
            {
                if (resolved) return on;
                resolved = true;
                on = SkiViewArgs.On("gctrace") || System.Environment.GetEnvironmentVariable("SKIVIEW_GCTRACE") == "1";
                if (!on) return false;
                fromFrame = Mathf.Max(0, SkiViewArgs.I("gctracefrom", 300));
                windowFrames = Mathf.Clamp(SkiViewArgs.I("gctraceframes", 120), 1, MaxFrames);
                gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc");
                gcBytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                EnsureDriver();
                Debug.Log("[SkiView] gctrace ON from=" + fromFrame + " frames=" + windowFrames + " (-gctrace 1 / -gctraceFrom / -gctraceFrames). Summary prints after the window.");
                return true;
            }
        }

        static bool Capturing { get { return on && !summaryDone && seenFrames >= fromFrame && captured < windowFrames; } }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Begin(string marker)
        {
            if (!On || !Capturing) return;
            Profiler.BeginSample(marker);
            if (depth < MaxSys)
            {
                stack[depth] = marker;
                starts[depth] = Profiler.GetMonoUsedSizeLong();
            }
            depth++;
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void End(string marker)
        {
            if (!on || !Capturing) return;
            Profiler.EndSample();
            if (depth > 0) depth--;
            if (depth >= MaxSys) return;
            long after = Profiler.GetMonoUsedSizeLong();
            long d = after - starts[depth];
            if (d < 0) d = 0;
            if (sysN < MaxSys)
            {
                names[sysN] = stack[depth] ?? marker;
                deltas[sysN] = d;
                sysN++;
            }
        }

        internal static void FrameBegin()
        {
            if (!On) return;
            if (completed) CloseFrame();
            sysN = 0;
            depth = 0;
            completed = false;
            frameOpen = true;
        }

        internal static void FrameEnd()
        {
            if (!on || !frameOpen) return;
            completed = true;
            frameOpen = false;
        }

        static void CloseFrame()
        {
            seenFrames++;
            if (summaryDone) { completed = false; return; }
            if (seenFrames <= fromFrame) { completed = false; return; }
            if (captured >= windowFrames) { PrintSummary(); completed = false; return; }
            long bytes = gcBytes.Valid ? gcBytes.LastValue : 0;
            if (bytes < 0) bytes = 0;
            if (captured < MaxFrames) frameBytes[captured] = bytes;
            sumBytes += bytes;
            if (bytes > maxBytes) maxBytes = bytes;
            if (bytes == 0) zeroFrames++;
            for (int i = 0; i < sysN; i++)
            {
                if (deltas[i] <= 0) continue;
                int slot = FindAgg(names[i]);
                aggSum[slot] += deltas[i];
                if (deltas[i] > aggMax[slot]) aggMax[slot] = deltas[i];
                aggFrames[slot]++;
            }
            captured++;
            completed = false;
            if (captured >= windowFrames) PrintSummary();
        }

        static int FindAgg(string name)
        {
            for (int i = 0; i < aggN; i++) if (aggName[i] == name) return i;
            if (aggN >= MaxSys) return 0;
            aggName[aggN] = name;
            aggSum[aggN] = 0;
            aggMax[aggN] = 0;
            aggFrames[aggN] = 0;
            return aggN++;
        }

        static void PrintSummary()
        {
            if (summaryDone) return;
            summaryDone = true;
            long p50 = Percentile(frameBytes, captured, 0.50f);
            long p95 = Percentile(frameBytes, captured, 0.95f);
            sb.Length = 0;
            sb.Append("[SkiView] gctrace summary from=").Append(fromFrame);
            sb.Append(" frames=").Append(captured);
            sb.Append(" zeroFrames=").Append(zeroFrames);
            sb.Append(" gcBytes p50=").Append(p50);
            sb.Append(" p95=").Append(p95);
            sb.Append(" max=").Append(maxBytes);
            sb.Append(" mean=").Append(captured > 0 ? sumBytes / captured : 0);
            sb.Append(" markers=");
            bool any = false;
            for (int i = 0; i < aggN; i++)
            {
                if (aggSum[i] <= 0) continue;
                if (any) sb.Append(',');
                sb.Append(aggName[i]).Append(":sum=").Append(aggSum[i]).Append("/max=").Append(aggMax[i]).Append("/n=").Append(aggFrames[i]);
                any = true;
            }
            if (!any) sb.Append("none");
            Debug.Log(sb.ToString());
        }

        static long Percentile(long[] v, int n, float p)
        {
            if (n <= 0) return 0;
            var tmp = new long[n];
            for (int i = 0; i < n; i++) tmp[i] = v[i];
            System.Array.Sort(tmp);
            int idx = Mathf.Clamp(Mathf.RoundToInt((n - 1) * p), 0, n - 1);
            return tmp[idx];
        }

        static void EnsureDriver()
        {
            if (Object.FindFirstObjectByType<SkiViewGcTraceBegin>() != null) return;
            var go = new GameObject("SkiViewGcTrace") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<SkiViewGcTraceBegin>();
            go.AddComponent<SkiViewGcTraceEnd>();
        }
#else
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Begin(string marker) { }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void End(string marker) { }
#endif
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [DefaultExecutionOrder(-32000)]
    sealed class SkiViewGcTraceBegin : MonoBehaviour
    {
        void Update() { SkiViewGcTrace.FrameBegin(); }
    }

    [DefaultExecutionOrder(32000)]
    sealed class SkiViewGcTraceEnd : MonoBehaviour
    {
        void LateUpdate() { SkiViewGcTrace.FrameEnd(); }
    }
#endif
}
