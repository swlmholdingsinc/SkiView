// Minimal WebGL build entry that runs the MH exclude hook (via BuildPipeline callbacks) and then the scanner.
// Menu: SkiView/Build WebGL (MH-free). CLI: -executeMethod SkiView.Editor.SkiViewMhWebGLBuild.BuildWebGLMhFree
// Does not change Android / iOS / Standalone build methods.
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SkiView.Editor
{
    public static class SkiViewMhWebGLBuild
    {
        static string[] EnabledScenes()
        {
            var list = new System.Collections.Generic.List<string>();
            foreach (var s in EditorBuildSettings.scenes) if (s != null && s.enabled) list.Add(s.path);
            return list.ToArray();
        }

        [MenuItem("SkiView/Build WebGL (MH-free)")]
        public static void BuildWebGLMhFree()
        {
            string root = SkiViewMhWebGLExcludeCore.ProjectRoot();
            string outp = Path.Combine(root, "Builds/WebGL-MH-free");
            Directory.CreateDirectory(outp);
            BuildReport r = null;
            try
            {
                r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EnabledScenes(),
                    locationPathName = outp,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None
                });
            }
            finally
            {
                // IPostprocessBuildWithReport is skipped when the build fails or BuildPlayer throws.
                if (!BuildPipeline.isBuildingPlayer) SkiViewMhWebGLExcludeCore.RestorePending("build-method-finally");
            }
            bool ok = r != null && r.summary.result == BuildResult.Succeeded;
            Debug.Log("[SkiView] mh-webgl build result=" + (r != null ? r.summary.result.ToString() : "null"));
            string report = Path.Combine(root, "SkiViewMhWebGLExclude.scan.txt");
            int rc = SkiViewMhWebGLScan.Scan(outp, report);
            if (!ok || rc != 0) throw new System.Exception("mh-webgl: build or scan failed. See " + report);
        }
    }
}
