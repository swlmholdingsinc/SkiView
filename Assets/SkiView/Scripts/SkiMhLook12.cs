// r2 REVISION (Colin Reid, Sat Dec 5 2026, Justin 12:10 AM CT rulings). Drop-in replacement for r12-mhheads/src/SkiMhLook12.cs (Sol's r4 adoption of the r1 file).
// Changes vs the r4 file: (1) EyeParams sets _IrisUVScale = 1.0 so the iris draws at its AUTHORED size (Justin 3: fix the cornea/eye UV scale, do NOT up-scale the texture;
//   the Holly iris re-bake is CANCELLED). Needs the one-line-per-pass EyeCornea shader diff (EyeCornea-irisuvscale.diff); without it HasProperty is false and the call is a no-op
//   (legacy 66 % iris). (2) Sclera 0.82 / 0.78 / 0.74 (Justin 3 start values; Holly's manifest now also carries it, this re-asserts the same raw vector). (3) The EyeCatch constants
//   for the MetaHuman heads (catch light intensity 3.5, see analysis/p10_catchlight.py: >= 2 px at 1080p face cam on every lake). (4) The four slot render-state fixes are unchanged.
// The skin (_N6 / wet) decision is NOT in this file: see SkiMhWet12Core.cs + SkiViewGame.MHLook12.cs (pair-gated, real wet mask, WET4E, never smoothness).
// PROPOSAL, STAGED AS A FILE ONLY, NOT APPLIED. Colin Reid, Fri Dec 4 2026. Stock URP Lit + C# only; NO shader written, NO Shader Graph.
// Purpose: give the r12 MetaHuman head materials the render state Sol's Mh12BuildMat does not set (it copies a proto or new Material(shader),
// then textures / floats / vectors only; it never sets a keyword, a blend state or a queue). Without this, LINNET's four plain URP Lit
// slots render as opaque default Lit: MH_LINNET_Cornea (opaque default shell over the iris), MH_LINNET_EyeWet (opaque tear card),
// MH_LINNET_Lashes / _Brows (_AlphaClip=1 as a FLOAT with no _ALPHATEST_ON keyword -> the clip never runs and the card quads draw solid).
// Values are copied from the shipped OSPREY path (OspreyMH211.cs SetupCornea6n / SetupTear6n / Transparent6n / lash block), so the heads match
// OSPREY's proven look and no new tuning is invented here. It sits OUTSIDE SkiMhHeadCore (pure) and outside OSPREY code.
// VARIANT-STRIP WARNING (the 6d2m lash lesson, OspreyMH211.cs comment): a keyword turned on at RUNTIME can be stripped from the player build
// because no authored material carries that variant. OSPREY solved it with authored Resources .mat files (M_OSPREY_Cornea, _TearLine,
// _Lashes6n5). Safest for LINNET: Diego authors four matching .mat in the editor (Cornea, EyeWet, Lashes, Brows; same values as below), points
// materials.json "proto" at them, and this helper then only re-asserts. Run the player build with the DiagLog() lines to prove the variant.
using UnityEngine;
using UnityEngine.Rendering;

namespace SkiView
{
    public static class SkiMhLook12
    {
        // r2 EyeCatch for the MetaHuman heads (OSPREY keeps its own 0.70). Cornea twin on rendering-layer bit 6 + a camera-attached directional light, twin-only receiver.
        public const float CatchI = 3.5f, CatchUpDeg = 20f, CatchSideDeg = -5f, CatchDiffuse = 0.30f;   // I: p10_catchlight.py, smooth stays 0.76
        public const int CatchBit = 6;
        public const float IrisUVScale = 1.0f, IrisUVScaleLegacy = 1.38f;
        // OSPREY constants (OspreyMH211.cs): CORNEA6N3_SMOOTH 0.76, cornea alpha 0.08, tear smooth 0.90, lash _Cutoff 0.35 / smooth 0.15 / queue 2450.
        public const float CorneaSmooth = 0.76f, CorneaAlpha = 0.08f, TearSmooth = 0.90f, LashCutoff = 0.35f, LashSmooth = 0.15f;
        public const int LashQueue = 2450;

        public enum Kind : byte { None, Skin, Eye, Cornea, EyeWet, Lash, Brow, Mouth }

        /// <summary>Role by exact slot suffix (the FBX slot names are MH_<ATHLETE>_Skin / _Eye / _Cornea / _EyeWet / _Lashes / _Brows / _TeethMouth).</summary>
        public static Kind KindOf(string slot)
        {
            if (string.IsNullOrEmpty(slot)) return Kind.None;
            if (slot.EndsWith("_Skin")) return Kind.Skin;
            if (slot.EndsWith("_Cornea")) return Kind.Cornea;     // test before "_Eye": "_EyeWet" and "_Cornea" must not fall into Eye
            if (slot.EndsWith("_EyeWet")) return Kind.EyeWet;
            if (slot.EndsWith("_Eye")) return Kind.Eye;
            if (slot.EndsWith("_Lashes")) return Kind.Lash;
            if (slot.EndsWith("_Brows")) return Kind.Brow;
            if (slot.EndsWith("_TeethMouth")) return Kind.Mouth;
            return Kind.None;
        }

