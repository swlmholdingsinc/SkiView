using UnityEngine;
namespace SkiView
{
    /// <summary>210 roster: KESTREL / LINNET / OSPREY / HARRIER. Bodies, gear and pre-rendered
    /// portraits load from Resources/SkierRoster/&lt;ID&gt;/ when present (Nora HANDOFF_v3.1; hair later from Holly).
    /// FBX stay at scale 1.0; height is applied as a uniform rig.transform.localScale. No wetsuit:
    /// board shorts, vest (jump vest in jump), gloves and wet bare skin only.</summary>
    public partial class SkiViewGame
    {
        public const string RosterResourceRoot = "SkierRoster";
        public static readonly string[] RosterIds = { "KESTREL", "LINNET", "OSPREY", "HARRIER" };
        public static readonly float[] RosterScale = { 0.950f, 0.930f, 1.045f, 1.015f };
        public static readonly bool[] RosterFemale = { true, true, false, false };   // ROSTER_DESIGN.md: F slalom, F trick, M jump, M slalom

        // HANDOFF_v3.1 material base colours (sRGB hex). Mid uses these on separate gear materials in 210;
        // the UV-atlas shader path (Option A, GEAR-CHANNEL-MAP_v2) is ready for 211.
        public static readonly Color32[] RosterVestSlalom = { Hex(0x008080), Hex(0x4A346E), Hex(0x303035), Hex(0x666B30) };
        public static readonly Color32[] RosterVestJump   = { Hex(0xC4503F), Hex(0xC4503F), Hex(0xFF6600), Hex(0xC4503F) };
        public static readonly Color32[] RosterShorts     = { Hex(0x40444A), Hex(0xCDB892), Hex(0x36363A), Hex(0x1A265A) };
        public static readonly Color32[] RosterGloves     = { Hex(0x121212), Hex(0xCDB892), Hex(0x36363A), Hex(0x666B30) };
        public static readonly Color32[] RosterHelmet     = { Hex(0x272727), Hex(0x272727), Hex(0x36363A), Hex(0x272727) };
        public static readonly Color32 RosterHandle = Hex(0x595959);

        public bool RosterBodyBound { get; private set; }
        GameObject rosterBodyGo, rosterGearGo, rosterHairGo;

        public static Color32 Hex(int rgb) => new Color32((byte)((rgb >> 16) & 0xff), (byte)((rgb >> 8) & 0xff), (byte)(rgb & 0xff), 255);

        public static string RosterResource(int i, string leaf) => RosterResourceRoot + "/" + RosterIds[Mathf.Clamp(i, 0, 3)] + "/" + leaf;

        /// <summary>210 preview: the 4 new skiers moved to 211. True only when a roster body prefab is in Resources.</summary>
        static int rosterAssetsCached = -1;
        public static bool RosterAssetsExist()
        {
            if (rosterAssetsCached >= 0) return rosterAssetsCached == 1;
            bool found = false;
            for (int i = 0; i < RosterIds.Length; i++)
                if (Resources.Load<GameObject>(RosterResource(i, "Body")) != null) { found = true; break; }
            rosterAssetsCached = found ? 1 : 0;
            return found;
        }


        /// <summary>Pre-rendered 512x640 menu portrait (temporary LOD0 stills in 210; strand-groom portraits in 211).</summary>
        public static Texture2D RosterPortrait(int i)
        {
            i = Mathf.Clamp(i, 0, 3);
            return Resources.Load<Texture2D>(RosterResource(i, "Portrait"))
                ?? Resources.Load<Texture2D>(RosterResource(i, "portrait"))
                ?? Resources.Load<Texture2D>("SkiViewUI/Roster/portrait_" + RosterIds[i]);
        }

        /// <summary>True once a roster body with a built-in head is bound, so Face125 and the head cut stay off.</summary>
        public bool RosterHeadOn => RosterBodyBound;   // lookfix2-face125: drop || SkierV5Bound211 so Nora neckfix headless V5 still gets Face125

