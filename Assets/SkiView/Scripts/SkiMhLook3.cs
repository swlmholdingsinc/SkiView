// r3 (Colin Reid, Sat Dec 5 2026). ADD-ON on r4b' (glue ed04e62d + r2 SkiMhLook12.cs 22fdf3f4). Stock URP Lit + C#, no shader written.
// ROOT CAUSE it answers: the r4a capture build never CALLED SkiMhLook12.Post (r4a ships the file unhooked, DIEGO-APPLY-MHHEADS.md step 1), so MH_*_Cornea / _EyeWet / _Lashes / _Brows
// rendered as default OPAQUE URP Lit (cornea shell over the iris, tear card, brow/lash cards solid). r4b' (r2 hook) calls Post. THIS file closes the one gap that still remains in a
// RELEASE player: Post turns _SURFACE_TYPE_TRANSPARENT / _ALPHAPREMULTIPLY_ON / _ALPHATEST_ON on at RUNTIME on a `new Material(Shader.Find(...))`; a shader_feature variant that no
// authored material in the build carries is stripped (the 6d2m lash lesson). Fix = clone an AUTHORED template .mat (Resources/MHHeads12/Look/M_MHLook_<Role>) so the variant is built,
// then run the unchanged r2 Post on the clone (it only re-asserts). No template found / keywords missing on it = the r2 runtime path, exactly as before. One log line proves iris / brow
// textures, keywords and queues at SHOW (`[SkiView] mheyes ...`). Sol's per-head summary and MANIFEST ERROR layer are not duplicated.
// Names: only `SkiMhLook3` (new). Uses SkiMhLook12.KindOf / Post (r2). Nothing here runs unless the r2 hook line reaches it (a MetaHuman head exists), so R12DEFAULTS=0 never gets here.
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SkiView
{
    public static class SkiMhLook3
    {
        public const string TemplateDir = "MHHeads12/Look/";
        static readonly Dictionary<string, Material> rec = new Dictionary<string, Material>();
        static readonly Dictionary<string, bool> usedTemplate = new Dictionary<string, bool>();
        static readonly Dictionary<string, Material> logged = new Dictionary<string, Material>();

        /// <summary>Template material name by role, or null for roles that need no template.</summary>
        public static string TemplateName(SkiMhLook12.Kind k)
        {
            switch (k)
            {
                case SkiMhLook12.Kind.Cornea: return "M_MHLook_Cornea";
                case SkiMhLook12.Kind.EyeWet: return "M_MHLook_EyeWet";
                case SkiMhLook12.Kind.Lash: return "M_MHLook_Lashes";
                case SkiMhLook12.Kind.Brow: return "M_MHLook_Brows";
                default: return null;
            }
        }

        /// <summary>Keywords the role must carry after Post (what SkiMhLook12.Post enables). Cornea = premultiplied transparent, tear = alpha-blend transparent, lash/brow = alpha test.</summary>
        public static string[] Expect(SkiMhLook12.Kind k)
        {
            switch (k)
            {
                case SkiMhLook12.Kind.Cornea: return new[] { "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON" };
                case SkiMhLook12.Kind.EyeWet: return new[] { "_SURFACE_TYPE_TRANSPARENT" };
                case SkiMhLook12.Kind.Lash:
                case SkiMhLook12.Kind.Brow: return new[] { "_ALPHATEST_ON" };
                default: return new string[0];
            }
        }

        /// <summary>Expected keywords that are NOT enabled on m (empty = fine). Pure read.</summary>
        public static List<string> Missing(Material m, SkiMhLook12.Kind k)
        {
            var miss = new List<string>(); if (m == null) { miss.Add("null"); return miss; }
            foreach (var kw in Expect(k)) if (!m.IsKeywordEnabled(kw)) miss.Add(kw);
            return miss;
        }

        static bool TemplatesOn { get { return System.Environment.GetEnvironmentVariable("SKIVIEW_MHLOOK3") != "0"; } }   // =0: r2 runtime path only (r2 behaviour, bit for bit)

        /// <summary>Replaces the r2 hook call. Returns the material to use (the clone of the authored template, or m itself). Skin / Eye / Mouth go straight to Post, no Resources read.</summary>
        public static Material Apply(Material m, string slot, bool desktop, int baseEyeQueue)
        {
            if (m == null) return null;
            var k = SkiMhLook12.KindOf(slot); bool tpl = false;
            string tn = TemplateName(k);
            if (tn != null && TemplatesOn)
            {
                var t = Resources.Load<Material>(TemplateDir + tn);
                if (t != null && t.shader == m.shader && Missing(t, k).Count == 0)
                {
                    var n = new Material(t); n.name = m.name;
                    foreach (var pn in m.GetTexturePropertyNames()) { var x = m.GetTexture(pn); if (x != null && n.HasProperty(pn)) n.SetTexture(pn, x); }
                    if (Application.isPlaying) Object.Destroy(m); else Object.DestroyImmediate(m);
                    m = n; tpl = true;
                }
            }
            SkiMhLook12.Post(m, slot, desktop, baseEyeQueue);       // r2, unchanged: re-asserts every value and keyword on the clone
            if (k != SkiMhLook12.Kind.None && k != SkiMhLook12.Kind.Skin) { rec[slot] = m; usedTemplate[slot] = tpl; }
            return m;
        }

        static string Kw(Material m)
        {
            if (m == null) return "null";
            var sb = new StringBuilder(); bool first = true;
            foreach (var lk in m.enabledKeywords) { if (!first) sb.Append('+'); first = false; sb.Append(lk.name); }
            return first ? "-" : sb.ToString();
        }

        static Material Get(string a, string suffix) { Material m; return rec.TryGetValue("MH_" + a + "_" + suffix, out m) ? m : null; }
        static string TexName(Material m, string prop) { if (m == null || !m.HasProperty(prop)) return "NONE"; var t = m.GetTexture(prop); return t != null ? t.name : "NONE"; }

        /// <summary>One boot line per head (and per rebuild), call at SHOW. Prints nothing if no MetaHuman material was built (R12DEFAULTS=0 / legacy).
        /// A line that ends BAD(...) is also a warning: a keyword or texture the iris / brows depend on is missing.</summary>
        public static void LogOnce(string athlete)
        {
            var eye = Get(athlete, "Eye"); var cor = Get(athlete, "Cornea"); var wet = Get(athlete, "EyeWet"); var las = Get(athlete, "Lashes"); var brw = Get(athlete, "Brows");
            if (eye == null && cor == null && wet == null && las == null && brw == null) return;
            Material prev; if (logged.TryGetValue(athlete, out prev) && ReferenceEquals(prev, eye)) return;
            logged[athlete] = eye;
            var bad = new List<string>();
            string iris = TexName(eye, "_EyeTex"); if (iris == "NONE") bad.Add("iris-tex");
            string brows = TexName(brw, "_BaseMap"); if (brows == "NONE") bad.Add("brow-tex");
            foreach (var x in Missing(cor, SkiMhLook12.Kind.Cornea)) bad.Add("cornea:" + x);
            foreach (var x in Missing(wet, SkiMhLook12.Kind.EyeWet)) bad.Add("eyewet:" + x);
            foreach (var x in Missing(las, SkiMhLook12.Kind.Lash)) bad.Add("lash:" + x);
            foreach (var x in Missing(brw, SkiMhLook12.Kind.Brow)) bad.Add("brow:" + x);
            int tpls = 0; foreach (var s in new[] { "Cornea", "EyeWet", "Lashes", "Brows" }) { bool u; if (usedTemplate.TryGetValue("MH_" + athlete + "_" + s, out u) && u) tpls++; }
            string uv = eye != null && eye.HasProperty("_IrisUVScale") ? eye.GetFloat("_IrisUVScale").ToString("0.00") : "legacy1.38(no prop)";
            string line = "[SkiView] mheyes " + athlete + " iris=" + iris + " irisUV=" + uv + " brows=" + brows
                + " kw=cornea[" + Kw(cor) + " q" + (cor != null ? cor.renderQueue : -1) + "] eyewet[" + Kw(wet) + " q" + (wet != null ? wet.renderQueue : -1)
                + "] lash[" + Kw(las) + " q" + (las != null ? las.renderQueue : -1) + "] brow[" + Kw(brw) + " q" + (brw != null ? brw.renderQueue : -1) + "]"
                + " authored=" + tpls + "/4 " + (bad.Count == 0 ? "OK" : "BAD(" + string.Join(",", bad.ToArray()) + ")");
            if (bad.Count == 0) Debug.Log(line); else Debug.LogWarning(line);
        }
    }
}
