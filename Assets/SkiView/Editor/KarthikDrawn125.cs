using System.Collections.Generic; using System.Text; using UnityEngine; using SkiView;
// run25 PM 1:31: measure what is DRAWN (baked skinned mesh) vs the rig bones / handle / boots, right before render
public static class KarthikDrawn125
{
    static Mesh baked;
    static readonly HumanBodyBones[] B = { HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };
    static readonly string[] N = { "HandL", "HandR", "FootL", "FootR" };
    public static Dictionary<string, Vector3> Centroids(SkiViewGame g, Animator an)
    {
        var res = new Dictionary<string, Vector3>(); var sum = new Vector3[4]; var cnt = new int[4];
        if (baked == null) baked = new Mesh();
        foreach (var smr in g.skier.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (!smr.enabled || smr.name.Contains("Hair") || smr.sharedMesh == null) continue;
            var bones = smr.bones; var own = new int[bones.Length];
            for (int k = 0; k < bones.Length; k++) { own[k] = -1; if (bones[k] == null) continue; for (int j = 0; j < 4; j++) { var bt = an.GetBoneTransform(B[j]); if (bt != null && (bones[k] == bt || bones[k].IsChildOf(bt) || bones[k].name == bt.name)) { own[k] = j; break; } } }
            smr.BakeMesh(baked, true); var v = baked.vertices; var w = smr.sharedMesh.boneWeights; if (w.Length != v.Length) continue;
            var m = smr.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) { int bi = w[i].boneIndex0; if (w[i].weight0 < 0.5f || bi >= own.Length || own[bi] < 0) continue; int j = own[bi]; sum[j] += m.MultiplyPoint3x4(v[i]); cnt[j]++; }
        }
        for (int j = 0; j < 4; j++) if (cnt[j] > 0) res[N[j]] = sum[j] / cnt[j];
        return res;
    }
    static float DistTo(Transform t, Vector3 p, string contains)
    {
        float best = 9f; if (t == null) return best;
        foreach (var r in t.GetComponentsInChildren<Renderer>(false)) { if (!r.enabled || (contains != null && !r.name.Contains(contains) && !r.transform.parent.name.Contains(contains))) continue; best = Mathf.Min(best, Vector3.Distance(r.bounds.ClosestPoint(p), p)); }
        return best;
    }
    public static int W = 1280;
    static float BootDist(Vector3 p) { float best = 9f; foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) { if (!r.enabled) continue; var t = r.transform; bool boot = false; for (int k = 0; k < 8 && t != null; k++, t = t.parent) if (t.name.Contains("Boot") || t.name.Contains("boot")) { boot = true; break; } if (boot) best = Mathf.Min(best, Vector3.Distance(r.bounds.ClosestPoint(p), p)); } return best; }
    // run25: WorldToScreenPoint uses the camera pixelRect (xvfb screen), not the capture RT -> every keypoint was scaled/offset. Project through the viewport instead.
    public static Vector3 VP(Camera cam, int w, int h, Vector3 x) { var v = cam.WorldToViewportPoint(x); return new Vector3(v.x * w, v.y * h, v.z); }
    public static string Fields(SkiViewGame g, Animator an, Camera cam, int h)
    {
        var sb = new StringBuilder(); if (an == null) return "";
        var c = Centroids(g, an);
        foreach (var kv in c)
        {
            int j = System.Array.IndexOf(N, kv.Key); var bt = an.GetBoneTransform(B[j]);
            sb.Append($",\"dw{kv.Key}Bone\":{Vector3.Distance(kv.Value, bt.position):0.000}");
            if (j < 2) sb.Append($",\"dw{kv.Key}Handle\":{DistTo(g.handle, kv.Value, null):0.000}");
            else sb.Append($",\"dw{kv.Key}Boot\":{BootDist(kv.Value):0.000}");
            var p = VP(cam, cam.targetTexture ? cam.targetTexture.width : W, h, kv.Value); sb.Append($",\"dw{kv.Key}Px\":[{p.x:0.0},{(h - p.y):0.0}]");
        }
        var rig = g.rig; sb.Append($",\"mode\":\"{g.mode}\",\"animEn\":{(an.enabled ? 1 : 0)},\"ctrl\":\"{(an.runtimeAnimatorController ? an.runtimeAnimatorController.name : "none")}\"");
        return sb.ToString();
    }
    // which drawn vertices follow bones that the rig does NOT drive (outside the animator's Hips subtree, or a same-named duplicate)
    public static string Stray(SkiViewGame g, Animator an)
    {
        var hips = an.GetBoneTransform(HumanBodyBones.Hips); var sb = new StringBuilder(); if (hips == null) return "";
        if (baked == null) baked = new Mesh();
        foreach (var smr in g.skier.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (!smr.enabled || smr.sharedMesh == null) continue;
            var bones = smr.bones; var w = smr.sharedMesh.boneWeights; smr.BakeMesh(baked, true); var v = baked.vertices; var m = smr.transform.localToWorldMatrix;
            var cnt = new Dictionary<int, int>(); var sum = new Dictionary<int, Vector3>();
            for (int i = 0; i < w.Length && i < v.Length; i++) { int bi = w[i].boneIndex0; if (bi >= bones.Length) continue; var b = bones[bi]; if (b != null && b.IsChildOf(hips)) continue; cnt[bi] = cnt.TryGetValue(bi, out var c0) ? c0 + 1 : 1; sum[bi] = (sum.TryGetValue(bi, out var s0) ? s0 : Vector3.zero) + m.MultiplyPoint3x4(v[i]); }
            sb.Append($"SMR {smr.name} root={(smr.rootBone ? smr.rootBone.name : "null")} bones={bones.Length} verts={v.Length}\n");
            foreach (var kv in cnt) { var b = bones[kv.Key]; sb.Append($"   stray bone[{kv.Key}] {(b ? b.name + " parent=" + (b.parent ? b.parent.name : "-") : "NULL")} verts={kv.Value} centroid={(sum[kv.Key] / kv.Value)} headDist={Vector3.Distance(sum[kv.Key] / kv.Value, an.GetBoneTransform(HumanBodyBones.Head).position):0.00}\n"); }
        }
        return sb.ToString();
    }
    // PM 2:13: which bone each vertex ABOVE the left shoulder is weighted to; renderers near each drawn foot
    public static string Lump(SkiViewGame g, Animator an, Dictionary<string, Vector3> c)
    {
        var sh = an.GetBoneTransform(HumanBodyBones.LeftUpperArm); var hd = an.GetBoneTransform(HumanBodyBones.Head); var sb = new StringBuilder(); if (sh == null) return "";
        if (baked == null) baked = new Mesh();
        foreach (var smr in g.skier.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (!smr.enabled || smr.sharedMesh == null) continue;
            var bones = smr.bones; var w = smr.sharedMesh.boneWeights; smr.BakeMesh(baked, true); var v = baked.vertices; var m = smr.transform.localToWorldMatrix;
            var cnt = new Dictionary<string, int>(); int tot = 0;
            for (int i = 0; i < w.Length && i < v.Length; i++) { var p = m.MultiplyPoint3x4(v[i]); if (p.y < sh.position.y + 0.06f || Vector3.Distance(p, sh.position) > 0.45f || Vector3.Distance(p, hd.position) < 0.16f) continue; string k = (w[i].boneIndex0 < bones.Length && bones[w[i].boneIndex0] ? bones[w[i].boneIndex0].name : "?") + $" w0={(w[i].weight0 >= 0.9f ? "1" : w[i].weight0 >= 0.5f ? ">.5" : "<.5")}"; cnt[k] = cnt.TryGetValue(k, out var q) ? q + 1 : 1; tot++; }
            if (tot > 0) { sb.Append($"  LUMP {smr.name}: {tot} verts above L shoulder+6cm (within 45cm, outside head 16cm):"); foreach (var kv in cnt) sb.Append($" [{kv.Key}]x{kv.Value}"); sb.Append("\n"); }
        }
        foreach (var kv in c) { if (!kv.Key.StartsWith("Foot")) continue; sb.Append($"  near {kv.Key}:"); foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) { if (!r.enabled || (r.transform.IsChildOf(g.skier) && !(g.ski && r.transform.IsChildOf(g.ski)) && !r.name.ToLower().Contains("boot"))) continue; float d = Vector3.Distance(r.bounds.ClosestPoint(kv.Value), kv.Value); if (d < 0.3f) sb.Append($" {r.name}<{r.transform.parent?.name}<{r.transform.parent?.parent?.name}> {d:0.000}"); } sb.Append("\n"); }
        return sb.ToString();
    }
    // PM 2:35: drawn ankle (foot bone; drawn mesh tracks it) vs the rig boot sockets; in-plane (heel origin) and normal components, ankle-to-ankle
    public static string Sockets(SkiViewGame g, Animator an, Camera cam, int w, int h)
    {
        var rig = g.rig; if (rig == null || rig.frontBoot == null || rig.rearBoot == null) return "";
        var fl = an.GetBoneTransform(HumanBodyBones.LeftFoot).position; var fr = an.GetBoneTransform(HumanBodyBones.RightFoot).position;
        bool lFront = Vector3.Distance(fl, rig.frontBoot.position) < Vector3.Distance(fr, rig.frontBoot.position);
        Vector3 ff = lFront ? fl : fr, fb = lFront ? fr : fl; var sb = new StringBuilder();
        foreach (var (nm, f, b) in new[] { ("F", ff, rig.frontBoot), ("R", fb, rig.rearBoot) }) { var d = f - b.position; float n = Vector3.Dot(d, b.up); float pl = Vector3.ProjectOnPlane(d, b.up).magnitude; sb.Append($",\"sock{nm}Plane\":{pl:0.000},\"sock{nm}Up\":{n:0.000}"); var p = VP(cam, w, h, b.position); sb.Append($",\"boot{nm}Px\":[{p.x:0.0},{(h - p.y):0.0}]"); }
        sb.Append($",\"frontFootL\":{(lFront ? 1 : 0)},\"ankleIn\":{Vector3.Distance(fl, fr) / 0.0254f:0.0},\"ankleAlongIn\":{Mathf.Abs(Vector3.Dot(fl - fr, rig.frontBoot.forward)) / 0.0254f:0.0},\"bootGapIn\":{Vector3.Distance(rig.frontBoot.position, rig.rearBoot.position) / 0.0254f:0.0}");
        return sb.ToString();
    }
    public static string Meshes(SkiViewGame g)
    {
        var sb = new StringBuilder();
        foreach (var smr in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var path = smr.sharedMesh ? UnityEditor.AssetDatabase.GetAssetPath(smr.sharedMesh) : "(no mesh)"; var guid = UnityEditor.AssetDatabase.AssetPathToGUID(path);
            var lod = smr.GetComponentInParent<LODGroup>(); bool vis = smr.enabled && smr.gameObject.activeInHierarchy;
            sb.Append($"SMR {smr.name} active={vis} go={smr.transform.root.name}/../{smr.transform.parent?.name} mesh={(smr.sharedMesh ? smr.sharedMesh.name : "-")} verts={(smr.sharedMesh ? smr.sharedMesh.vertexCount : 0)} path={path} guid={guid} lodGroup={(lod ? lod.name : "-")} isVisible={smr.isVisible}\n");
        }
        return sb.ToString();
    }
    public static string Near(SkiViewGame g, Animator an)
    {
        var hd = an.GetBoneTransform(HumanBodyBones.Head); var sb = new StringBuilder(); if (hd == null) return "";
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) { if (!r.enabled || r.transform.IsChildOf(g.skier)) continue; float d = Vector3.Distance(r.bounds.ClosestPoint(hd.position), hd.position); if (d < 1.5f) sb.Append($"{r.name}({r.transform.parent?.name}) {d:0.00}m; "); }
        return sb.ToString();
    }
}
