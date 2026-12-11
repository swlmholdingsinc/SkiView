using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SkiView
{
    /// <summary>P0/P1a profiling (Justin's redesign plan). Off unless the player gets "-ftlog &lt;file&gt;".
    /// Waits until the slalom pass is running, skips -ftwarm s (default 3), then records -ftsec s (default 20) of
    /// render frames: unscaled dt, CPU main / GPU frame time (FrameTimingManager), sim steps per frame, and how the
    /// skier root moves on screen (0-move "hold" frames and the spread of per-frame screen motion = judder).
    /// Writes a text report and quits when "-ftquit 1". Never changes gameplay.</summary>
    public class P1aFrameStats : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (string.IsNullOrEmpty(SkiViewArgs.Get("ftlog"))) return;
            var go = new GameObject("P1aFrameStats"); DontDestroyOnLoad(go); go.AddComponent<P1aFrameStats>();
        }

        string path; float warm, dur; bool quit, started, done; float t0, simT0;
        SkiViewGame g; Transform skierT;
        readonly List<float> dts = new List<float>(), cpu = new List<float>(), gpu = new List<float>(), scr = new List<float>();
        readonly int[] steps = new int[8]; int holds, moved; float lastSim = -1f; Vector3 lastScr; bool haveScr;
        readonly FrameTiming[] ft = new FrameTiming[1];

        void Awake()
        {
            path = SkiViewArgs.Get("ftlog"); warm = SkiViewArgs.F("ftwarm", 3f); dur = SkiViewArgs.F("ftsec", 20f); quit = SkiViewArgs.On("ftquit");
        }

        void LateUpdate()
        {
            if (done) return;
            FrameTimingManager.CaptureFrameTimings();
            if (g == null) { g = FindFirstObjectByType<SkiViewGame>(); return; }
            if (!started)
            {
                if (g.mode != SkiViewGame.Mode.Pass) { t0 = -1f; return; }
                if (t0 < 0f) t0 = Time.unscaledTime;
                if (Time.unscaledTime - t0 < warm) return;
                started = true; t0 = Time.unscaledTime; simT0 = g.simTime; lastSim = g.simTime;
                skierT = g.rig != null ? g.rig.transform : null;
            }
            float dt = Time.unscaledDeltaTime; dts.Add(dt * 1000f);
            if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { cpu.Add((float)ft[0].cpuMainThreadFrameTime); gpu.Add((float)ft[0].gpuFrameTime); }
            int n = Mathf.Clamp(Mathf.RoundToInt((g.simTime - lastSim) * 60f), 0, 7); steps[n]++; lastSim = g.simTime;
            if (g.cam != null && skierT != null)
            {
                Vector3 s = g.cam.WorldToScreenPoint(skierT.position + Vector3.up * 1.0f);
                if (haveScr)
                {
                    float px = new Vector2(s.x - lastScr.x, s.y - lastScr.y).magnitude;
                    scr.Add(px / Mathf.Max(dt, 1e-4f));
                    Vector3 w = skierT.position; if ((w - lastW).sqrMagnitude < 1e-10f) holds++; else moved++;
                }
                lastScr = s; haveScr = true; lastW = skierT.position;
            }
            if (Time.unscaledTime - t0 >= dur || g.mode != SkiViewGame.Mode.Pass && Time.unscaledTime - t0 > 4f) Write();
        }
        Vector3 lastW;

        static float P(List<float> v, float q) { if (v.Count == 0) return float.NaN; var c = new List<float>(v); c.Sort(); return c[Mathf.Clamp(Mathf.RoundToInt(q * (c.Count - 1)), 0, c.Count - 1)]; }
        static float Mean(List<float> v) { if (v.Count == 0) return float.NaN; double s = 0; foreach (var x in v) s += x; return (float)(s / v.Count); }
        static float Sd(List<float> v) { if (v.Count < 2) return float.NaN; float m = Mean(v); double s = 0; foreach (var x in v) s += (x - m) * (x - m); return Mathf.Sqrt((float)(s / (v.Count - 1))); }

        void Write()
        {
            done = true;
            var ci = CultureInfo.InvariantCulture; var sb = new StringBuilder();
            int hitch25 = 0, hitch33 = 0; foreach (var d in dts) { if (d > 25f) hitch25++; if (d > 33.4f) hitch33++; }
            float secs = Time.unscaledTime - t0;
            sb.AppendLine("P1aFrameStats v1  " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  args: " + SkiViewArgs.Summary());
            sb.AppendLine(string.Format(ci, "frames {0}  seconds {1:0.0}  fps_mean {2:0.0}  sim_seconds {3:0.0}  vsync {4}  targetFrameRate {5}  refresh {6}  screen {7}x{8}",
                dts.Count, secs, dts.Count / Mathf.Max(secs, 1e-3f), g.simTime - simT0, QualitySettings.vSyncCount, Application.targetFrameRate, Screen.currentResolution.refreshRateRatio.value.ToString("0.##", ci), Screen.width, Screen.height));
            sb.AppendLine(string.Format(ci, "frame_ms   mean {0:0.00}  p50 {1:0.00}  p95 {2:0.00}  p99 {3:0.00}  max {4:0.00}  sd {5:0.00}  >25ms {6}  >33ms {7}", Mean(dts), P(dts, .5f), P(dts, .95f), P(dts, .99f), P(dts, 1f), Sd(dts), hitch25, hitch33));
            sb.AppendLine(string.Format(ci, "cpu_main_ms mean {0:0.00}  p50 {1:0.00}  p95 {2:0.00}  p99 {3:0.00}  (n {4})", Mean(cpu), P(cpu, .5f), P(cpu, .95f), P(cpu, .99f), cpu.Count));
            sb.AppendLine(string.Format(ci, "gpu_ms      mean {0:0.00}  p50 {1:0.00}  p95 {2:0.00}  p99 {3:0.00}  (n {4})", Mean(gpu), P(gpu, .5f), P(gpu, .95f), P(gpu, .99f), gpu.Count));
            var st = new StringBuilder(); for (int i = 0; i < steps.Length; i++) if (steps[i] > 0) st.Append(i + ":" + steps[i] + " ");
            sb.AppendLine("sim_steps_per_frame " + st.ToString().Trim());
            float m = Mean(scr), sd = Sd(scr);
            sb.AppendLine(string.Format(ci, "skier_root_hold_frames {0} of {1} ({2:0.0}%)   screen_speed_px_s mean {3:0.0} sd {4:0.0} cv {5:0.000}", holds, holds + moved, 100f * holds / Mathf.Max(1, holds + moved), m, sd, sd / Mathf.Max(1e-3f, m)));
            sb.AppendLine("interp " + (g.GetType().GetProperty("InterpAlpha") != null ? "P1a" : "none(baseline)"));
            try { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, sb.ToString()); } catch (System.Exception e) { Debug.LogError("[P1aFrameStats] " + e.Message); }
            Debug.Log("[P1aFrameStats]\n" + sb);
            if (quit) Application.Quit();
        }
    }
}
