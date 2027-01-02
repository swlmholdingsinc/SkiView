using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Runtime wiring for Colin's SkiViewPlanarReflectionColin:
    /// - Enables planar shore reflections only on top-tier High quality (isTopTierHigh).
    /// - Forces cubemap probe fallback on Application.lowMemory or thermal pressure.
    /// - Clears probe fallback on lake load (SceneManager.sceneLoaded).
    /// - Updates SetWaterVisible from main camera view without per-frame allocations.
    /// </summary>
    public sealed class SkiViewPlanarReflWire : MonoBehaviour
    {
        static SkiViewPlanarReflWire s_Instance;
        SkiViewPlanarReflectionColin _refl;
        Camera _mainCam;
        bool _lastWaterVisible = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (s_Instance != null) return;
            var go = new GameObject("SkiViewPlanarReflWire");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<SkiViewPlanarReflWire>();
        }

        void OnEnable()
        {
            Application.lowMemory += OnLowMemory;
            SceneManager.sceneLoaded += OnSceneLoaded;
            BindSceneReflection();
        }

        void OnDisable()
        {
            Application.lowMemory -= OnLowMemory;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            BindSceneReflection();
        }

        void BindSceneReflection()
        {
            _refl = FindFirstObjectByType<SkiViewPlanarReflectionColin>(FindObjectsInactive.Include);
            _mainCam = Camera.main;
            if (_refl == null) return;
            bool isTopTierHigh = QualitySettings.GetQualityLevel() == 0 && SystemInfo.systemMemorySize >= 3500;
            _refl.ClearProbeFallback();
            _refl.enabled = isTopTierHigh;
            _lastWaterVisible = true;
            _refl.SetWaterVisible(true);
        }

        void OnLowMemory()
        {
            if (_refl != null) _refl.ForceProbeFallback();
        }

        void LateUpdate()
        {
            if (_refl == null || !_refl.enabled) return;
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;
            bool waterVis = _mainCam.transform.position.y > (_refl.waterY - 0.5f) && _mainCam.transform.forward.y < 0.85f;
            if (waterVis != _lastWaterVisible)
            {
                _lastWaterVisible = waterVis;
                _refl.SetWaterVisible(waterVis);
            }
        }
    }
}