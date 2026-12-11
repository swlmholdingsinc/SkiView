// FACE-ZFIGHT-210m6c (Justin, Nov 14 2026 11:53 AM CT, ship blocker): the face close-up showed blotchy two-tone skin over the whole head and
// neck = z-fighting between the Face125 head overlay (SkiView_Face_Male_V1 / _Female_V1) and the legacy body's own head, which sits on the
// same surface (INTERNAL_ONLY_125_Body_LOD0/1/2: material slot 0 = head submesh; slot 1 = body, whose neck runs up under Face125's neck).
// Fix at the source, no depth/render-queue offset: while a Face125 head is shown, every Body_LOD renderer draws a runtime copy of its mesh
// with the head region REMOVED, so only Face125 draws there:
//  (1) the head submesh (mean neck-local height > 8 cm) loses all its triangles (the slot is kept so the materials stay aligned);
//  (2) body-submesh triangles whose 3 vertices all lie inside Face125's neck tube are removed: neck-local height above Face125's open neck
//      edge at that azimuth + 4 mm AND radius inside Face125's neck radius at that azimuth + 4 mm. Tables below come from the Face125 M and F
//      FBX bind geometry (36 x 10 deg, mirror-symmetric, conservative over M and F). Offline check on the raw FBX: every removed vertex lies
//      within 10.1 mm of BOTH Face125 heads' surface (nothing outside the face is cut, so no hole); LOD0 2860 head + 65 neck tris,
//      LOD1 2639 + 46, LOD2 1001 + 19. The mesh must be readable (INTERNAL_ONLY_Felderpuss_V3_WadeCox.fbx isReadable 1); if not, nothing changes.
// Revert: env SKIVIEW_HEADHIDE211=0 or arg -headhide211 0 puts the original meshes back (210m6b behaviour). Roster bodies (built-in head) are
// never cut, and the original mesh is restored whenever no Face125 head is shown.
using System.Collections.Generic;
using UnityEngine;
namespace SkiView
{
    public partial class SkiViewGame
    {
        // Face125 neck-tube tables in mixamorig:Neck bind space (metres; theta = atan2(x, z), bin k = k*10 deg, z = face forward).
        static readonly float[] HEADHIDE211_EDGE = {
            -0.0209f, -0.0183f, -0.0157f, -0.0112f, -0.0073f, -0.0044f, -0.0014f, -0.0047f, -0.0079f, -0.0110f, -0.0127f, -0.0263f,
            -0.0495f, -0.0720f, -0.0791f, -0.0857f, -0.0879f, -0.0901f, -0.0908f, -0.0901f, -0.0879f, -0.0857f, -0.0791f, -0.0720f,
            -0.0495f, -0.0263f, -0.0127f, -0.0110f, -0.0079f, -0.0047f, -0.0014f, -0.0044f, -0.0073f, -0.0112f, -0.0157f, -0.0183f };
        static readonly float[] HEADHIDE211_RAD = {
            0.1400f, 0.1374f, 0.1334f, 0.1262f, 0.1262f, 0.1210f, 0.1126f, 0.0988f, 0.0807f, 0.0810f, 0.0810f, 0.0839f,
            0.0855f, 0.0855f, 0.0736f, 0.0621f, 0.0500f, 0.0547f, 0.0558f, 0.0547f, 0.0500f, 0.0621f, 0.0736f, 0.0855f,
            0.0855f, 0.0839f, 0.0810f, 0.0810f, 0.0807f, 0.0988f, 0.1126f, 0.1210f, 0.1262f, 0.1262f, 0.1334f, 0.1374f };
        const float HEADHIDE211_MARGIN = 0.004f, HEADHIDE211_RTOL = 0.004f, HEADHIDE211_NECK2HEAD = 0.1115f, HEADHIDE211_HEADSUB_Y = 0.08f;
        static int headHide211State = -1;
        /// <summary>FACE-ZFIGHT-210m6c switch: default on; SKIVIEW_HEADHIDE211=0 or -headhide211 0 = off (210m6b behaviour).</summary>
        public static bool HeadHide211On
        {
            get
            {
                if (headHide211State < 0)
                {
                    string v = SkiViewArgs.Get("headhide211"); if (string.IsNullOrEmpty(v)) v = System.Environment.GetEnvironmentVariable("SKIVIEW_HEADHIDE211");
                    headHide211State = v != null && v.Trim() == "0" ? 0 : 1;
                }
                return headHide211State == 1;
            }
        }
        [System.NonSerialized] readonly Dictionary<SkinnedMeshRenderer, Mesh> headHideOrig211 = new Dictionary<SkinnedMeshRenderer, Mesh>();
        [System.NonSerialized] readonly Dictionary<Mesh, Mesh> headHideCut211 = new Dictionary<Mesh, Mesh>();
        [System.NonSerialized] readonly HashSet<Mesh> headHideMade211 = new HashSet<Mesh>();
        [System.NonSerialized] string headHideLast211 = "";

