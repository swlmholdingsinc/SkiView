// 6d2n5 (Diego, Nov 27 2026; Justin 6d2n4 verdict 9c7593c6): env read at import time, each logged; =0 -> 6d2n4 importer.
//   SKIVIEW_SKIN6N5_IMPORT16: Holly v4f README 1 exactly — body Normal / body MaskMS / head MaskMS: Uncompressed, crunch off, Standalone override 2048 RGBA64
//     (RGBAHalf retry if rejected; never CompressedHQ); tex.format verified + logged IMPORT16_OK/FAIL. Android untouched. Lash: mipMapBias -0.75 (v4f 2).
//     6d2n4 log proved CompressedHQ -> RGBA_BC7_UNorm (8-bit endpoints + 4-bit indices) = the shoulder bands. VRAM: ~43 MB each with mips vs ~5.3 MB BC7.
//   SKIVIEW_SKIN6N5_VEST: T_125_Vest_* trilinear + aniso 12 (was bilinear / aniso 4). Only filter + aniso change; Nora's other settings untouched.
//   SKIVIEW_SKIN6N5_BROW: authored Resources/OSPREY211/M_OSPREY_Lashes6n5.mat (URP Lit, _ALPHATEST_ON, _AlphaToMask 1, _Cutoff 0.30 since 6d2n7/v4h) so the variant ships.
// 6d2n4 (Diego, Nov 27 2026): Holly v4e-6d2n2 — 16-bit body Normal + body/head MaskMS (sRGB off, alpha-is-transparency off, CompressedHQ, crunch off),
//   T_OSPREY6d2n_WetDroplet_Normal_256, force-reimport head FBX with Normals = Import. Each setting is logged.
// 6d2n6 build (Diego): + Readable6n6 (body + gear FBX Read/Write for SkierArmFix6n6); LashBrow atlas is Holly v4g 4d7bbd42 (same importer).
// 6d2n3 build (Holly v4d): force-reimport also logs ModelImporter normals mode + per-mesh vertex colour/normal presence (log only).
// 6d2n3 (Diego, Nov 27 2026; Holly v4c README 2): lash atlas = no coverage rescale, Kaiser mips, BC7 (CompressedHQ, crunch off, Standalone override cleared); v4c body normal re-imported exactly like v4b; cornea mat 0.76 via Osprey6d2nMats -> SetupCornea6n.
// 6d2n (Diego, Nov 27 2026) + 6d2n2 (Holly v4b note 3: CompressedHQ / crunch off on the 2K skin maps; force-reimport v4b hair + Nora 6d2n2 gear FBX): one-shot Booster import step for the combined 6d2n build. Editor-only.
// Sets importer settings on the NEW Holly v4-6d2n textures (in-place replacements keep their .meta), creates the RopeUnlit211 Resources mat
// (Colin 01: keeps SkiView/RopeUnlit from being stripped) and the OSPREY cornea/tear-line mats (Osprey6d2nMats). Run:
//   Unity -batchmode -quit -buildTarget Win64 -projectPath <proj> -executeMethod SkiView.Diego6d2nImport.Run -logFile <log>   (never -nographics)
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace SkiView
{
    public static class Diego6d2nImport
    {
        const string O = "Assets/SkiView/Resources/OSPREY211/";
        static bool S5(string sub) => System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N5") != "0" && System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N5_" + sub) != "0";
        public static void Run()
        {
            int n = 0;
            n += Tex(O + "T_OSPREY6d2n_SkinDetail_Normal_512.png", normal: true, srgb: true, alpha: false, maxSize: 512);
            // v4e: 16-bit body normal. Texture Type Normal map, sRGB off, CompressedHQ, crunch off. Do not 8-bit-quantize the source before BC7.
            n += Tex(O + "T_SkiView_V3skier_Skin_Normal_OSPREY6d2n_2k.png", normal: true, srgb: false, alpha: false, maxSize: 2048, hq: true, b16: true);
            // v4e: 16-bit RGBA MaskMS. Default type, sRGB off, alpha from input, alpha-is-transparency off, CompressedHQ, crunch off.
            n += Tex(O + "T_SkiView_V3skier_Skin_MaskMS_OSPREY6d2n_2k.png", normal: false, srgb: false, alpha: false, maxSize: 2048, hq: true, maskms: true, b16: true);
            n += Tex(O + "T_SkiView_V3skier_Skin_BaseColor_OSPREY6d2n_2k.png", normal: false, srgb: true, alpha: false, maxSize: 2048, hq: true);   // v4b f1379fd8, unchanged
            // 6d2n2 Holly v4b note 3 ("ideally"): head 2K skin maps also HQ / no crunch (same type/sRGB as the v4 README step 1)
            n += Tex(O + "T_OSPREY_Skin_Normal_2k.png", normal: true, srgb: true, alpha: false, maxSize: 2048, hq: true);
            n += Tex(O + "T_OSPREY_Skin_MaskMS_2k.png", normal: false, srgb: false, alpha: false, maxSize: 2048, hq: true, maskms: true, b16: true);   // v4e 16-bit, same importer as body MaskMS
            n += Tex(O + "T_OSPREY_Skin_BaseColor_2k.png", normal: false, srgb: true, alpha: false, maxSize: 2048, hq: true);
            n += Tex(O + "T_OSPREY_HairCap_MaskMS_1k.png", normal: false, srgb: false, alpha: false, maxSize: 1024);
            n += Tex(O + "T_OSPREY_TearLine_BaseColorAlpha_256.png", normal: false, srgb: true, alpha: true, maxSize: 256);
            // v4e lash+brow atlas: exact v4c importer (no coverage rescale, Kaiser, CompressedHQ, crunch off, aniso 8). A2C on + _Cutoff 0.30 (6d2n7; was 0.35) are runtime (OspreyMH211) and are logged here if the mat is present.
            n += Tex(O + "T_OSPREY_LashBrow_BaseColorAlpha_1024.png", normal: false, srgb: true, alpha: true, maxSize: 1024, lash: true);
            LashMat6n5();
            LogLashMat();
            foreach (var v in new[] { "T_125_Vest_BaseColor_2k.png", "T_125_Vest_Normal_2k.png", "T_125_Vest_MaskMS_2k.png" }) VestSampling6n5("Assets/SkiView/Resources/Gear125/" + v);
            // v4e sparse bead normal — bind as _N6DropletMap. Texture Type Normal map, max size 256, CompressedHQ, crunch off.
            n += Tex(O + "T_OSPREY6d2n_WetDroplet_Normal_256.png", normal: true, srgb: false, alpha: false, maxSize: 256, hq: true);
            // Colin 01: Resources material so SkiView/RopeUnlit ships
            var rs = Shader.Find("SkiView/RopeUnlit");
            if (rs != null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/SkiView/Resources/SkiView")) AssetDatabase.CreateFolder("Assets/SkiView/Resources", "SkiView");
                const string rp = "Assets/SkiView/Resources/SkiView/RopeUnlit211.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(rp) == null) AssetDatabase.CreateAsset(new Material(rs) { name = "RopeUnlit211" }, rp);
                Debug.Log("[SkiView] 6d2n import: RopeUnlit211.mat OK");
            }
            else Debug.LogError("[SkiView] 6d2n import: SkiView/RopeUnlit shader not found");
            Osprey6d2nMats.Create();
            // Hair FBX is v4d locked (md5 a1674ddb) — force-reimport only, do not replace the file.
            // Gear FBX unchanged from 6d2n2. Head FBX is v4e (brow UVs only); Normals importer must stay Import.
            // 6d2n6 ARM: Read/Write on body + gear FBX so SkierArmFix6n6 can split the forearm twist on per-renderer copies (isReadable was 0:
            //   SkierShoulderWeightFix/ElbowWeightFix "patched 0 verts"). Only isReadable changes; .meta/GUID kept. SKIVIEW_SKIN6N6_ARMIMPORT=0 skips.
            Readable6n6("Assets/SkiView/Resources/SkierV5/INTERNAL_ONLY_skierBase_M_r5b_v5.fbx");
            Readable6n6("Assets/SkiView/Resources/Gear125/SkiView_Gear_Slalom_125.fbx");
            Fbx(O + "SkiView_HeadHair_OSPREYcrop_InGameOnly.fbx", setImportNormals: false, tag: "6d2n2");
            Fbx(O + "SkiView_HeadMH_OSPREY_InGameOnly.fbx", setImportNormals: true, tag: "6d2n4");
            Fbx("Assets/SkiView/Resources/Gear125/SkiView_Gear_Slalom_125.fbx", setImportNormals: false, tag: "6d2n2");
            AssetDatabase.SaveAssets();
            Debug.Log("[SkiView] 6d2n import DONE textures=" + n + " (DIEGO6D2N_IMPORT_OK) 6d2n7 v4h LashBrow atlas 9ba2f974 (brow cutoff 0.30) + 6d2n5 v4f head FBX (LOD0 head 23,065) + IMPORT16=" + (S5("IMPORT16") ? 1 : 0) + " VEST=" + (S5("VEST") ? 1 : 0) + " BROW=" + (S5("BROW") ? 1 : 0) + "; 6d2n3 cornea smooth " + SkiViewGame.CORNEA6N3_SMOOTH.ToString("0.00"));
        }

        static void LogLashMat()
        {
            // Runtime OspreyMH211 already sets _AlphaToMask 1 (desktop) and _Cutoff 0.30 (6d2n7) on M_OSPREY_Lashes. Log the authored Resources mat if present.
            foreach (var p in new[] { O + "M_OSPREY_Lashes6n5.mat", O + "M_OSPREY_Lashes.mat" })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null) continue;
                Debug.Log("[SkiView] 6d2n4 import lash mat: " + p + " _AlphaToMask=" + (m.HasProperty("_AlphaToMask") ? m.GetFloat("_AlphaToMask").ToString("0") : "n/a") + " _Cutoff=" + (m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff").ToString("0.00") : "n/a") + " (runtime Skin6n also forces A2C on + cutoff 0.30 on desktop since 6d2n7)");
                return;
            }
            Debug.Log("[SkiView] 6d2n4 import lash mat: no Resources M_OSPREY_Lashes.mat (runtime OspreyMH211 sets _AlphaToMask 1 + _Cutoff 0.30 on the spawned mat, 6d2n7)");
        }

        // 6d2n5 BROW: authored lash/brow mat. Runtime OspreyMH211 instantiates it (same values it set at runtime before) when S5_BROW is on.
        static void LashMat6n5()
        {
            if (!S5("BROW")) { Debug.Log("[SkiView] 6d2n5 import lash mat: S5_BROW=0 -> not authored (runtime Lit as 6d2n4)"); return; }
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) { Debug.LogError("[SkiView] 6d2n5 import lash mat: URP Lit not found"); return; }
            const string mp = O + "M_OSPREY_Lashes6n5.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp); bool created = m == null;
            if (created) { m = new Material(lit) { name = "M_OSPREY_Lashes6n5" }; AssetDatabase.CreateAsset(m, mp); }
            if (m.shader != lit) m.shader = lit;
            var lt = AssetDatabase.LoadAssetAtPath<Texture2D>(O + "T_OSPREY_LashBrow_BaseColorAlpha_1024.png");
            if (lt != null) m.SetTexture("_BaseMap", lt);
            m.SetColor("_BaseColor", Color.white); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.15f);
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.30f); m.EnableKeyword("_ALPHATEST_ON");   // 6d2n7 Holly v4h: <= 0.30 (was 0.35)
            if (m.HasProperty("_AlphaToMask")) m.SetFloat("_AlphaToMask", 1f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            m.doubleSidedGI = true; m.renderQueue = 2450; m.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(m);
            Debug.Log("[SkiView] 6d2n5 import lash mat: " + mp + (created ? " CREATED" : " updated") + " shader=" + m.shader.name + " _ALPHATEST_ON=" + m.IsKeywordEnabled("_ALPHATEST_ON") + " _AlphaToMask=" + (m.HasProperty("_AlphaToMask") ? m.GetFloat("_AlphaToMask").ToString("0") : "n/a") + " _Cutoff=" + m.GetFloat("_Cutoff").ToString("0.00") + " queue=" + m.renderQueue + " tex=" + (lt != null ? lt.name : "MISSING"));
        }

        // 6d2n5 VEST: stripe aliasing with clean mips = sampling. Only filterMode + anisoLevel change (Nora's type / compression / sRGB untouched).
        static void VestSampling6n5(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogError("[SkiView] 6d2n5 import vest: missing " + path); return; }
            if (!S5("VEST")) { Debug.Log("[SkiView] 6d2n5 import vest: S5_VEST=0 " + path + " filter=" + ti.filterMode + " aniso=" + ti.anisoLevel + " (unchanged)"); return; }
            int an; if (!int.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N5_VEST_ANISO") ?? "", out an) || an < 8 || an > 16) an = 12;
            string was = ti.filterMode + "/aniso" + ti.anisoLevel;
            ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = an; ti.SaveAndReimport();
            Debug.Log("[SkiView] 6d2n5 import vest: " + path + " " + was + " -> " + ti.filterMode + "/aniso" + ti.anisoLevel + " type=" + ti.textureType + " compression=" + ti.textureCompression + " pcFormat=" + ti.GetAutomaticFormat("Standalone"));
        }

        static void Readable6n6(string path)
        {
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null) { Debug.LogError("[SkiView] 6d2n6 import arm: missing " + path); return; }
            bool on = System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N6_ARMIMPORT") != "0"; bool was = mi.isReadable;
            if (on && !was) { mi.isReadable = true; mi.SaveAndReimport(); }
            Debug.Log("[SkiView] 6d2n6 import arm: " + path + " isReadable " + was + " -> " + mi.isReadable + " (ARMIMPORT=" + (on ? 1 : 0) + ") maxBones=" + mi.maxBonesPerVertex + " optimizeBones=" + mi.optimizeBones + " (6D2N6_ARMIMPORT_OK)");
        }

        static bool Is16(Texture2D t)
        {
            if (t == null) return false;
            string f = t.format.ToString(), g = t.graphicsFormat.ToString();
            return f == "RGBA64" || f == "RGBAHalf" || g == "R16G16B16A16_UNorm" || g == "R16G16B16A16_SFloat";
        }

        static void Fbx(string path, bool setImportNormals, string tag)
        {
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null) { Debug.LogError("[SkiView] " + tag + " import: missing " + path); return; }
            string changed = "";
            if (setImportNormals && mi.importNormals != ModelImporterNormals.Import)
            {
                mi.importNormals = ModelImporterNormals.Import;
                changed = " importNormals->Import";
                mi.SaveAndReimport();
            }
            else
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }
            Debug.Log("[SkiView] " + tag + " import: force-reimported " + path + " importNormals=" + mi.importNormals + " importTangents=" + mi.importTangents + " importBlendShapes=" + mi.importBlendShapes + " isReadable=" + mi.isReadable + changed);
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var me = o as Mesh; if (me == null) continue;
                long idx = 0; for (int k = 0; k < me.subMeshCount; k++) idx += me.GetIndexCount(k);
                Debug.Log("[SkiView] " + tag + " import mesh: " + me.name + " verts=" + me.vertexCount + " tris=" + (idx / 3) + " color=" + me.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) + " normal=" + me.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal) + " blendShapes=" + me.blendShapeCount);
            }
        }

        static int Tex(string path, bool normal, bool srgb, bool alpha, int maxSize, bool lash = false, bool hq = false, bool maskms = false, bool b16 = false)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogError("[SkiView] 6d2n import: missing " + path); return 0; }
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = normal ? false : srgb;
            if (maskms) { ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = false; }   // v4e: 16-bit RGBA MaskMS, alpha is data not transparency
            else ti.alphaIsTransparency = alpha;
            ti.mipmapEnabled = true; ti.maxTextureSize = maxSize;
            // 6d2n3 Holly v4c 2: preserve-coverage (alpha-test foliage) rescaled each lash mip x1.4-3.4 so the A2C-sharpened 0.35 contour of the mip-2..5 veil
            //   became one hard blob per card (the chunky lashes/brows). Off + Kaiser mips + BC7 alpha; _AlphaToMask 1 / _Cutoff 0.35 / MSAA 4 unchanged.
            if (lash) { ti.mipMapsPreserveCoverage = false; ti.anisoLevel = 8; ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
                        ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.crunchedCompression = false; }   // v4c/v4e: A2C atlas, no coverage rescale; BC7 alpha
            string ovr = "";
            if (hq || lash)   // 6d2n3: the lash atlas gets the same stale-Standalone-override clear as the 2K skin maps
            {
                ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.crunchedCompression = false;   // 6d2n2 Holly v4b: BC7 colour/mask, BC5 normal on PC; no banding from BC1/DXT5nm
                // 6d2n2: the head T_OSPREY_Skin_*_2k metas carried a Standalone override (DXT5, overridden 1) that beats the default -> drop it so CompressedHQ applies on PC
                var ps = ti.GetPlatformTextureSettings("Standalone");
                if (ps.overridden) { ovr = " standaloneOverride(" + ps.format + ")->cleared"; ps.overridden = false; ti.SetPlatformTextureSettings(ps); }
            }
            bool want16 = b16 && S5("IMPORT16");
            if (want16)   // 6d2n5 IMPORT16 = Holly v4f README 1 exactly: three 16-bit skin maps, Standalone only (Android/iOS/WebGL untouched)
            {
                ti.textureCompression = TextureImporterCompression.Uncompressed; ti.crunchedCompression = false;   // never CompressedHQ / Automatic / BC5 / BC7 / BC6H
                var ps = ti.GetPlatformTextureSettings("Standalone");
                ps.overridden = true; ps.maxTextureSize = 2048; ps.textureCompression = TextureImporterCompression.Uncompressed; ps.crunchedCompression = false;
                ps.format = TextureImporterFormat.RGBA64;   // 16-bit unorm per channel
                ti.SetPlatformTextureSettings(ps); ovr += " 6d2n5 IMPORT16 standalone=RGBA64 Uncompressed 2048";
            }
            else if (b16) ovr += " 6d2n5 IMPORT16=0 (6d2n4 CompressedHQ importer)";
            if (lash && S5("BROW")) { ti.mipMapBias = -0.75f; ovr += " 6d2n5 mipMapBias=-0.75"; }   // Holly v4f 2: far brow stays near mip 2; coverage false / Kaiser / HQ / aniso 8 unchanged
            ti.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (want16)   // verify; if RGBA64 was rejected (e.g. on the Normal map type) retry RGBAHalf — never CompressedHQ
            {
                string f0 = tex != null ? tex.format.ToString() : "null";
                if (!Is16(tex))
                {
                    var ps = ti.GetPlatformTextureSettings("Standalone"); ps.overridden = true; ps.maxTextureSize = 2048; ps.textureCompression = TextureImporterCompression.Uncompressed; ps.format = TextureImporterFormat.RGBAHalf;
                    ti.SetPlatformTextureSettings(ps); ti.SaveAndReimport(); tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    ovr += " RGBA64 rejected (" + f0 + ") -> RGBAHalf";
                }
                ovr += Is16(tex) ? " IMPORT16_OK" : " IMPORT16_FAIL";
                if (!Is16(tex)) Debug.LogError("[SkiView] 6d2n5 IMPORT16_FAIL " + path + " format=" + (tex != null ? tex.format + "/" + tex.graphicsFormat : "null") + " (expected RGBA64 / R16G16B16A16_UNorm / RGBAHalf)");
            }
            string fmt = tex != null ? (" format=" + tex.format + " w=" + tex.width + " h=" + tex.height + " mip=" + tex.mipmapCount + " gfx=" + tex.graphicsFormat) : " format=n/a";
            Debug.Log("[SkiView] 6d2n import: " + path
                + " type=" + ti.textureType
                + " normal=" + normal
                + " sRGB=" + ti.sRGBTexture
                + " alphaIsTransparency=" + ti.alphaIsTransparency
                + " alphaSource=" + ti.alphaSource
                + " compression=" + ti.textureCompression
                + " crunch=" + ti.crunchedCompression
                + " maxSize=" + ti.maxTextureSize
                + (lash ? " preserveCoverage=" + ti.mipMapsPreserveCoverage + " mipFilter=" + ti.mipmapFilter + " aniso=" + ti.anisoLevel + " mipBias=" + ti.mipMapBias.ToString("0.00") : "")
                + (maskms ? " maskms=1" : "")
                + (b16 ? " standalone=" + (ti.GetPlatformTextureSettings("Standalone").overridden ? ti.GetPlatformTextureSettings("Standalone").format.ToString() : "auto") + " android=" + (ti.GetPlatformTextureSettings("Android").overridden ? ti.GetPlatformTextureSettings("Android").format.ToString() : "auto") : "")
                + ovr + " pcFormat=" + ti.GetAutomaticFormat("Standalone") + fmt);
            return 1;
        }
    }
}
#endif
