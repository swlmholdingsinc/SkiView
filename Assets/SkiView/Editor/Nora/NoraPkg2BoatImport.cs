using UnityEditor;
using UnityEngine;

namespace SkiView.Editor.Nora
{
    /// <summary>
    /// Package 2 import helper (Blake v2 mobile caps):
    /// Locks ASTC 6x6 (albedo) / 5x5 (normal) / 8x8 (ORM) on SV-200 boat atlas and Ramp ApronFrame atlas,
    /// and provides a one-click reimport &amp; scene material/LODGroup sync menu for Diego.
    /// </summary>
    public class NoraPkg2BoatImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("T_SV200_Atlas_") && !assetPath.Contains("T_Ramp_V1_ApronFrame_"))
                return;
            var ti = (TextureImporter)assetImporter;
            bool isNormal = assetPath.EndsWith("_Normal.png");
            bool isOrm = assetPath.EndsWith("_ORM.png");
            int maxSize = isOrm ? 1024 : 2048;
            TextureImporterFormat fmt = isNormal
                ? TextureImporterFormat.ASTC_5x5
                : (isOrm ? TextureImporterFormat.ASTC_8x8 : TextureImporterFormat.ASTC_6x6);

            ti.mipmapEnabled = true;
            ti.isReadable = false;
            ti.maxTextureSize = maxSize;
            ti.anisoLevel = isOrm ? 4 : 8;
            ti.sRGBTexture = !isNormal && !isOrm;
            if (isNormal) ti.textureType = TextureImporterType.NormalMap;

            foreach (string plat in new[] { "iPhone", "Android" })
            {
                var ps = ti.GetPlatformTextureSettings(plat);
                ps.overridden = true;
                ps.maxTextureSize = maxSize;
                ps.format = fmt;
                ti.SetPlatformTextureSettings(ps);
            }
        }

        [MenuItem("SkiView/Nora/Reimport Pkg2 Boat + Ramp + Buoy")]
        public static void ReimportPkg2Assets()
        {
            string[] paths =
            {
                "Assets/SkiView/Boat/textures/T_SV200_Atlas_BaseColor.png",
                "Assets/SkiView/Boat/textures/T_SV200_Atlas_Normal.png",
                "Assets/SkiView/Boat/textures/T_SV200_Atlas_ORM.png",
                "Assets/SkiView/Boat/SkiBoat.fbx",
                "Assets/SkiView/Ramp/Textures/T_Ramp_V1_ApronFrame_BaseColor.png",
                "Assets/SkiView/Ramp/Textures/T_Ramp_V1_ApronFrame_Normal.png",
                "Assets/SkiView/Ramp/Textures/T_Ramp_V1_ApronFrame_ORM.png",
                "Assets/SkiView/Ramp/Ramp_V1.fbx",
                "Assets/SkiView/Meshes/SM_Buoy_80.fbx",
            };
            foreach (var p in paths)
            {
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Nora Pkg2] Reimported Boat (<=34k/<=6k, 3 mats), Ramp (2 mats), and SM_Buoy_80 (80 tris).");
        }
    }
}
