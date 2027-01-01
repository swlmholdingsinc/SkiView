// W3KitMatFix.cs - Diego, Dec 12 2026 (w3dev2). Editor-only, scene files only (no importer / .meta change).
// Root cause (med_villa_tower roof + pool + flat tan): scene kit MeshRenderers were authored against the OLD kit FBXs (2 slots: body, glass).
// Nora's Wave 2 FBXs (same GUIDs) now carry 4+ submeshes (stucco, trim, rooftile, glass). Slot 0 = old body on stucco (monochrome tan),
// slot 1 = glass on trim, rooftile + glass submeshes UNBOUND (not drawn) -> open rafters, no pool glass (terrain grass shows).
// Fix: when a scene renderer's slot count != the mesh's subMeshCount (or has null slots), copy the FBX importer's own remapped materials.
// Also reports roof/glass submesh triangles whose winding disagrees with their stored normals (flipped faces).
using System.Collections.Generic; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
namespace SkiView.EditorTools
{
    public static class W3KitMatFix
    {
        public static void Run()
        {
            string[] lakes = { "", "_cedarbend", "_saltwhite", "_villaserena", "_tallpine", "_heronmarsh", "_saguaro", "_harrowpond", "_gulfwind", "_marrowind" };
            var cache = new Dictionary<Mesh, Material[]>(); var flipDone = new HashSet<Mesh>(); int total = 0;
            foreach (var l in lakes)
            {
                string p = "Assets/SkiView/Scenes/SkiViewLake" + l + ".unity";
                var sc = EditorSceneManager.OpenScene(p, OpenSceneMode.Single);
                int fixedN = 0, checkedN = 0; var byMesh = new Dictionary<string, int>();
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var mesh = mf.sharedMesh; if (mesh == null) continue;
                    string ap = AssetDatabase.GetAssetPath(mesh);
                    if (!ap.StartsWith("Assets/SkiView/Kits/") || !ap.ToLowerInvariant().EndsWith(".fbx")) continue;
                    var mr = mf.GetComponent<MeshRenderer>(); if (mr == null) continue; checkedN++;
                    if (!cache.TryGetValue(mesh, out var want))
                    {
                        want = null;
                        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ap)) { var go = o as GameObject; if (go == null) continue; var f = go.GetComponent<MeshFilter>(); var r = go.GetComponent<MeshRenderer>(); if (f != null && r != null && f.sharedMesh == mesh) { want = r.sharedMaterials; break; } }
                        cache[mesh] = want;
                    }
                    if (!flipDone.Contains(mesh) && want != null) { flipDone.Add(mesh); Flip(mesh, want, ap); }
                    if (want == null || want.Length != mesh.subMeshCount || want.Any(m => m == null)) continue;
                    var have = mr.sharedMaterials;
                    if (have.Length == mesh.subMeshCount && !have.Any(m => m == null)) continue;
                    if (fixedN < 6 || mesh.name.Contains("villa")) Debug.Log("[W3KitMatFix] " + l + " " + mf.name + " mesh " + mesh.name + " sub=" + mesh.subMeshCount + " had [" + string.Join(",", have.Select(m => m == null ? "null" : m.name)) + "] -> [" + string.Join(",", want.Select(m => m.name)) + "]");
                    mr.sharedMaterials = want; EditorUtility.SetDirty(mr); fixedN++;
                    string k = mesh.name; byMesh[k] = byMesh.TryGetValue(k, out var c) ? c + 1 : 1;
                }
                if (fixedN > 0) { EditorSceneManager.MarkSceneDirty(sc); EditorSceneManager.SaveScene(sc); }
                total += fixedN;
                Debug.Log("[W3KitMatFix] scene " + p + " kitRenderers=" + checkedN + " rebound=" + fixedN + " meshes: " + string.Join(" ", byMesh.OrderByDescending(x => x.Value).Take(14).Select(x => x.Key + "x" + x.Value)));
            }
            Debug.Log("[W3KitMatFix] DONE total rebound=" + total);
        }
        static void Flip(Mesh mesh, Material[] mats, string ap)
        {
            try
            {
                var v = mesh.vertices; var n = mesh.normals; if (v == null || v.Length == 0 || n == null || n.Length != v.Length) { return; }
                var sb = new System.Text.StringBuilder();
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    string mn = mats[s].name.ToLowerInvariant(); if (!(mn.Contains("roof") || mn.Contains("glass") || mn.Contains("wall") || mn.Contains("stucco"))) continue;
                    var t = mesh.GetTriangles(s); int bad = 0, down = 0, tri = t.Length / 3;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 g = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]); Vector3 an = n[t[i]] + n[t[i + 1]] + n[t[i + 2]];
                        if (Vector3.Dot(g, an) < 0f) bad++;   // Unity: Cross(b-a, c-a) = front-face normal; <0 = face winding disagrees with its stored normal (flipped/back-face-culled)
                        if (an.y < -0.3f * an.magnitude) down++;
                    }
                    sb.Append(" [" + mats[s].name + " tris=" + tri + " windingVsNormalMismatch=" + bad + " normalsDown=" + down + "]");
                }
                if (sb.Length > 0 && (ap.Contains("wave2") || ap.Contains("mediterranean") || mesh.name.Contains("villa"))) Debug.Log("[W3KitMatFix] normals " + mesh.name + sb);
            }
            catch (System.Exception e) { Debug.Log("[W3KitMatFix] normals " + mesh.name + " unreadable: " + e.Message); }
        }
    }
}