        void BindRosterAssets(int i)
        {
            i = Mathf.Clamp(i, 0, 3);
            if (!RosterAssetsExist()) { RosterBodyBound = false; return; }
            if (rig == null) { RosterBodyBound = false; return; }
            var body = Resources.Load<GameObject>(RosterResource(i, "Body"));
            if (body == null) { RosterBodyBound = rosterBodyGo != null; return; }
            if (rosterBodyGo != null) { if (Application.isPlaying) Object.Destroy(rosterBodyGo); else Object.DestroyImmediate(rosterBodyGo); rosterBodyGo = null; }
            var root = rig.animator != null ? rig.animator.transform : rig.transform;
            rosterBodyGo = Object.Instantiate(body, root, false);
            rosterBodyGo.name = "RosterBody_" + RosterIds[i];
            BindSkinMaps(rosterBodyGo, i);
            HideLegacyHeadOverlay();
            HideLegacyBodyRenderers(root);
            RosterBodyBound = true;
            BindRosterGear(i);
            BindRosterHair(i);
        }

        void HideLegacyBodyRenderers(Transform root)
        {
            if (root == null || rosterBodyGo == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.IsChildOf(rosterBodyGo.transform)) continue;
                if (rosterGearGo != null && r.transform.IsChildOf(rosterGearGo.transform)) continue;
                string n = r.name;
                if (n.Contains("Body_LOD") || n.Contains("Face125") || n.StartsWith("SkiView_Face")) r.enabled = false;
            }
        }

        void BindRosterGear(int i)
        {
            if (rosterGearGo != null) { if (Application.isPlaying) Object.Destroy(rosterGearGo); else Object.DestroyImmediate(rosterGearGo); rosterGearGo = null; }
            bool mid = SkiViewQuality.Current != SkiViewQuality.Preset.High;
            string ev = jumpMode ? (mid ? "GearJumpMid" : "GearJump") : (mid ? "GearSlalomMid" : "GearSlalom");
            var pf = Resources.Load<GameObject>(RosterResource(i, ev));
            if (pf == null) { ApplyRosterGearColors(i); return; }
            var root = rig.animator != null ? rig.animator.transform : rig.transform;
            rosterGearGo = Object.Instantiate(pf, root, false);
            rosterGearGo.name = "RosterGear_" + ev;
            ApplyRosterGearColors(i);
        }

        void BindRosterHair(int i)
        {
            // Holly delivers hair after 210 bodies. Load it when present; never invent a cap or a suit.
            if (rosterHairGo != null) { if (Application.isPlaying) Object.Destroy(rosterHairGo); else Object.DestroyImmediate(rosterHairGo); rosterHairGo = null; }
            var pf = Resources.Load<GameObject>(RosterResource(i, "Hair"));
            if (pf == null) return;
            var root = rig.animator != null ? rig.animator.transform : rig.transform;
            rosterHairGo = Object.Instantiate(pf, root, false);
            rosterHairGo.name = "RosterHair_" + RosterIds[i];
        }