        /// <summary>Call once per built material, after the manifest loops. Skin is NOT handled here (it needs SkiViewGame statics, see the diff).
        /// desktop = not mobile and not WebGL (A2C only on desktop, like OSPREY). baseEyeQueue = the queue of the built MH_*_Eye material.</summary>
        public static void Post(Material m, string slot, bool desktop, int baseEyeQueue)
        {
            if (m == null) return;
            switch (KindOf(slot))
            {
                case Kind.Cornea:
                    // Transparent premultiply (preserve specular), alpha 0.08, smooth 0.76, env + spec ON, queue just after the eye, no depth/shadow passes.
                    m.SetColor("_BaseColor", new Color(1f, 1f, 1f, CorneaAlpha)); Set(m, "_Metallic", 0f); Set(m, "_Smoothness", CorneaSmooth);
                    Transparent(m, true);
                    Set(m, "_EnvironmentReflections", 1f); m.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                    Set(m, "_SpecularHighlights", 1f); m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
                    m.renderQueue = (int)RenderQueue.Transparent;       // 3000: OSPREY EyeQueue6n2 = Transparent + 1 - 1 for the cornea, +1 for the tear line
                    break;
                case Kind.EyeWet:
                    // Tear line: alpha blend (not premultiplied), smooth 0.90, base colour white (the T_*_EyeWet alpha atlas carries the shape).
                    m.SetColor("_BaseColor", Color.white); Set(m, "_Metallic", 0f); Set(m, "_Smoothness", TearSmooth);
                    Transparent(m, false);
                    m.renderQueue = (int)RenderQueue.Transparent + 1;
                    break;
                case Kind.Lash:
                case Kind.Brow:
                    // Alpha test with the keyword (a float alone does nothing), cull off, matte, no shadow cast on the lash/brow submesh, A2C on desktop only.
                    Set(m, "_AlphaClip", 1f); Set(m, "_Cutoff", LashCutoff); m.EnableKeyword("_ALPHATEST_ON");
                    Set(m, "_Cull", 0f); m.doubleSidedGI = true; m.renderQueue = LashQueue;
                    Set(m, "_Metallic", 0f); Set(m, "_Smoothness", LashSmooth);
                    Set(m, "_AlphaToMask", desktop ? 1f : 0f);
                    m.SetShaderPassEnabled("ShadowCaster", false);
                    m.SetColor("_BaseColor", Color.white);              // tint comes from the atlas RGB (Holly's lashes/brows atlases are already coloured)
                    break;
                case Kind.Eye:
                    // Custom shader SkiView/EyeCornea (already ships, nothing new). The proto defaults are the LEGACY eye atlas layout; see EyeParams.
                    EyeParams(m);
                    break;
                case Kind.Mouth:
                    Set(m, "_Metallic", 0f); Set(m, "_Smoothness", 0.35f);   // wet-ish, matte; the 64px mouth card only shows at LOD0 face cam
                    break;
            }
        }

        /// <summary>EyeCornea parameters for T_LINNET_Eye_1k (iris limbus at 0.135 of the texture width, pupil 0.04, baked sclera outside the iris is ignored by the shader).
        /// r2: _IrisUVScale = 1.0, so irisUV = uv and the authored iris (8.8 mm on the 14 mm globe) draws at 8.8 mm, not 5.8 mm. No texture re-bake. Radii are in irisUV space, unchanged.
        /// Shader without the property (diff not applied): HasProperty false, nothing is written, legacy size.</summary>
        public static void EyeParams(Material m, float irisRadius = 0.145f, float pupilRadius = 0.043f)
        {
            Set(m, "_UseEyeTex", 1f);
            Set(m, "_IrisUVScale", IrisUVScale);
            Set(m, "_IrisRadius", irisRadius); Set(m, "_PupilRadius", pupilRadius); Set(m, "_LimbalWidth", 0.02f);
            if (m.HasProperty("_IrisColor")) m.SetVector("_IrisColor", new Vector4(0.87f, 0.87f, 0.87f, 1f));   // shader multiplies the texture by 1.15; 1/1.15 keeps the baked colour
            if (m.HasProperty("_ScleraColor")) m.SetVector("_ScleraColor", new Vector4(0.82f, 0.78f, 0.74f, 1f)); // Justin 12:10 AM: sclera starts at 0.82 / 0.78 / 0.74 (raw vector, never SetColor)
        }

        /// <summary>The 6d2n Transparent6n state, verbatim (OspreyMH211.cs): keywords + blend + ZWrite + pass off.</summary>
        static void Transparent(Material m, bool preserveSpec)
        {
            m.SetOverrideTag("RenderType", "Transparent");
            Set(m, "_Surface", 1f); Set(m, "_Blend", 0f);
            Set(m, "_BlendModePreserveSpecular", preserveSpec ? 1f : 0f);
            m.SetFloat("_SrcBlend", preserveSpec ? (float)BlendMode.One : (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            Set(m, "_SrcBlendAlpha", (float)BlendMode.One); Set(m, "_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); Set(m, "_AlphaClip", 0f); m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (preserveSpec) m.EnableKeyword("_ALPHAPREMULTIPLY_ON"); else m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetShaderPassEnabled("ShadowCaster", false); m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("DepthNormals", false);
        }

        static void Set(Material m, string prop, float v) { if (m.HasProperty(prop)) m.SetFloat(prop, v); }

        /// <summary>One log line per material for the player-build proof (variant present or stripped is only visible in a build, not the editor).</summary>
        public static string DiagLog(Material m)
        {
            if (m == null) return "null";
            return m.name + " q" + m.renderQueue + " surf" + (m.HasProperty("_Surface") ? m.GetFloat("_Surface").ToString("0") : "-")
                 + " clip" + (m.HasProperty("_AlphaClip") ? m.GetFloat("_AlphaClip").ToString("0") : "-") + " ALPHATEST=" + m.IsKeywordEnabled("_ALPHATEST_ON")
                 + " TRANSP=" + m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") + " PREMUL=" + m.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON")
                 + " a2c" + (m.HasProperty("_AlphaToMask") ? m.GetFloat("_AlphaToMask").ToString("0") : "-");
        }
    }
}
