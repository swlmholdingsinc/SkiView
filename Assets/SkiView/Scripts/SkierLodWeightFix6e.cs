using UnityEngine;

namespace SkiView
{
    /// <summary>6e LOD1/LOD2 shin-sliver stopgap (SKIVIEW_LODWEIGHTFIX6E=1 to enable; default OFF until Nora's asset re-weight or Karthik's OK).
    /// Root cause (lean3d body FBX 15d4637c, 6e-motion-work/lod/lod_weights_diag_M_lean3d.out): Body_LOD1 verts 826/827/931 and Body_LOD2 verts
    /// 410/444/507 sit on the right (rear) shin just below the knee (bind height 0.44-0.48 m) but carry 71-92% RightToeBase weight; LOD0 has none.
    /// When the foot/toe rotates they are dragged to the board: the shard seen behind the front shin at mid/far LOD.
    /// Fix: on a per-renderer mesh copy, foot/toe weight of a vertex that projects above T_MIN along that side's ankle->knee bind segment moves to the
    /// shin (Leg) bone. Offline on the FBX the rule hits exactly those 3 + 3 verts and 0 LOD0 verts (lod/lod_weightfix_sim.out).</summary>
    public static class SkierLodWeightFix6e
    {
        const float T_MIN = 0.35f, W_MIN = 0.5f;
        static int on = -1;
        static bool On { get { if (on < 0) { on = System.Environment.GetEnvironmentVariable("SKIVIEW_LODWEIGHTFIX6E") == "1" ? 1 : 0; Debug.Log("[SkiView] lodweightfix6e (LOD1/LOD2 shin verts off the toe bone) " + (on == 1 ? "ON" : "OFF") + " (SKIVIEW_LODWEIGHTFIX6E=1 enables), 6e"); } return on == 1; } }

        public static void Apply(Transform root)
        {
            if (!On || root == null) return;
            int fixedTotal = 0;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.sharedMesh == null) continue;
                string n = smr.name; if (!n.Contains("Body_LOD1") && !n.Contains("Body_LOD2")) continue;
                if (smr.sharedMesh.name.EndsWith("_lwf6e")) continue;   // already applied
                int c = FixOne(smr); fixedTotal += c;
                Debug.Log("[SkiView] lodweightfix6e " + n + ": " + c + " verts moved foot/toe -> shin");
            }
        }

        static int FixOne(SkinnedMeshRenderer smr)
        {
            var src = smr.sharedMesh; var bones = smr.bones; var bp = src.bindposes; if (bones == null || bp == null || bones.Length != bp.Length) return 0;
            int Find(string s) { for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name.EndsWith(s)) return i; return -1; }
            var bw = src.boneWeights; var verts = src.vertices; int count = 0; BoneWeight[] outW = null;
            foreach (var side in new[] { "Left", "Right" })
            {
                int iLeg = Find(":" + side + "Leg"), iFoot = Find(":" + side + "Foot"), iToe = Find(":" + side + "ToeBase"), iEnd = Find(":" + side + "Toe_End");
                if (iLeg < 0 || iFoot < 0) continue;
                Vector3 ank = bp[iFoot].inverse.MultiplyPoint3x4(Vector3.zero), knee = bp[iLeg].inverse.MultiplyPoint3x4(Vector3.zero), ax = knee - ank; float l2 = ax.sqrMagnitude; if (l2 < 1e-8f) continue;
                for (int v = 0; v < verts.Length && v < bw.Length; v++)
                {
                    var w = (outW ?? bw)[v]; float ft = 0f;
                    bool IsFt(int b) { return b == iFoot || (iToe >= 0 && b == iToe) || (iEnd >= 0 && b == iEnd); }
                    if (IsFt(w.boneIndex0)) ft += w.weight0; if (IsFt(w.boneIndex1)) ft += w.weight1; if (IsFt(w.boneIndex2)) ft += w.weight2; if (IsFt(w.boneIndex3)) ft += w.weight3;
                    if (ft <= W_MIN || Vector3.Dot(verts[v] - ank, ax) / l2 <= T_MIN) continue;
                    if (outW == null) outW = (BoneWeight[])bw.Clone();
                    int[] bi = { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 }; float[] ww = { w.weight0, w.weight1, w.weight2, w.weight3 };
                    for (int k = 0; k < 4; k++) if (IsFt(bi[k])) bi[k] = iLeg;
                    for (int k = 0; k < 4; k++) for (int j = k + 1; j < 4; j++) if (bi[j] == bi[k] && ww[j] > 0f) { ww[k] += ww[j]; ww[j] = 0f; bi[j] = 0; }   // merge duplicate Leg slots
                    for (int k = 0; k < 3; k++) for (int j = k + 1; j < 4; j++) if (ww[j] > ww[k]) { float t = ww[k]; ww[k] = ww[j]; ww[j] = t; int ti = bi[k]; bi[k] = bi[j]; bi[j] = ti; }   // Unity wants descending weights
                    outW[v] = new BoneWeight { boneIndex0 = bi[0], weight0 = ww[0], boneIndex1 = bi[1], weight1 = ww[1], boneIndex2 = bi[2], weight2 = ww[2], boneIndex3 = bi[3], weight3 = ww[3] };
                    count++;
                }
            }
            if (count == 0 || outW == null) return 0;
            var m = Object.Instantiate(src); m.name = src.name + "_lwf6e"; m.boneWeights = outW; smr.sharedMesh = m;   // per-renderer copy; the imported asset is untouched
            return count;
        }
    }
}
