using System.IO;
using UnityEditor;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Fold-in W1 (Diego): import settings + authored URP Lit materials for Nora's 13" handle (Resources/Wave1). Authored .mat assets
    /// (not runtime new Material) so the _NORMALMAP / _METALLICSPECGLOSSMAP variants ship. Runs from the compile-time hook
    /// (FoldInEditorHooks) and from -executeMethod SkiView.Wave1HandleImport.Run. Handle maps are capped at 1024 (PC) / 512 (Android,
    /// WebGL): a 33 cm bar does not need Nora's 2k sources and the WebGL skier budget is 12 MiB (Mateo, owner-set).
    /// </summary>
    public class Wave1HandleImport : AssetPostprocessor
    {
        public const string DIR = "Assets/SkiView/Resources/Wave1";
        const string FBX = DIR + "/SkiView_Handle_VBridle_13in_LOD012.fbx";

        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').StartsWith(DIR + "/")) return;
            var ti = (TextureImporter)assetImporter;
            string f = Path.GetFileNameWithoutExtension(assetPath);
            if (f.Contains("_Normal")) ti.textureType = TextureImporterType.NormalMap;
            else { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = f.Contains("_BaseColor"); }
            ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4; ti.maxTextureSize = 1024;
            foreach (var plat in new[] { "Android", "WebGL" })
            {
                var ps = ti.GetPlatformTextureSettings(plat); ps.overridden = true; ps.maxTextureSize = 512; ti.SetPlatformTextureSettings(ps);
            }
        }

        [MenuItem("SkiView/Fold-in/Wave 1 handle materials")]
        public static void Run()
        {
            if (!File.Exists(FBX)) { Debug.LogWarning("[SkiView] foldin w1handle import: " + FBX + " not present, skipped"); return; }
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) { Debug.LogError("[SkiView] foldin w1handle import: URP Lit not found"); return; }
            var mi = AssetImporter.GetAtPath(FBX) as ModelImporter;
            if (mi == null) { Debug.LogError("[SkiView] foldin w1handle import: no ModelImporter for " + FBX); return; }
            // Nora REPORT slot table; MetallicSmoothness packs R = metal, A = smoothness (URP Lit _MetallicGlossMap layout), normals OpenGL +Y.
            Remap(mi, lit, "M_W1_HandleGrip", "T_W1_HandleGrip", new Color(0.149f, 0.157f, 0.169f), 0.37f, 0f);
            Remap(mi, lit, "M_W1_Rubber", "T_W1_Rubber", new Color(0.157f, 0.165f, 0.180f), 0.50f, 0f);
            Remap(mi, lit, "M_W1_Aluminum", null, new Color(0.916f, 0.923f, 0.924f), 0.65f, 1f);
            Remap(mi, lit, "M_W1_RopeBraid_HandleSection", "T_W1_RopeBraid", new Color(0.839f, 0.847f, 0.863f), 0.36f, 0f, "T_W1_RopeBraid_BaseColor_Neutral_2k");
            mi.SaveAndReimport();
            Debug.Log("[SkiView] foldin w1handle import: 4 URP Lit materials authored + remapped on " + FBX);
        }

        static void Remap(ModelImporter mi, Shader lit, string slot, string tex, Color tint, float smooth, float metal, string baseOverride = null)
        {
            string mp = DIR + "/" + slot + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, mp); }
            m.shader = lit; m.SetColor("_BaseColor", tex != null ? Color.white : tint); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (tex != null)
            {
                var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(DIR + "/" + (baseOverride ?? tex + "_BaseColor_2k") + ".png");
                var n = AssetDatabase.LoadAssetAtPath<Texture2D>(DIR + "/" + tex + "_Normal_2k.png");
                var ms = AssetDatabase.LoadAssetAtPath<Texture2D>(DIR + "/" + tex + "_MetallicSmoothness_2k.png");
                if (bc != null) m.SetTexture("_BaseMap", bc);
                if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
                if (ms != null) { m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1f); }
                Debug.Log("[SkiView] foldin w1handle mat " + slot + " base=" + (bc != null) + " normal=" + (n != null) + " ms=" + (ms != null));
            }
            EditorUtility.SetDirty(m);
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), m);
        }
    }
}
