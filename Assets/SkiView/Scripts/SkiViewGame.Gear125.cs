using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>#125 runtime PBR SetA skin + conformed k11z_shipp_r3_m skinned Slalom/Jump gear
    /// (Vest, JumpVest, Shorts, Tournament Gloves) with live body + gear corrective blendshape drivers.</summary>
    public partial class SkiViewGame
    {
        bool Gear125GlovesReady => gearGloves125 != null;
        GameObject gearSlalomRoot125, gearJumpRoot125;
        SkinnedMeshRenderer gearVest125, gearJumpVest125, gearShorts125, gearGloves125;
        // 6d2j SKIVIEW_GEARLOD (Karthik 07:31): Nora lean3 gear-LOD file (c096586c) carries Vest/Gloves _LOD1/_LOD2 (shorts LOD0 only). They are folded per level into
        //   the root LODGroup (L0 = *_LOD0, L1 = *_LOD1, L2 = *_LOD2 + shorts); the LOD1/2 vest/gloves get the same gear corrective drive. Off (=0) or a file without _LODn = 6d2i behaviour.
        readonly List<SkinnedMeshRenderer>[] gearVestL6j = { new List<SkinnedMeshRenderer>(), new List<SkinnedMeshRenderer>(), new List<SkinnedMeshRenderer>() };
        readonly List<SkinnedMeshRenderer>[] gearShortsL6j = { new List<SkinnedMeshRenderer>(), new List<SkinnedMeshRenderer>(), new List<SkinnedMeshRenderer>() };   /* Nora 6d2n r2 Gear125_ShortsLOD_r2 */
        readonly List<SkinnedMeshRenderer>[] gearGlovesL6j = { new List<SkinnedMeshRenderer>(), new List<SkinnedMeshRenderer>(), new List<SkinnedMeshRenderer>() };
        static int gearLod6j = -1;
        static bool GearLodOn6j { get { if (gearLod6j < 0) { gearLod6j = System.Environment.GetEnvironmentVariable("SKIVIEW_GEARLOD") == "0" ? 0 : 1; Debug.Log("[SkiView] gearlod (vest/gloves _LOD1/_LOD2 folded into the root LODGroup) " + (gearLod6j == 1 ? "ON" : "OFF") + " (SKIVIEW_GEARLOD), 6d2j"); } return gearLod6j == 1; } }
        static int GearLodIdx6j(string n) { return n.EndsWith("_LOD1") ? 1 : n.EndsWith("_LOD2") ? 2 : 0; }
        SkierCorrectiveShapes gearBodyCorr125;
        Transform gearHips125, gearSpine1_125, gearSpine2_125, gearLUL125, gearLLL125, gearRUL125, gearRLL125;
        Transform gearLSh125, gearRSh125, gearLUA125, gearLLA125, gearRUA125, gearRLA125;
        Vector3 gearChestFwdLocal125 = Vector3.forward;
        bool gear125Tried;
        // 6d2l ARMPITR211 (Nora lean3d, Karthik 9:33 #3 / Justin face f1 shoulder): body key SK_armpit_R_corrective (appended last: LOD0 idx 15, LOD1 idx 7,
        // LOD2 none), driven from the same up/lr/fw frame as armEase: w = Smooth(-fwdR, 25, 35) * 100 (R upper arm swept back >= 35 deg -> 100).
        // Off: env SKIVIEW_ARMPITR211=0 or arg -noarmpitR. Default ON.
        const string ARMPITR_KEY211 = "SK_armpit_R_corrective";
        static int armpitR211 = -1;
        static bool ArmpitROn211 { get { if (armpitR211 < 0) { bool off = System.Environment.GetEnvironmentVariable("SKIVIEW_ARMPITR211") == "0" || System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-noarmpitR"); armpitR211 = off ? 0 : 1; if (DiagLog) Debug.Log("[SkiView] armpitR211 " + (off ? "OFF" : "ON") + " (body SK_armpit_R_corrective, w = Smooth(-fwdR, 25, 35)) (SKIVIEW_ARMPITR211 / -noarmpitR), 6d2l"); } return armpitR211 == 1; } }
        readonly List<SkinnedMeshRenderer> armpitSmr211 = new List<SkinnedMeshRenderer>(); readonly List<int> armpitIdx211 = new List<int>();
        Animator armpitAnim211; string armpitIdxTxt211 = ""; float armpitLastW211 = -1f, armpitNextLog211; int armpitLastFd211 = -1;
        void ArmpitR211(float fwdR)
        {
            if (!ArmpitROn211 || rig == null || rig.animator == null || float.IsNaN(fwdR)) return;
            if (armpitAnim211 != rig.animator)
            {
                armpitAnim211 = rig.animator; armpitSmr211.Clear(); armpitIdx211.Clear(); var sb = new System.Text.StringBuilder();
                foreach (var smr in rig.animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = smr.sharedMesh; if (m == null) continue; int ix = m.GetBlendShapeIndex(ARMPITR_KEY211); if (ix < 0) continue;
                    armpitSmr211.Add(smr); armpitIdx211.Add(ix); sb.Append(sb.Length > 0 ? " " : "").Append(smr.name.Contains("LOD1") ? "L1" : smr.name.Contains("LOD2") ? "L2" : smr.name.Contains("LOD0") ? "L0" : smr.name).Append('=').Append(ix);
                }
                armpitIdxTxt211 = sb.Length > 0 ? sb.ToString() : "none";
                if (DiagLog) Debug.Log("[SkiView] armpitR211 bound key=" + ARMPITR_KEY211 + " idx " + armpitIdxTxt211 + " on " + rig.animator.name);
                // 6d2m armpitR CHECK: per SMR under the rider, key index (Unity 0-based; Nora's Blender numbering counts Basis), non-zero delta count and max |delta|
                foreach (var smr in rig.animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = smr.sharedMesh; if (m == null) continue; int ix = m.GetBlendShapeIndex(ARMPITR_KEY211);
                    string st = "no-key";
                    if (ix >= 0) { var dv = new Vector3[m.vertexCount]; m.GetBlendShapeFrameVertices(ix, m.GetBlendShapeFrameCount(ix) - 1, dv, new Vector3[m.vertexCount], new Vector3[m.vertexCount]); int nz = 0; float mx = 0f; for (int k = 0; k < dv.Length; k++) { float d = dv[k].magnitude; if (d > 1e-5f) nz++; if (d > mx) mx = d; } st = string.Format(System.Globalization.CultureInfo.InvariantCulture, "idx={0}/{1} frames={2} nzVerts={3}/{4} maxDelta={5:0.0000}m", ix, m.blendShapeCount, m.GetBlendShapeFrameCount(ix), nz, m.vertexCount, mx); }
                    if (DiagLog) Debug.Log("[SkiView] armpitR211 CHECK smr=" + smr.name + " mesh=" + m.name + " " + st + " enabled=" + smr.enabled + " active=" + smr.gameObject.activeInHierarchy);
                }
            }
            float w = SkierCorrectiveShapes.Rank3CorrectivesPc ? SkierCorrectiveShapes.Smooth(-fwdR, 25f, 35f) * 100f : 0f;   // rank #3: armpitR211 off on phone/WebGL (write 0 so a prior weight does not stick)
            for (int i = 0; i < armpitSmr211.Count; i++) if (armpitSmr211[i] != null) armpitSmr211[i].SetBlendShapeWeight(armpitIdx211[i], w);
            if (armpitSmr211.Count == 0) return;
            bool fdOnA = false; int fdA = -1;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            fdOnA = fdOn211; fdA = fdAttempted211;   // FrameDump211 is dev-only
#endif
            bool dump = fdOnA && fdA != armpitLastFd211 && fdA <= 200;
            if (dump || (Mathf.Abs(w - armpitLastW211) >= 5f && Time.unscaledTime >= armpitNextLog211))
            {
                armpitLastFd211 = fdA; armpitLastW211 = w; armpitNextLog211 = Time.unscaledTime + 1f;
                if (DiagLog) Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[SkiView] armpitR211 ON key={0} idx {1} f={2} fwdR={3:0.0} w={4:0.0}", ARMPITR_KEY211, armpitIdxTxt211, fdOnA ? fdA.ToString() : "fc" + Time.frameCount, fwdR, w));
                if (dump && fdA <= 7) { var rb = new System.Text.StringBuilder(); for (int i = 0; i < armpitSmr211.Count; i++) { var s = armpitSmr211[i]; if (s == null) continue; rb.Append(' ').Append(s.name).Append(":vis=").Append(s.isVisible ? 1 : 0).Append(",en=").Append(s.enabled ? 1 : 0).Append(",w=").Append(s.GetBlendShapeWeight(armpitIdx211[i]).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)); } if (DiagLog) Debug.Log("[SkiView] armpitR211 CHECK f=" + fdA + rb); }   // 6d2m: which SMR renders and its weight readback
            }
        }

        struct GearShapeMap125
        {
            public SkinnedMeshRenderer smr;
            public int[] bodyIdx; // 8 SkierCorrectiveShapes.KeyNames
            public int hipTuck, bendFold, armEaseL, armEaseR, gripGloves;
        }
        readonly List<GearShapeMap125> gearMaps125 = new List<GearShapeMap125>();

        static Material BuildPbr125(Shader lit, string matName, string prefix, bool doubleSided)
        {
            var m = new Material(lit) { name = matName };
            var alb = Resources.Load<Texture2D>("Gear125/" + prefix + "_BaseColor_2k") ?? Resources.Load<Texture2D>("Gear125/Tex/" + prefix + "_BaseColor_2k");
            var nrm = Resources.Load<Texture2D>("Gear125/" + prefix + "_Normal_2k") ?? Resources.Load<Texture2D>("Gear125/Tex/" + prefix + "_Normal_2k");
            var ms = Resources.Load<Texture2D>("Gear125/" + prefix + "_MaskMS_2k") ?? Resources.Load<Texture2D>("Gear125/Tex/" + prefix + "_MaskMS_2k");
            m.SetColor("_BaseColor", Color.white);
            if (alb != null) m.SetTexture("_BaseMap", alb);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", 1f); }
            if (ms != null)
            {
                m.SetTexture("_MetallicGlossMap", ms);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", prefix.Contains("SetA") ? 0.78f : 0.85f);
                m.SetFloat("_Metallic", 1f);
            }
            else
            {
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Smoothness", 0.5f);
            }
            if (doubleSided) { m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; }
            if (matName == "M_125_Vest" && Vest6hOn) ApplyVest6h(m, ms != null, nrm != null);   /* 6d2i: SKIVIEW_VEST6H=0 = pre-6h vest values (maps stay) */   // 6h (Karthik 18:35): vest 0.65 lock dropped -> lean2b MaskMS.A
            return m;
        }

        /// <summary>6h vest (Karthik 18:35 CT 20 Nov: the global vest smoothness 0.65 lock is dropped). Stays URP Lit + MaskMS, no clear coat,
        /// no new keyword: tint white, metallic slider 1 x MaskMS.R (= 0), smoothness slider 1 x MaskMS.A (Nora lean2b ~0.20 dry, Colin-baked wet zone
        /// ~0.47 on the lower front + both lower flanks), normal scale 0.5, environment reflections ON (low smoothness kills them, fully off reads flat).</summary>
        static int vest6hOn = -1;
        static bool Vest6hOn { get { if (vest6hOn < 0) { vest6hOn = System.Environment.GetEnvironmentVariable("SKIVIEW_VEST6H") == "0" ? 0 : 1; Debug.Log("[SkiView] vest6h (Colin ApplyVest6h + Nora lean2b vest maps, envRefl ON) " + (vest6hOn == 1 ? "ON" : "OFF") + " (SKIVIEW_VEST6H), 6d2i"); } return vest6hOn == 1; } }
        static void ApplyVest6h(Material m, bool hasMs, bool hasNrm)
        {
            m.SetColor("_BaseColor", Color.white);
            if (hasMs) { m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 1f); if (m.HasProperty("_SmoothnessTextureChannel")) m.SetFloat("_SmoothnessTextureChannel", 0f); }
            if (hasNrm) m.SetFloat("_BumpScale", 0.5f);
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 1f); m.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 1f); m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            Debug.Log($"[SkiView] 6h vest M_125_Vest shader={m.shader.name} maskMS={hasMs} normal={hasNrm} smooth=1xMaskMS.A metallic=1xMaskMS.R bump=0.5 envRefl=ON (0.65 lock dropped)");
        }

        // PROPOSAL (Nora gear-wet shader-proposal-v1, NOT APPLIED, not compiled): G125 wet terms, LOD0 only.
        // SKIVIEW_G125WET unset or != "1" -> this block returns at once, no shader lookup, no material, no SetFloat:
        // the gear materials and renderers are exactly the pre-proposal ones (toggle off = bit-identical output).
        // No new keywords. Numbers (darken, smooth target, amount) come only from env until Justin grades them;
        // the shader defaults are identity (darken 1, target 0, amount 0).
        static int g125WetOn = -1;
        static bool G125WetOn { get { if (g125WetOn < 0) { g125WetOn = System.Environment.GetEnvironmentVariable("SKIVIEW_G125WET") == "1" ? 1 : 0; Debug.Log("[SkiView] g125wet (PROPOSAL gear wet, LOD0 only) " + (g125WetOn == 1 ? "ON" : "OFF") + " (SKIVIEW_G125WET)"); } return g125WetOn == 1; } }
        static float G125WetEnv(string key, float identity)
        {
            var s = System.Environment.GetEnvironmentVariable(key);
            float v; return (s != null && float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) ? Mathf.Clamp01(v) : identity;
        }
        /// <summary>Clone a built gear material onto the G125 wet shader. maskMode 0: MaskMS.G = wet mask, porous = constant (vest 0, shorts 1).
        /// maskMode 1: MaskMS.G = porous selector, wet = constant 1 x amount (gloves, F5/C8). MaskMS.B (= AO) stays unread.</summary>
        static Material G125WetClone(Material src, float maskMode, float porousConst)
        {
            if (src == null || !G125WetOn) return src;
            var sh = Shader.Find("SkiView/Gear125WetLit");
            if (sh == null) { Debug.LogWarning("[SkiView] g125wet: shader SkiView/Gear125WetLit missing -> LOD0 keeps URP Lit"); return src; }
            var m = new Material(src) { name = src.name + "_G125Wet" };
            m.shader = sh;
            m.SetFloat("_G125WetMaskMode", maskMode);
            m.SetFloat("_G125WetPorous", porousConst);
            m.SetFloat("_G125WetAmount", G125WetEnv("SKIVIEW_G125WET_AMOUNT", 0f));
            m.SetFloat("_G125WetPorousDarken", G125WetEnv("SKIVIEW_G125WET_DARKEN", 1f));
            m.SetFloat("_G125WetSmoothTarget", G125WetEnv("SKIVIEW_G125WET_SMOOTH", 0f));
            Debug.Log($"[SkiView] g125wet {m.name} mode={maskMode} porous={porousConst} amount={m.GetFloat("_G125WetAmount")} darken={m.GetFloat("_G125WetPorousDarken")} smoothTarget={m.GetFloat("_G125WetSmoothTarget")}");
            return m;
        }

        static GearShapeMap125 BuildGearMap125(SkinnedMeshRenderer smr)
        {
            var gm = new GearShapeMap125 { smr = smr, bodyIdx = new int[8], hipTuck = -1, bendFold = -1, armEaseL = -1, armEaseR = -1, gripGloves = -1 };
            var mesh = smr != null ? smr.sharedMesh : null;
            for (int k = 0; k < 8; k++) gm.bodyIdx[k] = mesh != null ? mesh.GetBlendShapeIndex(SkierCorrectiveShapes.KeyNames[k]) : -1;
            if (mesh != null)
            {
                gm.hipTuck = mesh.GetBlendShapeIndex("SK_hipFlex_tuck_Shorts");
                gm.bendFold = mesh.GetBlendShapeIndex("SK_bendFwd_fold_Vest");
                gm.armEaseL = mesh.GetBlendShapeIndex("SK_armhole_ease_Vest_L");
                gm.armEaseR = mesh.GetBlendShapeIndex("SK_armhole_ease_Vest_R");
                gm.gripGloves = mesh.GetBlendShapeIndex("SK_grip_bar_Gloves");
            }
            return gm;
        }

        // dev10 (Justin dev8 ruling): Nora gR20b F slalom gear (SkiView_Gear_Slalom_125_F 9a6370a9 + T_125_Vest_F maps) is DEFAULT ON for female athletes.
        // Kill switch: SKIVIEW_FGEAR=0 (env) or fgear 0 (arg) -> M slalom gear on every athlete (pre-dev10 look). Gender switch respawns the gear (FGearSync10).
        static int fgearOn10 = -1;
        static bool FGearOn10 { get { if (fgearOn10 < 0) { string v = System.Environment.GetEnvironmentVariable("SKIVIEW_FGEAR"); if (SkiViewArgs.Has("fgear")) v = SkiViewArgs.Get("fgear");
            fgearOn10 = (v == "0" || v == "off" || v == "false") || Resources.Load<GameObject>("Gear125/SkiView_Gear_Slalom_125_F") == null ? 0 : 1;
            Debug.Log("[SkiView] fgear dev10 (Nora gR20b F slalom gear for female athletes, default ON) " + (fgearOn10 == 1 ? "ON" : "OFF") + " (SKIVIEW_FGEAR)"); } return fgearOn10 == 1; } }
        bool gearIsF10;
        bool WantFGear10 { get { var A = Athletes; int i = Mathf.Clamp(AthleteIdx, 0, A.Length - 1); return FGearOn10 && A.Length > 0 && A[i].female; } }
        /// <summary>dev10: F vest colour per MetaHuman athlete (Justin): KESTREL teal #008080, LINNET plum #4A346E (legacy slots: SOFIA -> KESTREL, HANNAH -> LINNET). Other athletes keep vestA.</summary>
        public static Color FVestColor10(string athleteName, Color fallback)
        {
            string n = athleteName == null ? "" : athleteName.ToUpperInvariant();
            if (n.Contains("KESTREL") || n.Contains("SOFIA")) return new Color32(0x00, 0x80, 0x80, 0xFF);
            if (n.Contains("LINNET") || n.Contains("HANNAH")) return new Color32(0x4A, 0x34, 0x6E, 0xFF);
            return fallback;
        }
        /// <summary>dev10: called from SetAthlete before EnsureGear125. If the spawned slalom set (M/F) does not match the athlete, drop both gear roots
        /// (and their LODGroup entries) and respawn. No-op when the set already matches or the gear was never spawned.</summary>
        void FGearSync10()
        {
            if (!gear125Tried || WantFGear10 == gearIsF10 || rig == null || rig.animator == null) return;
            var root = rig.animator.transform; var lg = root.GetComponent<LODGroup>();
            if (lg != null)
            {
                var lods = lg.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                {
                    var keep = new List<Renderer>();
                    foreach (var r in lods[i].renderers) if (r != null && !(gearSlalomRoot125 != null && r.transform.IsChildOf(gearSlalomRoot125.transform)) && !(gearJumpRoot125 != null && r.transform.IsChildOf(gearJumpRoot125.transform))) keep.Add(r);
                    lods[i].renderers = keep.ToArray();
                }
                lg.SetLODs(lods);
            }
            foreach (var g in new[] { gearSlalomRoot125, gearJumpRoot125 }) if (g != null) { g.SetActive(false); g.transform.SetParent(null, false); Destroy0(g); }
            gearSlalomRoot125 = gearJumpRoot125 = null; gearVest125 = gearJumpVest125 = gearShorts125 = gearGloves125 = null; gear125Tried = false;
            Debug.Log("[SkiView] fgear dev10: athlete switch -> respawn gear as " + (WantFGear10 ? "F" : "M"));
            EnsureGear125(); SetGear125(jumpMode);
        }
        static Material BuildVestF8(Material mVest)
        {
            var m = new Material(mVest) { name = "M_125_Vest_F" };
            var alb = Resources.Load<Texture2D>("Gear125/T_125_Vest_F_BaseColor_2k"); var nrm = Resources.Load<Texture2D>("Gear125/T_125_Vest_F_Normal_2k");
            if (alb != null) m.SetTexture("_BaseMap", alb);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            var msk17 = Resources.Load<Texture2D>("Gear125/T_125_Vest_F_MaskMS_2k"); if (msk17 != null) { m.SetTexture("_MetallicGlossMap", msk17); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 0.78f); }   /* dev17 Nora NBSD-17: dedicated F MaskMS f9def5ec on the ea5dd9be F UVs (Colin r1 drops its 0.22 F constant when this is bound) */
            Debug.Log($"[SkiView] fgear dev8 M_125_Vest_F alb={(alb != null)} nrm={(nrm != null)} mask17={(msk17 != null)}");
            return m;
        }

        void EnsureGear125() { if (IsMHSkierPackage) { gear125Tried = true; return; } EnsureGear125_Impl(); } void EnsureGear125_Impl()
        {
            if (gear125Tried) return;
            gear125Tried = true;
            for (int k6 = 0; k6 < 3; k6++) { gearVestL6j[k6].Clear(); gearGlovesL6j[k6].Clear(); gearShortsL6j[k6].Clear(); }   /* 6d2j GEARLOD + r2 shorts */
            if (rig == null || rig.animator == null) return;
            var root = rig.animator.transform;
            // DUP-VEST-FIX: SkiViewBuilder / SkiViewBuilderLakes call game.Init() in edit mode and then SaveScene, so every built
            // scene already holds serialized SkiView_Gear_Slalom_125 / SkiView_Gear_Jump_125 copies under the rider (lake scenes
            // hold two). gear125Tried is not serialized, so the next Init spawns a fresh set on top and the baked vest, shorts and
            // gloves keep drawing (SetGear125 only toggles the fresh set). Drop the baked copies before spawning, like the r6b10
            // pre-baked hair/helmet hide in EnsureHair125.
            var baked125 = new List<GameObject>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t != root && (t.name == "SkiView_Gear_Slalom_125" || t.name == "SkiView_Gear_Jump_125")) baked125.Add(t.gameObject);
            foreach (var g in baked125)
            {
                if (g == null) continue;
                g.SetActive(false);
                g.transform.SetParent(null, false);
                Destroy0(g);
            }
            if (baked125.Count > 0) Debug.Log($"[SkiView] #125 gear: removed {baked125.Count} scene-baked gear root(s) before spawning");
            var lit = FindLitShader125();
            if (lit == null) return;

            var mSetA = BuildPbr125(lit, "M_125_SetA", "T_125_SetA", false);
            var mVest = BuildPbr125(lit, "M_125_Vest", "T_125_Vest", true);
            gearIsF10 = WantFGear10; var mVestF8 = gearIsF10 ? BuildVestF8(mVest) : null;   /* dev10: gR20b F slalom gear, default ON for female athletes (SKIVIEW_FGEAR=0 kill) */
            var mJumpVest = BuildPbr125(lit, "M_125_JumpVest", "T_125_JumpVest", true);
            var mShorts = BuildPbr125(lit, "M_125_Shorts", "T_125_Shorts", true);
            var mGloves = BuildPbr125(lit, "M_125_Gloves", "T_125_Gloves", false);
            Material mVestWet0 = null, mShortsWet0 = null, mGlovesWet0 = null;   /* PROPOSAL g125wet: built lazily only when SKIVIEW_G125WET=1 */

            // Bind SetA 2k PBR (head + tan wet body + hazel eyes) across all Body_LOD0/1/2 slots
            if (mSetA.GetTexture("_BaseMap") != null)
            {
                foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!smr.name.Contains("Body_LOD")) continue;
                    var arr = smr.sharedMaterials;
                    for (int i = 0; i < arr.Length; i++) arr[i] = mSetA;
                    smr.sharedMaterials = arr;
                }
            }

            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;

            // Spawn Slalom gear (Vest + Shorts + Gloves; strip debug Handle mesh)
            gearSlalomRoot125 = Spawn(mVestF8 != null ? "Gear125/SkiView_Gear_Slalom_125_F" : "Gear125/SkiView_Gear_Slalom_125", root, bones, r =>
            {
                if (r.name.Contains("Vest")) return mVestF8 ?? mVest;
                if (r.name.Contains("Shorts")) return mShorts;
                if (r.name.Contains("Gloves")) return mGloves;
                return null;
            });
            if (gearSlalomRoot125 != null)
            {
                var lgS = gearSlalomRoot125.GetComponent<LODGroup>(); if (lgS != null) { lgS.SetLODs(System.Array.Empty<LOD>()); lgS.enabled = false; Destroy0(lgS); }
                foreach (var r in gearSlalomRoot125.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name.Contains("Handle")) { r.enabled = false; Destroy0(r.gameObject); continue; }
                    if (r is SkinnedMeshRenderer sm)
                    {
                        int li6j = GearLodIdx6j(r.name);
                        if (li6j > 0 && !GearLodOn6j) { r.enabled = false; Destroy0(r.gameObject); continue; }   /* 6d2j: GEARLOD off -> drop LOD1/2 meshes (6d2i behaviour) */
                        if (li6j == 0 && G125WetOn)   /* PROPOSAL g125wet: LOD0 renderers only get the wet clone; LOD1/2 keep the shared URP Lit material */
                        {
                            var mats = sm.sharedMaterials;
                            for (int i = 0; i < mats.Length; i++)
                            {
                                if (mats[i] == mVest) mats[i] = mVestWet0 ?? (mVestWet0 = G125WetClone(mVest, 0f, 0f));
                                else if (mats[i] == mShorts) mats[i] = mShortsWet0 ?? (mShortsWet0 = G125WetClone(mShorts, 0f, 1f));
                                else if (mats[i] == mGloves) mats[i] = mGlovesWet0 ?? (mGlovesWet0 = G125WetClone(mGloves, 1f, 0f));
                            }
                            sm.sharedMaterials = mats;
                        }
                        if (r.name.Contains("Vest")) { gearVestL6j[li6j].Add(sm); if (li6j == 0) gearVest125 = sm; }
                        else if (r.name.Contains("Shorts")) { gearShortsL6j[li6j].Add(sm); if (li6j == 0) gearShorts125 = sm; }   /* r2 shorts per-LOD */
                        else if (r.name.Contains("Gloves")) { gearGlovesL6j[li6j].Add(sm); if (li6j == 0) gearGloves125 = sm; }
                    }
                }
            }

            // Spawn Jump gear (keep ONLY JumpVest_LOD0; strip duplicate Shorts/Gloves/Helmet/Handle)
            gearJumpRoot125 = Spawn("Gear125/SkiView_Gear_Jump_125", root, bones, r => r.name.Contains("JumpVest") ? mJumpVest : null);
            if (gearJumpRoot125 != null)
            {
                var lgJ = gearJumpRoot125.GetComponent<LODGroup>(); if (lgJ != null) { lgJ.SetLODs(System.Array.Empty<LOD>()); lgJ.enabled = false; Destroy0(lgJ); }
                foreach (var r in gearJumpRoot125.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name.Contains("JumpVest") && r is SkinnedMeshRenderer sm) gearJumpVest125 = sm;
                    else { r.enabled = false; Destroy0(r.gameObject); }
                }
            }

            gearMaps125.Clear();
            foreach (var sm in new[] { gearVest125, gearJumpVest125, gearShorts125, gearGloves125 })
                if (sm != null) gearMaps125.Add(BuildGearMap125(sm));
            bool lod6j = gearVestL6j[1].Count > 0 || gearGlovesL6j[1].Count > 0 || gearShortsL6j[1].Count > 0;
            if (lod6j) for (int k6 = 1; k6 < 3; k6++) { foreach (var sm in gearVestL6j[k6]) gearMaps125.Add(BuildGearMap125(sm)); foreach (var sm in gearGlovesL6j[k6]) gearMaps125.Add(BuildGearMap125(sm)); foreach (var sm in gearShortsL6j[k6]) gearMaps125.Add(BuildGearMap125(sm)); }

            // Rebuild unified LODGroup on root so gear renders cleanly across LOD0/1/2 without naked far-camera pop
            var lg = root.GetComponent<LODGroup>();
            if (lg != null && gearMaps125.Count > 0)
            {
                var lods = lg.GetLODs();
                if (lods != null && lods.Length >= 3)
                {
                    var l0 = new List<Renderer>(lods[0].renderers);
                    var l1 = new List<Renderer>(lods[1].renderers);
                    var l2 = new List<Renderer>(lods[2].renderers);
                    void AddUnique(List<Renderer> dst, Renderer rr) { if (rr != null && !dst.Contains(rr)) dst.Add(rr); }
                    if (lod6j)
                    {   /* 6d2j GEARLOD: per-level gear; a level with no authored mesh falls back to the next finer one */
                        var L6 = new[] { l0, l1, l2 };
                        for (int k6 = 0; k6 < 3; k6++)
                        {
                            int kv = k6; while (kv > 0 && gearVestL6j[kv].Count == 0) kv--; foreach (var g in gearVestL6j[kv]) AddUnique(L6[k6], g);
                            int kg = k6; while (kg > 0 && gearGlovesL6j[kg].Count == 0) kg--; foreach (var g in gearGlovesL6j[kg]) AddUnique(L6[k6], g);
                            int ks = k6; while (ks > 0 && gearShortsL6j[ks].Count == 0) ks--; foreach (var g in gearShortsL6j[ks]) AddUnique(L6[k6], g);   /* r2 shorts per-LOD */
                            if (gearShortsL6j[0].Count == 0) AddUnique(L6[k6], gearShorts125);
                            AddUnique(L6[k6], gearJumpVest125);
                        }
                        Debug.Log($"[SkiView] 6d2j gearlod: vest L0/L1/L2 {gearVestL6j[0].Count}/{gearVestL6j[1].Count}/{gearVestL6j[2].Count}, gloves {gearGlovesL6j[0].Count}/{gearGlovesL6j[1].Count}/{gearGlovesL6j[2].Count}, shorts {gearShortsL6j[0].Count}/{gearShortsL6j[1].Count}/{gearShortsL6j[2].Count} (Gear125_ShortsLOD_r2)");
                    }
                    else
                    {
                    foreach (var g in new Renderer[] { gearVest125, gearJumpVest125, gearShorts125, gearGloves125 }) { AddUnique(l0, g); AddUnique(l1, g); }
                    foreach (var g in new Renderer[] { gearVest125, gearJumpVest125, gearShorts125 }) AddUnique(l2, g);
                    }
                    lg.SetLODs(new[] { new LOD(lods[0].screenRelativeTransitionHeight, l0.ToArray()), new LOD(lods[1].screenRelativeTransitionHeight, l1.ToArray()), new LOD(lods[2].screenRelativeTransitionHeight, l2.ToArray()) });
                    lg.RecalculateBounds(); Lod2ShadowsOff6n7("gear125");   // 6d2n7b (Mateo FAIL): LOD2 casts no shadow, not gated on SKIVIEW_W1TIERS
                }
            }

            // Cache bones for Nora's k12 gear corrective drivers
            gearBodyCorr125 = rig.animator.GetComponent<SkierCorrectiveShapes>();
            bones.TryGetValue("mixamorig:Hips", out gearHips125);
            bones.TryGetValue("mixamorig:Spine1", out gearSpine1_125);
            bones.TryGetValue("mixamorig:Spine2", out gearSpine2_125);
            bones.TryGetValue("mixamorig:LeftUpLeg", out gearLUL125);
            bones.TryGetValue("mixamorig:LeftLeg", out gearLLL125);
            bones.TryGetValue("mixamorig:RightUpLeg", out gearRUL125);
            bones.TryGetValue("mixamorig:RightLeg", out gearRLL125);
            bones.TryGetValue("mixamorig:LeftShoulder", out gearLSh125);
            bones.TryGetValue("mixamorig:RightShoulder", out gearRSh125);
            bones.TryGetValue("mixamorig:LeftArm", out gearLUA125);
            bones.TryGetValue("mixamorig:LeftForeArm", out gearLLA125);
            bones.TryGetValue("mixamorig:RightArm", out gearRUA125);
            bones.TryGetValue("mixamorig:RightForeArm", out gearRLA125);
            if (gearSpine2_125 != null) gearChestFwdLocal125 = gearSpine2_125.InverseTransformDirection(root.forward);

            Debug.Log($"[SkiView] #125 gear ready: vest={(gearVest125 != null)} jumpVest={(gearJumpVest125 != null)} shorts={(gearShorts125 != null)} gloves={(gearGloves125 != null)}");
        }

        void SetGear125(bool jump)
        {
            EnsureGear125();
            if (gearVest125 != null) gearVest125.enabled = !jump;
            for (int k6 = 1; k6 < 3; k6++) foreach (var v in gearVestL6j[k6]) if (v != null) v.enabled = !jump;   /* 6d2j GEARLOD */
            if (gearJumpVest125 != null) gearJumpVest125.enabled = jump;
        }

        void UpdateGear125()
        {
            if (!gear125Tried) EnsureGear125();
            if (gearMaps125.Count == 0) return;
            if (gearBodyCorr125 == null && rig != null && rig.animator != null) gearBodyCorr125 = rig.animator.GetComponent<SkierCorrectiveShapes>();

            float wHipTuck = 0f, wArmL = 0f, wArmR = 0f, fwdR211 = float.NaN;
            if (gearHips125 != null && gearSpine1_125 != null && gearLUL125 != null && gearLLL125 != null && gearRUL125 != null && gearRLL125 != null)
            {
                Vector3 sp = (gearSpine1_125.position - gearHips125.position).normalized;
                Vector3 thL = (gearLLL125.position - gearLUL125.position).normalized;
                Vector3 thR = (gearRLL125.position - gearRUL125.position).normalized;
                float hfx = Mathf.Max(180f - Vector3.Angle(sp, thL), 180f - Vector3.Angle(sp, thR));
                wHipTuck = SkierCorrectiveShapes.Smooth(hfx, 10f, 40f) * 100f;
            }
            if (gearHips125 != null && gearSpine2_125 != null && gearLSh125 != null && gearRSh125 != null && gearLUA125 != null && gearLLA125 != null && gearRUA125 != null && gearRLA125 != null)
            {
                Vector3 up = (gearSpine2_125.position - gearHips125.position).normalized;
                Vector3 lr = (gearLSh125.position - gearRSh125.position).normalized;
                Vector3 fw = Vector3.Cross(up, lr);
                if (fw.sqrMagnitude > 1e-6f) fw.Normalize();
                else fw = gearSpine2_125.TransformDirection(gearChestFwdLocal125).normalized;
                if (Vector3.Dot(fw, gearSpine2_125.TransformDirection(gearChestFwdLocal125)) < 0f) fw = -fw;

                Vector3 arL = (gearLLA125.position - gearLUA125.position).normalized;
                Vector3 arR = (gearRLA125.position - gearRUA125.position).normalized;
                float fwdL = Mathf.Asin(Mathf.Clamp(Vector3.Dot(arL, fw), -1f, 1f)) * Mathf.Rad2Deg;
                float fwdR = Mathf.Asin(Mathf.Clamp(Vector3.Dot(arR, fw), -1f, 1f)) * Mathf.Rad2Deg;
                wArmL = SkierCorrectiveShapes.Smooth(fwdL, 10f, 25f) * 100f;
                wArmR = SkierCorrectiveShapes.Smooth(fwdR, 10f, 25f) * 100f;
                fwdR211 = fwdR;
            }
            ArmpitR211(fwdR211);   // 6d2l ARMPITR211
            float wGrip = mode == Mode.Fallen ? 0f : 100f;

            for (int m = 0; m < gearMaps125.Count; m++)
            {
                var gm = gearMaps125[m];
                if (gm.smr == null || !gm.smr.enabled) continue;
                // Rank #3: gate SK_* Last[] copies, hipTuck, bendFold, armEaseL/R off on phone/WebGL.
                // gripGloves is SK_grip_bar_Gloves, the grip pose (wGrip = 100, or 0 if Fallen), not a body corrective. Always write wGrip.
                bool rank3Pc = SkierCorrectiveShapes.Rank3CorrectivesPc;
                if (gearBodyCorr125 != null)
                {
                    for (int k = 0; k < 8; k++)
                    {
                        int bi = gm.bodyIdx[k];
                        if (bi >= 0) gm.smr.SetBlendShapeWeight(bi, rank3Pc ? gearBodyCorr125.Last[k] * 100f : 0f);
                    }
                }
                if (gm.hipTuck >= 0) gm.smr.SetBlendShapeWeight(gm.hipTuck, rank3Pc ? wHipTuck : 0f);
                if (gm.bendFold >= 0) gm.smr.SetBlendShapeWeight(gm.bendFold, rank3Pc ? wHipTuck : 0f);
                if (gm.armEaseL >= 0) gm.smr.SetBlendShapeWeight(gm.armEaseL, rank3Pc ? wArmL : 0f);
                if (gm.armEaseR >= 0) gm.smr.SetBlendShapeWeight(gm.armEaseR, rank3Pc ? wArmR : 0f);
                if (gm.gripGloves >= 0) gm.smr.SetBlendShapeWeight(gm.gripGloves, wGrip);
            }
            HbDiag12();   // r12 headbody A/B diag (Diego): SKIVIEW_HBDIAG=1 logs Last[] vs gear/body SK_* weights; SKIVIEW_HBDIAG_HIDEVEST=1 hides vest SMRs. Unset = no-op.
        }
        static int hbDiag12 = -1, hbHideVest12 = -1, hbZeroSk12 = -1; float hbNext12 = 2f; int hbCount12;
        void HbDiag12()
        {
            if (hbDiag12 < 0) { hbDiag12 = System.Environment.GetEnvironmentVariable("SKIVIEW_HBDIAG") == "1" ? 1 : 0; hbHideVest12 = System.Environment.GetEnvironmentVariable("SKIVIEW_HBDIAG_HIDEVEST") == "1" ? 1 : 0; }
            if (hbZeroSk12 < 0) hbZeroSk12 = System.Environment.GetEnvironmentVariable("SKIVIEW_HBDIAG_ZEROSK") == "1" ? 1 : 0;
            if (hbZeroSk12 == 1 && skier != null)
                foreach (var zs in skier.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if (zs == null || zs.sharedMesh == null || zs.name.IndexOf("Body", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    for (int k = 0; k < 8; k++) { int bi = zs.sharedMesh.GetBlendShapeIndex(SkierCorrectiveShapes.KeyNames[k]); if (bi >= 0 && zs.GetBlendShapeWeight(bi) != 0f) zs.SetBlendShapeWeight(bi, 0f); }
                }
            if (hbDiag12 == 0 && hbHideVest12 == 0) return;
            if (hbHideVest12 == 1)
                for (int m = 0; m < gearMaps125.Count; m++) { var gm = gearMaps125[m]; if (gm.smr == null || !gm.smr.enabled) continue; var mm = gm.smr.sharedMaterial; if (mm != null && mm.name.IndexOf("Vest", System.StringComparison.OrdinalIgnoreCase) >= 0) { gm.smr.enabled = false; Debug.Log("[SkiView] hbdiag12 hid vest SMR " + gm.smr.name + " mat " + mm.name); } }
            if (hbDiag12 == 0 || hbCount12 >= 8 || Time.timeSinceLevelLoad < hbNext12) return;
            hbNext12 = Time.timeSinceLevelLoad + 1.5f; hbCount12++;
            var sb = new System.Text.StringBuilder(); var inv = System.Globalization.CultureInfo.InvariantCulture;
            sb.Append("[SkiView] hbdiag12 t=").Append(Time.timeSinceLevelLoad.ToString("0.0", inv)).Append(" mode=").Append(mode).Append(" Last[]");
            if (gearBodyCorr125 != null) for (int k = 0; k < 8; k++) sb.Append(' ').Append(SkierCorrectiveShapes.KeyNames[k].Replace("SK_", "")).Append('=').Append(gearBodyCorr125.Last[k].ToString("0.000", inv)); else sb.Append(" (no corrective component)");
            for (int m = 0; m < gearMaps125.Count; m++)
            {
                var gm = gearMaps125[m]; if (gm.smr == null) continue;
                sb.Append(" | gear ").Append(gm.smr.name).Append(gm.smr.enabled ? "" : "(off)").Append(" SK:");
                for (int k = 0; k < 8; k++) { int bi = gm.bodyIdx[k]; sb.Append(' ').Append(bi >= 0 ? gm.smr.GetBlendShapeWeight(bi).ToString("0.0", inv) : "-"); }
                if (gm.hipTuck >= 0) sb.Append(" hipTuck=").Append(gm.smr.GetBlendShapeWeight(gm.hipTuck).ToString("0.0", inv));
                if (gm.armEaseL >= 0) sb.Append(" easeL=").Append(gm.smr.GetBlendShapeWeight(gm.armEaseL).ToString("0.0", inv));
                if (gm.armEaseR >= 0) sb.Append(" easeR=").Append(gm.smr.GetBlendShapeWeight(gm.armEaseR).ToString("0.0", inv));
            }
            if (skier != null)
                foreach (var smr in skier.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (smr == null || smr.name.IndexOf("Body", System.StringComparison.OrdinalIgnoreCase) < 0 || smr.sharedMesh == null) continue;
                    var me = smr.sharedMesh; sb.Append(" | body ").Append(smr.name).Append(smr.enabled && smr.gameObject.activeInHierarchy ? "" : "(off)").Append(" shapes=").Append(me.blendShapeCount).Append(" SK:");
                    int nsk = 0; for (int k = 0; k < 8; k++) { int bi = me.GetBlendShapeIndex(SkierCorrectiveShapes.KeyNames[k]); if (bi >= 0) { nsk++; sb.Append(' ').Append(smr.GetBlendShapeWeight(bi).ToString("0.0", inv)); } else sb.Append(" -"); }
                }
            Debug.Log(sb.ToString());
        }
    }
}
