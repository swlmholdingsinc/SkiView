using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Game-side bench diagnostics. Does not modify SkiViewPerfLog.
    /// -skiviewSpikeLog: when CPU main thread frame time exceeds 33 ms, log the frame, mode transition, and top markers.
    /// Joint CSV logging is off during bench unless -skiviewJointLog is present. -skiviewNoJointLog forces it off.
    /// -skiviewAthletes cole,hannah,sofia selects the skier. One name pins that athlete. Several names cycle on each lake load.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class SkiViewSpikeLog : MonoBehaviour
    {
        const int MarkerCount = 16;
        static readonly string[] MarkerCats = {
            "Scripts", "Scripts", "Scripts", "Loading", "Loading", "Loading",
            "Scripts", "GC", "Render", "Render", "Render", "Render",
            "Render", "Internal", "Render", "Scripts"
        };
        static readonly string[] MarkerNames = {
            "BehaviourUpdate", "LateBehaviourUpdate", "FixedBehaviourUpdate",
            "Loading.ReadObject", "Instantiate", "Loading.UpdatePreloading",
            "GameObject.Activate", "GC.Collect", "Shader.CreateGPUProgram",
            "Camera.Render", "RenderPipelineManager.DoRenderLoop_Internal",
            "UniversalRenderPipeline.RenderSingleCamera", "Gfx.WaitForPresent",
            "Main Thread", "Shadows.RenderShadowMap", "Animator.Update"
        };

        static SkiViewSpikeLog inst;
        static bool spikeOn;
        static bool jointKeep;
        static bool bench;
        static int[] athletePlan;
        static int athletePlanN;
        static int lakeLoads;
        static string lastScene;

        ProfilerRecorder[] recs;
        double[] markerMs;
        int[] order;
        ProfilerRecorder mainThread;
        StringBuilder sb;
        string prevMode;
        string lastTransition = "none";
        int lastTransitionFrame;
        FieldInfo jointsField;
        Stream nullStream;
        StreamWriter nullWriter;
        bool jointsDisabledLogged;
        int frame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            bench = HasFlag("-skiviewBench") || Environment.GetEnvironmentVariable("SKIVIEW_BENCH") == "1";
            spikeOn = HasFlag("-skiviewSpikeLog");
            bool noJoint = HasFlag("-skiviewNoJointLog");
            jointKeep = HasFlag("-skiviewJointLog") && !noJoint;
            ParseAthletes();
            if (!bench && !spikeOn && athletePlanN == 0) return;
            var go = new GameObject("SkiViewSpikeLog");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<SkiViewSpikeLog>();
        }

        static bool HasFlag(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string ArgValue(string key)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    return a.Substring(key.Length + 1);
                if (string.Equals(a, key, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && !args[i + 1].StartsWith("-"))
                    return args[i + 1];
            }
            return null;
        }

        static void ParseAthletes()
        {
            string raw = ArgValue("-skiviewAthletes");
            if (string.IsNullOrEmpty(raw)) return;
            var parts = raw.Split(',');
            athletePlan = new int[parts.Length];
            athletePlanN = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim().ToLowerInvariant();
                int idx = -1;
                if (p == "cole" || p == "0") idx = 0;
                else if (p == "hannah" || p == "1") idx = 1;
                else if (p == "mercer" || p == "2") idx = 2;
                else if (p == "sofia" || p == "3") idx = 3;
                if (idx < 0) continue;
                athletePlan[athletePlanN++] = idx;
            }
        }

        void Awake()
        {
            sb = new StringBuilder(1024);
            markerMs = new double[MarkerCount];
            order = new int[MarkerCount];
            recs = new ProfilerRecorder[MarkerCount];
            if (spikeOn)
            {
                mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
                for (int i = 0; i < MarkerCount; i++)
                {
                    try { recs[i] = ProfilerRecorder.StartNew(new ProfilerCategory(MarkerCats[i]), MarkerNames[i]); }
                    catch { recs[i] = default; }
                }
            }
            jointsField = typeof(SkiViewPerfLog).GetField("jointsW", BindingFlags.NonPublic | BindingFlags.Static);
            nullStream = Stream.Null;
            nullWriter = new StreamWriter(nullStream) { AutoFlush = false };
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyAthleteForScene(SceneManager.GetActiveScene().name, true);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (mainThread.Valid) mainThread.Dispose();
            if (recs != null)
                for (int i = 0; i < recs.Length; i++)
                    if (recs[i].Valid) recs[i].Dispose();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyAthleteForScene(scene.name, false);
        }

        void ApplyAthleteForScene(string scene, bool boot)
        {
            if (athletePlanN <= 0) { LogSkier(scene); return; }
            if (!boot && scene == lastScene) return;
            lastScene = scene;
            int slot = athletePlanN == 1 ? 0 : (lakeLoads % athletePlanN);
            lakeLoads++;
            var game = FindFirstObjectByType<SkiViewGame>();
            if (game != null) game.SetAthlete(athletePlan[slot]);
            LogSkier(scene);
        }

        void LogSkier(string scene)
        {
            var game = FindFirstObjectByType<SkiViewGame>();
            if (game == null) return;
            string body = game.skierBody != null ? game.skierBody.name : "null";
            int idx = game.AthleteIdx;
            string name = idx >= 0 && idx < SkiViewGame.Athletes.Length ? SkiViewGame.Athletes[idx].name : "?";
            Debug.Log("[SkiViewAthlete] scene=" + scene + " idx=" + idx + " name=" + name + " body=" + body);
        }

        void LateUpdate()
        {
            frame++;
            SuppressJointLog();
            var game = FindFirstObjectByType<SkiViewGame>();
            string mode = game != null ? game.mode.ToString() : "none";
            if (prevMode != null && mode != prevMode)
            {
                lastTransition = prevMode + "->" + mode;
                lastTransitionFrame = frame;
            }
            prevMode = mode;
            if (!spikeOn) return;

            double cpuMs = ReadMs(mainThread);
            if (cpuMs <= 33.0) return;
            for (int i = 0; i < MarkerCount; i++)
            {
                markerMs[i] = ReadMs(recs[i]);
                order[i] = i;
            }
            for (int i = 1; i < MarkerCount; i++)
            {
                int key = order[i];
                double kv = markerMs[key];
                int j = i - 1;
                while (j >= 0 && markerMs[order[j]] < kv)
                {
                    order[j + 1] = order[j];
                    j--;
                }
                order[j + 1] = key;
            }
            sb.Clear();
            sb.Append("[SkiViewSpike] frame=").Append(Time.frameCount);
            sb.Append(" cpu_main_ms=").Append(cpuMs.ToString("F2", CultureInfo.InvariantCulture));
            sb.Append(" mode=").Append(mode);
            sb.Append(" transition=").Append(lastTransition);
            sb.Append(" transition_frame=").Append(lastTransitionFrame);
            int top = 10;
            for (int n = 0; n < top; n++)
            {
                int i = order[n];
                sb.Append(" | ").Append(MarkerNames[i]).Append('=').Append(markerMs[i].ToString("F2", CultureInfo.InvariantCulture));
                if (!recs[i].Valid) sb.Append("(invalid)");
            }
            Debug.Log(sb.ToString());
        }

        static double ReadMs(ProfilerRecorder r)
        {
            if (!r.Valid) return 0.0;
            return r.LastValue * 1e-6;
        }

        void SuppressJointLog()
        {
            if (!bench || jointKeep || jointsField == null) return;
            var cur = jointsField.GetValue(null) as StreamWriter;
            if (cur == null || ReferenceEquals(cur, nullWriter)) return;
            try { cur.Flush(); cur.Close(); } catch { }
            jointsField.SetValue(null, nullWriter);
            if (!jointsDisabledLogged)
            {
                jointsDisabledLogged = true;
                Debug.Log("[SkiViewSpike] joint_world logging disabled for this bench (pass -skiviewJointLog to keep it)");
            }
        }
    }
}
