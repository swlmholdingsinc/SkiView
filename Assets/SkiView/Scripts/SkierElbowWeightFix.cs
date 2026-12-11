// #125 FOREARM-v1 (Diego, proposal, not in repo). v3m's RIGHT elbow has hard Arm/ForeArm weight steps that the left elbow does not
// (Blender, v3m md5 8451b058: R5959 RightForeArm 1.00 next to R5973 RightArm 1.00; mirror L5830 = LeftArm .23 / LeftForeArm .77).
// The edges across that step reach 2.0-2.29x stretch at every elbow flexion <= ~100 deg (f200-213 free arm, f230-240 and f271-303 holding);
// the left elbow (same poses) never exceeds 1.98. Runtime fix until Nora re-weights the FBX: copy the LEFT elbow's Arm/ForeArm split onto
// the right elbow by mirror lookup around the elbow joints, per LOD, on an instanced mesh (shared asset untouched).
using UnityEngine;
using System.Collections.Generic;

namespace SkiView
{
    [DisallowMultipleComponent]
    public class SkierElbowWeightFix : MonoBehaviour
    {
        public Animator animator;
        public string bodyNameFilter = "Body";
        public float radius = 0.07f;          // m, around the right elbow joint (bind)
        public float rampLo = -0.04f, rampHi = 0.08f;   // m along the right forearm from the elbow: ForeArm weight = smoothstep ramp (pass 2); rampHi <= rampLo disables
        public bool applied { get; private set; }
        public int patchedVerts { get; private set; }

        public void Init()
        {
            if (applied) return;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null) return;
            foreach (var smr in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.name.Contains(bodyNameFilter) && smr.sharedMesh != null) { if (smr.sharedMesh.name.Contains("INTERNAL_ONLY_125_Body")) continue; patchedVerts += Patch(smr); }
            applied = true;
            Debug.Log($"[SkierElbowWeightFix] #125 FOREARM-v1 right elbow weights mirrored from left: {patchedVerts} verts");
        }

        static int Find(Transform[] b, string suffix) { for (int i = 0; i < b.Length; i++) if (b[i] && (b[i].name == suffix || b[i].name.EndsWith(":" + suffix))) return i; return -1; }

        int Patch(SkinnedMeshRenderer smr)
        {
            var bones = smr.bones; var src = smr.sharedMesh; var bp = src.bindposes;
            int rA = Find(bones, "RightArm"), rF = Find(bones, "RightForeArm"), lA = Find(bones, "LeftArm"), lF = Find(bones, "LeftForeArm");
            if (rA < 0 || rF < 0 || lA < 0 || lF < 0) return 0;
            Vector3 eR = bp[rF].inverse.MultiplyPoint(Vector3.zero), eL = bp[lF].inverse.MultiplyPoint(Vector3.zero);
            Vector3 sR = bp[rA].inverse.MultiplyPoint(Vector3.zero), sL = bp[lA].inverse.MultiplyPoint(Vector3.zero);
            Vector3 lat = (eL - eR).normalized;
            if (!src.isReadable) return 0; // r6b6b: never read CPU-less meshes (console error on WebGL)
            var v = src.vertices; var bw = src.boneWeights; var leftIdx = new List<int>();
            bool Only(BoneWeight w, int a, int f) { bool ok(int i, float x) => x < 1e-4f || i == a || i == f; return ok(w.boneIndex0, w.weight0) && ok(w.boneIndex1, w.weight1) && ok(w.boneIndex2, w.weight2) && ok(w.boneIndex3, w.weight3); }
            float Fw(BoneWeight w, int f) => (w.boneIndex0 == f ? w.weight0 : 0) + (w.boneIndex1 == f ? w.weight1 : 0) + (w.boneIndex2 == f ? w.weight2 : 0) + (w.boneIndex3 == f ? w.weight3 : 0);
            for (int i = 0; i < v.Length; i++) if ((v[i] - eL).sqrMagnitude < radius * radius * 1.6f && Only(bw[i], lA, lF)) leftIdx.Add(i);
            if (leftIdx.Count == 0) return 0;
            // mirror frame: along-arm coordinate measured on each arm's own shoulder->elbow axis (meshes are ~10 mm asymmetric)
            Vector3 axR = (eR - sR).normalized, axL = (eL - sL).normalized;
            int n = 0; var nw = (BoneWeight[])bw.Clone();
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 rel = v[i] - eR; if (rel.sqrMagnitude > radius * radius || !Only(bw[i], rA, rF)) continue;
                Vector3 m = rel - 2f * Vector3.Dot(rel, lat) * lat;                       // reflect across the sagittal plane
                Vector3 axRm = axR - 2f * Vector3.Dot(axR, lat) * lat; m = Quaternion.FromToRotation(axRm, axL) * m;   // align mirrored R arm axis to the L arm axis
                Vector3 tgt = eL + m; int best = -1; float bd = float.MaxValue;
                foreach (int j in leftIdx) { float d = (v[j] - tgt).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                if (best < 0 || bd > 0.012f * 0.012f) continue;
                float f = Mathf.Clamp01(Fw(bw[best], lF));
                if (Mathf.Abs(f - Fw(bw[i], rF)) < 0.03f) continue;
                nw[i] = new BoneWeight { boneIndex0 = rF, weight0 = f, boneIndex1 = rA, weight1 = 1f - f };
                if (nw[i].weight0 < nw[i].weight1) nw[i] = new BoneWeight { boneIndex0 = rA, weight0 = 1f - f, boneIndex1 = rF, weight1 = f };
                n++;
            }
            // pass 2: widen the right elbow's Arm->ForeArm transition (twist + flexion concentrate strain on a 19 mm step 0.74 -> 1.00)
            int wR = Find(bones, "RightHand");
            if (rampHi > rampLo && wR >= 0)
            {
                Vector3 wrist = bp[wR].inverse.MultiplyPoint(Vector3.zero), axF = (wrist - eR).normalized;
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 rel = v[i] - eR; float al = Vector3.Dot(rel, axF); if (al < rampLo - 0.01f || al > rampHi + 0.01f || (rel - axF * al).magnitude > 0.08f || !Only(bw[i], rA, rF)) continue;
                    float f = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(rampLo, rampHi, al)), cur = Fw(nw[i], rF);
                    if (al < 0f) f = Mathf.Min(f, cur);   // upper-arm side: only take weight away from the forearm, never add
                    if (Mathf.Abs(f - cur) < 0.01f) continue;
                    nw[i] = f >= 0.5f ? new BoneWeight { boneIndex0 = rF, weight0 = f, boneIndex1 = rA, weight1 = 1f - f } : new BoneWeight { boneIndex0 = rA, weight0 = 1f - f, boneIndex1 = rF, weight1 = f }; n++;
                }
            }
            if (n == 0) return 0;
            var mesh = Instantiate(src); mesh.name = src.name + "_elbowFix125"; mesh.boneWeights = nw; smr.sharedMesh = mesh;
            return n;
        }
    }
}
