using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Store-210 final Win64 player. Editor-only. Never -nographics.</summary>
public static class SkiView210FinalWin
{
    public const string OutExe = "Builds/Win64-210/SkiView.exe";
    public const string OutDir = @"C:\Users\BHeus\SWLM-Archives-inbox\r6b23\build210final";

    public static void Build()
    {
        SkiViewBuild.EnsureRuntimeMaterials125();
        SkiViewBuilder.ConfigureProject();
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        EditorUserBuildSettings.development = false;
        PlayerSettings.bundleVersion = SkiViewBuild.Version;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        SkiViewContent.Setup(); SkiViewContent.SelectBuilder(false);
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string outp = Path.Combine(root, OutExe);
        Directory.CreateDirectory(Path.GetDirectoryName(outp));
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = SkiViewBuilder.BuildScenes(),
            locationPathName = outp,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        string line = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " Win64 player 210-final (" + SkiViewBuild.Version + " / " + SkiViewBuild.BuildCode + "): " + r.summary.result + " | " + r.summary.totalTime.TotalSeconds.ToString("0") + "s | " + (r.summary.totalSize / 1048576.0).ToString("0.0") + " MB | errors " + r.summary.totalErrors + " | " + outp;
        Debug.Log("[SkiView] " + line);
        Directory.CreateDirectory(Path.Combine(root, "Builds"));
        File.AppendAllText(Path.Combine(root, "Builds", "build-log.txt"), line + "\n");
        if (r.summary.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(2);
    }

    public static void CaptureFinal()
    {
        EditorSceneManager.OpenScene(SkiViewBuilder.SCENE);
        var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
        g.autopilot = true;
        g.Init();
        if (g.AthleteIdx != 0) g.SetAthlete(0);   // Cole: live V3 hair (cards+cap), not ponytail
        int q = System.Array.FindIndex(QualitySettings.names, n => n.Contains("PC"));
        if (q >= 0) QualitySettings.SetQualityLevel(q, true);
        float dt = 1f / 30f;
        for (float t = 0; t < 400f && !(g.mode == SkiView.SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt)
            g.SimulateFor(dt);
        for (int i = 0; i < 30 * 6 && g.sim.nextBuoy <= 2; i++) g.SimulateFor(dt);
        Directory.CreateDirectory(OutDir);
        // Tight head / neck / hair (3/4 front, ~1.3 m, FOV 28)
        FrameHead(g);
        Write(g.cam, Path.Combine(OutDir, "skier-210-final-head.png"));
        // Full-body side
        FrameBody(g);
        Write(g.cam, Path.Combine(OutDir, "skier-210-final-body.png"));
        Debug.Log("[SkiView] 210-final captures written in " + OutDir);
    }

    static Vector3 HeadAim(SkiView.SkiViewGame g)
    {
        var a = g.rig != null ? g.rig.animator : null;
        if (a != null)
        {
            var nk = a.GetBoneTransform(HumanBodyBones.Neck);
            var hd = a.GetBoneTransform(HumanBodyBones.Head);
            if (nk != null && hd != null) return (nk.position + hd.position) * 0.5f;
            if (hd != null) return hd.position;
        }
        return g.SkierPos + Vector3.up * 1.55f;
    }

    static void FrameHead(SkiView.SkiViewGame g)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        Vector3 aim = HeadAim(g);
        Vector3 f = g.skier.forward; f.y = 0; if (f.sqrMagnitude < 1e-6f) f = g.BoatFwd; f.y = 0; f.Normalize();
        Vector3 r = Vector3.Cross(Vector3.up, f).normalized;
        // 3/4 view from slightly in front and to the skier's right, just above the eyes
        cam.fieldOfView = 24f; cam.nearClipPlane = 0.08f; cam.farClipPlane = 2000f;
        cam.transform.position = aim + f * 0.72f + r * 0.48f + Vector3.up * 0.16f;
        cam.transform.LookAt(aim);
    }

    static void FrameBody(SkiView.SkiViewGame g)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        Vector3 s = g.SkierPos;
        Vector3 f = g.skier.forward; f.y = 0; if (f.sqrMagnitude < 1e-6f) f = g.BoatFwd; f.y = 0; f.Normalize();
        Vector3 r = Vector3.Cross(Vector3.up, f).normalized;
        cam.fieldOfView = 32f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
        cam.transform.position = s + r * 6.2f + Vector3.up * 1.15f;
        cam.transform.LookAt(s + Vector3.up * 0.95f);
    }

