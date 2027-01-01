// Editor wrapper so the menu build can scan. The same scan is implemented for the box in Tools/scan-webgl-mh.py.
using System.IO;
using UnityEngine;

namespace SkiView.Editor
{
    public static class SkiViewMhWebGLScan
    {
        public static int Scan(string buildDir, string reportPath)
        {
            // Delegate to the python scanner when python3 is on PATH; otherwise do a managed byte scan.
            string root = SkiViewMhWebGLExcludeCore.ProjectRoot();
            string tool = Path.Combine(root, "Tools/scan-webgl-mh.py");
            string addr = Path.Combine(Application.dataPath, "AddressableAssetsData");
            string args = "\"" + tool + "\" --build \"" + buildDir + "\" --report \"" + reportPath + "\"";
            if (Directory.Exists(addr)) args += " --addressables \"" + addr + "\"";
            foreach (var m in SkiViewMhWebGLExcludeCore.MhMetaRoots()) args += " --meta-root \"" + m + "\"";
            if (File.Exists(tool))
            {
                var psi = new System.Diagnostics.ProcessStartInfo("python3", args)
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                try
                {
                    var pr = System.Diagnostics.Process.Start(psi);
                    string o = pr.StandardOutput.ReadToEnd() + pr.StandardError.ReadToEnd();
                    pr.WaitForExit();
                    Debug.Log(o);
                    return pr.ExitCode;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("[SkiView] mh-webgl scan: python3 failed (" + ex.Message + "); managed fallback, raw bytes only");
                }
            }
            return ManagedScan(buildDir, reportPath);
        }

        static int ManagedScan(string buildDir, string reportPath)
        {
            var hits = new System.Collections.Generic.List<string>();
            if (Directory.Exists(buildDir))
            {
                foreach (var f in Directory.GetFiles(buildDir, "*", SearchOption.AllDirectories))
                {
                    byte[] b;
                    try { b = File.ReadAllBytes(f); } catch { continue; }
                    string s = System.Text.Encoding.ASCII.GetString(b);
                    if (SkiViewMhWebGLExcludeCore.ContainsMhToken(s)) hits.Add(f);
                    if (b.Length > 1 && b[0] == 0x1f && b[1] == 0x8b)
                    {
                        try
                        {
                            using (var gz = new System.IO.Compression.GZipStream(new MemoryStream(b), System.IO.Compression.CompressionMode.Decompress))
                            using (var ms = new MemoryStream())
                            {
                                gz.CopyTo(ms);
                                if (SkiViewMhWebGLExcludeCore.ContainsMhToken(System.Text.Encoding.ASCII.GetString(ms.ToArray()))) hits.Add(f + " [gzip]");
                            }
                        }
                        catch { hits.Add(f + " [gzip undecodable: cannot prove absence]"); }
                    }
                    else if (f.EndsWith(".br") || f.EndsWith(".unityweb")) hits.Add(f + " [brotli not decoded by managed fallback: cannot prove absence]");
                }
            }
            string addr = SkiViewMhWebGLExcludeCore.AddressablesMhHits();
            bool fail = hits.Count > 0 || addr != null;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(fail ? "FAIL" : "PASS");
            sb.AppendLine("build=" + buildDir);
            foreach (var h in hits) sb.AppendLine("packed-hit " + h);
            if (addr != null) sb.AppendLine("addressables-hit " + addr);
            File.WriteAllText(reportPath, sb.ToString());
            Debug.Log("[SkiView] mh-webgl scan " + (fail ? "FAIL" : "PASS"));
            return fail ? 1 : 0;
        }
    }
}
