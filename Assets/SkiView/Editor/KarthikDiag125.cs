// run25 QA only: skinning / LOD / boot diagnosis at a captured frame (edit-mode capture). Writes <Dir>/diag_fNNN.txt
using System.IO; using System.Text; using System.Linq; using UnityEngine; using SkiView;
static class KarthikDiag125
{
    static string P(Transform t) { if (t == null) return "<null>"; var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }
    public static void Dump(SkiViewGame g, Camera cam, string dir, int f)
    {
        var sb = new StringBuilder(); var rig = g.rig; var an = rig ? rig.animator : null;
        sb.AppendLine($"frame {f} isPlaying={Application.isPlaying} cam={P(cam.transform)} camPos={cam.transform.position} skier={P(g.skier)} animator={P(an ? an.transform : null)} cull={(an ? an.cullingMode.ToString() : "-")} animEnabled={(an ? an.enabled : false)}");
        Transform lh = an ? an.GetBoneTransform(HumanBodyBones.LeftHand) : null, rh = an ? an.GetBoneTransform(HumanBodyBones.RightHand) : null, lf = an ? an.GetBoneTransform(HumanBodyBones.LeftFoot) : null, rf = an ? an.GetBoneTransform(HumanBodyBones.RightFoot) : null;
        sb.AppendLine($"bones: LH {P(lh)} {lh?.position} | RH {P(rh)} {rh?.position} | LF {P(lf)} {lf?.position} | RF {P(rf)} {rf?.position}");
        sb.AppendLine($"rig boots: front {P(rig ? rig.frontBoot : null)} {(rig && rig.frontBoot ? rig.frontBoot.position : Vector3.zero)} rear {P(rig ? rig.rearBoot : null)} {(rig && rig.rearBoot ? rig.rearBoot.position : Vector3.zero)}");
        foreach (var lg in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!lg.transform.IsChildOf(g.skier) && !(an && an.transform.IsChildOf(lg.transform)) && !lg.transform.IsChildOf(an ? an.transform : g.skier)) continue;
            var lods = lg.GetLODs(); float sz = lg.size * Mathf.Max(lg.transform.lossyScale.x, lg.transform.lossyScale.y);
            float d = Vector3.Distance(cam.transform.position, lg.transform.TransformPoint(lg.localReferencePoint)); float rel = sz / (2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
            int act = -1; for (int k = 0; k < lods.Length; k++) if (rel >= lods[k].screenRelativeTransitionHeight) { act = k; break; }
            sb.AppendLine($"LODGroup {P(lg.transform)} enabled={lg.enabled} rel={rel:0.000} activeLOD~{act} forced? lodBias={QualitySettings.lodBias} maxLOD={QualitySettings.maximumLODLevel}");
            for (int k = 0; k < lods.Length; k++) sb.AppendLine($"  LOD{k} @{lods[k].screenRelativeTransitionHeight}: " + string.Join(", ", lods[k].renderers.Select(r => r ? r.name : "<null>")));
        }
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (Vector3.Distance(r.bounds.center, g.SkierPos) > 4f && !(r.transform.IsChildOf(g.skier))) continue;
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            var mf = r.GetComponent<MeshFilter>(); var smr = r as SkinnedMeshRenderer;
            sb.AppendLine($"R {r.GetType().Name} {P(r.transform)} active={r.gameObject.activeInHierarchy} enabled={r.enabled} layer={r.gameObject.layer} visibleMask={(cam.cullingMask >> r.gameObject.layer & 1)} bounds={r.bounds.center} mesh={(smr ? (smr.sharedMesh ? smr.sharedMesh.name + " v" + smr.sharedMesh.vertexCount : "<null>") : (mf && mf.sharedMesh ? mf.sharedMesh.name + " v" + mf.sharedMesh.vertexCount : "-"))}");
            if (smr == null) continue;
            var bones = smr.bones; int nul = bones.Count(b => b == null); int bp = smr.sharedMesh ? smr.sharedMesh.bindposes.Length : -1;
            int foreign = bones.Count(b => b != null && an != null && !b.IsChildOf(an.transform));
            sb.AppendLine($"   root={P(smr.rootBone)} bones={bones.Length} null={nul} notUnderAnimator={foreign} bindposes={bp} uwo={smr.updateWhenOffscreen} quality={smr.quality} skinnedMotion={smr.skinnedMotionVectors}");
            foreach (var b in bones.Where(b => b != null && (b.name.EndsWith("Hand") || b.name.EndsWith("Foot") || b.name.EndsWith("ForeArm"))))
                sb.AppendLine($"   bone {b.name} id={b.GetInstanceID()} path={P(b)} sameAsAnimator={(an && (b == an.GetBoneTransform(HumanBodyBones.LeftHand) || b == an.GetBoneTransform(HumanBodyBones.RightHand) || b == an.GetBoneTransform(HumanBodyBones.LeftFoot) || b == an.GetBoneTransform(HumanBodyBones.RightFoot) || b == an.GetBoneTransform(HumanBodyBones.LeftLowerArm) || b == an.GetBoneTransform(HumanBodyBones.RightLowerArm)))} pos={b.position}");
            if (smr.sharedMesh == null || smr.sharedMesh.vertexCount < 500) continue;
            var m = new Mesh(); smr.BakeMesh(m, true); var v = m.vertices; var w = smr.transform.localToWorldMatrix;
            for (int k = 0; k < v.Length; k++) v[k] = w.MultiplyPoint3x4(v[k]);
            foreach (var (nm, t) in new[] { ("LH", lh), ("RH", rh), ("LF", lf), ("RF", rf) }) { if (t == null) continue; float best = 1e9f; foreach (var p in v) best = Mathf.Min(best, (p - t.position).sqrMagnitude); sb.AppendLine($"   baked nearest vertex to {nm} bone: {Mathf.Sqrt(best) * 100f:0.0} cm"); }
            var bb = new Bounds(v[0], Vector3.zero); foreach (var p in v) bb.Encapsulate(p); sb.AppendLine($"   baked bounds {bb.center} size {bb.size}  (useScale=true; smr lossyScale {smr.transform.lossyScale})");
            Object.DestroyImmediate(m);
        }
        foreach (var t in g.ski.GetComponentsInChildren<Transform>(true)) if (t.name.Contains("Boot") || t.name.Contains("Binding") || t.name.Contains("Heel") || t.name.Contains("Toe")) sb.AppendLine($"SKI {P(t)} active={t.gameObject.activeInHierarchy} pos={t.position} local={t.localPosition}");
        File.WriteAllText($"{dir}/diag_f{f:000}.txt", sb.ToString());
    }
}
