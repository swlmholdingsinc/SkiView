using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SkiView;

[InitializeOnLoad]
public static class DiegoPoseCapture208
{
    static readonly (string name, float targetZ)[] Phases = {
        ("01_pullout", -13.5f),
        ("02_wakecut", -47.2f),
        ("03_edgechange", -57.1f),
        ("04_apex", -68.2f),
        ("05_turn", -69.5f),
    };

    static int bootTicks = 0;
    static List<string> jsonEntries = new List<string>();

    static DiegoPoseCapture208()
    {
        if (SessionState.GetBool("DiegoPoseCap_Active", false))
            EditorApplication.update += Tick;
    }

    static string F(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    public static void Run()
    {
        string outDir = @"D:\SkiViewBuilds\diego\pose_v19";
        Directory.CreateDirectory(outDir);
        string sha = Environment.GetEnvironmentVariable("SKIVIEW_SHA") ?? "wip";
        SessionState.SetString("DiegoPoseCap_Out", outDir);
        SessionState.SetString("DiegoPoseCap_Sha", sha);
        SessionState.SetBool("DiegoPoseCap_Active", true);
        EditorSceneManager.OpenScene("Assets/SkiView/Scenes/SkiViewLake.unity", OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        var game = UnityEngine.Object.FindFirstObjectByType<SkiViewGame>();
        if (game == null || game.skier == null || game.rig == null) return;

        bootTicks++;
        if (bootTicks == 1)
        {
            UnityEngine.Random.InitState(208217);
            game.autopilot = true;
        }
        if (bootTicks < 4) return;

        SessionState.SetBool("DiegoPoseCap_Active", false);
        EditorApplication.update -= Tick;
        string outDir = SessionState.GetString("DiegoPoseCap_Out", @"D:\SkiViewBuilds\diego\pose_v19");
        string sha = SessionState.GetString("DiegoPoseCap_Sha", "wip");
        RenderTexture rt = null;

        try
        {
            rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var cam = Camera.main;
            if (cam == null) return;

            Debug.unityLogger.filterLogType = LogType.Warning;
            int safety = 0;
            while (game.mode != SkiViewGame.Mode.Pass && safety < 5000)
            {
                safety++;
                game.SimulateFor(1f / 30f, false);
            }

            jsonEntries.Clear();
            int phaseIdx = 0;
            float prevZ = game.sim.z;
            int passSteps = 0;
            while (phaseIdx < Phases.Length && passSteps < 4500)
            {
                passSteps++;
                bool nearAny = Mathf.Abs(game.sim.z - Phases[phaseIdx].targetZ) < 4.5f;
                game.SimulateFor(1f / 60f, nearAny);
                float simZ = game.sim.z;
                var (pName, targetZ) = Phases[phaseIdx];
                bool crossed = (prevZ >= targetZ && simZ <= targetZ) || (prevZ <= targetZ && simZ >= targetZ) || Mathf.Abs(simZ - targetZ) < 0.35f;
                prevZ = simZ;
                if (crossed)
                {
                    game.SimulateFor(1f / 60f, true);
                    CapturePhase(game, cam, rt, outDir, pName, targetZ);
                    phaseIdx++;
                }
            }
            Debug.unityLogger.filterLogType = LogType.Log;
            WriteJson(outDir, sha);
            Debug.Log($"[DiegoPoseCapture208] DONE captured={phaseIdx}/5 passSteps={passSteps} finalZ={game.sim.z:0.00}");
        }
        catch (Exception ex)
        {
            Debug.unityLogger.filterLogType = LogType.Log;
            Debug.LogError("[DiegoPoseCapture208] EX: " + ex);
        }
        finally
        {
            if (rt != null) rt.Release();
            EditorApplication.isPlaying = false;
            EditorApplication.Exit(0);
        }
    }

    static void CapturePhase(SkiViewGame game, Camera cam, RenderTexture rt, string outDir, string pName, float targetZ)
    {
        Vector3 skierPos = game.skier.position;
        Vector3 boatFwd = game.boat != null ? game.boat.forward : Vector3.forward;
        boatFwd.y = 0f; if (boatFwd.sqrMagnitude < 1e-4f) boatFwd = Vector3.forward; else boatFwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, boatFwd).normalized;
        Vector3 skiFwd = game.ski != null ? game.ski.forward : boatFwd;
        skiFwd.y = 0f; if (skiFwd.sqrMagnitude < 1e-4f) skiFwd = boatFwd; else skiFwd.Normalize();

        Vector3 camPos, lookPt;
        if (pName == "02_wakecut")
        {
            // Level camera ahead of skier along skiFwd, slightly toward boat side so BOTH straight arms are in clean profile & full head+ski in frame
            lookPt = skierPos + Vector3.up * 0.98f;
            float sideSign = game.sim.x >= 0f ? -1f : 1f;
            camPos = lookPt + skiFwd * 4.55f + right * (sideSign * 1.05f) + Vector3.up * 0.05f;
        }
        else if (pName == "01_pullout")
        {
            // Clear water-side camera (avoids east-bank conifer, zero trees removed) with full head+ski framing
            lookPt = skierPos + Vector3.up * 1.00f;
            float sideSign = game.sim.x >= 0f ? -1f : 1f;
            camPos = skierPos + boatFwd * 4.3f + right * (sideSign * 2.4f) + Vector3.up * 1.15f;
        }
        else
        {
            lookPt = skierPos + Vector3.up * 0.98f;
            float sideSign = game.sim.x >= 0f ? 1f : -1f;
            camPos = skierPos + boatFwd * 4.2f + right * (sideSign * 2.2f) + Vector3.up * 1.15f;
        }

        cam.fieldOfView = 35f;
        cam.nearClipPlane = 0.25f;
        cam.transform.position = camPos;
        cam.transform.LookAt(lookPt);

        var prevRT = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(outDir, pName + ".png"), tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = prevRT;
        UnityEngine.Object.DestroyImmediate(tex);

        Quaternion q = cam.transform.rotation;
        Vector3 e = cam.transform.eulerAngles;
        string entry = $"    {{ \"phase\": \"{pName}\", \"targetZ\": {F(targetZ)}, \"sim_z\": {F(game.sim.z)}, \"sim_x\": {F(game.sim.x)}, \"skier\": [{F(skierPos.x)},{F(skierPos.y)},{F(skierPos.z)}], \"world_position\": [{F(camPos.x)},{F(camPos.y)},{F(camPos.z)}], \"rotation_quat_xyzw\": [{F(q.x)},{F(q.y)},{F(q.z)},{F(q.w)}], \"rotation_euler_deg\": [{F(e.x)},{F(e.y)},{F(e.z)}], \"fov_deg\": 35, \"resolution\": [1280, 720] }}";
        jsonEntries.Add(entry);
        Debug.unityLogger.filterLogType = LogType.Log;
        Debug.Log($"[DiegoPoseCapture208] {pName} simZ={game.sim.z:0.00} simX={game.sim.x:0.00} lean={game.rig.LeanTotalDeg:0.0}");
        Debug.unityLogger.filterLogType = LogType.Warning;
    }

    static void WriteJson(string outDir, string sha)
    {
        var sb = new StringBuilder();
        sb.AppendLine("{");
        sb.AppendLine($"  \"sha\": \"{sha}\",");
        sb.AppendLine("  \"scene\": \"Assets/SkiView/Scenes/SkiViewLake.unity\",");
        sb.AppendLine("  \"seed\": 208217,");
        sb.AppendLine("  \"phases\": [");
        for (int i = 0; i < jsonEntries.Count; i++)
            sb.AppendLine(jsonEntries[i] + (i + 1 < jsonEntries.Count ? "," : ""));
        sb.AppendLine("  ]");
        sb.AppendLine("}");
        File.WriteAllText(Path.Combine(outDir, $"phase_cams_{sha}.json"), sb.ToString());
    }
}
