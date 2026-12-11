using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;
using SkiView.Wave3;

namespace SkiView.UI
{
    /// <summary>Title-art hook (fold-in-w123, Karthik 28 Nov 2026). If StreamingAssets/TitleArt/title.png|.jpg is present, the title / main menu
    /// shows it aspect-filled in place of the boat scene; otherwise the boat title is untouched. SKIVIEW_TITLE_ART auto|1|0 (default auto).
    /// No asset ships in this build, so the build looks identical. New file only: no store file is edited.</summary>
    public partial class SkiViewUI
    {
        Image titleArtEl;

        /// <summary>Insert the art behind the title UI. Returns false (boat stays) if the title screen is not built.</summary>
        internal bool TitleArtApply(Texture2D tex)
        {
            var t = root?.Q("title"); var tr = t?.Q("title-root");
            if (tr == null || tex == null) return false;
            if (titleArtEl == null)
            {
                titleArtEl = new Image { name = "title-art", scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                var s = titleArtEl.style; s.position = Position.Absolute; s.left = s.right = s.top = s.bottom = 0;
                tr.Insert(0, titleArtEl);
            }
            titleArtEl.image = tex;
            return true;
        }
    }

    /// <summary>Loads the title art once at startup and hands it to SkiViewUI.</summary>
    public sealed class SkiViewTitleArt : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var mode = TitleArtPolicy.ParseMode(System.Environment.GetEnvironmentVariable(TitleArtPolicy.Switch) ?? SkiViewArgs.Get("title_art"));
            string sa = Application.streamingAssetsPath;
            bool remote = sa.Contains("://") || Application.platform == RuntimePlatform.WebGLPlayer;
            string path = TitleArtPolicy.ResolvePath(sa, File.Exists, remote);
            if (!TitleArtPolicy.ShouldTry(mode, path))
            {
                Debug.Log(TitleArtPolicy.Describe(mode, path, TitleArtPolicy.Show.Boat, mode == TitleArtPolicy.Mode.Off ? "switch off" : "no file under " + sa + "/" + TitleArtPolicy.Folder));
                return;
            }
            var go = new GameObject("SkiViewTitleArt") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<SkiViewTitleArt>().StartCoroutine(go.GetComponent<SkiViewTitleArt>().Run(mode, path, remote));
        }

        Texture2D tex;

        IEnumerator Run(TitleArtPolicy.Mode mode, string path, bool remote)
        {
            bool ok = false; string why = "decoded";
            if (remote)
            {
                using (var rq = UnityWebRequestTexture.GetTexture(path))
                {
                    yield return rq.SendWebRequest();
                    if (rq.result == UnityWebRequest.Result.Success) { tex = DownloadHandlerTexture.GetContent(rq); ok = tex != null; }
                    else why = "load failed: " + rq.error;
                }
            }
            else
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "TitleArt", wrapMode = TextureWrapMode.Clamp };
                    ok = tex.LoadImage(bytes, true);
                    if (!ok) why = "corrupt image (" + bytes.Length + " bytes)";
                }
                catch (System.Exception e) { ok = false; why = "read failed: " + e.GetType().Name; }
            }
            var show = TitleArtPolicy.Decide(mode, path, ok, tex != null ? tex.width : 0, tex != null ? tex.height : 0);
            if (ok && show == TitleArtPolicy.Show.Boat) why = "image too small " + tex.width + "x" + tex.height;
            if (show == TitleArtPolicy.Show.Art)
            {
                float t0 = Time.realtimeSinceStartup; bool applied = false;
                while (!applied && Time.realtimeSinceStartup - t0 < 30f)
                {
                    var ui = SkiViewUI.Instance;
                    if (ui != null) applied = ui.TitleArtApply(tex);
                    if (!applied) yield return null;
                }
                if (!applied) { show = TitleArtPolicy.Show.Boat; why = "title screen not found"; }
                else why = "applied " + tex.width + "x" + tex.height + " aspect-fill";
            }
            Debug.Log(TitleArtPolicy.Describe(mode, path, show, why));
            if (show == TitleArtPolicy.Show.Boat && tex != null) { Destroy(tex); tex = null; }
            if (show == TitleArtPolicy.Show.Boat) Destroy(gameObject);
        }
    }
}
