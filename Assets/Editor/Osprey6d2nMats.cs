// 6d2n (Diego, Nov 27 2026): one-time Editor step for Holly v4-6d2n. Creates Resources/OSPREY211/M_OSPREY_Cornea.mat and M_OSPREY_TearLine.mat
// as real assets so the URP Lit transparent (+ preserve-specular premultiply) variants are included in the player build (a runtime-only
// variant can be stripped: the 6d2m lash lesson). SkiViewGame.Cornea6n/TearLine6n load these first and set the render queue at runtime.
// Run once on Booster after importing v4: menu SkiView/6d2n/Create OSPREY Cornea+TearLine mats, or -executeMethod SkiView.Osprey6d2nMats.Create
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace SkiView
{
    public static class Osprey6d2nMats
    {
        const string Dir = "Assets/SkiView/Resources/OSPREY211";

        [MenuItem("SkiView/6d2n/Create OSPREY Cornea+TearLine mats")]
        public static void Create()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) { Debug.LogError("[SkiView] 6d2n Osprey6d2nMats: URP Lit not found"); return; }
            if (!AssetDatabase.IsValidFolder(Dir)) { Debug.LogError("[SkiView] 6d2n Osprey6d2nMats: " + Dir + " missing (import Holly v4 first)"); return; }
            var cornea = new Material(lit) { name = "M_OSPREY_Cornea" };
            SkiViewGame.SetupCornea6n(cornea);
            Save(cornea, Dir + "/M_OSPREY_Cornea.mat");
            var tearTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/T_OSPREY_TearLine_BaseColorAlpha_256.png");
            var tear = new Material(lit) { name = "M_OSPREY_TearLine" };
            SkiViewGame.SetupTear6n(tear, tearTex);
            Save(tear, Dir + "/M_OSPREY_TearLine.mat");
            AssetDatabase.SaveAssets();
            Debug.Log("[SkiView] 6d2n Osprey6d2nMats: wrote M_OSPREY_Cornea.mat + M_OSPREY_TearLine.mat (tear tex " + (tearTex != null) + ")");
        }

        static void Save(Material m, string path)
        {
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { EditorUtility.CopySerialized(m, old); EditorUtility.SetDirty(old); }
            else AssetDatabase.CreateAsset(m, path);
        }
    }
}
#endif
