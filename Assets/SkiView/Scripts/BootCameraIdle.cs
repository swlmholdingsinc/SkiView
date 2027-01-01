using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// OPTIONAL perf item found while answering the cedarbend question (Colin, Dec 10 2026). Zero look change. Diego decides.
    /// SkiViewBoot.EnsureBootCamera() creates "BootCamera" (DontDestroyOnLoad, tag MainCamera, depth -100, cullingMask Everything,
    /// solid-colour clear) when the boot scene has no MainCamera, and nothing ever disables it. So in every lake it renders the whole
    /// scene (cull + trees + shadows) before the Main Camera, whose skybox clear then overwrites it.
    /// Mateo devprofile cb_high_close_A: "RenderSingleCameraInternal: BootCamera" 15.86 ms main thread per frame on cedarbend,
    /// 3.12 ms on skiview (Main Camera 17.87 / 4.73, PlanarReflectionCamera 11.31 / 3.14).
    /// Fix: while another enabled camera with higher depth renders to the screen with a skybox or solid clear and a full viewport,
    /// the boot camera's cullingMask is 0 (it still clears; nothing is culled or drawn). Restored as soon as no such camera exists
    /// (loading screens keep the boot camera as before). The camera stays enabled and tagged, so Camera.main and every caller
    /// (SkiAudio, PlanarReflection fallback, head look) resolve exactly as today.
    /// Default: on for cedarbend only (this pack). -bootcamidle 1 = every scene, -bootcamidle 0 = off.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class BootCameraIdle : MonoBehaviour
    {
        static BootCameraIdle inst; static Camera[] buf = new Camera[16]; Camera boot; int savedMask; bool idled, logged;

        static int Mode   // -1 off, 0 cedarbend only, 1 everywhere
        {
            get
            {
                string a = SkiViewArgs.Get("bootcamidle") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_BOOTCAMIDLE");
                if (a == "0" || a == "off" || a == "false") return -1;
                return a == "1" || a == "on" || a == "true" || a == "all" ? 1 : 0;
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { inst = null; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (inst != null || Mode < 0) { if (Mode < 0) Debug.Log("[SkiView] bootcamidle OFF (kill switch)"); return; }
            var go = new GameObject("BootCameraIdle") { hideFlags = HideFlags.HideAndDontSave }; DontDestroyOnLoad(go); inst = go.AddComponent<BootCameraIdle>();
        }

        static bool Covers(Camera c, Camera boot) =>
            c != null && c != boot && c.isActiveAndEnabled && c.targetTexture == null && c.depth > boot.depth &&
            (c.clearFlags == CameraClearFlags.Skybox || c.clearFlags == CameraClearFlags.SolidColor) &&
            c.rect.x <= 0f && c.rect.y <= 0f && c.rect.width >= 1f && c.rect.height >= 1f;

        static int Cams() { if (Camera.allCamerasCount > buf.Length) buf = new Camera[Camera.allCamerasCount * 2]; return Camera.GetAllCameras(buf); }   // no per-frame GC

        void LateUpdate()   // a handful of cameras: negligible
        {
            int n = Cams();
            if (boot == null)
            {
                for (int i = 0; i < n; i++) { var c = buf[i]; if (c != null && c.name == "BootCamera" && c.gameObject.scene.name == "DontDestroyOnLoad") { boot = c; break; } }
                if (boot == null) return;
            }
            string lake = LakeWindyLook.LakeOf(SceneManager.GetActiveScene().name);
            bool scope = Mode == 1 || lake == "cedarbend";
            bool covered = false;
            if (scope) for (int i = 0; i < n; i++) if (Covers(buf[i], boot)) { covered = true; break; }
            if (covered && !idled) { savedMask = boot.cullingMask; boot.cullingMask = 0; idled = true; Log(lake, true); }
            else if (!covered && idled) { boot.cullingMask = savedMask; idled = false; Log(lake, false); }
        }
        void Log(string lake, bool on) { if (logged && on) return; logged = true; Debug.Log($"[SkiView] bootcamidle {(on ? "ON" : "restored")} lake={lake} mode={Mode} (BootCamera cullingMask {(on ? "0" : "restored")}; still enabled + tagged, Camera.main unchanged)"); }
        void OnDestroy() { if (boot != null && idled) boot.cullingMask = savedMask; if (inst == this) inst = null; }
    }
}
