// K125 skier realism capture (QA only)
using System; using System.IO; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
using UnityEngine.Rendering; using UnityEngine.Rendering.Universal; using SkiView;
public static class KarthikCapture125
{
    const int W = 1920, H = 1080; const string Root = "/workspace/skiview-qa/karthik/125/wip/cap";
    static RenderTexture rt; static Texture2D tex;
    static void Render(Camera cam, string dir, string name)
    {
        cam.aspect = (float)W / H;
        if (rt == null || !rt.IsCreated()) { rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 }; rt.Create(); }
        if (tex == null) tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        bool ok = false;
        try { var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt }; if (RenderPipeline.SupportsRenderRequest(cam, req)) { RenderPipeline.SubmitRenderRequest(cam, req); ok = true; } } catch (Exception e) { Debug.LogWarning("[K125] req " + e.Message); }
        if (!ok) { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
        var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = prev;
        string d = Path.Combine(Root, dir); Directory.CreateDirectory(d); File.WriteAllBytes(Path.Combine(d, name + ".png"), tex.EncodeToPNG());
    }
    static SkiViewGame Open()
    {
        EditorSceneManager.OpenScene(SkiViewBuilder.SCENE);
        var g = UnityEngine.Object.FindFirstObjectByType<SkiViewGame>(); g.autopilot = true; g.bcExtraRise += 0.15f; /* review captures only (Colin +0.15); gameplay default 0.2 */ g.Init();
        int q = Array.FindIndex(QualitySettings.names, n => n.Contains("PC")); if (q >= 0) QualitySettings.SetQualityLevel(q, true);
        return g;
    }
    static void Side(SkiViewGame g, float dist)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        Vector3 s = g.SkierPos; Vector3 f = g.BoatFwd; f.y = 0; f.Normalize(); Vector3 r = Vector3.Cross(Vector3.up, f);
        cam.fieldOfView = 30f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
        cam.transform.position = s + r * dist + Vector3.up * 1.2f; cam.transform.LookAt(s + Vector3.up * 0.9f);
    }
    static void SideV(SkiViewGame g, Vector3 f, float dist)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        Vector3 s = g.SkierPos; Vector3 r = Vector3.Cross(Vector3.up, f).normalized;
        cam.fieldOfView = 30f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
        cam.transform.position = s - r * dist + Vector3.up * 0.8f; cam.transform.LookAt(s + Vector3.up * 0.9f);
    }
    static void Rear(SkiViewGame g, Vector3 f, float dist)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        Vector3 s = g.SkierPos; Vector3 r = Vector3.Cross(Vector3.up, f).normalized;
        cam.fieldOfView = 30f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
        cam.transform.position = s - f * dist + r * dist * 0.45f + Vector3.up * 1.6f; cam.transform.LookAt(s + Vector3.up * 0.8f);
    }
    static void Boat(SkiViewGame g, float dist)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        Vector3 s = g.SkierPos; Vector3 tb = g.BoatPos - s; tb.y = 0; tb.Normalize();
        cam.fieldOfView = 30f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
        cam.transform.position = s + tb * dist + Vector3.up * 2.2f; cam.transform.LookAt(s + Vector3.up * 0.9f);
    }
    /// <summary>REVIEW only: closer chase cam (8.0 m back, 2.6 m up, FOV 46) so graders can see the body. Not a gameplay default.</summary>
    static void Close(SkiViewGame g)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        Vector3 s = g.SkierPos; Vector3 tb = g.BoatPos - s; tb.y = 0; tb.Normalize();
        cam.fieldOfView = 46f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
        cam.transform.position = s + tb * 8.0f + Vector3.up * 2.6f; cam.transform.LookAt(s + Vector3.up * 0.9f);
    }
    /// <summary>Top-down on the ski and feet, for grading binding position and foot angles.</summary>
    static void Top(SkiViewGame g, Vector3 at, Vector3 fwd)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false); fwd.y = 0; fwd.Normalize();
        cam.fieldOfView = 40f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 200f;
        cam.transform.position = at + Vector3.up * 3.4f; cam.transform.rotation = Quaternion.LookRotation(Vector3.down, fwd);
    }
    static Vector3 Feet(SkiViewGame g)
    {
        var a = g.rig != null ? g.rig.animator : null; if (a == null) return g.SkierPos;
        return (a.GetBoneTransform(HumanBodyBones.LeftFoot).position + a.GetBoneTransform(HumanBodyBones.RightFoot).position) * 0.5f;
    }
    static float Torso(SkiViewGame g)
    {
        var a = g.rig.animator; var hp = a.GetBoneTransform(HumanBodyBones.Hips).position; var nk = a.GetBoneTransform(HumanBodyBones.Neck).position;
        Vector3 d = nk - hp; Vector3 f = g.skier.forward; f.y = 0; f.Normalize(); float fwd = Vector3.Dot(d, f);
        return Mathf.Atan2(fwd, d.y) * Mathf.Rad2Deg;   // world, from vertical, + = forward along travel
    }
    static void JumpPart(float dt)
    {
        var j = Open();
        if (j.jumpRamp == null) Debug.LogWarning("[K125] no ramp");
        else
        {
            j.autopilot = false; j.jumpCam = true; j.BeginJumpRun(false); j.jumpCutAt = -4.3f; j.jumpPopAt = 0.86f; j.SimulateFor(dt);
            int k = 0, land = -1, n = 0; Vector3 prevP = j.SkierPos, vel = j.BoatFwd.normalized;
            for (; k < 40 * 30; k++)
            {
                if (land < 0 && j.jphase == SkiViewGame.JPhase.Landing) land = k;
                if (land >= 0 && k > land + 60) break;
                Vector3 pp = j.SkierPos; if (k < 300) { j.SimulateFor(dt); prevP = pp; continue; } Vector3 v = pp - prevP; v.y = 0; prevP = pp; if (v.sqrMagnitude > 1e-6f) vel = Vector3.Lerp(vel, v.normalized, 0.3f).normalized;
                if (n == 10 || n == 100) { Top(j, Feet(j), vel); Render(j.cam, "topdown", $"jump_t{n:0000}"); }
                SideV(j, vel, 5.5f); Render(j.cam, "jump_side", $"j{n:0000}");
                if (j.jphase == SkiViewGame.JPhase.Flight || j.jphase == SkiViewGame.JPhase.Ramp) { Rear(j, vel, 7f); Render(j.cam, "jump_rear", $"r{n:0000}"); }
                Debug.Log($"[K125] jump f={n} phase={j.jphase} T={j.JumpT:0.00} pos={j.SkierPos} knee={j.rig.KneeDeg:0} torsoW={Torso(j):0} trimTarget={j.TorsoWorldDeg:0} jumpPitchDeg={j.rig.jumpPitchDeg:0.0} rootPitchW={-Mathf.Asin(Mathf.Clamp(j.skier.forward.y,-1f,1f))*Mathf.Rad2Deg:0.0} clear={j.rig.WaterClearance:0.00} {j.rig.Debug_}"); n++;
                j.SimulateFor(dt);
            }
            Debug.Log($"[K125] jump frames={n} land={land}");
        }
    }
    static string SlLine(SkiViewGame g, SkierRig rig, int i, int b)
    {
        string x = "";
        if (rig != null && rig.animator != null)
        {
            var a = rig.animator; float hy = a.GetBoneTransform(HumanBodyBones.Hips).position.y, sy = (a.GetBoneTransform(HumanBodyBones.LeftUpperArm).position.y + a.GetBoneTransform(HumanBodyBones.RightUpperArm).position.y) * 0.5f;
            var hl = a.GetBoneTransform(HumanBodyBones.LeftHand).position; var hr = a.GetBoneTransform(HumanBodyBones.RightHand).position; var hd = a.GetBoneTransform(HumanBodyBones.Head).position;
            float hb = g.handle != null ? Mathf.Min(Vector3.Distance(hl, g.handle.position), Vector3.Distance(hr, g.handle.position)) : -1f;
            x = $" torsoW={rig.TorsoWorldDeg:0} hipTrim={rig.HipTrim:0} knee={rig.KneeDeg:0}/{rig.KneeRDeg:0} want={rig.KneeWant:0} hip={rig.HipDeg:0} want={rig.HipWant:0} handLrel={(hl.y-hy):0.00}/{(hl.y-sy):0.00} handRrel={(hr.y-hy):0.00}/{(hr.y-sy):0.00} headAboveHand={(hd.y-Mathf.Max(hl.y,hr.y)):0.00} relL={rig.ReleaseL:0.00} relR={rig.ReleaseR:0.00} handleDist={hb:0.00} {rig.Debug_}";
        }
        return $"[K125] slalom f={i} nextBuoy={b} pos={g.SkierPos} lean={(rig ? rig.LeanTotalDeg : -1):0.0} mode={g.mode}{x}";
    }
    static void Dump(Transform t, string pre, Transform rel)
    {
        string bb = ""; var r = t.GetComponent<Renderer>(); if (r != null) { var b = r.bounds; bb = $" bounds c={rel.InverseTransformPoint(b.center)} min={rel.InverseTransformPoint(b.min)} max={rel.InverseTransformPoint(b.max)} on={r.enabled && t.gameObject.activeInHierarchy}"; }
        Debug.Log($"[K125] tree {pre}{t.name} lp={rel.InverseTransformPoint(t.position)}{bb}");
        for (int k = 0; k < t.childCount; k++) Dump(t.GetChild(k), pre + "  ", rel);
    }
    /// <summary>No renders: slalom telemetry and the ski hierarchy only (fast check before a capture).</summary>
    public static void SlalomProbe()
    {
        float dt = 1f / 30f; var g = Open();
        var rig0 = UnityEngine.Object.FindFirstObjectByType<SkierRig>(); if (rig0 != null && rig0.frontBoot != null) Dump(rig0.frontBoot.parent, "", rig0.frontBoot.parent);
        for (float t = 0; t < 400f && !(g.mode == SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt) g.SimulateFor(dt);
        for (int i = 0; i < 30 * 25; i++) { int b = g.sim.nextBuoy; if (b >= 7) break; if (i % 3 == 0) Debug.Log(SlLine(g, UnityEngine.Object.FindFirstObjectByType<SkierRig>(), i, b)); g.SimulateFor(dt); }
        Debug.Log("[K125] done");
    }
    /// <summary>Gear gate: renders only buoys 1-2 (side, close, boat, rear) plus top-down frames on the glide and at the ball.</summary>
    public static void SlalomQuick()
    {
        float dt = 1f / 30f; var g = Open();
        for (float t = 0; t < 400f && !(g.mode == SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt) g.SimulateFor(dt);
        int shots = 0;
        for (int i = 0; i < 30 * 12 && g.sim.nextBuoy <= 2; i++)
        {
            int b = g.sim.nextBuoy; bool atBall = Mathf.Abs(g.sim.Lateral) > 0.8f * SkierSim.BUOY_OFFSET;
            if (i == 15) { Top(g, Feet(g), g.skier.forward); Render(g.cam, "quick", $"top_glide_{i:0000}"); Close(g); Render(g.cam, "quick", $"close_glide_{i:0000}"); }
            if (atBall && b >= 1 && i % 6 == 0 && shots < 12)
            {
                shots++; Side(g, 7f); Render(g.cam, "quick", $"side_{i:0000}"); Close(g); Render(g.cam, "quick", $"close_{i:0000}");
                Top(g, Feet(g), g.skier.forward); Render(g.cam, "quick", $"top_{i:0000}");
            }
            Debug.Log(SlLine(g, g.rig, i, b)); g.SimulateFor(dt);
        }
        Debug.Log("[K125] done");
    }
    public static void SlalomOnly() { RunSlalom(); }
    public static void Run()
    {
        float dt = 1f / 30f;
        JumpPart(dt);
        RunSlalom();
    }
    public static void JumpOnly() { JumpPart(1f / 30f); Debug.Log("[K125] done"); }
    static void RunSlalom()
    {
        float dt = 1f / 30f;
        var g = Open(); {
        for (float t = 0; t < 400f && !(g.mode == SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero && g.passes >= 0 && g.mode == SkiViewGame.Mode.Pass); t += dt) g.SimulateFor(dt);
        int i = 0, exitN = 0; int lastB = g.sim.nextBuoy;
        for (; i < 30 * 25; i++)
        {
            int b = g.sim.nextBuoy;
            if (b >= 7 && i > 0 && exitN++ > 75) break;   // run on through the exit gate
            // buoys 1-6 (at the ball) and both gates only, to keep the shared box free
            bool atBall = Mathf.Abs(g.sim.Lateral) > 0.72f * SkierSim.BUOY_OFFSET, gate = b <= 1 && Mathf.Abs(g.sim.Lateral) < 3f || b >= 7;
            if ((atBall || gate) && i % 3 == 0)
            {
                Side(g, 7f); Render(g.cam, "slalom_seq", $"s{i:0000}");
                Boat(g, 9f); Render(g.cam, "slalom_boat", $"b{i:0000}");
                Close(g); Render(g.cam, "slalom_close", $"c{i:0000}");
                if (atBall && i % 6 == 0) { var tv = g.skier.forward; tv.y = 0; Rear(g, tv.normalized, 9f); Render(g.cam, "slalom_rear", $"q{i:0000}"); }
            }
            if (i == 20 || i == 40) { Top(g, Feet(g), g.skier.forward); Render(g.cam, "topdown", $"slalom_t{i:0000}"); }
            var rig = g.GetComponentInChildren<SkierRig>(true) ?? UnityEngine.Object.FindFirstObjectByType<SkierRig>();
            Debug.Log(SlLine(g, rig, i, b));
            g.SimulateFor(dt);
        }
        Debug.Log($"[K125] slalom frames={i}"); }
        Debug.Log("[K125] done");
    }
    /// <summary>URP in-engine hair / helmet sheet for Holly (sheet A): 6 orbit views of the head, slalom hair then jump helmet.
    /// Run: -executeMethod KarthikCapture125.HairSheet  -> wip/cap/hair_urp/</summary>
    public static void HairSheet()
    {
        float dt = 1f / 30f;
        var g = Open();
        for (float t = 0; t < 60f && g.mode != SkiViewGame.Mode.Pass; t += dt) g.SimulateFor(dt);
        for (int i = 0; i < 45; i++) g.SimulateFor(dt);
        Sheet(g, "slalom");
        g.SetJumpGear(true); g.SimulateFor(dt);
        Sheet(g, "jump");
        g.SetJumpGear(false);
        Debug.Log("[K125] hairsheet done");
    }
    static void Sheet(SkiViewGame g, string tag)
    {
        var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);
        var head = g.rig.animator.GetBoneTransform(HumanBodyBones.Head);
        Vector3 c = head.position + Vector3.up * 0.08f; Vector3 f = g.BoatFwd; f.y = 0; f.Normalize();
        cam.fieldOfView = 22f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 2000f;
        foreach (var a in new[] { 0, 45, 90, 135, 180, 270 })
        {
            Vector3 d = Quaternion.AngleAxis(a, Vector3.up) * f;
            cam.transform.position = c + d * 1.1f + Vector3.up * 0.12f; cam.transform.LookAt(c);
            Render(cam, "hair_urp", $"{tag}_{a:000}");
        }
    }
}
