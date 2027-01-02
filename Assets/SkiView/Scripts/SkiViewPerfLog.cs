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
    /// -skiviewGpuPass (UNITY_EDITOR, no -batchmode) renders to the screen/backbuffer, samples FrameTimingManager with lag,
    /// and writes per-lake GPU p50/p95/worst. Zero getenv calls in shipping builds. Hot-path CSV uses a preallocated char buffer (no per-frame string formatting).
    /// </summary>
    public static class SkiViewPerfLog
    {
#if UNITY_EDITOR || SKIVIEW_PERFLOG
        public const int BENCH_SEED = 208217;
        public const int BENCH_RT_W = 2868;
        public const int BENCH_RT_H = 1320;
        const float STEADY_DROP_S = 5.0f;
        const int OWNER_ENV = 0, OWNER_BOAT = 1, OWNER_SKIER = 2, OWNER_RUNTIME = 3;
        const int TIMING_CAP = 8;
        const double NS_TO_MS = 1e-6;
        const double TIMING_MISSING = -1.0;
        const int SRC_NONE = 0, SRC_FTM = 1, SRC_CPU_RENDER_FT = 2, SRC_RENDER_THREAD = 3;
        const int SRC_GFX_PROCESS = 4, SRC_GFX_WAIT_PRESENT = 5, SRC_GFX_PRESENT = 6;
        const int SRC_URP = 7, SRC_CAMERA_RENDER = 8, SRC_GPU_REC = 9;
        const int SRC_UNAVAILABLE_BATCHMODE = 10;
        const int MAIN_SRC_NONE = 0, MAIN_SRC_THREAD = 1, MAIN_SRC_FT = 2, MAIN_SRC_DT = 3, MAIN_SRC_FTM = 4;
        const int SUB_SRC_NONE = 0, SUB_SRC_PLAYERLOOP = 1, SUB_SRC_CAMERA_STACK = 2, SUB_SRC_DO_RENDER_LOOP = 3;
        static readonly ProfilerRecorderOptions MarkerOpts =
            ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame;
        static readonly string[] GpuSrcNames = {
            "none", "ftm", "cpu_render_ft", "render_thread", "gfx_process", "gfx_wait_present",
            "gfx_present", "urp", "camera_render", "gpu_rec", "unavailable_batchmode"
        };
        static readonly string[] MainSrcNames = { "none", "main_thread", "cpu_main_ft", "unscaled_dt", "ftm" };
        static readonly string[] SubmitSrcNames = { "none", "playerloop", "inl_rendercamerastack", "dorenderloop_internal" };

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

        static readonly string[] ModeNames = { "Turn", "Pass", "Fallen", "DeepStart", "Jump", "Sink", "Trick" };

        class LakeAgg
        {
            public string name;
            public double loadTimeS;
            public int steadyFrames;
            public readonly List<float> cpuMs = new List<float>(1024);
            public readonly List<float> gpuMs = new List<float>(1024);
            public long maxTris, maxBatches, maxSetPass, maxGcB;
            public long maxMainBatches, maxMainSetPass, maxShadowBatches, maxShadowSetPass;
            public long maxEnvSetPass, maxBoatSetPass, maxSkierSetPass, maxRuntimeSetPass;
            public int maxShadowCasters, maxLights, maxTransDraws, maxParticlesTotal, maxParticlesSpray, maxParticlesWake, maxParticleSystems;
            public float maxParticleScreen, maxOverdrawEst;
            public double steadyTexMbSum;
            public double steadyTexMbLast;
            public bool jumpEngaged;
            public bool integrityDone;
            public int errorShaderActive, errorShaderInactive, nullMaterialActive, nullMaterialInactive;
            public readonly string[] errorShaderSamples = new string[5];
            public readonly string[] nullMaterialSamples = new string[5];
            public int errorShaderSampleN, nullMaterialSampleN;
            public readonly List<float> frameSetPassTotal = new List<float>(1024);
            public readonly List<float> pipelineSamples = new List<float>(1024);
            public int maxFrameSetPassTotal, maxPipelineSetPass;
            public int maxColinSetPass, maxNoraSetPass, maxHollySetPass, maxRuntimeOwnerSetPass;
            public readonly ModeSetPassAgg[] modes = CreateModeAggs();
        }

        class ModeSetPassAgg
        {
            public readonly List<float> frameSetPassTotal = new List<float>(512);
            public readonly List<float> pipelineSamples = new List<float>(512);
            public int maxFrameSetPassTotal, maxPipelineSetPass;
            public int maxColinSetPass, maxNoraSetPass, maxHollySetPass, maxRuntimeOwnerSetPass;
        }

        static ModeSetPassAgg[] CreateModeAggs()
        {
            var modes = new ModeSetPassAgg[DUMP_MODES];
            for (int i = 0; i < DUMP_MODES; i++) modes[i] = new ModeSetPassAgg();
            return modes;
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
        static string cachedLakeName = "";

        static StreamWriter framesW;
        static StreamWriter eventsW;
        static StreamWriter jointsW;
        static Transform[] mixamoBones;
        static readonly FrameTiming[] timings = new FrameTiming[TIMING_CAP];
        static RenderTexture benchRt;

        static ProfilerRecorder recTris, recVerts, recBatches, recSetPass, recGc, recShadowCasters;
        static ProfilerRecorder recCpuMainFt, recCpuRenderFt, recGpuFt;
        static ProfilerRecorder recMainThread, recRenderThread;
        static ProfilerRecorder recGfxProcess, recGfxWaitPresent, recGfxWaitPresentOnGfx, recGfxPresent;
        static ProfilerRecorder recUrpRender, recUrpRenderInl, recCameraRender;
        static ProfilerRecorder recPlayerLoop, recRenderCameraStack, recDoRenderLoop;
        static readonly List<float> cpuMsSamples = new List<float>(4096);
        static readonly List<float> gpuMsSamples = new List<float>(4096);
        static readonly List<float> submitMsSamples = new List<float>(4096);
        static readonly List<float> dtMsSamples = new List<float>(4096);
        static long maxTris, maxVerts, maxBatches, maxSetPass, maxGcB;
        static long maxMainBatches, maxMainSetPass, maxShadowBatches, maxShadowSetPass;
        static double maxTexMb, maxUnityMb;
        static uint lastFtSamples;
        static int lastCpuRenderSrc, lastGpuSrc, lastCpuMainSrc, lastSubmitSrc;
        static int gpuMissingFrames, renderMissingFrames;
        static int gpuValidSamples, submitValidSamples;
        static bool batchModeTimingUnavailable;

        // -skiviewGpuPass: backbuffer FrameTimingManager capture (editor, non-batchmode).
        const float GPU_PASS_SLALOM_S = 30.0f;
        const float GPU_PASS_WARMUP_S = 5.0f;
        const int GPU_PASS_FRAME_CAP = 32768;
        const int GPU_SRC_FTM = 1, GPU_SRC_UNAVAILABLE = 2;
        static readonly string[] GpuPassLakeIds = {
            "skiview", "cedarbend", "saltwhite", "villaserena", "tallpine", "heronmarsh",
            "harrowpond", "gulfwind", "saguaro", "marrowind", "nightfire", "glaciermirror", "calderacove"
        };
        static readonly string[] GpuPassLakeScenes = {
            "Assets/SkiView/Scenes/SkiViewLake.unity",
            "Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity",
            "Assets/SkiView/Scenes/SkiViewLake_saltwhite.unity",
            "Assets/SkiView/Scenes/SkiViewLake_villaserena.unity",
            "Assets/SkiView/Scenes/SkiViewLake_tallpine.unity",
            "Assets/SkiView/Scenes/SkiViewLake_heronmarsh.unity",
            "Assets/SkiView/Scenes/SkiViewLake_harrowpond.unity",
            "Assets/SkiView/Scenes/SkiViewLake_gulfwind.unity",
            "Assets/SkiView/Scenes/SkiViewLake_saguaro.unity",
            "Assets/SkiView/Scenes/SkiViewLake_marrowind.unity",
            "Assets/SkiView/Scenes/SkiViewLake_nightfire.unity",
            "Assets/SkiView/Scenes/SkiViewLake_glaciermirror.unity",
            "Assets/SkiView/Scenes/SkiViewLake_calderacove.unity",
        };
        static bool gpuPassArmed;
        static bool gpuPassActive;
        static bool gpuPassCompleted;
        static bool gpuPassFailed;
        static bool gpuPassInitialized;
        static bool gpuPassSceneLoading;
        static int gpuPassLakeIdx;
        static int gpuPassFrameIndex;
        static int gpuPassLakeFrames;
        static float gpuPassLakeT;
        static double gpuPassStartTime;
        static StreamWriter gpuPassFramesW;
        static StreamWriter gpuPassSummaryW;
        static readonly FrameTiming[] gpuPassTimings = new FrameTiming[TIMING_CAP];
        static readonly int[] gpFrame = new int[GPU_PASS_FRAME_CAP];
        static readonly float[] gpTS = new float[GPU_PASS_FRAME_CAP];
        static readonly float[] gpLakeT = new float[GPU_PASS_FRAME_CAP];
        static readonly float[] gpDtMs = new float[GPU_PASS_FRAME_CAP];
        static readonly float[] gpGpuMs = new float[GPU_PASS_FRAME_CAP];
        static readonly float[] gpCpuRenderMs = new float[GPU_PASS_FRAME_CAP];
        static readonly byte[] gpGpuSrc = new byte[GPU_PASS_FRAME_CAP];
        static readonly byte[] gpCpuSrc = new byte[GPU_PASS_FRAME_CAP];
        static readonly uint[] gpFtSamples = new uint[GPU_PASS_FRAME_CAP];
        static readonly byte[] gpWarmup = new byte[GPU_PASS_FRAME_CAP];
        static readonly float[] gpGpuValid = new float[GPU_PASS_FRAME_CAP];

        // Cached scene counters (refreshed on scene load and every 60 frames to avoid per-frame allocations)
        static int cachedRealtimeLights;
        static int cachedTransparentDraws;
        static int cachedShadowCastersFallback;
        static ParticleSystem[] cachedParticles;
        static ParticleSystemRenderer[] cachedParticleRenderers;
        static int[] cachedParticleKey;
        static bool[] cachedParticleIsBoat;
        static int counterRefreshCountdown;
        static Renderer[] cachedRenderers;
        static int[] cachedRendererOwner;
        static int[] cachedRendererSubs;
        static int[] cachedRendererKeyStart;
        static int[] cachedRendererKeyCount;
        static int[] cachedPassKeys;
        static int[] cachedDepthKeys;
        static int[] cachedDepthNKeys;
        static int[] cachedShadowKeys;
        static byte[] cachedCloneFlags;
        static int cachedPassKeyN;
        static bool[] cachedRendererShadow;
        static LODGroup[] cachedRendererLod;
        static int[] cachedRendererLodIndex;
        static LODGroup[] cachedLodGroups;
        static Renderer[][][] cachedLodGroupRends;
        static int[] cachedLodActiveMask;
        static int cachedLodGroupN;
        static int cachedRendererN;
        static Terrain cachedTerrain;
        static SkiViewInstancedTreesColin cachedInstTrees;
        static Transform cachedHeroBoat;
        static Camera cachedReflCam;
        static int cachedCascades = 1;
        static int cachedTreeSetPass, cachedTreeBatches, cachedTreeShadowSetPass, cachedTreeShadowBatches;
        static readonly Plane[] frustumPlanes = new Plane[6];
        static readonly int[] matScratch = new int[512];
        static readonly int[] treeMatScratch = new int[256];
        static readonly int[] treeDepthScratch = new int[256];
        static readonly int[] treeShadowScratch = new int[256];
        static readonly List<Material> matList = new List<Material>(16);
        static readonly List<Renderer> treeRendList = new List<Renderer>(32);
        static readonly List<Renderer> integrityRendList = new List<Renderer>(1024);
        static readonly char[] integrityPathBuf = new char[256];
        static bool materialIntegrityGatePass = true;
        static readonly int[] ownerMatN = new int[4];
        static readonly int[] ownerBatchN = new int[4];
        static readonly int[] ownerShadowMatN = new int[4];
        static readonly int[] ownerShadowBatchN = new int[4];
        static readonly int[] ownerTotalN = new int[4];
        static readonly int[] reflOwnerN = new int[4];
        const int KEY_CAP = 512;
        static readonly int[] gMainKey = new int[KEY_CAP];
        static readonly int[] gMainVote = new int[KEY_CAP * 4];
        static readonly int[] gShadowKey = new int[KEY_CAP];
        static readonly int[] gShadowVote = new int[KEY_CAP * 4];
        static int gMainN, gShadowN;
        static int cachedTreeDepthSetPass;
        static int cachedTerrainSetPass;
        static int cachedUiSetPass;
        static int cachedCloneDrawN;
        static int ownerSumN;
        static int pipelineSetPass;
        static int reconSumN;
        static int colinReflSetPass;
        static int colinBudgetN, noraBudgetN, hollyBudgetN, runtimeBudgetN;
        static int pipeCopyDepth, pipeCopyColor, pipeSkybox, pipePost, pipeUi, pipeFinalBlit, pipeDepthNormals;
        static int reconEngineSetPass;
        static float reconDeltaPct;
        static bool reconVerified;
        static bool budgetPass;
        static bool cachedDepthPassOn;
        static bool cachedOpaquePassOn;
        static bool cachedPostOn;
        static bool auditDisabled;
        static float cachedShadowDistance = 90f;
        static float cachedCascadeSplit = 0.25f;
        static Vector2 cachedCascade3Split = new Vector2(0.1f, 0.3f);
        static Vector3 cachedCascade4Split = new Vector3(0.067f, 0.2f, 0.467f);
        static System.Func<SkiViewPlanarReflectionColin, int> reflLastFrameGet;
        static SkiViewPlanarReflectionColin cachedColinRefl;
        static string[] cachedParticlePath;
        static string[] cachedRendererPath;
        const int DUMP_MODES = 8;
        const int DUMP_PASS = 4;
        static readonly int[] dumpCount = new int[DUMP_MODES * 4 * DUMP_PASS];
        static readonly int[] dumpSample = new int[DUMP_MODES * 4 * DUMP_PASS * 3];
        static readonly string[] DumpModeNames = { "Idle", "Turn", "Pass", "Fallen", "DeepStart", "Jump", "Sink", "Trick" };
        static readonly string[] DumpOwnerNames = { "Colin", "Nora", "Holly", "Runtime" };
        static readonly string[] DumpPassNames = { "main", "shadow", "reflection", "particle" };
        static int dumpModeIdx;
        static int frameSetPassTotal = -1;
        static readonly ModeSetPassAgg[] sessionModeAggs = CreateModeAggs();
        static readonly int[] gReflKey = new int[KEY_CAP];
        static readonly int[] gReflVote = new int[KEY_CAP * 4];
        static int gReflN;
        static ProfilerRecorder recCopyDepth, recCopyColor, recSkybox, recPost, recUi, recFinalBlit, recDepthNormals;
        static readonly int[] loggedBadBounds = new int[128];
        static int loggedBadBoundsN;
        static readonly char[] pathBuf = new char[256];
        static readonly char[] lineBuf = new char[4096];
        static int lp;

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
        static float jumpRetryT;
        static Transform benchRamp;
        static readonly StringBuilder sb = new StringBuilder(2048);

        public static bool BenchActive => benchActive;
        public static bool BenchCompleted => benchCompleted;
        public static bool GpuPassCompleted => gpuPassCompleted;
        public static bool GpuPassFailed => gpuPassFailed;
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
            if (!runtimeEnabled && (gpuPassArmed || HasCliFlag("-skiviewGpuPass")))
                runtimeEnabled = true;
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

        public static void ArmGpuPass(string customOutDir, string customPrefix)
        {
            gpuPassArmed = true;
            gpuPassCompleted = false;
            gpuPassFailed = false;
            runtimeEnabled = true;
            enabledChecked = true;
            if (!string.IsNullOrEmpty(customOutDir)) outDir = customOutDir;
            if (!string.IsNullOrEmpty(customPrefix)) prefix = customPrefix;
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

        static int MeshSubCount(Renderer r)
        {
            Mesh sm = null;
            var smr = r as SkinnedMeshRenderer;
            if (smr != null) sm = smr.sharedMesh;
            else
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null) sm = mf.sharedMesh;
            }
            if (sm == null) return 1;
            int n = sm.subMeshCount;
            return n > 0 ? n : 1;
        }

        static bool IsUnder(Transform t, Transform root)
        {
            return root != null && t != null && (t == root || t.IsChildOf(root));
        }

        static Transform HeroBoatRoot(SkiViewGame game)
        {
            if (game != null && game.boat != null) return game.boat;
            return cachedHeroBoat;
        }

        static int KeywordHash(Material mat)
        {
            if (mat == null) return 0;
            var kws = mat.shaderKeywords;
            int h = 0;
            if (kws == null) return 0;
            for (int i = 0; i < kws.Length; i++)
            {
                string k = kws[i];
                if (string.IsNullOrEmpty(k)) continue;
                int kh = 23;
                for (int c = 0; c < k.Length; c++) kh = kh * 31 + k[c];
                h ^= kh;
            }
            return h;
        }

        static bool IsInstanceClone(Material mat)
        {
            if (mat == null) return false;
            string n = mat.name;
            return n != null && n.IndexOf("(Instance)", StringComparison.Ordinal) >= 0;
        }

        static Material VariantMaterial(Material mat)
        {
            if (mat == null) return null;
            Material src = SrpVariantMaterialCache.ResolveBase(mat);
            if (src == null) src = mat;
            if (src != mat && KeywordHash(mat) != KeywordHash(src)) return mat;
            if (src == mat && IsInstanceClone(mat)) return mat;
            return src;
        }

        static bool IsMaterialClone(Material mat)
        {
            if (mat == null) return false;
            Material src = SrpVariantMaterialCache.ResolveBase(mat);
            if (src != null && src != mat) return true;
            return IsInstanceClone(mat);
        }

        static int FindPassIndex(Material mat, string a, string b, string c)
        {
            if (mat == null || mat.passCount <= 0) return -1;
            int p = FindPassIndexOne(mat, a);
            if (p >= 0) return p;
            p = FindPassIndexOne(mat, b);
            if (p >= 0) return p;
            return FindPassIndexOne(mat, c);
        }

        static int FindPassIndexOne(Material mat, string name)
        {
            if (mat == null || string.IsNullOrEmpty(name)) return -1;
            int p = mat.FindPass(name);
            if (p >= 0 && p < mat.passCount) return p;
            int n = mat.passCount;
            for (int i = 0; i < n; i++)
            {
                string pn = mat.GetPassName(i);
                if (!string.IsNullOrEmpty(pn) && string.Equals(pn, name, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        static bool MaterialPassEnabled(Material mat, int pass, string lightMode)
        {
            if (mat == null || pass < 0 || pass >= mat.passCount) return false;
            if (!string.IsNullOrEmpty(lightMode) && !mat.GetShaderPassEnabled(lightMode)) return false;
            string passName = mat.GetPassName(pass);
            if (!string.IsNullOrEmpty(passName) && !mat.GetShaderPassEnabled(passName)) return false;
            return true;
        }

        static int VariantPassKey(Material mat, int pass)
        {
            if (mat == null || pass < 0) return 0;
            Material vm = VariantMaterial(mat);
            if (vm == null || vm.shader == null) return 0;
            int shaderId = vm.shader.GetInstanceID();
            int kw = KeywordHash(vm);
            unchecked
            {
                int h = 17;
                h = h * 31 + shaderId;
                h = h * 31 + kw;
                h = h * 31 + pass;
                return h == 0 ? 1 : h;
            }
        }

        static int PassKeyOf(Material mat)
        {
            if (mat == null || mat.shader == null) return 0;
            int pass = FindPassIndex(mat, "UniversalForward", "ForwardLit", "SRPDefaultUnlit");
            string mode = "UniversalForward";
            if (pass < 0)
            {
                pass = 0;
                mode = mat.passCount > 0 ? mat.GetPassName(0) : null;
            }
            else if (mat.FindPass("UniversalForward") != pass)
            {
                mode = mat.FindPass("ForwardLit") == pass ? "ForwardLit" : "SRPDefaultUnlit";
            }
            if (!MaterialPassEnabled(mat, pass, mode)) return 0;
            return VariantPassKey(mat, pass);
        }

        static int DepthPassKeyOf(Material mat)
        {
            if (mat == null || mat.shader == null) return 0;
            int pass = FindPassIndex(mat, "DepthOnly", null, null);
            if (pass < 0) return 0;
            if (!MaterialPassEnabled(mat, pass, "DepthOnly")) return 0;
            return VariantPassKey(mat, pass);
        }

        static int DepthNormalsPassKeyOf(Material mat)
        {
            if (mat == null || mat.shader == null) return 0;
            int pass = FindPassIndex(mat, "DepthNormals", "DepthNormalsOnly", null);
            if (pass < 0) return 0;
            string mode = mat.FindPass("DepthNormals") == pass ? "DepthNormals" : "DepthNormalsOnly";
            if (!MaterialPassEnabled(mat, pass, mode)) return 0;
            return VariantPassKey(mat, pass);
        }

        static int ShadowPassKeyOf(Material mat)
        {
            if (mat == null || mat.shader == null) return 0;
            int pass = FindPassIndex(mat, "ShadowCaster", null, null);
            if (pass < 0) return 0;
            if (!MaterialPassEnabled(mat, pass, "ShadowCaster")) return 0;
            return VariantPassKey(mat, pass);
        }

        static bool NameHas(Transform t, string token)
        {
            while (t != null)
            {
                if (t.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                t = t.parent;
            }
            return false;
        }

        static int OwnerOf(Renderer r, SkiViewGame game)
        {
            Transform t = r.transform;
            if (r is ParticleSystemRenderer) return OWNER_RUNTIME;
            if (NameHas(t, "Spray") || NameHas(t, "Wake") || NameHas(t, "SkiSpray")) return OWNER_RUNTIME;
            if (NameHas(t, "SkiViewUI") || NameHas(t, "Canvas") || NameHas(t, "EventSystem") ||
                NameHas(t, "Volume") || NameHas(t, "ContactShadow"))
                return OWNER_RUNTIME;

            if (NameHas(t, "Crew_Driver") || NameHas(t, "DriverAtlas") || NameHas(t, "Driver_Atlas"))
                return OWNER_SKIER;

            Transform heroBoat = HeroBoatRoot(game);
            if (game != null)
            {
                if (game.ski != null && IsUnder(t, game.ski)) return OWNER_BOAT;
                if (game.jumpSkiL != null && IsUnder(t, game.jumpSkiL)) return OWNER_BOAT;
                if (game.jumpSkiR != null && IsUnder(t, game.jumpSkiR)) return OWNER_BOAT;
                if (game.handle != null && IsUnder(t, game.handle)) return OWNER_BOAT;
                if (game.rope != null && IsUnder(t, game.rope.transform)) return OWNER_BOAT;
                if (game.jumpRamp != null && IsUnder(t, game.jumpRamp)) return OWNER_BOAT;
                if (game.boatSpray != null && IsUnder(t, game.boatSpray.transform)) return OWNER_RUNTIME;
                if (game.boatSheet != null && IsUnder(t, game.boatSheet.transform)) return OWNER_RUNTIME;
            }
            if (NameHas(t, "TrickSki") || NameHas(t, "Binding") || NameHas(t, "Buoy") ||
                NameHas(t, "JumpRamp") || NameHas(t, "RopeV2_Runtime") || NameHas(t, "Handle"))
                return OWNER_BOAT;

            int layer = r.gameObject.layer;
            if (layer == PlanarReflection.SKIER_BODY_LAYER || layer == PlanarReflection.FP_LAYER) return OWNER_SKIER;
            if (game != null)
            {
                if (game.skier != null && IsUnder(t, game.skier)) return OWNER_SKIER;
                if (game.rig != null && t.IsChildOf(game.rig.transform)) return OWNER_SKIER;
                if (game.skierBody != null && IsUnder(t, game.skierBody)) return OWNER_SKIER;
            }
            if (NameHas(t, "mixamorig") || NameHas(t, "Rider_") || NameHas(t, "Vest") ||
                NameHas(t, "Hair") || NameHas(t, "Glove"))
                return OWNER_SKIER;

            if (IsUnder(t, heroBoat) || NameHas(t, "Boat_SWLM_SkiView")) return OWNER_BOAT;
            return OWNER_ENV;
        }

        static bool BoundsFinite(Bounds b)
        {
            Vector3 c = b.center;
            Vector3 e = b.extents;
            return float.IsFinite(c.x) && float.IsFinite(c.y) && float.IsFinite(c.z) &&
                   float.IsFinite(e.x) && float.IsFinite(e.y) && float.IsFinite(e.z);
        }

        static void LogBadBoundsOnce(Renderer r)
        {
            if (r == null) return;
            int id = r.GetInstanceID();
            for (int i = 0; i < loggedBadBoundsN; i++) if (loggedBadBounds[i] == id) return;
            if (loggedBadBoundsN < loggedBadBounds.Length) loggedBadBounds[loggedBadBoundsN++] = id;
            int depth = 0;
            Transform t = r.transform;
            while (t != null && depth < 24) { depth++; t = t.parent; }
            int n = 0;
            for (int d = depth - 1; d >= 0; d--)
            {
                Transform cur = r.transform;
                for (int u = 0; u < d; u++) cur = cur.parent;
                if (n > 0 && n < pathBuf.Length) pathBuf[n++] = '/';
                string nm = cur.name;
                for (int c = 0; c < nm.Length && n < pathBuf.Length; c++) pathBuf[n++] = nm[c];
            }
            LogEvent("nonfinite_bounds", "frame=" + frameIndex + ";path=" + new string(pathBuf, 0, n));
        }

        static string BuildRendererPath(Renderer r)
        {
            if (r == null) return "";
            int depth = 0;
            Transform t = r.transform;
            while (t != null && depth < 24) { depth++; t = t.parent; }
            int n = 0;
            for (int d = depth - 1; d >= 0; d--)
            {
                Transform cur = r.transform;
                for (int u = 0; u < d; u++) cur = cur.parent;
                if (n > 0 && n < pathBuf.Length) pathBuf[n++] = '/';
                string nm = cur.name;
                for (int c = 0; c < nm.Length && n < pathBuf.Length; c++) pathBuf[n++] = nm[c];
            }
            return new string(pathBuf, 0, n);
        }

        static int DumpSlot(int mode, int owner, int pass)
        {
            return ((mode * 4 + owner) * DUMP_PASS) + pass;
        }

        static void ResetDumpMode(int mode)
        {
            if (mode < 0 || mode >= DUMP_MODES) return;
            for (int o = 0; o < 4; o++)
            {
                for (int p = 0; p < DUMP_PASS; p++)
                {
                    int slot = DumpSlot(mode, o, p);
                    dumpCount[slot] = 0;
                    int sb = slot * 3;
                    dumpSample[sb] = int.MinValue;
                    dumpSample[sb + 1] = int.MinValue;
                    dumpSample[sb + 2] = int.MinValue;
                }
            }
        }

        static void NoteDump(int owner, int pass, int sampleId)
        {
            if (dumpModeIdx < 0 || dumpModeIdx >= DUMP_MODES) return;
            if (owner < 0 || owner > 3 || pass < 0 || pass >= DUMP_PASS) return;
            int slot = DumpSlot(dumpModeIdx, owner, pass);
            dumpCount[slot]++;
            int sb = slot * 3;
            for (int s = 0; s < 3; s++)
            {
                if (dumpSample[sb + s] == sampleId) return;
                if (dumpSample[sb + s] == int.MinValue)
                {
                    dumpSample[sb + s] = sampleId;
                    return;
                }
            }
        }

        static float CascadeNear(int cascade, int cascades, float shadowDist)
        {
            if (cascade <= 0) return 0f;
            return CascadeFar(cascade - 1, cascades, shadowDist);
        }

        static float CascadeFar(int cascade, int cascades, float shadowDist)
        {
            if (cascades <= 1 || cascade >= cascades - 1) return shadowDist;
            if (cascades == 2) return shadowDist * cachedCascadeSplit;
            if (cascades == 3)
            {
                if (cascade <= 0) return shadowDist * cachedCascade3Split.x;
                return shadowDist * cachedCascade3Split.y;
            }
            if (cascade <= 0) return shadowDist * cachedCascade4Split.x;
            if (cascade == 1) return shadowDist * cachedCascade4Split.y;
            return shadowDist * cachedCascade4Split.z;
        }

        static int CascadeHitMask(Bounds bb, Vector3 camPos, int cascades, float shadowDist)
        {
            if (shadowDist <= 0f || cascades < 1) return 0;
            float nearD = Vector3.Distance(bb.ClosestPoint(camPos), camPos);
            if (nearD > shadowDist) return 0;
            Vector3 c = bb.center;
            Vector3 e = bb.extents;
            float farD = nearD;
            for (int ix = -1; ix <= 1; ix += 2)
            {
                for (int iy = -1; iy <= 1; iy += 2)
                {
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        float d = Vector3.Distance(new Vector3(c.x + e.x * ix, c.y + e.y * iy, c.z + e.z * iz), camPos);
                        if (d > farD) farD = d;
                    }
                }
            }
            if (farD > shadowDist) farD = shadowDist;
            int mask = 0;
            for (int cascade = 0; cascade < cascades && cascade < 4; cascade++)
            {
                float cNear = CascadeNear(cascade, cascades, shadowDist);
                float cFar = CascadeFar(cascade, cascades, shadowDist);
                if (farD >= cNear && nearD <= cFar) mask |= 1 << cascade;
            }
            return mask;
        }

        static int CascadeHitCount(int mask)
        {
            int n = 0;
            while (mask != 0)
            {
                n += mask & 1;
                mask >>= 1;
            }
            return n;
        }

        static void ClearAuditMinusOne()
        {
            for (int o = 0; o < 4; o++)
            {
                ownerMatN[o] = -1;
                ownerBatchN[o] = -1;
                ownerShadowMatN[o] = -1;
                ownerShadowBatchN[o] = -1;
                ownerTotalN[o] = -1;
            }
            colinReflSetPass = -1;
            colinBudgetN = -1;
            noraBudgetN = -1;
            hollyBudgetN = -1;
            runtimeBudgetN = -1;
            pipelineSetPass = -1;
            pipeCopyDepth = -1;
            pipeCopyColor = -1;
            pipeSkybox = -1;
            pipePost = -1;
            pipeUi = -1;
            pipeFinalBlit = -1;
            pipeDepthNormals = -1;
            ownerSumN = -1;
            reconSumN = -1;
            frameSetPassTotal = -1;
            cachedCloneDrawN = -1;
            reconDeltaPct = -1f;
            reconVerified = false;
            budgetPass = false;
        }

        static void VoteKey(int[] keys, int[] votes, ref int n, int key, int owner)
        {
            if (key == 0) return;
            for (int i = 0; i < n; i++)
            {
                if (keys[i] != key) continue;
                votes[i * 4 + owner]++;
                return;
            }
            if (n >= KEY_CAP) return;
            keys[n] = key;
            votes[n * 4] = 0; votes[n * 4 + 1] = 0; votes[n * 4 + 2] = 0; votes[n * 4 + 3] = 0;
            votes[n * 4 + owner] = 1;
            n++;
        }

        static void AssignVotes(int[] votes, int n, int[] ownerN)
        {
            for (int o = 0; o < 4; o++) ownerN[o] = 0;
            for (int i = 0; i < n; i++)
            {
                int best = 0;
                int bestV = votes[i * 4];
                for (int o = 1; o < 4; o++)
                {
                    int v = votes[i * 4 + o];
                    if (v > bestV) { bestV = v; best = o; }
                }
                ownerN[best]++;
            }
        }

        static void RefreshLodCaches()
        {
            var groups = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
            int n = groups != null ? groups.Length : 0;
            if (cachedLodGroups == null || cachedLodGroups.Length < n)
            {
                int cap = Mathf.NextPowerOfTwo(Mathf.Max(8, n));
                cachedLodGroups = new LODGroup[cap];
                cachedLodGroupRends = new Renderer[cap][][];
                cachedLodActiveMask = new int[cap];
            }
            cachedLodGroupN = 0;
            for (int i = 0; i < n; i++)
            {
                var lg = groups[i];
                if (lg == null || !lg.enabled) continue;
                var lods = lg.GetLODs();
                int lodN = lods != null ? lods.Length : 0;
                var lodRends = new Renderer[lodN][];
                for (int lod = 0; lod < lodN; lod++)
                    lodRends[lod] = lods[lod].renderers;
                cachedLodGroups[cachedLodGroupN] = lg;
                cachedLodGroupRends[cachedLodGroupN] = lodRends;
                cachedLodActiveMask[cachedLodGroupN] = 0;
                cachedLodGroupN++;
            }
        }

        static void RefreshLodActiveMasks()
        {
            for (int g = 0; g < cachedLodGroupN; g++)
            {
                int mask = 0;
                var lodRends = cachedLodGroupRends[g];
                if (lodRends != null)
                {
                    int lodN = lodRends.Length < 31 ? lodRends.Length : 31;
                    for (int lod = 0; lod < lodN; lod++)
                    {
                        var rends = lodRends[lod];
                        if (rends == null) continue;
                        for (int k = 0; k < rends.Length; k++)
                        {
                            var lr = rends[k];
                            if (lr != null && lr.enabled && lr.gameObject.activeInHierarchy && !lr.forceRenderingOff)
                            {
                                mask |= 1 << lod;
                                break;
                            }
                        }
                    }
                }
                cachedLodActiveMask[g] = mask;
            }
        }

        static int LodGroupIndex(LODGroup lg)
        {
            if (lg == null) return -1;
            for (int g = 0; g < cachedLodGroupN; g++)
                if (cachedLodGroups[g] == lg) return g;
            return -1;
        }

        static bool RendererLodActive(int i, Renderer r)
        {
            var lg = cachedRendererLod[i];
            if (lg == null || !lg.enabled) return true;
            int lod = cachedRendererLodIndex[i];
            if (lod < 0) return !r.forceRenderingOff;
            int g = LodGroupIndex(lg);
            if (g < 0) return !r.forceRenderingOff;
            if (lod >= 31) return !r.forceRenderingOff;
            return (cachedLodActiveMask[g] & (1 << lod)) != 0;
        }

        static bool RendererIsDrawing(int i, Renderer r)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            if (r.forceRenderingOff) return false;
            if (!r.isVisible) return false;
            return RendererLodActive(i, r);
        }

        static bool RendererCastsShadowNow(int i, Renderer r)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            if (r.forceRenderingOff) return false;
            if (!cachedRendererShadow[i]) return false;
            return RendererLodActive(i, r);
        }

        static void EnsurePassKeyCap(int need)
        {
            if (cachedPassKeys != null && cachedPassKeys.Length >= need) return;
            int cap = Mathf.NextPowerOfTwo(Mathf.Max(64, need));
            var next = new int[cap];
            var nextD = new int[cap];
            var nextDN = new int[cap];
            var nextS = new int[cap];
            var nextC = new byte[cap];
            if (cachedPassKeys != null)
            {
                int n = cachedPassKeyN < cachedPassKeys.Length ? cachedPassKeyN : cachedPassKeys.Length;
                for (int i = 0; i < n; i++)
                {
                    next[i] = cachedPassKeys[i];
                    nextD[i] = cachedDepthKeys[i];
                    nextDN[i] = cachedDepthNKeys != null ? cachedDepthNKeys[i] : 0;
                    nextS[i] = cachedShadowKeys[i];
                    nextC[i] = cachedCloneFlags[i];
                }
            }
            cachedPassKeys = next;
            cachedDepthNKeys = nextDN;
            cachedDepthKeys = nextD;
            cachedShadowKeys = nextS;
            cachedCloneFlags = nextC;
        }

        static int LodIndexOf(LODGroup lg, Renderer r)
        {
            if (lg == null || r == null) return -1;
            var lods = lg.GetLODs();
            if (lods == null) return -1;
            for (int lod = 0; lod < lods.Length; lod++)
            {
                var rends = lods[lod].renderers;
                if (rends == null) continue;
                for (int k = 0; k < rends.Length; k++)
                    if (rends[k] == r) return lod;
            }
            return -1;
        }

        static void RefreshInstancedTreeCosts()
        {
            cachedTreeSetPass = 0;
            cachedTreeBatches = 0;
            cachedTreeShadowSetPass = 0;
            cachedTreeShadowBatches = 0;
            cachedInstTrees = null;
            if (cachedTerrain == null) return;
            cachedInstTrees = cachedTerrain.GetComponent<SkiViewInstancedTreesColin>();
            if (cachedInstTrees == null || !cachedInstTrees.enabled || cachedTerrain.terrainData == null) return;

            var protos = cachedTerrain.terrainData.treePrototypes;
            int matN = 0, depthN = 0, shN = 0, draws = 0, shDraws = 0;
            cachedTreeDepthSetPass = 0;
            for (int p = 0; p < protos.Length; p++)
            {
                var pf = protos[p].prefab;
                if (pf == null) continue;
                treeRendList.Clear();
                pf.GetComponentsInChildren(true, treeRendList);
                var lg = pf.GetComponent<LODGroup>();
                Renderer[] lod0 = null;
                if (lg != null)
                {
                    var lods = lg.GetLODs();
                    if (lods != null && lods.Length > 0) lod0 = lods[0].renderers;
                }
                for (int i = 0; i < treeRendList.Count; i++)
                {
                    var r = treeRendList[i];
                    if (r == null || !r.enabled) continue;
                    matList.Clear();
                    r.GetSharedMaterials(matList);
                    bool castSh = r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off;
                    bool lod0Draw = lod0 == null;
                    if (lod0 != null)
                    {
                        for (int k = 0; k < lod0.Length; k++) if (lod0[k] == r) { lod0Draw = true; break; }
                    }
                    for (int m = 0; m < matList.Count; m++)
                    {
                        int key = PassKeyOf(matList[m]);
                        if (key != 0)
                        {
                            bool seen = false;
                            for (int s = 0; s < matN; s++) if (treeMatScratch[s] == key) { seen = true; break; }
                            if (!seen && matN < treeMatScratch.Length) treeMatScratch[matN++] = key;
                            if (lod0Draw) draws++;
                        }
                        int dkey = DepthPassKeyOf(matList[m]);
                        if (dkey != 0)
                        {
                            bool dseen = false;
                            for (int s = 0; s < depthN; s++) if (treeDepthScratch[s] == dkey) { dseen = true; break; }
                            if (!dseen && depthN < treeDepthScratch.Length) treeDepthScratch[depthN++] = dkey;
                        }
                        if (castSh)
                        {
                            int skey = ShadowPassKeyOf(matList[m]);
                            if (skey != 0)
                            {
                                bool shSeen = false;
                                for (int s = 0; s < shN; s++) if (treeShadowScratch[s] == skey) { shSeen = true; break; }
                                if (!shSeen && shN < treeShadowScratch.Length) treeShadowScratch[shN++] = skey;
                                if (lod0Draw) shDraws++;
                            }
                        }
                    }
                }
            }
            cachedTreeSetPass = matN;
            cachedTreeDepthSetPass = depthN;
            cachedTreeBatches = draws;
            cachedTreeShadowSetPass = shN;
            cachedTreeShadowBatches = shDraws;
        }

        static void RefreshSceneCaches()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<SkiViewGame>();
            cachedHeroBoat = game != null ? game.boat : null;
            if (cachedHeroBoat == null)
            {
                var heroGo = GameObject.Find("Boat_SWLM_SkiView");
                if (heroGo != null) cachedHeroBoat = heroGo.transform;
            }
            int lights = 0;
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l != null && l.enabled && l.gameObject.activeInHierarchy && l.bakingOutput.lightmapBakeType != LightmapBakeType.Baked)
                    lights++;
            }
            cachedRealtimeLights = lights;

            var rends = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            int trans = 0, shadows = 0, keep = 0;
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                keep++;
                if (!r.enabled) continue;
                if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) shadows++;
                matList.Clear();
                r.GetSharedMaterials(matList);
                for (int m = 0; m < matList.Count; m++)
                {
                    var mat = matList[m];
                    if (mat != null && mat.renderQueue >= 2500) { trans++; break; }
                }
            }
            cachedTransparentDraws = trans;
            cachedShadowCastersFallback = shadows;

            if (cachedRenderers == null || cachedRenderers.Length < keep)
            {
                int cap = Mathf.NextPowerOfTwo(Mathf.Max(64, keep));
                cachedRenderers = new Renderer[cap];
                cachedRendererOwner = new int[cap];
                cachedRendererSubs = new int[cap];
                cachedRendererKeyStart = new int[cap];
                cachedRendererKeyCount = new int[cap];
                cachedRendererShadow = new bool[cap];
                cachedRendererLod = new LODGroup[cap];
                cachedRendererLodIndex = new int[cap];
            }
            cachedRendererN = 0;
            cachedPassKeyN = 0;
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                if (cachedRendererN >= cachedRenderers.Length) break;
                cachedRenderers[cachedRendererN] = r;
                cachedRendererOwner[cachedRendererN] = OwnerOf(r, game);
                cachedRendererSubs[cachedRendererN] = MeshSubCount(r);
                cachedRendererShadow[cachedRendererN] = r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off;
                var lg = r.GetComponentInParent<LODGroup>();
                cachedRendererLod[cachedRendererN] = lg;
                cachedRendererLodIndex[cachedRendererN] = LodIndexOf(lg, r);
                matList.Clear();
                r.GetSharedMaterials(matList);
                int start = cachedPassKeyN;
                for (int m = 0; m < matList.Count; m++)
                {
                    var mat = matList[m];
                    if (mat == null) continue;
                    EnsurePassKeyCap(cachedPassKeyN + 1);
                    cachedPassKeys[cachedPassKeyN] = PassKeyOf(mat);
                    cachedDepthKeys[cachedPassKeyN] = DepthPassKeyOf(mat);
                    cachedDepthNKeys[cachedPassKeyN] = DepthNormalsPassKeyOf(mat);
                    cachedShadowKeys[cachedPassKeyN] = ShadowPassKeyOf(mat);
                    cachedCloneFlags[cachedPassKeyN] = IsMaterialClone(mat) ? (byte)1 : (byte)0;
                    cachedPassKeyN++;
                }
                cachedRendererKeyStart[cachedRendererN] = start;
                cachedRendererKeyCount[cachedRendererN] = cachedPassKeyN - start;
                cachedRendererN++;
            }
            if (cachedRendererPath == null || cachedRendererPath.Length < cachedRenderers.Length)
                cachedRendererPath = new string[cachedRenderers.Length];
            for (int i = 0; i < cachedRendererN; i++)
                cachedRendererPath[i] = BuildRendererPath(cachedRenderers[i]);

            cachedTerrain = Terrain.activeTerrain;
            RefreshLodCaches();
            RefreshInstancedTreeCosts();
            cachedTerrainSetPass = 0;
            if (cachedTerrain != null && cachedTerrain.drawHeightmap && cachedTerrain.terrainData != null)
            {
                int layers = cachedTerrain.terrainData.alphamapLayers;
                cachedTerrainSetPass = layers > 0 ? (layers + 3) / 4 : 1;
            }
            cachedUiSetPass = 0;
            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            for (int i = 0; i < canvases.Length; i++)
            {
                var cv = canvases[i];
                if (cv != null && cv.enabled && cv.gameObject.activeInHierarchy && cv.isRootCanvas) cachedUiSetPass++;
            }
            cachedCascades = Mathf.Max(1, QualitySettings.shadowCascades);
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            cachedDepthPassOn = rp != null && rp.supportsCameraDepthTexture;
            cachedOpaquePassOn = rp != null && rp.supportsCameraOpaqueTexture;
            if (rp != null) cachedCascades = Mathf.Max(1, rp.shadowCascadeCount);
            cachedShadowDistance = QualitySettings.shadowDistance;
            if (rp != null && rp.shadowDistance > 0f) cachedShadowDistance = rp.shadowDistance;
            cachedCascadeSplit = 0.25f;
            if (rp != null && cachedCascades >= 2) cachedCascadeSplit = Mathf.Clamp01(rp.cascade2Split);
            if (rp != null && cachedCascades >= 3) cachedCascade3Split = rp.cascade3Split;
            if (rp != null && cachedCascades >= 4) cachedCascade4Split = rp.cascade4Split;
            cachedReflCam = null;
            cachedColinRefl = UnityEngine.Object.FindFirstObjectByType<SkiViewPlanarReflectionColin>();
            if (cachedColinRefl != null) cachedReflCam = cachedColinRefl.ReflectionCamera;
            EnsureReflLastFrameGetter();
            if (cachedReflCam == null)
            {
                var cams = Camera.allCameras;
                for (int i = 0; i < cams.Length; i++)
                {
                    var c = cams[i];
                    if (c == null) continue;
                    if (c.name.IndexOf("PlanarRefl", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        c.name.IndexOf("PlanarReflection", StringComparison.OrdinalIgnoreCase) >= 0)
                    { cachedReflCam = c; break; }
                }
            }
            cachedPostOn = false;
            if (game != null && game.cam != null)
            {
                var acd = game.cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                cachedPostOn = acd != null && acd.renderPostProcessing;
            }

            var pss = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
            cachedParticles = pss;
            cachedParticleRenderers = new ParticleSystemRenderer[pss.Length];
            cachedParticleIsBoat = new bool[pss.Length];
            for (int i = 0; i < pss.Length; i++)
            {
                var ps = pss[i];
                if (ps == null) continue;
                cachedParticleRenderers[i] = ps.GetComponent<ParticleSystemRenderer>();
                cachedParticleIsBoat[i] = cachedParticleRenderers[i] != null && OwnerOf(cachedParticleRenderers[i], game) == OWNER_BOAT;
            }
            if (cachedParticleKey == null || cachedParticleKey.Length < pss.Length)
                cachedParticleKey = new int[pss.Length];
            for (int i = 0; i < pss.Length; i++)
            {
                cachedParticleKey[i] = 0;
                var pr = cachedParticleRenderers[i];
                if (pr == null) continue;
                matList.Clear();
                pr.GetSharedMaterials(matList);
                if (matList.Count > 0) cachedParticleKey[i] = PassKeyOf(matList[0]);
            }
            if (cachedParticlePath == null || cachedParticlePath.Length < pss.Length)
                cachedParticlePath = new string[pss.Length];
            for (int i = 0; i < pss.Length; i++)
                cachedParticlePath[i] = BuildRendererPath(cachedParticleRenderers[i]);
            counterRefreshCountdown = 60;
        }

        static bool AddMat(int id, ref int n)
        {
            for (int i = 0; i < n; i++) if (matScratch[i] == id) return false;
            if (n < matScratch.Length) matScratch[n++] = id;
            return true;
        }

        static void AuditDraws(Camera cam,
            out int mainBatches, out int mainSetPass, out int shadowBatches, out int shadowSetPass,
            out int reflBatches, out int reflSetPass)
        {
            mainBatches = 0; mainSetPass = 0; shadowBatches = 0; shadowSetPass = 0; reflBatches = 0; reflSetPass = 0;
            cachedCloneDrawN = 0;
            gMainN = 0;
            gShadowN = 0;
            for (int o = 0; o < 4; o++)
            {
                ownerMatN[o] = 0; ownerBatchN[o] = 0; ownerShadowMatN[o] = 0; ownerShadowBatchN[o] = 0; ownerTotalN[o] = 0;
            }
            int camMask = cam != null ? cam.cullingMask : ~0;
            bool havePlanes = false;
            if (cam != null)
            {
                GeometryUtility.CalculateFrustumPlanes(cam, frustumPlanes);
                havePlanes = true;
            }
            float shadowDist = cachedShadowDistance > 0f ? cachedShadowDistance : QualitySettings.shadowDistance;
            Vector3 cp = cam != null ? cam.transform.position : Vector3.zero;
            RefreshLodActiveMasks();
            ResetDumpMode(dumpModeIdx);

            for (int i = 0; i < cachedRendererN; i++)
            {
                var r = cachedRenderers[i];
                if (r is ParticleSystemRenderer) continue;
                if (!RendererIsDrawing(i, r)) continue;
                if (((1 << r.gameObject.layer) & camMask) == 0) continue;
                Bounds bb = r.bounds;
                if (!BoundsFinite(bb)) { LogBadBoundsOnce(r); continue; }
                if (havePlanes && !GeometryUtility.TestPlanesAABB(frustumPlanes, bb)) continue;
                int owner = cachedRendererOwner[i];
                ownerBatchN[owner] += cachedRendererSubs[i];
                mainBatches += cachedRendererSubs[i];
                int start = cachedRendererKeyStart[i];
                int cnt = cachedRendererKeyCount[i];
                for (int k = 0; k < cnt; k++)
                {
                    int slot = start + k;
                    VoteKey(gMainKey, gMainVote, ref gMainN, cachedPassKeys[slot], owner);
                    if (cachedDepthPassOn) VoteKey(gMainKey, gMainVote, ref gMainN, cachedDepthKeys[slot], owner);
                    if (cachedDepthPassOn) VoteKey(gMainKey, gMainVote, ref gMainN, cachedDepthNKeys[slot], owner);
                    if (cachedCloneFlags[slot] != 0) cachedCloneDrawN++;
                }
                NoteDump(owner, 0, i);
            }

            if (cachedInstTrees != null && cachedInstTrees.enabled)
            {
                mainBatches += cachedTreeBatches;
                ownerBatchN[OWNER_ENV] += cachedTreeBatches;
                for (int s = 0; s < cachedTreeSetPass; s++) VoteKey(gMainKey, gMainVote, ref gMainN, treeMatScratch[s], OWNER_ENV);
                if (cachedDepthPassOn)
                    for (int s = 0; s < cachedTreeDepthSetPass; s++) VoteKey(gMainKey, gMainVote, ref gMainN, treeDepthScratch[s], OWNER_ENV);
            }
            else if (cachedTerrain != null && cachedTerrain.drawTreesAndFoliage)
            {
                mainBatches += 8;
                ownerBatchN[OWNER_ENV] += 8;
                VoteKey(gMainKey, gMainVote, ref gMainN, 0x51A7E001, OWNER_ENV);
                VoteKey(gMainKey, gMainVote, ref gMainN, 0x51A7E002, OWNER_ENV);
            }

            for (int t = 0; t < cachedTerrainSetPass; t++)
                VoteKey(gMainKey, gMainVote, ref gMainN, 0x7E11A100 + t, OWNER_ENV);
            // Skybox and UI are pipeline-owned; they are counted in AuditPipeline, not in owner totals.

            // Each variant x pass is stored once globally, then assigned to a single owner.
            // Summing independent per-owner unique counts would double-count shared URP variants.
            AssignVotes(gMainVote, gMainN, ownerMatN);
            for (int o = 0; o < 4; o++) mainSetPass += ownerMatN[o];

            int cascades = Mathf.Max(1, cachedCascades);
            for (int i = 0; i < cachedRendererN; i++)
            {
                var r = cachedRenderers[i];
                if (!RendererCastsShadowNow(i, r)) continue;
                Bounds bb = r.bounds;
                if (!BoundsFinite(bb)) { LogBadBoundsOnce(r); continue; }
                if (shadowDist > 0f && Vector3.Distance(bb.ClosestPoint(cp), cp) > shadowDist) continue;
                int owner = cachedRendererOwner[i];
                int hitMask = CascadeHitMask(bb, cp, cascades, shadowDist);
                int hitCascades = CascadeHitCount(hitMask);
                if (hitCascades == 0) continue;
                ownerShadowBatchN[owner] += cachedRendererSubs[i] * hitCascades;
                shadowBatches += cachedRendererSubs[i] * hitCascades;
                int start = cachedRendererKeyStart[i];
                int cnt = cachedRendererKeyCount[i];
                for (int k = 0; k < cnt; k++)
                {
                    int skey = cachedShadowKeys[start + k];
                    if (skey == 0) continue;
                    for (int c = 0; c < cascades; c++)
                    {
                        if ((hitMask & (1 << c)) == 0) continue;
                        VoteKey(gShadowKey, gShadowVote, ref gShadowN, skey ^ ((c + 1) * 0x9E3779B), owner);
                    }
                }
                NoteDump(owner, 1, i);
            }

            if (cachedInstTrees != null && cachedInstTrees.enabled && shadowDist > 0f)
            {
                int treeCascades = 0;
                for (int c = 0; c < cascades; c++)
                    if (CascadeNear(c, cascades, shadowDist) < shadowDist) treeCascades++;
                if (treeCascades < 1) treeCascades = 1;
                ownerShadowBatchN[OWNER_ENV] += cachedTreeShadowBatches * treeCascades;
                shadowBatches += cachedTreeShadowBatches * treeCascades;
                for (int s = 0; s < cachedTreeShadowSetPass; s++)
                {
                    int skey = treeShadowScratch[s];
                    if (skey == 0) continue;
                    for (int c = 0; c < cascades; c++)
                    {
                        if (CascadeNear(c, cascades, shadowDist) >= shadowDist) continue;
                        VoteKey(gShadowKey, gShadowVote, ref gShadowN, skey ^ ((c + 1) * 0x9E3779B), OWNER_ENV);
                    }
                }
            }

            AssignVotes(gShadowVote, gShadowN, ownerShadowMatN);
            for (int o = 0; o < 4; o++)
            {
                shadowSetPass += ownerShadowMatN[o];
                ownerTotalN[o] = ownerMatN[o];
            }

            AuditParticles(cam, camMask, havePlanes, ref mainBatches, ref mainSetPass);

            AuditReflection(cam, out reflBatches, out reflSetPass);
            AuditPipeline(cam);
        }

        static bool RendererDrawnByCamera(int i, Renderer r, Camera drawCam, Plane[] planes, bool havePlanes)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            if (r.forceRenderingOff) return false;
            if (!RendererLodActive(i, r)) return false;
            if (drawCam != null && ((1 << r.gameObject.layer) & drawCam.cullingMask) == 0) return false;
            // Reflection-only layers are not marked isVisible by the main camera that rendered last.
            // Main-camera draws already require isVisible in RendererIsDrawing.
            Bounds bb = r.bounds;
            if (!BoundsFinite(bb)) { LogBadBoundsOnce(r); return false; }
            if (havePlanes && !GeometryUtility.TestPlanesAABB(planes, bb)) return false;
            return true;
        }

        static void AuditReflection(Camera mainCam, out int reflBatches, out int reflSetPass)
        {
            reflBatches = 0;
            reflSetPass = 0;
            colinReflSetPass = 0;
            gReflN = 0;
            if (cachedReflCam == null) return;
            if (!ReflectionRenderedThisFrame()) return;
            GeometryUtility.CalculateFrustumPlanes(cachedReflCam, frustumPlanes);
            for (int i = 0; i < cachedRendererN; i++)
            {
                var r = cachedRenderers[i];
                if (!RendererDrawnByCamera(i, r, cachedReflCam, frustumPlanes, true)) continue;
                reflBatches += cachedRendererSubs[i];
                NoteDump(OWNER_ENV, 2, i);
                int start = cachedRendererKeyStart[i];
                int cnt = cachedRendererKeyCount[i];
                for (int k = 0; k < cnt; k++)
                    VoteKey(gReflKey, gReflVote, ref gReflN, cachedPassKeys[start + k], OWNER_ENV);
            }
            if (cachedInstTrees != null && cachedInstTrees.enabled)
            {
                int treeRefl = cachedInstTrees.LastReflSetPass;
                for (int s = 0; s < treeRefl; s++)
                    VoteKey(gReflKey, gReflVote, ref gReflN, 0x2EF10000 + s, OWNER_ENV);
                reflBatches += cachedInstTrees.LastReflDraws;
            }
            AssignVotes(gReflVote, gReflN, reflOwnerN);
            colinReflSetPass = 0;
            for (int o = 0; o < 4; o++) colinReflSetPass += reflOwnerN[o];
            // Planar reflection camera passes count toward Colin, not pipeline.
            reflSetPass = colinReflSetPass;
        }

        static bool MarkerRan(ProfilerRecorder rec)
        {
            if (!rec.Valid) return false;
            // LastValue is this sample. Count stays > 0 after the first historical sample, so it cannot mean "ran this frame".
            return rec.LastValue > 0;
        }

        static void EnsureReflLastFrameGetter()
        {
            if (reflLastFrameGet != null) return;
            var field = typeof(SkiViewPlanarReflectionColin).GetField("_lastRenderFrame", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field == null) return;
            var param = System.Linq.Expressions.Expression.Parameter(typeof(SkiViewPlanarReflectionColin), "r");
            var body = System.Linq.Expressions.Expression.Field(param, field);
            reflLastFrameGet = System.Linq.Expressions.Expression.Lambda<System.Func<SkiViewPlanarReflectionColin, int>>(body, param).Compile();
        }

        static bool ReflectionRenderedThisFrame()
        {
            if (cachedReflCam == null || cachedReflCam.targetTexture == null) return false;
            if (cachedColinRefl == null || reflLastFrameGet == null) return false;
            // Tick runs in Update. The last completed camera pass is the previous frame, and Colin stores that frame in _lastRenderFrame.
            int last = reflLastFrameGet(cachedColinRefl);
            int frame = Time.frameCount;
            return last == frame || last == frame - 1;
        }

        static bool ParticleDrew(ParticleSystemRenderer pr, Camera cam, int camMask, bool havePlanes)
        {
            if (pr == null || !pr.enabled || !pr.gameObject.activeInHierarchy || pr.forceRenderingOff) return false;
            int idx = -1;
            if (cachedParticleRenderers != null)
            {
                for (int i = 0; i < cachedParticleRenderers.Length; i++)
                    if (cachedParticleRenderers[i] == pr) { idx = i; break; }
            }
            if (idx < 0 || cachedParticles == null || cachedParticles[idx] == null) return false;
            var ps = cachedParticles[idx];
            if (!ps.isPlaying || ps.particleCount <= 0) return false;
            if (!pr.isVisible) return false;
            if (((1 << pr.gameObject.layer) & camMask) == 0) return false;
            Bounds bb = pr.bounds;
            if (!BoundsFinite(bb)) { LogBadBoundsOnce(pr); return false; }
            if (havePlanes && !GeometryUtility.TestPlanesAABB(frustumPlanes, bb)) return false;
            return true;
        }

        static void AuditParticles(Camera cam, int camMask, bool havePlanes, ref int mainBatches, ref int mainSetPass)
        {
            if (cachedParticleRenderers == null) return;
            for (int i = 0; i < cachedParticleRenderers.Length; i++)
            {
                var pr = cachedParticleRenderers[i];
                if (!ParticleDrew(pr, cam, camMask, havePlanes)) continue;
                int owner = OWNER_RUNTIME;
                ownerBatchN[owner]++;
                mainBatches++;
                int key = (cachedParticleKey != null && i < cachedParticleKey.Length) ? cachedParticleKey[i] : 0;
                VoteKey(gMainKey, gMainVote, ref gMainN, key, owner);
                NoteDump(owner, 3, -(i + 1));
            }
            AssignVotes(gMainVote, gMainN, ownerMatN);
            mainSetPass = 0;
            for (int o = 0; o < 4; o++)
            {
                mainSetPass += ownerMatN[o];
                ownerTotalN[o] = ownerMatN[o];
            }
        }

        static int MeasurePipe(ProfilerRecorder rec, bool settingOn)
        {
            if (rec.Valid) return MarkerRan(rec) ? 1 : 0;
            return settingOn ? 1 : 0;
        }

        static void AuditPipeline(Camera cam)
        {
            pipeCopyDepth = 0; pipeCopyColor = 0; pipeSkybox = 0; pipePost = 0; pipeUi = 0; pipeFinalBlit = 0; pipeDepthNormals = 0;
            bool depthOn = cachedDepthPassOn;
            bool opaqueOn = cachedOpaquePassOn;
            bool postOn = cachedPostOn;
            bool skyOn = cam != null && cam.clearFlags == CameraClearFlags.Skybox;
            bool blitOn = cam != null && (cam.targetTexture != null || cam.enabled);
            if (cam != null)
            {
                var acd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                if (acd != null)
                {
                    if (acd.requiresDepthOption == UnityEngine.Rendering.Universal.CameraOverrideOption.On) depthOn = true;
                    else if (acd.requiresDepthOption == UnityEngine.Rendering.Universal.CameraOverrideOption.Off) depthOn = false;
                    if (acd.requiresColorOption == UnityEngine.Rendering.Universal.CameraOverrideOption.On) opaqueOn = true;
                    else if (acd.requiresColorOption == UnityEngine.Rendering.Universal.CameraOverrideOption.Off) opaqueOn = false;
                    postOn = acd.renderPostProcessing;
                }
            }
            pipeCopyDepth = MeasurePipe(recCopyDepth, depthOn);
            pipeCopyColor = MeasurePipe(recCopyColor, opaqueOn);
            pipeSkybox = MeasurePipe(recSkybox, skyOn);
            pipePost = MeasurePipe(recPost, postOn);
            pipeDepthNormals = MeasurePipe(recDepthNormals, depthOn);
            if (recUi.Valid) pipeUi = MarkerRan(recUi) ? cachedUiSetPass : 0;
            else pipeUi = cachedUiSetPass;
            pipeFinalBlit = MeasurePipe(recFinalBlit, blitOn && cam != null && cam.targetTexture != null);
            pipelineSetPass = pipeCopyDepth + pipeCopyColor + pipeSkybox + pipePost + pipeUi + pipeFinalBlit + pipeDepthNormals;
        }

        static void ReconcileSetPass(long engineSetPass)
        {
            ownerSumN = 0;
            for (int o = 0; o < 4; o++) ownerSumN += ownerMatN[o] + ownerShadowMatN[o];
            ownerSumN += colinReflSetPass;
            colinBudgetN = ownerMatN[OWNER_ENV] + colinReflSetPass;
            noraBudgetN = ownerMatN[OWNER_BOAT] + ownerShadowMatN[OWNER_BOAT];
            hollyBudgetN = ownerMatN[OWNER_SKIER] + ownerShadowMatN[OWNER_SKIER];
            runtimeBudgetN = ownerMatN[OWNER_RUNTIME] + ownerShadowMatN[OWNER_RUNTIME];
            // Owner split: owner sum vs engine SetPass, both excluding pipeline, within 5%.
            // Hard gate: engine SetPass + pipeline <= 76. Pipeline is Diego's bucket, cap 8.
            reconSumN = ownerSumN;
            reconEngineSetPass = (int)engineSetPass;
            frameSetPassTotal = (int)engineSetPass + pipelineSetPass;
            budgetPass = colinBudgetN <= 49 && noraBudgetN <= 8 && hollyBudgetN <= 4 &&
                         runtimeBudgetN <= 7 && pipelineSetPass <= 8 && engineSetPass > 0 && frameSetPassTotal <= 76;
            if (engineSetPass <= 0)
            {
                reconDeltaPct = 100f;
                reconVerified = false;
                return;
            }
            float delta = reconSumN - engineSetPass;
            if (delta < 0f) delta = -delta;
            reconDeltaPct = (delta * 100f) / engineSetPass;
            reconVerified = reconDeltaPct <= 5f;
        }

        static void BeginLakeAgg(string sceneName, double nowS)
        {
            currentLakeLoadedAtS = nowS;
            cachedLakeName = sceneName ?? "";
            currentLakeAgg = new LakeAgg { name = cachedLakeName, loadTimeS = nowS };
            lakeAggs.Add(currentLakeAgg);
            jumpRetryT = 0f;
            benchRamp = null;
            RefreshSceneCaches();
        }

        static bool ShaderIsError(Shader sh)
        {
            if (sh == null) return true;
            if (!sh.isSupported) return true;
            string n = sh.name;
            return n != null && n.IndexOf("InternalErrorShader", StringComparison.Ordinal) >= 0;
        }

        static void AppendIntegritySample(string[] dst, ref int n, Renderer r, int slot)
        {
            if (n >= dst.Length || r == null) return;
            int p = 0;
            Transform t = r.transform;
            int depth = 0;
            while (t != null && depth < 24) { depth++; t = t.parent; }
            for (int d = depth - 1; d >= 0 && p < integrityPathBuf.Length; d--)
            {
                Transform cur = r.transform;
                for (int u = 0; u < d; u++) cur = cur.parent;
                if (p > 0 && p < integrityPathBuf.Length) integrityPathBuf[p++] = '/';
                string nm = cur.name;
                for (int c = 0; c < nm.Length && p < integrityPathBuf.Length; c++) integrityPathBuf[p++] = nm[c];
            }
            if (p < integrityPathBuf.Length) integrityPathBuf[p++] = '[';
            if (slot >= 10 && p < integrityPathBuf.Length) integrityPathBuf[p++] = (char)('0' + (slot / 10) % 10);
            if (p < integrityPathBuf.Length) integrityPathBuf[p++] = (char)('0' + slot % 10);
            if (p < integrityPathBuf.Length) integrityPathBuf[p++] = ']';
            dst[n++] = new string(integrityPathBuf, 0, p);
        }

        static void ScanMaterialIntegrity(LakeAgg agg)
        {
            if (agg == null || agg.integrityDone) return;
            agg.integrityDone = true;
            agg.errorShaderActive = 0; agg.errorShaderInactive = 0;
            agg.nullMaterialActive = 0; agg.nullMaterialInactive = 0;
            agg.errorShaderSampleN = 0; agg.nullMaterialSampleN = 0;
            integrityRendList.Clear();
            var found = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                var r = found[i];
                if (r == null) continue;
                bool active = r.gameObject.activeInHierarchy && r.enabled;
                matList.Clear();
                r.GetSharedMaterials(matList);
                for (int s = 0; s < matList.Count; s++)
                {
                    var mat = matList[s];
                    if (mat == null)
                    {
                        if (active) agg.nullMaterialActive++; else agg.nullMaterialInactive++;
                        AppendIntegritySample(agg.nullMaterialSamples, ref agg.nullMaterialSampleN, r, s);
                    }
                    else if (ShaderIsError(mat.shader))
                    {
                        if (active) agg.errorShaderActive++; else agg.errorShaderInactive++;
                        AppendIntegritySample(agg.errorShaderSamples, ref agg.errorShaderSampleN, r, s);
                    }
                }
            }
            if (agg.errorShaderActive > 0 || agg.nullMaterialActive > 0) materialIntegrityGatePass = false;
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

        static string LakeIdOf(SkiViewGame game)
        {
            if (game != null && !string.IsNullOrEmpty(game.lakeId)) return game.lakeId;
            string n = cachedLakeName;
            if (string.IsNullOrEmpty(n)) n = SceneManager.GetActiveScene().name;
            if (n == "SkiViewLake") return "skiview";
            const string pfx = "SkiViewLake_";
            if (n.StartsWith(pfx, StringComparison.Ordinal)) return n.Substring(pfx.Length);
            return n;
        }

        static int JumpDirForLake(string id)
        {
            if (id == "saguaro") return -1;
            if (id == "heronmarsh" || id == "tallpine" || id == "harrowpond" || id == "marrowind" ||
                id == "gulfwind" || id == "saltwhite") return -1;
            return 1;
        }

        static float RampFromSlalom(string id)
        {
            if (id == "saguaro") return 19.92732f;
            if (id == "saltwhite") return 22.0f;
            if (id == "harrowpond") return 21.02818f;
            if (id == "tallpine") return 20.04642f;
            if (id == "marrowind") return 19.96325f;
            if (id == "gulfwind") return 14.97387f;
            if (id == "heronmarsh") return 6.2733f;
            return 18.5f;
        }

        static bool TryVenueRamp(string id, out Vector3 lip, out Vector3 fwd, out int jumpDir)
        {
            lip = Vector3.zero; fwd = Vector3.forward; jumpDir = JumpDirForLake(id);
            if (id == "saguaro")
            {
                lip = new Vector3(20.7273f, 0f, -20.4359f);
                fwd = new Vector3(0.0384f, 0f, -0.9993f);
                jumpDir = -1;
                return true;
            }
            return false;
        }

        static void PlaceCourseRamp(SkiViewGame game, string id, out Vector3 lip, out Vector3 fwd, out int jumpDir)
        {
            jumpDir = JumpDirForLake(id);
            fwd = Vector3.forward;
            lip = Vector3.zero;
            if (game == null || game.path == null) return;
            game.jumpDir = jumpDir;
            Vector3 f = game.path.CourseFwd(jumpDir); f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            f.Normalize();
            float s = game.path.FindS(jumpDir, 55f);
            Vector3 p = game.path.Position(s);
            Vector3 tan = game.path.Tangent(s); tan.y = 0f;
            if (tan.sqrMagnitude > 1e-6f) tan.Normalize(); else tan = f;
            Vector3 side = Vector3.Cross(Vector3.up, tan);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
            side.Normalize();
            float dist = RampFromSlalom(id);
            Vector3 a = p + side * dist; a.y = 0f;
            Vector3 b = p - side * dist; b.y = 0f;
            lip = a;
            if (game.playBox != null && game.OutsidePlayBox(a) > 0.5f && game.OutsidePlayBox(b) <= 0.5f) lip = b;
            fwd = f;
        }

        static Transform SpawnBenchRamp(Vector3 lip, Vector3 fwd)
        {
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            fwd.y = 0f; fwd.Normalize();
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "JumpRamp";
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.SetPositionAndRotation(lip, Quaternion.LookRotation(fwd, Vector3.up));
            go.transform.localScale = new Vector3(4.22f, 0.12f, 6.85f);
            var rend = go.GetComponent<MeshRenderer>();
            if (rend != null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
                if (sh != null) rend.sharedMaterial = new Material(sh) { color = new Color(0.75f, 0.18f, 0.16f, 1f) };
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return go.transform;
        }

        /// <summary>
        /// Bench jump route: bind an existing JumpRamp, else spawn one on lakes whose bake left jumpRamp unset
        /// (cedarbend, villaserena, saguaro). BeginJumpRound returns immediately when jumpRamp is null.
        /// </summary>
        public static bool EnsureBenchJumpRoute(SkiViewGame game)
        {
            if (game == null) return false;
            if (game.jumpRamp != null) return true;
            var found = GameObject.Find("JumpRamp");
            if (found != null)
            {
                game.jumpRamp = found.transform;
                return true;
            }
            string id = LakeIdOf(game);
            Vector3 lip, fwd; int jumpDir;
            if (!TryVenueRamp(id, out lip, out fwd, out jumpDir))
                PlaceCourseRamp(game, id, out lip, out fwd, out jumpDir);
            game.jumpDir = jumpDir;
            if (game.rampHeight < 0.5f) game.rampHeight = 1.65f;
            if (game.rampLenOut < 1f) game.rampLenOut = 6.85f;
            if (game.rampWidth < 1f) game.rampWidth = 4.22f;
            benchRamp = SpawnBenchRamp(lip, fwd);
            game.jumpRamp = benchRamp;
            LogEvent("bench_ramp_spawn", "lake=" + id + ";jumpDir=" + jumpDir);
            return game.jumpRamp != null;
        }

        static void StartBenchJump(SkiViewGame game)
        {
            DismissTitleIfOpen();
            game.autopilot = true;
            EnsureBenchJumpRoute(game);
            jumpRetryT = 0f;
            game.BeginJumpRound();
            if (currentLakeAgg != null && game.mode == SkiViewGame.Mode.Jump) currentLakeAgg.jumpEngaged = true;
            LogEvent("jump_start", "lake=" + LakeIdOf(game) + ";ramp=" + (game.jumpRamp != null ? 1 : 0) + ";mode=" + ModeName(game.mode));
        }

        static string ModeName(SkiViewGame.Mode mode)
        {
            int i = (int)mode;
            if (i >= 0 && i < ModeNames.Length) return ModeNames[i];
            return "Unknown";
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
            string sTmp;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewSoakS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fSoak) && fSoak >= 0f) soakDurationS = fSoak;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewIdleS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fIdle) && fIdle >= 0f) idleDurationS = fIdle;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewSlalomS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fSlal) && fSlal >= 0f) slalomDurationS = fSlal;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewTrickS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fTrk) && fTrk >= 0f) trickDurationS = fTrk;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewJumpS")) && float.TryParse(sTmp, NumberStyles.Float, CultureInfo.InvariantCulture, out float fJmp) && fJmp >= 0f) jumpDurationS = fJmp;
            if (!string.IsNullOrEmpty(sTmp = GetCliArg("-skiviewLakes")) && int.TryParse(sTmp, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iLakes) && iLakes > 0) benchMaxLakes = Mathf.Clamp(iLakes, 1, All13LakeScenes.Length);
            if (HasCliFlag("-skiviewCapture60")) captureFramerate60 = true;
            auditDisabled = HasCliFlag("-skiviewNoAudit");
            auditDumpHeaderWritten = false;
            for (int i = 0; i < dumpSample.Length; i++) dumpSample[i] = int.MinValue;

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
            for (int i = 0; i < DUMP_MODES; i++)
            {
                sessionModeAggs[i].frameSetPassTotal.Clear();
                sessionModeAggs[i].pipelineSamples.Clear();
                sessionModeAggs[i].maxFrameSetPassTotal = 0;
                sessionModeAggs[i].maxPipelineSetPass = 0;
                sessionModeAggs[i].maxColinSetPass = 0;
                sessionModeAggs[i].maxNoraSetPass = 0;
                sessionModeAggs[i].maxHollySetPass = 0;
                sessionModeAggs[i].maxRuntimeOwnerSetPass = 0;
            }
            materialIntegrityGatePass = true;
            lastFtSamples = 0;
            lastCpuRenderSrc = lastGpuSrc = SRC_NONE;
            lastCpuMainSrc = MAIN_SRC_NONE;
            lastSubmitSrc = SUB_SRC_NONE;
            gpuMissingFrames = renderMissingFrames = 0;
            gpuValidSamples = 0;
            submitValidSamples = 0;
            batchModeTimingUnavailable = Application.isBatchMode;

            recTris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            recVerts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            recBatches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            recSetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            recGc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            recShadowCasters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            recCpuMainFt = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Main Thread Frame Time", TIMING_CAP);
            recCpuRenderFt = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Render Thread Frame Time", TIMING_CAP);
            recGpuFt = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time", TIMING_CAP);
            recMainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", TIMING_CAP);
            recRenderThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", TIMING_CAP, MarkerOpts);
            recGfxProcess = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Gfx.ProcessCommands", TIMING_CAP, MarkerOpts);
            recGfxWaitPresent = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Gfx.WaitForPresent", TIMING_CAP, MarkerOpts);
            recGfxWaitPresentOnGfx = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Gfx.WaitForPresentOnGfxThread", TIMING_CAP, MarkerOpts);
            recGfxPresent = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Gfx.PresentFrame", TIMING_CAP, MarkerOpts);
            recUrpRender = ProfilerRecorder.StartNew(ProfilerCategory.Render, "UniversalRenderPipeline.RenderSingleCamera", TIMING_CAP, MarkerOpts);
            recUrpRenderInl = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Inl_UniversalRenderPipeline.RenderSingleCameraInternal", TIMING_CAP, MarkerOpts);
            recCameraRender = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Camera.Render", TIMING_CAP, MarkerOpts);
            recPlayerLoop = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "PlayerLoop", TIMING_CAP, MarkerOpts);
            recRenderCameraStack = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Inl_RenderCameraStack", TIMING_CAP, MarkerOpts);
            recDoRenderLoop = ProfilerRecorder.StartNew(ProfilerCategory.Render, "RenderPipelineManager.DoRenderLoop_Internal", TIMING_CAP, MarkerOpts);
            recCopyDepth = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CopyDepth", TIMING_CAP, MarkerOpts);
            recCopyColor = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CopyColor", TIMING_CAP, MarkerOpts);
            recSkybox = ProfilerRecorder.StartNew(ProfilerCategory.Render, "DrawSkybox", TIMING_CAP, MarkerOpts);
            recPost = ProfilerRecorder.StartNew(ProfilerCategory.Render, "UberPostProcess", TIMING_CAP, MarkerOpts);
            recUi = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Canvas.RenderOverlays", TIMING_CAP, MarkerOpts);
            recFinalBlit = ProfilerRecorder.StartNew(ProfilerCategory.Render, "FinalBlit", TIMING_CAP, MarkerOpts);
            recDepthNormals = ProfilerRecorder.StartNew(ProfilerCategory.Render, "DepthNormalsPrepass", TIMING_CAP, MarkerOpts);

            FrameTimingManager.CaptureFrameTimings();

            framesW = new StreamWriter(Path.Combine(outDir, $"{prefix}_{sessionId}_frames.csv"), false, Encoding.UTF8);
            // Log header: owner sum reconciles to engine SetPass within 5%, both excluding pipeline.
            // Hard gate is frame_setpass_total = engine SetPass + pipeline, <= 76.
            // Pipeline is Diego's column, cap 8. Owner caps: Colin 49, Nora 8, Holly 4, Runtime 7.
            // -skiviewNoAudit writes frame_setpass_total -1 because pipeline is unknown.
            framesW.WriteLine("frame,t_s,dt_ms,cpu_main_ms,cpu_render_ms,gpu_ms,tris,verts,batches,setpass,tex_mb,unity_mb,gc_b,shadow_casters,realtime_lights,transparent_draws,particles_spray,particles_wake,particles_total,particles_systems,particles_max_screen,overdraw_est,lake,mode,phase,engine_batches,engine_setpass,main_batches,main_setpass,shadow_batches,shadow_setpass,refl_batches,refl_setpass,env_setpass,boat_setpass,skier_setpass,runtime_setpass,env_shadow_setpass,boat_shadow_setpass,skier_shadow_setpass,runtime_shadow_setpass,env_batches,boat_batches,skier_batches,runtime_batches,ft_samples,cpu_render_src,gpu_src,cpu_main_src,render_submit_ms,render_submit_src,owner_sum,pipeline_setpass,recon_sum,setpass_delta_pct,setpass_recon,material_clone_count,colin_main,colin_refl,colin_shadow,colin_total,colin_cap,nora_total,nora_cap,holly_total,holly_cap,runtime_total,runtime_cap,pipeline_cap,engine_gate,budget_recon,pipe_CopyDepth,pipe_CopyColor,pipe_DrawSkybox,pipe_UberPost,pipe_UI,pipe_FinalBlit,pipe_DepthNormals,recon_basis,frame_setpass_total,frame_setpass_gate,pipeline_gate");

            eventsW = new StreamWriter(Path.Combine(outDir, $"{prefix}_{sessionId}_events.csv"), false, Encoding.UTF8);
            eventsW.WriteLine("frame,t_s,event,detail");

            InitJointWriter(game);
            string initScene = SceneManager.GetActiveScene().name;
            LogEvent("session_start", "seed=" + BENCH_SEED + ";capture60=" + (captureFramerate60 ? 1 : 0) + ";scene=" + initScene + ";rt=" + BENCH_RT_W + "x" + BENCH_RT_H + ";ft=" + (FrameTimingManager.IsFeatureEnabled() ? 1 : 0) + ";batchmode=" + (batchModeTimingUnavailable ? 1 : 0) + ";audit=" + (auditDisabled ? 0 : 1) + ";recon=owners_vs_engine;hard_gate=engine_plus_pipeline_le_76;pipeline_cap=8;pipeline_owner=Diego");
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
            benchRamp = null;
            jumpRetryT = 0f;
            double nowS = Time.realtimeSinceStartupAsDouble - startTime;
            LogEvent("scene_loaded", scene.name);
            AppendAuditModeDump(false);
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
            jumpRetryT = 0f;
            captureFramerate60 = fixed60;
            UnityEngine.Random.InitState(BENCH_SEED);
            if (captureFramerate60) Time.captureFramerate = 60;
            EnsureBenchRt();
            if (game != null) { game.autopilot = true; game.timeScale = 1f; }
            LogEvent("bench_start", "seed=" + BENCH_SEED + ";capture60=" + (captureFramerate60 ? 1 : 0) + ";soak_s=" + soakDurationS.ToString("F0", CultureInfo.InvariantCulture) + ";lakes=" + benchMaxLakes);
        }

        public static void StopBench()
        {
            if (!benchActive) return;
            benchActive = false;
            benchCompleted = true;
            if (captureFramerate60) Time.captureFramerate = 0;
            LogEvent("bench_stop", "frames=" + frameIndex);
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
            eventsW.Write(frameIndex);
            eventsW.Write(',');
            eventsW.Write(t.ToString("F4", CultureInfo.InvariantCulture));
            eventsW.Write(',');
            eventsW.Write(evt);
            eventsW.Write(',');
            if (!string.IsNullOrEmpty(detail)) eventsW.Write(detail.Replace(",", ";"));
            eventsW.Write('\n');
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

        static double RecMs(ProfilerRecorder rec)
        {
            if (!rec.Valid) return 0.0;
            long v = rec.LastValue;
            if (v <= 0 && rec.Count > 0) v = rec.CurrentValue;
            return v > 0 ? v * NS_TO_MS : 0.0;
        }

        static bool TryRecMs(ProfilerRecorder rec, out double ms)
        {
            ms = RecMs(rec);
            return ms > 0.0;
        }

        static string SrcName(string[] names, int src)
        {
            if (src >= 0 && src < names.Length) return names[src];
            return "none";
        }

        static void SampleSubmit(out double submitMs, out int submitSrc)
        {
            submitMs = TIMING_MISSING;
            submitSrc = SUB_SRC_NONE;
            if (TryRecMs(recRenderCameraStack, out submitMs)) submitSrc = SUB_SRC_CAMERA_STACK;
            else if (TryRecMs(recDoRenderLoop, out submitMs)) submitSrc = SUB_SRC_DO_RENDER_LOOP;
            else if (TryRecMs(recPlayerLoop, out submitMs)) submitSrc = SUB_SRC_PLAYERLOOP;
            else { submitMs = TIMING_MISSING; submitSrc = SUB_SRC_NONE; }
        }

        static void SampleTimings(out double cpuMain, out double cpuRender, out double gpuMs,
            out int cpuRenderSrc, out int gpuSrc, out int cpuMainSrc, out double submitMs, out int submitSrc)
        {
            // Capture every frame; GetLatestTimings returns lagged completed frames (typically 4).
            FrameTimingManager.CaptureFrameTimings();
            uint n = FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);
            lastFtSamples = n;

            cpuMain = 0.0;
            cpuMainSrc = MAIN_SRC_NONE;
            cpuRender = TIMING_MISSING;
            gpuMs = TIMING_MISSING;
            cpuRenderSrc = SRC_NONE;
            gpuSrc = SRC_NONE;
            SampleSubmit(out submitMs, out submitSrc);

            // Batchmode editor cannot provide GPU / render-thread timings. Mark them unavailable
            // instead of logging a silent zero. Player and iOS Metal builds keep the FTM path.
            if (batchModeTimingUnavailable)
            {
                if (TryRecMs(recMainThread, out cpuMain)) cpuMainSrc = MAIN_SRC_THREAD;
                else
                {
                    cpuMain = Time.unscaledDeltaTime * 1000.0;
                    cpuMainSrc = MAIN_SRC_DT;
                }
                cpuRender = TIMING_MISSING;
                gpuMs = TIMING_MISSING;
                cpuRenderSrc = SRC_UNAVAILABLE_BATCHMODE;
                gpuSrc = SRC_UNAVAILABLE_BATCHMODE;
            }
            else
            {
                // Use the newest lagged sample only. Do not walk older frames or carry a previous value forward.
                if (n > 0)
                {
                    if (timings[0].cpuMainThreadFrameTime > 0.0)
                    {
                        cpuMain = timings[0].cpuMainThreadFrameTime;
                        cpuMainSrc = MAIN_SRC_FTM;
                    }
                    if (timings[0].cpuRenderThreadFrameTime > 0.0)
                    {
                        cpuRender = timings[0].cpuRenderThreadFrameTime;
                        cpuRenderSrc = SRC_FTM;
                    }
                    if (timings[0].gpuFrameTime > 0.0)
                    {
                        gpuMs = timings[0].gpuFrameTime;
                        gpuSrc = SRC_FTM;
                    }
                }

                if (cpuMain <= 0.0 && TryRecMs(recMainThread, out cpuMain)) cpuMainSrc = MAIN_SRC_THREAD;
                if (cpuMain <= 0.0 && TryRecMs(recCpuMainFt, out cpuMain)) cpuMainSrc = MAIN_SRC_FT;
                if (cpuMain <= 0.0)
                {
                    cpuMain = Time.unscaledDeltaTime * 1000.0;
                    cpuMainSrc = MAIN_SRC_DT;
                }

                if (cpuRender <= 0.0)
                {
                    if (TryRecMs(recCpuRenderFt, out cpuRender)) cpuRenderSrc = SRC_CPU_RENDER_FT;
                    else if (TryRecMs(recRenderThread, out cpuRender)) cpuRenderSrc = SRC_RENDER_THREAD;
                    else if (TryRecMs(recGfxProcess, out cpuRender)) cpuRenderSrc = SRC_GFX_PROCESS;
                    else if (TryRecMs(recGfxWaitPresent, out cpuRender) || TryRecMs(recGfxWaitPresentOnGfx, out cpuRender))
                        cpuRenderSrc = SRC_GFX_WAIT_PRESENT;
                    else if (TryRecMs(recGfxPresent, out cpuRender)) cpuRenderSrc = SRC_GFX_PRESENT;
                    else if (TryRecMs(recUrpRender, out cpuRender) || TryRecMs(recUrpRenderInl, out cpuRender))
                        cpuRenderSrc = SRC_URP;
                    else if (TryRecMs(recCameraRender, out cpuRender)) cpuRenderSrc = SRC_CAMERA_RENDER;
                    else { cpuRender = TIMING_MISSING; cpuRenderSrc = SRC_NONE; }
                }

                if (gpuMs <= 0.0)
                {
                    if (TryRecMs(recGpuFt, out gpuMs)) gpuSrc = SRC_GPU_REC;
                    else { gpuMs = TIMING_MISSING; gpuSrc = SRC_NONE; }
                }
            }

            if (cpuRenderSrc != lastCpuRenderSrc)
            {
                LogEvent("cpu_render_src", "src=" + SrcName(GpuSrcNames, cpuRenderSrc) + ";ft_samples=" + lastFtSamples);
                lastCpuRenderSrc = cpuRenderSrc;
            }
            if (gpuSrc != lastGpuSrc)
            {
                LogEvent("gpu_src", "src=" + SrcName(GpuSrcNames, gpuSrc) + ";ft_samples=" + lastFtSamples);
                lastGpuSrc = gpuSrc;
            }
            if (cpuMainSrc != lastCpuMainSrc)
            {
                LogEvent("cpu_main_src", "src=" + SrcName(MainSrcNames, cpuMainSrc));
                lastCpuMainSrc = cpuMainSrc;
            }
            if (submitSrc != lastSubmitSrc)
            {
                LogEvent("render_submit_src", "src=" + SrcName(SubmitSrcNames, submitSrc));
                lastSubmitSrc = submitSrc;
            }

            if (cpuRender <= 0.0) renderMissingFrames++;
            if (gpuMs <= 0.0) gpuMissingFrames++;
        }

        static void LClear() { lp = 0; }
        static void LChar(char c) { if (lp < lineBuf.Length) lineBuf[lp++] = c; }
        static void LStr(string s)
        {
            if (s == null) return;
            for (int i = 0; i < s.Length && lp < lineBuf.Length; i++) lineBuf[lp++] = s[i];
        }
        static void LInt(long v)
        {
            if (v < 0) { LChar('-'); v = -v; }
            if (v == 0) { LChar('0'); return; }
            int start = lp;
            while (v > 0 && lp < lineBuf.Length) { lineBuf[lp++] = (char)('0' + (v % 10)); v /= 10; }
            int a = start, b = lp - 1;
            while (a < b) { char tmp = lineBuf[a]; lineBuf[a] = lineBuf[b]; lineBuf[b] = tmp; a++; b--; }
        }
        static void LFixed(double v, int decimals)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) { LChar('0'); return; }
            if (v < 0) { LChar('-'); v = -v; }
            double scale = 1.0;
            for (int i = 0; i < decimals; i++) scale *= 10.0;
            long scaled = (long)Math.Round(v * scale);
            long ip = scaled / (long)scale;
            long fp = scaled % (long)scale;
            LInt(ip);
            if (decimals <= 0) return;
            LChar('.');
            long div = (long)scale / 10;
            for (int i = 0; i < decimals; i++)
            {
                LChar((char)('0' + (fp / div) % 10));
                div /= 10;
            }
        }
        static void LComma() { LChar(','); }

        static void WriteFrameLine(
            double tS, double dtMs, double cpuMain, double cpuRender, double gpuMs,
            long tris, long verts, long batches, long setPass, double texMb, double unityMb, long gcB,
            int shadowCasters, int pSpray, int pWake, int pTotal, int pSys, float pMaxScr, float overdrawEst,
            string modeStr, long engineBatches, long engineSetPass,
            int mainBatches, int mainSetPass, int shadowBatches, int shadowSetPass, int reflBatches, int reflSetPass,
            uint ftSamples, int cpuRenderSrc, int gpuSrc, int cpuMainSrc, double submitMs, int submitSrc)
        {
            if (framesW == null) return;
            LClear();
            LInt(frameIndex); LComma();
            LFixed(tS, 4); LComma();
            LFixed(dtMs, 3); LComma();
            LFixed(cpuMain, 3); LComma();
            LFixed(cpuRender, 3); LComma();
            LFixed(gpuMs, 3); LComma();
            LInt(tris); LComma();
            LInt(verts); LComma();
            LInt(batches); LComma();
            LInt(setPass); LComma();
            LFixed(texMb, 2); LComma();
            LFixed(unityMb, 2); LComma();
            LInt(gcB); LComma();
            LInt(shadowCasters); LComma();
            LInt(cachedRealtimeLights); LComma();
            LInt(cachedTransparentDraws); LComma();
            LInt(pSpray); LComma();
            LInt(pWake); LComma();
            LInt(pTotal); LComma();
            LInt(pSys); LComma();
            LFixed(pMaxScr, 3); LComma();
            LFixed(overdrawEst, 2); LComma();
            LStr(cachedLakeName); LComma();
            LStr(modeStr); LComma();
            LInt(benchPhase); LComma();
            LInt(engineBatches); LComma();
            LInt(engineSetPass); LComma();
            LInt(mainBatches); LComma();
            LInt(mainSetPass); LComma();
            LInt(shadowBatches); LComma();
            LInt(shadowSetPass); LComma();
            LInt(reflBatches); LComma();
            LInt(reflSetPass); LComma();
            LInt(ownerTotalN[OWNER_ENV]); LComma();
            LInt(ownerTotalN[OWNER_BOAT]); LComma();
            LInt(ownerTotalN[OWNER_SKIER]); LComma();
            LInt(ownerTotalN[OWNER_RUNTIME]); LComma();
            LInt(ownerShadowMatN[OWNER_ENV]); LComma();
            LInt(ownerShadowMatN[OWNER_BOAT]); LComma();
            LInt(ownerShadowMatN[OWNER_SKIER]); LComma();
            LInt(ownerShadowMatN[OWNER_RUNTIME]); LComma();
            LInt(ownerBatchN[OWNER_ENV]); LComma();
            LInt(ownerBatchN[OWNER_BOAT]); LComma();
            LInt(ownerBatchN[OWNER_SKIER]); LComma();
            LInt(ownerBatchN[OWNER_RUNTIME]); LComma();
            LInt(ftSamples); LComma();
            LStr(SrcName(GpuSrcNames, cpuRenderSrc)); LComma();
            LStr(SrcName(GpuSrcNames, gpuSrc)); LComma();
            LStr(SrcName(MainSrcNames, cpuMainSrc)); LComma();
            LFixed(submitMs, 3); LComma();
            LStr(SrcName(SubmitSrcNames, submitSrc)); LComma();
            LInt(ownerSumN); LComma();
            LInt(pipelineSetPass); LComma();
            LInt(reconSumN); LComma();
            LFixed(reconDeltaPct, 2); LComma();
            LStr(auditDisabled ? "SKIPPED" : (reconVerified ? "VERIFIED" : "UNVERIFIED")); LComma();
            LInt(cachedCloneDrawN); LComma();
            LInt(ownerMatN[OWNER_ENV]); LComma();
            LInt(colinReflSetPass); LComma();
            LInt(ownerShadowMatN[OWNER_ENV]); LComma();
            LInt(colinBudgetN); LComma();
            LInt(49); LComma();
            LInt(noraBudgetN); LComma();
            LInt(8); LComma();
            LInt(hollyBudgetN); LComma();
            LInt(4); LComma();
            LInt(runtimeBudgetN); LComma();
            LInt(7); LComma();
            LInt(8); LComma();
            LInt(76); LComma();
            LStr(auditDisabled ? "NOT_MEASURED" : (budgetPass ? "PASS" : "FAIL")); LComma();
            LInt(pipeCopyDepth); LComma();
            LInt(pipeCopyColor); LComma();
            LInt(pipeSkybox); LComma();
            LInt(pipePost); LComma();
            LInt(pipeUi); LComma();
            LInt(pipeFinalBlit); LComma();
            LInt(pipeDepthNormals); LComma();
            LStr(auditDisabled ? "audit_off" : "owners_vs_engine_excluding_pipeline;hard_gate_engine_plus_pipeline_le_76;pipeline_cap_8_diego"); LComma();
            LInt(frameSetPassTotal); LComma();
            LStr(FrameSetPassGateName()); LComma();
            LStr(PipelineGateName());
            framesW.WriteLine(lineBuf, 0, lp);
            if ((frameIndex & 31) == 0) framesW.Flush();
        }

        public static void Tick(SkiViewGame game)
        {
            if (game == null) return;
#if UNITY_EDITOR
            if (IsGpuPassRequested())
            {
                TickGpuPass(game);
                return;
            }
#endif
            if (benchCompleted || !IsRuntimeEnabled()) return;
            EnsureInit(game);
            if (!initialized) return;

            if (mixamoBones == null || mixamoBones.Length == 0)
            {
                if (game.rig != null) InitJointWriter(game);
            }

            if (benchActive && !sceneLoading) TickBench(game);
            if (!initialized) return;

#if UNITY_EDITOR
            // Bind the bench camera to an offscreen 2868x1320 RT. Do not call cam.Render() here:
            // Tick runs in Update, and an extra Render plus the player-loop camera pass double-counts batches/SetPass.
            if (benchActive && game.cam != null)
            {
                EnsureBenchRt();
                if (benchRt != null && game.cam.targetTexture != benchRt) game.cam.targetTexture = benchRt;
            }
#endif

            if (--counterRefreshCountdown <= 0) RefreshSceneCaches();

            SampleTimings(out double cpuMain, out double cpuRender, out double gpuMs, out int cpuRenderSrc, out int gpuSrc,
                out int cpuMainSrc, out double submitMs, out int submitSrc);
            double dtMs = Time.unscaledDeltaTime * 1000.0;
            double tS = captureFramerate60 ? (frameIndex / 60.0) : (Time.realtimeSinceStartupAsDouble - startTime);

            long tris = recTris.Valid ? recTris.LastValue : 0;
            long verts = recVerts.Valid ? recVerts.LastValue : 0;
            long engineBatches = recBatches.Valid ? recBatches.LastValue : 0;
            long engineSetPass = recSetPass.Valid ? recSetPass.LastValue : 0;
#if UNITY_EDITOR
            if (UnityStats.batches > 0) engineBatches = UnityStats.batches;
            if (UnityStats.setPassCalls > 0) engineSetPass = UnityStats.setPassCalls;
            if (tris <= 0 && UnityStats.triangles > 0) tris = UnityStats.triangles;
#endif
            long gcB = recGc.Valid ? recGc.LastValue : 0;
            int shadowCasters = recShadowCasters.Valid ? (int)recShadowCasters.LastValue : cachedShadowCastersFallback;
            double texMb = Texture.currentTextureMemory / (1024.0 * 1024.0);
            double unityMb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024.0 * 1024.0);

            dumpModeIdx = benchPhase == 0 ? 0 : (1 + (int)game.mode);
            if (dumpModeIdx < 0 || dumpModeIdx >= DUMP_MODES) dumpModeIdx = 0;

            int mainBatches, mainSetPass, shadowBatches, shadowSetPass, reflBatches, reflSetPass;
            if (auditDisabled)
            {
                mainBatches = -1; mainSetPass = -1; shadowBatches = -1; shadowSetPass = -1; reflBatches = -1; reflSetPass = -1;
                ClearAuditMinusOne();
                reconEngineSetPass = (int)engineSetPass;
            }
            else
            {
                AuditDraws(game.cam, out mainBatches, out mainSetPass, out shadowBatches, out shadowSetPass, out reflBatches, out reflSetPass);
                ReconcileSetPass(engineSetPass);
                RecordSetPassGates();
            }
            // Per-frame reported counts are the main-view audit. Engine totals stay in engine_* so a doubled
            // offscreen/shadow sample cannot inflate the budget columns.
            long batches = mainBatches;
            long setPass = mainSetPass;

            SampleParticles(out int pSpray, out int pWake, out int pTotal, out int pSys, out float pMaxScr);
            float overdrawEst = 1.0f + cachedTransparentDraws * 0.04f + Mathf.Min(2.5f, (pTotal / 800f) * pMaxScr * 3.0f);

            if (tris > maxTris) maxTris = tris;
            if (verts > maxVerts) maxVerts = verts;
            if (batches > maxBatches) maxBatches = batches;
            if (setPass > maxSetPass) maxSetPass = setPass;
            if (mainBatches > maxMainBatches) maxMainBatches = mainBatches;
            if (mainSetPass > maxMainSetPass) maxMainSetPass = mainSetPass;
            if (shadowBatches > maxShadowBatches) maxShadowBatches = shadowBatches;
            if (shadowSetPass > maxShadowSetPass) maxShadowSetPass = shadowSetPass;
            if (gcB > maxGcB) maxGcB = gcB;
            if (texMb > maxTexMb) maxTexMb = texMb;
            if (unityMb > maxUnityMb) maxUnityMb = unityMb;

            cpuMsSamples.Add((float)cpuMain);
            if (gpuMs > 0.0) { gpuMsSamples.Add((float)gpuMs); gpuValidSamples++; }
            if (submitMs > 0.0) { submitMsSamples.Add((float)submitMs); submitValidSamples++; }
            dtMsSamples.Add((float)dtMs);

            string modeStr = ModeName(game.mode);
            if (modeStr != lastModeStr)
            {
                if (lastModeStr != null) LogEvent("mode_change", lastModeStr + "->" + modeStr + ";lake=" + cachedLakeName + ";phase=" + benchPhase);
                else LogEvent("mode_init", modeStr + ";lake=" + cachedLakeName + ";phase=" + benchPhase);
                lastModeStr = modeStr;
            }
            if (game.mode == SkiViewGame.Mode.Jump && currentLakeAgg != null) currentLakeAgg.jumpEngaged = true;

            if (currentLakeAgg != null && !currentLakeAgg.integrityDone && (tS - currentLakeLoadedAtS) >= 1.5)
                ScanMaterialIntegrity(currentLakeAgg);

            if (currentLakeAgg != null && (tS - currentLakeLoadedAtS) >= STEADY_DROP_S)
            {
                currentLakeAgg.steadyFrames++;
                currentLakeAgg.cpuMs.Add((float)cpuMain);
                if (gpuMs > 0.0) currentLakeAgg.gpuMs.Add((float)gpuMs);
                if (tris > currentLakeAgg.maxTris) currentLakeAgg.maxTris = tris;
                if (batches > currentLakeAgg.maxBatches) currentLakeAgg.maxBatches = batches;
                if (setPass > currentLakeAgg.maxSetPass) currentLakeAgg.maxSetPass = setPass;
                if (gcB > currentLakeAgg.maxGcB) currentLakeAgg.maxGcB = gcB;
                if (mainBatches > currentLakeAgg.maxMainBatches) currentLakeAgg.maxMainBatches = mainBatches;
                if (mainSetPass > currentLakeAgg.maxMainSetPass) currentLakeAgg.maxMainSetPass = mainSetPass;
                if (shadowBatches > currentLakeAgg.maxShadowBatches) currentLakeAgg.maxShadowBatches = shadowBatches;
                if (shadowSetPass > currentLakeAgg.maxShadowSetPass) currentLakeAgg.maxShadowSetPass = shadowSetPass;
                if (ownerTotalN[OWNER_ENV] > currentLakeAgg.maxEnvSetPass) currentLakeAgg.maxEnvSetPass = ownerTotalN[OWNER_ENV];
                if (ownerTotalN[OWNER_BOAT] > currentLakeAgg.maxBoatSetPass) currentLakeAgg.maxBoatSetPass = ownerTotalN[OWNER_BOAT];
                if (ownerTotalN[OWNER_SKIER] > currentLakeAgg.maxSkierSetPass) currentLakeAgg.maxSkierSetPass = ownerTotalN[OWNER_SKIER];
                if (ownerTotalN[OWNER_RUNTIME] > currentLakeAgg.maxRuntimeSetPass) currentLakeAgg.maxRuntimeSetPass = ownerTotalN[OWNER_RUNTIME];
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

            WriteFrameLine(tS, dtMs, cpuMain, cpuRender, gpuMs, tris, verts, batches, setPass, texMb, unityMb, gcB,
                shadowCasters, pSpray, pWake, pTotal, pSys, pMaxScr, overdrawEst, modeStr, engineBatches, engineSetPass,
                mainBatches, mainSetPass, shadowBatches, shadowSetPass, reflBatches, reflSetPass,
                lastFtSamples, cpuRenderSrc, gpuSrc, cpuMainSrc, submitMs, submitSrc);

            if (jointsW != null && mixamoBones != null && mixamoBones.Length > 0)
            {
                LClear();
                LInt(frameIndex); LComma();
                LFixed(tS, 4); LComma();
                LFixed(0.0, 4);
                for (int i = 0; i < mixamoBones.Length; i++)
                {
                    var t = mixamoBones[i];
                    Vector3 p = t != null ? t.position : Vector3.zero;
                    LComma(); LFixed(p.x, 4);
                    LComma(); LFixed(p.y, 4);
                    LComma(); LFixed(p.z, 4);
                }
                jointsW.WriteLine(lineBuf, 0, lp);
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
                    LogEvent("bench_phase", "slalom_start;lake=" + cachedLakeName);
                }
                return;
            }

            DismissTitleIfOpen();
            if (game.timeScale < 0.99f) game.timeScale = 1f;
            if (benchPhase == 1 && game.mode == SkiViewGame.Mode.Turn)
                game.skipTurn = true;

            if (benchPhase == 1 && benchStageT >= slalomDurationS)
            {
                benchPhase = 2;
                benchStageT = 0f;
                LogEvent("bench_phase", "trick_start;lake=" + cachedLakeName);
                game.BeginTrickRound();
            }
            else if (benchPhase == 2 && benchStageT >= trickDurationS)
            {
                benchPhase = 3;
                benchStageT = 0f;
                LogEvent("bench_phase", "jump_start;lake=" + cachedLakeName);
                StartBenchJump(game);
            }
            else if (benchPhase == 3)
            {
                if (game.mode != SkiViewGame.Mode.Jump && benchStageT < jumpDurationS)
                {
                    jumpRetryT += dt;
                    if (jumpRetryT >= 1.0f) StartBenchJump(game);
                }
                if (benchStageT >= jumpDurationS)
                {
                    if (currentLakeAgg != null && !currentLakeAgg.jumpEngaged)
                        LogEvent("jump_missed", "lake=" + LakeIdOf(game) + ";ramp=" + (game.jumpRamp != null ? 1 : 0));
                    benchLakeIdx++;
                    if (benchLakeIdx < benchMaxLakes)
                    {
                        benchPhase = 1;
                        benchStageT = 0f;
                        string nextPath = All13LakeScenes[benchLakeIdx];
                        LogEvent("bench_next_lake", "idx=" + benchLakeIdx + ";scene=" + Path.GetFileNameWithoutExtension(nextPath));
                        LoadBenchScene(nextPath);
                    }
                    else if (soakDurationS > 0.5f)
                    {
                        benchPhase = 4;
                        benchStageT = 0f;
                        LogEvent("bench_soak_start", "target=SkiViewLake_cedarbend;duration_s=" + soakDurationS.ToString("F0", CultureInfo.InvariantCulture));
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

        static float PercentileValid(List<float> vals, float p)
        {
            if (vals == null || vals.Count == 0) return (float)TIMING_MISSING;
            return Percentile(vals, p);
        }

        static string FrameSetPassGateName()
        {
            if (auditDisabled || frameSetPassTotal < 0) return "NOT_MEASURED";
            return frameSetPassTotal <= 76 ? "PASS" : "FAIL";
        }

        static string PipelineGateName()
        {
            if (auditDisabled || pipelineSetPass < 0) return "NOT_MEASURED";
            return pipelineSetPass <= 8 ? "PASS" : "FAIL";
        }

        static void NoteModeGate(ModeSetPassAgg agg)
        {
            if (agg == null) return;
            agg.frameSetPassTotal.Add(frameSetPassTotal);
            agg.pipelineSamples.Add(pipelineSetPass);
            if (frameSetPassTotal > agg.maxFrameSetPassTotal) agg.maxFrameSetPassTotal = frameSetPassTotal;
            if (pipelineSetPass > agg.maxPipelineSetPass) agg.maxPipelineSetPass = pipelineSetPass;
            if (colinBudgetN > agg.maxColinSetPass) agg.maxColinSetPass = colinBudgetN;
            if (noraBudgetN > agg.maxNoraSetPass) agg.maxNoraSetPass = noraBudgetN;
            if (hollyBudgetN > agg.maxHollySetPass) agg.maxHollySetPass = hollyBudgetN;
            if (runtimeBudgetN > agg.maxRuntimeOwnerSetPass) agg.maxRuntimeOwnerSetPass = runtimeBudgetN;
        }

        static void RecordSetPassGates()
        {
            if (auditDisabled || frameSetPassTotal < 0) return;
            if (currentLakeAgg != null)
            {
                currentLakeAgg.frameSetPassTotal.Add(frameSetPassTotal);
                currentLakeAgg.pipelineSamples.Add(pipelineSetPass);
                if (frameSetPassTotal > currentLakeAgg.maxFrameSetPassTotal) currentLakeAgg.maxFrameSetPassTotal = frameSetPassTotal;
                if (pipelineSetPass > currentLakeAgg.maxPipelineSetPass) currentLakeAgg.maxPipelineSetPass = pipelineSetPass;
                if (colinBudgetN > currentLakeAgg.maxColinSetPass) currentLakeAgg.maxColinSetPass = colinBudgetN;
                if (noraBudgetN > currentLakeAgg.maxNoraSetPass) currentLakeAgg.maxNoraSetPass = noraBudgetN;
                if (hollyBudgetN > currentLakeAgg.maxHollySetPass) currentLakeAgg.maxHollySetPass = hollyBudgetN;
                if (runtimeBudgetN > currentLakeAgg.maxRuntimeOwnerSetPass) currentLakeAgg.maxRuntimeOwnerSetPass = runtimeBudgetN;
                if (dumpModeIdx >= 0 && dumpModeIdx < DUMP_MODES) NoteModeGate(currentLakeAgg.modes[dumpModeIdx]);
            }
            if (dumpModeIdx >= 0 && dumpModeIdx < DUMP_MODES) NoteModeGate(sessionModeAggs[dumpModeIdx]);
        }

        static bool GateSamplesFail(List<float> samples, int maxValue, int cap)
        {
            if (samples == null || samples.Count == 0) return false;
            if (maxValue > cap) return true;
            return Percentile(samples, 0.95f) > cap;
        }

        static string SessionFrameSetPassGate()
        {
            if (auditDisabled) return "NOT_MEASURED";
            bool any = false;
            for (int i = 0; i < lakeAggs.Count; i++)
            {
                var a = lakeAggs[i];
                if (a.frameSetPassTotal.Count == 0) continue;
                any = true;
                if (GateSamplesFail(a.frameSetPassTotal, a.maxFrameSetPassTotal, 76)) return "FAIL";
                for (int m = 0; m < DUMP_MODES; m++)
                {
                    var mode = a.modes[m];
                    if (mode.frameSetPassTotal.Count == 0) continue;
                    if (GateSamplesFail(mode.frameSetPassTotal, mode.maxFrameSetPassTotal, 76)) return "FAIL";
                }
            }
            for (int m = 0; m < DUMP_MODES; m++)
            {
                var mode = sessionModeAggs[m];
                if (mode.frameSetPassTotal.Count == 0) continue;
                any = true;
                if (GateSamplesFail(mode.frameSetPassTotal, mode.maxFrameSetPassTotal, 76)) return "FAIL";
            }
            return any ? "PASS" : "NOT_MEASURED";
        }

        static string SessionPipelineGate()
        {
            if (auditDisabled) return "NOT_MEASURED";
            bool any = false;
            for (int i = 0; i < lakeAggs.Count; i++)
            {
                var a = lakeAggs[i];
                if (a.pipelineSamples.Count == 0) continue;
                any = true;
                if (GateSamplesFail(a.pipelineSamples, a.maxPipelineSetPass, 8)) return "FAIL";
                for (int m = 0; m < DUMP_MODES; m++)
                {
                    var mode = a.modes[m];
                    if (mode.pipelineSamples.Count == 0) continue;
                    if (GateSamplesFail(mode.pipelineSamples, mode.maxPipelineSetPass, 8)) return "FAIL";
                }
            }
            for (int m = 0; m < DUMP_MODES; m++)
            {
                var mode = sessionModeAggs[m];
                if (mode.pipelineSamples.Count == 0) continue;
                any = true;
                if (GateSamplesFail(mode.pipelineSamples, mode.maxPipelineSetPass, 8)) return "FAIL";
            }
            return any ? "PASS" : "NOT_MEASURED";
        }

        static string SessionOwnerCapGate()
        {
            if (auditDisabled) return "NOT_MEASURED";
            bool any = false;
            for (int i = 0; i < lakeAggs.Count; i++)
            {
                var a = lakeAggs[i];
                if (a.frameSetPassTotal.Count == 0) continue;
                any = true;
                if (a.maxColinSetPass > 49 || a.maxNoraSetPass > 8 || a.maxHollySetPass > 4 || a.maxRuntimeOwnerSetPass > 7)
                    return "FAIL";
            }
            return any ? "PASS" : "NOT_MEASURED";
        }

        static void AppendGateRow(StringBuilder j, CultureInfo ci, string lake, string mode, ModeSetPassAgg agg, bool comma)
        {
            float p95 = agg.frameSetPassTotal.Count > 0 ? Percentile(agg.frameSetPassTotal, 0.95f) : -1f;
            float pipeP95 = agg.pipelineSamples.Count > 0 ? Percentile(agg.pipelineSamples, 0.95f) : -1f;
            string gate = auditDisabled || agg.frameSetPassTotal.Count == 0 ? "NOT_MEASURED" :
                (GateSamplesFail(agg.frameSetPassTotal, agg.maxFrameSetPassTotal, 76) ? "FAIL" : "PASS");
            string pipeGate = auditDisabled || agg.pipelineSamples.Count == 0 ? "NOT_MEASURED" :
                (GateSamplesFail(agg.pipelineSamples, agg.maxPipelineSetPass, 8) ? "FAIL" : "PASS");
            j.Append("    {");
            if (!string.IsNullOrEmpty(lake)) j.AppendFormat(ci, "\"lake\": \"{0}\", ", lake);
            if (!string.IsNullOrEmpty(mode)) j.AppendFormat(ci, "\"mode\": \"{0}\", ", mode);
            j.AppendFormat(ci, "\"frames\": {0}, \"frame_setpass_total_p95\": {1:F2}, \"frame_setpass_total_max\": {2}, \"frame_setpass_total_gate\": \"{3}\", ",
                agg.frameSetPassTotal.Count, p95, agg.frameSetPassTotal.Count > 0 ? agg.maxFrameSetPassTotal : -1, gate);
            j.AppendFormat(ci, "\"pipeline_p95\": {0:F2}, \"pipeline_max\": {1}, \"pipeline_gate\": \"{2}\", \"pipeline_owner\": \"Diego\", ",
                pipeP95, agg.pipelineSamples.Count > 0 ? agg.maxPipelineSetPass : -1, pipeGate);
            j.AppendFormat(ci, "\"colin_max\": {0}, \"colin_cap\": 49, \"nora_max\": {1}, \"nora_cap\": 8, \"holly_max\": {2}, \"holly_cap\": 4, \"runtime_max\": {3}, \"runtime_cap\": 7",
                agg.maxColinSetPass, agg.maxNoraSetPass, agg.maxHollySetPass, agg.maxRuntimeOwnerSetPass);
            j.Append(comma ? "},\n" : "}\n");
        }

        static void AppendSetPassGateSummary(StringBuilder j, CultureInfo ci)
        {
            j.Append("  \"frame_setpass_total_by_lake\": [\n");
            for (int i = 0; i < lakeAggs.Count; i++)
            {
                var a = lakeAggs[i];
                var row = new ModeSetPassAgg();
                row.frameSetPassTotal.AddRange(a.frameSetPassTotal);
                row.pipelineSamples.AddRange(a.pipelineSamples);
                row.maxFrameSetPassTotal = a.maxFrameSetPassTotal;
                row.maxPipelineSetPass = a.maxPipelineSetPass;
                row.maxColinSetPass = a.maxColinSetPass;
                row.maxNoraSetPass = a.maxNoraSetPass;
                row.maxHollySetPass = a.maxHollySetPass;
                row.maxRuntimeOwnerSetPass = a.maxRuntimeOwnerSetPass;
                AppendGateRow(j, ci, a.name, null, row, i + 1 < lakeAggs.Count);
            }
            j.Append("  ],\n");
            j.Append("  \"frame_setpass_total_by_mode\": [\n");
            int modeWritten = 0;
            int modeCount = 0;
            for (int m = 0; m < DUMP_MODES; m++) if (sessionModeAggs[m].frameSetPassTotal.Count > 0 || auditDisabled) modeCount++;
            for (int m = 0; m < DUMP_MODES; m++)
            {
                if (sessionModeAggs[m].frameSetPassTotal.Count == 0 && !auditDisabled) continue;
                modeWritten++;
                AppendGateRow(j, ci, null, DumpModeNames[m], sessionModeAggs[m], modeWritten < modeCount);
            }
            j.Append("  ],\n");
            j.Append("  \"frame_setpass_total_by_lake_mode\": [\n");
            int lakeModeCount = 0;
            for (int i = 0; i < lakeAggs.Count; i++)
                for (int m = 0; m < DUMP_MODES; m++)
                    if (lakeAggs[i].modes[m].frameSetPassTotal.Count > 0 || auditDisabled) lakeModeCount++;
            int lakeModeWritten = 0;
            for (int i = 0; i < lakeAggs.Count; i++)
            {
                for (int m = 0; m < DUMP_MODES; m++)
                {
                    if (lakeAggs[i].modes[m].frameSetPassTotal.Count == 0 && !auditDisabled) continue;
                    lakeModeWritten++;
                    AppendGateRow(j, ci, lakeAggs[i].name, DumpModeNames[m], lakeAggs[i].modes[m], lakeModeWritten < lakeModeCount);
                }
            }
            j.Append("  ],\n");
        }

        static void WriteSummary()
        {
            if (string.IsNullOrEmpty(outDir)) return;
            var ci = CultureInfo.InvariantCulture;
            double texGrowthMb = 0.0;
            if (lakeAggs.Count >= 2 && lakeAggs[0].steadyFrames > 0 && lakeAggs[lakeAggs.Count - 1].steadyFrames > 0)
                texGrowthMb = lakeAggs[lakeAggs.Count - 1].steadyTexMbLast - lakeAggs[0].steadyTexMbLast;

            var j = new StringBuilder(8192);
            j.Append("{\n");
            j.AppendFormat(ci, "  \"session\": \"{0}\",\n", sessionId);
            j.AppendFormat(ci, "  \"seed\": {0},\n", BENCH_SEED);
            j.AppendFormat(ci, "  \"captureFramerate60\": {0},\n", captureFramerate60 ? "true" : "false");
            j.AppendFormat(ci, "  \"frames\": {0},\n", frameIndex);
            j.AppendFormat(ci, "  \"cpu_main_p50_ms\": {0:F3},\n", Percentile(cpuMsSamples, 0.50f));
            j.AppendFormat(ci, "  \"cpu_main_p95_ms\": {0:F3},\n", Percentile(cpuMsSamples, 0.95f));
            j.AppendFormat(ci, "  \"gpu_p50_ms\": {0:F3},\n", PercentileValid(gpuMsSamples, 0.50f));
            j.AppendFormat(ci, "  \"gpu_p95_ms\": {0:F3},\n", PercentileValid(gpuMsSamples, 0.95f));
            j.AppendFormat(ci, "  \"gpu_valid_samples\": {0},\n", gpuValidSamples);
            j.AppendFormat(ci, "  \"ft_samples_last\": {0},\n", lastFtSamples);
            j.AppendFormat(ci, "  \"batchmode\": {0},\n", batchModeTimingUnavailable ? "true" : "false");
            j.AppendFormat(ci, "  \"gpu_timing\": \"{0}\",\n", batchModeTimingUnavailable ? "unavailable_batchmode" : "player_ftm");
            j.AppendFormat(ci, "  \"cpu_render_src_last\": \"{0}\",\n", SrcName(GpuSrcNames, lastCpuRenderSrc));
            j.AppendFormat(ci, "  \"gpu_src_last\": \"{0}\",\n", SrcName(GpuSrcNames, lastGpuSrc));
            j.AppendFormat(ci, "  \"cpu_main_src_last\": \"{0}\",\n", SrcName(MainSrcNames, lastCpuMainSrc));
            j.AppendFormat(ci, "  \"render_submit_src_last\": \"{0}\",\n", SrcName(SubmitSrcNames, lastSubmitSrc));
            j.AppendFormat(ci, "  \"render_submit_valid_samples\": {0},\n", submitValidSamples);
            j.AppendFormat(ci, "  \"render_submit_p50_ms\": {0:F3},\n", PercentileValid(submitMsSamples, 0.50f));
            j.AppendFormat(ci, "  \"render_submit_p95_ms\": {0:F3},\n", PercentileValid(submitMsSamples, 0.95f));
            j.AppendFormat(ci, "  \"dt_p95_ms\": {0:F3},\n", Percentile(dtMsSamples, 0.95f));
            j.AppendFormat(ci, "  \"max_tris\": {0},\n", maxTris);
            j.AppendFormat(ci, "  \"max_verts\": {0},\n", maxVerts);
            j.AppendFormat(ci, "  \"max_batches\": {0},\n", maxBatches);
            j.AppendFormat(ci, "  \"max_setpass\": {0},\n", maxSetPass);
            j.AppendFormat(ci, "  \"max_main_batches\": {0},\n", maxMainBatches);
            j.AppendFormat(ci, "  \"max_main_setpass\": {0},\n", maxMainSetPass);
            j.AppendFormat(ci, "  \"max_shadow_batches\": {0},\n", maxShadowBatches);
            j.AppendFormat(ci, "  \"max_shadow_setpass\": {0},\n", maxShadowSetPass);
            j.AppendFormat(ci, "  \"max_gc_b\": {0},\n", maxGcB);
            j.AppendFormat(ci, "  \"max_tex_mb\": {0:F2},\n", maxTexMb);
            j.AppendFormat(ci, "  \"max_unity_mb\": {0:F2},\n", maxUnityMb);
            j.AppendFormat(ci, "  \"gpu_missing_frames\": {0},\n", gpuMissingFrames);
            j.AppendFormat(ci, "  \"render_missing_frames\": {0},\n", renderMissingFrames);
            j.AppendFormat(ci, "  \"lake_to_lake_tex_growth_mb\": {0:F2},\n", texGrowthMb);
            j.Append("  \"setpass_budgets\": {\"colin\": 49, \"colin_main\": 43, \"colin_reflection\": 6, \"nora\": 8, \"holly\": 4, \"runtime\": 7, \"pipeline\": 8, \"pipeline_owner\": \"Diego\"},\n");
            j.Append("  \"setpass_gate\": {\"frame_setpass_total_max\": 76, \"owners_vs_engine_tolerance_pct\": 5, \"pipeline_cap\": 8, \"recon_basis\": \"owners_vs_engine_excluding_pipeline;hard_gate_engine_plus_pipeline_le_76;pipeline_cap_8_diego\"},\n");
            j.Append("  \"setpass_recon_rule\": \"Owner sum reconciles to engine SetPass within 5%, both excluding pipeline. Hard gate is frame_setpass_total = engine SetPass + pipeline, <= 76 for p95 and max, per lake and per mode. Pipeline is Diego's column, capped at 8. Owner caps: Colin 49, Nora 8, Holly 4, Runtime 7.\",\n");
            j.AppendFormat(ci, "  \"frame_setpass_total_gate\": \"{0}\",\n", SessionFrameSetPassGate());
            j.AppendFormat(ci, "  \"pipeline_gate\": \"{0}\",\n", SessionPipelineGate());
            j.AppendFormat(ci, "  \"owner_cap_gate\": \"{0}\",\n", SessionOwnerCapGate());
            j.AppendFormat(ci, "  \"last_owner_sum\": {0},\n", ownerSumN);
            j.AppendFormat(ci, "  \"last_pipeline_setpass\": {0},\n", pipelineSetPass);
            j.AppendFormat(ci, "  \"last_recon_sum\": {0},\n", reconSumN);
            j.AppendFormat(ci, "  \"last_engine_setpass\": {0},\n", reconEngineSetPass);
            j.AppendFormat(ci, "  \"last_setpass_delta_pct\": {0:F2},\n", reconDeltaPct);
            j.AppendFormat(ci, "  \"last_setpass_recon\": \"{0}\",\n", auditDisabled ? "SKIPPED" : (reconVerified ? "VERIFIED" : "UNVERIFIED"));
            j.AppendFormat(ci, "  \"last_budget_recon\": \"{0}\",\n", auditDisabled ? "NOT_MEASURED" : (budgetPass ? "PASS" : "FAIL"));
            j.AppendFormat(ci, "  \"last_material_clone_count\": {0},\n", cachedCloneDrawN);
            j.AppendFormat(ci, "  \"material_integrity_gate\": \"{0}\",\n", materialIntegrityGatePass ? "PASS" : "FAIL");
            j.Append("  \"material_integrity\": [\n");
            for (int i = 0; i < lakeAggs.Count; i++)
            {
                var a = lakeAggs[i];
                if (!a.integrityDone) ScanMaterialIntegrity(a);
                j.Append("    {");
                j.AppendFormat(ci, "\"lake\": \"{0}\", \"error_shader_active\": {1}, \"error_shader_inactive\": {2}, \"null_material_active\": {3}, \"null_material_inactive\": {4}, ",
                    a.name, a.errorShaderActive, a.errorShaderInactive, a.nullMaterialActive, a.nullMaterialInactive);
                j.Append("\"error_shader_samples\": [");
                for (int s = 0; s < a.errorShaderSampleN; s++)
                {
                    if (s > 0) j.Append(", ");
                    j.Append('"').Append(a.errorShaderSamples[s]).Append('"');
                }
                j.Append("], \"null_material_samples\": [");
                for (int s = 0; s < a.nullMaterialSampleN; s++)
                {
                    if (s > 0) j.Append(", ");
                    j.Append('"').Append(a.nullMaterialSamples[s]).Append('"');
                }
                j.Append("]}");
                j.Append(i + 1 < lakeAggs.Count ? ",\n" : "\n");
            }
            j.Append("  ],\n");
            j.Append("  \"lakes_steady_after_5s\": [\n");
            for (int i = 0; i < lakeAggs.Count; i++)
            {
                var a = lakeAggs[i];
                double avgTex = a.steadyFrames > 0 ? a.steadyTexMbSum / a.steadyFrames : 0.0;
                j.AppendFormat(ci,
                    "    {{\"lake\": \"{0}\", \"steady_frames\": {1}, \"cpu_p50_ms\": {2:F3}, \"cpu_p95_ms\": {3:F3}, \"gpu_p50_ms\": {4:F3}, \"gpu_p95_ms\": {5:F3}, \"max_tris\": {6}, \"max_batches\": {7}, \"max_setpass\": {8}, \"max_gc_b\": {9}, \"max_shadow_casters\": {10}, \"max_lights\": {11}, \"max_trans_draws\": {12}, \"max_particles_total\": {13}, \"max_particles_spray\": {14}, \"max_particles_wake\": {15}, \"max_particle_systems\": {16}, \"max_particle_screen\": {17:F3}, \"max_overdraw_est\": {18:F2}, \"avg_tex_mb\": {19:F2}, \"jump_engaged\": {20}, \"max_main_setpass\": {21}, \"max_shadow_setpass\": {22}, \"max_env_setpass\": {23}, \"max_boat_setpass\": {24}, \"max_skier_setpass\": {25}, \"max_runtime_setpass\": {26}}}{27}\n",
                    a.name, a.steadyFrames, Percentile(a.cpuMs, 0.50f), Percentile(a.cpuMs, 0.95f),
                    PercentileValid(a.gpuMs, 0.50f), PercentileValid(a.gpuMs, 0.95f),
                    a.maxTris, a.maxBatches, a.maxSetPass, a.maxGcB,
                    a.maxShadowCasters, a.maxLights, a.maxTransDraws,
                    a.maxParticlesTotal, a.maxParticlesSpray, a.maxParticlesWake, a.maxParticleSystems,
                    a.maxParticleScreen, a.maxOverdrawEst, avgTex,
                    a.jumpEngaged ? "true" : "false",
                    a.maxMainSetPass, a.maxShadowSetPass, a.maxEnvSetPass, a.maxBoatSetPass, a.maxSkierSetPass, a.maxRuntimeSetPass,
                    (i + 1 < lakeAggs.Count) ? "," : "");
            }
            j.Append("  ],\n");
            AppendSetPassGateSummary(j, ci);
            j.Append("  \"audit_mode_dump\": \"");
            j.Append(prefix).Append('_').Append(sessionId).Append("_audit_modes.csv");
            j.Append("\"\n}\n");
            File.WriteAllText(Path.Combine(outDir, $"{prefix}_{sessionId}_summary.json"), j.ToString(), Encoding.UTF8);
            AppendAuditModeDump(true);
        }

        static bool auditDumpHeaderWritten;

        static void AppendAuditModeDump(bool finalFlush)
        {
            if (string.IsNullOrEmpty(outDir) || auditDisabled) return;
            var sb = new StringBuilder(4096);
            if (!auditDumpHeaderWritten)
            {
                sb.Append("lake,mode,owner,pass_type,count,sample_paths\n");
                auditDumpHeaderWritten = true;
            }
            string lake = cachedLakeName ?? "";
            for (int m = 0; m < DUMP_MODES; m++)
            {
                for (int o = 0; o < 4; o++)
                {
                    for (int p = 0; p < DUMP_PASS; p++)
                    {
                        int slot = DumpSlot(m, o, p);
                        int count = dumpCount[slot];
                        if (count <= 0) continue;
                        sb.Append(lake).Append(',').Append(DumpModeNames[m]).Append(',').Append(DumpOwnerNames[o]).Append(',');
                        sb.Append(DumpPassNames[p]).Append(',').Append(count).Append(',');
                        int sbx = slot * 3;
                        bool any = false;
                        for (int s = 0; s < 3; s++)
                        {
                            int id = dumpSample[sbx + s];
                            if (id == int.MinValue) continue;
                            string path = DumpSamplePath(id, p);
                            if (string.IsNullOrEmpty(path)) continue;
                            if (any) sb.Append('|');
                            sb.Append(path.Replace(",", ";"));
                            any = true;
                        }
                        sb.Append('\n');
                    }
                }
            }
            string path = Path.Combine(outDir, $"{prefix}_{sessionId}_audit_modes.csv");
            if (finalFlush && !File.Exists(path)) File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            else File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
            for (int m = 0; m < DUMP_MODES; m++) ResetDumpMode(m);
        }

        static string DumpSamplePath(int id, int pass)
        {
            if (pass == 3 || id < 0)
            {
                int pi = id < 0 ? (-id - 1) : id;
                if (cachedParticlePath != null && pi >= 0 && pi < cachedParticlePath.Length) return cachedParticlePath[pi] ?? "";
                return "";
            }
            if (cachedRendererPath != null && id >= 0 && id < cachedRendererPath.Length) return cachedRendererPath[id] ?? "";
            return "";
        }

#if UNITY_EDITOR
        static bool IsGpuPassRequested()
        {
            if (gpuPassCompleted || gpuPassFailed) return true;
            return gpuPassArmed || gpuPassActive || HasCliFlag("-skiviewGpuPass");
        }

        static void FailGpuPass(string why)
        {
            gpuPassFailed = true;
            gpuPassActive = false;
            Debug.LogError("[SkiViewGpuPass] " + why);
#if UNITY_EDITOR
            SessionState.SetBool("SkiViewGpuPass_Failed", true);
#endif
            if (gpuPassInitialized)
            {
                FlushGpuPassLake();
                WriteGpuPassSummaryFooter();
                FlushGpuPassClose();
            }
        }

        static void EnsureGpuPassInit()
        {
            if (gpuPassInitialized) return;
            gpuPassInitialized = true;
            gpuPassActive = true;
            gpuPassCompleted = false;
            gpuPassFailed = false;
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Application.runInBackground = true;

            if (string.IsNullOrEmpty(outDir))
            {
                outDir = GetCliArg("-skiviewPerfDir");
                if (!string.IsNullOrEmpty(outDir) && outDir[0] == '-') outDir = null;
                if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Application.persistentDataPath, "PerfLogs");
            }
            if (string.IsNullOrEmpty(prefix))
            {
                prefix = GetCliArg("-skiviewPerfPrefix");
                if (!string.IsNullOrEmpty(prefix) && prefix[0] == '-') prefix = null;
                if (string.IsNullOrEmpty(prefix)) prefix = "gpupass";
            }
            Directory.CreateDirectory(outDir);

            sessionId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            gpuPassStartTime = Time.realtimeSinceStartupAsDouble;
            gpuPassFrameIndex = 0;
            gpuPassLakeIdx = 0;
            gpuPassLakeFrames = 0;
            gpuPassLakeT = 0f;
            gpuPassSceneLoading = false;
            cachedLakeName = GpuPassLakeIds[0];

            FrameTimingManager.CaptureFrameTimings();

            gpuPassFramesW = new StreamWriter(Path.Combine(outDir, prefix + "_" + sessionId + "_gpupass_frames.csv"), false, Encoding.UTF8);
            gpuPassFramesW.WriteLine("frame,t_s,lake_t_s,dt_ms,gpu_ms,gpu_src,cpu_render_ms,cpu_render_src,ft_samples,lake,warmup");
            gpuPassSummaryW = new StreamWriter(Path.Combine(outDir, prefix + "_" + sessionId + "_gpupass_summary.csv"), false, Encoding.UTF8);
            gpuPassSummaryW.WriteLine("lake,gpu_p50_ms,gpu_p95_ms,gpu_worst_ms,gpu_valid_samples,status");

            SceneManager.sceneLoaded += OnGpuPassSceneLoaded;
            Application.quitting += FlushAndClose;
        }

        static void OnGpuPassSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            bool wasLoading = gpuPassSceneLoading;
            gpuPassSceneLoading = false;
            if (wasLoading)
            {
                gpuPassLakeT = 0f;
                gpuPassLakeFrames = 0;
            }
            if (gpuPassLakeIdx >= 0 && gpuPassLakeIdx < GpuPassLakeIds.Length)
                cachedLakeName = GpuPassLakeIds[gpuPassLakeIdx];
        }

        static void BindGpuPassBackbuffer(SkiViewGame game)
        {
            if (game == null || game.cam == null) return;
            if (game.cam.targetTexture != null) game.cam.targetTexture = null;
            if (!game.cam.enabled) game.cam.enabled = true;
        }

        static void SampleGpuPassFtm(out double gpuMs, out double cpuRenderMs, out int gpuSrc, out int cpuSrc, out uint ftSamples)
        {
            FrameTimingManager.CaptureFrameTimings();
            uint n = FrameTimingManager.GetLatestTimings((uint)gpuPassTimings.Length, gpuPassTimings);
            ftSamples = n;
            gpuMs = TIMING_MISSING;
            cpuRenderMs = TIMING_MISSING;
            gpuSrc = GPU_SRC_UNAVAILABLE;
            cpuSrc = GPU_SRC_UNAVAILABLE;
            if (n > 0)
            {
                if (gpuPassTimings[0].gpuFrameTime > 0.0)
                {
                    gpuMs = gpuPassTimings[0].gpuFrameTime;
                    gpuSrc = GPU_SRC_FTM;
                }
                if (gpuPassTimings[0].cpuRenderThreadFrameTime > 0.0)
                {
                    cpuRenderMs = gpuPassTimings[0].cpuRenderThreadFrameTime;
                    cpuSrc = GPU_SRC_FTM;
                }
            }
        }

        static void BufferGpuPassFrame(double tS, float lakeT, double dtMs, double gpuMs, int gpuSrc, double cpuRenderMs, int cpuSrc, uint ftSamples, bool warmup)
        {
            if (gpuPassLakeFrames >= GPU_PASS_FRAME_CAP) return;
            int i = gpuPassLakeFrames++;
            gpFrame[i] = gpuPassFrameIndex;
            gpTS[i] = (float)tS;
            gpLakeT[i] = lakeT;
            gpDtMs[i] = (float)dtMs;
            gpGpuMs[i] = (float)gpuMs;
            gpCpuRenderMs[i] = (float)cpuRenderMs;
            gpGpuSrc[i] = (byte)gpuSrc;
            gpCpuSrc[i] = (byte)cpuSrc;
            gpFtSamples[i] = ftSamples;
            gpWarmup[i] = warmup ? (byte)1 : (byte)0;
        }

        static void LSrcGpuPass(int src)
        {
            if (src == GPU_SRC_FTM) LStr("ftm");
            else LStr("unavailable");
        }

        static void FlushGpuPassLake()
        {
            if (gpuPassFramesW == null) return;
            string lake = (gpuPassLakeIdx >= 0 && gpuPassLakeIdx < GpuPassLakeIds.Length) ? GpuPassLakeIds[gpuPassLakeIdx] : cachedLakeName;
            int validN = 0;
            float worst = (float)TIMING_MISSING;
            for (int i = 0; i < gpuPassLakeFrames; i++)
            {
                LClear();
                LInt(gpFrame[i]); LComma();
                LFixed(gpTS[i], 4); LComma();
                LFixed(gpLakeT[i], 4); LComma();
                LFixed(gpDtMs[i], 3); LComma();
                LFixed(gpGpuMs[i], 3); LComma();
                LSrcGpuPass(gpGpuSrc[i]); LComma();
                LFixed(gpCpuRenderMs[i], 3); LComma();
                LSrcGpuPass(gpCpuSrc[i]); LComma();
                LInt(gpFtSamples[i]); LComma();
                LStr(lake); LComma();
                LInt(gpWarmup[i]);
                gpuPassFramesW.WriteLine(lineBuf, 0, lp);

                if (gpWarmup[i] == 0 && gpGpuSrc[i] == GPU_SRC_FTM && gpGpuMs[i] > 0f)
                {
                    gpGpuValid[validN++] = gpGpuMs[i];
                    if (worst < 0f || gpGpuMs[i] > worst) worst = gpGpuMs[i];
                }
            }
            gpuPassFramesW.Flush();

            float p50 = (float)TIMING_MISSING;
            float p95 = (float)TIMING_MISSING;
            string status = "UNMEASURED";
            if (validN > 0)
            {
                System.Array.Sort(gpGpuValid, 0, validN);
                int i50 = Mathf.Clamp((int)Math.Floor((validN - 1) * 0.50), 0, validN - 1);
                int i95 = Mathf.Clamp((int)Math.Floor((validN - 1) * 0.95), 0, validN - 1);
                p50 = gpGpuValid[i50];
                p95 = gpGpuValid[i95];
                status = "OK";
            }
            if (gpuPassSummaryW != null)
            {
                LClear();
                LStr(lake); LComma();
                LFixed(p50, 3); LComma();
                LFixed(p95, 3); LComma();
                LFixed(worst, 3); LComma();
                LInt(validN); LComma();
                LStr(status);
                gpuPassSummaryW.WriteLine(lineBuf, 0, lp);
                gpuPassSummaryW.Flush();
            }
            gpuPassLakeFrames = 0;
        }

        static void WriteGpuPassSummaryFooter()
        {
            if (gpuPassSummaryW == null) return;
            gpuPassSummaryW.Flush();
        }

        static void LoadGpuPassScene(string scenePath)
        {
            gpuPassSceneLoading = true;
            gpuPassLakeT = 0f;
            EditorSceneManager.LoadSceneInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));
        }

        static void CompleteGpuPass()
        {
            gpuPassActive = false;
            gpuPassCompleted = true;
#if UNITY_EDITOR
            SessionState.SetBool("SkiViewGpuPass_Done", true);
#endif
            FlushGpuPassClose();
        }

        static void TickGpuPass(SkiViewGame game)
        {
            try
            {
                if (gpuPassCompleted || gpuPassFailed) return;
                if (Application.isBatchMode)
                {
                    FailGpuPass("batchmode cannot run -skiviewGpuPass");
                    return;
                }
                EnsureGpuPassInit();
                if (!gpuPassInitialized || gpuPassFailed) return;

                BindGpuPassBackbuffer(game);
                if (QualitySettings.GetQualityLevel() != 0) QualitySettings.SetQualityLevel(0, false);
                var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                if (urp != null && urp.renderScale != 1.0f) urp.renderScale = 1.0f;

                if (gpuPassSceneLoading) return;

                float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
                gpuPassLakeT += dt;
                game.autopilot = true;
                DismissTitleIfOpen();
                if (game.timeScale < 0.99f) game.timeScale = 1f;
                if (Time.timeScale < 0.99f) Time.timeScale = 1f;
                if (game.mode == SkiViewGame.Mode.Turn) game.skipTurn = true;

                SampleGpuPassFtm(out double gpuMs, out double cpuRenderMs, out int gpuSrc, out int cpuSrc, out uint ftSamples);
                double dtMs = Time.unscaledDeltaTime * 1000.0;
                double tS = Time.realtimeSinceStartupAsDouble - gpuPassStartTime;
                bool warmup = gpuPassLakeT < GPU_PASS_WARMUP_S;
                BufferGpuPassFrame(tS, gpuPassLakeT, dtMs, gpuMs, gpuSrc, cpuRenderMs, cpuSrc, ftSamples, warmup);
                gpuPassFrameIndex++;

                if (gpuPassLakeT >= GPU_PASS_SLALOM_S)
                {
                    FlushGpuPassLake();
                    gpuPassLakeIdx++;
                    if (gpuPassLakeIdx < GpuPassLakeScenes.Length)
                        LoadGpuPassScene(GpuPassLakeScenes[gpuPassLakeIdx]);
                    else
                        CompleteGpuPass();
                }
            }
            catch (Exception e)
            {
                FailGpuPass("TickGpuPass fatal: " + e.Message);
            }
        }

        static void FlushGpuPassClose()
        {
            if (!gpuPassInitialized) return;
            if (gpuPassLakeFrames > 0) FlushGpuPassLake();
            SceneManager.sceneLoaded -= OnGpuPassSceneLoaded;
            Application.quitting -= FlushAndClose;
            if (gpuPassFramesW != null) { gpuPassFramesW.Flush(); gpuPassFramesW.Dispose(); gpuPassFramesW = null; }
            if (gpuPassSummaryW != null) { gpuPassSummaryW.Flush(); gpuPassSummaryW.Dispose(); gpuPassSummaryW = null; }
            gpuPassInitialized = false;
            gpuPassActive = false;
        }
