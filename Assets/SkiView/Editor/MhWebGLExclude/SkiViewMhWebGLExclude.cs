// Sol, Thu Dec 10 2026. Editor-only (asmdef includePlatforms Editor). WebGL builds must ship NO MetaHuman head data.
// Moves every Resources/**/MHHeads12 and Resources/**/OSPREY211 folder, with its .meta, to Assets/SkiView/WebGLExcluded/
// via AssetDatabase.MoveAsset (GUID stays in the .meta). Restores after the build, and also if the build fails:
// IPostprocessBuildWithReport does not run on failure, so [InitializeOnLoad] + an update poll + a menu item restore a pending marker.
// Does not touch SkiViewBrandGuard.cs. Other build targets are untouched.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SkiView.Editor
{
    public sealed class SkiViewMhWebGLExclude : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public const string ExcludedRoot = "Assets/SkiView/WebGLExcluded";
        public int callbackOrder => 100;   // after SkiViewBrandGuard (0); we do not modify it

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.WebGL) return;
            SkiViewMhWebGLExcludeCore.ExcludeForWebGL();
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.WebGL) return;
            SkiViewMhWebGLExcludeCore.RestorePending("postprocess");
        }
    }

    [InitializeOnLoad]
    public static class SkiViewMhWebGLExcludeCore
    {
        public const string MarkerName = "SkiViewMhWebGLExclude.pending";
        static SkiViewMhWebGLExcludeCore()
        {
            EditorApplication.delayCall += TryRestoreIfIdle;
            EditorApplication.update += Poll;
        }

        static double nextPoll;
        static void Poll()
        {
            if (BuildPipeline.isBuildingPlayer) return;
            if (EditorApplication.timeSinceStartup < nextPoll) return;
            nextPoll = EditorApplication.timeSinceStartup + 2.0;
            TryRestoreIfIdle();
        }

        static void TryRestoreIfIdle()
        {
            if (BuildPipeline.isBuildingPlayer) return;
            if (!File.Exists(MarkerPath())) return;
            RestorePending("idle-check");
        }

        public static string ProjectRoot() { return Path.GetFullPath(Path.Combine(Application.dataPath, "..")); }
        public static string MarkerPath() { return Path.Combine(ProjectRoot(), MarkerName); }

        [MenuItem("SkiView/Restore MH assets (WebGL exclude)")]
        public static void MenuRestore() { RestorePending("menu"); }

        public static void ExcludeForWebGL()
        {
            if (File.Exists(MarkerPath())) RestorePending("stale-marker-before-exclude");
            var moves = FindMhResourceFolders();
            if (moves.Count == 0)
            {
                Debug.Log("[SkiView] mh-webgl: no Resources MHHeads12 / OSPREY211 folder found; nothing to move");
            }
            EnsureFolderPath(SkiViewMhWebGLExclude.ExcludedRoot);   // every segment via AssetDatabase, imported synchronously
            var lines = new List<string>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // Windows paths are case-insensitive
            for (int i = 0; i < moves.Count; i++)
            {
                string src = NormPath(moves[i]);
                string dst = UniqueDest(SkiViewMhWebGLExclude.ExcludedRoot + "/" + LeafName(src), used);
                used.Add(dst);
                lines.Add(src + "\t" + dst);
            }
            File.WriteAllLines(MarkerPath(), lines);   // marker BEFORE the move, so a crash mid-move is still restored on the next editor load
            try
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    var pth = lines[i].Split('\t');
                    string src = NormPath(pth[0]), dst = NormPath(pth[1]);
                    MoveFolderChecked(src, dst, "exclude");
                    Debug.Log("[SkiView] mh-webgl: moved " + src + " -> " + dst + " (AssetDatabase.MoveAsset, .meta/GUID kept)");
                }
                AssetDatabase.Refresh();
                string left = RemainingMhUnderResources();
                string addr = AddressablesMhHits();
                if (left != null || addr != null)
                    throw new BuildFailedException("mh-webgl: MH-tagged assets still in the WebGL build inputs. resources=" + (left ?? "none") + " addressables=" + (addr ?? "none"));
            }
            catch
            {
                RestorePending("exclude-failed");
                throw;
            }
        }

        public static void RestorePending(string why)
        {
            string marker = MarkerPath();
            if (!File.Exists(marker)) return;
            var lines = File.ReadAllLines(marker);
            bool allOk = true;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var p = lines[i].Split('\t');
                if (p.Length != 2) continue;
                string src = p[0], dst = p[1];
                bool dstThere = AssetDatabase.IsValidFolder(dst) || OnDisk(dst);   // folders: Directory.Exists (File.Exists is false for a folder)
                bool srcThere = AssetDatabase.IsValidFolder(src) || OnDisk(src);
                if (!dstThere)
                {
                    if (!srcThere) { Debug.LogError("[SkiView] mh-webgl restore: both " + src + " and " + dst + " missing; marker kept"); allOk = false; }
                    continue;   // never moved (crash before MoveAsset) or already restored
                }
                if (srcThere) { Debug.LogError("[SkiView] mh-webgl restore: original path already present " + src + " while " + dst + " still holds the MH copy; marker kept, resolve by hand"); allOk = false; continue; }
                try
                {
                    MoveFolderChecked(NormPath(dst), NormPath(src), "restore");   // ensures the original parent folder is registered too
                    Debug.Log("[SkiView] mh-webgl: restored " + dst + " -> " + src + " (" + why + ")");
                }
                catch (Exception ex) { Debug.LogError("[SkiView] mh-webgl restore failed " + dst + " -> " + src + ": " + ex.Message + "; marker kept"); allOk = false; }
            }
            if (allOk) File.Delete(marker);
            AssetDatabase.Refresh();
        }

        /// <summary>Forward slashes, no trailing slash. AssetDatabase paths always use '/'.</summary>
        public static string NormPath(string p)
        {
            if (p == null) return null;
            p = p.Replace('\\', '/');
            while (p.Length > 1 && p.EndsWith("/", StringComparison.Ordinal)) p = p.Substring(0, p.Length - 1);
            return p;
        }

        static string LeafName(string p)
        {
            p = NormPath(p);
            int k = p.LastIndexOf('/');
            return k < 0 ? p : p.Substring(k + 1);
        }

        static string ParentOf(string p)
        {
            p = NormPath(p);
            int k = p.LastIndexOf('/');
            return k <= 0 ? null : p.Substring(0, k);
        }

        static bool OnDisk(string assetPath)
        {
            string full = Path.Combine(ProjectRoot(), assetPath);
            return Directory.Exists(full) || File.Exists(full);
        }

        /// <summary>Make sure every segment of an Assets/... folder path exists AND is registered in the AssetDatabase.
        /// Each missing segment is made with AssetDatabase.CreateFolder (never Directory.CreateDirectory, which leaves no .meta).
        /// A segment that is on disk but unknown to the AssetDatabase (no .meta yet) is imported with ForceSynchronousImport.
        /// Throws if a segment is still not a valid folder afterwards, so a move never runs against an unregistered parent.</summary>
        public static void EnsureFolderPath(string folder)
        {
            folder = NormPath(folder);
            if (string.IsNullOrEmpty(folder) || !(folder == "Assets" || folder.StartsWith("Assets/", StringComparison.Ordinal)))
                throw new BuildFailedException("mh-webgl: folder path must be under Assets/: " + folder);
            if (AssetDatabase.IsValidFolder(folder)) return;
            string[] seg = folder.Split('/');
            string cur = "Assets";
            for (int i = 1; i < seg.Length; i++)
            {
                string next = cur + "/" + seg[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    if (OnDisk(next))
                    {
                        AssetDatabase.ImportAsset(next, ImportAssetOptions.ForceSynchronousImport);
                        if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    }
                    else
                    {
                        string guid = AssetDatabase.CreateFolder(cur, seg[i]);
                        if (string.IsNullOrEmpty(guid) || !AssetDatabase.IsValidFolder(next))
                            AssetDatabase.ImportAsset(next, ImportAssetOptions.ForceSynchronousImport);
                        if (!AssetDatabase.IsValidFolder(next))
                            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    }
                    if (!AssetDatabase.IsValidFolder(next))
                        throw new BuildFailedException("mh-webgl: folder " + next + " is not registered in the AssetDatabase after CreateFolder/ImportAsset (on disk=" + OnDisk(next) + ")");
                    Debug.Log("[SkiView] mh-webgl: folder ready " + next + " guid=" + AssetDatabase.AssetPathToGUID(next));
                }
                cur = next;
            }
        }

        /// <summary>Move a folder with its .meta (GUID kept). Ensures the destination parent is registered first, refuses an occupied
        /// destination, checks AssetDatabase.ValidateMoveAsset, and retries once after a synchronous refresh if the parent was
        /// reported missing (Unity can register a just-created folder late).</summary>
        static void MoveFolderChecked(string from, string to, string what)
        {
            string parent = ParentOf(to);
            if (parent == null) throw new BuildFailedException("mh-webgl " + what + ": destination has no parent folder: " + to);
            EnsureFolderPath(parent);
            if (AssetDatabase.IsValidFolder(to) || OnDisk(to) || File.Exists(Path.Combine(ProjectRoot(), to + ".meta")))
                throw new BuildFailedException("mh-webgl " + what + ": destination already exists: " + to);
            string v = AssetDatabase.ValidateMoveAsset(from, to);
            string err = string.IsNullOrEmpty(v) ? AssetDatabase.MoveAsset(from, to) : v;
            if (!string.IsNullOrEmpty(err) && err.IndexOf("parent", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                EnsureFolderPath(parent);
                v = AssetDatabase.ValidateMoveAsset(from, to);
                err = string.IsNullOrEmpty(v) ? AssetDatabase.MoveAsset(from, to) : v;
            }
            if (!string.IsNullOrEmpty(err))
                throw new BuildFailedException("mh-webgl " + what + ": MoveAsset failed " + from + " -> " + to + ": " + err
                    + " (destination parent " + parent + " valid=" + AssetDatabase.IsValidFolder(parent) + ")"
                    + " (folder in use by another process/shell?)");
        }

        static string UniqueDest(string dst, HashSet<string> used)
        {
            dst = NormPath(dst);
            if (!Taken(dst, used)) return dst;
            for (int i = 2; i < 50; i++)
            {
                string c = dst + "_" + i;
                if (!Taken(c, used)) return c;
            }
            return dst + "_" + Guid.NewGuid().ToString("N");
        }

        static bool Taken(string p, HashSet<string> used)
        {
            return used.Contains(p) || AssetDatabase.IsValidFolder(p) || OnDisk(p) || File.Exists(Path.Combine(ProjectRoot(), p + ".meta"));
        }

        /// <summary>Opt-out escape hatch for the OSPREY211 exclusion (Diego asked for opt-in). OFF by default: OSPREY211 is MetaHuman data
        /// (Spencer ruling; Holly v4 README: built from Creator textures and MetaHuman eye geometry) and stays excluded from every WebGL build.
        /// Only the editor environment variable SKIVIEW_WEBGL_KEEP_OSPREY211=1 keeps OSPREY211 in Resources. A WebGL build made with it is NOT MH-free
        /// and the scanner fails it. Never use it for a WebGL build that ships.</summary>
        public const string KeepOspreyEnv = "SKIVIEW_WEBGL_KEEP_OSPREY211";
        public static bool KeepOspreyOptOut()
        {
            return string.Equals((System.Environment.GetEnvironmentVariable(KeepOspreyEnv) ?? "").Trim(), "1", StringComparison.Ordinal);
        }

        public static List<string> FindMhResourceFolders()
        {
            bool keepOsprey = KeepOspreyOptOut();
            if (keepOsprey) Debug.LogWarning("[SkiView] mh-webgl: " + KeepOspreyEnv + "=1 -> OSPREY211 kept in Resources. This WebGL build is NOT MH-free (Spencer: OSPREY211 is MetaHuman data) and must not ship; the scanner will FAIL it.");
            var found = new List<string>();
            string assets = Application.dataPath;
            foreach (var dir in Directory.GetDirectories(assets, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(dir);
                if (!IsMhFolderName(name)) continue;
                if (keepOsprey && string.Equals(name, "OSPREY211", StringComparison.OrdinalIgnoreCase)) continue;   // explicit opt-out only
                string rel = "Assets" + dir.Substring(assets.Length).Replace('\\', '/');
                if (!UnderResources(rel)) continue;
                if (rel.StartsWith(SkiViewMhWebGLExclude.ExcludedRoot, StringComparison.Ordinal)) continue;
                found.Add(rel);
            }
            return found;
        }

        public static bool IsMhFolderName(string name)
        {
            return string.Equals(name, "MHHeads12", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "OSPREY211", StringComparison.OrdinalIgnoreCase);
        }

        public static bool UnderResources(string assetPath)
        {
            string p = assetPath.Replace('\\', '/');
            return p.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0 || p.EndsWith("/Resources", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>MH asset folders (in Resources or parked in WebGLExcluded) whose .meta GUIDs the scanner must watch.</summary>
        public static List<string> MhMetaRoots()
        {
            var list = new List<string>();
            string assets = Application.dataPath;
            foreach (var dir in Directory.GetDirectories(assets, "*", SearchOption.AllDirectories))
                if (IsMhFolderName(Path.GetFileName(dir))) list.Add(dir);
            return list;
        }

        public static string RemainingMhUnderResources()
        {
            var left = FindMhResourceFolders();
            if (left.Count == 0) return null;
            return string.Join(", ", left);
        }

        public static string AddressablesMhHits()
        {
            string root = Path.Combine(Application.dataPath, "AddressableAssetsData");
            if (!Directory.Exists(root)) return null;
            var guids = MhGuids();
            var hits = new List<string>();
            foreach (var f in Directory.GetFiles(root, "*.asset", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(f);
                bool hit = ContainsMhToken(text);
                if (!hit)
                    foreach (var g in guids)
                        if (text.IndexOf(g, StringComparison.OrdinalIgnoreCase) >= 0) { hit = true; break; }
                if (hit) hits.Add(f.Substring(ProjectRoot().Length).TrimStart('/', '\\'));
            }
            return hits.Count == 0 ? null : string.Join(", ", hits);
        }

        /// <summary>GUIDs from the .meta files of every MHHeads12 / OSPREY211 folder (in Resources or parked in WebGLExcluded).</summary>
        static List<string> MhGuids()
        {
            var guids = new List<string>();
            foreach (var dir in MhMetaRoots())
            {
                var metas = new List<string>(Directory.GetFiles(dir, "*.meta", SearchOption.AllDirectories));
                if (File.Exists(dir + ".meta")) metas.Add(dir + ".meta");
                foreach (var m in metas)
                    foreach (var line in File.ReadAllLines(m))
                        if (line.StartsWith("guid:", StringComparison.Ordinal))
                        {
                            string g = line.Substring(5).Trim();
                            if (g.Length == 32) guids.Add(g);
                        }
            }
            return guids;
        }

        public static bool ContainsMhToken(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("MHHeads12", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("OSPREY211", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("MH_LINNET", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("MH_KESTREL", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("M_MHLook_", StringComparison.OrdinalIgnoreCase) >= 0
                // OSPREY211 asset names (Spencer: OSPREY211 is MetaHuman data); same list as Tools/scan-webgl-mh.py
                || text.IndexOf("T_OSPREY", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("M_OSPREY", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("SkiView_HeadMH_OSPREY", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("SkiView_HeadHair_OSPREY", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("OSPREY6d2n", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("OSPREYcrop", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("OSPREY_MH211", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
