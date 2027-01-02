using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DiegoPkg4bMerger208
{
    static Bounds GetBounds(GameObject go)
    {
        var rends = go.GetComponentsInChildren<Renderer>(true);
        Bounds b = new Bounds(go.transform.position, Vector3.one);
        bool init = false;
        foreach (var r in rends)
        {
            if (!init) { b = r.bounds; init = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    public static void MergeAndShoot()
    {
        var mainScene = EditorSceneManager.OpenScene("Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity", OpenSceneMode.Single);
        var tmpScene = EditorSceneManager.OpenScene("Assets/SkiView/Scenes/_tmp_pkg4b_cedarbend.unity", OpenSceneMode.Additive);

        // Find all building roots in tmpScene that contain LOD1_Merged_ children
        var pkg4bRoots = new List<GameObject>();
        foreach (var root in tmpScene.GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("LOD1_Merged_") && t.parent != null && !pkg4bRoots.Contains(t.parent.gameObject))
                    pkg4bRoots.Add(t.parent.gameObject);
            }
        }
        Debug.Log($"[DiegoPkg4b] Found {pkg4bRoots.Count} pkg4b building roots in tmpScene");

        // Collect all mainScene transforms by name
        var mainByName = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in mainScene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (!mainByName.ContainsKey(t.name)) mainByName[t.name] = t.gameObject;

        var mergedBuildings = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        foreach (var bgo in pkg4bRoots)
        {
            string bname = bgo.name;
            string parentName = bgo.transform.parent != null ? bgo.transform.parent.name : null;
            Transform targetParent = null;
            if (parentName != null && mainByName.TryGetValue(parentName, out var mp)) targetParent = mp.transform;

            if (mainByName.TryGetValue(bname, out var oldGo) && oldGo != null)
            {
                if (targetParent == null) targetParent = oldGo.transform.parent;
                UnityEngine.Object.DestroyImmediate(oldGo);
            }

            bgo.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(bgo, mainScene);
            if (targetParent != null) bgo.transform.SetParent(targetParent, true);
            mergedBuildings[bname] = bgo;
            Debug.Log($"[DiegoPkg4b] Merged building '{bname}' into mainScene (parent={(targetParent ? targetParent.name : "ROOT")})");
        }

        EditorSceneManager.CloseScene(tmpScene, true);
        AssetDatabase.DeleteAsset("Assets/SkiView/Scenes/_tmp_pkg4b_cedarbend.unity");
        EditorSceneManager.MarkSceneDirty(mainScene);
        EditorSceneManager.SaveScene(mainScene);

        // Count distinct materials in SkiViewLake_cedarbend.unity
        var mats = new HashSet<Material>();
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (r.enabled && r.gameObject.activeInHierarchy)
                foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
        Debug.Log($"[DiegoPkg4b] CedarBend distinct active materials={mats.Count}");

        // Shoot 4 stills: farmhouse_porch, barn, moorage, window_closeup
        string outDir = @"C:\Users\swlmh\skiview_xfer\nora_pkg4b_stills";
        Directory.CreateDirectory(outDir);
        var camGo = new GameObject("DiegoPkg4bCam");
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 42f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 1500f;
        var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;

        GameObject farm = null, barn = null, moor = null;
        foreach (var kv in mergedBuildings)
        {
            string ln = kv.Key.ToLowerInvariant();
            if (ln.Contains("farm") || ln.Contains("bldg0") || ln.Contains("house")) farm = kv.Value;
            else if (ln.Contains("barn") || ln.Contains("bldg1")) barn = kv.Value;
            else if (ln.Contains("moor") || ln.Contains("dock") || ln.Contains("bldg3")) moor = kv.Value;
        }
        // Fallback by bounds size/name
        foreach (var kv in mergedBuildings)
            Debug.Log($"[DiegoPkg4b] BLDG '{kv.Key}' center={GetBounds(kv.Value).center} size={GetBounds(kv.Value).size}");

        if (farm != null)
        {
            var b = GetBounds(farm);
            Vector3 waterDir = (new Vector3(0f, b.center.y, b.center.z) - b.center).normalized;
            if (waterDir.sqrMagnitude < 0.01f) waterDir = Vector3.right;
            Vector3 side = Vector3.Cross(Vector3.up, waterDir).normalized;
            Shoot(cam, rt, b.center + waterDir * 14f + side * 6f + Vector3.up * 2.0f, b.center - Vector3.up * 0.5f, Path.Combine(outDir, "farmhouse_porch.png"));
            Shoot(cam, rt, b.center + waterDir * 6.5f + side * 1.5f + Vector3.up * 1.0f, b.center + Vector3.up * 0.6f, Path.Combine(outDir, "window_closeup.png"));
        }
        if (barn != null)
        {
            var b = GetBounds(barn);
            Vector3 waterDir = (new Vector3(0f, b.center.y, b.center.z) - b.center).normalized;
            if (waterDir.sqrMagnitude < 0.01f) waterDir = Vector3.right;
            Vector3 side = Vector3.Cross(Vector3.up, waterDir).normalized;
            Shoot(cam, rt, b.center + waterDir * 18f + side * 10f + Vector3.up * 3.5f, b.center, Path.Combine(outDir, "barn.png"));
        }
        if (moor != null)
        {
            var b = GetBounds(moor);
            Vector3 waterDir = (new Vector3(0f, b.center.y, b.center.z) - b.center).normalized;
            if (waterDir.sqrMagnitude < 0.01f) waterDir = Vector3.right;
            Vector3 side = Vector3.Cross(Vector3.up, waterDir).normalized;
            Shoot(cam, rt, b.center + waterDir * 16f + side * 8f + Vector3.up * 4.0f, b.center, Path.Combine(outDir, "moorage.png"));
        }

        cam.targetTexture = null; rt.Release();
        UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(camGo);

        // Write per-lake phase camera poses for home, cedarbend, heronmarsh, saguaro in each lake's own course frame
        WritePerLakePhaseCams(@"C:\Users\swlmh\skiview_xfer\phase_cams_perlake.json");
        EditorApplication.Exit(0);
    }

    static void WritePerLakePhaseCams(string outPath)
    {
        var lakes = new (string key, string scene)[] {
            ("home", "Assets/SkiView/Scenes/SkiViewLake.unity"),
            ("cedarbend", "Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity"),
            ("heronmarsh", "Assets/SkiView/Scenes/SkiViewLake_heronmarsh.unity"),
            ("saguaro", "Assets/SkiView/Scenes/SkiViewLake_saguaro.unity"),
        };
        var phases = new (string name, Vector3 off, Vector3 lookOff, float fov)[] {
            ("01_pullout",    new Vector3(-7.0f, 1.35f, -3.2f), new Vector3(0f, 0.90f, 0f), 38f),
            ("02_wakecut",    new Vector3(0.0f, 1.65f, 7.2f),   new Vector3(0f, 0.85f, 0f), 36f),
            ("03_edgechange", new Vector3(5.6f, 1.55f, 5.2f),   new Vector3(0f, 0.90f, 0f), 38f),
            ("04_apex",       new Vector3(6.8f, 1.45f, 3.8f),   new Vector3(0f, 0.85f, 0f), 38f),
            ("05_turn",       new Vector3(6.2f, 1.50f, -4.4f),  new Vector3(0f, 0.85f, 0f), 38f),
        };
        var sb = new StringBuilder();
        sb.AppendLine("{");
        for (int li = 0; li < lakes.Length; li++)
        {
            var (key, sc) = lakes[li];
            EditorSceneManager.OpenScene(sc, OpenSceneMode.Single);
            var course = GameObject.Find("SlalomCourse");
            Vector3 cOrigin = course != null ? course.transform.position : Vector3.zero;
            Quaternion cRot = course != null ? course.transform.rotation : Quaternion.identity;
            sb.AppendLine($"  \"{key}\": {{");
            sb.AppendLine($"    \"scene\": \"{sc}\",");
            sb.AppendLine($"    \"course_origin\": [{cOrigin.x:F3}, {cOrigin.y:F3}, {cOrigin.z:F3}],");
            sb.AppendLine($"    \"course_yaw_deg\": {cRot.eulerAngles.y:F3},");
            sb.AppendLine("    \"phases\": {");
            for (int pi = 0; pi < phases.Length; pi++)
            {
                var (pn, off, lo, fov) = phases[pi];
                Vector3 wOff = cRot * off;
                Vector3 wLook = cRot * lo;
                string comma = pi + 1 < phases.Length ? "," : "";
                sb.AppendLine($"      \"{pn}\": {{ \"offset_course\": [{off.x:F3}, {off.y:F3}, {off.z:F3}], \"offset_world\": [{wOff.x:F3}, {wOff.y:F3}, {wOff.z:F3}], \"look_offset_world\": [{wLook.x:F3}, {wLook.y:F3}, {wLook.z:F3}], \"fov\": {fov:F1} }}{comma}");
            }
            sb.AppendLine("    }");
            sb.AppendLine(li + 1 < lakes.Length ? "  }," : "  }");
        }
        sb.AppendLine("}");
        File.WriteAllText(outPath, sb.ToString());
        Debug.Log("[DiegoPkg4b] Wrote per-lake phase cams to " + outPath);
    }

    static void Shoot(Camera cam, RenderTexture rt, Vector3 pos, Vector3 lookAt, string path)
    {
        cam.transform.position = pos; cam.transform.LookAt(lookAt, Vector3.up); cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = prev; UnityEngine.Object.DestroyImmediate(tex);
    }
}