#endif

        public static void FlushAndClose()
        {
#if UNITY_EDITOR
            if (gpuPassInitialized)
            {
                FlushGpuPassClose();
                return;
            }
#endif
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
            if (recCpuMainFt.Valid) recCpuMainFt.Dispose();
            if (recCpuRenderFt.Valid) recCpuRenderFt.Dispose();
            if (recGpuFt.Valid) recGpuFt.Dispose();
            if (recMainThread.Valid) recMainThread.Dispose();
            if (recRenderThread.Valid) recRenderThread.Dispose();
            if (recGfxProcess.Valid) recGfxProcess.Dispose();
            if (recGfxWaitPresent.Valid) recGfxWaitPresent.Dispose();
            if (recGfxWaitPresentOnGfx.Valid) recGfxWaitPresentOnGfx.Dispose();
            if (recGfxPresent.Valid) recGfxPresent.Dispose();
            if (recUrpRender.Valid) recUrpRender.Dispose();
            if (recUrpRenderInl.Valid) recUrpRenderInl.Dispose();
            if (recCameraRender.Valid) recCameraRender.Dispose();
            if (recPlayerLoop.Valid) recPlayerLoop.Dispose();
            if (recRenderCameraStack.Valid) recRenderCameraStack.Dispose();
            if (recDoRenderLoop.Valid) recDoRenderLoop.Dispose();
            if (recCopyDepth.Valid) recCopyDepth.Dispose();
            if (recCopyColor.Valid) recCopyColor.Dispose();
            if (recSkybox.Valid) recSkybox.Dispose();
            if (recPost.Valid) recPost.Dispose();
            if (recUi.Valid) recUi.Dispose();
            if (recFinalBlit.Valid) recFinalBlit.Dispose();
            if (recDepthNormals.Valid) recDepthNormals.Dispose();
            if (benchRt != null) { foreach (var c in Camera.allCameras) { if (c != null && c.targetTexture == benchRt) c.targetTexture = null; } benchRt.Release(); UnityEngine.Object.DestroyImmediate(benchRt); benchRt = null; }
            initialized = false;
        }
#else
        public static bool BenchActive => false;
        public static bool BenchCompleted => false;
        public static bool GpuPassCompleted => false;
        public static bool GpuPassFailed => false;
        public static void Tick(SkiViewGame game) { }
        public static void StartBench(SkiViewGame game, bool fixed60 = false) { }
        public static void StopBench() { }
        public static void FlushAndClose() { }
        public static bool EnsureBenchJumpRoute(SkiViewGame game) { return false; }
        public static void ArmGpuPass(string customOutDir, string customPrefix) { }
#endif
    }
}
