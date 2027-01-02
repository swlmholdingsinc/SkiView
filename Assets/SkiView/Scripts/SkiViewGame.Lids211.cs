// HOLLY-V5-LIDS-210m7 (Diego, Nov 14 2026). Two parts, one file:
//  (1) V5 BODY: Holly's v5 skierBase meshes (INTERNAL_ONLY, in-build only) replace the legacy Body_LOD0/1/2 + SV_Head overlay on the 4 current
//      athletes. M = INTERNAL_ONLY_skierBase_M_r5b_v5, F = INTERNAL_ONLY_skierBase_F_r5c_v5 (Resources/SkierV5). Skinned onto the live rig bones by
//      name with the SV_Head/Gear125 Spawn(). Skin maps v5 (Resources/SkinV3: 2k on the PC tier, 1k on phones/WebGL), eye maps v6b
//      (Resources/SkinV3/Eyes: 1k PC, 256 phone; iris A/C/D per skier letter, B = default brown). One skin material + one eye material:
//      LOD0 = Body_LOD0 + Eye_L_LOD0 + Eye_R_LOD0 = 3 draws / 2 materials; LOD1, LOD2 = Body only.
//      F is ON by default: Justin waived the F r5c lid clearance floor (rest 0.678 mm vs 0.68), Nov 14 8:57 AM CT, on condition that the F lids
//      show no flicker / poke-through at blink 100 % in the in-engine close chase (gate build; dev SKIVIEW_IDLEBLINK211_FORCE=100 holds it closed).
//  (2) LIDS: ONE lid driver for every head (v5 Body_LOD0 + both eye renderers, or the live SV_Head SkiView_Face_Male_V1 Lids_L/R).
//      Supersedes BLINK-210m6b + BLINK-210m6b-r2 (in 210m6b; their Athletes.cs code is removed): same r2 timing (close 0.10 s linear, hold
//      0.03 s, open 0.175 s, 2-6 s apart), same r2 clamp (all blink-named shapes on one lid renderer sum to <= 100; here Squint and LidFollow
//      share that budget too), same switches (SKIVIEW_IDLEBLINK211=0, dev-only SKIVIEW_IDLEBLINK211_FORCE / -idleblink211-force 0..100). Holly v5 spec L wiring: Blink_x + Squint_x <= 1 per side (blink wins), LidFollow_Up/Down = gaze pitch / 25 deg times
//      (1 - (Blink_x + Squint_x)) (Body_LOD0 uses the larger side). Names looked up per renderer, missing ones skipped; "Blink" (combined) is
//      never driven. LOD0 only: off LOD0 every lid shape is held at 0 and no blink starts. Gaze211 no longer blinks (this driver owns it).
// Switches (environment, read once): SKIVIEW_V5=0 no v5 body (legacy body + SV_Head as 210m6b) | SKIVIEW_V5F=0 pull F only (female athletes go
//   back to legacy + SV_Head) | SKIVIEW_LIDS211=0 lid driver off (all lid shapes 0) | SKIVIEW_IDLEBLINK211=0 blink off (r2 switch kept) |
//   dev/editor only (compiled out of Release): SKIVIEW_IDLEBLINK211_FORCE=0..100 or -idleblink211-force N holds Blink_L/R at N, ignoring LOD
//   and the off switches (r2 force, for the F blink-100 % close-chase check), SKIVIEW_SQUINT211=0..1 constant squint.
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        // ---------------- (1) v5 body ----------------
        static int skierV5State211 = -1, skierV5FState211 = -1;
        public static bool SkierV5On211
        {
            get { if (skierV5State211 < 0) skierV5State211 = System.Environment.GetEnvironmentVariable("SKIVIEW_V5") == "0" ? 0 : 1; return skierV5State211 == 1; }
            set { skierV5State211 = value ? 1 : 0; }
        }
        /// <summary>F r5c switch. ON by default (Justin waiver, Nov 14 8:57 AM CT). SKIVIEW_V5F=0 pulls it.</summary>
        public static bool SkierV5FOn211
        {
            get { if (skierV5FState211 < 0) skierV5FState211 = System.Environment.GetEnvironmentVariable("SKIVIEW_V5F") == "0" ? 0 : 1; return skierV5FState211 == 1; }
            set { skierV5FState211 = value ? 1 : 0; }
        }
        public const string SKIERV5_M_211 = "SkierV5/INTERNAL_ONLY_skierBase_M_r5b_v5", SKIERV5_F_211 = "SkierV5/INTERNAL_ONLY_skierBase_F_r5c_v5"; // 211m1-wire: file bytes = faceloops_v2b_lod1trim_n2 (not r5 geo)
        public bool SkierV5Bound211 { get; private set; }
        [System.NonSerialized] GameObject skierV5M211, skierV5F211;
        [System.NonSerialized] bool skierV5MTried211, skierV5FTried211;
        [System.NonSerialized] readonly Dictionary<string, Material> skierV5Mats211 = new Dictionary<string, Material>();
        [System.NonSerialized] readonly List<Renderer> skierV5Hidden211 = new List<Renderer>();

        GameObject SkierV5Active211()
        {
            if (!SkierV5Bound211) return null;
            if (skierV5M211 != null && skierV5M211.activeInHierarchy) return skierV5M211;
            if (skierV5F211 != null && skierV5F211.activeInHierarchy) return skierV5F211;
            return null;
        }

        /// <summary>lookfix2-SV_Head: when SV_Head head is shown, disable V5 Eye_* SMRs (double/floating eyes). Re-enable when SV_Head off.</summary>
        void SyncV5EyesSV_Head_211()
        {
            bool faceOn = (faceMale125 != null && faceMale125.activeInHierarchy) || (faceFemale125 != null && faceFemale125.activeInHierarchy);
            var go = SkierV5Active211();
            if (go == null) return;
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || !smr.name.Contains("Eye_")) continue;
                smr.enabled = !faceOn;
            }
        }

        /// <summary>SetAthlete hook (not used when a roster body is bound). Binds the v5 body for this athlete, or unbinds it (switch off / F pulled / asset missing).</summary>
        void BindSkierV5_211(int idx, bool female) { if (IsMHSkierPackage) return; BindSkierV5_211_Impl(idx, female); } void BindSkierV5_211_Impl(int idx, bool female)
        {
            GameObject go = null;
            if (SkierV5On211 && (!female || SkierV5FOn211) && rig != null && rig.animator != null) go = EnsureSkierV5Body211(female);
            if (go == null) { UnbindSkierV5_211(); return; }
            var other = female ? skierV5M211 : skierV5F211; if (other != null) other.SetActive(false);
            go.SetActive(true);
            char letter = "ABCD"[Mathf.Clamp(idx, 0, 3)];
            var skin = SkinMatV5_211(female); var eye = EyeMatV5_211(letter);
            int draws0 = 0; var mats0 = new HashSet<Material>(); int skZero12 = 0;
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                bool isEye = smr.name.Contains("Eye_");
                var m = isEye ? eye : skin;
                int n = Mathf.Max(1, smr.sharedMesh != null ? smr.sharedMesh.subMeshCount : 1);
                var arr = new Material[n]; for (int i = 0; i < n; i++) arr[i] = m;
                smr.sharedMaterials = arr;
                if (!isEye) SkinRenderer125(smr);
                if (!isEye && smr.sharedMesh != null) for (int k = 0; k < SkierCorrectiveShapes.KeyNames.Length; k++) { int bi = smr.sharedMesh.GetBlendShapeIndex(SkierCorrectiveShapes.KeyNames[k]); if (bi >= 0) { smr.SetBlendShapeWeight(bi, 0f); skZero12++; } }   // r12 zerosk (Justin ruling Dec 4): v5 body SK_* = gear (vest 0); mesh default was 100 x8 -> skin poked through the vest
                if (smr.name.EndsWith("LOD0")) { draws0 += n; mats0.Add(m); }
            }
            SkierV5HideLegacy211(go);
            Debug.Log($"[SkiView] r12 zerosk: {go.name} body SK_* zeroed x{skZero12} (0.0 each), matches gear");
            SkierV5Bound211 = true;
            if (draws0 != 3 || mats0.Count != 2) Debug.LogError($"[SkiView] v5-211: LOD0 has {draws0} draws / {mats0.Count} materials, expected 3 / 2");
            Debug.Log($"[SkiView] v5-211: {go.name} bound for athlete {idx} ({letter}, {(female ? "F r5c" : "M r5b")}): skin {skin.name}, eye {eye.name}, LOD0 {draws0} draws / {mats0.Count} materials, tier {(Skin125PcTier ? "PC 2k" : "phone 1k")}");
        }

        void UnbindSkierV5_211()
        {
            if (skierV5M211 != null) skierV5M211.SetActive(false);
            if (skierV5F211 != null) skierV5F211.SetActive(false);
            if (!SkierV5Bound211) return;
            SkierV5Bound211 = false;
            foreach (var r in skierV5Hidden211) if (r != null) r.enabled = true;
            skierV5Hidden211.Clear();
            if (!RosterBodyBound && rig != null) foreach (var hcx in rig.GetComponentsInChildren<SkierHeadClip>(true)) hcx.enabled = true;   // HideLegacyHeadOverlay turned it off
        }

        GameObject EnsureSkierV5Body211(bool female)
        {
            if (female ? skierV5FTried211 : skierV5MTried211) return female ? skierV5F211 : skierV5M211;
            if (female) skierV5FTried211 = true; else skierV5MTried211 = true;
            var root = rig.animator.transform;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            var go = Spawn(female ? SKIERV5_F_211 : SKIERV5_M_211, root, bones, _ => null);
            if (go == null) return null;
            go.name = "SkierV5_" + (female ? "F_r5c" : "M_r5b") + "_211";
            var fbxLg = go.GetComponent<LODGroup>();
            if (fbxLg != null) { fbxLg.SetLODs(System.Array.Empty<LOD>()); fbxLg.enabled = false; Destroy0(fbxLg); }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r.name.Contains("Eye_")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SkierV5AddToLod211(root, go);
            go.SetActive(false);
            if (female) skierV5F211 = go; else skierV5M211 = go;
            return go;
        }

        /// <summary>Adds the v5 renderers to the skier LODGroup by name suffix (LOD0/LOD1/LOD2); everything already there is kept.</summary>
        static void SkierV5AddToLod211(Transform root, GameObject go)
        {
            var lg = root.GetComponent<LODGroup>(); if (lg == null) lg = root.gameObject.AddComponent<LODGroup>();
            var lods = lg.GetLODs(); int n = lods != null ? lods.Length : 0;
            float[] h = { 0.15f, 0.07f, 0.01f };
            var L = new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
            for (int k = 0; k < 3; k++) if (k < n) { L[k].AddRange(lods[k].renderers); h[k] = lods[k].screenRelativeTransitionHeight; }
            if (n == 2) L[2].AddRange(L[1]);   // same fallback as RebuildSkierLodWithFaces: far LOD reuses LOD1
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                int k = r.name.EndsWith("LOD2") ? 2 : r.name.EndsWith("LOD1") ? 1 : 0;
                if (!L[k].Contains(r)) L[k].Add(r);
            }
            lg.fadeMode = LODFadeMode.None;
            lg.SetLODs(new[] { new LOD(h[0], L[0].ToArray()), new LOD(h[1], L[1].ToArray()), new LOD(h[2], L[2].ToArray()) });
            lg.RecalculateBounds();
            Lod2ShadowsOff6n7("lids211 v5 body");   // 6d2n7b (Mateo FAIL): LOD2 casts no shadow, not gated on SKIVIEW_W1TIERS
        }

        void SkierV5HideLegacy211(GameObject keep)
        {
            var root = rig.animator.transform;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled || !r.name.Contains("Body_LOD")) continue;
                if ((skierV5M211 != null && r.transform.IsChildOf(skierV5M211.transform)) || (skierV5F211 != null && r.transform.IsChildOf(skierV5F211.transform))) continue;
                r.enabled = false; skierV5Hidden211.Add(r);
            }
        }

        Material SkinMatV5_211(bool female)
        {
            bool pc = Skin125PcTier; string tier = pc ? "2k" : "1k", key = "skin" + (female ? "F" : "M") + tier;
            if (skierV5Mats211.TryGetValue(key, out var c) && c != null) return c;
            var proto = Resources.Load<Material>("Materials125/HumanSkin125");
            var m = proto != null ? new Material(proto) : new Material(FindLitShader125());
            m.name = "INTERNAL_ONLY_mat_skierBase_Skin_v5" + (female ? "_F" : "") + "_" + tier;
            const string R = "SkinV3/T_SkiView_V3skier_Skin_";
            var alb = female ? Resources.Load<Texture2D>(R + "BaseColor_" + tier + "_F") : null;
            if (alb == null) alb = Resources.Load<Texture2D>(R + "BaseColor_" + tier);
            var nrm = female ? Resources.Load<Texture2D>(R + "Normal_" + tier + "_F") : null;
            if (nrm == null) nrm = Resources.Load<Texture2D>(R + "Normal_" + tier);   // 211m1-wire: N2 fl Skin_N as Normal; F uses Normal_*_F when present
            var mask = Resources.Load<Texture2D>(R + (pc ? "MaskMS_cavAO_2k" : "MaskMS_phoneAO_1k"));   // A = smoothness at wet 1 (Holly ruling baked: dry T-zone 0.50, face wet max 0.70, lips 0.45/0.55)
            if (alb == null || nrm == null || mask == null) Debug.LogWarning($"[SkiView] v5-211: skin map missing ({tier}): base {(alb != null)} normal {(nrm != null)} mask {(mask != null)}");
            if (alb != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", alb);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (nrm != null && m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", nrm); if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f); }
            BindMaskMS(m, mask);
            ApplySkinRedesign125(m, mask);   // Colin rev2: _Smoothness 1 (MaskMS.A is authored), cavity-from-R on cavAO/phoneAO, PC WetNM_2k from SkinV3, wet rest, SSS
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", SKIN125_BODY_SMOOTH);   // lookfix6 Holly: body MaskMS.A p95 0.74 -> 0.70
            if (m.HasProperty("_ClipHeadUV")) m.SetFloat("_ClipHeadUV", 0f);   // head is built into the v5 body
            skierV5Mats211[key] = m; return m;
        }

        Material EyeMatV5_211(char letter)
        {
            bool pc = Skin125PcTier; string tier = pc ? "1k" : "256", key = "eye" + letter + tier;
            if (skierV5Mats211.TryGetValue(key, out var c) && c != null) return c;
            var proto = Resources.Load<Material>("Materials125/EyeCornea125");
            var m = proto != null ? new Material(proto) : new Material(FindLitShader125());
            m.name = "INTERNAL_ONLY_mat_Eye_v6b_" + letter + "_" + tier;
            const string E = "SkinV3/Eyes/T_SkiView_V3skier_Eye_";
            var bc = letter != 'B' ? Resources.Load<Texture2D>(E + "BaseColor_" + tier + "_" + letter) : null;
            if (bc == null) bc = Resources.Load<Texture2D>(E + "BaseColor_" + tier);   // B = default brown
            var mk = Resources.Load<Texture2D>(E + "Mask_" + tier);
            if (bc != null && m.HasProperty("_EyeTex")) { m.SetTexture("_EyeTex", bc); if (m.HasProperty("_UseEyeTex")) m.SetFloat("_UseEyeTex", 1f); }
            if (m.HasProperty("_IrisColor")) m.SetColor("_IrisColor", new Color(0.87f, 0.87f, 0.87f));   // EyeCornea: iris = tex * _IrisColor * 1.15 -> ~tex (colour is in Holly's map)
            if (m.HasProperty("_IrisRadius")) m.SetFloat("_IrisRadius", 0.27f); if (m.HasProperty("_PupilRadius")) m.SetFloat("_PupilRadius", 0.10f); if (m.HasProperty("_LimbalWidth")) m.SetFloat("_LimbalWidth", 0.032f);   // EYE-IRIS-0p27
            var sclera = new Color(225f / 255f, 218f / 255f, 205f / 255f);   // Holly v5 E2 off-white sclera
            if (m.HasProperty("_ScleraColor")) m.SetColor("_ScleraColor", sclera); if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", sclera);
            if (m.HasProperty("_TearLineAtlas"))
            {
                m.SetFloat("_TearLineAtlas", 1f); m.EnableKeyword("_SV_EYE_TEARLINE");   // Colin 05: tear rect u>0.76, v<0.06 = dithered clip from _EyeMask.R
                if (mk != null && m.HasProperty("_EyeMask")) m.SetTexture("_EyeMask", mk);
            }
            else if (OspreyMhOn && letter == 'C') Debug.Log("[SkiView] v5-211: EyeCornea has no _TearLineAtlas; inert for OSPREY (C): headhide211 strips the v5 head/eye submesh while the MH head (M_OSPREY_TearLine) shows. 6d2n-r2");   // 6d2n-r2: red herring in Colin 6d2n blocker 2
            else Debug.LogWarning("[SkiView] v5-211: EyeCornea has no _TearLineAtlas (Colin 05-eyecornea-tearline not in this build): the tear-line cards draw as opaque sclera");
            if (bc == null || mk == null) Debug.LogWarning($"[SkiView] v5-211: eye map missing ({tier}, {letter}): base {(bc != null)} mask {(mk != null)}");
            skierV5Mats211[key] = m; return m;
        }

        // ---------------- (2) lid driver ----------------
        public const float LIDS211_BLINK_MIN_S = 2f, LIDS211_BLINK_MAX_S = 6f, LIDS211_CLOSE_S = 0.10f, LIDS211_HOLD_S = 0.03f, LIDS211_OPEN_S = 0.175f, LIDS211_FOLLOW_DEG = 25f;
        public const float LIDS211_DUR_S = LIDS211_CLOSE_S + LIDS211_HOLD_S + LIDS211_OPEN_S;   // 0.305 s, = BLINK-210m6b-r2
        static readonly string[] LidNames211 = { "Blink_L", "Blink_R", "Squint_L", "Squint_R", "LidFollow_Up", "LidFollow_Down" };
        class LidSlot211 { public SkinnedMeshRenderer smr; public int[] idx = new int[6]; public float[] last = new float[6]; public int[] oth = new int[0]; }   // oth: other blink-named shapes (e.g. SV_Head "Blink"), never driven, counted in the r2 clamp
        [System.NonSerialized] LidSlot211[] lidSlots211 = new LidSlot211[0];
        [System.NonSerialized] GameObject lidHead211;
        [System.NonSerialized] readonly float[] lidW211 = new float[6];
        [System.NonSerialized] bool lidsEnv211, lidsOff211, lidBlinkOff211;
        [System.NonSerialized] float lidForce211 = -1f, lidSquintEnv211 = 0f, lidBlinkT211 = 3f, lidBlinkPh211 = -1f, gazePitch211;
        /// <summary>Sun / wind squint input, 0..1 (no driver sets it yet; 0 = no squint).</summary>
        [System.NonSerialized] public float LidSquint211;

        static float EnvFloat211(string k, float def) { var s = System.Environment.GetEnvironmentVariable(k); return s != null && float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? Mathf.Clamp01(v) : def; }

        void InitLids211(GameObject head)
        {
            foreach (var s in lidSlots211) if (s.smr != null) for (int k = 0; k < 6; k++) if (s.idx[k] >= 0 && s.last[k] != 0f) s.smr.SetBlendShapeWeight(s.idx[k], 0f);
            LidsEnvRead211();
            lidHead211 = head; lidBlinkPh211 = -1f; lidBlinkT211 = Random.Range(LIDS211_BLINK_MIN_S, LIDS211_BLINK_MAX_S);
            var list = new List<LidSlot211>(); var found = new int[6];
            if (head != null)
                foreach (var sm in head.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = sm.sharedMesh; if (mesh == null || sm.name.Contains("LOD1") || sm.name.Contains("LOD2")) continue;   // LOD0 only
                    var s = new LidSlot211 { smr = sm }; bool any = false;
                    for (int k = 0; k < 6; k++) { s.idx[k] = mesh.GetBlendShapeIndex(LidNames211[k]); if (s.idx[k] >= 0) { any = true; found[k]++; s.last[k] = sm.GetBlendShapeWeight(s.idx[k]); } }
                    if (!any) continue;
                    var oth = new List<int>();
                    for (int k = 0; k < mesh.blendShapeCount; k++) if (System.Array.IndexOf(s.idx, k) < 0 && mesh.GetBlendShapeName(k).ToLowerInvariant().Contains("blink")) oth.Add(k);
                    s.oth = oth.ToArray(); list.Add(s);
                }
            lidSlots211 = list.ToArray();
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < 6; k++) sb.Append(LidNames211[k]).Append(found[k] > 0 ? "x" + found[k] : " MISSING (skipped)").Append(k < 5 ? ", " : "");
            Debug.Log($"[SkiView] lids211: {(head != null ? head.name : "no head")}: {lidSlots211.Length} renderer(s); {sb}; {(lidsOff211 ? "OFF (SKIVIEW_LIDS211=0)" : lidBlinkOff211 ? "blink OFF (SKIVIEW_IDLEBLINK211=0)" : "on")}{(lidForce211 >= 0f ? $", blink FORCED {lidForce211 * 100f:0} (dev)" : "")}");
        }


        void LidsEnvRead211()
        {
            if (lidsEnv211) return; lidsEnv211 = true;
            lidsOff211 = System.Environment.GetEnvironmentVariable("SKIVIEW_LIDS211") == "0";
            lidBlinkOff211 = System.Environment.GetEnvironmentVariable("SKIVIEW_IDLEBLINK211") == "0";
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            string fv = System.Environment.GetEnvironmentVariable("SKIVIEW_IDLEBLINK211_FORCE"); if (string.IsNullOrEmpty(fv)) fv = SkiViewArgs.Get("idleblink211-force");
            if (!string.IsNullOrEmpty(fv) && float.TryParse(fv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) lidForce211 = Mathf.Clamp(f, 0f, 100f) / 100f;
            lidSquintEnv211 = EnvFloat211("SKIVIEW_SQUINT211", 0f);
#endif
        }

        /// <summary>Called right after UpdateGaze211 (uses its gaze pitch for LidFollow).</summary>
        void UpdateLids211()
        {
            LidsEnvRead211();
            if (!Application.isPlaying) return;
            var head = ActiveFace211();
            if (head != lidHead211) InitLids211(head);
            if (lidSlots211.Length == 0) return;
            float dt = Mathf.Max(0f, Time.deltaTime);
            float b = 0f, s = 0f, up = 0f, dn = 0f;
            bool on = !lidsOff211 && SkierAtLod0_211();
            if (on && !lidBlinkOff211)
            {
                if (lidBlinkPh211 < 0f) { lidBlinkT211 -= dt; if (lidBlinkT211 <= 0f) { lidBlinkPh211 = 0f; lidBlinkT211 = Random.Range(LIDS211_BLINK_MIN_S, LIDS211_BLINK_MAX_S); } }
                if (lidBlinkPh211 >= 0f)
                {
                    lidBlinkPh211 += dt; float p = lidBlinkPh211;
                    b = p < LIDS211_CLOSE_S ? p / LIDS211_CLOSE_S : p < LIDS211_CLOSE_S + LIDS211_HOLD_S ? 1f : Mathf.Max(0f, (LIDS211_DUR_S - p) / LIDS211_OPEN_S);   // r2: close 0.10, hold 0.03, open 0.175
                    if (p >= LIDS211_DUR_S) { lidBlinkPh211 = -1f; b = 0f; }
                }
            }
            else lidBlinkPh211 = -1f;   // off / blink off / not LOD0: no blink in progress
            if (on)
            {
                s = Mathf.Clamp01(LidSquint211 + lidSquintEnv211);
                up = Mathf.Clamp01(gazePitch211 / LIDS211_FOLLOW_DEG); dn = Mathf.Clamp01(-gazePitch211 / LIDS211_FOLLOW_DEG);
            }
            if (lidForce211 >= 0f) { b = lidForce211; lidBlinkPh211 = -1f; }   // r2 dev force: ignores LOD and the off switches
            b = Mathf.Clamp01(b); float sq = Mathf.Min(s, 1f - b), shut = b + sq;   // per side Blink + Squint <= 1 (blink wins); both sides blink together
            var w = lidW211;
            foreach (var slot in lidSlots211)
            {
                if (slot.smr == null) continue;
                // r2 clamp, per lid: other blink-named shapes + Blink_x + Squint_x + LidFollow x (1 - shut) <= 100. Without other blink shapes the
                // sum is already b + sq + f(1 - b - sq) <= 1; the budget only bites if an undriven "Blink" carries weight.
                float budget = 100f; for (int k = 0; k < slot.oth.Length; k++) budget -= Mathf.Max(0f, slot.smr.GetBlendShapeWeight(slot.oth[k]));
                budget = Mathf.Max(0f, budget);
                float vb = Mathf.Min(b * 100f, budget), vs = Mathf.Min(sq * 100f, budget - vb), keep = Mathf.Max(0f, budget - vb - vs) / 100f;
                w[0] = vb; w[1] = vb; w[2] = vs; w[3] = vs; w[4] = Mathf.Min(up * 100f * (1f - shut), keep * 100f); w[5] = Mathf.Min(dn * 100f * (1f - shut), keep * 100f);
                for (int k = 0; k < 6; k++)
                {
                    if (slot.idx[k] < 0) continue;
                    float v = Mathf.Clamp(w[k], 0f, 100f);
                    if (Mathf.Abs(v - slot.last[k]) > 1e-3f) { slot.smr.SetBlendShapeWeight(slot.idx[k], v); slot.last[k] = v; }
                }
            }
        }
    }
}
