using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>210 preview Win64 player (store-210 pre-roster + current skier). Editor-only. Never -nographics.</summary>
public static class SkiView210PreviewWin
{
    public const string OutExe = "Builds/Win64-210-preview/SkiView.exe";
    public const string CapturePath = @"C:\Users\BHeus\SWLM-Archives-inbox\r6b23\build210preview\skier-210-preview.png";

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
        string line = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " Win64 player 210-preview (" + SkiViewBuild.Version + " / " + SkiViewBuild.BuildCode + "): " + r.summary.result + " | " + r.summary.totalTime.TotalSeconds.ToString("0") + "s | " + (r.summary.totalSize / 1048576.0).ToString("0.0") + " MB | errors " + r.summary.totalErrors + " | " + outp;
        Debug.Log("[SkiView] " + line);
        File.AppendAllText(Path.Combine(root, "Builds", "build-log.txt"), line + "\n");
        if (r.summary.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(2);
    }

    /// <summary>Close-chase still of the current skier mid-pass (neck / wet skin check). -force-d3d11, never -nographics.</summary>
    public static void CaptureClose()
    {
        EditorSceneManager.OpenScene(SkiViewBuilder.SCENE);
        var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
        g.autopilot = true;
        g.Init();
        int q = System.Array.FindIndex(QualitySettings.names, n => n.Contains("PC"));
        if (q >= 0) QualitySettings.SetQualityLevel(q, true);
        float dt = 1f / 30f;
        for (float t = 0; t < 400f && !(g.mode == SkiView.SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt)
            g.SimulateFor(dt);
        // Mid-gate / toward ball 1 so skin and neck are readable
        for (int i = 0; i < 30 * 8 && g.sim.nextBuoy <= 2; i++) g.SimulateFor(dt);
        var cam = g.cam;
        g.cameraFollow = false;
        g.ApplyVisuals(false);
        Vector3 s = g.SkierPos;
        Vector3 tb = g.BoatPos - s; tb.y = 0; tb.Normalize();
        cam.fieldOfView = 46f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
        cam.transform.position = s + tb * 8.0f + Vector3.up * 2.6f;
        cam.transform.LookAt(s + Vector3.up * 0.9f);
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
        catch (System.Exception e) { Debug.LogWarning("[210-preview] capture req " + e.Message); }
        if (!ok) { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = prev;
        string dest = CapturePath;
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        File.WriteAllBytes(dest, tex.EncodeToPNG());
        Debug.Log("[SkiView] 210-preview close chase written " + dest + " bytes=" + new FileInfo(dest).Length);
    }
}
