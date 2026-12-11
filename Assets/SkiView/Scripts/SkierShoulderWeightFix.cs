// #125 SHOULDER-STOPGAP-v1 (Diego, proposal, not in repo). Runtime stopgap until Nora's v5bm body export (SHOULDER-REPAINT-SPEC-v1.md).
// v3m (md5 8451b058) carries Arm weight 0.2-0.75 on neck-base / trapezius / upper-chest verts 50-150 mm MEDIAL of the shoulder joint
// (e.g. R v1088 RightArm .75 at 130 mm from the midline, L v550 LeftArm .57; neck-ring verts v5157-5177 Arm .22-.41 next to Neck .4-.6).
// The skiing arm is 60-90 deg away from the T bind pose on every frame, so those verts swing with the arm on a 60-150 mm lever while
// their Neck/Spine2 neighbours stay put: upper-arm edges reach 3.96x (L) / 4.74x (R).
// Fix: per side, cap the Arm weight by a smoothstep of the vert's position along that side's own clavicle->shoulder axis (bind, mesh
// space, so the ~10 mm L/R asymmetry is followed rather than mirrored), and give the removed weight to the vert's other non-arm bones
// in proportion (Shoulder when it has none). Instanced mesh, shared asset untouched, max 4 influences kept.
using UnityEngine;
using System.Collections.Generic;

namespace SkiView
{
    [DisallowMultipleComponent]
    public class SkierShoulderWeightFix : MonoBehaviour
    {
        public Animator animator;
        public string bodyNameFilter = "Body";
        public float capLo = -0.060f, capHi = -0.015f;   // m, lateral offset from the Arm joint along clavicle->arm: Arm weight cap 0 at capLo, 1 at capHi
        public float smoothRadius = 0.17f;    // m around each Arm joint (bind): weights Laplacian-smoothed on the welded topology
        public int smoothIters = 0; public float smoothLambda = 0.5f; // 0 = cap only (measured best on the Arm>0.2 selection: L 2.29 / R 2.27); 12 = cap+smooth+re-cap
        public bool applied { get; private set; }
        public int patchedVerts { get; private set; }

        public void Init()
        {
            if (applied) return;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null) return;
            foreach (var smr in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.name.Contains(bodyNameFilter) && smr.sharedMesh != null) patchedVerts += Patch(smr);
            applied = true;
            Debug.Log($"[SkierShoulderWeightFix] #125 SHOULDER-STOPGAP-v1 medial Arm weight capped: {patchedVerts} verts");
        }

        static int Find(Transform[] b, string suffix) { for (int i = 0; i < b.Length; i++) if (b[i] && (b[i].name == suffix || b[i].name.EndsWith(":" + suffix))) return i; return -1; }

