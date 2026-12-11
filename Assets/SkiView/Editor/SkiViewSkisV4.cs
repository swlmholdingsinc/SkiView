using UnityEditor;
using UnityEngine;

/// <summary>skis-runsetup (Karthik, Nov 10): realistic v4 skis. The FBX files keep their r6b21 paths and object / material names
/// (SkiV3_ToePlate, SkiV3_DoubleBoot, TrickSki_V1, JumpSki_V1_Pair) and now carry _LOD0/_LOD1/_LOD2. This re-runs the existing
/// importers so the Resources/Skis prefabs pick up the new meshes, LOD2 and the trick rear toe strap / rear boot objects.
/// Run: -executeMethod SkiViewSkisV4.Setup (SkiViewBuilder already calls SlalomSkiV3 at build time).</summary>
public static class SkiViewSkisV4
{
    [MenuItem("SkiView/Skis/V4 realistic skis - reimport + prefabs")]
    public static void Setup()
    {
        foreach (var p in new[] { "Assets/SkiView/Skier/SkiV3/SkiV3_ToePlate.fbx", "Assets/SkiView/Skier/SkiV3/SkiV3_DoubleBoot.fbx",
                                  "Assets/SkiView/Skier/TrickSki/TrickSki_V1.fbx", "Assets/SkiView/Skier/JumpSki/JumpSki_V1_Pair.fbx" })
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
        SkiViewSkierSetup.SlalomSkiV3();
        try { SkiViewSkierSetup.TrickSkiV1Pbr(); } catch (System.Exception e) { Debug.LogWarning("[SkiView] V4 trick PBR: " + e.Message); SkiViewSkierSetup.TrickSkiV1(); }
        SkiViewSkierSetup.JumpSkiV1();
        DressHardware();
        foreach (var pf in new[] { "SlalomSki_V3_ToePlate", "SlalomSki_V3_DoubleBoot", "TrickSki_V1", "JumpSki_V1" })
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Resources/Skis/" + pf + ".prefab");
            if (go == null) { Debug.LogError("[SkiView] V4 missing prefab " + pf); continue; }
            int tris = 0, lods = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && mf.name.Contains("LOD0")) tris += mf.sharedMesh.triangles.Length / 3;
            var lg = go.GetComponentInChildren<LODGroup>(true); if (lg != null) lods = lg.GetLODs().Length;
            Debug.Log($"[SkiView] V4 {pf}: LOD0 tris {tris}, LOD levels {lods}");
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[SkiView] V4 skis set up");
    }

    /// <summary>Trick boots / plates / bolts: same colours as the slalom importer (SkiViewSkierSetup.V4Hardware). Jump boots keep the
    /// ski atlas (their UVs sit on its dark band) so they follow the jump colourway.</summary>
    static void DressHardware()
    {
        int n = 0;
        foreach (var dir in new[] { "Assets/SkiView/Skier/SkiV3/Materials", "Assets/SkiView/Skier/TrickSki/Materials" })
        {
            if (!AssetDatabase.IsValidFolder(dir)) continue;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { dir }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null && SkiViewSkierSetup.V4Hardware(m, m.name)) { EditorUtility.SetDirty(m); n++; }
            }
        }
        Debug.Log("[SkiView] V4 hardware materials dressed: " + n);
    }
}
