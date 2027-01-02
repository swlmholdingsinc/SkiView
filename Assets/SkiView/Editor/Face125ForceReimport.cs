using UnityEditor;
using UnityEngine;
public static class SV_HeadForceReimport {
    public static void Run() {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/SkiView/Resources/SV_Head" });
        foreach (var g in guids) {
            string path = AssetDatabase.GUIDToAssetPath(g);
            Debug.Log("[SV_Head] Reimport " + path);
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
        Debug.Log("[SV_Head] ForceReimport done count=" + guids.Length);
    }
}
