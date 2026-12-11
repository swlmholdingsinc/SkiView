using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Single-launch Unity 6000.3.26f1 batch driver for Ski View 2.0.2:
/// rebuilds all 10 lakes (#125 ship_p + Gear125 + SkiBoat_r5 SWLM + 9 lakes), captures high-res URP QA renders,
/// and builds WebGL 2.0.2, signed Android APK+AAB (versionCode 202), and iOS ARM64 Xcode project in one session.</summary>
public static class SkiViewRelease202Runner
{
    static string OutDir => Environment.GetEnvironmentVariable("SV_QA_OUT") ?? "/workspace/skiview-qa/karthik/release-202-renders";

    static void Snap(Camera cam, SkiView.SkiViewGame game, string file, Action place = null, int w = 1600, int h = 1000)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        float prevNear = cam.nearClipPlane;
        float prevFov = cam.fieldOfView;
        Vector3 prevPos = cam.transform.position;
        Quaternion prevRot = cam.transform.rotation;
        bool prevFollow = game != null && game.cameraFollow;

        if (game != null)
        {
            game.cameraFollow = place == null;
            game.ApplyVisuals(true);
        }
        if (place != null)
        {
            cam.nearClipPlane = 0.08f;
            place.Invoke();
        }
        cam.aspect = (float)w / h;

        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
        rt.Create();

        var pr = cam.GetComponent<SkiView.PlanarReflection>();
        if (pr != null && pr.enabled)
        {
            cam.targetTexture = rt;
            pr.RenderNow();
            cam.targetTexture = null;
        }

