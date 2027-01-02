// SkiViewW2M3Fix.cs - Diego, Dec 12 2026 (DMLE-26 / w2dev3 Part 2). Runtime fix-ups for Nora's W2F ski swap. Kill switch SKIVIEW_W2M3FIX=0.
//  (1) Fix 2 materials: the W2F FBX import made untextured white URP Lit slots (*M_W2_*): base white, no maps. Each one is cloned once and gets
//      Nora's 2k T_SkiW2F_<Disc>_{BaseColor,Normal,MaskMS} (hull) or T_SkiW2F_Hardware_* (BindingShell/Liner/Aluminum), _Metallic 1 / _Smoothness 1
//      (MaskMS R = metal, A = smoothness), _BumpScale 1. ClearCoat colourway clones made by ApplyJumpSkis/ApplyTrickSki are left as they are.
//  (2) Fix 3 streak: SeeleyCrest_SkiHeritage (a ~0.2 m decal quad) is parented under SkiV3_LOD2; the W2F LOD2 node now carries the FBX cm->m
//      scale, so the quad renders 15-21 m wide (the yellow/navy fan + high-cam sticks). Any SeeleyCrest_* under a ski whose bounds exceed 1 m
//      is rescaled back to 0.23 m (its trick-ski size) and logged.
//  (3) Logs boat sub-mesh bounds once (white ring hunt) and the V3 binding vs kit-boot seating offsets.
using System.Globalization; using UnityEngine;
namespace SkiView
{
    [DefaultExecutionOrder(5000)]
    public class SkiViewW2M3Fix : MonoBehaviour
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        SkiViewGame game; float next; bool boatLogged; int seatLogged;
        readonly System.Collections.Generic.List<Renderer> rendBuf = new System.Collections.Generic.List<Renderer>(64);
        readonly System.Collections.Generic.List<Material> matBuf = new System.Collections.Generic.List<Material>(8);
        Renderer[] nameRends = System.Array.Empty<Renderer>();
        string[] rendNames = System.Array.Empty<string>();
        int[] rendIds = System.Array.Empty<int>();
        int nameN;
        readonly System.Collections.Generic.Dictionary<int, string> matNames = new System.Collections.Generic.Dictionary<int, string>();
        string RendName(Renderer r, int i)
        {
            if (i < nameN && nameRends[i] == r) return rendNames[i];
            return r.name;
        }
        string MatName(Material m)
        {
            int id = m.GetInstanceID();
            if (matNames.TryGetValue(id, out var n)) return n;
            n = m.name; matNames[id] = n; return n;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (System.Environment.GetEnvironmentVariable("SKIVIEW_W2M3FIX") == "0") { if (DiagLog) Debug.Log("[SkiView] w2m3fix OFF"); return; }
            var go = new GameObject("SkiViewW2M3Fix"); DontDestroyOnLoad(go); go.AddComponent<SkiViewW2M3Fix>(); if (DiagLog) Debug.Log("[SkiView] w2m3fix ON (W2F 2k ski mats, crest decal scale)");
        }
        static readonly System.Collections.Generic.Dictionary<string, Material> cache = new System.Collections.Generic.Dictionary<string, Material>();
        static readonly System.Collections.Generic.List<Texture2D> pinnedTex = new System.Collections.Generic.List<Texture2D>(16);
        static Texture2D T(string n) { var t = Resources.Load<Texture2D>("SkisW2/" + n); if (t != null && !pinnedTex.Contains(t)) pinnedTex.Add(t); return t; }
        public static void Prewarm(Transform skierRoot)
        {
            if (skierRoot == null) return;
            if (System.Environment.GetEnvironmentVariable("SKIVIEW_W2M3FIX") == "0") return;
            var rs = skierRoot.GetComponentsInChildren<MeshRenderer>(true);
            var mb = new System.Collections.Generic.List<Material>(8);
            for (int ri = 0; ri < rs.Length; ri++)
            {
                var r = rs[ri]; if (r == null) continue;
                mb.Clear(); r.GetSharedMaterials(mb); bool ch = false;
                for (int i = 0; i < mb.Count; i++)
                {
                    var m = mb[i]; if (m == null) continue;
                    string mn = m.name;
                    if (!mn.Contains("M_W2_") || mn.EndsWith("_w2m3") || mn.Contains("_coat")) continue;
                    string key = mn.Contains("Hull") ? (mn.Contains("Slalom") ? "Slalom" : mn.Contains("Jump") ? "Jump" : mn.Contains("Trick") ? "Trick" : null) : "Hardware";
                    if (key == null) continue; mb[i] = Make(m, key); ch = true;
                }
                if (ch) r.SetSharedMaterials(mb);
            }
        }
        static Material Make(Material src, string key)
        {
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            string set = key == "Hardware" ? "Hardware" : key;
            var alb = T("T_SkiW2F_" + set + "_BaseColor_2k"); var nrm = T("T_SkiW2F_" + set + "_Normal_2k"); var ms = T("T_SkiW2F_" + set + "_MaskMS_2k");
            m = new Material(src) { name = src.name.Replace(" (Instance)", "") + "_w2m3" };
            if (alb != null) m.SetTexture("_BaseMap", alb); m.SetColor("_BaseColor", Color.white);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (ms != null) { m.SetTexture("_MetallicGlossMap", ms); m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 1f); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            if (DiagLog) Debug.Log("[SkiView] w2m3fix mat " + m.name + " set=" + set + " alb=" + (alb != null) + " nrm=" + (nrm != null) + " ms=" + (ms != null));
            cache[key + "|" + src.name] = m; cache[key] = m; return m;
        }
        public static bool DiagLog = false;
        void LateUpdate()
        {
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.5f;
            if (game == null) game = FindFirstObjectByType<SkiViewGame>(); if (game == null || game.skier == null) return;
            rendBuf.Clear();
            game.skier.GetComponentsInChildren(false, rendBuf);
            bool same = rendBuf.Count == nameN;
            if (same) for (int i = 0; i < nameN; i++) if (nameRends[i] != rendBuf[i]) { same = false; break; }
            if (!same)
            {
                if (nameRends.Length < rendBuf.Count) { nameRends = new Renderer[rendBuf.Count]; rendNames = new string[rendBuf.Count]; rendIds = new int[rendBuf.Count]; }
                nameN = rendBuf.Count;
                for (int i = 0; i < nameN; i++) { nameRends[i] = rendBuf[i]; rendIds[i] = rendBuf[i] != null ? rendBuf[i].GetInstanceID() : 0; rendNames[i] = rendBuf[i] != null ? rendBuf[i].name : ""; }
            }
            for (int ri = 0; ri < rendBuf.Count; ri++)
            {
                var r = rendBuf[ri];
                if (r == null) continue;
                string rName = RendName(r, ri);
                if (rName.StartsWith("SeeleyCrest_")) { var s = r.bounds.size; if (Mathf.Max(s.x, Mathf.Max(s.y, s.z)) > 1f) { var t = r.transform; float k = 0.23f / Mathf.Max(s.x, Mathf.Max(s.y, s.z)); t.localScale *= k; if (DiagLog) Debug.Log("[SkiView] w2m3fix crest decal " + t.parent.name + "/" + t.name + " was " + s.ToString("0.00") + " m -> x" + k.ToString("0.0000", IC)); } continue; }
                if (!(r is MeshRenderer)) continue;
                matBuf.Clear(); r.GetSharedMaterials(matBuf); bool ch = false;
                for (int i = 0; i < matBuf.Count; i++)
                {
                    var m = matBuf[i]; if (m == null) continue;
                    string mn = MatName(m);
                    if (!mn.Contains("M_W2_") || mn.EndsWith("_w2m3") || mn.Contains("_coat")) continue;
                    string key = mn.Contains("Hull") ? (mn.Contains("Slalom") ? "Slalom" : mn.Contains("Jump") ? "Jump" : mn.Contains("Trick") ? "Trick" : null) : "Hardware";
                    if (key == null) continue; matBuf[i] = Make(m, key); ch = true;
                }
                if (ch) r.SetSharedMaterials(matBuf);
            }
            if (seatLogged < 2 && game.ski != null && game.rig != null && Time.timeSinceLevelLoad > 3f)
            {
                seatLogged++;
                foreach (Transform v in game.ski) if (v.gameObject.activeInHierarchy && v.name.StartsWith("SlalomSki_V3"))
                    foreach (var mf in v.GetComponentsInChildren<MeshFilter>(false)) if (mf.name.StartsWith("BindingsV3_LOD0") && mf.sharedMesh != null)
                    { var b = mf.GetComponent<Renderer>().bounds; var lo = game.ski.InverseTransformPoint(b.min); var hi = game.ski.InverseTransformPoint(b.max);
                      var fb = game.ski.Find("FrontBoot"); var rb = game.ski.Find("RearBoot"); var vf = v.Find("FrontBoot"); var vr = v.Find("RearBoot");
                      if (DiagLog) Debug.Log("[SkiView] w2m3fix seat " + v.name + " bindings ski-local z " + Mathf.Min(lo.z, hi.z).ToString("0.000", IC) + ".." + Mathf.Max(lo.z, hi.z).ToString("0.000", IC) + " kitFront z=" + (fb != null ? fb.localPosition.z.ToString("0.000", IC) : "-") + " kitRear z=" + (rb != null ? rb.localPosition.z.ToString("0.000", IC) : "-") + " V3 FrontBoot z=" + (vf != null ? game.ski.InverseTransformPoint(vf.position).z.ToString("0.000", IC) : "-") + " V3 RearBoot z=" + (vr != null ? game.ski.InverseTransformPoint(vr.position).z.ToString("0.000", IC) : "-")); }
            }
            if (!boatLogged && game.boat != null)
            {
                boatLogged = true;
                foreach (var mf in game.boat.GetComponentsInChildren<MeshFilter>(true)) { var me = mf.sharedMesh; if (me == null || !mf.name.StartsWith("SkiBoat")) continue; var mr = mf.GetComponent<Renderer>();
                    for (int i = 0; i < me.subMeshCount; i++) { var sb = me.GetSubMesh(i).bounds; if (DiagLog) Debug.Log("[SkiView] w2m3fix boat " + mf.name + " sub" + i + " " + (mr != null && i < mr.sharedMaterials.Length && mr.sharedMaterials[i] != null ? mr.sharedMaterials[i].name : "-") + " ctr " + sb.center.ToString("0.00") + " size " + sb.size.ToString("0.00") + " idx " + me.GetSubMesh(i).indexCount); } }
            }
        }
    }
}