        void BindSkinMaps(GameObject go, int i)
        {
            if (go == null) return;
            var proto = Resources.Load<Material>("Materials125/HumanSkin125");
            var alb = Resources.Load<Texture2D>(RosterResource(i, "T_Skin_BaseColor")) ?? Resources.Load<Texture2D>(RosterResource(i, "T_skier" + "ABCD"[i] + "_Skin_BaseColor_2k"));
            var nrm = Resources.Load<Texture2D>(RosterResource(i, "T_Skin_Normal")) ?? Resources.Load<Texture2D>(RosterResource(i, "T_skier" + "ABCD"[i] + "_Skin_Normal_2k"));
            var mask = Resources.Load<Texture2D>(RosterResource(i, "T_Skin_MaskMS")) ?? Resources.Load<Texture2D>(RosterResource(i, "T_skier" + "ABCD"[i] + "_Skin_MaskMS_2k"));
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("vest") || n.Contains("short") || n.Contains("glove") || n.Contains("helmet") || n.Contains("handle") || n.Contains("hair")) continue;
                var mats = r.materials;
                for (int s = 0; s < mats.Length; s++)
                {
                    if (mats[s] == null) continue;
                    var sm = proto != null ? new Material(proto) { name = mats[s].name + "_roster_skin" } : new Material(mats[s]);
                    CopyWetSkinMaps(mats[s], sm);
                    if (alb != null) sm.SetTexture("_BaseMap", alb);
                    if (nrm != null) { sm.SetTexture("_BumpMap", nrm); if (sm.HasProperty("_BumpScale")) sm.SetFloat("_BumpScale", 1f); }
                    if (mask != null) BindMaskMS(sm, mask);
                    if (sm.HasProperty("_BaseColor")) sm.SetColor("_BaseColor", Color.white);
                    if (sm.HasProperty("_PoreStrength")) sm.SetFloat("_PoreStrength", 0f);
                    if (sm.HasProperty("_ClipHeadUV")) sm.SetFloat("_ClipHeadUV", 0f);
                    if (sm.HasProperty("_Wetness")) sm.SetFloat("_Wetness", 0.25f);
                    if (sm.HasProperty("_SSSStrength")) sm.SetFloat("_SSSStrength", 0.90f);
                    mats[s] = sm;
                }
                r.materials = mats;
            }
        }

        /// <summary>Copy wet-skin maps, including Nora MaskMS (R metallic, G AO, B wet, A smoothness) onto the
        /// runtime HumanSkin material. The shipping shader samples _MetallicGlossMap (R metallic, A smoothness).</summary>
        public static void CopyWetSkinMaps(Material src, Material dst)
        {
            if (src == null || dst == null) return;
            if (src.HasProperty("_BaseMap") && src.GetTexture("_BaseMap") != null) dst.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
            if (src.HasProperty("_BaseColor")) dst.SetColor("_BaseColor", src.GetColor("_BaseColor"));
            if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null) dst.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
            Texture mask = null;
            if (src.HasProperty("_MaskMS")) mask = src.GetTexture("_MaskMS");
            if (mask == null && src.HasProperty("_MetallicGlossMap")) mask = src.GetTexture("_MetallicGlossMap");
            if (mask != null) BindMaskMS(dst, mask);
        }

        public static void BindMaskMS(Material m, Texture mask)
        {
            if (m == null || mask == null) return;
            if (m.HasProperty("_MaskMS")) m.SetTexture("_MaskMS", mask);
            if (m.HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", mask);
        }

        public void ApplyRosterGearColors(int i)
        {
            i = Mathf.Clamp(i, 0, 3);
            bool jump = jumpMode;
            Color vest = (Color)(jump ? RosterVestJump[i] : RosterVestSlalom[i]);
            Color shorts = RosterShorts[i], gloves = RosterGloves[i], helmet = RosterHelmet[i], handle = RosterHandle;
            var roots = new System.Collections.Generic.List<Transform>();
            if (rosterGearGo != null) roots.Add(rosterGearGo.transform);
            if (rig != null) roots.Add(rig.transform);
            foreach (var root in roots)
            {
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    string n = r.name.ToLowerInvariant();
                    string mn = r.sharedMaterial != null ? r.sharedMaterial.name.ToLowerInvariant() : "";
                    Color? col = null;
                    if (n.Contains("handle") || mn.Contains("handle")) col = handle;
                    else if (n.Contains("helmet") || mn.Contains("helmet")) col = helmet;
                    else if (n.Contains("glove") || mn.Contains("glove")) col = gloves;
                    else if (n.Contains("short") || mn.Contains("short") || n.Contains("boardshort")) col = shorts;
                    else if (n.Contains("vest") || mn.Contains("vest") || n.Contains("jumpvest")) col = VestChoiceColor(vest);
                    if (col == null) continue;
                    var block = new MaterialPropertyBlock();
                    r.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", col.Value);
                    // Atlas Option A (GEAR-CHANNEL-MAP_v2): garment id from UV, tints per channel. Mid 210 uses separate materials;
                    // these properties are harmless if the shader does not declare them.
                    block.SetFloat("_GarmentSet", jump ? 1f : 0f);
                    block.SetColor("_TintVest_Primary", VestChoiceColor(vest));
                    block.SetColor("_TintShorts_Primary", shorts);
                    block.SetColor("_TintGloves_Primary", gloves);
                    block.SetColor("_TintHelmet_Primary", helmet);
                    r.SetPropertyBlock(block);
                    var mats = r.materials;
                    for (int s = 0; s < mats.Length; s++)
                        if (mats[s] != null && mats[s].HasProperty("_BaseColor")) mats[s].SetColor("_BaseColor", col.Value);
                    r.materials = mats;
                }
            }
        }

        void HideLegacyHeadOverlay()
        {
            if (faceMale125 != null) faceMale125.SetActive(false);
            if (faceFemale125 != null) faceFemale125.SetActive(false);
            foreach (var hcx in (rig != null ? rig.GetComponentsInChildren<SkierHeadClip>(true) : System.Array.Empty<SkierHeadClip>()))
            {
                foreach (var mm in hcx.mats) if (mm != null && mm.HasProperty("_ClipHeadUV")) mm.SetFloat("_ClipHeadUV", 0f);
                hcx.enabled = false;
            }
        }
    }
}
