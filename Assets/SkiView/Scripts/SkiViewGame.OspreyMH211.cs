// OSPREY-MH-6d2i (Diego, Nov 20 2026; Karthik approved 18:56 CT). Holly's MetaHuman OSPREY head (holly/211-metahuman-hero v3, LOD0/1/2 in one FBX)
// + the OSPREYcrop hair (Cap LOD0/1/2, Cards LOD0/1) replace SV_Head + Hair125 for the OSPREY hero only (athlete index 2, letter C). Every other
// athlete keeps SV_Head/Hair125 untouched. No SkierRig/SkierSim change, Blink stays OFF (no blendshapes on the MH head).
//  - SV_Head/Hair125 GameObjects stay ACTIVE (HeadHide211, V5-eye hiding and Gaze211 keep their inputs); only their renderers are switched off while MH shows.
//  - ONE LODGroup = the skier root group (parent steering 19:15): body + gear + MH head + crop hair at every level, head and hair always at the same LOD
//    (LOD0 = head LOD0 + Cap/Cards LOD0, LOD1 = head LOD1 + Cap/Cards LOD1, LOD2 = head LOD2 + Cap LOD2). While OSPREY MH shows, the root thresholds are
//    0.99 / 0.30 / 0.01 (LOD0 reachable only by ForceLOD(0) at FaceCloseUp / CloseChase; other cameras LOD1 >= 0.30, LOD2 0.30-0.01, cull < 0.01; untested
//    starting values). Other athletes keep the 0.15 / 0.07 / 0.01 group unchanged; leaving OSPREY restores those thresholds and drops the MH renderers.
//  - Diag only: SKIVIEW_FORCELOD211=<0|1|2> pins the root group at that LOD on every camera (collar-gap LOD1 plate).
//  - Materials: skin = SkiView HumanSkin (HumanSkin125 proto) with T_OSPREY_Skin_BaseColor_2k (v2d body) / Normal 1.0 / MaskMS, _PoreStrength 0, _ClipHeadUV 0,
//    _Smoothness = body (SKIN125_BODY_SMOOTH); eyes URP Lit smoothness 0.97; lashes/brows URP Lit alpha clip 0.30 (6d2n7 v4h; was 0.35), both faces, ShadowCaster pass off; hair = Hair125 mats.
//  - Off switch: SKIVIEW_OSPREYMH=0 (= 6d2h SV_Head/Hair125 for OSPREY).
//  - Budget log (diag): "[SkiView] 6d2i budget cam=..." per camera: skier tris / draws as rendered (LOD chosen per group), plus the MH head share.
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        public const int OSPREY_ATHLETE_IDX = 2;
        public const float OSPREY_WET_6K = 0.40f;   // 6d2k Holly v3b (README 614f8b55 APPLY 4)
        static int ospreyMhOn = -1;
        static bool OspreyMhOn { get {   /* dev8 Sol WebGL cleanup: WebGL never builds the MH path, so keep the log literal out of global-metadata.dat; non-WebGL unchanged */
#if UNITY_WEBGL
            return false;
#else
            if (ospreyMhOn < 0) { ospreyMhOn = System.Environment.GetEnvironmentVariable("SKIVIEW_OSPREYMH") == "0" ? 0 : 1; Debug.Log("[SkiView] ospreymh (Holly MetaHuman OSPREY v3 head + crop hair, LODGroup, hero only) " + (ospreyMhOn == 1 ? "ON" : "OFF") + " (SKIVIEW_OSPREYMH), 6d2i"); } return ospreyMhOn == 1;
#endif
        } }
        [System.NonSerialized] GameObject mhHead211, mhHair211, mhRoot211;
        [System.NonSerialized] Renderer[][] mhL211;
        [System.NonSerialized] float[] rootLodH211;
        [System.NonSerialized] float mhLodCheck211;
        static readonly float[] MH_ROOT_LOD_H = { 0.99f, 0.30f, 0.01f };
        static int forceLod211 = -2;
        static int ForceLod211 { get { if (forceLod211 == -2) { var e = System.Environment.GetEnvironmentVariable("SKIVIEW_FORCELOD211"); forceLod211 = int.TryParse(e, out var v) && v >= 0 && v <= 2 ? v : -1; if (forceLod211 >= 0) Debug.Log($"[SkiView] 6d2i diag SKIVIEW_FORCELOD211={forceLod211}: skier root LODGroup pinned at LOD{forceLod211} on every camera"); } return forceLod211; } }
        [System.NonSerialized] bool mhTried211, mhShown211;
        [System.NonSerialized] int mhForced211 = -2;
        [System.NonSerialized] CamMode budgetCam211 = (CamMode)(-1);
        [System.NonSerialized] float budgetNext211 = -1f;
        [System.NonSerialized] readonly List<Renderer> mhOffR211 = new List<Renderer>();
        [System.NonSerialized] Renderer[] mhFaceMaleR211, mhFaceFemaleR211, mhHairR211;
        [System.NonSerialized] GameObject mhFaceMaleOwner211, mhFaceFemaleOwner211, mhHairOwner211;
        readonly List<Renderer> mhHideBuf211 = new List<Renderer>(32);

        bool IsMhHair211(Renderer r) => mhHair211 != null && r != null && r.transform.IsChildOf(mhHair211.transform);
        void HideMhLegacyRends211(GameObject go, ref Renderer[] cache, ref GameObject owner)
        {
            if (go == null) { cache = null; owner = null; return; }
            if (owner != go || cache == null)
            {
                mhHideBuf211.Clear();
                go.GetComponentsInChildren(true, mhHideBuf211);
                cache = mhHideBuf211.ToArray();
                owner = go;
            }
            for (int i = 0; i < cache.Length; i++)
            {
                var r = cache[i];
                if (r != null && r.enabled) { r.enabled = false; if (!mhOffR211.Contains(r)) mhOffR211.Add(r); }
            }
        }
        bool OspreyMhActive211 => OspreyMhOn && (AthleteIdx == OSPREY_ATHLETE_IDX || AthleteIdx == 0) && !RosterHeadOn && mhHead211 != null && !jumpMode;

        void EnsureOspreyMH211() { if (IsMHSkierPackage) return; EnsureOspreyMH211_Impl(); } void EnsureOspreyMH211_Impl()
        {
            if (mhTried211 || !OspreyMhOn) return;
            mhTried211 = true;
            if (rig == null || rig.animator == null) return;
            EnsureHair125();
            var root = rig.animator.transform;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            var lit = FindLitShader125();
            Debug.Log($"[SkiView] 6d2n switches SKIN6N={(Skin6nOn ? 1 : 0)} HAIR6N={(Hair6nOn ? 1 : 0)} EYESPLIT6N={(EyeSplit6n ? 1 : 0)} OSPREYBODY6N={(Env6nOff("SKIVIEW_OSPREYBODY6N") ? 0 : 1)} A2C6N={(Env6nOff("SKIVIEW_A2C6N") ? 0 : 1)} HEROLOD6N={(Env6nOff("SKIVIEW_HEROLOD6N") ? 0 : 1)} EYECATCH6N3={(EyeCatch6n3On ? 1 : 0)} SKIN6N3_WETFILL={(Env6nOff("SKIVIEW_SKIN6N3_WETFILL") ? 0 : 1)} SKIN6N4={(Env6nOff("SKIVIEW_SKIN6N4") ? 0 : 1)} {Skin6n5SwitchTxt} SKIN6N_WET={Skin6nWetBase:0.00} wetKey={SkinUnify6d2n.WetKey} wetEff={Skin6nWet:0.00} (OSPREY-only; =0 env turns each off)");
            // skin: same build as the body skin (SkinMatV5_211), OSPREY maps
            var proto = Resources.Load<Material>("Materials125/HumanSkin125");
            var mSkin = proto != null ? new Material(proto) : new Material(lit);
            mSkin.name = "M_OSPREY_Skin";
            var alb = Resources.Load<Texture2D>("OSPREY211/T_OSPREY_Skin_BaseColor_2k");
            var nrm = Resources.Load<Texture2D>("OSPREY211/T_OSPREY_Skin_Normal_2k");
            var mask = Resources.Load<Texture2D>("OSPREY211/T_OSPREY_Skin_MaskMS_2k");
            if (alb != null && mSkin.HasProperty("_BaseMap")) mSkin.SetTexture("_BaseMap", alb);
            if (mSkin.HasProperty("_BaseColor")) mSkin.SetColor("_BaseColor", Color.white);
            if (nrm != null && mSkin.HasProperty("_BumpMap")) { mSkin.SetTexture("_BumpMap", nrm); if (mSkin.HasProperty("_BumpScale")) mSkin.SetFloat("_BumpScale", 1f); }
            BindMaskMS(mSkin, mask);
            ApplySkinRedesign125(mSkin, mask);
            if (mSkin.HasProperty("_Smoothness")) mSkin.SetFloat("_Smoothness", SKIN125_BODY_SMOOTH);
            if (mSkin.HasProperty("_PoreStrength")) mSkin.SetFloat("_PoreStrength", 0f);
            if (mSkin.HasProperty("_Wetness")) mSkin.SetFloat("_Wetness", OSPREY_WET_6K);   // 6d2k Holly v3b: OSPREY-only wet sun lobe 0.80 -> 0.40 (forehead/lip gloss); shared SKIN125 consts untouched
            if (mSkin.HasProperty("_ClipHeadUV")) mSkin.SetFloat("_ClipHeadUV", 0f);
            if (mSkin.HasProperty("_TransMaskG")) mSkin.SetFloat("_TransMaskG", 1f);   // 6d2m Holly v3e scalptint: OSPREY-only, transmittance x MaskMS.G (G=0 under the hairline); shader default 0 leaves SV_Head/other athletes unchanged
            Debug.Log("[SkiView] 6d2m osprey skin _TransMaskG " + (mSkin.HasProperty("_TransMaskG") ? mSkin.GetFloat("_TransMaskG").ToString("0") : "absent"));
            Skin6nOptIn(mSkin, true);   // 6d2n: OSPREY head opt-in (default ON; SKIVIEW_SKIN6N=0 off), unified wetness; SV_Head/roster untouched
            var mEyes = new Material(lit) { name = "M_OSPREY_Eyes" };
            var et = Resources.Load<Texture2D>("OSPREY211/T_OSPREY_Eyes_BaseColor_1k"); if (et != null) mEyes.SetTexture("_BaseMap", et);
            mEyes.SetColor("_BaseColor", Color.white); mEyes.SetFloat("_Metallic", 0f); mEyes.SetFloat("_Smoothness", 0.97f);
            if (mEyes.HasProperty("_EnvironmentReflections")) mEyes.SetFloat("_EnvironmentReflections", 1f); mEyes.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (mEyes.HasProperty("_SpecularHighlights")) mEyes.SetFloat("_SpecularHighlights", 1f); mEyes.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mEyes = Eyes6nBase(mEyes);   // 6d2n EYESPLIT6N (default ON with Holly v4; SKIVIEW_EYESPLIT6N=0 off): base 0.40 smooth, env refl OFF
            var mCornea = Cornea6n(mEyes); var mTear = TearLine6n(mEyes);   // 6d2n Holly v4: M_OSPREY_Cornea (transparent 0.98, queue base+1) + M_OSPREY_TearLine (LOD0 only)
            // 6d2n5 BROW: authored Resources mat (Diego6d2nImport) with _ALPHATEST_ON + _AlphaToMask 1, so the clip/A2C Lit variant is in the player for sure; runtime values below unchanged.
            var mLashSaved = S5("BROW") ? Resources.Load<Material>("OSPREY211/M_OSPREY_Lashes6n5") : null;
            var mLash = mLashSaved != null ? new Material(mLashSaved) { name = "M_OSPREY_Lashes" } : new Material(lit) { name = "M_OSPREY_Lashes" };
            var lt = Resources.Load<Texture2D>("OSPREY211/T_OSPREY_LashBrow_BaseColorAlpha_1024") ?? Resources.Load<Texture2D>("OSPREY211/T_OSPREY_LashBrow_BaseColorAlpha_512");   // 6d2n Holly v4: 1024 atlas (rows 2-3 lower lashes), v3e 512 fallback
            // 6d2n-r2 (Diego): in 6d2n the SetTexture below sat INSIDE the // comment above, so _BaseMap stayed Unity's default white (RGB 1, A 1):
            //   alpha 1 everywhere -> clip/A2C kept every texel -> whole lash/brow card quads drew bright white (Colin 6d2n blocker 2). Bound for real now.
            if (lt != null) mLash.SetTexture("_BaseMap", lt);
            // 6d2n5 BROW: the atlas imported bilinear (filterMode 1), mipBias 0 -> hard mip steps; the far, foreshortened brow sat on a coarse mip. Trilinear + bias (runtime, no rebuild to tune).
            if (lt != null && S5("BROW")) { lt.filterMode = FilterMode.Trilinear; lt.mipMapBias = Env6n3F("SKIVIEW_SKIN6N5_BROW_BIAS", -0.75f, -2f, 0f);   /* Holly v4f: -0.75 (importer sets the same) */ lt.anisoLevel = (int)Env6n3F("SKIVIEW_SKIN6N5_BROW_ANISO", 8f, 1f, 16f); }
            Color lashTint = LashTint6n2(lt != null);
            mLash.SetColor("_BaseColor", lashTint); mLash.SetFloat("_Metallic", 0f); mLash.SetFloat("_Smoothness", 0.25f);
            Debug.Log($"[SkiView] 6d2n-r2 lash tex={(lt != null ? lt.name + " " + lt.width + "x" + lt.height : "MISSING (fallback: dark-brown tint, alpha 1 -> cards opaque; import Holly v4 lash atlas)")} _BaseColor=({lashTint.r:0.00},{lashTint.g:0.00},{lashTint.b:0.00}) (SKIVIEW_LASHTINT)");
            mLash.SetFloat("_AlphaClip", 1f); mLash.SetFloat("_Cutoff", 0.30f); /* 6d2n7 Holly v4h: 0.35 -> 0.30 */ mLash.EnableKeyword("_ALPHATEST_ON"); mLash.SetFloat("_Cull", 0f); mLash.doubleSidedGI = true; mLash.renderQueue = 2450;
            mLash.SetShaderPassEnabled("ShadowCaster", false);   // cast shadows OFF for the lash/brow submesh only (it shares the head renderer)
            // 6d2k Holly v3b: matte lashes/brows. 6d2m Holly v3e: the two 6d2k lash keyword lines (_SPECULARHIGHLIGHTS_OFF/_ENVIRONMENTREFLECTIONS_OFF) are DELETED; that runtime-only variant with _ALPHATEST_ON is stripped from the player, so clip never ran
            mLash.SetFloat("_Smoothness", 0.15f);
            // 6d2l Holly v3c: plain alpha-test on ALL platforms. With A2C on and a non-MSAA target (framedump RT, post-FX intermediates) URP skips clip()
            // and the lash/brow card quads draw opaque (6d2k black bands). The 6d2k desktop-MSAA a2c branch is removed.
            // 6d2n Colin 05: desktop A2C back on, paired with the MSAA (aa 4) framedump RT; phones / WebGL stay cutout (Holly 2.3).
            bool desktop = !Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer;
            if (mLash.HasProperty("_AlphaToMask")) mLash.SetFloat("_AlphaToMask", desktop ? 1f : 0f);
            { float lc; if (float.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_LASHCUTOFF") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lc) && lc > 0f && lc < 1f) { mLash.SetFloat("_Cutoff", lc); Debug.Log("[SkiView] 6d2m lash _Cutoff override " + lc.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " (SKIVIEW_LASHCUTOFF, clip proof)"); } }
            // 6d2n5 BROW cutoff (Holly v4f 2): default 0.35; SKIVIEW_SKIN6N5_BROW_CUTOFF=fallback -> 0.28; a number is used but never below the 0.25 floor.
            if (S5("BROW"))
            {
                var cr = (System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N5_BROW_CUTOFF") ?? "").Trim().ToLowerInvariant(); float cv;
                if (cr == "fallback") mLash.SetFloat("_Cutoff", 0.28f);
                else if (float.TryParse(cr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cv) && cv > 0f && cv < 1f) mLash.SetFloat("_Cutoff", cv);
                if (mLash.GetFloat("_Cutoff") < 0.25f) mLash.SetFloat("_Cutoff", 0.25f);
            }
            // 6d2n7 Holly v4h: brow bands average 0.20-0.26 alpha, so BROW_CUTOFF must be <= 0.30 (was <= 0.35). Cap every source (default, SKIVIEW_LASHCUTOFF,
            // SKIVIEW_SKIN6N5_BROW_CUTOFF) at SKIVIEW_SKIN6N7_BROW_CUTOFF_MAX (default 0.30, clamped 0.25..0.30); =0 disables the cap. Floor 0.25 unchanged. Logged.
            {
                var bm = (System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N7_BROW_CUTOFF_MAX") ?? "").Trim(); float before = mLash.GetFloat("_Cutoff"); bool capOn = bm != "0"; float cap = 0.30f, cx;
                if (capOn && float.TryParse(bm, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cx)) cap = Mathf.Clamp(cx, 0.25f, 0.30f);
                if (capOn && before > cap) mLash.SetFloat("_Cutoff", cap);
                Debug.Log($"[SkiView] 6d2n7 brow cutoff cap={(capOn ? cap.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "OFF")} before={before:0.00} after={mLash.GetFloat("_Cutoff"):0.00} (Holly v4h LashBrow 9ba2f974, bands 0.20-0.26; SKIVIEW_SKIN6N7_BROW_CUTOFF_MAX=<0.25..0.30>|0)");
            }
            mLashMat211 = mLash;
            { var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
              Debug.Log($"[SkiView] 6d2n5 brow BROW={(S5("BROW") ? 1 : 0)} savedMat={(mLashSaved != null ? mLashSaved.name : "none (runtime Lit)")} _AlphaToMask={(mLash.HasProperty("_AlphaToMask") ? mLash.GetFloat("_AlphaToMask") : -1f):0} _Cutoff={mLash.GetFloat("_Cutoff"):0.00} _ALPHATEST_ON={mLash.IsKeywordEnabled("_ALPHATEST_ON")} tex={(lt != null ? lt.name + " filter=" + lt.filterMode + " bias=" + lt.mipMapBias.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " aniso=" + lt.anisoLevel + " fmt=" + lt.graphicsFormat : "MISSING")} urpMSAA={(urp != null ? urp.msaaSampleCount : -1)} (SKIVIEW_SKIN6N5_BROW / _BIAS / _ANISO / _CUTOFF=fallback|<0.25..1>, floor 0.25)"); }
            Vest6n5Sampling(); Tex16Log6n5();   // 6d2n5 VEST (runtime trilinear + aniso) and the 16-bit import proof (format as loaded in the player)
            mHairA2C6n.Clear(); mHairA2C6n.Add(mLash);   // 6d2n: A2C set (lash/brow + hair cards) gated by the target's MSAA
            Debug.Log($"[SkiView] 6d2m osprey v3e mats (lash spec/env keywords removed): lash _AlphaToMask {(mLash.HasProperty("_AlphaToMask") ? mLash.GetFloat("_AlphaToMask") : -1f):0} _Cutoff {mLash.GetFloat("_Cutoff"):0.00} _ALPHATEST_ON {mLash.IsKeywordEnabled("_ALPHATEST_ON")} cull {mLash.GetFloat("_Cull"):0} queue {mLash.renderQueue} smooth {mLash.GetFloat("_Smoothness"):0.00} metal {mLash.GetFloat("_Metallic"):0} spec OFF env OFF shadow {mLash.GetShaderPassEnabled("ShadowCaster")}; skin _Wetness {OSPREY_WET_6K:0.00} (hasProp {mSkin.HasProperty("_Wetness")})");
            // hair: the live Hair125 materials (cap URP Lit, cards Aniso)
            Material mCapH = null, mCardsH = null;
            if (hair125 != null) foreach (var r in hair125.GetComponentsInChildren<Renderer>(true)) { if (r.name.Contains("Cards")) { if (mCardsH == null) mCardsH = r.sharedMaterial; } else if (r.name.Contains("Cap")) { if (mCapH == null) mCapH = r.sharedMaterial; } }
            mhHead211 = Spawn("OSPREY211/SkiView_HeadMH_OSPREY_InGameOnly", root, bones, _ => null);
            // 6d2m Holly v3e: OSPREY-only cap material (copy of the live Hair125 cap, chroma x0.35 atlas); the shared Hair125 cap is untouched
            Material mCapO = mCapH; if (mCapH != null) { mCapO = new Material(mCapH) { name = "M_OSPREY_HairCap" }; var ct = Resources.Load<Texture2D>("OSPREY211/T_OSPREY_HairCap_BaseColor_1k"); if (ct != null) mCapO.SetTexture("_BaseMap", ct); Debug.Log("[SkiView] 6d2m osprey cap M_OSPREY_HairCap from " + mCapH.name + " tex " + (ct != null ? ct.name : "MISSING")); }
            mCapO = Cap6nAniso(mCapO, mCardsH); mCardsH = HairCards6n(mCardsH);   // 6d2n Holly 3.3/3.4 (default ON; SKIVIEW_HAIR6N=0 off): OSPREY-only copies, shared Hair125 untouched
            mhHair211 = Spawn("OSPREY211/SkiView_HeadHair_OSPREYcrop_InGameOnly", root, bones, r => r.name.Contains("Cards") ? mCardsH : mCapO);
            if (mhHead211 == null || mhHair211 == null)
            {
                Debug.LogWarning($"[SkiView] 6d2i ospreymh: missing asset head={(mhHead211 != null)} hair={(mhHair211 != null)} -> OSPREY keeps SV_Head/Hair125");
                if (mhHead211 != null) Destroy(mhHead211); if (mhHair211 != null) Destroy(mhHair211); mhHead211 = mhHair211 = null; return;
            }
            foreach (var go in new[] { mhHead211, mhHair211 })
            {
                var fbxLg = go.GetComponent<LODGroup>();   // the FBX importer adds one from the _LODn names; ours is on mhRoot211
                if (fbxLg != null) { fbxLg.SetLODs(System.Array.Empty<LOD>()); fbxLg.enabled = false; Destroy(fbxLg); }
            }
            var l0 = new List<Renderer>(); var l1 = new List<Renderer>(); var l2 = new List<Renderer>();
            int tri0 = 0, tri1 = 0, tri2 = 0;
            foreach (var r in mhHead211.GetComponentsInChildren<Renderer>(true))
            {
                int lod = r.name.Contains("LOD2") ? 2 : r.name.Contains("LOD1") ? 1 : 0;
                var sm = r.sharedMaterials; var nm = new Material[sm.Length];
                // 6d2n Holly v4 README step 4: Cornea / TearLine are checked BEFORE "Eye" (MH slot names contain "Eye"); <= 3 eye draws
                for (int i = 0; i < sm.Length; i++) { string n = sm[i] != null ? sm[i].name : ""; nm[i] = n.Contains("Cornea") ? mCornea : n.Contains("TearLine") ? mTear : n.Contains("Eye") ? mEyes : n.Contains("Lash") ? mLash : mSkin;
                    if (lod > 0 && n.Contains("TearLine")) Debug.LogWarning("[SkiView] 6d2n tear line found on LOD" + lod + " (" + r.name + "); Holly v4 ships it LOD0 only"); }
                r.sharedMaterials = nm;
                if (lod == 0) CorneaSplit6n3(r, mCornea);   // 6d2n3 EYECATCH6N3: cornea-only twin renderer (the only receiver of the catch light)
                r.shadowCastingMode = r.name.Contains("LOD2") ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                (lod == 2 ? l2 : lod == 1 ? l1 : l0).Add(r);
                int t = MeshTris211(r); if (lod == 0) tri0 += t; else if (lod == 1) tri1 += t; else tri2 += t;
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = lod == 0;
            }
            foreach (var r in mhHair211.GetComponentsInChildren<Renderer>(true))
            {
                int lod = r.name.Contains("LOD2") ? 2 : r.name.Contains("LOD1") ? 1 : 0;
                (lod == 2 ? l2 : lod == 1 ? l1 : l0).Add(r);
                if (r.name.Contains("Cards") || r.name.Contains("Wisps") || lod == 2) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r.name.Contains("Wisps")) Debug.Log($"[SkiView] 6d2n3 hair wisps {r.name} lod={lod} tris={MeshTris211(r)} shadows={r.shadowCastingMode} mat={(r.sharedMaterial != null ? r.sharedMaterial.name : "null")} (Holly v4d)");   // log-only proof
                int t = MeshTris211(r); if (lod == 0) tri0 += t; else if (lod == 1) tri1 += t; else tri2 += t;
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = lod == 0;
            }
            mhRoot211 = new GameObject("SkiView_OSPREY_MH211");
            mhRoot211.transform.SetParent(root, false);
            mhHead211.transform.SetParent(mhRoot211.transform, true); mhHair211.transform.SetParent(mhRoot211.transform, true);
            mhL211 = new[] { l0.ToArray(), l1.ToArray(), l2.ToArray() };
            mhRoot211.SetActive(false);
            Debug.Log($"[SkiView] 6d2i ospreymh: spawned head+hair under {mhRoot211.name}; root-LODGroup sets: LOD0 {l0.Count} r / {tri0} tris (face-cam + close chase only, ForceLOD 0), LOD1 {l1.Count} r / {tri1} tris, LOD2 {l2.Count} r / {tri2} tris; skin base={(alb != null)} normal={(nrm != null)} mask={(mask != null)} capMat={(mCapH != null ? mCapH.name : "-")} cardsMat={(mCardsH != null ? mCardsH.name : "-")}");
        }

        [System.NonSerialized] LOD[] mhAppliedLods211;
        void MhApplyRootLods211(LODGroup lg)
        {
            if (lg == null || mhL211 == null) return;
            if (mhAppliedLods211 != null && lg.lodCount == mhAppliedLods211.Length) { lg.SetLODs(mhAppliedLods211); return; }   // re-assert without GetLODs (allocates)
            var lods = lg.GetLODs(); if (lods == null || lods.Length < 3) return;
            bool has = System.Array.IndexOf(lods[0].renderers, mhL211[0].Length > 0 ? mhL211[0][0] : null) >= 0 && System.Math.Abs(lods[1].screenRelativeTransitionHeight - MH_ROOT_LOD_H[1]) < 1e-4f;
            if (has) { mhAppliedLods211 = lods; return; }
            if (rootLodH211 == null) rootLodH211 = new[] { lods[0].screenRelativeTransitionHeight, lods[1].screenRelativeTransitionHeight, lods[2].screenRelativeTransitionHeight };
            var nl = new LOD[3];
            for (int k = 0; k < 3; k++)
            {
                var L = new List<Renderer>(lods[k].renderers);
                for (int j = 0; j < 3; j++) foreach (var r in mhL211[j]) L.Remove(r);
                L.AddRange(mhL211[k]);
                nl[k] = new LOD(MH_ROOT_LOD_H[k], L.ToArray());
            }
            mhAppliedLods211 = nl;
            lg.fadeMode = LODFadeMode.None; lg.SetLODs(nl); lg.RecalculateBounds(); Lod2ShadowsOff6n7("ospreymh apply");
            Debug.Log($"[SkiView] 6d2i root LODGroup (OSPREY MH): LOD0 {nl[0].renderers.Length} r @0.99, LOD1 {nl[1].renderers.Length} r @0.30, LOD2 {nl[2].renderers.Length} r @0.01 (was {rootLodH211[0]:0.00}/{rootLodH211[1]:0.00}/{rootLodH211[2]:0.00})");
        }

        void MhRestoreRootLods211(LODGroup lg)
        {
            if (lg == null || mhL211 == null || rootLodH211 == null) return;
            var lods = lg.GetLODs(); if (lods == null || lods.Length < 3) return;
            var nl = new LOD[3];
            for (int k = 0; k < 3; k++) { var L = new List<Renderer>(lods[k].renderers); for (int j = 0; j < 3; j++) foreach (var r in mhL211[j]) L.Remove(r); nl[k] = new LOD(rootLodH211[k], L.ToArray()); }
            mhAppliedLods211 = null;
            lg.SetLODs(nl); lg.RecalculateBounds(); Lod2ShadowsOff6n7("ospreymh restore");
        }

        static int MeshTris211(Renderer r)
        {
            Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : (r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null);
            if (m == null) return 0;
            long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3;
            return (int)n;
        }

        /// <summary>Per frame (next to UpdateGaze211): route OSPREY to MH, force LOD0 only at face-cam / close chase, budget log per camera.</summary>
        void UpdateOspreyMH211()
        {
            if (OspreyMhOn && !mhTried211 && rig != null && SV_HeadTried) EnsureOspreyMH211();
            bool want = OspreyMhActive211;
            var rlg = rig != null && rig.animator != null ? rig.animator.GetComponent<LODGroup>() : null;
            if (want != mhShown211)
            {
                mhShown211 = want;
                if (mhRoot211 != null) mhRoot211.SetActive(want);
                if (want) MhApplyRootLods211(rlg); else MhRestoreRootLods211(rlg);
                Body6n(want);   // 6d2n OSPREYBODY6N
                SkiView.SkiTierLookApplier.OnSkierRebuilt(skier);   // r12 tier applier: re-run after the OSPREY body swap (Karthik 10:41 PM hook ruling)
                if (!want) { foreach (var r in mhOffR211) if (r != null) r.enabled = true; mhOffR211.Clear(); SetHair125(jumpMode); }
                Debug.Log($"[SkiView] 6d2i ospreymh {(want ? "SHOW (SV_Head + Hair125 renderers off incl. SV_Head eyes/lids; MH in the root LODGroup at 0.99/0.30/0.01)" : "HIDE (SV_Head + Hair125 restored, root LODGroup restored)")} athlete={AthleteIdx}");
            }
            if (want)
            {
                SkiViewGcTrace.Begin("SkiView.Cam.Mode.Osprey.Hide");
                HideMhLegacyRends211(faceMale125, ref mhFaceMaleR211, ref mhFaceMaleOwner211);
                HideMhLegacyRends211(faceFemale125, ref mhFaceFemaleR211, ref mhFaceFemaleOwner211);
                HideMhLegacyRends211(hair125, ref mhHairR211, ref mhHairOwner211);
                SkiViewGcTrace.End("SkiView.Cam.Mode.Osprey.Hide");
                SkiViewGcTrace.Begin("SkiView.Cam.Mode.Osprey.LodRefresh");
                if (Time.unscaledTime >= mhLodCheck211) { mhLodCheck211 = Time.unscaledTime + 0.5f; MhApplyRootLods211(rlg); Body6n(true); }   // 6d2n: re-bind if a retarget rebuilt the body mats   // re-apply if a later SetLODs (V5 bind / gear) dropped the MH sets
                SkiViewGcTrace.End("SkiView.Cam.Mode.Osprey.LodRefresh");
            }
            int f = ForceLod211 >= 0 ? ForceLod211 : want ? ((camMode == CamMode.FaceCloseUp || (camMode == CamMode.CloseChase && HeroCloseChase6n())) ? 0 : -1) : -9;   // 6d2n HEROLOD6N: close chase is hero only when the camera is really close
            if (f != -9 && ForceLod211 < 0 && want && MhLodPrewarm211 && mhPrewarmFrames211 < 6) { f = mhPrewarmFrames211 < 3 ? 0 : 1; mhPrewarmFrames211++; if (mhPrewarmFrames211 == 6) Debug.Log("[SkiView] mhlodprewarm211 done (LOD0 x3, LOD1 x3)"); }   // 6d2n7 QUITCRASH proposal (default ON)
            if (f != -9) f = QuitFix6n7Warm(f, want);   // 6d2n7 QUITFIX candidate (default 0 = no-op)
            if (rlg != null && LodLog6n7) LodLog6n7Tick(rlg, f);   // 6d2n7 LODLOG (log only, default OFF)
            if (rlg != null && f != -9)
            {
                if (camMode == CamMode.FaceCloseUp && ForceLod211 < 0) f = 0;
                // Rank #3 (RANK3-POLICY.md 9be051b9): clamp ForceLOD so it is never finer than the tier start,
                // including on the face cam. Unity maximumLODLevel 1 skips LOD0, 2 skips LOD0 and LOD1.
                // f < 0 (automatic / skip) is not clamped. SKIVIEW_FORCELOD211 diag pins are also clamped.
                if (f >= 0 && mh12Shown < 0) f = Mathf.Max(f, QualitySettings.maximumLODLevel);   // r12-mhheads: when an MH head is shown, do not raise ForceLOD to rank3 maximumLODLevel (Phone-L would become 2, Phone-M 1). OSPREY-only path still clamped.
                rlg.ForceLOD(f);
                if (f != mhForced211) { mhForced211 = f; Debug.Log($"[SkiView] 6d2i root LODGroup ForceLOD({f}) cam={camMode} mh={(want ? 1 : 0)}"); }
            }
            else if (f == -9 && mhForced211 != -2 && rlg != null) { if (camMode != CamMode.FaceCloseUp) rlg.ForceLOD(-1); mhForced211 = -2; }
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Osprey.Catch");
            LashMsaaLog211();
            EyeCatch6n3Update(want);   // 6d2n3
            LashA2CScreen6n();   // 6d2n
            SkiViewGcTrace.End("SkiView.Cam.Mode.Osprey.Catch");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Osprey.Skin");
            SkinState6n7Log();   // 6d2n7
            SkiViewGcTrace.End("SkiView.Cam.Mode.Osprey.Skin");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Osprey.Budget");
            BudgetLog211();
            SkiViewGcTrace.End("SkiView.Cam.Mode.Osprey.Budget");
        }

        // 6d2l Holly v3c APPLY 2: the face camera's REAL MSAA (allowMSAA + its target's antiAliasing; screen = URP asset msaaSampleCount), logged on each camera-mode change.
        [System.NonSerialized] Material mLashMat211; [System.NonSerialized] int lashMsaaCam211 = -1;
        [System.NonSerialized] int lashMsaaFd6n2 = int.MinValue;   // 6d2n-r2: last framedump RT aa logged (-1 = RT not created yet)
        void LashMsaaLog211()
        {
            // 6d2n-r2: also re-log once when the framedump RT appears. In 6d2n this line fired on the first SHOW frame, ~180 log lines BEFORE
            //   FrameDump211 created fdRt211 (aa=4), so it printed "framedump RT aa=0" next to a real aa=4 dump (Colin blocker 2, log only).
            int fdAA = FdRtAA6n();
            if (mLashMat211 == null || cam == null || !mhShown211 || ((int)camMode == lashMsaaCam211 && fdAA == lashMsaaFd6n2)) return;
            lashMsaaCam211 = (int)camMode; lashMsaaFd6n2 = fdAA;
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            int tgt = cam.targetTexture != null ? cam.targetTexture.antiAliasing : (urp != null ? urp.msaaSampleCount : QualitySettings.antiAliasing);
            Debug.Log($"[SkiView] 6d2l lash msaa cam={camMode} allowMSAA={cam.allowMSAA} target={(cam.targetTexture != null ? cam.targetTexture.name : "screen")} antiAliasing={tgt} effMSAA={(cam.allowMSAA ? tgt : 1)} qs.aa={QualitySettings.antiAliasing} lash _AlphaToMask={(mLashMat211.HasProperty("_AlphaToMask") ? mLashMat211.GetFloat("_AlphaToMask") : -1f):0} _Cutoff={mLashMat211.GetFloat("_Cutoff"):0.00} (framedump RT aa={(fdAA == -1 ? "pending (RT not created yet)" : fdAA == -2 ? "n/a (release)" : fdAA.ToString())})");
        }

        // ======================= 6d2n (Diego, Nov 27 2026; Justin 6d2m macro brief + Holly 6d2n asks) =======================
        // Every look change below is opt-in per material (shader toggles default 0); code fixes have SKIVIEW_*6N=0 off switches.
        static int a2cEnvOff6n = -1, skinStateEnvOff6n7 = -1, bodyEnvOff6n = -1;
        static bool Env6nOff(string n) => System.Environment.GetEnvironmentVariable(n) == "0";
        static bool Env6nOn(string n) => System.Environment.GetEnvironmentVariable(n) == "1";
        static int heroLod6nOff = -1;
        static bool HeroLod6nOff { get { if (heroLod6nOff < 0) heroLod6nOff = Env6nOff("SKIVIEW_HEROLOD6N") ? 1 : 0; return heroLod6nOff == 1; } }
        static int eyeCatch6n3Off = -1;
        static bool EyeCatch6n3Off { get { if (eyeCatch6n3Off < 0) eyeCatch6n3Off = Env6nOff("SKIVIEW_EYECATCH6N3") ? 1 : 0; return eyeCatch6n3Off == 1; } }
        static float eyeCatchUp6n3 = float.NaN, eyeCatchSide6n3 = float.NaN, eyeCatchAim6n3 = float.NaN, eyeCatchI6n3 = float.NaN;
        static int eyeCatchS5Catch = -1;
        static bool A2CEnvOff6n { get { if (a2cEnvOff6n < 0) a2cEnvOff6n = Env6nOff("SKIVIEW_A2C6N") ? 1 : 0; return a2cEnvOff6n == 1; } }
        static bool SkinStateEnvOff6n7 { get { if (skinStateEnvOff6n7 < 0) skinStateEnvOff6n7 = Env6nOff("SKIVIEW_SKIN6N7_SKINSTATE") ? 1 : 0; return skinStateEnvOff6n7 == 1; } }
        static bool BodyEnvOff6n { get { if (bodyEnvOff6n < 0) bodyEnvOff6n = Env6nOff("SKIVIEW_OSPREYBODY6N") ? 1 : 0; return bodyEnvOff6n == 1; } }
        [System.NonSerialized] readonly List<Material> mHairA2C6n = new List<Material>();
        [System.NonSerialized] int a2cScreen6n = -1;
        // Safety net on top of Colin 05 (desktop A2C 1 + aa 4 dump RT): A2C stays on only while the SCREEN path really has MSAA (allowMSAA x URP msaa),
        //   so a desktop quality tier with MSAA off cannot bring back the 6d2k opaque lash bands; also covers the OSPREY hair-card copy. Off: SKIVIEW_A2C6N=0.
        int EffMsaa6n(Camera c)
        {
            if (c == null || !c.allowMSAA) return 1;
            if (c.targetTexture != null) return c.targetTexture.antiAliasing;
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            return urp != null ? urp.msaaSampleCount : QualitySettings.antiAliasing;
        }
        void SetA2C6n(bool on)
        {
            foreach (var m in mHairA2C6n) if (m != null && m.HasProperty(ID_AlphaToMask)) m.SetFloat(ID_AlphaToMask, on ? 1f : 0f);
        }
        void LashA2CScreen6n()
        {
            if (mHairA2C6n.Count == 0) return;
            bool desktop = !Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer;   // Colin 05 / Holly 2.3: phones + WebGL stay cutout
            int on = desktop && !A2CEnvOff6n && EffMsaa6n(cam) > 1 ? 1 : 0;
            if (on == a2cScreen6n) return; a2cScreen6n = on; SetA2C6n(on == 1);
            if (SkiViewGame.DiagLog) Debug.Log($"[SkiView] 6d2n a2c screen={(on == 1 ? "ON" : "OFF")} effMSAA={EffMsaa6n(cam)} mats={mHairA2C6n.Count} (lash/brow + hair cards; SKIVIEW_A2C6N)");
        }

        // ======================= 6d2n3 EYECATCH6N3 (Diego, Nov 27 2026; Holly v4c README 3; Justin 644bb2f9: 211 gate = LDR Neutral, so this lives in OUR scripts) =======================
        // Why 0 px > 180 in 6d2n2: the sun is 170.6 deg from the face-cam view (half-vector 85 deg off the view -> highlight on the hidden cornea rim), the env
        //   reflection at the apex mirrors the dark lake at F0 0.04, and smoothness 0.98 makes any light hit sub-pixel. Fix = cornea 0.76 + a skier-only
        //   directional catch light 20 deg above / 10 deg beside the face cam, on only at FaceCloseUp and hero CloseChase (LOD0).
        // Isolation (no flattening): the cornea is a submesh of the head SMR, so a light on the head renderer would also light the sclera / iris / lashes
        //   (URP Lit) -- est. sclera ~150 -> ~228 sRGB at 0.7. HumanSkin has no additional-light loop, so face SKIN is never touched either way. We add a
        //   cornea-only twin SkinnedMeshRenderer (same shared mesh + bones; every non-cornea slot = a material with all passes disabled) carrying rendering
        //   layer bit 6; the head SMR's cornea slot is blanked while the twin is on. The catch light's renderingLayers = bit 6 ONLY (URP PC asset: light
        //   layers ON, Forward+), so nothing else in the scene receives it. Bit 6 is unused (store: no renderingLayerMask code; Colin's rim/chest use bit 7).
        //   Holly's offer to split the cornea into its own renderer would make the twin unnecessary (then it simply tags that renderer).
        // Switches (all logged): SKIVIEW_EYECATCH6N3=0 -> exact 6d2n2 eyes (0.98, no light, no twin). _I (0.7), _UP (20), _SIDE (-10) deg, _DIFF (cornea
        //   diffuse x 0.30 on the twin, so the light adds spec, not an iris haze), SKIVIEW_CORNEA6N3_SMOOTH (0.76), SKIVIEW_EYECATCH6N3_SPLIT=0 -> light the
        //   whole head SMR instead (A/B only: sclera/lash lift expected).
        public const float CORNEA6N3_SMOOTH = 0.76f;
        const int EYECATCH6N3_BIT = 6;
        static bool EyeCatch6n3On => !EyeCatch6n3Off;
        static float Env6n3F(string n, float def, float lo, float hi) { float v; return float.TryParse(System.Environment.GetEnvironmentVariable(n) ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= lo && v <= hi ? v : def; }
        [System.NonSerialized] Light eyeCatch6n3; [System.NonSerialized] int eyeCatchState6n3 = -1; [System.NonSerialized] bool eyeCatchHooked6n3;
        [System.NonSerialized] readonly List<SkinnedMeshRenderer> corneaTwin6n3 = new List<SkinnedMeshRenderer>();
        static bool rank3CorneaSkipLogged6n3;
        [System.NonSerialized] readonly List<KeyValuePair<Renderer, int[]>> corneaSrc6n3 = new List<KeyValuePair<Renderer, int[]>>();
        [System.NonSerialized] Material corneaOn6n3, corneaHole6n3; [System.NonSerialized] int corneaSlots6n3;
        static readonly string[] AllPasses6n3 = { "UniversalForward", "UniversalForwardOnly", "SRPDefaultUnlit", "DepthOnly", "DepthNormals", "DepthNormalsOnly", "ShadowCaster", "MotionVectors", "UniversalGBuffer", "Meta", "Universal2D" };

        void CorneaSplit6n3(Renderer r, Material mCornea)
        {
            if (!EyeCatch6n3On || mCornea == null) return;
            // Rank #3 rule: cornea twin ON on PC, OFF on phone and WebGL.
            // Return before corneaSrc6n3.Add so EyeCatch6n3Update never creates the catch light
            // (it returns when corneaSrc6n3.Count == 0). Same desktop test as A2C at line 97.
            // PC Low/Med still allow LOD0 (proposed LOD1 start is not the default), so the twin
            // still spawns on every PC preset at the lod==0 call site. SKIVIEW_EYECATCH6N3 unchanged.
            bool rank3Pc = !Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer;
            if (!rank3Pc)
            {
                if (!rank3CorneaSkipLogged6n3)
                {
                    rank3CorneaSkipLogged6n3 = true;
                    Debug.Log("[SkiView] rank3 cornea twin skipped (phone/WebGL; twin PC only)");
                }
                return;
            }
            var s = r as SkinnedMeshRenderer; if (s == null || s.sharedMesh == null) return;
            var sm = s.sharedMaterials; var idx = new List<int>();
            for (int i = 0; i < sm.Length && i < s.sharedMesh.subMeshCount; i++) if (sm[i] == mCornea) idx.Add(i);
            if (idx.Count == 0) return;
            corneaSrc6n3.Add(new KeyValuePair<Renderer, int[]>(r, idx.ToArray())); corneaSlots6n3 += idx.Count; corneaBase6n3 = mCornea;
            if (Env6nOff("SKIVIEW_EYECATCH6N3_SPLIT")) return;   // A/B: no twin, the light goes on the head SMR itself
            if (corneaHole6n3 == null)
            {
                corneaHole6n3 = new Material(mCornea) { name = "M_OSPREY_Cornea6n3_Hole" };
                foreach (var pn in AllPasses6n3) corneaHole6n3.SetShaderPassEnabled(pn, false);   // draws nothing in any pass
                corneaOn6n3 = new Material(mCornea) { name = "M_OSPREY_Cornea6n3" };
                float k = Env6n3F("SKIVIEW_EYECATCH6N3_DIFF", 0.30f, 0f, 1f); var bc = corneaOn6n3.GetColor("_BaseColor");
                corneaOn6n3.SetColor("_BaseColor", new Color(bc.r * k, bc.g * k, bc.b * k, bc.a));   // premultiplied: alpha (0.08 haze/occlusion) kept, the lit diffuse scaled
            }
            var go = new GameObject(r.name + "_Cornea6n3") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(r.transform.parent, false); go.transform.localPosition = r.transform.localPosition; go.transform.localRotation = r.transform.localRotation; go.transform.localScale = r.transform.localScale;
            go.layer = r.gameObject.layer;
            var t = go.AddComponent<SkinnedMeshRenderer>();
            t.sharedMesh = s.sharedMesh; t.bones = s.bones; t.rootBone = s.rootBone; t.localBounds = s.localBounds; t.updateWhenOffscreen = true; t.quality = s.quality;
            var tm = new Material[sm.Length]; for (int i = 0; i < tm.Length; i++) tm[i] = corneaHole6n3; foreach (var i in idx) tm[i] = corneaOn6n3;
            t.sharedMaterials = tm;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; t.receiveShadows = s.receiveShadows;
            t.lightProbeUsage = s.lightProbeUsage; t.reflectionProbeUsage = s.reflectionProbeUsage; t.probeAnchor = s.probeAnchor;
            t.renderingLayerMask = s.renderingLayerMask | (1u << EYECATCH6N3_BIT);
            t.enabled = false;   // EyeCatch6n3Update turns it on (and blanks the head SMR's cornea slots) only while the catch light is on
            corneaTwin6n3.Add(t);
        }

        void SetCorneaTwin6n3(bool on)
        {
            bool split = corneaTwin6n3.Count > 0;
            foreach (var t in corneaTwin6n3) if (t != null) t.enabled = on;
            foreach (var kv in corneaSrc6n3)
            {
                var r = kv.Key; if (r == null) continue;
                if (split)
                {
                    var sm = r.sharedMaterials; bool ch = false;
                    foreach (var i in kv.Value) { var want = on ? corneaHole6n3 : corneaBase6n3; if (want != null && sm[i] != want) { sm[i] = want; ch = true; } }
                    if (ch) r.sharedMaterials = sm;
                }
                else r.renderingLayerMask = on ? (r.renderingLayerMask | (1u << EYECATCH6N3_BIT)) : (r.renderingLayerMask & ~(1u << EYECATCH6N3_BIT));
            }
        }
        [System.NonSerialized] Material corneaBase6n3;   // the head SMR's own M_OSPREY_Cornea instance (restored when the twin is off)

        void EyeCatch6n3Update(bool shown)
        {
            if (!EyeCatch6n3On || corneaSrc6n3.Count == 0) return;
            if (eyeCatch6n3 == null)
            {
                var go = new GameObject("SkierEyeCatch6n3") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                eyeCatch6n3 = go.AddComponent<Light>();
                eyeCatch6n3.type = LightType.Directional; eyeCatch6n3.shadows = LightShadows.None;
                eyeCatch6n3.color = new Color(1f, 0.97f, 0.93f); eyeCatch6n3.intensity = Catch6n5I;   // 6d2n5: SKIVIEW_SKIN6N5_CATCH_I (0.70) when S5_CATCH, else SKIVIEW_EYECATCH6N3_I
                eyeCatch6n3.renderingLayerMask = 1 << EYECATCH6N3_BIT;
                var ad = go.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
                if (ad == null) ad = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
                ad.renderingLayers = 1u << EYECATCH6N3_BIT;
                eyeCatch6n3.enabled = false;
                if (!eyeCatchHooked6n3) { eyeCatchHooked6n3 = true; UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += EyeCatchAim6n3; }
                var sun = RenderSettings.sun;
                Debug.Log($"[SkiView] 6d2n3 eyecatch light created I={eyeCatch6n3.intensity:0.00} up={Env6n3F("SKIVIEW_EYECATCH6N3_UP", 20f, -60f, 60f):0} side={Catch6n5Side:0.0} (base {Env6n3F("SKIVIEW_EYECATCH6N3_SIDE", -10f, -60f, 60f):0} + 6d2n5 aimLeft {Catch6n5Aim:0.0}; source {Mathf.Abs(Catch6n5Side):0.0} deg camera-{(Catch6n5Side < 0f ? "right" : "left")}) lightLayers={eyeCatch6n3.renderingLayerMask} urpLayers={ad.renderingLayers} bit={EYECATCH6N3_BIT} corneaSlots={corneaSlots6n3} twins={corneaTwin6n3.Count} split={(corneaTwin6n3.Count > 0 ? 1 : 0)} diff={Env6n3F("SKIVIEW_EYECATCH6N3_DIFF", 0.30f, 0f, 1f):0.00} RenderSettings.sun={(sun != null ? sun.name + " I=" + sun.intensity.ToString("0.00") : "null (URP main light = brightest directional; catch is dimmer)")}");
            }
            bool on = shown && mhShown211 && (camMode == CamMode.FaceCloseUp || (camMode == CamMode.CloseChase && HeroCloseChase6n()));
            int st = on ? 1 : 0;
            if (st == eyeCatchState6n3) return;
            eyeCatchState6n3 = st; eyeCatch6n3.enabled = on; SetCorneaTwin6n3(on);
            if (on && cam != null) AimEyeCatch6n3(cam);
            Debug.Log($"[SkiView] 6d2n3 eyecatch {(on ? "ON" : "OFF")} cam={camMode} I={eyeCatch6n3.intensity:0.00} cornea smooth={(corneaBase6n3 != null && corneaBase6n3.HasProperty("_Smoothness") ? corneaBase6n3.GetFloat("_Smoothness") : -1f):0.00} twin={(corneaTwin6n3.Count > 0 ? "on" : "none (whole head SMR lit)")} (SKIVIEW_EYECATCH6N3)");
        }
        void EyeCatchAim6n3(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
        {
            if (this == null || eyeCatch6n3 == null || !eyeCatch6n3.enabled || c == null || c.cameraType != CameraType.Game) return;
            if (cam != null && c != cam && c.transform.position != cam.transform.position) return;   // only the game/face cam (or a dump cam sharing its pose)
            AimEyeCatch6n3(c);
        }
        void AimEyeCatch6n3(Camera c)
        {
            var ct = c.transform;
            // 6d2n5 CATCH: side = base -10 + SKIVIEW_SKIN6N5_CATCH_AIM (+5) -> -5. Negative side turns d toward camera-left, i.e. the light comes FROM camera-right;
            //   +aim moves the source toward camera-left, onto the axis the far (skier-left) cornea faces. Set _CATCH_AIM=-5 for the opposite.
            var d = Quaternion.AngleAxis(Catch6n5Side, ct.up) * Quaternion.AngleAxis(Catch6n5Up, ct.right) * ct.forward;
            eyeCatch6n3.transform.rotation = Quaternion.LookRotation(d, ct.up);   // light travels along d: from just above / beside the camera onto the face
        }

        // HEROLOD6N: 6d2m forced LOD0 for EVERY CloseChase frame, and Colin's tower/rear/wide capture cams are CloseChase with a moved camera
        //   (-framedump-cam close), so the tower cam logged ForceLOD(0) 56,641 tris. Hero now = face cam, or close chase with the camera within
        //   HERO6N_DIST of the head (gameplay chase sits ~2.4 m; tower/wide/boat are far). Off: SKIVIEW_HEROLOD6N=0 (6d2m rule).
        const float HERO6N_DIST = 4.0f; [System.NonSerialized] float heroDist6n = -1f;
        bool HeroCloseChase6n()
        {
            if (HeroLod6nOff) return true;
            var c = cam != null ? cam : Camera.main;
            var h = RigBone(HumanBodyBones.Head);
            if (h == null && rig != null && rig.animator != null) h = rig.animator.GetBoneTransform(HumanBodyBones.Head);
            if (c == null || h == null) return true;
            heroDist6n = Vector3.Distance(c.transform.position, h.position);
            return heroDist6n <= HERO6N_DIST;
        }

        // SKIN6N (Holly 6d2n 1.5; Colin SkinUnify6d2n honours it via _N6SSS + SkiViewGame.Skin6nWet, see SkiViewGame.SkinUnify6d2n.cs): OSPREY head (and, via Skin6nBody, the body once her unified maps land) opt in to the _N6 skin terms and
        //   ONE wetness for head + body (0.40 vs 0.80 today -> baseline 0.60, Karthik GO; SKIVIEW_SKIN6N_WET overrides). Default ON (Karthik 2:41 PM CT); SKIVIEW_SKIN6N=0 = 6d2m.
        // ======================= 6d2n5 (Diego, Nov 27 2026; Justin 6d2n4 verdict 9c7593c6). Master SKIVIEW_SKIN6N5=0 -> exact 6d2n4 runtime. Each sub-switch =0 off, logged. =======================
        static bool Skin6n5On => !Env6nOff("SKIVIEW_SKIN6N5");
        static bool S5(string sub) => Skin6n5On && !Env6nOff("SKIVIEW_SKIN6N5_" + sub);
        static bool S5Catch { get { if (eyeCatchS5Catch < 0) eyeCatchS5Catch = S5("CATCH") ? 1 : 0; return eyeCatchS5Catch == 1; } }
        static int Skin6n5Debug { get { var v = (System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N5_DEBUG") ?? "").Trim().ToLowerInvariant(); return !Skin6n5On ? 0 : (v == "sheen" || v == "1") ? 1 : (v == "normal" || v == "2") ? 2 : (v == "nmap" || v == "3") ? 3 : 0; } }
        static string Skin6n5DebugName => Skin6n5Debug == 1 ? "sheen" : Skin6n5Debug == 2 ? "normal" : Skin6n5Debug == 3 ? "nmap" : "off";
        static float Catch6n5I { get { if (float.IsNaN(eyeCatchI6n3)) eyeCatchI6n3 = S5Catch ? Env6n3F("SKIVIEW_SKIN6N5_CATCH_I", 0.70f, 0f, 4f) : Env6n3F("SKIVIEW_EYECATCH6N3_I", 0.7f, 0f, 4f); return eyeCatchI6n3; } }
        static float Catch6n5Aim { get { if (float.IsNaN(eyeCatchAim6n3)) eyeCatchAim6n3 = S5Catch ? Env6n3F("SKIVIEW_SKIN6N5_CATCH_AIM", 5f, -30f, 30f) : 0f; return eyeCatchAim6n3; } }   // + = light SOURCE moves toward camera-left
        static float Catch6n5Side { get { if (float.IsNaN(eyeCatchSide6n3)) eyeCatchSide6n3 = Env6n3F("SKIVIEW_EYECATCH6N3_SIDE", -10f, -60f, 60f) + Catch6n5Aim; return eyeCatchSide6n3; } }
        static float Catch6n5Up { get { if (float.IsNaN(eyeCatchUp6n3)) eyeCatchUp6n3 = Env6n3F("SKIVIEW_EYECATCH6N3_UP", 20f, -60f, 60f); return eyeCatchUp6n3; } }
        static string Skin6n5SwitchTxt => $"SKIN6N5={(Skin6n5On ? 1 : 0)} S5_SHEEN={(S5("SHEEN") ? 1 : 0)} S5_DROP={(S5("DROP") ? 1 : 0)} S5_DEBUG={Skin6n5DebugName} S5_BROW={(S5("BROW") ? 1 : 0)} S5_VEST={(S5("VEST") ? 1 : 0)} S5_CATCH={(S5("CATCH") ? 1 : 0)} catchAim={Catch6n5Aim:0.0} catchI={Catch6n5I:0.00}";
        static void Vest6n5Sampling()
        {
            if (!S5("VEST")) { Debug.Log("[SkiView] 6d2n5 vest S5_VEST=0 (sampling as imported)"); return; }
            int an = (int)Env6n3F("SKIVIEW_SKIN6N5_VEST_ANISO", 12f, 1f, 16f); var sb = new System.Text.StringBuilder();
            foreach (var n in new[] { "T_125_Vest_BaseColor_2k", "T_125_Vest_Normal_2k", "T_125_Vest_MaskMS_2k" })
            {
                var t = Resources.Load<Texture2D>("Gear125/" + n) ?? Resources.Load<Texture2D>("Gear125/Tex/" + n);   // same cached instance Gear125 BuildPbr125 binds
                if (t == null) { sb.Append(' ').Append(n).Append("=MISSING"); continue; }
                t.filterMode = FilterMode.Trilinear; t.anisoLevel = an;
                sb.Append(' ').Append(n).Append('=').Append(t.filterMode).Append("/aniso").Append(t.anisoLevel);
            }
            Debug.Log($"[SkiView] 6d2n5 vest S5_VEST=1 aniso={an}{sb} quality.aniso={QualitySettings.anisotropicFiltering} (SKIVIEW_SKIN6N5_VEST_ANISO)");
        }
        static void Tex16Log6n5()
        {
            var sb = new System.Text.StringBuilder(); long tot = 0;   // 6d2n5 build: log-only runtime memory per map (Profiler; dev players report, release may read 0)
            foreach (var n in new[] { "T_SkiView_V3skier_Skin_Normal_OSPREY6d2n_2k", "T_SkiView_V3skier_Skin_MaskMS_OSPREY6d2n_2k", "T_OSPREY_Skin_MaskMS_2k" })
            { var t = Resources.Load<Texture2D>("OSPREY211/" + n); long mb = t != null ? UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t) : 0; tot += mb; sb.Append(' ').Append(n).Append('=').Append(t != null ? t.graphicsFormat + "/mips" + t.mipmapCount + "/" + (mb / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "MB" : "MISSING"); }
            Debug.Log("[SkiView] 6d2n5 tex16" + sb + " total=" + (tot / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "MB (expect R16G16B16A16_UNorm or RGBA half; BC7/BC5/DXT = 8-bit bands; set by Diego6d2nImport SKIVIEW_SKIN6N5_IMPORT16)");
        }
        public static bool Skin6nOn => !Env6nOff("SKIVIEW_SKIN6N");   // Karthik 2:41 PM CT: default ON (OSPREY head/body only); =0 off
        // 6d2n-r2: Skin6nWet = the EFFECTIVE unified OSPREY wetness (Justin 6d2n verdict 210478d9): -sv211 wet=dry 0.00 / t0 0.85 / t6 0.35 / wet=<0..1>;
        //   no wet= key -> Skin6nWetBase (0.60, or SKIVIEW_SKIN6N_WET). In 6d2n this getter ignored wet= entirely, so the "skin6n wet=0.60" log line
        //   read the same on all three A/B runs (SkinUnify6d2n only scaled 0.60 by 1 / 0 / 0.30 afterwards).
        public static float Skin6nWet => SkinUnify6d2n.N6Wet();
        static float skin6nWetBaseCached = float.NaN;
        public static float Skin6nWetBase { get { if (!float.IsNaN(skin6nWetBaseCached)) return skin6nWetBaseCached; float v; skin6nWetBaseCached = float.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N_WET") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= 0f && v <= 1f ? v : 0.60f; return skin6nWetBaseCached; } }   // Karthik GO 12:44 PM CT: unified head+body baseline 0.60 when SKIVIEW_SKIN6N=1; SKIVIEW_SKIN6N_WET overrides (fixed-sun wet A/B)
        // 6d2n6 A2 (Justin 6d2n5 verdict A2, Colin NOTE-A2 9:17 PM): body MaskMS R (wet mask) is ~1.0 everywhere (face 0.58) and A (smoothness) 0.71 (face 0.40),
        //   so at the default age 2 / wet 0.60 the arms get 1.7x the face film through the 0.06 coat (Colin: upper arm hi200 112, max 202.7) and dry rough1 0.37 vs face 0.56.
        //   Body: _N6S6=1 -> base smoothness <= 0.38 (face-equivalent), wetness x lerp(1, 0.10, age/6), coat smoothness 0.93 (t0) -> 0.75 (faded), _N6WetSelScale 0.60.
        //   Face: _N6S6=0 (shader path bit-exact 6d2n5). SKIVIEW_SKIN6N6_BODY=0 -> body exact 6d2n5 too. Tunables: _BODY_SMOOTH/_WETTAIL/_FADES/_COATT0/_COATSOFT/_WETSEL.
        static bool body6n6Logged;

        // 6d2n7 SKINSTATE (Justin 6d2n6 verdict item 4): log the body's dry arm smoothness (target 0.35-0.45) and the wet-fade state at startup and on change.
        //   dry arm smoothness = min(mask.a x _Smoothness, _N6S6SmoothMax) (shader line ~159); mask.a is per-texel, so the log gives the cap actually applied
        //   (min(_Smoothness, smoothMax) = upper bound) and flags it against the 0.35-0.45 band. Wet: wetness = _Wetness x lerp(1, wetTail, saturate(age / fadeS)).
        //   Log-only (no material write). SKIVIEW_SKIN6N7_SKINSTATE=0 silences it.
        static readonly List<Material> body6n7Mats = new List<Material>();
        [System.NonSerialized] int skinState6n7 = int.MinValue;
        void SkinState6n7Log()
        {
            if (body6n7Mats.Count == 0 || SkinStateEnvOff6n7) return;
            var m = body6n7Mats[0]; if (m == null) { body6n7Mats.RemoveAt(0); return; }
            float sm = m.HasProperty(ID_Smoothness) ? m.GetFloat(ID_Smoothness) : -1f, cap = m.GetFloat(ID_N6S6SmoothMax), dry = Mathf.Min(sm, cap);
            float wet = m.HasProperty(ID_Wetness) ? m.GetFloat(ID_Wetness) : 0f, age = SkinUnify6d2n.N6WetAge(), fadeS = Mathf.Max(0.1f, m.GetFloat(ID_N6S6FadeS));
            float n6 = m.GetFloat(ID_N6S6);
            float a01 = n6 > 0.5f ? Mathf.Clamp01(age / fadeS) : 0f, fac = Mathf.Lerp(1f, m.GetFloat(ID_N6S6WetTail), a01), eff = wet * fac;
            int phaseK = wet <= 0.001f ? 0 : a01 <= 0.001f ? 1 : a01 < 0.999f ? 2 : 3;
            int key = phaseK ^ (Mathf.RoundToInt(dry * 100f) << 3) ^ (Mathf.RoundToInt(wet * 100f) << 12)
                    ^ (Mathf.RoundToInt(fac * 10f) << 21) ^ (Mathf.RoundToInt(n6) << 26);
            if (key == skinState6n7) return; bool first = skinState6n7 == int.MinValue; skinState6n7 = key;
            if (!DiagLog) return;
            string phase = phaseK == 0 ? "dry" : phaseK == 1 ? "wet-fresh" : phaseK == 2 ? "wet-fading" : "wet-tail";
            string band = dry < 0.35f ? "LOW" : dry > 0.45f ? "HIGH" : "OK";
            Debug.Log($"[SkiView] 6d2n7 skinstate {(first ? "startup" : "change")} mat={m.name} N6S6={n6:0} dryArmSmooth<=min(_Smoothness {sm:0.00}, smoothMax {cap:0.00})={dry:0.00} target 0.35-0.45 {band} | wet phase={phase} _Wetness={wet:0.00} wetKey={SkinUnify6d2n.WetKey} age={age:0.0}s fadeS={fadeS:0.0} fade={a01:0.00} factor={fac:0.00} effWet={eff:0.00} coat={Mathf.Lerp(m.GetFloat(ID_N6S6CoatT0), m.GetFloat(ID_N6S6CoatSoft), a01):0.00} (SKIVIEW_SKIN6N7_SKINSTATE=0 off)");
        }

        // 6d2n7 QUITFIX candidate (Mateo qa60 quitcrash bisect: 0xC0000005 in D3D12Core on quit at the WIDE cam only, since 6d2n3; close cam exits clean; arm switches irrelevant).
        //   Hypothesis: at the wide cam the hero never leaves LOD2, so OSPREY LOD0/LOD1 renderers (and the cornea twin) are never drawn; their GPU resources are released
        //   in native teardown after scripting shutdown (no managed frames) -> use-after-free in D3D12 release. SKIVIEW_QUITFIX6N7 = 0 (default, exact 6d2n6) |
        //   warm (force the MH root LODGroup to LOD0 for 2 frames then LOD1 for 2 frames right after spawn, so every LOD renderer is drawn once) |
        //   teardown (Application.quitting: catch light off, twins + OSPREY root destroyed and runtime OSPREY materials released while the engine is alive) | 1 = both.
        //   No renderer/material/draw added; warm costs 4 frames of LOD0/1 at load. Each step logged. Verify with Mateo's same-binary wide-cam quit loop (qa60/quitcrash).
        // Mode source, last wins: compiled default "0" < SkiView_Data/StreamingAssets/skiview_launch.cfg line "quitfix6n7=<mode>" (editable in a deployed build, no rebuild)
        //   < env SKIVIEW_QUITFIX6N7 < arg -quitfix6n7 <mode>. Modes: 0 | warm | teardown | 1 (= both). Read once, logged with its source.
        static string quitMode6n7, quitSrc6n7;
        static string QuitFix6n7Norm(string v) { v = (v ?? "").Trim().ToLowerInvariant(); return v == "1" || v == "both" ? "both" : (v == "warm" || v == "teardown") ? v : (v == "0" || v == "off") ? "0" : null; }
        static string QuitFix6n7Mode
        {
            get
            {
                if (quitMode6n7 != null) return quitMode6n7;
                quitMode6n7 = "0"; quitSrc6n7 = "default";
                try
                {
                    if (!Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer)
                    {
                        var cf = System.IO.Path.Combine(Application.streamingAssetsPath, "skiview_launch.cfg");
                        if (System.IO.File.Exists(cf)) foreach (var ln in System.IO.File.ReadAllLines(cf))
                        { var t = ln.Trim(); if (t.StartsWith("quitfix6n7=")) { var m = QuitFix6n7Norm(t.Substring(11)); if (m != null) { quitMode6n7 = m; quitSrc6n7 = "StreamingAssets/skiview_launch.cfg"; } } }
                    }
                }
                catch (System.Exception e) { Debug.LogWarning("[SkiView] 6d2n7 quitfix cfg read failed: " + e.Message); }
                { var m = QuitFix6n7Norm(System.Environment.GetEnvironmentVariable("SKIVIEW_QUITFIX6N7")); if (m != null) { quitMode6n7 = m; quitSrc6n7 = "env SKIVIEW_QUITFIX6N7"; } }
                { var m = QuitFix6n7Norm(SkiViewArgs.Get("quitfix6n7")); if (m != null) { quitMode6n7 = m; quitSrc6n7 = "arg -quitfix6n7"; } }
                return quitMode6n7;
            }
        }
        // 6d2n7 MHLODPREWARM211 (QUITCRASH-6d2n7-PROPOSAL.md): after the MH head is shown, force the OSPREY root LOD group to LOD0 for 3 frames then LOD1 for 3 frames,
        //   then the normal LOD rule. Default ON; source, last wins: StreamingAssets/skiview_launch.cfg "mhlodprewarm211=0|1" < env SKIVIEW_MHLODPREWARM211 < arg -mhlodprewarm211.
        //   =0 is the 6d2n6 behaviour. Logged once with its source. Skipped when SKIVIEW_FORCELOD211 forces a LOD.
        static int mhPrewarm211 = -1; static string mhPrewarmSrc211 = "default";
        static int MhLodPrewarm211Parse(string v) { v = (v ?? "").Trim().ToLowerInvariant(); return v == "0" || v == "off" ? 0 : v == "1" || v == "on" ? 1 : -1; }
        static bool MhLodPrewarm211
        {
            get
            {
                if (mhPrewarm211 >= 0) return mhPrewarm211 == 1;
                mhPrewarm211 = 1;
                try
                {
                    var cf = System.IO.Path.Combine(Application.streamingAssetsPath, "skiview_launch.cfg");
                    if (!Application.isMobilePlatform && System.IO.File.Exists(cf)) foreach (var ln in System.IO.File.ReadAllLines(cf))
                    { var t = ln.Trim(); if (t.StartsWith("mhlodprewarm211=")) { int m = MhLodPrewarm211Parse(t.Substring(16)); if (m >= 0) { mhPrewarm211 = m; mhPrewarmSrc211 = "StreamingAssets/skiview_launch.cfg"; } } }
                }
                catch (System.Exception e) { Debug.LogWarning("[SkiView] mhlodprewarm211 cfg read failed: " + e.Message); }
                { int m = MhLodPrewarm211Parse(System.Environment.GetEnvironmentVariable("SKIVIEW_MHLODPREWARM211")); if (m >= 0) { mhPrewarm211 = m; mhPrewarmSrc211 = "env SKIVIEW_MHLODPREWARM211"; } }
                { int m = MhLodPrewarm211Parse(SkiViewArgs.Get("mhlodprewarm211")); if (m >= 0) { mhPrewarm211 = m; mhPrewarmSrc211 = "arg -mhlodprewarm211"; } }
                Debug.Log($"[SkiView] mhlodprewarm211 {(mhPrewarm211 == 1 ? "ON" : "OFF")} src={mhPrewarmSrc211} (quit-crash 6d2n3-6d2n6; LOD0 x3 + LOD1 x3 after head shown)");
                return mhPrewarm211 == 1;
            }
        }
        [System.NonSerialized] int mhPrewarmFrames211;
        [System.NonSerialized] int quitWarm6n7 = -1; [System.NonSerialized] bool quitLogged6n7;
        int QuitFix6n7Warm(int f, bool want)
        {
            var mode = QuitFix6n7Mode;
            if (!quitLogged6n7) { quitLogged6n7 = true; Debug.Log($"[SkiView] 6d2n7 quitfix mode={mode} src={quitSrc6n7} (0|warm|teardown|1; skiview_launch.cfg quitfix6n7= < env SKIVIEW_QUITFIX6N7 < -quitfix6n7)"); }
            if (!quitHooked6n7 && (mode == "teardown" || mode == "both")) { quitHooked6n7 = true; Application.quitting += QuitFix6n7Teardown; Debug.Log("[SkiView] 6d2n7 quitfix teardown hooked (Application.quitting)"); }
            if (mode != "warm" && mode != "both") return f;
            if (!want || mhRoot211 == null || Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer) return f;   // PC only: never adds mobile draws
            if (quitWarm6n7 < 0) { quitWarm6n7 = 0; Debug.Log("[SkiView] 6d2n7 quitfix warm START (MH LOD0 x2 frames, LOD1 x2 frames)"); }
            if (quitWarm6n7 >= 4) return f;
            int w = quitWarm6n7 < 2 ? 0 : 1; quitWarm6n7++;
            if (quitWarm6n7 == 4) Debug.Log($"[SkiView] 6d2n7 quitfix warm DONE -> ForceLOD({f}) cam={camMode}");
            return w;
        }
        // NOT OnApplicationQuit: SkiViewGame.Records.cs (and FrameDump211 in dev builds) already define it in this partial class (CS0111). Application.quitting instead.
        [System.NonSerialized] bool quitHooked6n7;
        void QuitFix6n7Teardown()
        {
            var mode = QuitFix6n7Mode; if (mode != "teardown" && mode != "both") return;
            Debug.Log("[SkiView] 6d2n7 quitfix teardown BEGIN");
            if (eyeCatch6n3 != null) eyeCatch6n3.enabled = false;
            int nt = 0; foreach (var t in corneaTwin6n3) if (t != null) { t.enabled = false; Object.DestroyImmediate(t.gameObject); nt++; } corneaTwin6n3.Clear();
            int nr = 0; if (mhRoot211 != null) { foreach (var r in mhRoot211.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; nr++; } Object.DestroyImmediate(mhRoot211); mhRoot211 = null; }
            int nm = 0; foreach (var m in new[] { corneaOn6n3, corneaHole6n3 }) if (m != null) { Object.DestroyImmediate(m); nm++; } corneaOn6n3 = null; corneaHole6n3 = null;
            Debug.Log($"[SkiView] 6d2n7 quitfix teardown END twins={nt} mhRenderersOff={nr} mats={nm}");
        }
        static void Body6n6(Material m, bool face)
        {
            if (m == null || !m.HasProperty("_N6S6")) return;
            bool on = !face && !Env6nOff("SKIVIEW_SKIN6N6_BODY");
            m.SetFloat("_N6S6", on ? 1f : 0f);
            if (!on) { if (!face && !body6n6Logged) { body6n6Logged = true; Debug.Log("[SkiView] 6d2n6 body6n6 OFF (SKIVIEW_SKIN6N6_BODY=0) -> body exact 6d2n5"); } return; }
            if (!body6n7Mats.Contains(m)) body6n7Mats.Add(m);   // 6d2n7 SKINSTATE log source
            m.SetFloat("_N6S6SmoothMax", Env6n3F("SKIVIEW_SKIN6N6_BODY_SMOOTH", 0.38f, 0.20f, 0.60f));
            m.SetFloat("_N6S6WetTail", Env6n3F("SKIVIEW_SKIN6N6_BODY_WETTAIL", 0.10f, 0f, 1f));
            m.SetFloat("_N6S6FadeS", Env6n3F("SKIVIEW_SKIN6N6_BODY_FADES", 6f, 0.5f, 30f));
            m.SetFloat("_N6S6CoatT0", Env6n3F("SKIVIEW_SKIN6N6_BODY_COATT0", 0.93f, 0.5f, 0.97f));
            m.SetFloat("_N6S6CoatSoft", Env6n3F("SKIVIEW_SKIN6N6_BODY_COATSOFT", 0.75f, 0.4f, 0.97f));
            if (m.HasProperty("_N6WetSelScale")) m.SetFloat("_N6WetSelScale", Env6n3F("SKIVIEW_SKIN6N6_BODY_WETSEL", 0.60f, 0.1f, 1f));
            Debug.Log($"[SkiView] 6d2n6 body6n6 ON {m.name} smoothMax={m.GetFloat("_N6S6SmoothMax"):0.00} wetTail={m.GetFloat("_N6S6WetTail"):0.00} fadeS={m.GetFloat("_N6S6FadeS"):0.0} coatT0={m.GetFloat("_N6S6CoatT0"):0.00} coatSoft={m.GetFloat("_N6S6CoatSoft"):0.00} wetSel={(m.HasProperty("_N6WetSelScale") ? m.GetFloat("_N6WetSelScale") : -1f):0.00} wet={Skin6nWet:0.00} age={SkinUnify6d2n.N6WetAge():0} (SKIVIEW_SKIN6N6_BODY=0 off; _BODY_SMOOTH/_WETTAIL/_FADES/_COATT0/_COATSOFT/_WETSEL)");
        }
        public static void Skin6nOptIn(Material m, bool face)
        {
            if (m == null || !Skin6nOn || !m.HasProperty("_N6SSS")) return;
            // Holly v4e-6d2n2: MaskMS R = wet-film mask (T-zone painted ~0.83; mouth/scalp keep the 0.5x lock), G = thickness, B = cavity x AO, A = smoothness
            m.SetFloat("_N6SSS", 1f); m.SetVector("_N6ThickSel", new Vector4(0, 1, 0, 0)); m.SetFloat("_N6ThickFloor", 0f);
            m.SetFloat("_N6Cavity", 1f); m.SetVector("_N6CavSel", new Vector4(0, 0, 1, 0));
            m.SetFloat("_N6Wet", 1f); m.SetVector("_N6WetSel", new Vector4(1, 0, 0, 0)); m.SetFloat("_N6WetSelScale", 1f);
            m.SetFloat("_N6SmoothCap", face ? 0.93f : 1f);   // v4e: face coat roughness ~0.07 (was 0.80 -> 0.20)
            if (m.HasProperty("_N6CoatSmooth")) m.SetFloat("_N6CoatSmooth", 0.94f);
            if (m.HasProperty("_N6FilmDarken")) m.SetFloat("_N6FilmDarken", 0.85f);
            if (m.HasProperty("_Wetness")) m.SetFloat("_Wetness", Skin6nWet);
            // v4e: bead fade. Shader: dw = saturate(1 - _WetAge / _N6DropletFadeS) * _Wetness
            // t0 = just immersed, full beads; t6 = ~6 s later, beads gone, film still at 0.35; dry = off because _Wetness is 0.
            if (m.HasProperty("_WetAge")) m.SetFloat("_WetAge", SkinUnify6d2n.N6WetAge());
            if (m.HasProperty("_TransMaskG")) m.SetFloat("_TransMaskG", 0f);   // thickness map replaces the v3e hairline multiply (same MaskMS.G)
            var det = Resources.Load<Texture2D>("OSPREY211/T_OSPREY6d2n_SkinDetail_Normal_512");   // Holly v4 tileable micro detail (md5 4ed8f135)
            if (det != null) { m.SetFloat("_N6Detail", 1f); m.SetTexture("_N6DetailMap", det); } else Debug.LogWarning("[SkiView] 6d2n skin6n: T_OSPREY6d2n_SkinDetail_Normal_512 missing -> _N6Detail off");
            var drop = Resources.Load<Texture2D>("OSPREY211/T_OSPREY6d2n_WetDroplet_Normal_256")
                    ?? Resources.Load<Texture2D>("SkinWet125/T_SkiView_WetDroplet_Normal_256");
            if (drop != null) { m.SetFloat("_N6Droplets", 1f); m.SetTexture("_N6DropletMap", drop); m.SetFloat("_N6DropletTiling", 10f); m.SetFloat("_N6DropletFadeS", 6f); }
            else Debug.LogWarning("[SkiView] 6d2n4 skin6n: T_OSPREY6d2n_WetDroplet_Normal_256 missing (and SkinWet125 fallback) -> _N6Droplets off");
            if (m.HasProperty("_N6WetLobe")) m.SetFloat("_N6WetLobe", Env6nOff("SKIVIEW_SKIN6N_WETLOBE") ? 0f : 1f);   // 6d2n-r2: masked wet sun + env lobes back on the _N6 path (=0 off)
            if (m.HasProperty("_N6WetFill")) { m.SetFloat("_N6WetFill", Env6nOff("SKIVIEW_SKIN6N3_WETFILL") ? 0f : 1f); m.SetFloat("_N6WetFillGain", Env6n3F("SKIVIEW_SKIN6N3_WETFILL_GAIN", 2f, 0f, 4f)); }   // v4e default gain 2.0; keep WETFILL on
            // Diego 6d2n4 extras (view-facing sheen). SKIVIEW_SKIN6N4=0 is Holly v4e hook only — not exact 6d2n3.
            // Defaults follow her spec: no extra darken/mask-gain/smooth (FilmDarken 0.85, painted MaskMS R, coat cap 0.93).
            // VIEW defaults ON because _SV211FillDir was never set on the 6d2n3 plates (chestfill off; FillDir only zeroed), so her fill lobe alone would still be invisible at the face cam.
            bool n4 = !Env6nOff("SKIVIEW_SKIN6N4");
            if (m.HasProperty("_N6WetLook"))
            {
                m.SetFloat("_N6WetLook", n4 ? 1f : 0f);
                if (n4)
                {
                    // SMOOTH unset -> 0, shader leaves rough1 and roughC at the v4e coat. Set the env to lerp the base skin lobe too.
                    float sm = 0f; var smRaw = System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N4_SMOOTH");
                    if (!string.IsNullOrEmpty(smRaw)) sm = Env6n3F("SKIVIEW_SKIN6N4_SMOOTH", 0f, 0.6f, 0.97f);
                    m.SetFloat("_N6WetSmooth", sm);
                    m.SetFloat("_N6WetDarken", Env6n3F("SKIVIEW_SKIN6N4_DARKEN", 0.85f, 0.70f, 1f));   // default = her _N6FilmDarken
                    m.SetFloat("_N6WetMaskGain", Env6n3F("SKIVIEW_SKIN6N4_MASKGAIN", 1.00f, 0.5f, 3f));   // default 1: her painted T-zone; do not undo the mouth/scalp lock
                    m.SetFloat("_N6WetView", Env6nOff("SKIVIEW_SKIN6N4_VIEW") ? 0f : 1f);
                    m.SetFloat("_N6WetViewGain", Env6n3F("SKIVIEW_SKIN6N4_VIEW_GAIN", 0.70f, 0f, 4f));
                    m.SetFloat("_N6WetViewUp", Env6n3F("SKIVIEW_SKIN6N4_VIEW_UP", 8f, -20f, 40f));
                    m.SetFloat("_N6DropNrm", 0f);   // v4e beads bind on _N6Droplets / _N6DropletMap (tiling 10). This slot stays off unless a later map is added.
                }
                else { m.SetFloat("_N6WetView", 0f); m.SetFloat("_N6DropNrm", 0f); m.SetFloat("_N6WetMaskGain", 1f); }
            }
            // Diego 6d2n5 wiring (needs SKIN6N4=1: both the view sheen and the _N6DropNrm slot sit under _N6WetLook). No gain change: VIEW_GAIN stays 0.70.
            //   SHEEN: own lobe roughness + radiance, clamp before gain (the 6d2n4 roughC 0.07 lobe was <1 px and saturated before the gain).
            //   DROP: Holly v4f 3 — same bead normal 2579f1c0 also on the _N6DropNrm slot (tiling 10, scale 0.45; coincident with _N6Droplets = stronger beads), age-faded (t6 -> 0).
//     Only bound when the map loaded (s5Drop requires drop != null), so the slot never runs on the default bump.
            if (m.HasProperty("_N6S5"))
            {
                bool s5Sheen = n4 && S5("SHEEN"), s5Drop = n4 && S5("DROP") && drop != null;
                m.SetFloat("_N6S5", s5Sheen ? 1f : 0f);
                m.SetFloat("_N6S5SheenI", Env6n3F("SKIVIEW_SKIN6N5_SHEEN_I", 4f, 0f, 16f));
                m.SetFloat("_N6S5SheenRough", Env6n3F("SKIVIEW_SKIN6N5_SHEEN_ROUGH", 0.26f, 0.08f, 0.6f));
                m.SetFloat("_N6S5SheenClamp", Env6n3F("SKIVIEW_SKIN6N5_SHEEN_CLAMP", 2f, 0.1f, 8f));
                if (s5Drop) { m.SetFloat("_N6DropNrm", 1f); m.SetTexture("_N6DropNrmMap", drop); m.SetFloat("_N6DropNrmTiling", Env6n3F("SKIVIEW_SKIN6N5_DROP_TILING", 10f, 1f, 64f));   /* Holly v4f 3: same 2579f1c0 map, tiling 10, scale 0.45 (never the default bump) */ m.SetFloat("_N6DropNrmScale", Env6n3F("SKIVIEW_SKIN6N5_DROP_SCALE", 0.45f, 0f, 2f)); }
                m.SetFloat("_N6S5Drop", s5Drop ? 1f : 0f);
                m.SetFloat("_N6S5Debug", Skin6n5Debug);
                var dnm = m.GetTexture("_N6DropNrmMap");
                Debug.Log($"[SkiView] 6d2n5 skin5 {m.name} sheen={(s5Sheen ? 1 : 0)} I={m.GetFloat("_N6S5SheenI"):0.00} rough={m.GetFloat("_N6S5SheenRough"):0.00} clamp={m.GetFloat("_N6S5SheenClamp"):0.00} gain={(m.HasProperty("_N6WetViewGain") ? m.GetFloat("_N6WetViewGain") : -1f):0.00} drop5={(s5Drop ? 1 : 0)} dropnrm={m.GetFloat("_N6DropNrm"):0} dropnrmMap={(dnm != null ? dnm.name : "none")} tiling={m.GetFloat("_N6DropNrmTiling"):0} scale={m.GetFloat("_N6DropNrmScale"):0.00} debug={Skin6n5DebugName} wetlook={(n4 ? 1 : 0)} (SKIVIEW_SKIN6N5_SHEEN/_I/_ROUGH/_CLAMP, _DROP/_TILING/_SCALE, _DEBUG=sheen|normal|nmap)");
            }
            Body6n6(m, face);   // 6d2n6 A2: body-only matte dry + age-faded wet (_N6S6); face forced 0 = exact 6d2n5
            Debug.Log($"[SkiView] 6d2n skin6n {m.name} face={(face ? 1 : 0)} wet={Skin6nWet:0.00} (key={SkinUnify6d2n.WetKey} base={Skin6nWetBase:0.00} age={(m.HasProperty("_WetAge") ? m.GetFloat("_WetAge") : -1f):0}) cap={(m.HasProperty("_N6SmoothCap") ? m.GetFloat("_N6SmoothCap") : -1f):0.00} coat={(m.HasProperty("_N6CoatSmooth") ? m.GetFloat("_N6CoatSmooth") : -1f):0.00} film={(m.HasProperty("_N6FilmDarken") ? m.GetFloat("_N6FilmDarken") : -1f):0.00} wetlobe={(m.HasProperty("_N6WetLobe") ? m.GetFloat("_N6WetLobe") : -1f):0} wetfill={(m.HasProperty("_N6WetFill") ? m.GetFloat("_N6WetFill") : -1f):0}x{(m.HasProperty("_N6WetFillGain") ? m.GetFloat("_N6WetFillGain") : -1f):0.00} wetlook={(m.HasProperty("_N6WetLook") ? m.GetFloat("_N6WetLook") : -1f):0} smooth={(m.HasProperty("_N6WetSmooth") ? m.GetFloat("_N6WetSmooth") : -1f):0.00} darken={(m.HasProperty("_N6WetDarken") ? m.GetFloat("_N6WetDarken") : -1f):0.00} maskgain={(m.HasProperty("_N6WetMaskGain") ? m.GetFloat("_N6WetMaskGain") : -1f):0.00} view={(m.HasProperty("_N6WetView") ? m.GetFloat("_N6WetView") : -1f):0}x{(m.HasProperty("_N6WetViewGain") ? m.GetFloat("_N6WetViewGain") : -1f):0.00} up={(m.HasProperty("_N6WetViewUp") ? m.GetFloat("_N6WetViewUp") : -1f):0} dropnrm={(m.HasProperty("_N6DropNrm") ? m.GetFloat("_N6DropNrm") : -1f):0} sss=MaskMS.G cav=MaskMS.B det={(det != null ? 1 : 0)} drops={(drop != null ? 1 : 0)} dropmap={(drop != null ? drop.name : "none")} tile={(m.HasProperty("_N6DropletTiling") ? m.GetFloat("_N6DropletTiling") : -1f):0}");
        }

        // EYESPLIT6N prep (Holly 6d2n 2.4): base eye material goes 0.40 smooth with env reflections OFF; the cornea shell (0.98 + Fresnel) and the
        //   tear-line strip are separate draws that bind when Holly's v4 head carries "Cornea"/"TearLine" submeshes (<= 3 eye draws). Env SKIVIEW_EYESPLIT6N=1.
        static bool EyeSplit6n => !Env6nOff("SKIVIEW_EYESPLIT6N");   // default ON now that Holly v4 ships the cornea shell; =0 keeps the 6d2m 0.97 / env-ON base
        Material Eyes6nBase(Material mEyes)
        {
            if (mEyes == null || !EyeSplit6n) return mEyes;
            mEyes.SetFloat("_Smoothness", 0.40f);
            if (mEyes.HasProperty("_EnvironmentReflections")) mEyes.SetFloat("_EnvironmentReflections", 0f); mEyes.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            Debug.Log("[SkiView] 6d2n eyesplit6n base: smooth 0.40, env refl OFF; cornea shell carries the catchlight (SKIVIEW_EYESPLIT6N=0 = 6d2m base)");
            return mEyes;
        }

        // 6d2n Holly v4 cornea + tear line (README step 4). Prefer prebuilt Resources mats (variant-safe: a runtime-only URP Lit transparent
        //   variant can be stripped from the player, the 6d2m lash lesson) made by Editor/Osprey6d2nMats.cs; else build at runtime and warn.
        //   Cornea: URP Lit transparent (preserve-specular premultiply), alpha 0.08, smooth 0.98, env + spec ON, queue = base eye + 1 (LOD1/2 front is
        //   flush with the base apex, 0.0-0.1 mm), no shadow/depth passes (a depth-prepass write would hide the base eye under ZTest Equal).
        public static void SetupCornea6n(Material m)
        {
            m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.08f)); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", CORNEA6N3_SMOOTH);   // 6d2n3 Holly v4c 3.1: 0.98 -> 0.76 (GGX a~0.06: a ~1 mm catch, not sub-pixel); also bakes into M_OSPREY_Cornea.mat via Osprey6d2nMats
            Transparent6n(m, true);
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 1f); m.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 1f); m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
        }
        public static void SetupTear6n(Material m, Texture2D tex)
        {
            if (tex != null) m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.90f);
            Transparent6n(m, false);
        }
        static void Transparent6n(Material m, bool preserveSpec)
        {
            m.SetOverrideTag("RenderType", "Transparent");
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_BlendModePreserveSpecular")) m.SetFloat("_BlendModePreserveSpecular", preserveSpec ? 1f : 0f);
            m.SetFloat("_SrcBlend", preserveSpec ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 0f); m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); if (preserveSpec) m.EnableKeyword("_ALPHAPREMULTIPLY_ON"); else m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetShaderPassEnabled("ShadowCaster", false); m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("DepthNormals", false);
        }
        Material Cornea6n(Material mEyes)
        {
            var pre = Resources.Load<Material>("OSPREY211/M_OSPREY_Cornea");
            var m = pre != null ? new Material(pre) { name = "M_OSPREY_Cornea" } : new Material(FindLitShader125()) { name = "M_OSPREY_Cornea" };
            if (pre == null) { SetupCornea6n(m); Debug.LogWarning("[SkiView] 6d2n cornea: Resources/OSPREY211/M_OSPREY_Cornea.mat missing -> runtime URP Lit transparent (variant may be stripped; run SkiView/6d2n/Create OSPREY Cornea+TearLine mats)"); }
            m.renderQueue = EyeQueue6n2(mEyes, 1);
            m.SetFloat("_Smoothness", EyeCatch6n3On ? Env6n3F("SKIVIEW_CORNEA6N3_SMOOTH", CORNEA6N3_SMOOTH, 0.3f, 1f) : 0.98f);   // 6d2n3: runtime too (old .mat still says 0.98); SKIVIEW_EYECATCH6N3=0 -> 6d2n2 0.98
            Debug.Log($"[SkiView] 6d2n cornea {(pre != null ? "prebuilt" : "runtime")} queue {m.renderQueue} (base eye {(mEyes != null ? mEyes.renderQueue : -1)}) smooth {m.GetFloat("_Smoothness"):0.00} alpha {m.GetColor("_BaseColor").a:0.00} env ON");
            return m;
        }
        Material TearLine6n(Material mEyes)
        {
            var pre = Resources.Load<Material>("OSPREY211/M_OSPREY_TearLine");
            var m = pre != null ? new Material(pre) { name = "M_OSPREY_TearLine" } : new Material(FindLitShader125()) { name = "M_OSPREY_TearLine" };
            if (pre == null) { SetupTear6n(m, Resources.Load<Texture2D>("OSPREY211/T_OSPREY_TearLine_BaseColorAlpha_256")); Debug.LogWarning("[SkiView] 6d2n tear line: prebuilt mat missing -> runtime URP Lit transparent"); }
            m.renderQueue = EyeQueue6n2(mEyes, 2);
            Debug.Log($"[SkiView] 6d2n-r2 tear line {(pre != null ? "prebuilt" : "runtime")} queue {m.renderQueue} tex={(m.GetTexture("_BaseMap") != null ? m.GetTexture("_BaseMap").name : "MISSING")} alpha-blend surface={(m.HasProperty("_Surface") ? m.GetFloat("_Surface") : -1f):0} zwrite={(m.HasProperty("_ZWrite") ? m.GetFloat("_ZWrite") : -1f):0}");
            return m;
        }

        // 6d2n OSPREYBODY6N (Holly v4 README step 3): while the OSPREY MH hero is shown, its Body_LOD HumanSkin materials (per-renderer instances)
        //   use the OSPREY-only *_OSPREY6d2n_2k maps (neck seam dE 0.52); restored on hide, so other athletes keep the shared SkinV3 maps (never
        //   overwritten). With SKIVIEW_SKIN6N=1 the body also opts into the same _N6 terms as the head. Off: SKIVIEW_OSPREYBODY6N=0.
        [System.NonSerialized] readonly Dictionary<Material, Texture[]> body6nOrig = new Dictionary<Material, Texture[]>();
        static readonly string[] Body6nProps = { "_BaseMap", "_BumpMap", "_MetallicGlossMap" };
        static readonly int[] Body6nPropIds = { Shader.PropertyToID("_BaseMap"), Shader.PropertyToID("_BumpMap"), Shader.PropertyToID("_MetallicGlossMap") };
        static readonly int ID_Smoothness = Shader.PropertyToID("_Smoothness");
        static readonly int ID_Wetness = Shader.PropertyToID("_Wetness");
        static readonly int ID_N6S6 = Shader.PropertyToID("_N6S6");
        static readonly int ID_N6S6SmoothMax = Shader.PropertyToID("_N6S6SmoothMax");
        static readonly int ID_N6S6FadeS = Shader.PropertyToID("_N6S6FadeS");
        static readonly int ID_N6S6WetTail = Shader.PropertyToID("_N6S6WetTail");
        static readonly int ID_N6S6CoatT0 = Shader.PropertyToID("_N6S6CoatT0");
        static readonly int ID_N6S6CoatSoft = Shader.PropertyToID("_N6S6CoatSoft");
        static readonly int ID_AlphaToMask = Shader.PropertyToID("_AlphaToMask");
        [System.NonSerialized] Texture2D[] body6nTex; [System.NonSerialized] bool body6nLoaded, body6nLogged;
        [System.NonSerialized] SkinnedMeshRenderer[] body6nSmr; [System.NonSerialized] Material[] body6nMats; [System.NonSerialized] int body6nMatN, body6nSmrN;
        [System.NonSerialized] readonly System.Collections.Generic.List<SkinnedMeshRenderer> body6nScan = new System.Collections.Generic.List<SkinnedMeshRenderer>(16);
        [System.NonSerialized] readonly System.Collections.Generic.List<Material> body6nMatBuf = new System.Collections.Generic.List<Material>(4);
        static readonly string[] Body6nOffProps = { "_N6SSS", "_N6Cavity", "_N6Wet", "_N6Detail", "_N6Droplets", "_N6WetLook", "_N6WetView", "_N6DropNrm", "_N6S6" };
        static readonly int[] Body6nOffPropIds = { Shader.PropertyToID("_N6SSS"), Shader.PropertyToID("_N6Cavity"), Shader.PropertyToID("_N6Wet"), Shader.PropertyToID("_N6Detail"), Shader.PropertyToID("_N6Droplets"), Shader.PropertyToID("_N6WetLook"), Shader.PropertyToID("_N6WetView"), Shader.PropertyToID("_N6DropNrm"), Shader.PropertyToID("_N6S6") };
        static Shader body6nSkinSh;
        void Body6n(bool show)
        {
            if (rig == null || BodyEnvOff6n) return;
            if (!show)
            {
                foreach (var kv in body6nOrig)
                {
                    var m = kv.Key; if (m == null) continue;
                    for (int k = 0; k < Body6nPropIds.Length; k++) if (m.HasProperty(Body6nPropIds[k])) m.SetTexture(Body6nPropIds[k], kv.Value[k]);
                    for (int t = 0; t < Body6nOffPropIds.Length; t++) if (m.HasProperty(Body6nOffPropIds[t])) m.SetFloat(Body6nOffPropIds[t], 0f);
                }
                body6nOrig.Clear(); body6nSmr = null; body6nMats = null; body6nMatN = 0; body6nSmrN = 0; return;
            }
            if (!body6nLoaded)
            {
                body6nLoaded = true;
                body6nTex = new[] { Resources.Load<Texture2D>("OSPREY211/T_SkiView_V3skier_Skin_BaseColor_OSPREY6d2n_2k"), Resources.Load<Texture2D>("OSPREY211/T_SkiView_V3skier_Skin_Normal_OSPREY6d2n_2k"), Resources.Load<Texture2D>("OSPREY211/T_SkiView_V3skier_Skin_MaskMS_OSPREY6d2n_2k") };
                if (body6nTex[0] == null || body6nTex[1] == null || body6nTex[2] == null) { Debug.LogWarning($"[SkiView] 6d2n ospreybody6n: OSPREY6d2n body maps missing (base={body6nTex[0] != null} normal={body6nTex[1] != null} mask={body6nTex[2] != null}) -> body keeps SkinV3"); body6nTex = null; }
            }
            if (body6nTex == null) return;
            if (body6nSmr != null && Body6nMatsDrifted()) { body6nSmr = null; body6nOrig.Clear(); }
            if (body6nSmr == null) CacheBody6n();
            int n = 0;
            for (int i = 0; i < body6nMatN; i++)
            {
                var m = body6nMats[i];
                if (m == null) continue;
                if (!body6nOrig.ContainsKey(m)) { var o = new Texture[Body6nPropIds.Length]; for (int k = 0; k < o.Length; k++) o[k] = m.HasProperty(Body6nPropIds[k]) ? m.GetTexture(Body6nPropIds[k]) : null; body6nOrig[m] = o; }
                else if (m.GetTexture(Body6nPropIds[0]) == body6nTex[0]) { n++; continue; }   // already bound (idempotent re-apply)
                for (int k = 0; k < Body6nPropIds.Length; k++) if (m.HasProperty(Body6nPropIds[k])) m.SetTexture(Body6nPropIds[k], body6nTex[k]);
                Skin6nOptIn(m, false); n++;
            }
            if (!body6nLogged) { body6nLogged = true; Debug.Log($"[SkiView] 6d2n ospreybody6n ON mats={n} (OSPREY-only *_OSPREY6d2n_2k; shared SkinV3 untouched; restored on hide; SKIVIEW_OSPREYBODY6N)"); }
        }

        bool Body6nMatsDrifted()
        {
            int slot = 0;
            for (int i = 0; i < body6nSmrN; i++)
            {
                var smr = body6nSmr[i]; if (smr == null) return true;
                body6nMatBuf.Clear(); smr.GetSharedMaterials(body6nMatBuf);
                for (int k = 0; k < body6nMatBuf.Count; k++)
                {
                    var m = body6nMatBuf[k]; if (m == null || m.shader == null) continue;
                    if (body6nSkinSh != null ? m.shader != body6nSkinSh : m.shader.name != "SkiView/HumanSkin") continue;
                    if (slot >= body6nMatN || body6nMats[slot] != m) return true;
                    slot++;
                }
            }
            return slot != body6nMatN;
        }

        void CacheBody6n()
        {
            if (body6nSkinSh == null) body6nSkinSh = Shader.Find("SkiView/HumanSkin");
            body6nScan.Clear();
            rig.GetComponentsInChildren(true, body6nScan);
            int mats = 0;
            for (int i = 0; i < body6nScan.Count; i++)
            {
                var smr = body6nScan[i];
                if (smr == null || smr.name.IndexOf("Body_LOD", System.StringComparison.Ordinal) < 0) continue;
                body6nMatBuf.Clear(); smr.GetSharedMaterials(body6nMatBuf);
                mats += body6nMatBuf.Count;
            }
            body6nSmr = new SkinnedMeshRenderer[body6nScan.Count];
            body6nMats = new Material[mats];
            body6nMatN = 0;
            int sn = 0;
            for (int i = 0; i < body6nScan.Count; i++)
            {
                var smr = body6nScan[i];
                if (smr == null || smr.name.IndexOf("Body_LOD", System.StringComparison.Ordinal) < 0) continue;
                body6nSmr[sn++] = smr;
                body6nMatBuf.Clear(); smr.GetSharedMaterials(body6nMatBuf);
                for (int k = 0; k < body6nMatBuf.Count; k++)
                {
                    var m = body6nMatBuf[k];
                    if (m == null || m.shader == null) continue;
                    if (body6nSkinSh != null ? m.shader != body6nSkinSh : m.shader.name != "SkiView/HumanSkin") continue;
                    body6nMats[body6nMatN++] = m;
                }
            }
            body6nSmrN = sn;
        }

        // HAIR6N (Holly 6d2n 3.3/3.4): OSPREY cap moves from URP Lit to AnisoHair (copy of the cards material + cap atlas), cards read vertex
        //   colour, ambient floor 0.28, spec 0.32 @ exp 60. OSPREY-only copies; shared Hair125 untouched. Default ON; SKIVIEW_HAIR6N=0 off.
        static bool Hair6nOn => !Env6nOff("SKIVIEW_HAIR6N");   // Karthik 2:41 PM CT: default ON (OSPREY-only copies); =0 off
        Material Cap6nAniso(Material mCapO, Material mCardsH)
        {
            if (!Hair6nOn || mCapO == null || mCardsH == null || mCardsH.shader == null || mCardsH.shader.name != "SkiView/AnisoHair") return mCapO;
            var m = new Material(mCardsH) { name = "M_OSPREY_HairCap_Aniso6n" };
            var ct = mCapO.HasProperty("_BaseMap") ? mCapO.GetTexture("_BaseMap") : null; if (ct != null) m.SetTexture("_BaseMap", ct);
            if (m.HasProperty("_BumpMap")) { var cb = mCapO.HasProperty("_BumpMap") ? mCapO.GetTexture("_BumpMap") : null; m.SetTexture("_BumpMap", cb != null ? cb : Texture2D.normalTexture); }   // never the cards' normal map on the cap
            m.SetFloat("_AlphaClip", 0f); m.SetFloat("_UseVertexColor", 1f); m.SetFloat("_StrandAlongV", 0f); m.SetFloat("_AmbFloor", 0.28f); m.SetFloat("_SpecIntensity", 0.32f); m.SetFloat("_SpecExp1", 60f);
            // Holly v4 README step 6: the cap uses its OWN MaskMS (G = aniso shift, B = 1, A = smoothness 0.70), never the cards' MaskMS; cap re-UV'd along U -> _StrandAlongV 0
            var cm = Resources.Load<Texture2D>("OSPREY211/T_OSPREY_HairCap_MaskMS_1k");
            m.SetTexture("_MaskMS", cm != null ? cm : Texture2D.grayTexture); if (cm == null) Debug.LogWarning("[SkiView] 6d2n hair6n: T_OSPREY_HairCap_MaskMS_1k missing -> neutral grey mask (not the cards' mask)");
            Debug.Log("[SkiView] 6d2n hair6n cap -> AnisoHair (" + (ct != null ? ct.name : "no atlas") + ", mask " + (cm != null ? cm.name : "grey") + ", vc 1, strandAlongV 0)");
            return m;
        }
        Material HairCards6n(Material mCardsH)
        {
            if (!Hair6nOn || mCardsH == null || !mCardsH.HasProperty("_UseVertexColor")) return mCardsH;
            var m = new Material(mCardsH) { name = "M_OSPREY_HairCards_Aniso6n" };
            m.SetFloat("_UseVertexColor", 1f); m.SetFloat("_StrandAlongV", 1f); m.SetFloat("_AmbFloor", 0.28f); m.SetFloat("_SpecIntensity", 0.32f); m.SetFloat("_SpecExp1", 60f);   // Holly v4: card strands run along V
            mHairA2C6n.Add(m);   // cards join the MSAA-gated A2C set (OSPREY copy only)
            Debug.Log("[SkiView] 6d2n hair6n cards copy vc=1 strandAlongV=1 amb 0.28 spec 0.32 exp 60 A2C=gated (Holly v4 Col vertex colours)");
            return m;
        }

        // 6d2n-r2 lash tint: Holly v4 atlas is already warm brown (sRGB ~104,77,56), so default _BaseColor = white (authored colour).
        //   SKIVIEW_LASHTINT=<g> or <r,g,b> (linear multipliers, 0..1.5) darkens/warms it on the A/B plate. Missing atlas -> dark warm brown, never white.
        static Color LashTint6n2(bool hasTex)
        {
            var e = System.Environment.GetEnvironmentVariable("SKIVIEW_LASHTINT");
            if (!string.IsNullOrEmpty(e))
            {
                var p = e.Split(','); var ci = System.Globalization.CultureInfo.InvariantCulture; var ns = System.Globalization.NumberStyles.Float; float r, g, b;
                if (p.Length == 1 && float.TryParse(p[0], ns, ci, out g) && g >= 0f && g <= 1.5f) return new Color(g, g, g, 1f);
                if (p.Length == 3 && float.TryParse(p[0], ns, ci, out r) && float.TryParse(p[1], ns, ci, out g) && float.TryParse(p[2], ns, ci, out b)) return new Color(Mathf.Clamp(r, 0f, 1.5f), Mathf.Clamp(g, 0f, 1.5f), Mathf.Clamp(b, 0f, 1.5f), 1f);
            }
            return hasTex ? Color.white : new Color(0.09f, 0.055f, 0.035f, 1f);
        }

        // 6d2n-r2 eye queues: cornea/tear line are alpha-blended (ZWrite 0, no depth passes). In 6d2n they ran at base+1/+2 = 2001/2002, i.e. inside
        //   URP's OPAQUE range (<= 2500): drawn in the opaque pass with opaque sorting, before the skybox and outside the transparent pass, and dropped
        //   entirely by any depth-primed (ZTest Equal) opaque pass since they have no DepthOnly pass. They now sit at Transparent (3000) + offset, which
        //   still guarantees base eye first (Holly's flush-apex reason for base+1). SKIVIEW_EYEQ6N2=0 restores 6d2n (base+offset).
        static int EyeQueue6n2(Material mEyes, int off)
        {
            int b = mEyes != null ? mEyes.renderQueue : 2000;
            return Env6nOff("SKIVIEW_EYEQ6N2") ? b + off : (int)UnityEngine.Rendering.RenderQueue.Transparent + off - 1;
        }

        // 6d2n build fix: FrameDump211 (fdRt211) is DEVELOPMENT_BUILD || UNITY_EDITOR only; the Colin 05 lash-msaa log must not reference it in Release.
        int FdRtAA6n()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            return fdRt211 != null ? fdRt211.antiAliasing : -1;   // 6d2n-r2: -1 = not created yet (was 0, which read as "no MSAA")
#else
            return -2;   // Release: no framedump
#endif
        }

        void BudgetLog211()
        {
            if (!DiagLog) return;
            if (rig == null || rig.animator == null) return;
            if (camMode != budgetCam211) { budgetCam211 = camMode; budgetNext211 = Time.unscaledTime + 1.0f; }
            if (budgetNext211 < 0f || Time.unscaledTime < budgetNext211) return;
            budgetNext211 = Time.unscaledTime + 5f;
            var c = cam != null ? cam : Camera.main; if (c == null) return;
            var root = rig.animator.transform;
            var inLg = new Dictionary<Renderer, bool>();
            int tris = 0, draws = 0, mhTris = 0, mhDraws = 0, gearTris = 0;
            var gearSet = new HashSet<Renderer>(); foreach (var g in gearMaps125) if (g.smr != null) gearSet.Add(g.smr);
            string lodInfo = "";
            foreach (var lg in root.GetComponentsInChildren<LODGroup>(false))
            {
                if (!lg.enabled) continue;
                var lods = lg.GetLODs(); if (lods.Length == 0) continue;
                int cur = CurLod211(lg, c, lods);
                if (lg.transform == root) { if (mhForced211 >= 0) cur = mhForced211; else if (camMode == CamMode.FaceCloseUp) cur = 0; }   // ForceLOD is not readable back; mirror what we/the face cam forced
                lodInfo += $" {lg.name}=L{cur}";
                for (int i = 0; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r != null) inLg[r] = (inLg.TryGetValue(r, out var was6e) && was6e) || i == cur;   // 6e LODBUDGET6E: a renderer shared by several LOD levels (SV_Head head/lids/eyes, ponytail, gear) counts if it is in the CURRENT level (was: last level wins -> LOD1 under-counted, LOD2 > LOD1)
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (inLg.TryGetValue(r, out var on) && !on) continue;
                int t = MeshTris211(r), d = r.sharedMaterials.Length;
                tris += t; draws += d;
                if (mhRoot211 != null && r.transform.IsChildOf(mhRoot211.transform)) { mhTris += t; mhDraws += d; }
                if (gearSet.Contains(r) || r.name.Contains("Helmet")) gearTris += t;
            }
            // 6d2n7 TRIS + Justin (a): the cornea twin shares the full head mesh, so only its cornea slots draw (the others use an all-passes-disabled material).
            //   From 6d2n7 the GATE number is DRAWN tris/draws; raw (as counted since 6d2i) is the footnote. The 6d2i line below is unchanged for old parsers.
            int twAll = 0, twReal = 0, twHoles = 0;
            foreach (var tw in corneaTwin6n3)
            {
                if (tw == null || !tw.enabled || !tw.gameObject.activeInHierarchy || tw.sharedMesh == null) continue;
                twAll += MeshTris211(tw); var tm = tw.sharedMaterials;
                for (int si = 0; si < tm.Length; si++) { if (tm[si] == corneaHole6n3) twHoles++; else if (si < tw.sharedMesh.subMeshCount) twReal += (int)(tw.sharedMesh.GetIndexCount(si) / 3); }
            }
            int drawnTris = tris - twAll + twReal, drawnDraws = draws - twHoles, drawnHead = mhTris - twAll + twReal;
            if (DiagLog) Debug.Log($"[SkiView] 6d2i budget cam={camMode} athlete={AthleteIdx} skier_tris={tris} no_gear_tris={tris - gearTris} gear_tris={gearTris} draws={draws} mh_tris={mhTris} mh_draws={mhDraws} mh={(mhShown211 ? 1 : 0)}{lodInfo}");
            { bool hero = camMode == CamMode.FaceCloseUp || (camMode == CamMode.CloseChase && HeroCloseChase6n()) || ForceLod211 == 0;   // 6d2n: one explicit non-hero gate line (Justin: head <= 8k, skier <= 22k outside face/close chase)
              if (DiagLog) Debug.Log($"[SkiView] 6d2n budget hero={(hero ? 1 : 0)} cam={camMode} camDist={heroDist6n:0.00} m (hero <= {HERO6N_DIST:0.0}) forced={mhForced211} head_tris={drawnHead} skier_tris={drawnTris} gate={(hero ? "EXEMPT" : (drawnHead <= 8000 && drawnTris <= 22000 ? "PASS" : "FAIL"))} gate drawn_tris={drawnTris} drawn_draws={drawnDraws} (raw tris={tris} raw draws={draws}; twin counted {twAll} drawn {twReal}, {twHoles} disabled slots)"); }
        }

        // 6d2n7 LODLOG (Nora/Colin: which skier LOD does a plate camera see?): per enabled camera, the root LODGroup's active LOD (forced or by
        //   screen-relative height x lodBias) + relH + dist. Log only, default OFF: env SKIVIEW_LODLOG6N7=1 or arg -lodlog6n7 1. Logs on change + every 1 s,
        //   and every frame while a framedump is armed (arg -framedump), so a capture frame can be matched to its LOD.
        static int lodLog6n7 = -1;
        static bool LodLog6n7 { get { if (lodLog6n7 < 0) { lodLog6n7 = System.Environment.GetEnvironmentVariable("SKIVIEW_LODLOG6N7") == "1" || SkiViewArgs.Get("lodlog6n7") == "1" ? 1 : 0; Debug.Log("[SkiView] 6d2n7 lodlog " + (lodLog6n7 == 1 ? "ON" : "OFF") + " (SKIVIEW_LODLOG6N7 / -lodlog6n7)"); } return lodLog6n7 == 1; } }
        [System.NonSerialized] float lodLogNext6n7; [System.NonSerialized] string lodLogLast6n7;
        void LodLog6n7Tick(LODGroup lg, int forced)
        {
            var lods = lg.GetLODs(); if (lods.Length == 0) return;
            var sb = new System.Text.StringBuilder();
            foreach (var c in Camera.allCameras)
            {
                if (c == null || !c.enabled) continue;
                var t = lg.transform; var s = t.lossyScale; float sz = lg.size * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                float dist = Vector3.Distance(c.transform.position, t.TransformPoint(lg.localReferencePoint));
                float h = (c.orthographic ? sz / (2f * c.orthographicSize) : sz / (2f * Mathf.Max(dist, 1e-4f) * Mathf.Tan(0.5f * c.fieldOfView * Mathf.Deg2Rad))) * QualitySettings.lodBias;
                int auto = CurLod211(lg, c, lods); int act = forced >= 0 ? forced : auto;
                sb.Append($" | cam={c.name} lod={act} auto={auto} relH={h:0.000} dist={dist:0.00} fov={c.fieldOfView:0.#} size={sz:0.00}");
            }
            string line = sb.ToString(); bool dump = SkiViewArgs.Get("framedump") != null;
            if (line == lodLogLast6n7 && !dump && Time.unscaledTime < lodLogNext6n7) return;
            lodLogLast6n7 = line; lodLogNext6n7 = Time.unscaledTime + 1f;
            Debug.Log($"[SkiView] 6d2n7 lodlog frame={Time.frameCount} cam={camMode} forced={forced} lodBias={QualitySettings.lodBias:0.##} thresholds={lods[0].screenRelativeTransitionHeight:0.00}/{(lods.Length > 1 ? lods[1].screenRelativeTransitionHeight : 0f):0.00}/{(lods.Length > 2 ? lods[2].screenRelativeTransitionHeight : 0f):0.00}{line}");
        }

        // 6d2n7b LOD2 shadows (Mateo FAIL): body + gear LOD2 cast shadows by default because ApplyLod2ShadowsOff() only ran behind SKIVIEW_W1TIERS (default OFF).
        //   Now unconditional after every skier LODGroup rebuild (head/hair already set Off). Idempotent (the applier restores then re-applies). Logged.
        static void Lod2ShadowsOff6n7(string why)
        {
            SkiViewQualityTierApplier.ApplyLod2ShadowsOff();
            int n = 0; foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { var l = g.GetLODs(); for (int i = 2; i < l.Length; i++) foreach (var r in l[i].renderers) if (r != null && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) n++; }
            Debug.Log($"[SkiView] 6d2n7b lod2 shadows OFF ({why}) lod2_renderers_off={n} (unconditional; w1tiers={(SkiFoldInSwitches.W1Tiers ? 1 : 0)})");
        }

        static int CurLod211(LODGroup lg, Camera c, LOD[] lods)
        {
            var t = lg.transform; var s = t.lossyScale; float sz = lg.size * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            float dist = Vector3.Distance(c.transform.position, t.TransformPoint(lg.localReferencePoint));
            float h = c.orthographic ? sz / (2f * c.orthographicSize) : sz / (2f * Mathf.Max(dist, 1e-4f) * Mathf.Tan(0.5f * c.fieldOfView * Mathf.Deg2Rad));
            h *= QualitySettings.lodBias;
            for (int i = 0; i < lods.Length; i++) if (h >= lods[i].screenRelativeTransitionHeight) return i;
            return lods.Length;   // culled
        }
    }
}
