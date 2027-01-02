using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SkiView
{
    /// <summary>
    /// Top-tier (iPhone 16 Pro Max High) planar water reflection per Blake Perf Gate v3.
    /// - One shared hidden URP camera, color RT <= 717x330 (ARGB32 + 16-bit depth, no MSAA, no mips, ~1.35 MB <= 4 MB).
    /// - Culling mask: "ReflectShore" layer only (shoreline trees/impostors, houses, docks; never skier/boat/gear/spray/particles/water).
    /// - 300 m far clip, oblique near clip at waterY, no shadows, no post-processing, no extra lights, low LOD / impostor bias.
    /// - Respects LakeDetail.NoTreeReflectLakes (cached once in Awake; zero edits to LakeDetail.cs).
    /// - Update rate <= 30 Hz (every other frame at 60 FPS); skips when water is not visible.
    /// - Zero per-frame GC allocations: all cameras, matrices, vectors, layer masks, and shader IDs are cached.
    /// - RT is created once when enabled and cached; only released/rebuilt on tier change (enable/disable or ForceProbeFallback), never per frame or on resize.
    /// - Leaves legacy PlanarReflection.cs (GUID 9676fd08...) completely untouched.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1050)]
    public class SkiViewPlanarReflectionColin : MonoBehaviour
    {
        public const string REFLECT_SHORE_LAYER_NAME = "ReflectShore";
        public const int DEFAULT_REFLECT_SHORE_LAYER = 8;
        public const int MAX_RT_WIDTH = 717;
        public const int MAX_RT_HEIGHT = 330;

        [Header("Water Plane & Camera")]
        public Camera sourceCamera;
        public float waterY = 0f;
        public float clipPlaneOffset = 0.05f;
        public float farClipPlane = 300f;

        [Header("Performance (Blake v3)")]
        [Range(128, MAX_RT_WIDTH)] public int rtWidth = MAX_RT_WIDTH;
        [Range(128, MAX_RT_HEIGHT)] public int rtHeight = MAX_RT_HEIGHT;
        [Range(0.1f, 0.5f)] public float reflectionLodBias = 0.25f;
        public int reflectionMaxLodLevel = 1;
        public float maxUpdateHz = 30f;
        public bool respectNoTreeReflectLakes = true;
        public bool flipY = false;

        // Cached shader IDs (zero string allocs)
        static readonly int ID_PlanarReflTex = Shader.PropertyToID("_PlanarReflTex");
        static readonly int ID_ColinPlanarReflOn = Shader.PropertyToID("_ColinPlanarReflOn");
        static readonly int ID_ColinPlanarReflFlipY = Shader.PropertyToID("_ColinPlanarReflFlipY");
        static readonly string[] FallbackNoTreeLakes = { "cedarbend", "harrowpond", "gulfwind", "calderacove", "heronmarsh", "villaserena" };

        // Cached runtime state (zero per-frame allocations)
        Camera _sourceCam;
        Camera _reflCam;
        GameObject _reflCamGo;
        UniversalAdditionalCameraData _reflCamData;
        RenderTexture _rt;
        Terrain _terrain;
        SkiViewInstancedTreesColin _instancedTrees;
        int _reflectShoreLayer = DEFAULT_REFLECT_SHORE_LAYER;
        int _cullingMask;
        bool _isNoTreeReflectLake;
        bool _waterVisible = true;
        bool _probeFallbackLocked;
        bool _initialized;
        float _lastUpdateTime = -999f;
        int _lastRenderFrame = -999;

        // Pre-allocated math scratch fields (value types, zero heap allocs)
        Matrix4x4 _reflMat;
        Matrix4x4 _worldToCam;
        Matrix4x4 _projMat;
        Vector4 _clipPlaneWS;
        Vector4 _clipPlaneCS;

        // Read-only telemetry
        public RenderTexture ReflectionRT => _rt;
        public Camera ReflectionCamera => _reflCam;

        public void PrepareReflectionCameraOnly(Camera src)
        {
            InitializeOnce();
            if (_probeFallbackLocked) return;
            if (src == null) src = _sourceCam;
            if (src == null) return;
            EnsureRT();
            EnsureReflectionCamera();
            if (_rt == null || _reflCam == null) return;
            _reflCam.fieldOfView = src.fieldOfView;
            _reflCam.aspect = src.aspect;
            _reflCam.nearClipPlane = src.nearClipPlane;
            _reflCam.farClipPlane = Mathf.Min(src.farClipPlane, farClipPlane);
            _reflCam.orthographic = src.orthographic;
            _reflCam.orthographicSize = src.orthographicSize;
            _reflCam.cullingMask = _cullingMask;
            _reflCam.targetTexture = _rt;
            _reflCam.ResetProjectionMatrix();
            float d = -waterY - clipPlaneOffset;
            _clipPlaneWS.x = 0f; _clipPlaneWS.y = 1f; _clipPlaneWS.z = 0f; _clipPlaneWS.w = d;
            CalculateReflectionMatrix(ref _reflMat, _clipPlaneWS);
            _reflCam.transform.position = _reflMat.MultiplyPoint(src.transform.position);
            _reflCam.transform.rotation = src.transform.rotation;
            _worldToCam = src.worldToCameraMatrix * _reflMat;
            _reflCam.worldToCameraMatrix = _worldToCam;
            _clipPlaneCS = CameraSpacePlane(_worldToCam, waterY, clipPlaneOffset);
            _projMat = _reflCam.CalculateObliqueMatrix(_clipPlaneCS);
            _reflCam.projectionMatrix = _projMat;
            if (_instancedTrees == null) _instancedTrees = UnityEngine.Object.FindFirstObjectByType<SkiViewInstancedTreesColin>();
            if (_instancedTrees != null && _instancedTrees.enableShorelineReflections) _instancedTrees.SubmitForReflectionCamera(_reflCam, src, waterY, _reflectShoreLayer, farClipPlane);
        }
        public int RTWidth => _rt != null ? _rt.width : Mathf.Clamp(rtWidth, 64, MAX_RT_WIDTH);
        public int RTHeight => _rt != null ? _rt.height : Mathf.Clamp(rtHeight, 64, MAX_RT_HEIGHT);
        public float RTMemoryMB => (RTWidth * RTHeight * 6.0f) / (1024f * 1024f); // 4 B ARGB32 + 2 B Depth16
        public bool IsNoTreeReflectLake => _isNoTreeReflectLake;
        public bool IsProbeFallbackLocked => _probeFallbackLocked;
        public bool IsActiveAndReady => enabled && !_probeFallbackLocked && _rt != null && _reflCam != null;

        void Awake()
        {
            InitializeOnce();
        }

        void InitializeOnce()
        {
            if (_initialized) return;
            _initialized = true;

            _sourceCam = sourceCamera != null ? sourceCamera : GetComponent<Camera>();
            if (_sourceCam == null) _sourceCam = Camera.main;

            int layerIdx = LayerMask.NameToLayer(REFLECT_SHORE_LAYER_NAME);
            _reflectShoreLayer = layerIdx >= 0 ? layerIdx : DEFAULT_REFLECT_SHORE_LAYER;
            _cullingMask = 1 << _reflectShoreLayer;

            _terrain = Terrain.activeTerrain;
            _isNoTreeReflectLake = CheckNoTreeReflectLakeOnce();
        }

        bool CheckNoTreeReflectLakeOnce()
        {
            string sceneName = gameObject.scene.name;
            if (string.IsNullOrEmpty(sceneName)) return false;

            string[] list = FallbackNoTreeLakes;
            try
            {
                FieldInfo fi = typeof(LakeDetail).GetField("NoTreeReflectLakes", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (fi != null && fi.GetValue(null) is string[] reflectedList && reflectedList.Length > 0)
                    list = reflectedList;
            }
            catch { /* fallback list already matches LakeDetail.NoTreeReflectLakes */ }

            for (int i = 0; i < list.Length; i++)
            {
                if (sceneName.IndexOf(list[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        void OnEnable()
        {
            InitializeOnce();
            if (_probeFallbackLocked)
            {
                DisableShaderGlobals();
                enabled = false;
                return;
            }
            EnsureRT();
            EnsureReflectionCamera();
            _lastUpdateTime = -999f;
            _lastRenderFrame = -999;
        }

        void OnDisable()
        {
            DisableShaderGlobals();
            ReleaseRT();
        }

        void OnDestroy()
        {
            DisableShaderGlobals();
            ReleaseRT();
            if (_reflCamGo != null)
            {
                if (Application.isPlaying) Destroy(_reflCamGo);
                else DestroyImmediate(_reflCamGo);
                _reflCamGo = null;
                _reflCam = null;
                _reflCamData = null;
            }
        }

        /// <summary>
        /// Diego's memory-warning / frame-budget fallback hook.
        /// Immediately disables planar reflection, releases the RT, and locks probe-only fallback until next lake load.
        /// </summary>
        public void ForceProbeFallback()
        {
            _probeFallbackLocked = true;
            DisableShaderGlobals();
            ReleaseRT();
            enabled = false;
        }

        /// <summary>
        /// Optional hook to clear probe fallback after a fresh lake load if the component is reused across scenes.
        /// </summary>
        public void ClearProbeFallback()
        {
            _probeFallbackLocked = false;
        }

        /// <summary>
        /// Diego's water-visibility callback. When false, reflection camera updates are skipped (zero GPU/CPU work).
        /// </summary>
        public void SetWaterVisible(bool visible)
        {
            _waterVisible = visible;
        }

        void EnsureRT()
        {
            if (_rt != null) return; // Created once and cached; never reallocated per frame or on resize
            int w = Mathf.Clamp(rtWidth, 64, MAX_RT_WIDTH);
            int h = Mathf.Clamp(rtHeight, 64, MAX_RT_HEIGHT);
            var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 16)
            {
                msaaSamples = 1,
                useMipMap = false,
                autoGenerateMips = false,
                sRGB = (QualitySettings.activeColorSpace == ColorSpace.Linear),
                memoryless = RenderTextureMemoryless.None
            };
            _rt = new RenderTexture(desc);
            _rt.name = "SkiViewPlanarReflColin_RT";
            _rt.filterMode = FilterMode.Bilinear;
            _rt.wrapMode = TextureWrapMode.Clamp;
            _rt.hideFlags = HideFlags.HideAndDontSave;
            _rt.Create();
        }

        void ReleaseRT()
        {
            if (_reflCam != null) _reflCam.targetTexture = null;
            if (_rt != null)
            {
                _rt.Release();
                if (Application.isPlaying) Destroy(_rt);
                else DestroyImmediate(_rt);
                _rt = null;
            }
        }

        void EnsureReflectionCamera()
        {
            if (_reflCam != null) return;
            _reflCamGo = new GameObject("SkiViewPlanarReflColin_Cam");
            _reflCamGo.hideFlags = HideFlags.HideAndDontSave;
            _reflCam = _reflCamGo.AddComponent<Camera>();
            _reflCam.enabled = false;
            _reflCam.cameraType = CameraType.Reflection;
            _reflCam.clearFlags = CameraClearFlags.SolidColor;
            _reflCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _reflCam.allowHDR = false;
            _reflCam.allowMSAA = false;
            _reflCam.useOcclusionCulling = false;
            _reflCam.depthTextureMode = DepthTextureMode.None;
            _reflCam.cullingMask = _cullingMask;

            _reflCamData = _reflCamGo.GetComponent<UniversalAdditionalCameraData>();
            if (_reflCamData == null) _reflCamData = _reflCamGo.AddComponent<UniversalAdditionalCameraData>();
            _reflCamData.renderShadows = false;
            _reflCamData.renderPostProcessing = false;
            _reflCamData.requiresColorOption = CameraOverrideOption.Off;
            _reflCamData.requiresDepthOption = CameraOverrideOption.Off;
            _reflCamData.antialiasing = AntialiasingMode.None;
            _reflCamData.stopNaN = false;
            _reflCamData.dithering = false;
        }

        public static void DisableShaderGlobals()
        {
            Shader.DisableKeyword("_SKIVIEW_COLIN_PLANAR_REFL");
            Shader.SetGlobalFloat(ID_ColinPlanarReflOn, 0f);
            Shader.SetGlobalFloat(ID_ColinPlanarReflFlipY, 0f);
            Shader.SetGlobalTexture(ID_PlanarReflTex, null);
        }

        void LateUpdate()
        {
            if (_probeFallbackLocked || !_waterVisible) return;
            if (_sourceCam == null) return;

            // Enforce <= 30 Hz (and at most every other frame at 60 FPS)
            int frame = Time.frameCount;
            if (frame - _lastRenderFrame < 2) return;
            float now = Time.unscaledTime;
            float minInterval = maxUpdateHz > 0.01f ? (1f / maxUpdateHz) : (1f / 30f);
            if (now - _lastUpdateTime < minInterval) return;

            // Skip when camera is under water or looking almost straight up away from the lake
            Vector3 camPos = _sourceCam.transform.position;
            if (camPos.y <= waterY + 0.05f) return;
            if (_sourceCam.transform.forward.y > 0.85f && camPos.y > waterY + 5f) return;

            _lastUpdateTime = now;
            _lastRenderFrame = frame;
            RenderReflectionInternal(_sourceCam);
        }

        /// <summary>
        /// Renders the planar reflection immediately for a given camera (used by Editor headless captures and explicit warmup).
        /// </summary>
        public void RenderReflectionImmediate(Camera srcCam)
        {
            InitializeOnce();
            if (_probeFallbackLocked) { DisableShaderGlobals(); return; }
            if (srcCam == null) srcCam = _sourceCam;
            if (srcCam == null) return;
            EnsureRT();
            EnsureReflectionCamera();
            RenderReflectionInternal(srcCam);
        }

        void RenderReflectionInternal(Camera src)
        {
            if (_rt == null || _reflCam == null) return;

            // Configure reflection camera from source camera (zero allocations)
            _reflCam.fieldOfView = src.fieldOfView;
            _reflCam.aspect = src.aspect;
            _reflCam.nearClipPlane = src.nearClipPlane;
            _reflCam.farClipPlane = Mathf.Min(src.farClipPlane, farClipPlane);
            _reflCam.orthographic = src.orthographic;
            _reflCam.orthographicSize = src.orthographicSize;
            _reflCam.cullingMask = _cullingMask;
            _reflCam.targetTexture = _rt;

            // Reflection matrix across horizontal plane y = waterY
            float d = -waterY - clipPlaneOffset;
            _clipPlaneWS.x = 0f; _clipPlaneWS.y = 1f; _clipPlaneWS.z = 0f; _clipPlaneWS.w = d;
            CalculateReflectionMatrix(ref _reflMat, _clipPlaneWS);

            Vector3 srcPos = src.transform.position;
            Vector3 reflPos = _reflMat.MultiplyPoint(srcPos);
            _reflCam.transform.position = reflPos;
            _reflCam.transform.rotation = src.transform.rotation;

            _worldToCam = src.worldToCameraMatrix * _reflMat;
            _reflCam.worldToCameraMatrix = _worldToCam;

            // Oblique near clip plane at water surface
            _clipPlaneCS = CameraSpacePlane(_worldToCam, waterY, clipPlaneOffset);
            _reflCam.ResetProjectionMatrix();
            _projMat = _reflCam.CalculateObliqueMatrix(_clipPlaneCS);
            _reflCam.projectionMatrix = _projMat;

            // Save global LOD & Terrain state (value types, zero GC)
            float prevLodBias = QualitySettings.lodBias;
            int prevMaxLod = QualitySettings.maximumLODLevel;
            bool prevInvert = GL.invertCulling;

            if (_instancedTrees == null) _instancedTrees = UnityEngine.Object.FindFirstObjectByType<SkiViewInstancedTreesColin>(); bool includeTerrainTrees = (_instancedTrees == null) && (_terrain != null) && !(respectNoTreeReflectLakes && _isNoTreeReflectLake);
            bool prevDrawHeightmap = false;
            float prevTreeDist = 0f;
            float prevBillboardDist = 0f;
            int prevTerrainLayer = 0;

            try
            {
                QualitySettings.lodBias = reflectionLodBias;
                QualitySettings.maximumLODLevel = reflectionMaxLodLevel;
                GL.invertCulling = true;

                if (includeTerrainTrees)
                {
                    prevDrawHeightmap = _terrain.drawHeightmap;
                    prevTreeDist = _terrain.treeDistance;
                    prevBillboardDist = _terrain.treeBillboardDistance;
                    prevTerrainLayer = _terrain.gameObject.layer;

                    _terrain.drawHeightmap = false;
                    _terrain.treeDistance = farClipPlane;
                    _terrain.treeBillboardDistance = 5f; // Impostors / billboards only in reflection
                    _terrain.gameObject.layer = _reflectShoreLayer;
                }

                if (_instancedTrees == null) _instancedTrees = UnityEngine.Object.FindFirstObjectByType<SkiViewInstancedTreesColin>();
                if (_instancedTrees != null && _instancedTrees.enableShorelineReflections) _instancedTrees.SubmitForReflectionCamera(_reflCam, src, waterY, _reflectShoreLayer, farClipPlane);
                _reflCam.Render();
            }
            finally
            {
                if (includeTerrainTrees)
                {
                    _terrain.drawHeightmap = prevDrawHeightmap;
                    _terrain.treeDistance = prevTreeDist;
                    _terrain.treeBillboardDistance = prevBillboardDist;
                    _terrain.gameObject.layer = prevTerrainLayer;
                }
                GL.invertCulling = prevInvert;
                QualitySettings.lodBias = prevLodBias;
                QualitySettings.maximumLODLevel = prevMaxLod;
            }

            Shader.EnableKeyword("_SKIVIEW_COLIN_PLANAR_REFL");
            Shader.SetGlobalTexture(ID_PlanarReflTex, _rt);
            Shader.SetGlobalFloat(ID_ColinPlanarReflOn, 1f);
            Shader.SetGlobalFloat(ID_ColinPlanarReflFlipY, flipY ? 1f : 0f);
        }

        static void CalculateReflectionMatrix(ref Matrix4x4 m, Vector4 p)
        {
            m.m00 = 1f - 2f * p.x * p.x;
            m.m01 = -2f * p.x * p.y;
            m.m02 = -2f * p.x * p.z;
            m.m03 = -2f * p.w * p.x;

            m.m10 = -2f * p.y * p.x;
            m.m11 = 1f - 2f * p.y * p.y;
            m.m12 = -2f * p.y * p.z;
            m.m13 = -2f * p.w * p.y;

            m.m20 = -2f * p.z * p.x;
            m.m21 = -2f * p.z * p.y;
            m.m22 = 1f - 2f * p.z * p.z;
            m.m23 = -2f * p.w * p.z;

            m.m30 = 0f; m.m31 = 0f; m.m32 = 0f; m.m33 = 1f;
        }

        static Vector4 CameraSpacePlane(Matrix4x4 worldToCam, float planeY, float offset)
        {
            Vector3 offsetPos = new Vector3(0f, planeY + offset, 0f);
            Vector3 cpos = worldToCam.MultiplyPoint(offsetPos);
            Vector3 cnormal = worldToCam.MultiplyVector(Vector3.up).normalized;
            return new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
        }
    }
}
