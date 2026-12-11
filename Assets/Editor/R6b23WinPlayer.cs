using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SkiView
{
    /// <summary>r6b23 diagnostic Win64 player. Release build (not Development), so SkiViewDevHud.Allowed is false.</summary>
    public static class R6b23WinPlayer
    {
        public static void Build()
        {
            const string scene = "Assets/SkiView/Scenes/SkiViewLake.unity"; // diagnostic: home lake, no Addressables catalog in this tree
            if (!File.Exists(scene)) throw new Exception("missing " + scene);
            Directory.CreateDirectory("Build/Win64");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = Path.GetFullPath("Build/Win64/SkiView.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            var r = BuildPipeline.BuildPlayer(opts);
            if (r.summary.result != BuildResult.Succeeded)
                throw new Exception("Win64 build failed: " + r.summary.result + " errors=" + r.summary.totalErrors);
            Debug.Log("[SkiView] r6b23 Win64 build ok size=" + r.summary.totalSize + " path=" + opts.locationPathName);
        }
    }
}

