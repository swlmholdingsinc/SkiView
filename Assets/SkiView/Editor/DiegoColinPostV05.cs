using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DiegoColinPostV05
{
    static readonly string[] All13 = {
        "Assets/SkiView/Scenes/SkiViewLake.unity",
        "Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity",
        "Assets/SkiView/Scenes/SkiViewLake_saltwhite.unity",
        "Assets/SkiView/Scenes/SkiViewLake_villaserena.unity",
        "Assets/SkiView/Scenes/SkiViewLake_tallpine.unity",
        "Assets/SkiView/Scenes/SkiViewLake_heronmarsh.unity",
        "Assets/SkiView/Scenes/SkiViewLake_saguaro.unity",
        "Assets/SkiView/Scenes/SkiViewLake_harrowpond.unity",
        "Assets/SkiView/Scenes/SkiViewLake_gulfwind.unity",
        "Assets/SkiView/Scenes/SkiViewLake_marrowind.unity",
        "Assets/SkiView/Scenes/SkiViewLake_nightfire.unity",
        "Assets/SkiView/Scenes/SkiViewLake_glaciermirror.unity",
        "Assets/SkiView/Scenes/SkiViewLake_calderacove.unity",
    };

    public static void Run()
    {
        // 1. Put Home's east-bank houses (Nora's prefabs) on Layer 8 (ReflectShore)
        var homeScene = EditorSceneManager.OpenScene("Assets/SkiView/Scenes/SkiViewLake.unity", OpenSceneMode.Single);
        int houseGos = 0, houseRends = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string n = r.name;
            string rootN = r.transform.root.name;
            string pN = r.transform.parent != null ? r.transform.parent.name : "";
            bool isHouse = n.IndexOf("lot-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           n.IndexOf("House", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           pN.IndexOf("lot-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           pN.IndexOf("House", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           rootN.IndexOf("Houses", StringComparison.OrdinalIgnoreCase) >= 0;
            // East bank houses (x > 25m) or Nora lot-* prefabs on east bank
            if (isHouse && r.bounds.center.x > 20f)
            {
                if (r.gameObject.layer != 8) { r.gameObject.layer = 8; houseGos++; }
                houseRends++;
            }
        }
        // Also check any east-bank building roots (x > 20) under Buildings/Houses
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if ((t.name.StartsWith("lot-", StringComparison.OrdinalIgnoreCase) || t.name.IndexOf("EastHouse", StringComparison.OrdinalIgnoreCase) >= 0) && t.position.x > 20f)
            {
                foreach (var c in t.GetComponentsInChildren<Transform>(true))
                    if (c.gameObject.layer != 8) { c.gameObject.layer = 8; houseGos++; }
            }
        }
        Debug.Log($"[DiegoPostV05] Home east-bank houses set to Layer 8 (ReflectShore): changedGOs={houseGos} matchedRends={houseRends}");
        EditorSceneManager.MarkSceneDirty(homeScene);
        EditorSceneManager.SaveScene(homeScene);

        // 2. Re-apply Nora pkg4b 4 buildings onto look90_v05 SkiViewLake_cedarbend.unity
        var cbScene = EditorSceneManager.OpenScene("Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity", OpenSceneMode.Single);
        var tmpScene = EditorSceneManager.OpenScene("Assets/SkiView/Scenes/_tmp_pkg4b_cedarbend.unity", OpenSceneMode.Additive);
        var pkg4bRoots = new List<GameObject>();
        foreach (var root in tmpScene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("LOD1_Merged_") && t.parent != null && !pkg4bRoots.Contains(t.parent.gameObject))
                    pkg4bRoots.Add(t.parent.gameObject);
        var mainByName = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in cbScene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (!mainByName.ContainsKey(t.name)) mainByName[t.name] = t.gameObject;
        foreach (var bgo in pkg4bRoots)
        {
            string bname = bgo.name;
            Transform targetParent = null;
            if (bgo.transform.parent != null && mainByName.TryGetValue(bgo.transform.parent.name, out var mp)) targetParent = mp.transform;
            if (mainByName.TryGetValue(bname, out var oldGo) && oldGo != null)
            {
                if (targetParent == null) targetParent = oldGo.transform.parent;
                UnityEngine.Object.DestroyImmediate(oldGo);
            }
            bgo.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(bgo, cbScene);
            if (targetParent != null) bgo.transform.SetParent(targetParent, true);
        }
        EditorSceneManager.CloseScene(tmpScene, true);
        AssetDatabase.DeleteAsset("Assets/SkiView/Scenes/_tmp_pkg4b_cedarbend.unity");
        EditorSceneManager.MarkSceneDirty(cbScene);
        EditorSceneManager.SaveScene(cbScene);
        Debug.Log($"[DiegoPostV05] Re-applied {pkg4bRoots.Count} Nora pkg4b buildings onto look90_v05 Cedarbend");

        // 3. Re-apply MHSkier + fix Boat mats on all 13 lakes
        DiegoSceneTools208.ReapplyMHSkierAndFixBoatAll13();

        // 4. Verify saltwhite new terrain vs caldera/glacier/nightfire shared saltwhite/Terrain.asset
        foreach (var sp in new[] {
            "Assets/SkiView/Scenes/SkiViewLake_saltwhite.unity",
            "Assets/SkiView/Scenes/SkiViewLake_calderacove.unity",
            "Assets/SkiView/Scenes/SkiViewLake_glaciermirror.unity",
            "Assets/SkiView/Scenes/SkiViewLake_nightfire.unity",
        })
        {
            EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            foreach (var t in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Debug.Log($"[DiegoPostV05] TERRAIN {Path.GetFileName(sp)}: {(t.terrainData ? AssetDatabase.GetAssetPath(t.terrainData) : "NULL")}");
        }

        // 5. Shoot water reflection still for ALL 13 lakes
        string reflDir = @"C:\Users\swlmh\skiview_xfer\water_refl_stills";
        Directory.CreateDirectory(reflDir);
        foreach (var sp in All13)
        {
            EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            string lakeTag = Path.GetFileNameWithoutExtension(sp).Replace("SkiViewLake_", "").Replace("SkiViewLake", "home");
            var camGo = new GameObject("DiegoReflCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 45f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            // Low angle across the water toward shoreline so water reflections & wet band show clearly
            var course = GameObject.Find("SlalomCourse");
            Vector3 cOrg = course != null ? course.transform.position : Vector3.zero;
            Quaternion cRot = course != null ? course.transform.rotation : Quaternion.identity;
            cam.transform.position = cOrg + cRot * new Vector3(-25f, 3.2f, -60f);
            cam.transform.LookAt(cOrg + cRot * new Vector3(45f, 1.5f, 20f), Vector3.up);
            // Trigger planar reflection immediately if present
            var refl = UnityEngine.Object.FindFirstObjectByType<SkiView.SkiViewPlanarReflectionColin>(FindObjectsInactive.Include);
            if (refl != null && refl.enabled) { refl.RenderReflectionImmediate(cam); }
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(reflDir, lakeTag + "_water_refl.png"), tex.EncodeToPNG());
            RenderTexture.active = prev;
            UnityEngine.Object.DestroyImmediate(tex);
            cam.targetTexture = null; rt.Release();
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(camGo);
        }
        Debug.Log("[DiegoPostV05] Captured 13 water reflection stills OK");
        EditorApplication.Exit(0);
    }
}