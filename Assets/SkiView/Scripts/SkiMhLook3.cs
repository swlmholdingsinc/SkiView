// r3.3 (Colin Reid, Dec 11 2026) = r3.2 + _EyeTexDecode (atlas stored in a non-sRGB GPU format, e.g. RGBA64 on Standalone) + fmt=/srgb fields on the role lines, see r3.3/R33-NOTE.md.
// r3.2 (Colin Reid, Dec 10 2026) = r3 + EyeLook / Matte / role proof lines, see r3.2/R32-NOTE.md. r3 header follows.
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
                case SkiMhLook12.Kind.Cornea: return R35On ? "M_MHLook_Cornea35" : "M_MHLook_Cornea";   // r3.5: the 35 template carries _ENVIRONMENTREFLECTIONS_OFF so that Transparent+Premultiply+EnvOff URP Lit variant is built (shader_feature)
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
                case SkiMhLook12.Kind.Brow: return R32On ? new[] { "_ALPHATEST_ON", "_SPECULARHIGHLIGHTS_OFF", "_ENVIRONMENTREFLECTIONS_OFF" } : new[] { "_ALPHATEST_ON" };   // r3.2: matte brow / lash (template must carry the two OFF keywords, else the variant can be stripped in Release)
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

        /// <summary>r3.2 switch. SKIVIEW_MHLOOK32=0 = r3 exactly (no EyeLook, no matte, one mheyes line, no role lines). Never reached at R12DEFAULTS=0 (no MetaHuman material is built).</summary>
        public static bool R32On { get { return System.Environment.GetEnvironmentVariable("SKIVIEW_MHLOOK32") != "0"; } }
        /// <summary>r3.3 switch. SKIVIEW_MHLOOK33=0 = r3.2 exactly (no _EyeTexDecode write; the role lines still print fmt=).</summary>
        public static bool R33On { get { return System.Environment.GetEnvironmentVariable("SKIVIEW_MHLOOK33") != "0"; } }
        public const float IrisFallbackR = 0.28f, IrisFallbackG = 0.17f, IrisFallbackB = 0.08f;   // dark brown, only used when NO atlas is bound (never 0.87 grey)

        static void SetF(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
        /// <summary>r3.4 kill switch: SKIVIEW_MHLOOK34=0 restores r3.3 exactly.</summary>
        public static bool R34On { get { return System.Environment.GetEnvironmentVariable("SKIVIEW_MHLOOK34") != "0"; } }
        static readonly HashSet<int> r34Done = new HashSet<int>();
        /// <summary>Material.SetVector IS SetColorImpl (UnityCsReference Material.cs:126-127), so a shader property typed Color is sRGB->linear converted
        /// in Linear space whichever setter wrote it: the manifest's "RAW" vectors reached the GPU linearised (hair 0.3667,0.2017,0.0682 -> 0.1107,0.0336,0.0058;
        /// sclera 0.82,0.78,0.74 -> 0.64,0.57,0.51). Re-storing gamma(v) makes the GPU see v. Skin: the head clones HumanSkin125 and never wrote _BaseColor,
        /// so it kept the proto's 0.86,0.68,0.55 (GPU 0.711,0.420,0.263); the body (Lids211 SkinMatV5_211) uses white -> head gets white too.
        /// Once per material instance (the restore is not idempotent).</summary>
        static void R34(Material m, SkiMhLook12.Kind k)
        {
            if (m == null || !r34Done.Add(m.GetInstanceID())) return;
            if (k == SkiMhLook12.Kind.Eye) { Raw(m, "_ScleraColor"); Raw(m, "_IrisColor"); return; }
            if (k == SkiMhLook12.Kind.None && m.shader != null && m.shader.name == "SkiView/AnisoHair") Raw(m, "_BaseColor");
        }
        /// <summary>r3.4 head skin (called by MHHeads12 right after Mh12LookSkin; the Skin role never reaches Apply): white _BaseColor like the body.</summary>
        public static void SkinR34(Material m)
        {
            if (m == null || !R34On || !r34Done.Add(m.GetInstanceID())) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        }
        /// <summary>r3.5 kill switch: SKIVIEW_MHLOOK35=0 restores r3.4 exactly (cornea env + diffuse, eye shader legacy, catch light 20 deg up).</summary>
        public static bool R35On { get { return System.Environment.GetEnvironmentVariable("SKIVIEW_MHLOOK35") != "0"; } }
        /// <summary>r3.5 catch light elevation (MHCatch12 default when R35On; SKIVIEW_MHCATCH_UP still overrides). 20 deg put the twin's GGX lobe
        /// 2.5 px (2560) from the corneal apex, i.e. inside the 3.3 px pupil; 56 deg moves it to ~6.6 px (corneal radius ~14 px * sin 28 deg), on the upper iris.</summary>
        public const float CatchUpDeg35 = 56f;
        /// <summary>r3.5 limbal ring darkening (shader legacy 0.55).</summary>
        public const float LimbalDark35 = 0.90f;
        static readonly HashSet<int> r35Done = new HashSet<int>();
        /// <summary>The URP Lit cornea (premultiply + preserveSpec, alpha 0.08) laid its sky reflection (F0 0.04) and premultiplied diffuse over the whole eye,
        /// including the pupil (dev6 SKIVIEW_MHCATCH=0: pupil (25,30,39) = own 0.02 x light + a blue veil of +0.012/0.020/0.034 scene). The cornea keeps only
        /// its direct-light specular (sun + catchlight) and its 8 % occlusion; the eye shader re-adds the same sky reflection everywhere except the pupil.</summary>
        static void R35(Material m, SkiMhLook12.Kind k)
        {
            if (m == null || !r35Done.Add(m.GetInstanceID())) return;
            if (k == SkiMhLook12.Kind.Cornea)
            {
                if (m.HasProperty("_BaseColor")) { Color c = m.GetColor("_BaseColor"); m.SetColor("_BaseColor", new Color(0f, 0f, 0f, c.a)); }   // no premultiplied diffuse; alpha (occlusion) kept; the catch twin copies this (bc * CatchDiffuse = 0)
                SetF(m, "_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                return;
            }
            if (k == SkiMhLook12.Kind.Eye)
            {
                SetF(m, "_CorneaEnvIn", 1f / (1f - SkiMhLook12.CorneaAlpha));   // under the cornea's (1 - alpha) transmission
                SetF(m, "_LimbalDark", LimbalDark35);
            }
        }
        static void Raw(Material m, string p) { if (!m.HasProperty(p)) return; Color c = m.GetColor(p); Color g = c.gamma; g.a = c.a; m.SetColor(p, g); }

        /// <summary>r3.2 eye base. Atlas bound: _UseEyeTex 1 and _IrisHard 1 (hard iris mask, shader diff EyeCornea-irishard-r3.2.diff; absent property = no-op = legacy soft ramp).
        /// No atlas: _UseEyeTex 0, _IrisHard 0 and a dark brown procedural iris instead of the 0.87 grey that EyeParams pushes for the baked-colour path.</summary>
        public static void EyeLook(Material m)
        {
            if (m == null) return;
            bool atlas = m.HasProperty("_EyeTex") && m.GetTexture("_EyeTex") != null;
            SetF(m, "_UseEyeTex", atlas ? 1f : 0f); SetF(m, "_IrisHard", atlas ? 1f : 0f);
            // r3.3: an sRGB-authored atlas whose GPU format has no sRGB variant (RGBA64 = R16G16B16A16_UNorm on Standalone) is sampled raw; the shader then decodes it itself.
            // Atlas already in an sRGB format (RGBA32/BC7/DXT5/ASTC with sRGBTexture 1) = 0 = r3.2 arithmetic bit for bit. SKIVIEW_MHLOOK33=0 forces 0.
            SetF(m, "_EyeTexDecode", atlas && R33On && !m.GetTexture("_EyeTex").isDataSRGB ? 1f : 0f);
            if (!atlas && m.HasProperty("_IrisColor")) m.SetVector("_IrisColor", new Vector4(IrisFallbackR, IrisFallbackG, IrisFallbackB, 1f));
        }

        /// <summary>r3.2 matte brow / lash: no specular, no environment reflection (the 6d2k intent). Keywords pair with the authored template so the variant exists in Release.</summary>
        public static void Matte(Material m)
        {
            if (m == null) return;
            SetF(m, "_SpecularHighlights", 0f); SetF(m, "_EnvironmentReflections", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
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
            if (R32On) { if (k == SkiMhLook12.Kind.Eye) EyeLook(m); else if (k == SkiMhLook12.Kind.Lash || k == SkiMhLook12.Kind.Brow) Matte(m); }
            if (R34On) R34(m, k);                                    // r3.4: see R34 below (SKIVIEW_MHLOOK34=0 = r3.3 bit for bit)
            if (R35On) R35(m, k);                                    // r3.5: see R35 below (SKIVIEW_MHLOOK35=0 = r3.4 bit for bit)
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
            if (R32On && !Application.isEditor && tpls < 4) bad.Add("authored" + tpls + "/4");   // r3.2: in a player build 'authored=0/4 OK' was a lie (templates missing = Release variant strip risk open)
            string uv = eye != null && eye.HasProperty("_IrisUVScale") ? eye.GetFloat("_IrisUVScale").ToString("0.00") : "legacy1.38(no prop)";
            string ute = eye != null && eye.HasProperty("_UseEyeTex") ? eye.GetFloat("_UseEyeTex").ToString("0") : "absent"; string ihd = eye != null && eye.HasProperty("_IrisHard") ? eye.GetFloat("_IrisHard").ToString("0") : "absent";
            string line = "[SkiView] mheyes " + athlete + " iris=" + iris + " irisUV=" + uv + (R32On ? " useEyeTex=" + ute + " irisHard=" + ihd : "") + " brows=" + brows
                + " kw=cornea[" + Kw(cor) + " q" + (cor != null ? cor.renderQueue : -1) + "] eyewet[" + Kw(wet) + " q" + (wet != null ? wet.renderQueue : -1)
                + "] lash[" + Kw(las) + " q" + (las != null ? las.renderQueue : -1) + "] brow[" + Kw(brw) + " q" + (brw != null ? brw.renderQueue : -1) + "]"
                + " authored=" + tpls + "/4 " + (bad.Count == 0 ? "OK" : "BAD(" + string.Join(",", bad.ToArray()) + ")");
            if (bad.Count == 0) Debug.Log(line); else Debug.LogWarning(line);
            if (R32On) RoleLines(athlete, eye, cor, wet, las, brw);
        }

        static string F2(float v) { return v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }
        static string F3(float v) { return v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture); }
        static string Fl(Material m, string p, string f) { return m != null && m.HasProperty(p) ? m.GetFloat(p).ToString(f, System.Globalization.CultureInfo.InvariantCulture) : "-"; }
        static string Rgba(Material m, string p) { if (m == null || !m.HasProperty(p)) return "-"; var c = m.GetColor(p); return F2(c.r) + "," + F2(c.g) + "," + F2(c.b) + "," + F2(c.a); }
        static string Vec(Material m, string p) { if (m == null || !m.HasProperty(p)) return "-"; var c = m.GetVector(p); return F2(c.x) + "," + F2(c.y) + "," + F2(c.z); }
        /// <summary>How many live renderers draw this exact material instance (0 = the hook ran on a material nobody renders). Boot-once, FindObjectsOfTypeAll.</summary>
        static int DrawnBy(Material m)
        {
            if (m == null) return 0; int n = 0;
            foreach (var r in Resources.FindObjectsOfTypeAll<Renderer>()) { var sm = r.sharedMaterials; for (int i = 0; sm != null && i < sm.Length; i++) if (ReferenceEquals(sm[i], m)) { n++; break; } }
            return n;
        }
        /// <summary>r3.2: one proof line per role from the LIVE material objects the hook produced (the built player, not the editor). Fields Justin asked for: queue, alpha-test / A2C, src/dst blend.
        /// Does not repeat Sol's mhtex (missing texture / _UseEyeTex off): that stays his. drawnBy = renderers that hold this instance.</summary>
        static void RoleLines(string a, Material eye, Material cor, Material wet, Material las, Material brw)
        {
            string P = "[SkiView] mhlook " + a + " ";
            if (eye != null) Debug.Log(P + "Eye q" + eye.renderQueue + " shader=" + eye.shader.name + " tex=" + TexName(eye, "_EyeTex") + " " + TexSize(eye, "_EyeTex") + " useEyeTex=" + Fl(eye, "_UseEyeTex", "0") + " irisHard=" + Fl(eye, "_IrisHard", "0")
                + " irisUV=" + Fl(eye, "_IrisUVScale", "0.00") + " irisR=" + Fl(eye, "_IrisRadius", "0.000") + " pupilR=" + Fl(eye, "_PupilRadius", "0.000") + " limbal=" + Fl(eye, "_LimbalWidth", "0.000") + " parallax=" + Fl(eye, "_Parallax", "0.000")
                + " irisRGB=" + Vec(eye, "_IrisColor") + " sclera=" + Vec(eye, "_ScleraColor") + " " + TexFmt(eye, "_EyeTex") + " decode=" + Fl(eye, "_EyeTexDecode", "0") + " cEnv=" + Fl(eye, "_CorneaEnvIn", "0.000") + " limbalK=" + Fl(eye, "_LimbalDark", "0.00") + " drawnBy=" + DrawnBy(eye));
            if (cor != null) Debug.Log(P + "Cornea q" + cor.renderQueue + " surf" + Fl(cor, "_Surface", "0") + " src" + Fl(cor, "_SrcBlend", "0") + " dst" + Fl(cor, "_DstBlend", "0") + " zw" + Fl(cor, "_ZWrite", "0") + " preserveSpec" + Fl(cor, "_BlendModePreserveSpecular", "0")
                + " rgba=" + Rgba(cor, "_BaseColor") + " smooth=" + Fl(cor, "_Smoothness", "0.00") + " kw=" + Kw(cor) + " drawnBy=" + DrawnBy(cor) + " catchI=" + F2(SkiMhLook12.CatchI));
            if (wet != null) Debug.Log(P + "EyeWet q" + wet.renderQueue + " surf" + Fl(wet, "_Surface", "0") + " src" + Fl(wet, "_SrcBlend", "0") + " dst" + Fl(wet, "_DstBlend", "0") + " zw" + Fl(wet, "_ZWrite", "0")
                + " rgba=" + Rgba(wet, "_BaseColor") + " smooth=" + Fl(wet, "_Smoothness", "0.00") + " tex=" + TexName(wet, "_BaseMap") + " " + TexFmt(wet, "_BaseMap") + " kw=" + Kw(wet) + " drawnBy=" + DrawnBy(wet));
            foreach (var pr in new[] { new KeyValuePair<string, Material>("Lashes", las), new KeyValuePair<string, Material>("Brows", brw) })
            {
                var m = pr.Value; if (m == null) continue;
                Debug.Log(P + pr.Key + " q" + m.renderQueue + " surf" + Fl(m, "_Surface", "0") + " clip" + Fl(m, "_AlphaClip", "0") + " cutoff=" + Fl(m, "_Cutoff", "0.00") + " a2c" + Fl(m, "_AlphaToMask", "0") + " cull" + Fl(m, "_Cull", "0")
                    + " rgba=" + Rgba(m, "_BaseColor") + " smooth=" + Fl(m, "_Smoothness", "0.00") + " spec" + Fl(m, "_SpecularHighlights", "0") + " env" + Fl(m, "_EnvironmentReflections", "0") + " tex=" + TexName(m, "_BaseMap") + " " + TexFmt(m, "_BaseMap") + " kw=" + Kw(m) + " drawnBy=" + DrawnBy(m));
            }
        }
        /// <summary>r3.3: GPU format of the bound texture and whether the sampler decodes sRGB. srgb0 on a colour map = it renders washed out (RGBA64 has no sRGB variant).</summary>
        static string TexFmt(Material m, string prop) { if (m == null || !m.HasProperty(prop)) return "fmt=-"; var t = m.GetTexture(prop); return t != null ? "fmt=" + t.graphicsFormat + " srgb" + (t.isDataSRGB ? "1" : "0") : "fmt=-"; }
        static string TexSize(Material m, string prop) { if (m == null || !m.HasProperty(prop)) return "-"; var t = m.GetTexture(prop); return t != null ? t.width + "x" + t.height : "-"; }
    }
}
