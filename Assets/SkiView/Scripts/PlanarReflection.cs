using UnityEngine;

namespace SkiView
{
    // SV_U_colin_waterpkg_v03 — Blake Perf Gate v2 compliance:
    // No planar-reflection camera renders at runtime on ANY tier (phone, tablet, desktop).
    // GUID (9676fd08cfd8ec1788f87cc4c0d4d625) and serialized fields / public constants preserved
    // so scenes and camera scripts compile and deserialize cleanly with zero missing-script warnings.
    // _SKIVIEW_PLANAR_REFLECTION is kept permanently disabled; water reflections use baked/blurred
    // cubemap / reflection probe + Fresnel only (no SSR, no GrabPass, no planar reflection).
    public class PlanarReflection : MonoBehaviour
    {
        public const int NO_REFLECT_LAYER = 30, FP_LAYER = 31, SKIER_BODY_LAYER = 29;

        public Camera source;
        public float waterY = 0f, clipOffset = 0.05f;
        [Range(0.1f, 1f)] public float resolutionScale = 0.5f, mobileResolutionScale = 0.25f;
        public float desktopSupersample = 1.5f;
        public LayerMask reflectLayers = ~(1 << 4);
        public float farClip = 1600f;
        public bool forceFlipY = false;

        public static bool ReflectTrees = false;
        public static bool ForceOff = true;

        static readonly int ID_On = Shader.PropertyToID("_PlanarReflectionOn");
        static readonly int ID_Flip = Shader.PropertyToID("_PlanarReflectionFlipY");

        static void ForcePlanarOff()
        {
            Shader.DisableKeyword("_SKIVIEW_PLANAR_REFLECTION");
            Shader.SetGlobalFloat(ID_On, 0f);
            Shader.SetGlobalFloat(ID_Flip, 0f);
        }

        void Awake() => ForcePlanarOff();
        void OnEnable() => ForcePlanarOff();
        void OnDisable() => ForcePlanarOff();
        void OnDestroy() => ForcePlanarOff();

        public void UpdatePose() => ForcePlanarOff();
        public void RenderNow() => ForcePlanarOff();
    }
}