        bool ok = false;
        try
        {
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req))
            {
                RenderPipeline.SubmitRenderRequest(cam, req);
                ok = true;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Release202] URP SubmitRenderRequest fallback: " + e.Message);
        }
        if (!ok)
        {
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
        }

        var prevAct = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = prevAct;
        File.WriteAllBytes(file, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);

        cam.nearClipPlane = prevNear;
        cam.fieldOfView = prevFov;
        cam.transform.position = prevPos;
        cam.transform.rotation = prevRot;
        cam.ResetAspect();
        if (game != null) game.cameraFollow = prevFollow;
        Debug.Log("[Release202] Wrote " + file);
    }

    public static void ForceReimportGear125()
    {
        foreach (var p in new[] {
            "Assets/SkiView/Resources/Gear125/SkiView_Gear_Slalom_125.fbx",
            "Assets/SkiView/Resources/Gear125/SkiView_Gear_Jump_125.fbx",
            "Assets/SkiView/Resources/Hair125/SkiView_HeadHair_V1_InGameOnly.fbx",
            "Assets/SkiView/Resources/Hair125/SkiView_Helmet_Jump_V1_InGameOnly.fbx"
        })
        {
            var mi = AssetImporter.GetAtPath(p) as ModelImporter;
            if (mi != null)
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                mi.optimizeBones = true;
                mi.importBlendShapes = true;
                mi.SaveAndReimport();
                Debug.Log("[Release202] Reimported Generic skinned gear FBX: " + p);
            }
        }
    }

    public static void CaptureVerificationSuite()
    {
        Directory.CreateDirectory(OutDir);
        string[] checkLakes = { "skiview", "villaserena", "saguaro", "gulfwind", "heronmarsh", "saltwhite" };
        foreach (var id in checkLakes)
        {
            string scPath = id == "skiview" ? "Assets/SkiView/Scenes/SkiViewLake.unity" : SkiViewBuilder.LakeScenePath(id);
            if (!File.Exists(scPath)) continue;
            EditorSceneManager.OpenScene(scPath, OpenSceneMode.Single);
            var game = UnityEngine.Object.FindFirstObjectByType<SkiView.SkiViewGame>();
            if (game == null) continue;

            game.autopilot = true;
            if (id == "heronmarsh") game.mode = SkiView.SkiViewGame.Mode.Jump;
            else game.mode = SkiView.SkiViewGame.Mode.Pass;
            game.Init();
            for (int i = 0; i < 150; i++) game.SimulateFor(1f / 60f);

            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            typeof(SkiView.SkiViewGame).GetMethod("SetHair125", flags)?.Invoke(game, new object[] { id == "heronmarsh" });
            typeof(SkiView.SkiViewGame).GetMethod("SetGear125", flags)?.Invoke(game, new object[] { id == "heronmarsh" });
            foreach (var bp in UnityEngine.Object.FindObjectsByType<SkiView.BoatPalette>(FindObjectsInactive.Include, FindObjectsSortMode.None)) bp.Apply();
            game.ApplyVisuals(true);

            var cam = Camera.main;
            if (cam == null) continue;

            // 1. Live gameplay / lake wide shot (with PlanarReflection + wake + spray active!)
            Snap(cam, game, Path.Combine(OutDir, $"lake_{id}_gameplay.png"), null);

            // 2. Boat driver + SWLM hull-matched shirt close-ups
            if (game.boat != null)
            {
                var bt = game.boat;
                Snap(cam, game, Path.Combine(OutDir, $"boat_{id}_driver_front3q.png"), () =>
                {
                    cam.fieldOfView = 34f;
                    cam.transform.position = bt.TransformPoint(new Vector3(1.65f, 1.70f, 2.20f));
                    cam.transform.LookAt(bt.TransformPoint(new Vector3(0.32f, 0.95f, 0.35f)));
                });

                Snap(cam, game, Path.Combine(OutDir, $"boat_{id}_driver_rear_swlm.png"), () =>
                {
                    cam.fieldOfView = 32f;
                    cam.transform.position = bt.TransformPoint(new Vector3(0.35f, 1.55f, -1.85f));
                    cam.transform.LookAt(bt.TransformPoint(new Vector3(0.32f, 0.98f, 0.25f)));
                });
            }

            // 3. #125 Skier close-ups on skiview (slalom vest + shorts + gloves + hair) & heronmarsh (jump vest + helmet + shorts + gloves)
            if ((id == "skiview" || id == "heronmarsh") && game.skier != null)
            {
                var st = game.skier;
                Snap(cam, game, Path.Combine(OutDir, $"skier125_{id}_front3q.png"), () =>
                {
                    cam.fieldOfView = 32f;
                    cam.transform.position = st.TransformPoint(new Vector3(0.65f, 1.42f, 2.25f));
                    cam.transform.LookAt(st.TransformPoint(new Vector3(0f, 1.05f, 0f)));
                });

                Snap(cam, game, Path.Combine(OutDir, $"skier125_{id}_head_closeup.png"), () =>
                {
                    cam.fieldOfView = 24f;
                    cam.transform.position = st.TransformPoint(new Vector3(0.24f, 1.66f, 0.95f));
                    cam.transform.LookAt(st.TransformPoint(new Vector3(0f, 1.60f, 0f)));
                });

                Snap(cam, game, Path.Combine(OutDir, $"skier125_{id}_side_gear_gloves.png"), () =>
                {
                    cam.fieldOfView = 30f;
                    cam.transform.position = st.TransformPoint(new Vector3(-1.45f, 1.18f, 1.35f));
                    cam.transform.LookAt(st.TransformPoint(new Vector3(0f, 1.02f, 0.20f)));
                });
            }

            if (id == "saguaro")
            {
                int ramps = 0;
                foreach (var tr in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (tr.name.Contains("JumpRamp")) ramps++;
                Debug.Log($"[Release202] Saguaro active JumpRamp count = {ramps} (expected 0)");
            }
        }
    }

    public static void BuildScenesAndCapture()
    {
        var t0 = DateTime.Now;
        Debug.Log("[Release202] Starting ForceReimportGear125 + BuildAll + CaptureVerificationSuite...");
        ForceReimportGear125();
        SkiViewBuilder.BuildAll();
        SkiViewCapture.CourseTopAll();
        CaptureVerificationSuite();
        Debug.Log($"[Release202] BuildScenesAndCapture finished in {(DateTime.Now - t0).TotalSeconds:0.0}s");
    }

    public static void BuildAllPlatforms()
    {
        var t0 = DateTime.Now;
        Environment.SetEnvironmentVariable("SV_RELEASE", "1");
        SkiViewBuild.WebGL();
        SkiViewBuild.Android();
        SkiViewBuild.iOS();
        Debug.Log($"[Release202] BuildAllPlatforms (WebGL + Android APK/AAB + iOS Xcode) finished in {(DateTime.Now - t0).TotalSeconds:0.0}s");
    }

    public static void RunAll()
    {
        BuildScenesAndCapture();
        BuildAllPlatforms();
    }
}
