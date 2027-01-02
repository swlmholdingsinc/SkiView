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
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                if (obj is Avatar av && av.isValid && av.isHuman) return av;
        return null;
    }

    public static void Run()
    {
        var av = LoadMHAvatar();
        var bodyFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Body_MHSkier.fbx");
        var headFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Head_Cole_MH.fbx");
        var hairFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Skier/MHSkier/SkiView_Hair_Cole_MH.fbx");
        var mBody = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_MHSkier_Body.mat");
        var mGear = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_MHSkier_GearAtlas.mat");
        var mHead = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Head.mat");
        var mEyes = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Eyes.mat");
        var mHair = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkiView/Skier/MHSkier/Materials/M_Cole_Hair_WetCards.mat");
        Debug.Log($"[DiegoFixAvatar] MH Avatar={(av ? av.name : "NULL")}");

        int fixedCount = 0;
        foreach (var sp in All13)
        {
            var scene = EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            bool dirty = false;

            var rig = UnityEngine.Object.FindFirstObjectByType<SkiView.SkierRig>(FindObjectsInactive.Include);
            GameObject rider = null;
            Animator anim = null;
            Transform parent = null;
            Vector3 lpos = Vector3.zero, lscl = Vector3.one;
            Quaternion lrot = Quaternion.identity;
            RuntimeAnimatorController ctrl = null;

            if (rig != null && rig.animator != null)
            {
                anim = rig.animator;
                rider = anim.gameObject;
                parent = rider.transform.parent;
                lpos = rider.transform.localPosition;
                lrot = rider.transform.localRotation;
                lscl = rider.transform.localScale;
                ctrl = anim.runtimeAnimatorController;
            }
            else
            {
                foreach (var a in UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (a.name.Contains("Rider") || a.name.Contains("Skier"))
                    {
                        anim = a; rider = a.gameObject; parent = rider.transform.parent;
                        lpos = rider.transform.localPosition; lrot = rider.transform.localRotation; lscl = rider.transform.localScale;
                        ctrl = a.runtimeAnimatorController;
                        break;
                    }
                }
            }

            string reason = "OK";
            if (rider == null)
            {
                reason = "NO_RIDER_FOUND";
            }
            else if (rider.name != "Rider_MHSkier")
            {
                reason = $"SWAPPED({rider.name}->Rider_MHSkier)";
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(bodyFbx);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "Rider_MHSkier";
                inst.transform.SetParent(parent, false);
                inst.transform.localPosition = lpos;
                inst.transform.localRotation = lrot;
                inst.transform.localScale = lscl;
                var newAnim = inst.GetComponent<Animator>() ?? inst.AddComponent<Animator>();
                newAnim.avatar = av;
                if (ctrl != null) newAnim.runtimeAnimatorController = ctrl;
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
                if (rig != null) rig.animator = newAnim;
                UnityEngine.Object.DestroyImmediate(rider);
                dirty = true; fixedCount++;
            }
            else if (anim.avatar == null || !anim.avatar.isValid || !anim.avatar.isHuman)
            {
                reason = $"AVATAR_SET({(anim.avatar ? anim.avatar.name : "NULL")}->{av.name})";
                anim.avatar = av;
                dirty = true; fixedCount++;
            }

            Debug.Log($"[DiegoFixAvatar] {Path.GetFileName(sp),-35} {reason}");
            if (dirty) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
        }
        Debug.Log($"[DiegoFixAvatar] COMPLETE fixed={fixedCount}");
        // Also ensure boat mats on tallpine/gulfwind/marrowind
        DiegoSceneTools208.ReapplyMHSkierAndFixBoatAll13();
        EditorApplication.Exit(0);
    }
}