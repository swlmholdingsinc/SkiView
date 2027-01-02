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
    /// 2.0.8 Perf Logger + per-frame mixamorig joint_world.csv + Deterministic Headless Bench Autopilot.
    /// Compiled in UNITY_EDITOR and when SKIVIEW_PERFLOG is defined; gated at runtime on -skiviewBench (or SKIVIEW_BENCH=1 in Editor).
    /// Renders offscreen at 2868x1320 in headless Editor Bench mode (no visible Game window).
    /// Zero getenv calls in shipping builds.
    /// </summary>
    public static class SkiViewPerfLog
    {
#if UNITY_EDITOR || SKIVIEW_PERFLOG
        public const int BENCH_SEED = 208217;
        public const int BENCH_RT_W = 2868;
        public const int BENCH_RT_H = 1320;
        const float STEADY_DROP_S = 5.0f;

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

        class LakeAgg
        {
            public string name;
            public double loadTimeS;
            public int steadyFrames;
            public readonly List<float> cpuMs = new List<float>(1024);
            public readonly List<float> gpuMs = new List<float>(1024);
            public long maxTris, maxBatches, maxSetPass, maxGcB;
            public int maxShadowCasters, maxLights, maxTransDraws, maxParticlesTotal, maxParticlesSpray, maxParticlesWake, maxParticleSystems;
            public float maxParticleScreen, maxOverdrawEst;
            public double steadyTexMbSum;
            public double steadyTexMbLast;
        }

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
        static RenderTexture benchRt;

        static ProfilerRecorder recTris, recVerts, recBatches, recSetPass, recGc, recShadowCasters;
        static readonly List<float> cpuMsSamples = new List<float>(4096);
        static readonly List<float> gpuMsSamples = new List<float>(4096);
        static readonly List<float> dtMsSamples = new List<float>(4096);
        static long maxTris, maxVerts, maxBatches, maxSetPass, maxGcB;
        static double maxTexMb, maxUnityMb;

        // Cached scene counters (refreshed on scene load and every 60 frames to avoid per-frame allocations)
        static int cachedRealtimeLights;
        static int cachedTransparentDraws;
        static int cachedShadowCastersFallback;
        static ParticleSystem[] cachedParticles;
        static ParticleSystemRenderer[] cachedParticleRenderers;
        static bool[] cachedParticleIsBoat;
        static int counterRefreshCountdown;

        // Mode timeline & per-lake steady-state aggregation
        static string lastModeStr;
        static double currentLakeLoadedAtS;
        static readonly List<LakeAgg> lakeAggs = new List<LakeAgg>();
        static LakeAgg currentLakeAgg;

        // Deterministic Bench route state
        static float benchStageT;
        static int benchLakeIdx;
        static int benchMaxLakes = 13;
        static int benchPhase; // 0=menu idle, 1=slalom, 2=trick, 3=jump, 4=cedarbend soak
        static float soakDurationS = 1200f;
        static float slalomDurationS = 60f, trickDurationS = 30f, jumpDurationS = 20f, idleDurationS = 10f;
        static bool sceneLoading;
        static readonly StringBuilder sb = new StringBuilder(2048);

        public static bool BenchActive => benchActive;
        public static bool BenchCompleted => benchCompleted;
        public static string OutputDir => outDir;

        static string GetCliArg(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return (i + 1 < args.Length) ? args[i + 1] : "1";
            return null;
        }

        static bool HasCliFlag(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsRuntimeEnabled()
        {
            if (enabledChecked) return runtimeEnabled;
            enabledChecked = true;
            runtimeEnabled = benchArmed || HasCliFlag("-skiviewBench") || HasCliFlag("-skiviewPerfLog");
#if UNITY_EDITOR
            if (!runtimeEnabled && (Environment.GetEnvironmentVariable("SKIVIEW_BENCH") == "1" ||
                Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG") == "1"))
                runtimeEnabled = true;
#endif
            return runtimeEnabled;
        }

        public static void ArmBench(string customOutDir, string customPrefix, bool fixed60,
            float soakS = -1f, float idleS = -1f, float slalomS = -1f, float trickS = -1f, float jumpS = -1f, int maxLakes = -1)
        {
            benchArmed = true;
            benchCompleted = false;
            runtimeEnabled = true;
            enabledChecked = true;
            captureFramerate60 = fixed60;
            if (!string.IsNullOrEmpty(customOutDir)) outDir = customOutDir;
            if (!string.IsNullOrEmpty(customPrefix)) prefix = customPrefix;
            if (soakS >= 0f) soakDurationS = soakS;
            if (idleS >= 0f) idleDurationS = idleS;
            if (slalomS >= 0f) slalomDurationS = slalomS;
            if (trickS >= 0f) trickDurationS = trickS;
            if (jumpS >= 0f) jumpDurationS = jumpS;
            if (maxLakes > 0) benchMaxLakes = Mathf.Clamp(maxLakes, 1, All13LakeScenes.Length);
        }

        static void EnsureBenchRt()
        {
#if UNITY_EDITOR
            if (!benchActive && !benchArmed) return;
            if (benchRt == null || !benchRt.IsCreated())
            {
                benchRt = new RenderTexture(BENCH_RT_W, BENCH_RT_H, 24, RenderTextureFormat.ARGB32);
                benchRt.name = "SkiViewBenchOffscreenRT";
                benchRt.Create();
            }
#endif
        }

        static void RefreshSceneCaches()
        {
            int lights = 0;
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l != null && l.enabled && l.gameObject.activeInHierarchy && l.bakingOutput.lightmapBakeType != LightmapBakeType.Baked)
                    lights++;
            }
            cachedRealtimeLights = lights;

            int trans = 0, shadows = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) shadows++;
                var mats = r.sharedMaterials;
                if (mats != null)
                {
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m != null && m.renderQueue >= 2500) { trans++; break; }
                    }
                }
            }
            cachedTransparentDraws = trans;
            cachedShadowCastersFallback = shadows;

            var pss = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
            cachedParticles = pss;
            cachedParticleRenderers = new ParticleSystemRenderer[pss.Length];
            cachedParticleIsBoat = new bool[pss.Length];
            for (int i = 0; i < pss.Length; i++)
            {
                var ps = pss[i];
                if (ps == null) continue;
                cachedParticleRenderers[i] = ps.GetComponent<ParticleSystemRenderer>();
                string nm = ps.name;
                cachedParticleIsBoat[i] = nm.IndexOf("Boat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                          nm.IndexOf("Wake", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                          nm.IndexOf("Prop", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            counterRefreshCountdown = 60;
        }

        static void BeginLakeAgg(string sceneName, double nowS)
        {
            currentLakeLoadedAtS = nowS;
            currentLakeAgg = new LakeAgg { name = sceneName, loadTimeS = nowS };
            lakeAggs.Add(currentLakeAgg);
            RefreshSceneCaches();
        }

        static void DismissTitleIfOpen()
        {
            var ui = SkiView.UI.SkiViewUI.Instance;
            if (ui != null && (ui.TitleOpen || ui.MenuOpen))
            {
                var t = ui.GetType();
                foreach (var mname in new[] { "CloseTitle", "Close", "CloseMenu", "CloseAll" })
                {
                    var m = t.GetMethod(mname, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    if (m != null) { try { m.Invoke(ui, null); } catch { } }
                }
            }
            if (Time.timeScale < 0.99f) Time.timeScale = 1f;
        }

        static void EnsureInit(SkiViewGame game)
        {
            if (initialized) return;
            initialized = true;
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);

            if (string.IsNullOrEmpty(outDir))
            {
                outDir = GetCliArg("-skiviewPerfDir");
#if UNITY_EDITOR
                if (string.IsNullOrEmpty(outDir)) outDir = Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_DIR");
#endif
                if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Application.persistentDataPath, "PerfLogs");
            }
            // Read CLI overrides directly after Play Mode domain reload (static fields reset on domain reload)
            string sTmp;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewSoakS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fSoak) && fSoak >= 0f) soakDurationS = fSoak;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewIdleS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fIdle) && fIdle >= 0f) idleDurationS = fIdle;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewSlalomS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fSlal) && fSlal >= 0f) slalomDurationS = fSlal;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewTrickS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fTrk) && fTrk >= 0f) trickDurationS = fTrk;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewJumpS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fJmp) && fJmp >= 0f) jumpDurationS = fJmp;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewLakes")) && int.TryParse(sTmp, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iLakes) && iLakes > 0) benchMaxLakes = Mathf.Clamp(iLakes, 1, All13LakeScenes.Length);
            if (HasCliFlag("-skiviewCapture60")) captureFramerate60 = true;

            if (string.IsNullOrEmpty(prefix))
            {
                prefix = GetCliArg("-skiviewPerfPrefix");
#if UNITY_EDITOR
                if (string.IsNullOrEmpty(prefix)) prefix = Environment.GetEnvironmentVariable("SKIVIEW_PERFLOG_PREFIX");
#endif
                if (string.IsNullOrEmpty(prefix)) prefix = "skiview";
            }
            Directory.CreateDirectory(outDir);

            sessionId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            startTime = Time.realtimeSinceStartupAsDouble;
            frameIndex = 0;
            lastModeStr = null;
            lakeAggs.Clear();

            recTris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            recVerts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            recBatches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            recSetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            recGc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            recShadowCasters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");

            framesW = new StreamWriter(Path.Combine(outDir, $"{prefix}_{sessionId}_frames.csv"), false, Encoding.UTF8);
            framesW.WriteLine("frame,t_s,dt_ms,cpu_main_ms,cpu_render_ms,gpu_ms,tris,verts,batches,setpass,tex_mb,unity_mb,gc_b,shadow_casters,realtime_lights,transparent_draws,particles_spray,particles_wake,particles_total,particles_systems,particles_max_screen,overdraw_est,lake,mode,phase");

            eventsW = new StreamWriter(Path.Combine(outDir, $"{prefix}_{sessionId}_events.csv"), false, Encoding.UTF8);
            eventsW.WriteLine("frame,t_s,event,detail");

            InitJointWriter(game);
            string initScene = SceneManager.GetActiveScene().name;
            LogEvent("session_start", $"seed={BENCH_SEED};capture60={(captureFramerate60 ? 1 : 0)};scene={initScene};rt={BENCH_RT_W}x{BENCH_RT_H}");
            BeginLakeAgg(initScene, 0.0);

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
            double nowS = Time.realtimeSinceStartupAsDouble - startTime;
            LogEvent("scene_loaded", scene.name);
            BeginLakeAgg(scene.name, nowS);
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
            EnsureBenchRt();
            if (game != null) { game.autopilot = true; game.timeScale = 1f; }
            LogEvent("bench_start", $"seed={BENCH_SEED};capture60={(captureFramerate60 ? 1 : 0)};soak_s={soakDurationS:F0};lakes={benchMaxLakes}");
        }

        public static void StopBench()
        {
            if (!benchActive) return;
            benchActive = false;
            benchCompleted = true;
            if (captureFramerate60) Time.captureFramerate = 0;
            LogEvent("bench_stop", $"frames={frameIndex}");
            FlushAndClose();
#if UNITY_EDITOR
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
#endif
        }

        public static void LogEvent(string evt, string detail = "")
        {
            if (eventsW == null) return;
            double t = Time.realtimeSinceStartupAsDouble - startTime;
            eventsW.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:F4},{2},{3}", frameIndex, t, evt, detail.Replace(",", ";")));
            eventsW.Flush();
        }

        static void SampleParticles(out int sprayN, out int wakeN, out int totalN, out int activeSys, out float maxScr)
        {
            sprayN = 0; wakeN = 0; totalN = 0; activeSys = 0; maxScr = 0f;
            if (cachedParticles == null) return;
            for (int i = 0; i < cachedParticles.Length; i++)
            {
                var ps = cachedParticles[i];
                if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                int c = ps.particleCount;
                if (c > 0)
                {
                    activeSys++;
                    totalN += c;
                    if (cachedParticleIsBoat[i]) wakeN += c; else sprayN += c;
                    var pr = cachedParticleRenderers[i];
                    if (pr != null && pr.maxParticleSize > maxScr) maxScr = pr.maxParticleSize;
                }
            }
        }

        public static void Tick(SkiViewGame game)
        {
            if (game == null || benchCompleted || !IsRuntimeEnabled()) return;
            EnsureInit(game);
            if (!initialized) return;

            if (mixamoBones == null || mixamoBones.Length == 0)
            {
                if (game.rig != null) InitJointWriter(game);
            }

            if (benchActive && !sceneLoading) TickBench(game);
            if (!initialized) return;

#if UNITY_EDITOR
            // P0-A: Render active bench camera to offscreen 2868x1320 RT so zero visible window ever opens
            if (benchActive && game.cam != null)
            {
                EnsureBenchRt();
                if (benchRt != null)
                {
                    if (game.cam.targetTexture != benchRt) game.cam.targetTexture = benchRt;
                    game.cam.Render();
                }
            }
#endif

            if (--counterRefreshCountdown <= 0) RefreshSceneCaches();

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
            int shadowCasters = recShadowCasters.Valid ? (int)recShadowCasters.LastValue : cachedShadowCastersFallback;
            double texMb = Texture.currentTextureMemory / (1024.0 * 1024.0);
            double unityMb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024.0 * 1024.0);

            SampleParticles(out int pSpray, out int pWake, out int pTotal, out int pSys, out float pMaxScr);
            // Proxy overdraw estimate: base 1.0x opaque + transparent draw coverage + particle fan factor
            float overdrawEst = 1.0f + cachedTransparentDraws * 0.04f + Mathf.Min(2.5f, (pTotal / 800f) * pMaxScr * 3.0f);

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
            if (modeStr != lastModeStr)
            {
                if (lastModeStr != null) LogEvent("mode_change", $"{lastModeStr}->{modeStr};lake={lake};phase={benchPhase}");
                else LogEvent("mode_init", $"{modeStr};lake={lake};phase={benchPhase}");
                lastModeStr = modeStr;
            }

            // Per-lake steady-state aggregation (drops first 5.0 s after scene load)
            if (currentLakeAgg != null && (tS - currentLakeLoadedAtS) >= STEADY_DROP_S)
            {
                currentLakeAgg.steadyFrames++;
                currentLakeAgg.cpuMs.Add((float)cpuMain);
                currentLakeAgg.gpuMs.Add((float)gpuMs);
                if (tris > currentLakeAgg.maxTris) currentLakeAgg.maxTris = tris;
                if (batches > currentLakeAgg.maxBatches) currentLakeAgg.maxBatches = batches;
                if (setPass > currentLakeAgg.maxSetPass) currentLakeAgg.maxSetPass = setPass;
                if (gcB > currentLakeAgg.maxGcB) currentLakeAgg.maxGcB = gcB;
                if (shadowCasters > currentLakeAgg.maxShadowCasters) currentLakeAgg.maxShadowCasters = shadowCasters;
                if (cachedRealtimeLights > currentLakeAgg.maxLights) currentLakeAgg.maxLights = cachedRealtimeLights;
                if (cachedTransparentDraws > currentLakeAgg.maxTransDraws) currentLakeAgg.maxTransDraws = cachedTransparentDraws;
                if (pTotal > currentLakeAgg.maxParticlesTotal) currentLakeAgg.maxParticlesTotal = pTotal;
                if (pSpray > currentLakeAgg.maxParticlesSpray) currentLakeAgg.maxParticlesSpray = pSpray;
                if (pWake > currentLakeAgg.maxParticlesWake) currentLakeAgg.maxParticlesWake = pWake;
                if (pSys > currentLakeAgg.maxParticleSystems) currentLakeAgg.maxParticleSystems = pSys;
                if (pMaxScr > currentLakeAgg.maxParticleScreen) currentLakeAgg.maxParticleScreen = pMaxScr;
                if (overdrawEst > currentLakeAgg.maxOverdrawEst) currentLakeAgg.maxOverdrawEst = overdrawEst;
                currentLakeAgg.steadyTexMbSum += texMb;
                currentLakeAgg.steadyTexMbLast = texMb;
            }

            if (framesW != null)
            {
                framesW.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0},{1:F4},{2:F3},{3:F3},{4:F3},{5:F3},{6},{7},{8},{9},{10:F2},{11:F2},{12},{13},{14},{15},{16},{17},{18},{19},{20:F3},{21:F2},{22},{23},{24}",
                    frameIndex, tS, dtMs, cpuMain, cpuRender, gpuMs, tris, verts, batches, setPass, texMb, unityMb, gcB,
                    shadowCasters, cachedRealtimeLights, cachedTransparentDraws, pSpray, pWake, pTotal, pSys, pMaxScr, overdrawEst,
                    lake, modeStr, benchPhase));
                if ((frameIndex & 31) == 0) framesW.Flush();
            }

            if (jointsW != null && mixamoBones != null && mixamoBones.Length > 0)
            {
                sb.Clear();
                sb.Append(frameIndex).Append(',').Append(tS.ToString("F4", CultureInfo.InvariantCulture)).Append(",0.0000");
                for (int i = 0; i < mixamoBones.Length; i++)
                {
                    var t = mixamoBones[i];
                    Vector3 p = t != null ? t.position : Vector3.zero;
                    sb.Append(',').Append(p.x.ToString("F4", CultureInfo.InvariantCulture))
                      .Append(',').Append(p.y.ToString("F4", CultureInfo.InvariantCulture))
                      .Append(',').Append(p.z.ToString("F4", CultureInfo.InvariantCulture));
                }
                jointsW.WriteLine(sb.ToString());
                if ((frameIndex & 31) == 0) jointsW.Flush();
            }

            frameIndex++;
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
            float dt = captureFramerate60 ? (1f / 60f) : Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            benchStageT += dt;
            game.autopilot = true;

            if (benchPhase == 0)
            {
                if (benchStageT >= idleDurationS)
                {
                    benchPhase = 1;
                    benchStageT = 0f;
                    DismissTitleIfOpen();
                    game.timeScale = 1f;
                    Time.timeScale = 1f;
                    UnityEngine.Random.InitState(BENCH_SEED);
                    LogEvent("bench_phase", "slalom_start;lake=" + SceneManager.GetActiveScene().name);
                }
                return;
            }

            // P0-B: Ensure title/menu never freezes Time.timeScale during active bench phases
            DismissTitleIfOpen();
            if (game.timeScale < 0.99f) game.timeScale = 1f;
            // Accelerate turnaround so deterministic slalom pass engages rapidly after DeepStart
            if (benchPhase == 1 && game.mode == SkiViewGame.Mode.Turn)
                game.skipTurn = true;

            if (benchPhase == 1 && benchStageT >= slalomDurationS)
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
                if (benchLakeIdx < benchMaxLakes)
                {
                    benchPhase = 1;
                    benchStageT = 0f;
                    string nextPath = All13LakeScenes[benchLakeIdx];
                    LogEvent("bench_next_lake", $"idx={benchLakeIdx};scene={Path.GetFileNameWithoutExtension(nextPath)}");
                    LoadBenchScene(nextPath);
                }
                else if (soakDurationS > 0.5f)
                {
                    benchPhase = 4;
                    benchStageT = 0f;
                    LogEvent("bench_soak_start", $"target=SkiViewLake_cedarbend;duration_s={soakDurationS:F0}");
                    LoadBenchScene("Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity");
                }
                else
                {
                    LogEvent("bench_complete", "frames=" + frameIndex);
                    StopBench();
#if !UNITY_EDITOR
                    Application.Quit(0);
#endif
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
            double texGrowthMb = 0.0;
            if (lakeAggs.Count >= 2 && lakeAggs[0].steadyFrames > 0 && lakeAggs[lakeAggs.Count - 1].steadyFrames > 0)
                texGrowthMb = lakeAggs[lakeAggs.Count - 1].steadyTexMbLast - lakeAggs[0].steadyTexMbLast;

            var j = new StringBuilder(4096);
            j.Append("{\n");
            j.AppendFormat(ci, "  \"session\": \"{0}\",\n", sessionId);
            j.AppendFormat(ci, "  \"seed\": {0},\n", BENCH_SEED);
            j.AppendFormat(ci, "  \"captureFramerate60\": {0},\n", captureFramerate60 ? "true" : "false");
            j.AppendFormat(ci, "  \"frames\": {0},\n", frameIndex);
            j.AppendFormat(ci, "  \"cpu_main_p50_ms\": {0:F3},\n", Percentile(cpuMsSamples, 0.50f));
            j.AppendFormat(ci, "  \"cpu_main_p95_ms\": {0:F3},\n", Percentile(cpuMsSamples, 0.95f));
            j.AppendFormat(ci, "  \"gpu_p50_ms\": {0:F3},\n", Percentile(gpuMsSamples, 0.50f));
            j.AppendFormat(ci, "  \"gpu_p95_ms\": {0:F3},\n", Percentile(gpuMsSamples, 0.95f));
            j.AppendFormat(ci, "  \"dt_p95_ms\": {0:F3},\n", Percentile(dtMsSamples, 0.95f));
            j.AppendFormat(ci, "  \"max_tris\": {0},\n", maxTris);
            j.AppendFormat(ci, "  \"max_verts\": {0},\n", maxVerts);
            j.AppendFormat(ci, "  \"max_batches\": {0},\n", maxBatches);
            j.AppendFormat(ci, "  \"max_setpass\": {0},\n", maxSetPass);
            j.AppendFormat(ci, "  \"max_gc_b\": {0},\n", maxGcB);
            j.AppendFormat(ci, "  \"max_tex_mb\": {0:F2},\n", maxTexMb);
            j.AppendFormat(ci, "  \"max_unity_mb\": {0:F2},\n", maxUnityMb);
            j.AppendFormat(ci, "  \"lake_to_lake_tex_growth_mb\": {0:F2},\n", texGrowthMb);
            j.Append("  \"lakes_steady_after_5s\": [\n");
            for (int i = 0; i < lakeAggs.Count; i++)
            {
                var a = lakeAggs[i];
                double avgTex = a.steadyFrames > 0 ? a.steadyTexMbSum / a.steadyFrames : 0.0;
                j.AppendFormat(ci,
                    "    {{\"lake\": \"{0}\", \"steady_frames\": {1}, \"cpu_p50_ms\": {2:F3}, \"cpu_p95_ms\": {3:F3}, \"gpu_p50_ms\": {4:F3}, \"gpu_p95_ms\": {5:F3}, \"max_tris\": {6}, \"max_batches\": {7}, \"max_setpass\": {8}, \"max_gc_b\": {9}, \"max_shadow_casters\": {10}, \"max_lights\": {11}, \"max_trans_draws\": {12}, \"max_particles_total\": {13}, \"max_particles_spray\": {14}, \"max_particles_wake\": {15}, \"max_particle_systems\": {16}, \"max_particle_screen\": {17:F3}, \"max_overdraw_est\": {18:F2}, \"avg_tex_mb\": {19:F2}}}{20}\n",
                    a.name, a.steadyFrames, Percentile(a.cpuMs, 0.50f), Percentile(a.cpuMs, 0.95f),
                    Percentile(a.gpuMs, 0.50f), Percentile(a.gpuMs, 0.95f),
                    a.maxTris, a.maxBatches, a.maxSetPass, a.maxGcB,
                    a.maxShadowCasters, a.maxLights, a.maxTransDraws,
                    a.maxParticlesTotal, a.maxParticlesSpray, a.maxParticlesWake, a.maxParticleSystems,
                    a.maxParticleScreen, a.maxOverdrawEst, avgTex, (i + 1 < lakeAggs.Count) ? "," : "");
            }
            j.Append("  ]\n}\n");
            File.WriteAllText(Path.Combine(outDir, $"{prefix}_{sessionId}_summary.json"), j.ToString(), Encoding.UTF8);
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
            if (recShadowCasters.Valid) recShadowCasters.Dispose();
            if (benchRt != null) { foreach (var c in Camera.allCameras) { if (c != null && c.targetTexture == benchRt) c.targetTexture = null; } benchRt.Release(); UnityEngine.Object.DestroyImmediate(benchRt); benchRt = null; }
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
