using System.Text;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
using UnityEngine.Profiling;
#endif

namespace SkiView
{
    /// <summary>Opt-in per-frame GC attribution for editor and development players.
    /// Enable with -gctrace 1 or SKIVIEW_GCTRACE=1. Release players compile the calls out.
    /// Logs "[SkiView] gctrace" lines naming the marked systems whose managed heap grew.</summary>
    public static class SkiViewGcTrace
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const int MaxSys = 48;
        static bool resolved, on, frameOpen, completed;
        static ProfilerRecorder gcAlloc, gcBytes;
        static readonly string[] names = new string[MaxSys];
        static readonly long[] deltas = new long[MaxSys];
        static readonly long[] starts = new long[MaxSys];
        static readonly string[] stack = new string[MaxSys];
        static int depth, sysN;
        static readonly StringBuilder sb = new StringBuilder(640);

        public static bool On
        {
            get
            {
                if (resolved) return on;
                resolved = true;
                on = SkiViewArgs.On("gctrace") || System.Environment.GetEnvironmentVariable("SKIVIEW_GCTRACE") == "1";
                if (!on) return false;
                gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc");
                gcBytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                EnsureDriver();
                Debug.Log("[SkiView] gctrace ON (-gctrace 1 / SKIVIEW_GCTRACE=1): ProfilerRecorder GC.Alloc plus BeginSample markers");
                return true;
            }
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Begin(string marker)
        {
            if (!On) return;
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
            if (!on) return;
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
            if (completed) Flush();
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

        static void Flush()
        {
            long count = gcAlloc.Valid ? gcAlloc.LastValue : -1;
            long bytes = gcBytes.Valid ? gcBytes.LastValue : -1;
            if (count <= 0 && bytes <= 0) { completed = false; return; }
            sb.Length = 0;
            sb.Append("[SkiView] gctrace f=").Append(Time.frameCount - 1);
            sb.Append(" gcAlloc=").Append(count);
            sb.Append(" bytes=").Append(bytes);
            sb.Append(" systems=");
            bool any = false;
            for (int i = 0; i < sysN; i++)
            {
                if (deltas[i] <= 0) continue;
                if (any) sb.Append(',');
                sb.Append(names[i]).Append(':').Append(deltas[i]);
                any = true;
            }
            if (!any) sb.Append("unmarked");
            Debug.Log(sb.ToString());
            completed = false;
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