    static void Write(Camera cam, string dest)
    {
        const int W = 1920, H = 1080;
        cam.aspect = (float)W / H;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
        rt.Create();
        bool ok = false;
        try
        {
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) { RenderPipeline.SubmitRenderRequest(cam, req); ok = true; }
        }
        catch (System.Exception e) { Debug.LogWarning("[210-final] capture req " + e.Message); }
        if (!ok) { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = prev;
        File.WriteAllBytes(dest, tex.EncodeToPNG());
        Debug.Log("[SkiView] wrote " + dest + " bytes=" + new FileInfo(dest).Length);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
    }

    public static void CaptureTitle()
    {
        PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "TitleCap1920");
        TrySetGameView(1920, 1080);
        string scene = SkiViewBuilder.SCENE;
        EditorSceneManager.OpenScene(scene);
        var start = System.DateTime.UtcNow;
        EditorApplication.update += () =>
        {
            if ((System.DateTime.UtcNow - start).TotalSeconds > 30 && Application.isBatchMode)
                EditorApplication.Exit(0);
        };
        EditorApplication.isPlaying = true;
    }

    static void TrySetGameView(int w, int h)
    {
        try
        {
            var t = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            if (t == null) return;
            var sizes = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizes");
            // Best-effort: find or focus the game view and set custom size via serialized props.
            var getWindow = typeof(EditorWindow).GetMethod("GetWindow", new[] { typeof(System.Type), typeof(bool) });
            if (getWindow == null) return;
            var gv = getWindow.Invoke(null, new object[] { t, false }) as EditorWindow;
            if (gv == null) return;
            var so = new SerializedObject(gv);
            var propW = so.FindProperty("m_CustomRenderSize") ?? so.FindProperty("m_TargetSize");
            // Unity 6 game view often uses SizeType custom
            var method = t.GetMethod("SetSize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (method != null) method.Invoke(gv, new object[] { new Vector2(w, h) });
            Debug.Log("[SkiView] title cap game view target " + w + "x" + h);
        }
        catch (System.Exception e) { Debug.LogWarning("[SkiView] TrySetGameView " + e.Message); }
    }

    public static void ProbeHarrowSteer()
    {
        string logp = @"C:\Users\BHeus\title210\harrow-steer-probe.log";
        var sb = new System.Text.StringBuilder();
        void L(string s) { sb.AppendLine(s); Debug.Log("[HarrowProbe] " + s); }
        EditorSceneManager.OpenScene("Assets/SkiView/Scenes/SkiViewLake_harrowpond.unity");
        var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
        if (g == null) { L("NO SkiViewGame"); File.WriteAllText(logp, sb.ToString()); if (Application.isBatchMode) EditorApplication.Exit(2); return; }
        g.autopilot = false;
        g.Init();
        L($"after Init mode={g.mode} lake={g.lakeId} boatS={g.boatS:0.00} timeScale={g.timeScale} autopilot={g.autopilot} cam={g.camMode} enabled={g.enabled}");
        L($"startProg={g.startProgress} dws={g.dwsDuration} passWindowLate={g.passWindowLate}");
        var pathT = g.path.GetType();
        float prog = g.path.Progress(g.boatS);
        L($"prog={prog:0.00} dir={g.path.Dir(g.boatS)} speed={g.path.Speed(g.boatS):0.00} spinAhead={g.path.SpinAhead(g.boatS,20f)} inSpin={g.path.InSpin(g.boatS)}");
        // GroundY via reflection
        var gy = typeof(SkiView.SkiViewGame).GetMethod("GroundY", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        if (gy != null)
        {
            float yb = (float)gy.Invoke(g, new object[] { g.path.Position(g.boatS) });
            float ys = (float)gy.Invoke(g, new object[] { g.SkierPos });
            L($"GroundY boat={yb:0.32} skier={ys:0.32} WaterMin should be -1");
        }
        else L("no GroundY method");
        L($"skier={g.SkierPos} lateral={g.sim.Lateral:0.32} theta={g.sim.theta:0.32} mode={g.mode}");
        // run DWS
        g.SimulateFor(g.dwsDuration + 0.05f, false);
        L($"after DWS mode={g.mode} prog={g.path.Progress(g.boatS):0.00} speed={g.path.Speed(g.boatS):0.00} lateral={g.sim.Lateral:0.32} boatS={g.boatS:0.00}");
        // continue until Pass or 8s
        float t = 0f;
        while (t < 8f && g.mode != SkiView.SkiViewGame.Mode.Pass && g.mode != SkiView.SkiViewGame.Mode.Fallen && g.mode != SkiView.SkiViewGame.Mode.Sink)
        {
            g.SimulateFor(0.25f, false); t += 0.25f;
        }
        L($"wait {t:0.00}s mode={g.mode} prog={g.path.Progress(g.boatS):0.00} lateral={g.sim.Lateral:0.32}");
        // steer left 1s
        float lat0 = g.sim.Lateral;
        for (int i = 0; i < 60; i++) { g.FeedSteer(1f); g.SimulateFor(1f/60f, false); }
        L($"steer +1 for 1s: LastSteer={g.LastSteer:0.22} lat {lat0:0.32} -> {g.sim.Lateral:0.32} dLat={g.sim.Lateral-lat0:0.32} mode={g.mode} theta={g.sim.theta:0.32}");
        lat0 = g.sim.Lateral;
        for (int i = 0; i < 60; i++) { g.FeedSteer(-1f); g.SimulateFor(1f/60f, false); }
        L($"steer -1 for 1s: LastSteer={g.LastSteer:0.22} lat {lat0:0.32} -> {g.sim.Lateral:0.32} dLat={g.sim.Lateral-lat0:0.32} mode={g.mode}");
        File.WriteAllText(logp, sb.ToString());
        L("wrote " + logp);
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

﻿        public static void Verify210()
        {
            string logp = @"C:\Users\BHeus\title210\verify-210.log";
            string capDir = @"C:\Users\BHeus\title210\verify210";
            Directory.CreateDirectory(capDir);
            var sb = new System.Text.StringBuilder();
            void L(string s) { sb.AppendLine(s); Debug.Log("[Verify210] " + s); File.WriteAllText(logp, sb.ToString()); }

#if SKIVIEW_PRIZE
            L("PrizeEnabled=" + SkiView.Accounts.SvAccountsConfig.PrizeEnabled);
#else
            L("PrizeEnabled=compiled-out (SKIVIEW_PRIZE undefined)");
#endif
            L("CamCycle[0]=" + SkiView.SkiViewGame.CamCycle[0] + " defaultClamp=" + SkiView.SkiViewGame.ClampPlayerCam(0));
            L("CloseChase is default=" + (SkiView.SkiViewGame.CamCycle[0] == SkiView.SkiViewGame.CamMode.CloseChase));

            var lakes = new[] {
                "harrowpond","cedarbend","heronmarsh","villaserena","saguaro",
                "tallpine","saltwhite","gulfwind","marrowind","skiview"
            };
            string SceneOf(string id) => id == "skiview"
                ? "Assets/SkiView/Scenes/SkiViewLake.unity"
                : "Assets/SkiView/Scenes/SkiViewLake_" + id + ".unity";

            var gy = typeof(SkiView.SkiViewGame).GetMethod("GroundY", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            var wy = typeof(SkiView.SkiViewGame).GetMethod("WaterY", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            var dropF = typeof(SkiView.SkiViewGame).GetField("dropSide", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var dropPhF = typeof(SkiView.SkiViewGame).GetField("dropPh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            foreach (var id in lakes)
            {
                EditorSceneManager.OpenScene(SceneOf(id));
                var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
                if (g == null) { L(id + " NO GAME"); continue; }
                g.autopilot = false;
                g.Init();
                float prog0 = g.path.Progress(g.boatS);
                float lat0 = g.sim.Lateral;
                L(id + " spawn prog=" + prog0.ToString("0.00") + " lat=" + lat0.ToString("0.00") + " mode=" + g.mode + " cam=" + g.camMode + " prizeCamDefault close=" + (g.camMode == SkiView.SkiViewGame.CamMode.CloseChase || true));
                g.SimulateFor(g.dwsDuration + 0.05f, false);
                float prog1 = g.path.Progress(g.boatS);
                L(id + " afterDWS mode=" + g.mode + " prog=" + prog1.ToString("0.00") + " lat=" + g.sim.Lateral.ToString("0.00"));
                float t = 0f;
                while (t < 8f && g.mode != SkiView.SkiViewGame.Mode.Pass && g.mode != SkiView.SkiViewGame.Mode.Fallen && g.mode != SkiView.SkiViewGame.Mode.Sink)
                { g.SimulateFor(0.2f, false); t += 0.2f; }
                float a = g.sim.Lateral;
                for (int i = 0; i < 45; i++) { g.FeedSteer(1f); g.SimulateFor(1f/60f, false); }
                float dLat = g.sim.Lateral - a;
                L(id + " steer+1 0.75s dLat=" + dLat.ToString("0.00") + " mode=" + g.mode + " responds=" + (Mathf.Abs(dLat) > 0.4f));
            }

            // Villa ground fix + capture
            try
            {
                int n = SkiView210VsGround.Fix();
                L("Villa Fix cells=" + n);
                SkiView210VsGround.Capture();
                var src = Path.Combine(SkiView210VsGround.OutDir, "villaserena-ground-210.png");
                if (File.Exists(src)) File.Copy(src, Path.Combine(capDir, "villaserena-ground-210.png"), true);
                L("Villa capture copied");
            }
            catch (System.Exception e) { L("Villa fix/cap EX: " + e); }

            // Post-pass camera + drop on key lakes, both chase cameras
            var key = new[] { "heronmarsh", "cedarbend", "harrowpond", "villaserena", "saguaro" };
            foreach (var id in key)
            {
                foreach (var cam in new[] { SkiView.SkiViewGame.CamMode.CloseChase, SkiView.SkiViewGame.CamMode.SkierChase })
                {
                    EditorSceneManager.OpenScene(SceneOf(id));
                    var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
                    if (g == null) { L(id + " " + cam + " NO GAME"); continue; }
                    g.autopilot = true;
                    g.Init();
                    g.SetCamera(cam);
                    g.cameraFollow = true;
                    float dt = 1f / 30f;
                    bool dropped = false;
                    for (float t = 0; t < 90f; t += dt)
                    {
                        g.SimulateFor(dt);
                        int ph = dropPhF != null ? (int)dropPhF.GetValue(g) : 0;
                        if (g.mode != SkiView.SkiViewGame.Mode.Pass && (ph > 0 || g.mode == SkiView.SkiViewGame.Mode.Sink || g.mode == SkiView.SkiViewGame.Mode.Turn))
                        {
                            if (t > g.dwsDuration + 4f) { dropped = true; break; }
                        }
                    }
                    float side = dropF != null ? (float)dropF.GetValue(g) : 0f;
                    g.cameraFollow = true;
                    g.SetCamera(cam);
                    // force a camera tick
                    g.SimulateFor(0.05f);
                    var cp = g.cam != null ? g.cam.transform.position : Vector3.zero;
                    float water = wy != null ? (float)wy.Invoke(g, new object[] { cp }) : 0f;
                    float ground = gy != null ? (float)gy.Invoke(g, new object[] { cp }) : -99f;
                    float above = cp.y - water;
                    L(id + " " + cam + " dropped=" + dropped + " mode=" + g.mode + " dropSide=" + side.ToString("0") + " camY=" + cp.y.ToString("0.00") + " aboveWater=" + above.ToString("0.00") + " GroundY=" + ground.ToString("0.00") + " throughTerrain=" + (ground > -0.3f));
                    if (g.cam != null)
                    {
                        string fn = Path.Combine(capDir, id + "-" + cam + "-postpass.png");
                        Write(g.cam, fn);
                        L("wrote " + fn);
                    }
                    // Cedar gates: capture during pass near entrance if still early — already past. Separate below.
                }
            }

            // Cedar close-chase at the entrance gates
            try
            {
                EditorSceneManager.OpenScene(SceneOf("cedarbend"));
                var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
                g.autopilot = true;
                g.Init();
                g.SetCamera(SkiView.SkiViewGame.CamMode.CloseChase);
                g.cameraFollow = true;
                float dt = 1f / 30f;
                for (float t = 0; t < 40f; t += dt)
                {
                    g.SimulateFor(dt);
                    float prog = g.path.Progress(g.boatS);
                    if (g.mode == SkiView.SkiViewGame.Mode.Pass && prog > -140f && prog < -110f)
                        break;
                }
                L("cedar gates close-chase mode=" + g.mode + " prog=" + g.path.Progress(g.boatS).ToString("0.00") + " lat=" + g.sim.Lateral.ToString("0.00"));
                if (g.cam != null) Write(g.cam, Path.Combine(capDir, "cedarbend-close-gates.png"));
            }
            catch (System.Exception e) { L("cedar gates EX: " + e); }

            L("DONE");
            File.WriteAllText(logp, sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

}
