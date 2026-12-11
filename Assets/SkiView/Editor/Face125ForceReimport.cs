using UnityEditor;
using UnityEngine;
public static class Face125ForceReimport {
    public static void Run() {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/SkiView/Resources/Face125" });
        foreach (var g in guids) {
            string path = AssetDatabase.GUIDToAssetPath(g);
            Debug.Log("[Face125] Reimport " + path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }
        // also shaders + mats
        foreach (var folder in new[] { "Assets/SkiView/Shaders", "Assets/SkiView/Resources/Materials125" }) {
            foreach (var g in AssetDatabase.FindAssets("", new[] { folder })) {
                string path = AssetDatabase.GUIDToAssetPath(g);
                if (path.EndsWith(".shader") || path.EndsWith(".mat"))
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Face125] ForceReimport done count=" + guids.Length);
    }
}
