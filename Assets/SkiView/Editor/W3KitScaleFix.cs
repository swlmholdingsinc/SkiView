// W3KitScaleFix.cs - Diego, Dec 12 2026 (w3dev1). Editor-only, batch: -executeMethod SkiView.EditorTools.W3KitScaleFix.Run
// Nora's W2 building FBXs (Blender, file unit cm, root node Lcl Scaling 100) were swapped into the live kit FBXs (same GUIDs). The lake scenes hold
// UNPACKED mesh objects (MeshFilter -> FBX mesh, transform scale 1) that were placed for the old scale-1 kit meshes, so the new meshes render at 1/100
// (med_villa_tower 0.29 m, tour_judges_tower 0.08 m in the w2dev5 dump). Fix: for each scene MeshFilter whose mesh comes from a kit FBX whose model root
// carries a ~100 scale, and whose world size is < 2 m, multiply the object's localScale by that root scale (same pivot), then recalc any LODGroup above it.
// Touches scene files only (no .meta, no import settings). Logs every change.
using System.Collections.Generic; using System.IO; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
namespace SkiView.EditorTools
{
    public static class W3KitScaleFix
    {
        public static void Run()
        {
            var meshScale = new Dictionary<Mesh, float>(); int fbxN = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/SkiView/Kits" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid); if (!p.ToLowerInvariant().EndsWith(".fbx")) continue;
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(p); if (root == null) continue;
                float s = root.transform.localScale.x; if (s < 50f) continue;   // only the cm/100x Blender exports
                fbxN++; foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p)) if (o is Mesh m) meshScale[m] = s;
            }
            Debug.Log("[W3KitScaleFix] kit fbx with ~100 root scale: " + fbxN + " meshes=" + meshScale.Count);
            int total = 0;
            foreach (var sp in Directory.GetFiles("Assets/SkiView/Scenes", "SkiViewLake*.unity"))
            {
                var scene = EditorSceneManager.OpenScene(sp.Replace('\\', '/'), OpenSceneMode.Single); int n = 0; var groups = new HashSet<LODGroup>(); var names = new Dictionary<string, int>();
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (mf.sharedMesh == null || !meshScale.TryGetValue(mf.sharedMesh, out float s)) continue;
                    Vector3 ws = Vector3.Scale(mf.sharedMesh.bounds.size, mf.transform.lossyScale); float mx = Mathf.Max(ws.x, Mathf.Max(ws.y, ws.z));
                    if (mx >= 2f || mf.transform.lossyScale.x > 2f) continue;
                    mf.transform.localScale = mf.transform.localScale * s; n++;
                    string k = mf.sharedMesh.name; names[k] = names.TryGetValue(k, out int c) ? c + 1 : 1;
                    var g = mf.GetComponentInParent<LODGroup>(true); if (g != null) groups.Add(g);
                }
                foreach (var g in groups) g.RecalculateBounds();
                if (n > 0) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
                total += n; Debug.Log("[W3KitScaleFix] " + Path.GetFileName(sp) + " fixed=" + n + " lodgroups=" + groups.Count + " " + string.Join(",", names.Take(40).Select(kv => kv.Key + "x" + kv.Value)));
            }
            Debug.Log("[W3KitScaleFix] DONE total=" + total);
        }
    }
}
