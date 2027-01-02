using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class DiegoHollyFemaleV107Builder
{
    const string ROOT = "Assets/SkiView/Skier/MHSkier_F";
    const string TEX = ROOT + "/Textures";
    const string MAT = ROOT + "/Materials";
    const string RES = "Assets/SkiView/Resources/SkierMH";

    static readonly string[] All13 = {
        "Assets/SkiView/Scenes/SkiViewLake.unity",
        "Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity",
        "Assets/SkiView/Scenes/SkiViewLake_cypress.unity",
        "Assets/SkiView/Scenes/SkiViewLake_emerald.unity",
        "Assets/SkiView/Scenes/SkiViewLake_glacier.unity",
        "Assets/SkiView/Scenes/SkiViewLake_gulfwind.unity",
        "Assets/SkiView/Scenes/SkiViewLake_marrowind.unity",
        "Assets/SkiView/Scenes/SkiViewLake_midnight.unity",
        "Assets/SkiView/Scenes/SkiViewLake_nightfire.unity",
        "Assets/SkiView/Scenes/SkiViewLake_redrock.unity",
        "Assets/SkiView/Scenes/SkiViewLake_sunburst.unity",
        "Assets/SkiView/Scenes/SkiViewLake_sunset.unity",
        "Assets/SkiView/Scenes/SkiViewLake_willow.unity",
    };

    public static void BuildAuditAndShoot()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Directory.CreateDirectory(MAT);
        Directory.CreateDirectory(RES);

        // 1. Build 5 URP/Lit materials matching Holly v107 materials.json
        var mHannahSkin = CreateOrUpdateLit(MAT + "/M_MHSkier_Hannah_Skin.mat",
            TEX + "/T_Hannah_SkinAtlas_BaseColor_4x2k.png",
            TEX + "/T_Hannah_SkinAtlas_Normal_4x2k.png",
            TEX + "/T_Hannah_SkinAtlas_MaskMS_2x1k.png", false, 0.35f);
        var mSofiaSkin = CreateOrUpdateLit(MAT + "/M_MHSkier_Sofia_Skin.mat",
            TEX + "/T_Sofia_SkinAtlas_BaseColor_4x2k.png",
            TEX + "/T_Sofia_SkinAtlas_Normal_4x2k.png",
            TEX + "/T_Sofia_SkinAtlas_MaskMS_2x1k.png", false, 0.35f);
        var mGear = CreateOrUpdateLit(MAT + "/M_MHSkier_F_GearAtlas.mat",
            TEX + "/T_MHSkier_F_GearAtlas_BaseColor_2k.png",
            TEX + "/T_MHSkier_F_GearAtlas_Normal_2k.png",
            TEX + "/T_MHSkier_F_GearAtlas_MaskMS_1k.png", false, 0.35f);
        var mHannahHair = CreateOrUpdateLit(MAT + "/M_MHSkier_Hannah_Hair.mat",
            TEX + "/T_Hannah_Hair_BaseColorAlpha_1k.png",
            TEX + "/T_Hannah_Hair_Normal_1k.png",
            TEX + "/T_Hannah_Hair_MaskMS_512.png", true, 0.35f);
        var mSofiaHair = CreateOrUpdateLit(MAT + "/M_MHSkier_Sofia_Hair.mat",
            TEX + "/T_Sofia_Hair_BaseColorAlpha_1k.png",
            TEX + "/T_Sofia_Hair_Normal_1k.png",
            TEX + "/T_Sofia_Hair_MaskMS_512.png", true, 0.35f);

        AssetDatabase.SaveAssets();

        // 2. Build Hannah & Sofia prefabs in Assets/SkiView/Resources/SkierMH/
        var pfHannah = BuildRiderPrefab("Hannah",
            ROOT + "/SkiView_Body_MHSkier_F.fbx",
            ROOT + "/SkiView_Head_MHSkier_Hannah.fbx",
            mHannahSkin, mGear, mHannahHair,
            RES + "/Rider_MHSkier_Hannah.prefab");
        var pfSofia = BuildRiderPrefab("Sofia",
            ROOT + "/SkiView_Body_MHSkier_F.fbx",
            ROOT + "/SkiView_Head_MHSkier_Sofia.fbx",
            mSofiaSkin, mGear, mSofiaHair,
            RES + "/Rider_MHSkier_Sofia.prefab");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. Audit all 13 lakes for errShader / null materials (active non-trail renderers + prefabs)
        var scenes = Directory.GetFiles("Assets/SkiView/Scenes", "SkiViewLake*.unity");
        Array.Sort(scenes, StringComparer.OrdinalIgnoreCase);
        int totalErr = 0, totalNull = 0;
        foreach (var sp in scenes)
        {
            EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            int e = 0, n = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (r is ParticleSystemRenderer && i > 0) continue; // unused trail material slot
                    if (ms[i] == null) { n++; Debug.Log($"[HollyV107Null] {Path.GetFileNameWithoutExtension(sp)}/{r.name} slot={i}"); }
                    else if (ms[i].shader == null || ms[i].shader.name == "Hidden/InternalErrorShader") e++;
                }
            }
            totalErr += e; totalNull += n;
            Debug.Log($"[HollyV107Audit] {Path.GetFileNameWithoutExtension(sp)}: activeErr={e} activeNull={n}");
        }
        Debug.Log($"[HollyV107Audit] ALL {scenes.Length} LAKES TOTAL: activeErr={totalErr} activeNull={totalNull}");

        // 4. Capture front, side, and slalom-pose stills on Home & Cedar Bend for Hannah & Sofia
        string outDir = @"D:\SkiViewScratch\holly_f_v107_stills";
        Directory.CreateDirectory(outDir);
        ShootLake("Assets/SkiView/Scenes/SkiViewLake.unity", "home", pfHannah, pfSofia, outDir);
        ShootLake("Assets/SkiView/Scenes/SkiViewLake_cedarbend.unity", "cedarbend", pfHannah, pfSofia, outDir);

        EditorApplication.Exit(totalErr == 0 && totalNull == 0 ? 0 : 1);
    }

    static Material CreateOrUpdateLit(string matPath, string baseTex, string nrmTex, string msTex, bool alphaClip, float cutoff)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) throw new Exception("URP/Lit shader not found");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, matPath); }
        else mat.shader = sh;

        mat.SetFloat("_Surface", 0f); // Opaque
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_ZWrite", 1f);
        mat.SetColor("_BaseColor", Color.white);
        var tb = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTex);
        var tn = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmTex);
        var tm = AssetDatabase.LoadAssetAtPath<Texture2D>(msTex);
        if (tb != null) mat.SetTexture("_BaseMap", tb);
        if (tn != null) { mat.SetTexture("_BumpMap", tn); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP"); }
        if (tm != null) { mat.SetTexture("_MetallicGlossMap", tm); mat.SetFloat("_Metallic", 1f); mat.SetFloat("_Smoothness", 1f); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); }
        else { mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", 0.35f); }

        if (alphaClip)
        {
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", cutoff);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", 0f); // Double-sided hair cards
            mat.renderQueue = (int)RenderQueue.AlphaTest;
        }
        else
        {
            mat.SetFloat("_AlphaClip", 0f);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", 2f); // Back-face culling
            mat.renderQueue = (int)RenderQueue.Geometry;
        }
        EditorUtility.SetDirty(mat);
        Debug.Log($"[HollyV107Mat] {matPath}: base={(tb!=null)} nrm={(tn!=null)} ms={(tm!=null)} alphaClip={alphaClip}");
        return mat;
    }

    static GameObject BuildRiderPrefab(string who, string bodyPath, string headPath, Material mSkin, Material mGear, Material mHair, string prefabPath)
    {
        var bodyFbx = AssetDatabase.LoadAssetAtPath<GameObject>(bodyPath);
        var headFbx = AssetDatabase.LoadAssetAtPath<GameObject>(headPath);
        if (bodyFbx == null || headFbx == null) throw new Exception($"Missing FBX for {who}: body={bodyFbx!=null} head={headFbx!=null}");

        // Find valid Humanoid Avatar on Head FBX
        Avatar headAvatar = null;
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(headPath))
            if (obj is Avatar av && av.isValid && av.isHuman) { headAvatar = av; break; }
        Debug.Log($"[HollyV107Prefab] {who}: headAvatar={(headAvatar!=null ? headAvatar.name : "NULL")} isHuman={(headAvatar!=null && headAvatar.isHuman)}");

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(bodyFbx);
        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        inst.name = "Rider_MHSkier_" + who;

        var anim = inst.GetComponent<Animator>(); if (anim == null) anim = inst.AddComponent<Animator>();
        if (headAvatar != null) anim.avatar = headAvatar;

        var boneMap = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            if (!boneMap.ContainsKey(t.name)) boneMap[t.name] = t;

        // Attach Head + Hair SMRs from headFbx onto body's 71 Mixamo bones, recomputing bindposes so Head & Eyes stay at exact 0.000 mm authored world position
        string meshDir = ROOT + "/Meshes";
        Directory.CreateDirectory(meshDir);
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(headFbx);
        PrefabUtility.UnpackPrefabInstance(tmp, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (var smr in tmp.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var go = smr.gameObject;
            // Compute authored world-space bone deltas before reparenting: head mesh vertices are authored in headFbx's bind pose
            var origMesh = smr.sharedMesh;
            var origBones = smr.bones;
            var origBind = origMesh.bindposes;
            // Bake vertices from headFbx's rest pose into inst's root space, then compute clean bindposes for body's bones
            var newBones = new Transform[origBones.Length];
            var newBind = new Matrix4x4[origBones.Length];
            go.transform.SetParent(inst.transform, false);
            Matrix4x4 meshToWorld = go.transform.localToWorldMatrix;
            for (int i = 0; i < origBones.Length; i++)
            {
                var nb = (origBones[i] != null && boneMap.TryGetValue(origBones[i].name, out var mapped)) ? mapped : inst.transform;
                newBones[i] = nb;
                // Keep exact authored vertex placement: oldBone_world * origBind[i] = meshToWorld  ==>  newBind[i] = newBone.worldToLocal * (oldBone_world * origBind[i])
                Matrix4x4 oldRest = (origBones[i] != null) ? (origBones[i].localToWorldMatrix * origBind[i]) : meshToWorld;
                newBind[i] = nb.worldToLocalMatrix * oldRest;
            }
            var meshCopy = UnityEngine.Object.Instantiate(origMesh);
            meshCopy.name = origMesh.name + "_Rebound";
            meshCopy.bindposes = newBind;
            string mPath = $"{meshDir}/{who}_{smr.name}_Rebound.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(mPath) != null) AssetDatabase.DeleteAsset(mPath);
            AssetDatabase.CreateAsset(meshCopy, mPath);
            smr.sharedMesh = meshCopy;
            smr.bones = newBones;
            if (smr.rootBone != null && boneMap.TryGetValue(smr.rootBone.name, out var rb))
                smr.rootBone = rb;
        }
        UnityEngine.Object.DestroyImmediate(tmp);

        var lod0 = new List<Renderer>();
        var lod1 = new List<Renderer>();
        var lod2 = new List<Renderer>();
        int[] tris = new int[3];
        var uniqMats = new HashSet<Material>();

        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            string n = smr.name;
            bool isHair = n.IndexOf("Hair", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isGear = n.IndexOf("Gear", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Vest", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Short", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Glove", StringComparison.OrdinalIgnoreCase) >= 0;
            Material mat = isHair ? mHair : (isGear ? mGear : mSkin);

            // Handle multi-submesh SMRs (e.g. Head+Hair or Body+Gear) by checking original material names
            var orig = smr.sharedMaterials;
            var assigned = new Material[orig.Length];
            for (int i = 0; i < orig.Length; i++)
            {
                string mn = orig[i] != null ? orig[i].name : "";
                if (mn.IndexOf("Hair", StringComparison.OrdinalIgnoreCase) >= 0) assigned[i] = mHair;
                else if (mn.IndexOf("Gear", StringComparison.OrdinalIgnoreCase) >= 0) assigned[i] = mGear;
                else if (mn.IndexOf("Skin", StringComparison.OrdinalIgnoreCase) >= 0 || mn.IndexOf("Head", StringComparison.OrdinalIgnoreCase) >= 0 || mn.IndexOf("Body", StringComparison.OrdinalIgnoreCase) >= 0) assigned[i] = mSkin;
                else assigned[i] = mat;
                uniqMats.Add(assigned[i]);
            }
            smr.sharedMaterials = assigned;

            int lodIdx = n.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase) ? 2 : (n.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            if (lodIdx == 2) lod2.Add(smr); else if (lodIdx == 1) lod1.Add(smr); else lod0.Add(smr);

            // LOD2-only shadow casting; Hair never casts shadows
            bool hairOnly = isHair || (assigned.Length == 1 && assigned[0] == mHair);
            smr.shadowCastingMode = (!hairOnly && lodIdx == 2) ? ShadowCastingMode.On : ShadowCastingMode.Off;
            smr.receiveShadows = true;

            int t = smr.sharedMesh != null ? smr.sharedMesh.triangles.Length / 3 : 0;
            tris[lodIdx] += t;
            Debug.Log($"[HollyV107SMR] {who} {n}: lod={lodIdx} tris={t} mats={assigned.Length} ({string.Join(",", Array.ConvertAll(assigned, x => x.name))}) castShadow={smr.shadowCastingMode}");
        }

        var lg = inst.GetComponent<LODGroup>(); if (lg == null) lg = inst.AddComponent<LODGroup>();
        lg.SetLODs(new[] {
            new LOD(0.35f, lod0.ToArray()),
            new LOD(0.12f, lod1.Count > 0 ? lod1.ToArray() : lod0.ToArray()),
            new LOD(0.01f, lod2.Count > 0 ? lod2.ToArray() : lod0.ToArray()),
        });
        lg.RecalculateBounds();

        Debug.Log($"[HollyV107Summary] {who}: bones={boneMap.Count} LOD0={tris[0]} LOD1={tris[1]} LOD2={tris[2]} uniqMats={uniqMats.Count}");
        var saved = PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
        UnityEngine.Object.DestroyImmediate(inst);
        return saved;
    }

    static void ShootLake(string scenePath, string lakeTag, GameObject pfHannah, GameObject pfSofia, string outDir)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var rig = UnityEngine.Object.FindFirstObjectByType<SkiView.SkierRig>();
        var male = GameObject.Find("Rider_MHSkier");
        if (rig == null || male == null) { Debug.LogWarning($"[HollyV107Shoot] Missing rig/male in {lakeTag}"); return; }
        male.SetActive(false);

        // Load slalom stance clip for pose still
        AnimationClip slalomClip = null;
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath("Assets/SkiView/Skier/MHSkier_F/SkiView_Anim_PowerGrip_13in_F.fbx"))
            if (obj is AnimationClip c && !c.name.StartsWith("__preview__")) { slalomClip = c; break; }

        foreach (var pair in new[] { ("hannah", pfHannah), ("sofia", pfSofia) })
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(pair.Item2, male.transform.parent);
            inst.transform.localPosition = male.transform.localPosition;
            inst.transform.localRotation = male.transform.localRotation;
            inst.transform.localScale = male.transform.localScale;
            var lg = inst.GetComponent<LODGroup>();
            if (lg != null) lg.ForceLOD(0);

            Vector3 ctr = inst.transform.position + Vector3.up * 0.95f;
            Vector3 fwd = inst.transform.forward;
            Vector3 right = inst.transform.right;

            // 1. Front close-up (A-pose / bind)
            Capture(ctr + fwd * 2.1f + Vector3.up * 0.15f, ctr + Vector3.up * 0.10f, 38f, Path.Combine(outDir, $"{lakeTag}_{pair.Item1}_front.png"));
            // 2. Side / 3/4 back-collar & vest-shorts hem view
            Capture(ctr + right * 1.9f - fwd * 0.7f + Vector3.up * 0.12f, ctr + Vector3.up * 0.08f, 38f, Path.Combine(outDir, $"{lakeTag}_{pair.Item1}_side.png"));
            // 3. Slalom lean pose (apply PowerGrip clip + slalom edge roll)
            if (slalomClip != null) slalomClip.SampleAnimation(inst, slalomClip.length * 0.5f);
            inst.transform.localRotation = male.transform.localRotation * Quaternion.Euler(0f, 0f, -24f);
            Capture(ctr + fwd * 2.4f + right * 0.9f + Vector3.up * 0.10f, ctr + Vector3.up * 0.05f, 38f, Path.Combine(outDir, $"{lakeTag}_{pair.Item1}_slalom.png"));

            UnityEngine.Object.DestroyImmediate(inst);
        }
        male.SetActive(true);
    }

    static void Capture(Vector3 pos, Vector3 target, float fov, string path)
    {
        var go = new GameObject("__HollyCam");
        var cam = go.AddComponent<Camera>();
        cam.transform.position = pos;
        cam.transform.LookAt(target, Vector3.up);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 500f;
        var rt = new RenderTexture(1280, 1280, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 1280, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 1280), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
        UnityEngine.Object.DestroyImmediate(go);
    }
}
