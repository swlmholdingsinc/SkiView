using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Side-view feet/ski captures for the 210 front-binding fix. Editor-only. Never -nographics.</summary>
public static class SkiView210FeetCap
{
    public const string OutDir = @"C:\Users\BHeus\SWLM-Archives-inbox\r6b23\build210final";

    public static void Capture()
    {
        EditorSceneManager.OpenScene(SkiViewBuilder.SCENE);
        var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
        g.autopilot = true;
        g.Init();
        if (g.AthleteIdx != 0) g.SetAthlete(0);
        int q = System.Array.FindIndex(QualitySettings.names, n => n.Contains("PC"));
        if (q >= 0) QualitySettings.SetQualityLevel(q, true);
        float dt = 1f / 30f;
        for (float t = 0; t < 400f && !(g.mode == SkiView.SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt)
            g.SimulateFor(dt);
        // Standing / early-pass athletic stance (lowest lean in the first second of the pass)
        float bestLean = 999f; int bestI = 0;
        const int standN = 30 * 4;
        var standSnap = new System.Collections.Generic.List<int>();
        for (int i = 0; i < standN; i++)
        {
            g.SimulateFor(dt);
            float ln = g.rig != null ? Mathf.Abs(g.rig.LeanTotalDeg) : 99f;
            if (ln < bestLean) { bestLean = ln; bestI = i; }
        }
        // we already advanced standN frames; cannot rewind, so take the current if lean is modest, else keep going was wrong.
        // Re-init and advance to Pass + bestI + 1
        g.Init();
        if (g.AthleteIdx != 0) g.SetAthlete(0);
        for (float t = 0; t < 400f && !(g.mode == SkiView.SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt)
            g.SimulateFor(dt);
        for (int i = 0; i <= bestI; i++) g.SimulateFor(dt);
        Directory.CreateDirectory(OutDir);
        LogFeet(g, "stand");
        FrameFeet(g);
        Write(g.cam, Path.Combine(OutDir, "feet-210-final-stand.png"));
        // Slalom lean: advance to a high-lean apex
        bool got = false;
        for (int i = 0; i < 30 * 25; i++)
        {
            g.SimulateFor(dt);
            if (g.rig != null && Mathf.Abs(g.rig.LeanTotalDeg) >= 42f && g.sim.nextBuoy >= 1)
            { got = true; break; }
        }
        LogFeet(g, got ? "lean" : "lean-fallback");
        FrameFeet(g);
        Write(g.cam, Path.Combine(OutDir, "feet-210-final-lean.png"));
        Debug.Log("[SkiView] 210 feet captures written in " + OutDir + " standLean=" + bestLean.ToString("0.0") + " leanGot=" + got);
    }

    static void LogFeet(SkiView.SkiViewGame g, string tag)
    {
        var rig = g.rig; var skiT = g.ski; var an = rig != null ? rig.animator : null;
        var lF = an != null ? an.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
        var lT = an != null ? an.GetBoneTransform(HumanBodyBones.LeftToes) : null;
        string s = "[210-feet] " + tag + " lean=" + (rig != null ? rig.LeanTotalDeg.ToString("0.0") : "-") + " buoy=" + (g.sim != null ? g.sim.nextBuoy : -1);
        if (skiT != null && rig != null && rig.frontBoot != null)
        {
            s += " frontHeelZ=" + skiT.InverseTransformPoint(rig.frontBoot.position).z.ToString("0.000");
            s += " rearHeelZ=" + skiT.InverseTransformPoint(rig.rearBoot.position).z.ToString("0.000");
            if (lF) s += " lFootZ=" + skiT.InverseTransformPoint(lF.position).z.ToString("0.000");
            if (lT) s += " lToesZ=" + skiT.InverseTransformPoint(lT.position).z.ToString("0.000");
            var rF = an.GetBoneTransform(HumanBodyBones.RightFoot);
            var rT = an.GetBoneTransform(HumanBodyBones.RightToes);
            if (rF) s += " rFootZ=" + skiT.InverseTransformPoint(rF.position).z.ToString("0.000");
            if (rT) s += " rToesZ=" + skiT.InverseTransformPoint(rT.position).z.ToString("0.000");
            foreach (var mf in skiT.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.name.StartsWith("BindingsV3_LOD0")) continue;
                var b = mf.sharedMesh.bounds;
                float zmin=1e9f,zmax=-1e9f;
                foreach (var corner in new[]{ new Vector3(b.min.x,b.min.y,b.min.z), new Vector3(b.min.x,b.min.y,b.max.z), new Vector3(b.min.x,b.max.y,b.min.z), new Vector3(b.min.x,b.max.y,b.max.z), new Vector3(b.max.x,b.min.y,b.min.z), new Vector3(b.max.x,b.min.y,b.max.z), new Vector3(b.max.x,b.max.y,b.min.z), new Vector3(b.max.x,b.max.y,b.max.z)})
                { float z = skiT.InverseTransformPoint(mf.transform.TransformPoint(corner)).z; if (z<zmin) zmin=z; if (z>zmax) zmax=z; }
                s += " bindMeshZ=" + zmin.ToString("0.000") + ".." + zmax.ToString("0.000");
            }
        }
        Debug.Log(s);
    }

    static void FrameFeet(SkiView.SkiViewGame g)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        var skiT = g.ski;
        Vector3 mid = skiT != null && g.rig != null && g.rig.frontBoot != null && g.rig.rearBoot != null
            ? (g.rig.frontBoot.position + g.rig.rearBoot.position) * 0.5f + skiT.up * 0.08f
            : g.SkierPos + Vector3.up * 0.2f;
        Vector3 f = g.skier.forward; f.y = 0; if (f.sqrMagnitude < 1e-6f) f = g.BoatFwd; f.y = 0; f.Normalize();
        Vector3 r = Vector3.Cross(Vector3.up, f).normalized;
        cam.fieldOfView = 32f; cam.nearClipPlane = 0.08f; cam.farClipPlane = 2000f;
        cam.transform.position = mid + r * 2.6f + Vector3.up * 0.62f - f * 0.2f;
        cam.transform.LookAt(mid);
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
        catch (System.Exception e) { Debug.LogWarning("[210-feet] capture req " + e.Message); }
        if (!ok) { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = prev;
        File.WriteAllBytes(dest, tex.EncodeToPNG());
        Debug.Log("[SkiView] wrote " + dest + " bytes=" + new FileInfo(dest).Length);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
    }
}
