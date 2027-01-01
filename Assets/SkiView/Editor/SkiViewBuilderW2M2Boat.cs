// SkiViewBuilderW2M2Boat.cs - Diego, Dec 11 2026 (Mega Update M2 Part 2). Editor-only.
// In-place boat swap in every lake scene: rebuilds Boat_SWLM_SkiView from the new SkiBoat.fbx (Nora+Holly HollyFaces) with BuildBoat,
// keeps transform / palette / lake livery, re-parents builder-added children (spray systems etc.), copies extra components and remaps
// every scene reference from the old boat hierarchy to the new one by relative path. No .meta / GUID changes.
// Batch: -executeMethod SkiViewBuilder.W2M2ApplyAll
using SkiView; using System; using System.Collections.Generic; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
public static partial class SkiViewBuilder
{
    static string W2Rel(Transform root, Transform t) { var s = new List<string>(); while (t != null && t != root) { s.Add(t.name); t = t.parent; } s.Reverse(); return string.Join("/", s); }
    public static void W2M2ApplyAll()
    {
        try { W2M2BuildingsApply.Run(); } catch (Exception e) { Debug.LogError("[W2M2] buildings apply failed: " + e); }
        foreach (var p in LakeScenePaths()) { try { W2M2BoatSwap(p); } catch (Exception e) { Debug.LogError("[W2M2] boat swap failed " + p + ": " + e); } }
        AssetDatabase.SaveAssets(); Debug.Log("[W2M2] apply-all done");
    }
    static void W2M2BoatSwap(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var game = UnityEngine.Object.FindFirstObjectByType<SkiViewGame>();
        if (game == null || game.boat == null) { Debug.LogError("[W2M2] no game/boat in " + scenePath); return; }
        Transform old = game.boat; var parent = old.parent; int sib = old.GetSiblingIndex();
        var oldPal = old.GetComponent<BoatPalette>() ?? old.GetComponentInChildren<BoatPalette>();
        bool swlm = old.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.sharedMaterials.Any(m => m != null && m.name.StartsWith("M_Livery_SWLM")));
        var oldAll = old.GetComponentsInChildren<Transform>(true).ToList();
        meshTag = "home";
        var nbGo = BuildBoat(parent); var nb = nbGo.transform;
        nb.localPosition = old.localPosition; nb.localRotation = old.localRotation; nb.localScale = old.localScale; nb.SetSiblingIndex(sib);
        nbGo.SetActive(old.gameObject.activeSelf); nbGo.layer = old.gameObject.layer;
        var map = new Dictionary<UnityEngine.Object, UnityEngine.Object>(); int moved = 0, copied = 0, lost = 0;
        var newOf = new Dictionary<Transform, Transform>();
        foreach (var t in oldAll) { var rel = W2Rel(old, t); var n = rel.Length == 0 ? nb : nb.Find(rel); if (n != null) newOf[t] = n; }
        // builder-added children that the FBX does not have: move them across (their own refs stay valid)
        foreach (var t in oldAll) { if (t == old || newOf.ContainsKey(t)) continue; if (t.parent != null && newOf.TryGetValue(t.parent, out var np)) { bool isFbxMesh = t.GetComponent<MeshFilter>() != null && t.GetComponent<ParticleSystem>() == null && t.name.StartsWith("SkiBoat"); if (isFbxMesh) { lost++; continue; } t.SetParent(np, false); moved++; } }
        foreach (var kv in newOf)
        {
            map[kv.Key] = kv.Value; map[kv.Key.gameObject] = kv.Value.gameObject;
            foreach (var c in kv.Key.GetComponents<Component>())
            {
                if (c == null || c is Transform) continue; var ty = c.GetType();
                var idx = Array.IndexOf(kv.Key.GetComponents(ty), c); var have = kv.Value.GetComponents(ty);
                Component nc = idx < have.Length ? have[idx] : null;
                if (nc == null && !(c is MeshFilter) && !(c is MeshRenderer) && !(c is LODGroup)) { nc = kv.Value.gameObject.AddComponent(ty); if (nc != null) { EditorUtility.CopySerialized(c, nc); copied++; } }
                if (nc != null) map[c] = nc;
            }
        }
        var np2 = nb.GetComponent<BoatPalette>();
        if (oldPal != null && np2 != null) { np2.lake = oldPal.lake; np2.deck = oldPal.deck; np2.band = oldPal.band; np2.accent = oldPal.accent; np2.livery = oldPal.livery; np2.accentMetallic = oldPal.accentMetallic; np2.Apply(); EditorUtility.SetDirty(np2); }
        string id = scene.name.StartsWith("SkiViewLake_") ? scene.name.Substring(12) : null;
        if (swlm && id != null) { LD = LakeDir(id); LakeLivery(nb, null); }
        // remap every reference in the scene (old boat subtree excluded; it is destroyed next)
        var oldSet = new HashSet<Transform>(old.GetComponentsInChildren<Transform>(true)); int remapped = 0;
        foreach (var go in scene.GetRootGameObjects())
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (c == null || oldSet.Contains(c.transform)) continue;
                var so = new SerializedObject(c); var it = so.GetIterator(); bool ch = false;
                while (it.Next(true)) if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue != null && map.TryGetValue(it.objectReferenceValue, out var nv)) { it.objectReferenceValue = nv; ch = true; remapped++; }
                if (ch) so.ApplyModifiedPropertiesWithoutUndo();
            }
        UnityEngine.Object.DestroyImmediate(old.gameObject);
        int crew = nb.GetComponentsInChildren<MeshRenderer>(true).Count(r => r.name.StartsWith("Crew_")); int pink = nb.GetComponentsInChildren<MeshRenderer>(true).Sum(r => r.sharedMaterials.Count(m => m == null || m.shader == null || !m.shader.name.StartsWith("Universal")));
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        Debug.Log($"[W2M2] boat swap {scene.name}: moved {moved} children, copied {copied} comps, remapped {remapped} refs, dropped-old-fbx {lost}, crew renderers {crew}, non-URP/null slots {pink}, swlmLivery {swlm}, boatRef {(game.boat == nb)}");
    }
}
