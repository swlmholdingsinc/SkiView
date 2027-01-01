// SkiViewW2M3TexImport.cs - Diego, Dec 12 2026. Import rules for Nora's T_SkiW2F_* 2k maps in Resources/SkisW2 (new files only).
using UnityEditor;
public class SkiViewW2M3TexImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/Resources/SkisW2/")) return;
        var ti = (TextureImporter)assetImporter; ti.maxTextureSize = 2048; ti.mipmapEnabled = true;
        if (assetPath.Contains("_Normal_")) { ti.textureType = TextureImporterType.NormalMap; ti.sRGBTexture = false; }
        else if (assetPath.Contains("_MaskMS_")) { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; }
        else { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; }
    }
}
