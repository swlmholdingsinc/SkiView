// #125 Colin WIP grades (skier-side only; gameplay camera defaults and lake sun untouched)
using UnityEngine;
namespace SkiView
{
    public partial class SkiViewGame
    {
        public static readonly Color VEST125 = new Color(0.86f, 0.66f, 0.06f);   // plain saturated safety yellow, no logos: mid value, reads against water and tree line
        Transform contactShadow; Material contactMat; readonly System.Collections.Generic.List<(Transform g, Transform hand, Transform tip)> gloves125 = new System.Collections.Generic.List<(Transform, Transform, Transform)>();

        bool colinGearDone;

        // redesign-20261113 (Colin, D1/D4/D5/WET-01): one setup for every SkiView/HumanSkin material (body _sss clones, SV_Head, Body_LOD resync).
        // MaskMS (D4): R metallic 0, G detail/pore weight, B thickness/transmission, A smoothness. _Smoothness 1.0 so MaskMS.A is the authored value.
        public const float SKIN125_WET_REST = 0.80f;   // lookfix6 Holly v2: 0.80 with wet-env shader patch (was 0.65). WET-01 rest wetSpec (fall 1.0, decay 0.08/s: driver not in this patch). lookfix6 Holly Skin III-IV: 0.65 (was 0.45)
        public const float SKIN125_SSS = 0.60f, SKIN125_BODY_SMOOTH = 0.95f;   // lookfix6 Holly: SSS 0.60 (was 0.90); v5 body _Smoothness 0.95 (SV_Head stays 1.0)
        public static bool Skin125NoHeadClip = false;  // redesign 7: true only on the redesigned rigs (Justin S-3); 208 rig keeps its cranium clip
        // Tier gate for the one extra sample (WET-01 sheet). PROPOSED for Mateo: on for PC and high phones, off on WebGL and mid/low phones (<6 GB RAM proxy).
        static int skin125DetailState = -1;   // lazy: no Unity API calls in static initializers
        public static bool Skin125DetailOn
        {
            get { if (skin125DetailState < 0) skin125DetailState = Application.platform != RuntimePlatform.WebGLPlayer && (!Application.isMobilePlatform || SystemInfo.systemMemorySize >= 6000) ? 1 : 0; return skin125DetailState == 1; }
            set { skin125DetailState = value ? 1 : 0; }
        }
        static Texture2D skin125WetSheet; static bool skin125WetSheetTried;
        // rev2 tier split (Mateo 3:21 AM): PC/High RP asset = PC path (APV, V3 wet maps); everything else (phones, WebGL, tablets on phone profile) = phone path.
        static int skin125PcState = -1;
        public static bool Skin125PcTier
        {
            get { if (skin125PcState < 0) { var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline; skin125PcState = rp != null && rp.name.StartsWith("PC") ? 1 : 0; } return skin125PcState == 1; }
            set { skin125PcState = value ? 1 : 0; }
        }
        static Texture2D skin125WetNM, skin125WetN, skin125WetM; static bool skin125WetTried;
        /// <summary>rev2: PC skin renderers use Simple reflection probes (no blending) so PC stays at 8 samples with APV (Mateo cap).</summary>
        public static void SkinRenderer125(Renderer r)
        {
            if (r != null && Skin125PcTier) r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Simple;
        }
        public static void ApplySkinRedesign125(Material sm, Texture maskMS)
        {
            if (sm == null) return;
            if (Skin125PcTier) Shader.EnableKeyword("SV_SKIN_PC"); else Shader.DisableKeyword("SV_SKIN_PC");
            if (maskMS != null && sm.HasProperty("_MetallicGlossMap")) sm.SetTexture("_MetallicGlossMap", maskMS);
            // rev2: MaskMS.R = cavity x AO on Holly's V3 pack (phoneAO / cavAO maps); legacy SetA/SV_Head maps keep R unused (occlusion 1)
            var boundMask = sm.HasProperty("_MetallicGlossMap") ? sm.GetTexture("_MetallicGlossMap") : null;
            bool cavPack = boundMask != null && (boundMask.name.Contains("phoneAO") || boundMask.name.Contains("cavAO"));
            if (sm.HasProperty("_CavityFromR")) sm.SetFloat("_CavityFromR", cavPack ? 1f : 0f);
            // rev2: PC-only V3 wet slots (Resources/SkinV3). Packed WetNM (RG normal, B film, A droplets) preferred: one lookup.
            if (sm.HasProperty("_WetMaps"))
            {
                if (!skin125WetTried && Skin125PcTier)
                {
                    skin125WetTried = true;
                    skin125WetNM = Resources.Load<Texture2D>("SkinV3/T_SkiView_V3skier_Skin_WetNM_2k");
                    skin125WetN = Resources.Load<Texture2D>("SkinV3/T_SkiView_V3skier_Skin_WetNormal_2k");
                    skin125WetM = Resources.Load<Texture2D>("SkinV3/T_SkiView_V3skier_Skin_WetMask_2k");
                }
                bool packed = Skin125PcTier && skin125WetNM != null;
                bool split = Skin125PcTier && !packed && skin125WetN != null && skin125WetM != null;
                if (packed) sm.SetTexture("_WetNormal", skin125WetNM);
                else if (split) { sm.SetTexture("_WetNormal", skin125WetN); sm.SetTexture("_WetMask", skin125WetM); }
                sm.SetFloat("_WetMaps", packed || split ? 1f : 0f);
                sm.SetFloat("_WetMaskPacked", packed ? 1f : 0f);
            }
            if (sm.HasProperty("_Smoothness")) sm.SetFloat("_Smoothness", 1.0f);
            if (sm.HasProperty("_Metallic")) sm.SetFloat("_Metallic", 0f);   // rev2: always 0 on skin (shader ignores it too)
            if (sm.HasProperty("_Wetness")) sm.SetFloat("_Wetness", SKIN125_WET_REST);
            if (sm.HasProperty("_SSSStrength")) sm.SetFloat("_SSSStrength", SKIN125_SSS);
            if (sm.HasProperty("_PoreStrength")) sm.SetFloat("_PoreStrength", 0f);   // 210 (Justin+Colin): baked pores replace procedural. rev2 spec D5 had 0.15 x MaskMS.G; 210 wins (rev2-on210)
            if (sm.HasProperty("_BumpScale")) sm.SetFloat("_BumpScale", 1.0f);
            if (sm.HasProperty("_Wrap")) sm.SetFloat("_Wrap", 0.30f);
            if (sm.HasProperty("_TransTint")) sm.SetColor("_TransTint", new Color(1.6f, 0.55f, 0.30f, 1f));
            if (sm.HasProperty("_AmbientGain")) sm.SetFloat("_AmbientGain", 1.0f);
            if (sm.HasProperty("_AmbientFloor")) sm.SetVector("_AmbientFloor", new Vector4(0.025f, 0.022f, 0.025f, 0f));
            if (!skin125WetSheetTried) { skin125WetSheetTried = true; skin125WetSheet = Resources.Load<Texture2D>("SkinWet125/T_SkiView_WetSheet_Normal_512"); }
            if (sm.HasProperty("_DetailScale"))
            {
                bool on = Skin125DetailOn && skin125WetSheet != null;
                if (on) { sm.SetTexture("_DetailNormalMap", skin125WetSheet); sm.SetFloat("_DetailTiling", 4f); }
                sm.SetFloat("_DetailScale", on ? 0.45f : 0f);   // 0 = branch skips the sample (fallback: Holly S1TEST sheet baked into the 2k normal)
            }
            if (Skin125NoHeadClip && sm.HasProperty("_ClipHeadUV")) sm.SetFloat("_ClipHeadUV", 0f);
        }

