// Staged drop-in: shader-variant / PSO pre-warm during lake load.
// Destination (proposed): Assets/SkiView/Scripts/SkiViewShaderPrewarm.cs
// Hook (proposed): start from SkiViewBoot.LoadRoutine after LoadSceneAsync
// succeeds, before clearing LoadingKey, and/or from SkiViewLoadingUI while
// the loading screen is up. Offline staging only; not compiled or applied here.
//
// No ShaderVariantCollection asset exists under /workspace/SkiView/Assets
// on this box (search, 2026-11-27). Assign `collection` in the inspector or
// place a collection at the optional Resources path below. If none is
// assigned, this hook no-ops and logs once (it does not call
// Shader.WarmupAllShaders, which is unbounded and can hitch the load).
//
// Unity 6 API used: ShaderVariantCollection.WarmUpProgressively()
// (returns 0..1 progress; call again next frame). Budget is proposed
// (2.0 ms of WarmUp work per frame, plus at most 4 calls) so the loading
// screen stays responsive. Labelled proposed, not measured.

using System.Collections;
using Stopwatch = System.Diagnostics.Stopwatch;   // fold-in: "using System.Diagnostics" made Debug ambiguous with UnityEngine.Debug (CS0104)
using UnityEngine;

namespace SkiView
{
    public class SkiViewShaderPrewarm : MonoBehaviour
    {
        public const string DefaultResourcesPath = "SkiViewShaderVariants";
        public static float ProposedBudgetMsPerFrame = 2.0f;
        public static int ProposedMaxWarmupCallsPerFrame = 4;

        public ShaderVariantCollection collection;
        static SkiViewShaderPrewarm inst;
        static bool loggedMissing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!SkiFoldInSwitches.W1Prewarm) { Debug.Log("[SkiView] foldin w1prewarm OFF (SKIVIEW_W1PREWARM=0)"); return; }
            if (inst != null) return;
            var go = new GameObject("SV_ShaderPrewarm");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            inst = go.AddComponent<SkiViewShaderPrewarm>();
        }

        public static bool IsWarming { get; private set; }
        public static float Progress { get; private set; }

        /// <summary>Begin (or restart) a budgeted WarmUpProgressively pass.
        /// Safe to call from SkiViewBoot after a lake scene is loaded.</summary>
        public static Coroutine StartWarmup(ShaderVariantCollection cols = null)
        {
            if (inst == null) Boot();
            if (inst == null) return null;
            inst.collection = cols != null ? cols : inst.collection;
            if (inst.collection == null)
                inst.collection = Resources.Load<ShaderVariantCollection>(DefaultResourcesPath);
            if (inst.running != null) inst.StopCoroutine(inst.running);
            inst.running = inst.StartCoroutine(inst.WarmupRoutine());
            return inst.running;
        }

        Coroutine running;

        IEnumerator WarmupRoutine()
        {
            var cols = collection;
            if (cols == null || cols.shaderCount == 0)
            {
                if (!loggedMissing)
                {
                    loggedMissing = true;
                    Debug.Log("[SkiView] shader prewarm: no ShaderVariantCollection assigned; skipping (proposed: bake a collection of URP Lit / SkiView spray / water / skier variants).");
                }
                IsWarming = false;
                Progress = 1f;
                yield break;
            }

            IsWarming = true;
            Progress = 0f;
            var sw = new Stopwatch();
            // First call may compile; keep the per-frame budget even so.
            while (Progress < 1f)
            {
                sw.Restart();
                int calls = 0;
                while (Progress < 1f && calls < ProposedMaxWarmupCallsPerFrame &&
                       sw.Elapsed.TotalMilliseconds < ProposedBudgetMsPerFrame)
                {
                    Progress = cols.WarmUpProgressively(8) ? 1f : Mathf.Min(0.99f, Progress + 0.01f);   // fold-in: Unity 6000.3 API is bool WarmUpProgressively(int variantCount) (CS7036 on Booster)
                    calls++;
                    if (Progress >= 1f) break;
                }
                yield return null;
            }
            IsWarming = false;
            Progress = 1f;
            Debug.Log("[SkiView] shader prewarm complete");
        }
    }
}
