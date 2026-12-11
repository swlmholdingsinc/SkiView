#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SkiView
{
    /// <summary>211 UI diag (temporary, not shipped): ski colourway application in edit mode on a lake scene.</summary>
    public static class SkiView211Diag
    {
        public static void SkiColours()
        {
            string outDir = Path.GetFullPath("Logs/sv211diag"); Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            foreach (var scene in new[] { "Assets/SkiView/Scenes/SkiViewLake.unity", "Assets/SkiView/Scenes/SkiViewLake_saltwhite.unity" })
            {
                EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
                var game = Object.FindFirstObjectByType<SkiViewGame>(FindObjectsInactive.Include);
                if (game == null || game.ski == null) { sb.AppendLine(scene + ": no game/ski"); continue; }
                foreach (int b in new[] { 0, 1 })
                    for (int k = 0; k < SkiViewGame.SKI_NAMES.Length; k++)
                    {
                        SkiViewGame.ApplySkiTo(game.ski, k, b);
                        sb.Append(Path.GetFileNameWithoutExtension(scene)).Append(" bind=").Append(b).Append(" ski=").Append(SkiViewGame.SKI_NAMES[k]).Append(" :: ");
                        foreach (var r in game.ski.GetComponentsInChildren<Renderer>(false))
                        {
                            if (!r.enabled || r is ParticleSystemRenderer) continue;
                            sb.Append(r.transform.parent != null ? r.transform.parent.name + "/" : "").Append(r.name).Append("[");
                            foreach (var m in r.sharedMaterials)
                            {
                                if (m == null) { sb.Append("null,"); continue; }
                                var t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                                sb.Append(m.name).Append(":").Append(m.shader != null ? m.shader.name : "?").Append(":").Append(t != null ? t.name : "-").Append(",");
                            }
                            sb.Append("] ");
                        }
                        sb.AppendLine();
                        if (scene.EndsWith("SkiViewLake.unity") && (k <= 2)) Shot(game, Path.Combine(outDir, $"ski_b{b}_{SkiViewGame.SKI_IDS[k]}.png"));
                    }
            }
            File.WriteAllText(Path.Combine(outDir, "skicolours.txt"), sb.ToString());
            Debug.Log("[sv211diag] done\n" + sb);
        }

        static void Shot(SkiViewGame game, string path)
        {
            var go = new GameObject("sv211cam"); var cam = go.AddComponent<Camera>();
            var p = game.ski.position; var f = game.ski.forward; if (f.sqrMagnitude < 0.5f) f = Vector3.forward;
            cam.transform.position = p + Vector3.up * 2.2f - f * 0.6f + Vector3.Cross(Vector3.up, f) * 1.2f;
            cam.transform.LookAt(p); cam.fieldOfView = 45f; cam.nearClipPlane = 0.05f;
            var rt = new RenderTexture(960, 540, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(960, 540, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG()); RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
        }
    }
}
#endif
