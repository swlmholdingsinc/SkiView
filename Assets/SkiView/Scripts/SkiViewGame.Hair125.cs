using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>#125: Holly's hair V1 (cap + fringe + cards) and jump helmet V1, skinned 100% to mixamorig:Head.
    /// Loaded from Resources/Hair125, rebound onto the live skier bones as separate SkinnedMeshRenderers.
    /// Jump: helmet + strap on, cards + fringe off, cap stays.</summary>
    public partial class SkiViewGame
    {
        bool Helmet125Ready { get { EnsureHair125(); return helmet125 != null; } }
        GameObject hair125, helmet125;
        bool hairLodForced125;   // 6d2b-1: true while face-cam holds the hair LODGroup at LOD0
        readonly List<Renderer> hairCards125 = new List<Renderer>();
        bool hair125Tried;

        void EnsureHair125() { if (IsMHSkierPackage) { hair125Tried = true; return; } EnsureHair125_Impl(); } void EnsureHair125_Impl()
        {
            if (hair125Tried) return;
            hair125Tried = true;
            if (rig == null || rig.animator == null) return;
            var root = rig.animator.transform;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            // r6b21 hair bind: official #125 atlas only (the r6b6 strands sheet is light grey and read as a grey dome in game)
            var tex = Resources.Load<Texture2D>("Hair125/T_SkiView_HeadHair_BaseColorAlpha_1k");
            var nrm = Resources.Load<Texture2D>("Hair125/T_SkiView_HeadHair_Normal_1k");
            var mask = Resources.Load<Texture2D>("Hair125/T_SkiView_HeadHair_MaskMS_1k");   // A = smoothness (R metal 0, G, B wet)
            var lit = FindLitShader125();
            var anisoHairProto = Resources.Load<Material>("Materials125/AnisoHair125");
            Material Mat(string n, Color c, float smooth, bool clip, bool forceLit = false)
            {
                bool hairish = n.Contains("Hair");
                // lookfix2: Cap prefers URP Lit (Holly face-cam); Cards stay Aniso
                var m = (!forceLit && hairish && anisoHairProto != null) ? new Material(anisoHairProto) { name = n } : new Material(lit) { name = n };
                m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                if (m.HasProperty("_Wetness")) m.SetFloat("_Wetness", 0.42f);
                if (m.HasProperty("_SpecIntensity")) m.SetFloat("_SpecIntensity", 0.22f);
                if (m.HasProperty("_SpecExp1")) m.SetFloat("_SpecExp1", 84f);
                if (m.HasProperty("_SpecExp2")) m.SetFloat("_SpecExp2", 16f);
                if (tex != null && (c == Color.white || hairish)) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MaskMS")) m.SetTexture("_MaskMS", hairish && mask != null ? mask : Texture2D.whiteTexture);   // V3 hair: bind MaskMS on cap and cards (wisps/cards UVs land on the atlas)
                if (nrm != null && (c == Color.white || hairish)) { m.SetTexture("_BumpMap", nrm); if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f); else m.EnableKeyword("_NORMALMAP"); if (c == Color.white) m.EnableKeyword("_NORMALMAP"); }   /* hair v8 (Karthik-approved 6d2e): cap normal map live (URP Lit has _BumpScale, so the keyword was never set) */
                if (clip) { m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.35f); m.EnableKeyword("_ALPHATEST_ON"); m.SetFloat("_Cull", 0f); m.renderQueue = 2450; } else { if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 0f); if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0f); m.DisableKeyword("_ALPHATEST_ON"); m.renderQueue = 2000; }
                return m;
            }
            var mCap = Mat("M_SkiView_HairCap", Color.white, 0.52f, false, forceLit: true);   // wetter cap: 0.30 read as a dry flat shell; cards still carry the strand silhouette
            var mCards = Mat("M_SkiView_HairCards", Color.white, 0.6f, true);
            { // r6b6b: cards need the legacy alpha-cut strand sheet (full-bleed alpha=1 turned them into opaque slabs shadowing the cap)
              var legacy = Resources.Load<Texture2D>("Hair125/T_HairCards_Alpha_1k"); if (legacy == null) legacy = Resources.Load<Texture2D>("Hair125/T_SkiView_HeadHair_BaseColorAlpha_1k"); /* r6b7: neutral feathered strand atlas, zero skin islands */ var legacyN = Resources.Load<Texture2D>("Hair125/T_SkiView_HeadHair_Normal_1k");
              if (legacy != null) mCards.SetTexture("_BaseMap", legacy); if (legacyN != null) mCards.SetTexture("_BumpMap", legacyN); }
            // r6b10: Hide ALL pre-baked Hair/Helmet renderers already serialized inside .unity scenes (including pre-baked SkiView_HeadHair_V1_InGameOnly / SkiView_HairCap_LOD0 using old dark URP Lit) BEFORE spawning fresh AnisoHair125!
            foreach (var preR in root.GetComponentsInChildren<Renderer>(true))
            {
                string pn = preR.name;
                if (pn.IndexOf("Hair", System.StringComparison.OrdinalIgnoreCase) >= 0 || pn.IndexOf("Helmet", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    preR.enabled = false;
                    if (preR.gameObject != root.gameObject) preR.gameObject.SetActive(false);
                }
            }
            var mHelm = Mat("M_SkiView_Helmet", new Color32(172, 45, 40, 255), 0.6f, false);
            var mStrap = Mat("M_SkiView_HelmetStrap", new Color(0.02f, 0.02f, 0.02f), 0.3f, false);
            helmet125 = Spawn("Hair125/SkiView_Helmet_Jump_V1_InGameOnly", root, bones, r => r.name.Contains("Strap") ? mStrap : mHelm);
            if (helmet125 != null) { var hl = helmet125.GetComponent<LODGroup>(); if (hl != null) { hl.SetLODs(System.Array.Empty<LOD>()); hl.enabled = false; if (Application.isPlaying) Destroy(hl); else DestroyImmediate(hl); } }
            hair125 = Spawn("Hair125/SkiView_HeadHair_V1_InGameOnly", root, bones, r =>
            {
                string n = r.name;
                if (n.Contains("Cards") || n.Contains("Fringe")) { hairCards125.Add(r); return mCards; }
                return mCap;
            });
            if (hair125 != null)
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))   // Hide every hair mesh except our live hair125 & ponytail125
                    if (r.name.IndexOf("Hair", System.StringComparison.OrdinalIgnoreCase) >= 0 && !r.transform.IsChildOf(hair125.transform) && (ponytail125 == null || !r.transform.IsChildOf(ponytail125.transform))) { r.enabled = false; }
                var fbxLg = hair125.GetComponent<LODGroup>();   // the FBX importer adds one from the _LODn names; the skier root owns LODs
                if (fbxLg != null) { fbxLg.SetLODs(System.Array.Empty<LOD>()); fbxLg.enabled = false; if (Application.isPlaying) Destroy(fbxLg); else DestroyImmediate(fbxLg); }
                var l0 = new List<Renderer>(); var l1 = new List<Renderer>(); var l2 = new List<Renderer>();
                foreach (var r in hair125.GetComponentsInChildren<Renderer>(true))
                {
                    (r.name.Contains("LOD2") ? l2 : r.name.Contains("LOD1") ? l1 : l0).Add(r);
                    if (r is SkinnedMeshRenderer sm) sm.updateWhenOffscreen = !(r.name.Contains("LOD1") || r.name.Contains("LOD2"));
                }
                // Munoz gate #4: no shadows from fringe/cards or at LOD2
                foreach (var r in l0) if (r.name.Contains("Cards") || r.name.Contains("Fringe")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                foreach (var r in l1) if (r.name.Contains("Cards") || r.name.Contains("Fringe")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                foreach (var r in l2) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // Munoz gate #1/#2: ONE LODGroup for body + hair at 0.15/0.07/0.01, no cross-fade (Android).
                // Body slots: the current V3 mesh stays in LOD0; LOD1/LOD2 body meshes (<=8k / <=3k) are Nora's retopo, not landed yet,
                // so those slots hold only hair until then (body drops out past 0.07 screen height = far camera only).
                var bodyR = new List<Renderer>();
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (r is SkinnedMeshRenderer && !r.transform.IsChildOf(hair125.transform) && (helmet125 == null || !r.transform.IsChildOf(helmet125.transform)) && r.enabled) bodyR.Add(r);
                foreach (var r in BodyLodSlot(root, 1)) l1.Add(r);
                foreach (var r in BodyLodSlot(root, 2)) l2.Add(r);
                l0.AddRange(bodyR.FindAll(r => !l1.Contains(r) && !l2.Contains(r)));
                if (l1.Count == 0 || !l1.Exists(r => !r.transform.IsChildOf(hair125.transform))) l1.AddRange(bodyR.FindAll(r => !l2.Contains(r)));   // placeholder: keep the V3 body at LOD1 until Nora's 8k mesh
                if (helmet125 != null)   // Holly pass 2: helmet LOD0/1/2 join the same group (inactive while not jumping)
                    foreach (var r in helmet125.GetComponentsInChildren<Renderer>(true))
                    {
                        (r.name.Contains("LOD2") ? l2 : r.name.Contains("LOD1") ? l1 : l0).Add(r);
                        if (r is SkinnedMeshRenderer sm) sm.updateWhenOffscreen = !(r.name.Contains("LOD1") || r.name.Contains("LOD2"));
                        if (r.name.Contains("LOD2") || r.name.Contains("Strap")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                var lg = root.gameObject.GetComponent<LODGroup>(); if (lg == null) lg = root.gameObject.AddComponent<LODGroup>();
                lg.fadeMode = LODFadeMode.None;
                lg.SetLODs(new[] { new LOD(0.15f, l0.ToArray()), new LOD(0.07f, l1.ToArray()), new LOD(0.01f, l2.ToArray()) });
                lg.RecalculateBounds();
                Debug.Log($"[SkiView] #125 skier LODGroup: LOD0 {l0.Count} LOD1 {l1.Count} LOD2 {l2.Count} renderers (body LOD1/2 pending Nora)");
            }
            if (helmet125 != null) helmet125.SetActive(false);
            ArmBindCheck125(root);
            Debug.Log($"[SkiView] #125 hair={(hair125 != null)} cards={hairCards125.Count} helmet={(helmet125 != null)}");
        }

        /// <summary>ARM-SKIN-FIX check: one mixamorig skeleton under the rider, and the bones the runtime drives
        /// (Animator.GetBoneTransform, used by SkierRig.Build and SkierClavicleDrive.Bone) are the ones the body SMR is skinned to.</summary>
        SkinnedMeshRenderer bodySmr125;
        /// <summary>run25 QA: distance between the bone the rig drives and the same-named bone the body mesh is skinned to (0 when one skeleton), plus the rig IK foot error.</summary>
        public float SkinBoneErr125(HumanBodyBones hb)
        {
            if (bodySmr125 == null || rig == null || rig.animator == null) return -1f;
            var d = rig.animator.GetBoneTransform(hb); if (d == null) return -1f;
            foreach (var b in bodySmr125.bones) if (b != null && b.name == d.name) return (b.position - d.position).magnitude;
            return -2f;
        }
        void ArmBindCheck125(Transform root)
        {
            int hips = 0; foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == "mixamorig:Hips") hips++;
            var hb = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                             HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.name.StartsWith("SkiView_")) continue;
                var set = new HashSet<Transform>(smr.bones); int bad = 0; var sb = new System.Text.StringBuilder();
                foreach (var h in hb) { var t = rig.animator.GetBoneTransform(h); if (t != null && !set.Contains(t)) { bad++; sb.Append(h).Append(' '); } }
                if (bodySmr125 == null && !smr.name.Contains("Hair")) bodySmr125 = smr;
                Debug.Log($"[SkiView] #125 arm-bind check {smr.name}: hipsRoots={hips} bones={smr.bones.Length} root={(smr.rootBone ? smr.rootBone.name : "-")} driven-not-skinned={bad} {sb}");
            }
        }

        /// <summary>Nora's retopo body meshes, when present under the rider, are named *_LOD1 / *_LOD2.</summary>
        static List<Renderer> BodyLodSlot(Transform root, int lod)
        {
            var o = new List<Renderer>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r.name.EndsWith("_LOD" + lod) && !r.name.StartsWith("SkiView_Hair") && !r.name.StartsWith("SkiView_Helmet")) o.Add(r);
            return o;
        }

        static GameObject Spawn(string path, Transform root, Dictionary<string, Transform> bones, System.Func<Renderer, Material> mat)
        {
            var src = Resources.Load<GameObject>(path);
            if (src == null) { Debug.LogWarning("[SkiView] #125 missing " + path); return null; }
            var go = Object.Instantiate(src, root, false);
            go.name = src.name;
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            int miss = 0;
            var own = new HashSet<Transform>();
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bs = smr.bones; var nb = new Transform[bs.Length];
                for (int i = 0; i < bs.Length; i++)
                {
                    if (bs[i] == null) continue;
                    if (bones.TryGetValue(bs[i].name, out var b)) nb[i] = b;
                    else { nb[i] = bs[i]; own.Add(bs[i]); miss++; Debug.LogWarning($"[SkiView] #125 {path}: bone {bs[i].name} not on the skier, mesh will freeze"); }
                }
                smr.bones = nb;
                if (smr.rootBone != null && bones.TryGetValue(smr.rootBone.name, out var rb)) smr.rootBone = rb;
                smr.updateWhenOffscreen = true;
                var m = mat(smr); if (m != null) smr.sharedMaterial = m;
            }
            // Diego REVIEW-1 #3: drop the prefab's duplicate armature once everything points at the live bones.
            // ARM-SKIN-FIX: the Blender FBX parents its meshes UNDER "Armature", so the old child loop (skip any child holding a
            // Renderer) kept "Armature" and its full 67-bone mixamorig:Hips copy inside the rider. Remove every mixamorig: subtree
            // of the spawned prefab instead, detached first so it is gone this frame (Destroy is deferred), not just the bare children.
            if (miss == 0)
            {
                var dup = new List<Transform>();
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    if (t != go.transform && t.name.StartsWith("mixamorig:") && (t.parent == null || !t.parent.name.StartsWith("mixamorig:"))) dup.Add(t);
                foreach (var t in dup)
                {
                    if (t.GetComponentInChildren<Renderer>(true) != null) { Debug.LogWarning($"[SkiView] #125 {path}: renderer under {t.name}, keeping it"); continue; }
                    t.SetParent(null, false);
                    if (Application.isPlaying) Object.Destroy(t.gameObject); else Object.DestroyImmediate(t.gameObject);
                }
                for (int c = go.transform.childCount - 1; c >= 0; c--)
                {
                    var ch = go.transform.GetChild(c);
                    if (ch.GetComponentInChildren<Renderer>(true) == null) { ch.SetParent(null, false); if (Application.isPlaying) Object.Destroy(ch.gameObject); else Object.DestroyImmediate(ch.gameObject); }
                }
                Debug.Log($"[SkiView] #125 {path}: removed {dup.Count} duplicate skeleton root(s)");
            }
            else Debug.LogWarning($"[SkiView] #125 {path}: {miss} bone(s) missing, keeping its armature");
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true)) { var m = mat(mr); if (m != null) mr.sharedMaterial = m; }
            return go;
        }

        void SetHair125(bool jump)
        {
            EnsureHair125();
            bool fem = AthleteIdx >= 0 && AthleteIdx < Athletes.Length && Athletes[AthleteIdx].female;
            if (hair125 != null) hair125.SetActive(true);
            if (ponytail125 != null) ponytail125.SetActive(fem && !jump);
            if (helmet125 == null) { if (helmet != null) helmet.SetActive(jump); return; }
            helmet125.SetActive(jump);
            bool hideFringe = camMode == CamMode.FaceCloseUp;
            // 6d2b-1 (Karthik 11:30 / Holly L-crown): face-cam only, pin the LODGroup that owns Hair125 at LOD0 (ForceLOD(0) on enter, ForceLOD(-1) on exit).
            var hairLg125 = hair125 != null ? hair125.GetComponentInParent<LODGroup>() : null;
            if (hairLg125 != null && hairLg125.enabled && hairLg125.gameObject.activeInHierarchy && hideFringe != hairLodForced125)   /* 6d2l: no ForceLOD on a disabled LODGroup (Unity warning); applied on a later call once enabled */ { int rank3HairLod = hideFringe ? Mathf.Max(0, QualitySettings.maximumLODLevel) : -1; hairLg125.ForceLOD(rank3HairLod); hairLodForced125 = hideFringe; Debug.Log($"[SkiView] 6d2b Hair125 LODGroup '{hairLg125.name}' ForceLOD({rank3HairLod}) cam={camMode} (rank3 clamp; -1 on exit)"); }
            foreach (var r in hairCards125)
            {
                if (r == null) continue;
                bool isFringe = r.name.IndexOf("fringe", System.StringComparison.OrdinalIgnoreCase) >= 0;
                r.enabled = !jump && !fem;   // hair v9: strand cards ARE the hair; keep them in FaceCloseUp (Karthik approval REQUIRED)
            }
            if (helmet != null) helmet.SetActive(false);
        }
    }
}
