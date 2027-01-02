using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DiegoFixSkierAvatar208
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

    static Avatar LoadMHAvatar()
    {
        foreach (var path in new[] {
            "Assets/SkiView/Skier/MHSkier/SkiView_Body_MHSkier.fbx",
            "Assets/SkiView/Skier/MHSkier/SkiView_Head_Cole_MH.fbx"
        })
        {
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                if (obj is Avatar av && av.isValid && av.isHuman) return av;
        }
        return null;
    }

    public static void Run()
    {
        var av = LoadMHAvatar();
        Debug.Log($"[DiegoFixAvatar] Loaded MH Avatar={(av ? av.name : "NULL")} valid={(av && av.isValid)} human={(av && av.isHuman)}");
        var bodyFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Body_MHSkier.fbx");
        var headFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Head_Cole_MH.fbx");
        var hairFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Hair_Cole_MH.fbx");
        var mBody = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_MHSkier_Body.mat");
        var mGear = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_MHSkier_GearAtlas.mat");
        var mHead = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Head.mat");
        var mEyes = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Eyes.mat");
        var mHair = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Hair_WetCards.mat");

        foreach (var sp in All13)
        {
            var scene = EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            bool dirty = false;
            var skierGo = GameObject.Find("Skier");
            Animator anim = null;
            GameObject rider = null;
            if (skierGo != null)
            {
                // Find any child with Animator or named Rider* / *Skier*
                for (int i = skierGo.transform.childCount - 1; i >= 0; i--)
                {
                    var ch = skierGo.transform.GetChild(i);
                    if (ch.name == "Rider_MHSkier") { rider = ch.gameObject; anim = ch.GetComponent<Animator>(); }
                    else if (ch.name.StartsWith("Rider_") || ch.name.Contains("SV_Skier") || ch.name.Contains("SkierV5"))
                    {
                        UnityEngine.Object.DestroyImmediate(ch.gameObject);
                        dirty = true;
                    }
                }
            }
            if (rider == null && skierGo != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(bodyFbx);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "Rider_MHSkier";
                inst.transform.SetParent(skierGo.transform, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
                rider = inst;
                anim = inst.GetComponent<Animator>() ?? inst.AddComponent<Animator>();
                var boneMap = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                    if (!boneMap.ContainsKey(t.name)) boneMap[t.name] = t;
                foreach (var sub in new[] { headFbx, hairFbx })
                {
                    var tmp = (GameObject)PrefabUtility.InstantiatePrefab(sub);
                    PrefabUtility.UnpackPrefabInstance(tmp, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    foreach (var smr in tmp.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        smr.transform.SetParent(inst.transform, false);
                        var ob = smr.bones; var nb = new Transform[ob.Length];
                        for (int k = 0; k < ob.Length; k++) nb[k] = (ob[k] != null && boneMap.TryGetValue(ob[k].name, out var m)) ? m : inst.transform;
                        smr.bones = nb;
                        if (smr.rootBone != null && boneMap.TryGetValue(smr.rootBone.name, out var rb)) smr.rootBone = rb;
                    }
                    UnityEngine.Object.DestroyImmediate(tmp);
                }
                var lod0 = new List<Renderer>(); var lod1 = new List<Renderer>(); var lod2 = new List<Renderer>();
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    string n = smr.name;
                    if (n.IndexOf("Head", StringComparison.OrdinalIgnoreCase) >= 0) smr.sharedMaterials = smr.sharedMaterials.Length >= 2 ? new[] { mHead, mEyes } : new[] { mHead };
                    else if (n.IndexOf("Hair", StringComparison.OrdinalIgnoreCase) >= 0) smr.sharedMaterial = mHair;
                    else if (n.IndexOf("Body", StringComparison.OrdinalIgnoreCase) >= 0) smr.sharedMaterial = mBody;
                    else smr.sharedMaterial = mGear;
                    if (n.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase)) lod2.Add(smr);
                    else if (n.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase)) lod1.Add(smr);
                    else lod0.Add(smr);
                }
                var lg = inst.GetComponent<LODGroup>() ?? inst.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(0.35f, lod0.ToArray()), new LOD(0.12f, lod1.Count > 0 ? lod1.ToArray() : lod0.ToArray()), new LOD(0.01f, lod2.Count > 0 ? lod2.ToArray() : lod0.ToArray()) });
                lg.RecalculateBounds();
                dirty = true;
            }
            if (rider != null)
            {
                if (anim == null) { anim = rider.AddComponent<Animator>(); dirty = true; }
                if (anim.avatar == null || !anim.avatar.isHuman) { anim.avatar = av; dirty = true; }
                // Also ensure SkierRig component on Skier points to this animator if needed
                Debug.Log($"[DiegoFixAvatar] {Path.GetFileName(sp)}: rider={rider.name} avatar={(anim.avatar ? anim.avatar.name : "NULL")} dirty={dirty}");
            }
            else
            {
                Debug.LogError($"[DiegoFixAvatar] {Path.GetFileName(sp)}: Skier GO not found!");
            }
            if (dirty) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
        }
        EditorApplication.Exit(0);
    }
}