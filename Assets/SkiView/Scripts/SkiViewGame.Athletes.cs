using UnityEngine;
namespace SkiView
{
    // r6b3: 4 selectable athletes + SV_Head male/female UV-exact maps + zero-lag co-moving ATHLETE CLOSE-UP portrait camera
    public partial class SkiViewGame
    {
        public struct Athlete { public string name; public bool female; public float height, shoulderX, hipX; public Color vestA, vestB, hair; }
        // 210 roster (ROSTER_DESIGN + HANDOFF_v3.1). Original characters only. Heights are uniform rig scales.
        // The 4 new skiers moved to 211; Athletes is the current 4 unless Resources/SkierRoster bodies are present.
        static readonly Athlete[] RosterAthletes = {
            new Athlete { name = "KESTREL", female = true,  height = 0.950f, shoulderX = 1f, hipX = 1f, vestA = Hex(0x008080), vestB = Hex(0x40444A), hair = new Color(0.04f,0.03f,0.02f) },
            new Athlete { name = "LINNET",  female = true,  height = 0.930f, shoulderX = 1f, hipX = 1f, vestA = Hex(0x4A346E), vestB = Hex(0xCDB892), hair = new Color(0.45f,0.18f,0.10f) },
            new Athlete { name = "OSPREY",  female = false, height = 1.045f, shoulderX = 1f, hipX = 1f, vestA = new Color(0.277f, 0.291f, 0.323f) /* 6d2j: tintable vest base; = 6d2i charcoal-navy (Nora vestA_equivalents) */, vestB = Hex(0xFF6600), hair = new Color(0.04f,0.03f,0.02f) },
            new Athlete { name = "HARRIER", female = false, height = 1.015f, shoulderX = 1f, hipX = 1f, vestA = Hex(0x666B30), vestB = Hex(0x1A265A), hair = new Color(0.22f,0.16f,0.12f) },
        };
        static readonly Athlete[] CurrentAthletes = {
            new Athlete { name = "COLE BENNETT", female = false, height = 1.00f, shoulderX = 1f, hipX = 1f, vestA = new Color(0.08f,0.14f,0.38f), vestB = new Color(0.1f,0.8f,0.9f), hair = new Color(0.28f,0.18f,0.11f) },
            new Athlete { name = "HANNAH BROOKS", female = true, height = 0.94f, shoulderX = 1.00f, hipX = 1.00f, vestA = new Color(1f,0.45f,0.38f), vestB = new Color(0.1f,0.6f,0.6f), hair = new Color(0.58f,0.44f,0.26f) },
            new Athlete { name = "Mercer B", female = false, height = 1.01f, shoulderX = 1f, hipX = 1f, vestA = new Color(0.2f,0.2f,0.22f), vestB = new Color(0.6f,0.95f,0.1f), hair = new Color(0.74f,0.60f,0.38f) },
            new Athlete { name = "SOFIA LIND", female = true, height = 0.93f, shoulderX = 1.00f, hipX = 1.00f, vestA = new Color(0.7f,0.05f,0.1f), vestB = Color.white, hair = new Color(0.16f,0.10f,0.06f) },
        };
        public static Athlete[] Athletes => RosterAssetsExist() ? RosterAthletes : CurrentAthletes;
        public static readonly string[] VEST_NAMES = { "Athlete", "Navy", "Red", "White", "Black" };
        static readonly Color[] VEST_COLORS = { Color.white, new Color(0.08f, 0.14f, 0.38f), new Color(0.70f, 0.08f, 0.10f), new Color(0.92f, 0.92f, 0.90f), new Color(0.08f, 0.08f, 0.09f) };
        public static int SetupVest => Mathf.Clamp(PlayerPrefs.GetInt("SkiView_Vest", 0), 0, VEST_NAMES.Length - 1);
        public static void SaveVestChoice(int k) { PlayerPrefs.SetInt("SkiView_Vest", Mathf.Clamp(k, 0, VEST_NAMES.Length - 1)); PlayerPrefs.Save(); }
        /// <summary>0 keeps the athlete's own vest. 1-4 are the phone colour picks.</summary>
        public static Color VestChoiceColor(Color athleteVest)
        {
            int i = SetupVest;
            return i <= 0 ? athleteVest : VEST_COLORS[i];
        }
        /// <summary>Board shorts sit a little proud of the legs so skin does not poke through at the waist or hem.</summary>
        void FitShortsCover()
        {
            if (rig == null) return;
            foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string n = r.name.ToLowerInvariant();
                string mn = r.sharedMaterial != null ? r.sharedMaterial.name.ToLowerInvariant() : "";
                if (!n.Contains("short") && !mn.Contains("short") && !n.Contains("boardshort")) continue;
                var t = r.transform;
                if (t.localScale.x > 1.04f) continue;
                t.localScale = new Vector3(t.localScale.x * 1.06f, t.localScale.y * 1.03f, t.localScale.z * 1.06f);
            }
        }
        void ApplyVestChoice()
        {
            if (SetupVest <= 0 || rig == null) return;
            Color c = VestChoiceColor(Color.white);
            foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string n = r.name.ToLowerInvariant();
                if (!n.Contains("vest")) continue;
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", c);
                block.SetColor("_TintVest_Primary", c);
                r.SetPropertyBlock(block);
            }
        }
        public int AthleteIdx { get; private set; } = -1;
        public string AthleteLabel => "SKIER: " + Athletes[Mathf.Clamp(AthleteIdx,0,3)].name + (Athletes[Mathf.Clamp(AthleteIdx,0,3)].female ? " · F" : " · M");
        Vector3 faceCamVel, faceCamOff;
        Transform leftEyeBone, rightEyeBone;
        GameObject faceMale125, faceFemale125, ponytail125;
        bool SV_HeadTried;

        void EnsureSV_Head() { if (IsMHSkierPackage) return; EnsureSV_Head_Impl(); } void EnsureSV_Head_Impl()
        {
            if (SV_HeadTried) return;
            SV_HeadTried = true;
            if (rig == null || rig.animator == null) return;
            EnsureHair125();
            var root = rig.animator.transform;
            var bones = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            var lit = FindLitShader125();
            Material FaceMat(bool female)
            {
                var tag = female ? "Female" : "Male";
                var proto = Resources.Load<Material>("Materials125/HumanSkin125");
                var m = proto != null ? new Material(proto) : new Material(lit);
                m.name = "M_SV_Head_" + tag;
                // r6b6 claimed this albedo was pre-matched to the body neck (dE2000<2). Justin's SEAM_AND_SKIN_PLAN
                // measured texture-level ΔE2000 of 20.9 (male) / 23.7 (female) vs Set A body — the comment was wrong.
                // SV_Head is a lighter, separate map. 210 ships Nora's built-in head when the roster body is bound, and
                // leaves this overlay off in that path.
                var skin = Color.white;
                m.SetColor("_BaseColor", skin);
                var alb = Resources.Load<Texture2D>("SV_Head/T_SV_Head_" + tag + "_BaseColor_2k");
                if (alb != null) m.SetTexture("_BaseMap", alb);
                else m.SetTexture("_BaseMap", Texture2D.whiteTexture);
                var nrm = Resources.Load<Texture2D>("SV_Head/T_SV_Head_" + tag + "_Normal_2k");
                if (nrm != null) { m.SetTexture("_BumpMap", nrm); if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0.50f); }
                var ms = Resources.Load<Texture2D>("SV_Head/T_SV_Head_" + tag + "_MaskMS_2k");
                if (ms != null) m.SetTexture("_MetallicGlossMap", ms);
                ApplySkinRedesign125(m, ms);   // redesign D1: _Smoothness 1.0 (was 0.25), wet rest 0.45, WET-01 sheet; _PoreStrength 0 kept from 210 (Justin+Colin: baked pores replace procedural)
                if (m.HasProperty("_ClipHeadUV")) m.SetFloat("_ClipHeadUV", 0f);
                // r12 PROPOSAL headbody (Justin, NOT APPLIED, A/B ONLY, Holly owns the look). Both env keys unset = no-op = bit-exact r11.
                //  SKIVIEW_SV_Head_SMOOTH (0.40..1.00): SV_Head MaskMS has no alpha (A = 1 everywhere, MEASURED) -> head smoothBase 1.00 vs V3 body 0.95 x 0.633 = 0.60.
                //  SKIVIEW_SV_Head_BUMP (0.25..1.00): line ~53 sets _BumpScale 0.50 but ApplySkinRedesign125 then writes 1.0 (MEASURED in source order); rendered face micro-detail is ~4x the chest.
                { var fsRaw = System.Environment.GetEnvironmentVariable("SKIVIEW_SV_Head_SMOOTH"); float fsV;
                  if (!string.IsNullOrEmpty(fsRaw) && float.TryParse(fsRaw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fsV) && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Clamp(fsV, 0.40f, 1.00f));
                  var fbRaw = System.Environment.GetEnvironmentVariable("SKIVIEW_SV_Head_BUMP"); float fbV;
                  if (!string.IsNullOrEmpty(fbRaw) && float.TryParse(fbRaw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fbV) && m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", Mathf.Clamp(fbV, 0.25f, 1.00f)); }
                return m;
            }
            Material EyeMat(Color iris)
            {
                var proto = Resources.Load<Material>("Materials125/EyeCornea125");
                var m = proto != null ? new Material(proto) : new Material(lit);
                m.name = "M_SV_Head_Eye";
                if (m.HasProperty("_IrisColor")) m.SetColor("_IrisColor", iris);
                // r6b5: 11.5mm iris on 22.4mm globe -> UV radius 0.27 (uv = 0.5 +- n*0.52); natural pupil + thin dark limbal ring
                if (m.HasProperty("_IrisRadius")) m.SetFloat("_IrisRadius", 0.27f); if (m.HasProperty("_PupilRadius")) m.SetFloat("_PupilRadius", 0.10f); if (m.HasProperty("_LimbalWidth")) m.SetFloat("_LimbalWidth", 0.032f);   // EYE-IRIS-0p27 (Holly V3 eye maps): was 0.36 / 0.135 / 0.042
                if (m.HasProperty("_ScleraColor")) m.SetColor("_ScleraColor", new Color(0.95f,0.96f,0.98f));
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.95f,0.96f,0.98f));
                var eyeTex = Resources.Load<Texture2D>("SV_Head/T_Eye125") ?? Resources.Load<Texture2D>("SV_Head/T_SV_Skier_V2_Eye");
                if (eyeTex != null && m.HasProperty("_EyeTex")) { m.SetTexture("_EyeTex", eyeTex); if (m.HasProperty("_UseEyeTex")) m.SetFloat("_UseEyeTex", 0f); }
                return m;
            }
            var mMale = FaceMat(false); var mFemale = FaceMat(true);
            var mEyeMale = EyeMat(new Color(0.28f,0.13f,0.045f));
            var mEyeFemale = EyeMat(new Color(0.18f,0.48f,0.22f));
            var ponyProto = Resources.Load<Material>("Materials125/AnisoHair125");
            var mPony = ponyProto != null ? new Material(ponyProto) : new Material(lit);
            { var pt = Resources.Load<Texture2D>("HairStrands125/T_HairCap_Strands_1k"); /* r6b21: moved out of Hair125 (ponytail only) */ if (pt != null) mPony.SetTexture("_BaseMap", pt); if (mPony.HasProperty("_Wetness")) mPony.SetFloat("_Wetness", 0.42f); if (mPony.HasProperty("_SpecExp1")) mPony.SetFloat("_SpecExp1", 84f); }
            if (mPony.HasProperty("_MaskMS")) mPony.SetTexture("_MaskMS", Texture2D.whiteTexture); if (ponyProto != null) mPony.SetTexture("_BumpMap", null);   /* r6b21: proto now carries the cap maps; ponytail keeps its pre-r6b21 look */ mPony.name = "M_SV_Head_Ponytail"; mPony.SetColor("_BaseColor", Athletes[1].hair);
            if (mPony.HasProperty("_AlphaClip")) mPony.SetFloat("_AlphaClip", 0f);
            if (mPony.HasProperty("_SpecIntensity")) mPony.SetFloat("_SpecIntensity", 0.16f);
            faceMale125 = Spawn("SV_Head/SkiView_Face_Male_V1", root, bones, r => { var n=r.name.ToLowerInvariant(); return n.Contains("eye") ? mEyeMale : mMale; });
            faceFemale125 = Spawn("SV_Head/SkiView_Face_Female_V1", root, bones, r => { var n=r.name.ToLowerInvariant(); return n.Contains("eye") ? mEyeFemale : mFemale; });
            ponytail125 = Spawn("SV_Head/SkiView_Hair_Ponytail_V1", root, bones, _ => mPony);
            if (ponytail125 != null && ponytail125.GetComponent<PonytailSpring125>() == null) ponytail125.AddComponent<PonytailSpring125>();
            void Prep(GameObject go)
            {
                if (go == null) return;
                var fbxLg = go.GetComponent<LODGroup>();
                if (fbxLg != null) { fbxLg.SetLODs(System.Array.Empty<LOD>()); fbxLg.enabled = false; if (Application.isPlaying) Destroy(fbxLg); else DestroyImmediate(fbxLg); }
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is SkinnedMeshRenderer sm) sm.updateWhenOffscreen = true;
                    if (r.name.Contains("Lids") || r.name.Contains("Eye")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            Prep(faceMale125); Prep(faceFemale125); Prep(ponytail125);
            if (faceMale125 != null && faceFemale125 != null)
            {
                // Discard Body_LOD0/1/2 head/neck UV island [0.505..0.892, >0.505] so zero old jaw/buzzcut vertices poke through SV_Head
                var hc = root.gameObject.GetComponent<SkierHeadClip>(); if (hc == null) hc = root.gameObject.AddComponent<SkierHeadClip>();   // r6b7: no ?? on UnityEngine.Object
                hc.neck = bones.TryGetValue("mixamorig:Neck", out var nb) ? nb : null; hc.head = bones.TryGetValue("mixamorig:Head", out var hb) ? hb : null;
                foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!smr.name.Contains("Body_LOD")) continue;
                    hc.mats.AddRange(smr.sharedMaterials);
                    foreach (var bm in smr.sharedMaterials)
                        if (bm != null && bm.HasProperty("_ClipHeadUV")) bm.SetFloat("_ClipHeadUV", 1f);
                }
                hc.Apply();
            }
            RebuildSkierLodWithFaces(root);
            SkierLodWeightFix6e.Apply(root);   // 6e SKIVIEW_LODWEIGHTFIX6E=1: LOD1/LOD2 rear-shin verts off RightToeBase (lean3d FBX weight error; asset fix with Nora)
            if (faceMale125 != null) faceMale125.SetActive(false);
            if (faceFemale125 != null) faceFemale125.SetActive(false);
            if (ponytail125 != null) ponytail125.SetActive(false);
            Debug.Log($"[SkiView] r6b3 SV_Head male={(faceMale125!=null)} female={(faceFemale125!=null)} pony={(ponytail125!=null)}");
        }

        static int vestTintSkip6i = -1;
        static bool VestTintSkipOn6i { get { if (vestTintSkip6i < 0) { vestTintSkip6i = System.Environment.GetEnvironmentVariable("SKIVIEW_VESTTINTSKIP") == "0" ? 0 : 1; Debug.Log("[SkiView] vesttintskip (OSPREY hero 125 vest keeps white tint; others keep vestA) " + (vestTintSkip6i == 1 ? "ON" : "OFF") + " (SKIVIEW_VESTTINTSKIP), 6d2i"); } return vestTintSkip6i == 1; } }

        static int svHeadLod2Trim6e = -1;   // 6e: default OFF (Holly to confirm the far-camera look); SKIVIEW_SV_HeadLOD2TRIM6E=1 drops Lids_L/R (3,456 tris) from LOD2 only
        static bool SV_HeadLod2Trim6e { get { if (svHeadLod2Trim6e < 0) { svHeadLod2Trim6e = System.Environment.GetEnvironmentVariable("SKIVIEW_SV_HeadLOD2TRIM6E") == "1" ? 1 : 0; } return svHeadLod2Trim6e == 1; } }
        void RebuildSkierLodWithFaces(Transform root)
        {
            var lg = root.gameObject.GetComponent<LODGroup>();
            if (lg == null) lg = root.gameObject.AddComponent<LODGroup>();
            var lods = lg.GetLODs();
            var l0 = new System.Collections.Generic.List<Renderer>();
            var l1 = new System.Collections.Generic.List<Renderer>();
            if (lods != null && lods.Length >= 2)
            {
                l0.AddRange(lods[0].renderers);
                l1.AddRange(lods[1].renderers);
            }
            foreach (var go in new[] { faceMale125, faceFemale125, ponytail125 })
            {
                if (go == null) continue;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (!l0.Contains(r)) l0.Add(r);
                    if (!l1.Contains(r)) l1.Add(r);
                }
            }
            var l2 = (lods != null && lods.Length >= 3) ? new System.Collections.Generic.List<Renderer>(lods[2].renderers) : new System.Collections.Generic.List<Renderer>();
            foreach (var go in new[] { faceMale125, faceFemale125, ponytail125 })   // r6b7 A5: far cameras keep the face
                if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) if (!l2.Contains(r) && !(SV_HeadLod2Trim6e && r.name.StartsWith("Lids_"))) l2.Add(r);   // 6e SKIVIEW_SV_HeadLOD2TRIM6E=1: no eyelid shells (2 x 1,728 tris) at LOD2
            lg.fadeMode = LODFadeMode.None;
            lg.SetLODs(new[] {
                new LOD(0.15f, l0.ToArray()),
                new LOD(0.07f, l1.ToArray()),
                new LOD(0.01f, l2.Count > 0 ? l2.ToArray() : l1.ToArray())
            });
            lg.RecalculateBounds();
        }

        void ApplyAthleteArg()
        {
            string a = SkiViewArgs.Get("skier") ?? SkiViewArgs.Get("athlete"); if (a != null) a = a.Trim().ToLowerInvariant();   // r6b7: ?athlete= alias
            int idx = PlayerPrefs.GetInt("SkiView_AthleteIdx", 0);
            if (a == "male" || a == "m" || a == "men") idx = 0; else if (a == "female" || a == "f" || a == "women") idx = 1;
            else if (a != null && int.TryParse(a, out int n)) idx = n;
            else if (a != null) for (int k = 0; k < Athletes.Length; k++) if (Athletes[k].name.ToLowerInvariant().Contains(a)) { idx = k; break; }
            SetAthlete(idx);
        }
        public void CycleAthlete() { SetAthlete((Mathf.Max(0, AthleteIdx) + 1) % Athletes.Length); banner = AthleteLabel; bannerT = 1.6f; }
        Transform mhRiderMale, mhRiderHannah, mhRiderSofia;
        void SyncMHSkierVariant(int idx)
        {
            if (rig == null || skierBody == null) return;
            if (mhRiderMale == null)
            {
                var existing = rig.transform.Find("Rider_MHSkier");
                mhRiderMale = existing != null ? existing : skierBody;
            }
            var at = Athletes[idx];
            Transform want;
            if (!at.female)
            {
                want = mhRiderMale;
            }
            else
            {
                bool isHannah = at.name == "LINNET" || at.name.IndexOf("HANNAH", System.StringComparison.OrdinalIgnoreCase) >= 0;
                ref Transform slot = ref (isHannah ? ref mhRiderHannah : ref mhRiderSofia);
                if (slot == null)
                {
                    string resName = isHannah ? "SkierMH/Rider_MHSkier_Hannah" : "SkierMH/Rider_MHSkier_Sofia";
                    var pf = Resources.Load<GameObject>(resName);
                    if (pf != null)
                    {
                        var inst = Object.Instantiate(pf, mhRiderMale.parent, false);
                        inst.name = isHannah ? "Rider_MHSkier_Hannah" : "Rider_MHSkier_Sofia";
                        inst.transform.localPosition = mhRiderMale.localPosition;
                        inst.transform.localRotation = mhRiderMale.localRotation;
                        inst.transform.localScale = mhRiderMale.localScale;
                        var ma = mhRiderMale.GetComponent<Animator>();
                        var fa = inst.GetComponent<Animator>();
                        if (ma != null && fa != null && ma.runtimeAnimatorController != null)
                            fa.runtimeAnimatorController = ma.runtimeAnimatorController;
                        slot = inst.transform;
                    }
                }
                want = slot != null ? slot : mhRiderMale;
            }
            if (mhRiderMale != null) mhRiderMale.gameObject.SetActive(want == mhRiderMale);
            if (mhRiderHannah != null) mhRiderHannah.gameObject.SetActive(want == mhRiderHannah);
            if (mhRiderSofia != null) mhRiderSofia.gameObject.SetActive(want == mhRiderSofia);
            skierBody = want;
            var anim = want.GetComponent<Animator>();
            if (anim != null) rig.RebindAnimator(anim);
        }

        public void SetAthlete(int idx)
        {
            idx = ((idx % 4) + 4) % 4; AthleteIdx = idx; PlayerPrefs.SetInt("SkiView_AthleteIdx", idx);
            if (rig == null) return;
            if (IsMHSkierPackage) SyncMHSkierVariant(idx);
            if (RosterAssetsExist()) BindRosterAssets(idx);
            else RosterBodyBound = false;
            EnsureHair125(); FGearSync10(); EnsureGear125();   /* dev10: respawn gear when M/F slalom set must change */
            if (!RosterBodyBound) BindSkierV5_211(idx, Athletes[idx].female); else UnbindSkierV5_211();   // 211m1-wire
            if (!RosterHeadOn) EnsureSV_Head(); else HideLegacyHeadOverlay();
            var at = Athletes[idx];
            rig.transform.localScale = Vector3.one * at.height;   // uniform only (HANDOFF / PLAN: no non-uniform bone scale)
            var anim = rig.GetComponentInChildren<Animator>();
            if (anim != null && anim.isHuman)
            {
                // 210: remove hip/chest X-stretch. Shape keys + uniform rig scale carry build. Reset any leftover skew.
                var hips = anim.GetBoneTransform(HumanBodyBones.Hips); if (hips != null) hips.localScale = Vector3.one;
                var ch = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest); if (ch != null) ch.localScale = Vector3.one;
            }
            if (faceMale125 != null) faceMale125.SetActive(!RosterHeadOn && !at.female);
            if (faceFemale125 != null) faceFemale125.SetActive(!RosterHeadOn && at.female);
            SyncV5EyesSV_Head_211();   // lookfix2: hide V5 Eye_* when SV_Head active (prevent floating eyes)
            Color iris = at.name == "LINNET" || at.name.Contains("HANNAH") ? new Color(0.28f, 0.42f, 0.18f)
                : at.name == "HARRIER" ? new Color(0.42f, 0.50f, 0.58f)
                : at.name.Contains("COLE") ? new Color(0.28f,0.13f,0.045f)
                : (at.name.Contains("TYLER") || at.name.Contains("Mercer")) ? new Color(0.48f,0.32f,0.16f)
                : at.name.Contains("SOFIA") ? new Color(0.22f,0.12f,0.08f)
                : new Color(0.18f, 0.10f, 0.06f);
            foreach (var go in new[] { faceMale125, faceFemale125 })
            {
                if (go == null) continue;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.name.ToLowerInvariant().Contains("eye")) continue;
                    var ms = r.sharedMaterials;
                    bool eyeChg = false;
                    string eyeKey = "ath_eye_" + idx;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        var bm = SrpVariantMaterialCache.ResolveBase(ms[i]);
                        if (bm == null || !bm.HasProperty("_IrisColor")) continue;
                        var vm = SrpVariantMaterialCache.GetOrCreate(bm, eyeKey, m => m.SetColor("_IrisColor", iris));
                        if (!ReferenceEquals(ms[i], vm)) { ms[i] = vm; eyeChg = true; }
                    }
                    if (eyeChg) r.sharedMaterials = ms;
                }
            }
            if (hair125 != null) hair125.SetActive(true);
            SetHair125(jumpMode);
            var allR = new System.Collections.Generic.HashSet<Renderer>(rig.GetComponentsInChildren<Renderer>(true));
            if (rig.animator != null) foreach (var r in rig.animator.GetComponentsInChildren<Renderer>(true)) allR.Add(r);
            foreach (var r in allR)
            {
                if (r == null) continue;
                if (IsMh12Renderer(r)) continue;   // r12-mhheads owns MH_<NAME>_Head/_Hair (Holly LINNET bind issue 1): never disabled or recoloured here
                if (r is SkinnedMeshRenderer smr && !r.name.Contains("LOD1") && !r.name.Contains("LOD2")) smr.updateWhenOffscreen = true;
                string n = r.name.ToLowerInvariant();
                bool isColeHair = r.name.StartsWith("SkiView_Hair_Cole", System.StringComparison.OrdinalIgnoreCase); bool isLiveHair = isColeHair || (hair125 != null && r.transform.IsChildOf(hair125.transform)) || (ponytail125 != null && r.transform.IsChildOf(ponytail125.transform)) || IsMhHair211(r);   /* 6d2i: OSPREY MH crop hair is live hair */
                if (n.Contains("hair") && !isLiveHair) { r.enabled = false; continue; }
                if ((n.Contains("head_v2") || n.Contains("fp_head") || (n.Contains("head") && n.Contains("SV_Skier"))) && !isLiveHair) { r.enabled = false; continue; }
                if (isLiveHair && !isColeHair)
                {
                    var ms = r.sharedMaterials;
                    bool isCap = n.Contains("cap");
                    Color hairCol = isCap ? Color.white : ((hair125 != null && r.transform.IsChildOf(hair125.transform)) || IsMhHair211(r) ? new Color(0.188f, 0.180f, 0.173f) : at.hair);
                    string hairKey = isCap ? "ath_cap" : ("ath_hair_" + idx + "_" + (IsMhHair211(r) ? "mh" : "p"));
                    bool hairChg = false;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        var bm = SrpVariantMaterialCache.ResolveBase(ms[i]);
                        if (bm == null) continue;
                        var vm = SrpVariantMaterialCache.GetOrCreate(bm, hairKey, m =>
                        {
                            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", hairCol);
                            if (m.HasProperty("_SpecIntensity")) m.SetFloat("_SpecIntensity", 0.16f);
                        });
                        if (!ReferenceEquals(ms[i], vm)) { ms[i] = vm; hairChg = true; }
                    }
                    if (hairChg) r.sharedMaterials = ms;
                }
                else if (n.Contains("vest"))
                {
                    var ms = r.sharedMaterials;
                    bool vestChg = false;
                    if (ms.Length > 0 && ms[0] != null)
                    {
                        var bm0 = SrpVariantMaterialCache.ResolveBase(ms[0]);
                        if (bm0 != null && bm0.HasProperty("_BaseColor"))
                        {
                            Color vc0 = VestChoiceColor(bm0.name.StartsWith("M_125_Vest_F") ? FVestColor10(at.name, at.vestA) : at.vestA);
                            var vm0 = SrpVariantMaterialCache.GetOrCreate(bm0, "ath_vest0_" + idx + "_" + ColorUtility.ToHtmlStringRGB(vc0), m => m.SetColor("_BaseColor", vc0));
                            if (!ReferenceEquals(ms[0], vm0)) { ms[0] = vm0; vestChg = true; }
                        }
                    }
                    if (ms.Length > 1 && ms[1] != null)
                    {
                        var bm1 = SrpVariantMaterialCache.ResolveBase(ms[1]);
                        if (bm1 != null && bm1.HasProperty("_BaseColor"))
                        {
                            Color vc1 = at.vestB;
                            var vm1 = SrpVariantMaterialCache.GetOrCreate(bm1, "ath_vest1_" + idx, m => m.SetColor("_BaseColor", vc1));
                            if (!ReferenceEquals(ms[1], vm1)) { ms[1] = vm1; vestChg = true; }
                        }
                    }
                    if (vestChg) r.sharedMaterials = ms;
                }
            }
            if (jumpMode) jumpBoatKmh = DivisionTopJumpKmh(at.female);   // skis-runsetup: JUMP_DIVISIONS table (was 54.0 / 57.9 literals)
            if (RosterAssetsExist()) ApplyRosterGearColors(idx);
            ApplyVestChoice();
            FitShortsCover();
            // r6b6 SB-1: re-sync SkierHeadClip.mats against live Body_LOD* materials
            foreach (var hcx in rig.GetComponentsInChildren<SkierHeadClip>(true))
            {
                hcx.mats.Clear();
                foreach (var smr in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!smr.name.Contains("Body_LOD")) continue;
                    SkinRenderer125(smr);   // rev2: Simple probes on PC skin
                    foreach (var mm in smr.sharedMaterials) if (mm != null) {
                        // 210: no female/male body tint (tone is in the albedo). Use the head built into Nora's body when bound.
                        if (mm.HasProperty("_ClipHeadUV")) mm.SetFloat("_ClipHeadUV", RosterHeadOn || Skin125NoHeadClip ? 0f : 1f);
                        if (mm.HasProperty("_BaseColor")) mm.SetColor("_BaseColor", Color.white);
                        if (mm.HasProperty("_PoreStrength")) mm.SetFloat("_PoreStrength", 0f);
                        // redesign D1: resync used to re-flatten skin to 0.25 smoothness / 0.25 wet after the Colin125 retarget; keep the bound MaskMS
                        if (mm.shader != null && mm.shader.name == "SkiView/HumanSkin") { ApplySkinRedesign125(mm, null); if (mm.name.StartsWith("INTERNAL_ONLY_mat_skierBase_Skin_v5") && mm.HasProperty("_Smoothness")) mm.SetFloat("_Smoothness", SKIN125_BODY_SMOOTH); }   // lookfix6: keep v5 body 0.95 through resync
                        else { if (mm.HasProperty("_Wetness")) mm.SetFloat("_Wetness", 0.25f); if (mm.HasProperty("_SSSStrength")) mm.SetFloat("_SSSStrength", 0.90f); if (mm.HasProperty("_Smoothness")) mm.SetFloat("_Smoothness", 0.25f); }
                        if (!RosterHeadOn) hcx.mats.Add(mm);
                    }
                    if (RosterHeadOn) hcx.enabled = false;
                }
            }
            ApplyHeadHide211();   // FACE-ZFIGHT-210m6c: one surface in the head region (body head removed under SV_Head)
            SkiView.SkiTierLookApplier.OnSkierRebuilt(skier);   // r12 tier applier: re-run on the rebuilt skier (Karthik 10:41 PM hook ruling)
            MhHeads12OnAthlete(idx);   // r12-mhheads: bind by body key at the END of SetAthlete (SkiViewGame.MHHeads12.cs); always logs; legacy unless the head resolves
        }

        /// <summary>r12-mhheads: true for any renderer under a spawned MetaHuman head root (head or hair). Boot / rebuild only.</summary>
        bool IsMh12Renderer(Renderer r)
        {
            for (int a = 0; a < mh12Root.Length; a++) if (mh12Root[a] != null && r.transform.IsChildOf(mh12Root[a].transform)) return true;
            return false;
        }

        void UpdateFaceCamera(bool snap)
        {
            var hb = HeadBone();
            Vector3 aim;
            if (hb != null)
            {
                if (leftEyeBone == null || rightEyeBone == null)
                {
                    foreach (var t in hb.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name.EndsWith("LeftEye")) leftEyeBone = t;
                        else if (t.name.EndsWith("RightEye")) rightEyeBone = t;
                    }
                }
                aim = (leftEyeBone != null && rightEyeBone != null)
                    ? (leftEyeBone.position + rightEyeBone.position) * 0.5f - hb.up * 0.015f
                    : hb.TransformPoint(new Vector3(0f, 0.088f, 0.045f));
            }
            else aim = skierPos + Vector3.up * 1.58f;

            // SkierRig.LevelHead sets hb.rotation = LookRotation(g, ...) so hb.forward points directly out of the nose/eyes (LeftEye.z = +0.054m).
            Vector3 toBoat = Flat((boatTow != null ? boatTow.position : boatPos) - aim);
            Vector3 faceDir = hb != null ? Flat(hb.forward) : toBoat;
            if (faceDir.sqrMagnitude < 1e-4f) faceDir = toBoat.sqrMagnitude > 1e-4f ? toBoat : Vector3.forward;
            faceDir.Normalize();
            if (toBoat.sqrMagnitude > 0.25f && Vector3.Dot(faceDir, toBoat.normalized) < -0.15f)
                faceDir = -faceDir;

            // r6b10: Portrait framing (head + hair/ponytail + neck + shoulders + life vest) with strictly level shoreline horizon (never pitches down into mirror water in DeepStart!)
            Vector3 portraitAim = aim - Vector3.up * 0.055f;
            Vector3 wantOff = faceDir * 0.94f + Vector3.up * 0.010f;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            bool hard = snap || !Application.isPlaying || faceCamOff.sqrMagnitude < 0.09f;
            faceCamOff = hard ? wantOff : Vector3.SmoothDamp(faceCamOff, wantOff, ref faceCamVel, 0.06f, Mathf.Infinity, dt);
            Vector3 pos = portraitAim + faceCamOff;
            float minWaterClear = WaterY(pos) + 0.18f;
            pos.y = Mathf.Max(portraitAim.y + 0.010f, minWaterClear);
            Vector3 lookTarget = new Vector3(portraitAim.x, Mathf.Max(portraitAim.y, pos.y - 0.012f), portraitAim.z);
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookTarget - pos, Vector3.up));
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.05f;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            Diag11CamPost("face");   // dev11: -nearclip override + near / cam-to-LeftArm log (Cams.cs)
#endif
            camBlend = 1f;
            if (rig != null && rig.animator != null)
            {
                var lg = rig.animator.GetComponent<LODGroup>();
                if (lg != null)
                {
                    int f = 0; // face cam: Justin 12:07 / Mateo 12:13 -- MH heads keep ForceLOD(0) on every tier. Rank3 maximumLODLevel (Phone-M 1 / Phone-L 2) still clamps SV_Head / OSPREY when no r12 MH head is shown.
                    if (mh12Shown < 0 && f >= 0) f = Mathf.Max(f, QualitySettings.maximumLODLevel);
                    lg.ForceLOD(f);
                }
            }
        }
            // BLINK-210m6b (Blake QA-210m5 #6; Holly blink-faceMaleV1-20261114, SkiView_Face_Male_V1.fbx 206a815c..., Justin approved Nov 14 2026 with the r2 timing): minimal idle blink.
        // Drives ONLY Blink_L on Lids_L_* and Blink_R on Lids_R_* (never "Blink": same delta, and Unity blend shapes add, so both would double-close;
        // this also matches the planned per-eye lid wiring). Shape index looked up by name; a missing shape or renderer is skipped (Female_V1 has none).
        // Random interval 2-6 s, 0.15 s close-hold-open. LOD0 only: when the skier LODGroup is not at LOD0 the lids are held open and no blink starts.
        // Owns the SV_Head blink: Gaze211 skips its own name-match blink on a face this driver owns. 210m6c: OFF by default (shapes stay 0); env SKIVIEW_IDLEBLINK211=1 = blink on.
        // BLINK-210m6b-r2 (Justin): close ~0.10 s (linear, no slow close), short hold, open 0.175 s; gaps 2-6 s; Blink_L/Blink_R only;
        // the summed blink weight on each lid renderer (Blink + Blink_L/R) is clamped at 100. Dev/editor only: SKIVIEW_IDLEBLINK211_FORCE=0..100
        // (or -idleblink211-force N) holds Blink_L/Blink_R at N for lid/eye poke-through checks (ignores LOD and the off switch).
        public const float IDLEBLINK211_MIN_S = 2f, IDLEBLINK211_MAX_S = 6f, IDLEBLINK211_CLOSE_S = 0.10f, IDLEBLINK211_HOLD_S = 0.03f, IDLEBLINK211_OPEN_S = 0.175f;
        public const float IDLEBLINK211_DUR_S = IDLEBLINK211_CLOSE_S + IDLEBLINK211_HOLD_S + IDLEBLINK211_OPEN_S;
        [System.NonSerialized] int[] idleBlinkOthL211 = new int[0], idleBlinkOthR211 = new int[0]; [System.NonSerialized] float idleBlinkForce211 = -1f;
        static int[] IdleBlinkOthers211(Mesh mesh, int own) { var l = new System.Collections.Generic.List<int>(); for (int k = 0; k < mesh.blendShapeCount; k++) if (k != own && mesh.GetBlendShapeName(k).ToLowerInvariant().Contains("blink")) l.Add(k); return l.ToArray(); }
        static void IdleBlinkWrite211(SkinnedMeshRenderer sm, int idx, int[] oth, float w)
        {
            if (sm == null || idx < 0) return; float o = 0f; if (oth != null) for (int k = 0; k < oth.Length; k++) o += Mathf.Max(0f, sm.GetBlendShapeWeight(oth[k]));
            sm.SetBlendShapeWeight(idx, Mathf.Clamp(w, 0f, Mathf.Max(0f, 100f - o)));   // r2: combined blink weight on this lid <= 100
        }
        [System.NonSerialized] GameObject idleBlinkFace211; [System.NonSerialized] SkinnedMeshRenderer idleBlinkL211, idleBlinkR211;
        [System.NonSerialized] int idleBlinkIdxL211 = -1, idleBlinkIdxR211 = -1; [System.NonSerialized] float idleBlinkT211 = 3f, idleBlinkPh211 = -1f, idleBlinkW211;
        [System.NonSerialized] bool idleBlinkEnv211, idleBlinkOff211;
        bool IdleBlinkOwns211(GameObject face) => face != null && face == idleBlinkFace211 && (idleBlinkIdxL211 >= 0 || idleBlinkIdxR211 >= 0);
        void IdleBlinkEnvRead211()
        {
            if (idleBlinkEnv211) return; idleBlinkEnv211 = true; idleBlinkOff211 = System.Environment.GetEnvironmentVariable("SKIVIEW_IDLEBLINK211") != "1";   // 210m6c (Justin 11:53 AM CT Nov 14, blink-100 seam shows the globe): idle blink OFF by default in Release and Dev; =1 opts in (211 work: ~3% upper-lid overshoot + lash tint)
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                string fv = System.Environment.GetEnvironmentVariable("SKIVIEW_IDLEBLINK211_FORCE"); if (string.IsNullOrEmpty(fv)) fv = SkiViewArgs.Get("idleblink211-force");
                if (!string.IsNullOrEmpty(fv) && float.TryParse(fv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) idleBlinkForce211 = Mathf.Clamp(f, 0f, 100f);
#endif
        }
        void InitIdleBlink211(GameObject face)
        {
            IdleBlinkEnvRead211();
            if (idleBlinkW211 > 0f) { if (idleBlinkL211 != null && idleBlinkIdxL211 >= 0) idleBlinkL211.SetBlendShapeWeight(idleBlinkIdxL211, 0f); if (idleBlinkR211 != null && idleBlinkIdxR211 >= 0) idleBlinkR211.SetBlendShapeWeight(idleBlinkIdxR211, 0f); }   // leave the old head open
            idleBlinkFace211 = face; idleBlinkL211 = idleBlinkR211 = null; idleBlinkIdxL211 = idleBlinkIdxR211 = -1; idleBlinkPh211 = -1f; idleBlinkW211 = 0f;
            idleBlinkT211 = Random.Range(IDLEBLINK211_MIN_S, IDLEBLINK211_MAX_S);
            if (face == null) return;
            foreach (var sm in face.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = sm.sharedMesh; if (mesh == null) continue; string n = sm.name.ToLowerInvariant();
                if (n.StartsWith("lids_l") && idleBlinkL211 == null) { int i = mesh.GetBlendShapeIndex("Blink_L"); if (i >= 0) { idleBlinkL211 = sm; idleBlinkIdxL211 = i; idleBlinkOthL211 = IdleBlinkOthers211(mesh, i); } }
                else if (n.StartsWith("lids_r") && idleBlinkR211 == null) { int i = mesh.GetBlendShapeIndex("Blink_R"); if (i >= 0) { idleBlinkR211 = sm; idleBlinkIdxR211 = i; idleBlinkOthR211 = IdleBlinkOthers211(mesh, i); } }
            }
            Debug.Log($"[SkiView] idleblink211: {face.name}: Blink_L {(idleBlinkIdxL211 >= 0 ? "on " + idleBlinkL211.name : "MISSING (skipped)")}, Blink_R {(idleBlinkIdxR211 >= 0 ? "on " + idleBlinkR211.name : "MISSING (skipped)")}, {(idleBlinkForce211 >= 0f ? $"FORCED {idleBlinkForce211:0} (dev)" : idleBlinkOff211 ? "OFF (210m6c default; SKIVIEW_IDLEBLINK211=1 = on)" : "2-6 s / close 0.10 hold 0.03 open 0.175 s, LOD0 only, sum<=100")}");
        }
        bool SkierAtLod0_211()
        {
            if (rig == null || rig.animator == null || cam == null) return true;
            var lg = rig.animator.GetComponent<LODGroup>(); if (lg == null || !lg.enabled) return true;
            var lods = lg.GetLODs(); if (lods == null || lods.Length < 2) return true;
            Transform t = lg.transform; Vector3 ls = t.lossyScale; float size = lg.size * Mathf.Max(Mathf.Abs(ls.x), Mathf.Max(Mathf.Abs(ls.y), Mathf.Abs(ls.z)));
            float d = Vector3.Distance(cam.transform.position, t.TransformPoint(lg.localReferencePoint));
            float rel = cam.orthographic ? size * 0.5f / Mathf.Max(1e-4f, cam.orthographicSize) : size / Mathf.Max(1e-4f, 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            return rel * QualitySettings.lodBias >= lods[0].screenRelativeTransitionHeight;   // same test as the LODGroup's LOD0 band (ForceLOD close-ups are near: always LOD0)
        }
        void UpdateIdleBlink211()
        {
            IdleBlinkEnvRead211();
            if (!Application.isPlaying) return;
            var face = ActiveFace211(); if (face == null) return;
            if (face != idleBlinkFace211) InitIdleBlink211(face);
            if (idleBlinkIdxL211 < 0 && idleBlinkIdxR211 < 0) return;
            float dt = Mathf.Max(0f, Time.deltaTime); if (dt <= 0f) return;
            float bw = 0f;
            if (idleBlinkForce211 >= 0f) { bw = idleBlinkForce211 / 100f; idleBlinkPh211 = -1f; }   // r2 dev force (poke-through check)
            else if (!idleBlinkOff211 && SkierAtLod0_211())
            {
                if (idleBlinkPh211 < 0f) { idleBlinkT211 -= dt; if (idleBlinkT211 <= 0f) { idleBlinkPh211 = 0f; idleBlinkT211 = Random.Range(IDLEBLINK211_MIN_S, IDLEBLINK211_MAX_S); } }
                if (idleBlinkPh211 >= 0f) { idleBlinkPh211 += dt; float ph = idleBlinkPh211; bw = ph < IDLEBLINK211_CLOSE_S ? ph / IDLEBLINK211_CLOSE_S : ph < IDLEBLINK211_CLOSE_S + IDLEBLINK211_HOLD_S ? 1f : Mathf.Max(0f, (IDLEBLINK211_DUR_S - ph) / IDLEBLINK211_OPEN_S); if (ph >= IDLEBLINK211_DUR_S) { idleBlinkPh211 = -1f; bw = 0f; } }
            }
            else idleBlinkPh211 = -1f;   // not LOD0 / off: lids open, no blink in progress
            if (Mathf.Abs(bw - idleBlinkW211) < 1e-4f && bw == 0f) return;   // open and already written open: no per-frame SetBlendShapeWeight
            idleBlinkW211 = bw;
            IdleBlinkWrite211(idleBlinkL211, idleBlinkIdxL211, idleBlinkOthL211, bw * 100f);
            IdleBlinkWrite211(idleBlinkR211, idleBlinkIdxR211, idleBlinkOthR211, bw * 100f);
        }
    }
}
