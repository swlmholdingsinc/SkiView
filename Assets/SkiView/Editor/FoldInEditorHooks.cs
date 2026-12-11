using System.IO;
using UnityEditor;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Fold-in W1-W3 (Diego): compile-time editor hook. After every script compile / domain reload, if the audio Bank inputs stamp
    /// (builder version + audio-6d2n and Wave 3 manifests) differs from the last successful build, rebuild the Bank once
    /// (SkiViewBuilderAudio.Setup) and author the Wave 1 handle materials. Once per editor session; never in play mode.
    /// Disable with env SKIVIEW_FOLDIN_EDITORHOOK=0. Batch: -executeMethod SkiView.FoldInEditorHooks.Batch (exit 3 on BANK_SHORT).
    /// </summary>
    [InitializeOnLoad]
    public static class FoldInEditorHooks
    {
        const string SESSION_KEY = "SkiView.FoldIn.BankHookRan";

        static FoldInEditorHooks()
        {
            if (System.Environment.GetEnvironmentVariable("SKIVIEW_FOLDIN_EDITORHOOK") == "0") { Debug.Log("[SkiView] foldin editorhook OFF (SKIVIEW_FOLDIN_EDITORHOOK=0)"); return; }
            if (Application.isBatchMode) return;   // batch builds call Batch() explicitly (delayCall may not run before -quit)
            EditorApplication.delayCall += Check;
        }

        static void Check()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || SessionState.GetBool(SESSION_KEY, false)) return;
            string want = SkiViewBuilderAudio.InputsStamp();
            string have = File.Exists(SkiViewBuilderAudio.STAMP) ? File.ReadAllText(SkiViewBuilderAudio.STAMP) : "";
            Debug.Log("[SkiView] foldin editorhook bank stamp " + (want == have ? "current" : "stale -> rebuilding") + " (" + want + ")");
            if (want == have) return;
            SessionState.SetBool(SESSION_KEY, true);
            Wave1HandleImport.Run();
            SkiViewBuilderAudio.Setup();
        }

        public static void Batch()
        {
            Wave1HandleImport.Run();
            bool w3 = FoldInW3TestGate.Verify();   // stale/absent gate -> w3_all ships OFF
            SkiViewBuilderAudio.BuildBatch();
            Debug.Log("[SkiView] foldin batch done bank=" + (SkiViewBuilderAudio.LastBuildOk ? "BANK_OK" : "BANK_SHORT") + " w3gate=" + (w3 ? "PASS" : "OFF"));
        }
    }
}