        int Patch(SkinnedMeshRenderer smr)
        {
            var src0 = smr.sharedMesh; if (src0 == null || !src0.isReadable) return 0; // r6b6b guard
            var bones = smr.bones; var src = smr.sharedMesh; var bp = src.bindposes; var v = src.vertices; var nw = src.boneWeights; int n = 0;
            n += Cap(bones, bp, v, nw);
            if (smoothIters > 0) { n += Smooth(src, bones, v, nw); Cap(bones, bp, v, nw); }   // re-cap: smoothing must not diffuse Arm weight back onto the neck/trapezius
            if (smr.name.Contains("LOD2")) for (int i = 0; i < nw.Length; i++) { var w = nw[i]; if (w.weight2 <= 0f) continue; float t2 = w.weight0 + w.weight1; nw[i] = new BoneWeight { boneIndex0 = w.boneIndex0, weight0 = w.weight0 / t2, boneIndex1 = w.boneIndex1, weight1 = w.weight1 / t2 }; }   // LOD2 budget: 2 influences
            if (n == 0) return 0;
            if (src.name.EndsWith("_elbowFix125")) src.boneWeights = nw;   // already our instance (SkierElbowWeightFix)
            else { var mesh = Instantiate(src); mesh.name = src.name + "_shoulderFix125"; mesh.boneWeights = nw; smr.sharedMesh = mesh; }
            return n;
        }
        int Cap(Transform[] bones, Matrix4x4[] bp, Vector3[] v, BoneWeight[] nw)
        {
            int n = 0;
            foreach (var side in new[] { "Left", "Right" })
            {
                int a = Find(bones, side + "Arm"), c = Find(bones, side + "Shoulder"), f = Find(bones, side + "ForeArm"); if (a < 0 || c < 0) continue;
                Vector3 A = bp[a].inverse.MultiplyPoint(Vector3.zero), C = bp[c].inverse.MultiplyPoint(Vector3.zero), u = (A - C).normalized;
                for (int i = 0; i < v.Length; i++)
                {
                    float s = Vector3.Dot(v[i] - A, u); if (s >= capHi) continue;
                    var w = nw[i]; int[] bi = { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 }; float[] ww = { w.weight0, w.weight1, w.weight2, w.weight3 };
                    int k = -1; for (int j = 0; j < 4; j++) if (bi[j] == a && ww[j] > 1e-4f) k = j; if (k < 0) continue;
                    float cap = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(capLo, capHi, s)); if (ww[k] <= cap + 1e-3f) continue;
                    float rem = ww[k] - cap; ww[k] = cap; float other = 0f;
                    for (int j = 0; j < 4; j++) if (j != k && bi[j] != f && ww[j] > 1e-4f) other += ww[j];
                    if (other > 1e-4f) { for (int j = 0; j < 4; j++) if (j != k && bi[j] != f && ww[j] > 1e-4f) ww[j] += rem * ww[j] / other; }
                    else { int slot = -1; for (int j = 0; j < 4; j++) if (bi[j] == c) slot = j; if (slot < 0) for (int j = 0; j < 4; j++) if (ww[j] <= 1e-4f) { slot = j; break; } if (slot < 0) { ww[k] += rem; continue; } bi[slot] = c; ww[slot] += rem; }
                    // re-sort descending (Unity expects weight0 >= weight1 >= ...)
                    for (int x = 0; x < 4; x++) for (int y = x + 1; y < 4; y++) if (ww[y] > ww[x]) { (ww[x], ww[y]) = (ww[y], ww[x]); (bi[x], bi[y]) = (bi[y], bi[x]); }
                    float sum = ww[0] + ww[1] + ww[2] + ww[3];
                    nw[i] = new BoneWeight { boneIndex0 = bi[0], weight0 = ww[0] / sum, boneIndex1 = bi[1], weight1 = ww[1] / sum, boneIndex2 = bi[2], weight2 = ww[2] / sum, boneIndex3 = bi[3], weight3 = ww[3] / sum };
                    n++;
                }
            }
            return n;
        }

        // pass 2: Laplacian-smooth the full weight vectors inside the shoulder/armpit region on the position-welded mesh (seam duplicates move together);
        // verts outside the region, and verts carrying ForeArm/Hand weight, are fixed boundary. Top-4 pruned + renormalised.
        int Smooth(Mesh src, Transform[] bones, Vector3[] v, BoneWeight[] nw)
        {
            var bp = src.bindposes; var t = src.triangles; int nb = bones.Length;
            var A = new List<Vector3>(); var excl = new bool[nb];
            foreach (var side in new[] { "Left", "Right" }) { int a = Find(bones, side + "Arm"); if (a >= 0) A.Add(bp[a].inverse.MultiplyPoint(Vector3.zero)); foreach (var x in new[] { "ForeArm", "Hand" }) { int f = Find(bones, side + x); if (f >= 0) excl[f] = true; } }
            if (A.Count == 0) return 0;
            var key = new Dictionary<Vector3Int, int>(); var rep = new int[v.Length]; var reps = new List<int>();
            for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 10000f); if (!key.TryGetValue(k, out int r)) { r = reps.Count; key[k] = r; reps.Add(i); } rep[i] = r; }
            int R = reps.Count; var free = new bool[R];
            for (int r = 0; r < R; r++) { var p = v[reps[r]]; bool near = false; foreach (var a in A) if ((p - a).magnitude < smoothRadius) near = true; free[r] = near; }
            for (int i = 0; i < v.Length; i++) { var w = nw[i]; if ((excl[w.boneIndex0] && w.weight0 > 0) || (excl[w.boneIndex1] && w.weight1 > 0) || (excl[w.boneIndex2] && w.weight2 > 0) || (excl[w.boneIndex3] && w.weight3 > 0)) free[rep[i]] = false; }
            var nbr = new HashSet<int>[R]; for (int r = 0; r < R; r++) nbr[r] = new HashSet<int>();
            for (int k = 0; k < t.Length; k += 3) for (int e = 0; e < 3; e++) { int a = rep[t[k + e]], b = rep[t[k + (e + 1) % 3]]; if (a != b) { nbr[a].Add(b); nbr[b].Add(a); } }
            var W = new float[R, nb];
            for (int r = 0; r < R; r++) { var w = nw[reps[r]]; W[r, w.boneIndex0] += w.weight0; W[r, w.boneIndex1] += w.weight1; W[r, w.boneIndex2] += w.weight2; W[r, w.boneIndex3] += w.weight3; }
            var tmp = new float[nb];
            for (int it = 0; it < smoothIters; it++)
            {
                var W2 = (float[,])W.Clone();
                for (int r = 0; r < R; r++)
                {
                    if (!free[r] || nbr[r].Count == 0) continue; System.Array.Clear(tmp, 0, nb);
                    foreach (int q in nbr[r]) for (int b = 0; b < nb; b++) tmp[b] += W[q, b];
                    float inv = 1f / nbr[r].Count; for (int b = 0; b < nb; b++) W2[r, b] = (1f - smoothLambda) * W[r, b] + smoothLambda * tmp[b] * inv;
                }
                W = W2;
            }
            int n = 0;
            for (int i = 0; i < v.Length; i++)
            {
                int r = rep[i]; if (!free[r]) continue;
                var bi = new int[4]; var ww = new float[4];
                for (int b = 0; b < nb; b++) { float x = W[r, b]; if (x <= ww[3]) continue; int j = 3; while (j > 0 && x > ww[j - 1]) { ww[j] = ww[j - 1]; bi[j] = bi[j - 1]; j--; } ww[j] = x; bi[j] = b; }
                float sum = ww[0] + ww[1] + ww[2] + ww[3]; if (sum < 1e-5f) continue;
                nw[i] = new BoneWeight { boneIndex0 = bi[0], weight0 = ww[0] / sum, boneIndex1 = bi[1], weight1 = ww[1] / sum, boneIndex2 = bi[2], weight2 = ww[2] / sum, boneIndex3 = bi[3], weight3 = ww[3] / sum }; n++;
            }
            return n;
        }
    }
}