        void ApplyHeadHide211()
        {
            if (rig == null || rig.animator == null) return;
            var root = rig.animator.transform;
            int ai = Mathf.Clamp(AthleteIdx, 0, 3);
            GameObject face = RosterHeadOn ? null : (Athletes[ai].female ? faceFemale125 : faceMale125);
            bool want = HeadHide211On && face != null && face.activeSelf;
            int nCut = 0, nOrig = 0;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || !smr.name.Contains("Body_LOD")) continue;
                if (rosterBodyGo != null && smr.transform.IsChildOf(rosterBodyGo.transform)) continue;
                Mesh cur = smr.sharedMesh; if (cur == null) continue;
                if (!headHideOrig211.TryGetValue(smr, out var orig) || (cur != orig && !headHideMade211.Contains(cur))) { orig = cur; headHideOrig211[smr] = orig; }   // first sight, or another fix swapped the mesh: track that one
                if (!want) { if (cur != orig) smr.sharedMesh = orig; nOrig++; continue; }
                if (!headHideCut211.TryGetValue(orig, out var cut)) { cut = BuildHeadCut211(smr, orig); headHideCut211[orig] = cut; if (cut != null) headHideMade211.Add(cut); }
                if (cut != null) { if (cur != cut) smr.sharedMesh = cut; nCut++; } else nOrig++;
            }
            // active Face125 heads (diagnostic: exactly one should be active for the current athlete)
            int nFaces = (faceMale125 != null && faceMale125.activeInHierarchy ? 1 : 0) + (faceFemale125 != null && faceFemale125.activeInHierarchy ? 1 : 0);
            string st = $"{(HeadHide211On ? "ON" : "OFF (SKIVIEW_HEADHIDE211=0)")}, face {(face != null ? face.name : "none")}{(want ? "" : " (not shown)")}, active Face125 heads {nFaces}, body renderers cut {nCut} / original {nOrig}";
            if (st != headHideLast211) { headHideLast211 = st; Debug.Log("[SkiView] headhide211: " + st + ", 210m6c"); }
        }

        Mesh BuildHeadCut211(SkinnedMeshRenderer smr, Mesh src)
        {
            string tag = smr.name + "/" + src.name;
            if (!src.isReadable) { Debug.LogWarning($"[SkiView] headhide211 {tag}: mesh not readable, body head kept"); return null; }
            if (src.GetTopology(0) != MeshTopology.Triangles) { Debug.LogWarning($"[SkiView] headhide211 {tag}: not a triangle mesh, body head kept"); return null; }
            var bones = smr.bones; var bp = src.bindposes; int iN = -1, iH = -1;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                if (bones[i].name == "mixamorig:Neck") iN = i; else if (bones[i].name == "mixamorig:Head") iH = i;
            }
            if (iN < 0 || iH < 0 || iN >= bp.Length || iH >= bp.Length) { Debug.LogWarning($"[SkiView] headhide211 {tag}: no Neck/Head bindpose, body head kept"); return null; }
            Matrix4x4 toNeck = bp[iN];
            Vector3 headInNeck = toNeck.MultiplyPoint3x4(bp[iH].inverse.MultiplyPoint3x4(Vector3.zero));
            float mag = headInNeck.magnitude, s = mag / HEADHIDE211_NECK2HEAD;
            if (mag < 1e-6f || headInNeck.y < 0.95f * mag) { Debug.LogWarning($"[SkiView] headhide211 {tag}: neck->head bind axis {headInNeck} is not +Y, body head kept"); return null; }
            var v = src.vertices; var p = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) p[i] = toNeck.MultiplyPoint3x4(v[i]) / s;
            int subs = src.subMeshCount; var tri = new int[subs][]; var meanY = new float[subs]; var meanZ = new float[subs];
            int headSub = -1; float bestY = float.MinValue;
            for (int k = 0; k < subs; k++)
            {
                tri[k] = src.GetTriangles(k); double sy = 0, sz = 0; for (int j = 0; j < tri[k].Length; j++) { sy += p[tri[k][j]].y; sz += p[tri[k][j]].z; }
                meanY[k] = tri[k].Length > 0 ? (float)(sy / tri[k].Length) : float.MinValue; meanZ[k] = tri[k].Length > 0 ? (float)(sz / tri[k].Length) : 0f;
                if (meanY[k] > bestY) { bestY = meanY[k]; headSub = k; }
            }
            if (subs < 2 || bestY < HEADHIDE211_HEADSUB_Y) { Debug.LogWarning($"[SkiView] headhide211 {tag}: no head submesh (subs {subs}, best mean height {bestY:0.000}), body head kept"); return null; }
            // face-forward check on the head submesh (raw FBX: mean z +0.028 m); a mirrored z would flip the front/back neck edge
            float zs = meanZ[headSub] > 0.01f ? 1f : meanZ[headSub] < -0.01f ? -1f : 0f;
            if (zs == 0f) { Debug.LogWarning($"[SkiView] headhide211 {tag}: head front ambiguous (mean z {meanZ[headSub]:0.000}), body head kept"); return null; }
            var cov = new bool[v.Length]; int nCov = 0;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 q = p[i]; float th = Mathf.Atan2(q.x, q.z * zs) * Mathf.Rad2Deg; if (th < 0f) th += 360f;
                int b = Mathf.FloorToInt(th / 10f + 0.5f) % 36; float r = Mathf.Sqrt(q.x * q.x + q.z * q.z);
                cov[i] = q.y > HEADHIDE211_EDGE[b] + HEADHIDE211_MARGIN && r < HEADHIDE211_RAD[b] + HEADHIDE211_RTOL; if (cov[i]) nCov++;
            }
            var m = Object.Instantiate(src); m.name = src.name + "_headcut211";
            int rmHead = 0, rmNeck = 0, kept = 0;
            for (int k = 0; k < subs; k++)
            {
                var t = tri[k];
                if (k == headSub) { rmHead += t.Length / 3; m.SetTriangles(System.Array.Empty<int>(), k, false); continue; }
                var keep = new List<int>(t.Length);
                for (int j = 0; j + 2 < t.Length; j += 3)
                {
                    if (cov[t[j]] && cov[t[j + 1]] && cov[t[j + 2]]) { rmNeck++; continue; }
                    keep.Add(t[j]); keep.Add(t[j + 1]); keep.Add(t[j + 2]);
                }
                kept += keep.Count / 3; m.SetTriangles(keep, k, false);
            }
            Debug.Log($"[SkiView] headhide211 {tag}: head submesh {headSub} removed ({rmHead} tris, mean height {bestY:0.000} m), neck tris removed {rmNeck} (verts in Face125 tube {nCov}), kept {kept}; scale {s:0.000}, front z {(zs > 0 ? "+" : "-")}");
            return m;
        }
    }
}