        public Shader FindLitShader125()
        {
            var rm = Resources.Load<Material>("Materials125/RuntimeLit125");
            if (rm != null && rm.shader != null) return rm.shader;
            var s = Shader.Find("Universal Render Pipeline/Lit");
            if (s != null) return s;
            if (skier != null)
                foreach (var r in skier.GetComponentsInChildren<Renderer>(true))
                    if (r != null && r.sharedMaterial != null && r.sharedMaterial.shader != null) return r.sharedMaterial.shader;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (r != null && r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Lit")) return r.sharedMaterial.shader;
            return Shader.Find("Sprites/Default");
        }

        static Mesh BuildQuadMesh125()
        {
            var m = new Mesh { name = "ContactShadowQuad125" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            m.normals = new[] { -Vector3.forward, -Vector3.forward, -Vector3.forward, -Vector3.forward };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            return m;
        }

        void ApplyColin125()
        {
            if (rig != null && rig.animator != null) colinGearDone = true;
            // (a) vest recolour: every procedural vest panel goes to one plain colour (strap/buckle stay)
            int nV = 0; var seen = new System.Text.StringBuilder();
            if (skier != null)
                foreach (var r in skier.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = r.sharedMaterials; bool ch = false;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        var m = ms[i]; if (m == null || m.name.StartsWith("M_125_") || m.name.EndsWith("_C125") || !m.name.StartsWith("Vest") || m.name.Contains("Strap") || m.name.Contains("Buckle")) continue;
                        var n = new Material(m) { name = m.name + "_C125" }; bool wet = m.name.Contains("Wet");
                        Color c = wet ? VEST125 * 0.82f : VEST125; c.a = 1f;
                        if (n.HasProperty("_BaseColor")) n.SetColor("_BaseColor", c); if (n.HasProperty("_Color")) n.SetColor("_Color", c);
                        if (n.HasProperty("_BaseMap")) n.SetTexture("_BaseMap", null);
                        ms[i] = n; ch = true;
                    }
                    if (ch) { r.sharedMaterials = ms; nV++; }
                    foreach (var m in r.sharedMaterials) if (m != null) seen.Append(r.name).Append(':').Append(m.name).Append(r.enabled && r.gameObject.activeInHierarchy ? "" : "(off)").Append(' ');
                }
            Debug.Log($"[K125] colin vest recoloured renderers={nV} mats: {seen}");
            // PM: slalom rear boot ~3° toes-out (was 12°), front 0°. Scene is prebuilt, so set it at runtime too.
            if (rig != null && rig.rearBoot != null) { var e = rig.rearBoot.localEulerAngles; float y = Mathf.DeltaAngle(0f, e.y); rig.rearBoot.localEulerAngles = new Vector3(e.x, y == 0f ? 3f : Mathf.Sign(y) * 3f, e.z); }
            if (rig != null && rig.frontBoot != null) { var e = rig.frontBoot.localEulerAngles; rig.frontBoot.localEulerAngles = new Vector3(e.x, 0f, e.z); }
            // HANDLE-GRIP-SPEC: 0.330 m handle, 2.70 cm grip (prebuilt scene, so also at runtime); hands spread on the longer bar
            if (handle != null && handle.GetComponent<MeshFilter>() != null) handle.localScale = new Vector3(0.027f, 0.165f, 0.027f);
            if (rig != null) rig.handHalf = 0.10f;
            // Gloves fallback when stage2c skinned gloves aren't active
            if (!Gear125GlovesReady && rig != null && rig.animator != null)
            {
                var litSh = FindLitShader125();
                if (litSh != null)
                    foreach (var hb in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                    {
                        var h = rig.animator.GetBoneTransform(hb); if (h == null || gloves125.Exists(x => x.hand == h)) continue;
                        var fing = rig.animator.GetBoneTransform(hb == HumanBodyBones.LeftHand ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                        Vector3 tip = fing != null ? fing.position : h.position + h.up * 0.09f; Vector3 d = tip - h.position; float len = Mathf.Max(0.07f, d.magnitude * 1.7f);
                        var g = GameObject.CreatePrimitive(PrimitiveType.Capsule); g.name = "Glove125"; Destroy0(g.GetComponent<Collider>());
                        g.transform.SetParent(h, false); g.transform.position = h.position + d * 0.55f; g.transform.rotation = Quaternion.FromToRotation(Vector3.up, d.sqrMagnitude > 1e-6f ? d.normalized : h.up) * Quaternion.identity;
                        Vector3 ls = h.lossyScale; g.transform.localScale = new Vector3(0.085f / ls.x, len * 0.5f / ls.y, GLOVE125_THICK / ls.z);
                        var gm = new Material(litSh) { name = "Glove125" }; gm.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.10f)); if (gm.HasProperty("_Smoothness")) gm.SetFloat("_Smoothness", 0.40f);   // redesign D7: knit back wet 0.40 (was 0.35); zoned palm/back values ride the Set B glove MaskMS.A
                        g.GetComponent<MeshRenderer>().sharedMaterial = gm; g.transform.SetParent(skier, true); gloves125.Add((g.transform, h, fing));
                    }
            }
            // AAA Penner SSS wet skin on exposed body (arms/legs/neck) — NBA2K/EA dual-lobe wetness
            {
                var skinProto = Resources.Load<Material>("Materials125/HumanSkin125");
                if (skinProto != null && rig != null)
                {
                    foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
                    {
                        string n = r.name.ToLowerInvariant();
                        if (!(n.Contains("skin") || n.Contains("body") || n.Contains("arm") || n.Contains("leg") || n.Contains("calf") || n.Contains("neck"))) continue;
                        if (n.Contains("rash") || n.Contains("vest") || n.Contains("short") || n.Contains("glove") || n.Contains("boot") || n.Contains("hair") || n.Contains("helmet") || n.Contains("SV_Head")) continue;
                        if (IsMHSkierPackage) continue; // Holly 6.2(d): use package M_MHSkier_Body directly, no _sss HumanSkin swap
                        var mats = r.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++)
                        {
                            var src = mats[i]; if (src == null) continue;
                            // Only retarget likely skin materials (not fabric)
                            string mn = src.name.ToLowerInvariant();
                            if (mn.Contains("vest") || mn.Contains("fabric") || mn.Contains("short") || mn.Contains("rash")) continue;
                            var sm = new Material(skinProto) { name = src.name + "_sss" };
                            CopyWetSkinMaps(src, sm);   // 210: also copy MaskMS / _MetallicGlossMap (wet-skin smoothness)
                            // redesign D1 (rev2-on210): MaskMS is already bound by CopyWetSkinMaps (210); _Smoothness 1.0 (was 0.25, effective 0.36 = near-matte), wet rest 0.45 (was 0.25), _PoreStrength 0 (210)
                            ApplySkinRedesign125(sm, null);
                            // 210: when Nora's roster body (built-in head) is bound, do not clip the cranium. Legacy 125 + SV_Head still clips.
                            // rev2: redesigned rigs (Skin125NoHeadClip) do not clip either.
                            if (r.name.Contains("Body_LOD") && sm.HasProperty("_ClipHeadUV"))
                            {
                                if (RosterHeadOn || Skin125NoHeadClip) sm.SetFloat("_ClipHeadUV", 0f);
                                else { sm.SetFloat("_ClipHeadUV", 1f); var shc = r.GetComponentInParent<SkierHeadClip>(); if (shc != null && !shc.mats.Contains(sm)) shc.mats.Add(sm); }
                            }
                            mats[i] = sm;
                        }
                        r.sharedMaterials = mats;
                        SkinRenderer125(r);   // rev2: Simple probes on PC skin
                    }
                }
            }
            // (b) Spray wall: never cap sheet or rooster vertical velocity (only the legs/BootSpray clamp below is capped).
            // Wall height is NOT set here. The buoy-turn wall is SkiSpray.TurnWall125 (turnwall + turnwall-b); its per-rope dense-wall
            // heights (2.0-3.5 m, scaled by rope length and boat speed) come from measured footage, the source of truth:
            // ray/turnwall-20261110/b/footage_wall_b.csv (Karthik, Nov 10: real footage wins). The old "12-17 ft" (3.7-5.2 m) target is retired.
            foreach (var sp in FindObjectsByType<SkiSpray>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                foreach (var ps in new[] { sp.sheet, sp.rooster })
                    if (ps != null) { var lv = ps.limitVelocityOverLifetime; lv.enabled = false; }
                if (sp.legs != null)
                {
                    var lv = sp.legs.limitVelocityOverLifetime; lv.enabled = true; lv.separateAxes = true; lv.space = ParticleSystemSimulationSpace.World;
                    lv.limitX = new ParticleSystem.MinMaxCurve(20f); lv.limitY = new ParticleSystem.MinMaxCurve(3.2f); lv.limitZ = new ParticleSystem.MinMaxCurve(20f); lv.dampen = 1f;
                }
            }
            // (c) contact shadow quad on the water (procedural mesh: zero MeshCollider / stripping dependency)
            if (contactShadow == null)
            {
                var go = GameObject.Find("ContactShadow125") ?? new GameObject("ContactShadow125");
                contactShadow = go.transform;
                var mf = go.GetComponent<MeshFilter>() ?? go.AddComponent<MeshFilter>(); mf.sharedMesh = BuildQuadMesh125();
                var mr = go.GetComponent<MeshRenderer>() ?? go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) { float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f; float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)); tex.SetPixel(x, y, new Color(0, 0, 0, a * a * 0.55f)); }
                tex.Apply();
                var baseMat = Resources.Load<Material>("Materials125/ContactShadow125");
                var sh = baseMat != null && baseMat.shader != null ? baseMat.shader : (Shader.Find("SkiView/ContactShadow") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit"));
                if (sh != null)
                {
                    contactMat = baseMat != null ? new Material(baseMat) { name = "ContactShadow125" } : new Material(sh) { name = "ContactShadow125" };
                    if (contactMat.HasProperty("_BaseMap")) contactMat.SetTexture("_BaseMap", tex);
                    if (contactMat.HasProperty("_MainTex")) contactMat.SetTexture("_MainTex", tex);
                    if (contactMat.HasProperty("_BaseColor")) contactMat.SetColor("_BaseColor", Color.white);
                    if (contactMat.HasProperty("_Color")) contactMat.SetColor("_Color", Color.white);
                    // SPRAYCOL-211: 2995 = after the lake (Transparent-10, ZWrite On) and before the spray (3000). At 3001 the blob was drawn
                    // over every spray particle in front of it (spray is ZWrite Off), so it showed through the turn wall as a dark smudge.
                    contactMat.renderQueue = 2995;
                    mr.sharedMaterial = contactMat;
                }
                else
                {
                    mr.enabled = false;
                }
            }
        }
        const float GLOVE125_THICK = 0.062f;
        static void Destroy0(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        public Vector3 GlovePos125(int i) => i < gloves125.Count && gloves125[i].g != null ? gloves125[i].g.position : Vector3.zero;
        void UpdateContactShadow125()
        {
            if (!colinGearDone) ApplyColin125();
            foreach (var (gt, h, tip) in gloves125)
            {
                if (gt == null || h == null) continue; Vector3 d = (tip != null ? tip.position : h.position + h.up * 0.08f) - h.position;
                if (d.sqrMagnitude < 1e-6f) d = h.up * 0.08f; float len = Mathf.Clamp(d.magnitude * 1.8f, 0.09f, 0.16f);
                gt.position = h.position + d * 0.5f; gt.rotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                Vector3 ps = gt.parent != null ? gt.parent.lossyScale : Vector3.one; gt.localScale = new Vector3(0.075f / ps.x, len * 0.5f / ps.y, GLOVE125_THICK / ps.z);
            }
            if (contactShadow == null || skier == null) return;
            bool show = contactMat != null && mode != Mode.Fallen && (mode != Mode.Jump || jphase != JPhase.Flight);
            contactShadow.gameObject.SetActive(show); if (!show) return;
            Vector3 f = skier.forward; f.y = 0f; if (f.sqrMagnitude < 1e-6f) f = Vector3.forward; f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f);
            float lean = Mathf.Clamp(leanRightDeg, -60f, 60f);
            Vector3 p = skier.position + r * (Mathf.Sin(lean * Mathf.Deg2Rad) * 0.35f); p.y = 0.012f;
            contactShadow.position = p;
            contactShadow.rotation = Quaternion.LookRotation(Vector3.down, f);
            contactShadow.localScale = new Vector3(0.55f + Mathf.Abs(lean) / 60f * 0.3f, mode == Mode.Jump ? 2.2f : 1.9f, 1f);
        }
    }
}
