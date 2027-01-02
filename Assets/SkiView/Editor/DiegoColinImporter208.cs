using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DiegoColinImporter208
{
    static readonly string[] Pkgs = {
        "SV_U_colin_waterfix_v01.unitypackage",
        "SV_U_colin_planarrefl_v01.unitypackage",
        "SV_U_colin_waterpkg_v08.unitypackage",
        "SV_U_colin_heronbanks_v04.unitypackage",
        "SV_U_colin_perf_v01.unitypackage",
        "SV_U_colin_perf9_v01.unitypackage",
        "SV_U_colin_look90_v01.unitypackage",
        "SV_U_colin_look90_v03.unitypackage",
        "SV_U_colin_look90_v04.unitypackage",
    };

    public static void ImportAll()
    {
        string dir = @"C:\Users\swlmh\skiview_xfer\colin_pkgs";
        foreach (var p in Pkgs)
        {
            string full = Path.Combine(dir, p);
            Debug.Log("[DiegoColinImporter208] Importing " + p);
            AssetDatabase.ImportPackage(full, false);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("[DiegoColinImporter208] ALL 9 IMPORTED");

        // Ensure Layer 8 is ReflectShore in TagManager
        var tm = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (tm != null && tm.Length > 0)
        {
            var so = new SerializedObject(tm[0]);
            var layers = so.FindProperty("layers");
            if (layers != null && layers.arraySize > 8)
            {
                var l8 = layers.GetArrayElementAtIndex(8);
                if (string.IsNullOrEmpty(l8.stringValue) || l8.stringValue != "ReflectShore")
                {
                    l8.stringValue = "ReflectShore";
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Debug.Log("[DiegoColinImporter208] Set TagManager Layer 8 = ReflectShore");
                }
            }
        }

        // Reapply MHSkier + fix any boat material slots on all 13 lakes
        DiegoSceneTools208.ReapplyMHSkierAndFixBoatAll13();

        // Verify saltwhite shared Terrain.asset on saltwhite, calderacove, glaciermirror, nightfire
        foreach (var sp in new[] {
            "Assets/SkiView/Scenes/SkiViewLake_saltwhite.unity",
            "Assets/SkiView/Scenes/SkiViewLake_calderacove.unity",
            "Assets/SkiView/Scenes/SkiViewLake_glaciermirror.unity",
            "Assets/SkiView/Scenes/SkiViewLake_nightfire.unity",
        })
        {
            EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            var terrains = UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int ok = 0;
            foreach (var t in terrains)
            {
                string tdPath = t.terrainData != null ? AssetDatabase.GetAssetPath(t.terrainData) : "NULL";
                if (t.terrainData != null) ok++;
                Debug.Log($"[DiegoColinImporter208] TERRAIN {Path.GetFileName(sp)}: go={t.name} data={tdPath}");
            }
            if (ok == 0) Debug.LogError($"[DiegoColinImporter208] MISSING TERRAIN on {sp}!");
        }

        EditorApplication.Exit(0);
    }
}