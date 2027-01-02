using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DiegoSceneTools208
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

    static Material FindMat(string name)
    {
        var guids = AssetDatabase.FindAssets($"t:Material {name}");
        foreach (var g in guids)
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(p).Equals(name, StringComparison.OrdinalIgnoreCase))
                return AssetDatabase.LoadAssetAtPath<Material>(p);
        }
        return null;
    }

    public static void ReapplyMHSkierAndFixBoatAll13()
    {
        int swapped = 0, boatFixed = 0;
        var bodyFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Body_MHSkier.fbx");
        var headFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Head_Cole_MH.fbx");
        var hairFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Hair_Cole_MH.fbx");
        var mBody = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_MHSkier_Body.mat");
        var mGear = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_MHSkier_GearAtlas.mat");
        var mHead = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Head.mat");
        var mEyes = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Eyes.mat");
        var mHair = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Hair_WetCards.mat");

        var mGelcoat = FindMat("M_Gelcoat_Deck");
        var mCockpit = FindMat("M_SV200_CockpitHW");
        var mGlass = FindMat("M_Glass");
        Debug.Log($"[DiegoSceneTools208] Boat mats: gelcoat={(mGelcoat ? mGelcoat.name : "NULL")} cockpit={(mCockpit ? mCockpit.name : "NULL")} glass={(mGlass ? mGlass.name : "NULL")}");

        foreach (var sp in All13)
        {
            var scene = EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            bool dirty = false;

            // 1. Fix any null/missing material on SkiBoat_LOD*
            foreach (var mr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!mr.name.StartsWith("SkiBoat_", StringComparison.OrdinalIgnoreCase)) continue;
                var mats = mr.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || mats[i].shader == null || mats[i].shader.name == "Hidden/InternalErrorShader")
                    {
                        if (i == 0 && mGelcoat != null) { mats[i] = mGelcoat; changed = true; }
                        else if (i == 1 && mCockpit != null) { mats[i] = mCockpit; changed = true; }
                        else if (i == 2 && mGlass != null) { mats[i] = mGlass; changed = true; }
                    }
                }
                if (changed) { mr.sharedMaterials = mats; dirty = true; boatFixed++; Debug.Log($"[DiegoSceneTools208] Fixed boat mats on {Path.GetFileName(sp)}/{mr.name}"); }
            }

            // 2. Swap old skier (Skier_SV_Skier or Rider_SV_Skier*) -> Rider_MHSkier
            GameObject oldR = null, existingNew = null;
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name == "Rider_MHSkier") existingNew = t.gameObject;
                else if (t.name == "Skier_SV_Skier" || t.name.StartsWith("Rider_SV_Skier")) oldR = t.gameObject;
            }
            if (oldR != null)
            {
                if (existingNew != null) UnityEngine.Object.DestroyImmediate(existingNew);
                Transform parent = oldR.transform.parent;
                Vector3 lpos = oldR.transform.localPosition;
                Quaternion lrot = oldR.transform.localRotation;
                Vector3 lscl = oldR.transform.localScale;
                RuntimeAnimatorController ctrl = null;
                var oldAnim = oldR.GetComponent<Animator>();
                if (oldAnim != null) ctrl = oldAnim.runtimeAnimatorController;

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(bodyFbx);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "Rider_MHSkier";
                inst.transform.SetParent(parent, false);
                inst.transform.localPosition = lpos;
                inst.transform.localRotation = lrot;
                inst.transform.localScale = lscl;

                var anim = inst.GetComponent<Animator>();
                if (anim == null) anim = inst.AddComponent<Animator>();
                if (ctrl != null) anim.runtimeAnimatorController = ctrl;

                var boneMap = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                    if (!boneMap.ContainsKey(t.name)) boneMap[t.name] = t;

                AttachSubFbx(inst, headFbx, boneMap);
                AttachSubFbx(inst, hairFbx, boneMap);

                var lod0 = new List<Renderer>();
                var lod1 = new List<Renderer>();
                var lod2 = new List<Renderer>();
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    string n = smr.name;
                    if (n.IndexOf("Head", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (smr.sharedMaterials.Length >= 2) smr.sharedMaterials = new[] { mHead, mEyes };
                        else smr.sharedMaterial = mHead;
                    }
                    else if (n.IndexOf("Hair", StringComparison.OrdinalIgnoreCase) >= 0) smr.sharedMaterial = mHair;
                    else if (n.IndexOf("Body", StringComparison.OrdinalIgnoreCase) >= 0) smr.sharedMaterial = mBody;
                    else smr.sharedMaterial = mGear;

                    if (n.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase)) lod2.Add(smr);
                    else if (n.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase)) lod1.Add(smr);
                    else lod0.Add(smr);
                }
                var lg = inst.GetComponent<LODGroup>() ?? inst.AddComponent<LODGroup>();
                lg.SetLODs(new[] {
                    new LOD(0.35f, lod0.ToArray()),
                    new LOD(0.12f, lod1.Count > 0 ? lod1.ToArray() : lod0.ToArray()),
                    new LOD(0.01f, lod2.Count > 0 ? lod2.ToArray() : lod0.ToArray()),
                });
                lg.RecalculateBounds();

                UnityEngine.Object.DestroyImmediate(oldR);
                dirty = true;
                swapped++;
                Debug.Log($"[DiegoSceneTools208] Swapped {Path.GetFileName(sp)} -> Rider_MHSkier");
            }
            if (dirty) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
        }
        Debug.Log($"[DiegoSceneTools208] DONE swapped={swapped} boatFixed={boatFixed}");
    }

    static void AttachSubFbx(GameObject root, GameObject fbx, Dictionary<string, Transform> boneMap)
    {
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        PrefabUtility.UnpackPrefabInstance(tmp, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (var smr in tmp.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var go = smr.gameObject;
            go.transform.SetParent(root.transform, false);
            var origBones = smr.bones;
            var newBones = new Transform[origBones.Length];
            for (int i = 0; i < origBones.Length; i++)
                newBones[i] = (origBones[i] != null && boneMap.TryGetValue(origBones[i].name, out var mapped)) ? mapped : root.transform;
            smr.bones = newBones;
            if (smr.rootBone != null && boneMap.TryGetValue(smr.rootBone.name, out var rb))
                smr.rootBone = rb;
        }
        UnityEngine.Object.DestroyImmediate(tmp);
    }

    public static void RunPkg5SwapAndStills()
    {
        ReapplyMHSkierAndFixBoatAll13();
        string outDir = @"C:\Users\swlmh\skiview_xfer\nora_pkg2_stills_v4";
        Directory.CreateDirectory(outDir);
        CaptureBoatStills("Assets/SkiView/Scenes/SkiViewLake.unity", outDir, "home");
        CaptureBoatStills("Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity", outDir, "cedarbend");
        EditorApplication.Exit(0);
    }

    static void CaptureBoatStills(string scenePath, string outDir, string tag)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var boat = GameObject.Find("Boat_SWLM_SkiView") ?? GameObject.Find("Boat");
        if (boat == null) return;
        Vector3 bp = boat.transform.position, fwd = boat.transform.forward, right = boat.transform.right;
        var camGo = new GameObject("DiegoStillCam");
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 42f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 1500f;
        var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        Shoot(cam, rt, bp + right * 7.2f + Vector3.up * 1.45f + fwd * 0.3f, bp + Vector3.up * 0.65f, Path.Combine(outDir, $"{tag}_side.png"));
        Shoot(cam, rt, bp - fwd * 9.5f + Vector3.up * 2.6f + right * 1.5f, bp + Vector3.up * 0.8f + fwd * 1.0f, Path.Combine(outDir, $"{tag}_chase.png"));
        Shoot(cam, rt, bp - fwd * 2.2f + Vector3.up * 2.35f + right * 1.4f, bp + Vector3.up * 0.75f + fwd * 0.6f, Path.Combine(outDir, $"{tag}_cockpit.png"));
        cam.targetTexture = null; rt.Release();
        UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(camGo);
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