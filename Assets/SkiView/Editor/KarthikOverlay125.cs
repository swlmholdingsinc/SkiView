// #125 Scott acceptance: render our skier through a full pass with a camera matched to Ray's master reference, log events and
// projected 2D joint keypoints per frame. Python (overlay/overlay.py) time-warps to the reference timeline and builds the videos.
// Input  : /workspace/skiview-qa/karthik/125/overlay/cam.json  {"mode":"boat"|"side"|"fixed","height":m,"distance":m,"fov":deg,"lateral":m,"w":640,"h":360,"fps":30}
// Output : overlay/ours/f00000.png ..., overlay/ours_keypoints.jsonl, overlay/ours_events.json
using System; using System.IO; using System.Text; using System.Collections.Generic; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
using UnityEngine.Rendering; using UnityEngine.Rendering.Universal; using SkiView;
public static class KarthikOverlay125
{
    // PM 8:10: hand-skin stretch on LOD0 (edges whose both verts have >0.2 weight on this side's hand/finger bones), baked vs bind
    static string HandStretch(Animator an, bool left)
    {
        SkinnedMeshRenderer smr = null; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) smr = r;
        if (smr == null) return "stretch=n/a";
        var m = smr.sharedMesh; var bones = smr.bones; var hand = new bool[bones.Length];
        for (int b = 0; b < bones.Length; b++) { var n = bones[b] ? bones[b].name : ""; hand[b] = n.Contains(left ? "LeftHand" : "RightHand"); }
        var bw = m.boneWeights; var sel = new bool[bw.Length];
        for (int v = 0; v < bw.Length; v++) { var w = bw[v]; float h = (hand[w.boneIndex0] ? w.weight0 : 0) + (hand[w.boneIndex1] ? w.weight1 : 0) + (hand[w.boneIndex2] ? w.weight2 : 0) + (hand[w.boneIndex3] ? w.weight3 : 0); sel[v] = h > 0.2f; }
        var baked = new Mesh(); smr.BakeMesh(baked, true); var pv = baked.vertices; var rv = m.vertices; var t = m.triangles;
        int c15 = 0, c2 = 0, n0 = 0; float mx = 0f; var seen = new HashSet<long>();
        for (int k = 0; k < t.Length; k += 3) for (int e = 0; e < 3; e++) { int a = t[k + e], b2 = t[k + (e + 1) % 3]; if (!sel[a] || !sel[b2]) continue; long key = a < b2 ? ((long)a << 32) | (uint)b2 : ((long)b2 << 32) | (uint)a; if (!seen.Add(key)) continue;
            float r0 = (rv[a] - rv[b2]).magnitude; if (r0 < 1e-5f) continue; float q = (pv[a] - pv[b2]).magnitude / r0; n0++; if (q > 1.5f) c15++; if (q > 2f) c2++; if (q > mx) mx = q; }
        UnityEngine.Object.DestroyImmediate(baked);
        return $"stretch edges={n0} >1.5={c15} >2={c2} max={mx:F2}";
    }
    static readonly string Dir = (Environment.GetEnvironmentVariable("K125_OUT") ?? "/workspace/skiview-qa/karthik/125/overlay");
    [Serializable] class Cam { public string mode = "boat"; public float height = 2.2f, distance = 9f, fov = 30f, lateral = 0f; public int w = 640, h = 360; public float fps = 30f; public float seconds = 30f; }
    static readonly (string n, HumanBodyBones b)[] J = {
        ("head", HumanBodyBones.Head), ("neck", HumanBodyBones.Neck), ("hips", HumanBodyBones.Hips),
        ("l_shoulder", HumanBodyBones.LeftUpperArm), ("r_shoulder", HumanBodyBones.RightUpperArm), ("l_elbow", HumanBodyBones.LeftLowerArm), ("r_elbow", HumanBodyBones.RightLowerArm),
        ("l_wrist", HumanBodyBones.LeftHand), ("r_wrist", HumanBodyBones.RightHand), ("l_hip", HumanBodyBones.LeftUpperLeg), ("r_hip", HumanBodyBones.RightUpperLeg),
        ("l_knee", HumanBodyBones.LeftLowerLeg), ("r_knee", HumanBodyBones.RightLowerLeg), ("l_ankle", HumanBodyBones.LeftFoot), ("r_ankle", HumanBodyBones.RightFoot) };
    public static void Run()
    {
        var c = File.Exists(Dir + "/cam.json") ? JsonUtility.FromJson<Cam>(File.ReadAllText(Dir + "/cam.json")) : new Cam();
        Directory.CreateDirectory(Dir + "/ours");
        EditorSceneManager.OpenScene(SkiViewBuilder.SCENE);
        var g = UnityEngine.Object.FindFirstObjectByType<SkiViewGame>(); g.autopilot = true; g.bcExtraRise += 0.15f; int oldMph = PlayerPrefs.GetInt(SkiViewGame.MPH_PREF, 34), oldRope = PlayerPrefs.GetInt(SkiViewGame.ROPE_PREF, 0); PlayerPrefs.SetInt(SkiViewGame.MPH_PREF, 36); PlayerPrefs.SetInt(SkiViewGame.ROPE_PREF, SkiViewGame.SETUP_ROPES - 1); /* master: 58 km/h, 41 off (review capture only; restored below) */ g.Init();
        int q = Array.FindIndex(QualitySettings.names, n => n.Contains("PC")); if (q >= 0) QualitySettings.SetQualityLevel(q, true);
        float dt = 1f / c.fps;
        for (float t = 0; t < 400f && !(g.mode == SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt) g.SimulateFor(dt);
        var rt = new RenderTexture(c.w, c.h, 24, RenderTextureFormat.ARGB32); rt.Create(); var tex = new Texture2D(c.w, c.h, TextureFormat.RGB24, false);
        var kp = new StringBuilder(); var ev = new List<string>();
        float prevLean = 0f, prevLat = 0f, prevLatV = 0f; int lastB = g.sim.nextBuoy; int n = (int)(c.seconds * c.fps);
        for (int i = 0; i < n; i++)
        {
            if (i > 0 && i % 100 == 0) { Resources.UnloadUnusedAssets(); GC.Collect(); }   // run20 was OOM-killed at f729 (6 GB RSS)
            if (i > 0 && i % 30 == 0) { File.WriteAllText(Dir + "/ours_keypoints.jsonl", kp.ToString()); File.WriteAllText(Dir + "/ours_events.json", "[\n" + string.Join(",\n", ev) + "\n]\n"); }   // flush: runs have died before the end
            float t = i * dt; var rig = g.rig; int b = g.sim.nextBuoy;
            // events (our side): gate/buoy passes, edge change (lean sign flip), apex (|lateral| max), turn finish (lateral velocity flips toward centre), pull
            float lean = g.LeanDeg, lat = g.sim.Lateral, latV = g.sim.LateralVel;
            if (b != lastB) ev.Add($"{{\"t\":{t:0.000},\"f\":{i},\"event\":\"buoy_pass\",\"buoy\":{lastB}}}");
            if (i > 0 && Mathf.Sign(lean) != Mathf.Sign(prevLean) && Mathf.Abs(lean - prevLean) > 0.01f) ev.Add($"{{\"t\":{t:0.000},\"f\":{i},\"event\":\"edge_change\",\"buoy\":{b}}}");
            if (i > 0 && Mathf.Sign(latV) != Mathf.Sign(prevLatV) && Mathf.Abs(lat) > 3f) ev.Add($"{{\"t\":{t:0.000},\"f\":{i},\"event\":\"apex\",\"buoy\":{b}}}");
            if (i > 0 && Mathf.Abs(prevLat) > 3f && Mathf.Abs(lat) <= 3f) ev.Add($"{{\"t\":{t:0.000},\"f\":{i},\"event\":\"wake_cross\",\"buoy\":{b}}}");
            prevLean = lean; prevLat = lat; prevLatV = latV; lastB = b;
            // camera matched to the reference
            var cam = g.cam; g.cameraFollow = false; g.ApplyVisuals(false);   /* per frame again: once-only let the game camera settings (FOV) win, skier tiny in run21 */ cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f; cam.aspect = (float)c.w / c.h;
            Vector3 s = g.SkierPos;
            // MASTER-PASS v2.3 per-event zoom: buoys ~32° HFOV at ~13 m, wakes/gates ~40° at ~12 m (review capture only)
            float zb = Mathf.InverseLerp(4f, 9f, Mathf.Abs(lat)); float hfov = (b < 1 && rig != null && rig.TurnW > 0.05f) ? 42f : (b < 1 ? Mathf.Lerp(30f, 42f, zb) : 27f); c.distance = 11f;   /* run25 PM: master view wins - boat-mounted camera; FOV read from master skier scale: B1 reach ~42 deg, B2 ~26-27 deg */   /* run25: 27 deg everywhere so crouched full body is >=200 px */   /* run23: tighter (range 27-44, 11-13 m back) so the full body is >=200 px at every graded event; capture only */
            cam.aspect = (float)c.w / c.h; cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(hfov * 0.5f * Mathf.Deg2Rad) / cam.aspect) * Mathf.Rad2Deg;
            if (c.mode == "side") { Vector3 f = g.BoatFwd; f.y = 0; f.Normalize(); Vector3 r = Vector3.Cross(Vector3.up, f); cam.transform.position = s + r * c.distance + Vector3.up * c.height; cam.transform.LookAt(s + Vector3.up * 0.9f); }
            else if (c.mode == "fixed") { Vector3 bp = g.BoatPos; Vector3 f = g.BoatFwd; f.y = 0; f.Normalize(); cam.transform.position = new Vector3(c.lateral, c.height, s.z + c.distance); cam.transform.LookAt(s + Vector3.up * 0.9f); }
            else { Vector3 bp = g.BoatPos; Vector3 bf = g.BoatFwd; bf.y = 0; bf.Normalize(); cam.transform.position = bp - bf * 1.5f + Vector3.up * 2.4f; cam.transform.LookAt(s + Vector3.up * 0.7f); }   /* run25: camera ON the boat stern like the master (handheld from the boat) */
            foreach (var smr in g.skier.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.forceMatrixRecalculationPerRender = true;   // run25 ROOT CAUSE: edit-mode capture has no player loop, so skinning stayed stale while bone-parented gloves/boots moved
            string dwF = (rig != null && rig.animator != null) ? KarthikDrawn125.Fields(g, rig.animator, cam, c.h + 0 * (KarthikDrawn125.W = c.w)) : "";   // PM 1:31 drawn pose, measured right before render
            if (rig != null && rig.animator != null && (i == 199 || i == 264 || i == 277 || i == 287 || i == 313)) System.IO.File.AppendAllText(Dir + "/near_head.txt", $"f{i}: {KarthikDrawn125.Near(g, rig.animator)}\n{KarthikDrawn125.Lump(g, rig.animator, KarthikDrawn125.Centroids(g, rig.animator))}");
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, c.w, c.h), 0, 0); tex.Apply(); RenderTexture.active = prev;
            File.WriteAllBytes($"{Dir}/ours/f{i:00000}.png", tex.EncodeToPNG());
            if (i == 199) File.WriteAllText(Dir + "/active_meshes.txt", KarthikDrawn125.Meshes(g));
            if (i == 200 || i == 275 || i == 287) KarthikDiag125.Dump(g, cam, Dir, i);   // run25 skinning diagnosis
            if (i % 5 == 0 && s.sqrMagnitude > 0f)   // run25: 3/4 top-down QA still (feet in boots, handle grip); camera restored before keypoints
            {
                var cp = cam.transform.position; var cr = cam.transform.rotation; float cf = cam.fieldOfView; Vector3 bf3 = g.BoatFwd; bf3.y = 0; bf3.Normalize(); Vector3 rt3 = Vector3.Cross(Vector3.up, bf3);
                cam.transform.position = s + Vector3.up * 3.2f + rt3 * 2.2f + bf3 * 2.2f; cam.transform.LookAt(s + Vector3.up * 0.6f); cam.fieldOfView = 45f;
                var req3 = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req3)) RenderPipeline.SubmitRenderRequest(cam, req3); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                var pv3 = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, c.w, c.h), 0, 0); tex.Apply(); RenderTexture.active = pv3;
                Directory.CreateDirectory($"{Dir}/ours34"); File.WriteAllBytes($"{Dir}/ours34/f{i:00000}.png", tex.EncodeToPNG());
                cam.transform.position = cp; cam.transform.rotation = cr; cam.fieldOfView = cf;
            }
            if ((i == 199 || i == 230 || i == 264 || i == 277 || i == 287 || i == 313) && rig != null && rig.animator != null)   // PM 3:25: tight hand/handle close-ups for palm up/down
            {
                var cp = cam.transform.position; var cr = cam.transform.rotation; float cf = cam.fieldOfView; Vector3 bfh = g.BoatFwd; bfh.y = 0; bfh.Normalize();
                foreach (var hb in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                {
                    var ht = rig.animator.GetBoneTransform(hb); if (ht == null) continue; var hp = ht.position;
                    foreach (var vw in new[] { "boat", "above" })
                    {
                        cam.transform.position = vw == "boat" ? hp + bfh * 0.55f + Vector3.up * 0.15f : hp + Vector3.up * 0.6f + bfh * 0.05f; cam.transform.LookAt(hp); cam.fieldOfView = 35f;
                        var reqH = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                        if (RenderPipeline.SupportsRenderRequest(cam, reqH)) RenderPipeline.SubmitRenderRequest(cam, reqH); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                        var pvH = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, c.w, c.h), 0, 0); tex.Apply(); RenderTexture.active = pvH;
                        Directory.CreateDirectory($"{Dir}/hands"); File.WriteAllBytes($"{Dir}/hands/f{i:00000}_{hb}_{vw}.png", tex.EncodeToPNG());
                    }
                    { var la = rig.animator.GetBoneTransform(hb == HumanBodyBones.LeftHand ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); var mp = rig.animator.GetBoneTransform(hb == HumanBodyBones.LeftHand ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                      float wb = (la && mp) ? Vector3.Angle(hp - la.position, mp.position - hp) : -1f; File.AppendAllText($"{Dir}/hands/axes.txt", $"f{i} {hb} wristBend={wb:F1} {HandStretch(rig.animator, hb == HumanBodyBones.LeftHand)}\n"); }
                    File.AppendAllText($"{Dir}/hands/axes.txt", $"f{i} {hb} up.y={ht.up.y:F2} fwd.y={ht.forward.y:F2} right.y={ht.right.y:F2} distHandle={(g.handle ? Vector3.Distance(hp, g.handle.position) : -1f):F2}\n");
                }
                cam.transform.position = cp; cam.transform.rotation = cr; cam.fieldOfView = cf;
            }
            if ((i == 200 || i == 285) && g.ski != null)   // PM 2:35: straight down at the ski, body hidden, ankles/boots logged in this view
            {
                var cp = cam.transform.position; var cr = cam.transform.rotation; float cf = cam.fieldOfView;
                Vector3 sf = g.ski.forward; sf.y = 0; sf.Normalize();
                var bm = g.rig != null && g.rig.frontBoot ? (g.rig.frontBoot.position + g.rig.rearBoot.position) * 0.5f : g.ski.position; cam.transform.position = new Vector3(bm.x, g.ski.position.y + 1.6f, bm.z); cam.transform.rotation = Quaternion.LookRotation(Vector3.down, sf); cam.fieldOfView = 40f;
                var hidden = new List<Renderer>(); foreach (var smr in g.skier.GetComponentsInChildren<SkinnedMeshRenderer>(false)) if (smr.enabled) { smr.enabled = false; hidden.Add(smr); }
                var reqT = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, reqT)) RenderPipeline.SubmitRenderRequest(cam, reqT); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                var pvT = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, c.w, c.h), 0, 0); tex.Apply(); RenderTexture.active = pvT;
                File.WriteAllBytes($"{Dir}/top_f{i}.png", tex.EncodeToPNG());
                var an = rig != null ? rig.animator : null; if (an != null) { var a1 = KarthikDrawn125.VP(cam, c.w, c.h, an.GetBoneTransform(HumanBodyBones.LeftFoot).position); var a2 = KarthikDrawn125.VP(cam, c.w, c.h, an.GetBoneTransform(HumanBodyBones.RightFoot).position); File.AppendAllText(Dir + "/top_ankles.txt", $"f{i} ankleL {a1.x:0},{c.h - a1.y:0} ankleR {a2.x:0},{c.h - a2.y:0}{KarthikDrawn125.Sockets(g, an, cam, c.w, c.h)}\n"); }
                foreach (var r in hidden) r.enabled = true;
                cam.transform.position = cp; cam.transform.rotation = cr; cam.fieldOfView = cf;
            }
            // keypoints in image pixels (top-left origin)
            kp.Append($"{{\"f\":{i},\"t\":{t:0.000},\"buoy\":{b},\"lean\":{(rig ? rig.LeanTotalDeg : 0):0.0},\"knee\":{(rig ? rig.KneeDeg : 0):0},\"kneeR\":{(rig ? rig.KneeRDeg : 0):0},\"hip\":{(rig ? rig.HipDeg : 0):0},\"relL\":{(rig ? rig.ReleaseL : 0):0.00},\"relR\":{(rig ? rig.ReleaseR : 0):0.00},\"hfov\":{hfov:0.0},\"tau\":{(rig ? rig.ballTau : 0):0.00},\"speed\":{g.BoatSpeed:0.00},\"g0\":[{KarthikDrawn125.VP(cam, c.w, c.h, g.GlovePos125(0)).x:0.0},{KarthikDrawn125.VP(cam, c.w, c.h, g.GlovePos125(0)).y:0.0}],\"g1\":[{KarthikDrawn125.VP(cam, c.w, c.h, g.GlovePos125(1)).x:0.0},{KarthikDrawn125.VP(cam, c.w, c.h, g.GlovePos125(1)).y:0.0}],\"skiTip\":[{(g.ski ? KarthikDrawn125.VP(cam, c.w, c.h, g.ski.position + g.ski.forward * 0.84f).x : 0f):0.0},{(g.ski ? KarthikDrawn125.VP(cam, c.w, c.h, g.ski.position + g.ski.forward * 0.84f).y : 0f):0.0}],\"skiTail\":[{(g.ski ? KarthikDrawn125.VP(cam, c.w, c.h, g.ski.position - g.ski.forward * 0.84f).x : 0f):0.0},{(g.ski ? KarthikDrawn125.VP(cam, c.w, c.h, g.ski.position - g.ski.forward * 0.84f).y : 0f):0.0}],\"skiRoll\":{(g.ski ? Vector3.Angle(g.ski.up, Vector3.up) : 0f):0.0},\"skinFootL\":{g.SkinBoneErr125(HumanBodyBones.LeftFoot):0.000},\"skinFootR\":{g.SkinBoneErr125(HumanBodyBones.RightFoot):0.000},\"skinHandL\":{g.SkinBoneErr125(HumanBodyBones.LeftHand):0.000},\"skinHandR\":{g.SkinBoneErr125(HumanBodyBones.RightHand):0.000},\"headY\":{(rig && rig.animator && rig.animator.GetBoneTransform(HumanBodyBones.Head) ? rig.animator.GetBoneTransform(HumanBodyBones.Head).position.y : 0f):0.000},\"hdL\":{g.HandleDistL125:0.000},\"hdR\":{g.HandleDistR125:0.000},\"footErr\":{(rig ? Mathf.Max(rig.FootErrF, rig.FootErrR) : 0):0.000}");
            if (rig != null && rig.animator != null) foreach (var (nm, bb) in J) { var tr = rig.animator.GetBoneTransform(bb); if (tr == null) continue; var p = KarthikDrawn125.VP(cam, c.w, c.h, tr.position); kp.Append($",\"{nm}\":[{p.x:0.0},{(c.h - p.y):0.0}]"); }
            kp.Append(dwF); if (rig != null && rig.animator != null) kp.Append(KarthikDrawn125.Sockets(g, rig.animator, cam, c.w, c.h)); if (rig != null && rig.animator != null) { var hb = rig.animator.GetBoneTransform(HumanBodyBones.Head); Transform ht = null; if (hb) foreach (var t2 in hb.GetComponentsInChildren<Transform>()) if (t2.name.Contains("HeadTop")) { ht = t2; break; } if (hb && ht) kp.Append($",\"headTopY\":{ht.position.y:0.000},\"headCtrY\":{((hb.position + ht.position) * 0.5f).y:0.000},\"waterY\":0.000"); }
            if (rig != null) kp.Append($",\"pivotW\":{rig.PivotW:0.00},\"twistL\":{rig.TwistL:0.0},\"twistR\":{rig.TwistR:0.0},\"relB1\":{rig.RelB1:0.00},\"b1Slide\":{rig.B1Slide:0.000}"); kp.Append("}\n");
            g.SimulateFor(dt);
            if (b >= 7 && Mathf.Abs(g.sim.Lateral) < 1f && i > 60 && ev.Exists(e => e.Contains("\"buoy\":7"))) { n = Math.Min(n, i + (int)(2f * c.fps)); }
        }
        File.WriteAllText(Dir + "/ours_keypoints.jsonl", kp.ToString());
        File.WriteAllText(Dir + "/ours_events.json", "[\n" + string.Join(",\n", ev) + "\n]\n");
        PlayerPrefs.SetInt(SkiViewGame.MPH_PREF, oldMph); PlayerPrefs.SetInt(SkiViewGame.ROPE_PREF, oldRope); PlayerPrefs.Save();
        Debug.Log($"[K125] overlay frames={n} events={ev.Count} done");
    }
}
