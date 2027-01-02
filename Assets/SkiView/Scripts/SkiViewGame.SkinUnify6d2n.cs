// 6d2n (Colin) + 6d2n-r2 (Diego; supersedes Colin 03-look-r2 d59674e7, Justin 210478d9 values) — unify OSPREY head + body HumanSkin look / wet sheen. Self-boots; no SkiViewGame hook required.
// Coordinates with Holly's unified 2K maps (the neck seam is an albedo-map mismatch; this file aligns
// parameters, probe usage, and an optional temporary neck tint until those maps land).
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkiView
{
    [DefaultExecutionOrder(10002)]
    public sealed class SkinUnify6d2n : MonoBehaviour
    {
        // wet=dry|t0|t6  (Holly/Justin fixed-sun A/B). t6 is a _Wetness proxy. v4e also drives _WetAge: t0=0, default=2, t6=6, dry=99.
        public static string Wet = "";   // 6d2n-r2: "" = no wet= key (was "t0", which made "no key" and t0 identical)
        public static string WetKey => string.IsNullOrEmpty(Wet) ? "none" : Wet;
        static float wetAbs = -1f;       // 6d2n-r2: absolute unified OSPREY wetness from wet= (Justin 210478d9), -1 = none
        public const float WET_DRY = 0.00f, WET_T0 = 0.85f, WET_T6 = 0.35f;   // Justin 6d2n verdict 210478d9

        /// <summary>6d2n-r2: effective unified OSPREY head+body _Wetness (SKIN6N/_N6 materials). wet= key wins, else SkiViewGame.Skin6nWetBase (0.60 / SKIVIEW_SKIN6N_WET). Justin floats stay 0.00 / 0.85 / 0.35.</summary>
        public static float N6Wet() { Parse(); return wetAbs >= 0f ? wetAbs : SkiViewGame.Skin6nWetBase; }
        /// <summary>v4e bead fade. Shader: dw = saturate(1 - _WetAge / _N6DropletFadeS) * _Wetness. t0=0 (full beads), default 0.60→2, t6=6 (beads gone), dry=99.</summary>
        public static float N6WetAge()
        {
            Parse();
            if (Wet == "t6") return 6f;
            if (Wet == "dry") return 99f;
            if (Wet == "t0") return 0f;
            return 2f;   // default 0.60 / no key: beads partly faded
        }
        public static bool TintOn = false;          // -sv211 skinunify=tint  (temporary neck chroma; off by default)
        public static bool ProbeOn = true;          // keep skin on Simple probes so envWet sees the local skier probe
        public static bool LoggedOnce;

        // Interim body *tint* toward the warmer OSPREY head (linear). Off unless skinunify=tint.
        // Body (V3skier/SetA) reads cooler/flatter peach-grey than M_OSPREY_Skin (T_OSPREY_Skin_*).
        // Holly's unified maps replace this; do not treat the tint as shipped art.
        public static Color BodyTintTowardHead = new Color(1.06f, 0.98f, 0.92f, 1f);

        const float HeadWetT0 = 0.40f;   // OSPREY_WET_6K (Holly v3b forehead/lip gloss lock)
        const float BodyWetT0 = 0.80f;   // SKIN125_WET_REST
        static bool parsed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Parse();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            Attach();
        }
        static void OnScene(Scene s, LoadSceneMode m) => Attach();

        internal static void Parse()
        {
            if (parsed) return; parsed = true;
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] != "-sv211") continue;
                foreach (var kv in a[i + 1].Split(','))
                {
                    var p = kv.Split('='); if (p.Length != 2) continue;
                    string k = p[0].ToLowerInvariant(), v = p[1].ToLowerInvariant();
                    if (k == "wet")
                    {
                        float f;
                        if (v == "dry") { Wet = "dry"; wetAbs = WET_DRY; }
                        else if (v == "t6" || v == "t6s") { Wet = "t6"; wetAbs = WET_T6; }
                        else if (v == "t0") { Wet = "t0"; wetAbs = WET_T0; }
                        else if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) && f >= 0f && f <= 1f) { Wet = "abs"; wetAbs = f; }
                        else Debug.LogWarning("[SkiView] 6d2n-r2 skinunify: unknown wet=" + v + " (dry|t0|t6|0..1) -> ignored");
                    }
                    if (k == "skinunify") TintOn = v == "tint" || v == "1" || v == "on";
                    if (k == "skinprobe") ProbeOn = v != "0";
                }
            }
            if (DiagLog) Debug.Log($"[SkiView] 6d2n skinunify tint={TintOn} wet={WetKey} n6wet={(wetAbs >= 0f ? wetAbs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "base")} skinprobe={ProbeOn}");
        }

        public static SkinUnify6d2n Attach()
        {
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null) return null;
            var c = g.GetComponent<SkinUnify6d2n>();
            if (c == null) c = g.gameObject.AddComponent<SkinUnify6d2n>();
            c.hideFlags = HideFlags.DontSave;
            return c;
        }

        public static bool DiagLog = false;
        SkiViewGame game;
        Transform boundRoot;
        readonly System.Collections.Generic.List<Renderer> rendBuf = new System.Collections.Generic.List<Renderer>(64);
        readonly System.Collections.Generic.List<Material> matBuf = new System.Collections.Generic.List<Material>(8);
        Renderer[] skinRends = System.Array.Empty<Renderer>();
        Material[] skinMats = System.Array.Empty<Material>();
        bool[] skinHead = System.Array.Empty<bool>();
        bool[] skinBody = System.Array.Empty<bool>();
        int[] skinRendIds = System.Array.Empty<int>();
        int[] skinMatIds = System.Array.Empty<int>();
        int skinN, skinRendN;
        static Shader humanSkinSh;

        void LateUpdate()
        {
            SkiViewGcTrace.Begin("SkiView.SkinUnify");
            TickSkin();
            SkiViewGcTrace.End("SkiView.SkinUnify");
        }

        void TickSkin()
        {
            if (game == null) game = GetComponent<SkiViewGame>();
            if (game == null) return;
            var root = game.skier;
            if (root == null) return;
            rendBuf.Clear();
            root.GetComponentsInChildren(true, rendBuf);
            if (root != boundRoot || HierarchyChanged()) BindSkin(root);
            else RefreshSwappedMats();
            int nHead = 0, nBody = 0, nOther = 0, nProbe = 0;
            float headW = -1f, bodyW = -1f, otherW = -1f;   // 6d2n-r2 (from Colin d59674e7): log the _Wetness actually written
            for (int i = 0; i < skinRendN; i++)
            {
                var r = skinRends[i];
                if (r == null) continue;
                if (ProbeOn && r.reflectionProbeUsage == ReflectionProbeUsage.Off)
                { r.reflectionProbeUsage = ReflectionProbeUsage.Simple; nProbe++; }
            }
            for (int i = 0; i < skinN; i++)
            {
                var m = skinMats[i]; if (m == null) continue;
                bool head = skinHead[i], body = skinBody[i];
                ApplyOne(m, head, body);
                if (!LoggedOnce)
                {
                    float applied = m.HasProperty("_Wetness") ? m.GetFloat("_Wetness") : -1f;
                    if (head) { nHead++; headW = applied; } else if (body) { nBody++; bodyW = applied; } else { nOther++; otherW = applied; }
                }
            }
            if (!LoggedOnce)
            {
                LoggedOnce = true;
                if (DiagLog) Debug.Log($"[SkiView] 6d2n skinunify applied head={nHead} body={nBody} otherHumanSkin={nOther} probesReenabled={nProbe} wet={WetKey} n6wet={N6Wet():0.00} wetAge={N6WetAge():0} legacyScale={WetKeyScaleTxt()} tint={TintOn} " +
                          $"_Wetness head={(headW < 0f ? "-" : headW.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))} body={(bodyW < 0f ? "-" : bodyW.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))} other={(otherW < 0f ? "-" : otherW.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))}. " +
                          "Head maps stay T_OSPREY_Skin_*; body maps stay T_SkiView_V3skier_Skin_* until Holly's unified 2K set. Neck seam is albedo, not shader.");
            }
        }

        bool HierarchyChanged()
        {
            int n = 0;
            for (int i = 0; i < rendBuf.Count; i++)
            {
                var r = rendBuf[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (n >= skinRendN || skinRendIds[n] != r.GetInstanceID()) return true;
                n++;
            }
            return n != skinRendN;
        }

        void BindSkin(Transform root)
        {
            boundRoot = root;
            if (humanSkinSh == null) humanSkinSh = Shader.Find("SkiView/HumanSkin");
            int rn = 0, mn = 0;
            for (int i = 0; i < rendBuf.Count; i++)
            {
                var r = rendBuf[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                rn++;
                matBuf.Clear(); r.GetSharedMaterials(matBuf);
                mn += matBuf.Count;
            }
            if (skinRends.Length < rn) { skinRends = new Renderer[rn]; skinRendIds = new int[rn]; }
            if (skinMats.Length < mn) { skinMats = new Material[mn]; skinHead = new bool[mn]; skinBody = new bool[mn]; skinMatIds = new int[mn]; }
            skinRendN = 0; skinN = 0;
            for (int i = 0; i < rendBuf.Count; i++)
            {
                var r = rendBuf[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                skinRends[skinRendN] = r; skinRendIds[skinRendN] = r.GetInstanceID(); skinRendN++;
                matBuf.Clear(); r.GetSharedMaterials(matBuf);
                string rnName = null;
                for (int k = 0; k < matBuf.Count; k++)
                {
                    var m = matBuf[k]; if (m == null || m.shader == null) continue;
                    if (humanSkinSh != null ? m.shader != humanSkinSh : m.shader.name != "SkiView/HumanSkin") continue;
                    // 6d2n Diego reconcile: SV_Head is NOT the OSPREY head. Matching it here wrote _TransMaskG 1 + head params onto SV_Head (shared
                    //   by the roster), against "SV_Head unchanged". It now takes the wet-A/B-only branch below.
                    string mnName = m.name;
                    bool head = mnName.IndexOf("OSPREY_Skin", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (rnName == null) rnName = r.name;
                    bool body = mnName.StartsWith("INTERNAL_ONLY_mat_skierBase_Skin_v5")
                             || mnName.IndexOf("Body", System.StringComparison.OrdinalIgnoreCase) >= 0
                             || (!head && rnName.IndexOf("Body_LOD", System.StringComparison.OrdinalIgnoreCase) >= 0);
                    skinMats[skinN] = m; skinHead[skinN] = head; skinBody[skinN] = body; skinMatIds[skinN] = m.GetInstanceID(); skinN++;
                }
            }
        }

        void RefreshSwappedMats()
        {
            int slot = 0;
            for (int i = 0; i < skinRendN; i++)
            {
                var r = skinRends[i]; if (r == null) continue;
                matBuf.Clear(); r.GetSharedMaterials(matBuf);
                for (int k = 0; k < matBuf.Count; k++)
                {
                    var m = matBuf[k]; if (m == null) continue;
                    if (slot < skinN && skinMats[slot] == m) { slot++; continue; }
                    if (m.shader == null) continue;
                    if (humanSkinSh != null ? m.shader != humanSkinSh : m.shader.name != "SkiView/HumanSkin") continue;
                    if (slot < skinN && skinMatIds[slot] == m.GetInstanceID()) { skinMats[slot] = m; slot++; continue; }
                    BindSkin(boundRoot); return;
                }
            }
            if (slot != skinN) BindSkin(boundRoot);
        }

        // 6d2n Diego reconcile: authored rest wetness of "other" HumanSkin materials, read ONCE. Re-reading GetFloat("_Wetness") each LateUpdate
        //   compounded wet=t6 (x0.30 every frame -> under 0.01 -> reset to 0.12 -> ...).
        static readonly System.Collections.Generic.Dictionary<int, float> otherRest = new System.Collections.Generic.Dictionary<int, float>();
        static void ApplyOne(Material m, bool head, bool body)
        {
            // 6d2n Diego reconcile: a material opted into the Holly _N6 path (SKIVIEW_SKIN6N=1, _N6SSS 1) keeps _TransMaskG 0 (MaskMS.G thickness
            //   replaces the v3e hairline multiply) and the single unified wetness (SkiViewGame.Skin6nWet: 0.60 baseline, SKIVIEW_SKIN6N_WET overrides; wet=dry/t6 A/B still applies on top).
            bool n6 = m.HasProperty("_N6SSS") && m.GetFloat("_N6SSS") > 0.5f;
            float wU = n6 ? N6Wet() : -1f;   // 6d2n-r2: already the absolute A/B value; written as-is (no WetValue scaling on top)
            // Parameter alignment (both already use SkiView/HumanSkin + ApplySkinRedesign125 SSS 0.60 / smoothness path).
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_SSSStrength")) m.SetFloat("_SSSStrength", SkiViewGame.SKIN125_SSS);
            if (head)
            {
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", SkiViewGame.SKIN125_BODY_SMOOTH);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
                if (m.HasProperty("_TransMaskG")) m.SetFloat("_TransMaskG", n6 ? 0f : 1f);   // v3e scalptint stays OSPREY-only (0 when the _N6 thickness path owns MaskMS.G)
                if (m.HasProperty("_PoreStrength")) m.SetFloat("_PoreStrength", 0f);
                if (m.HasProperty("_Wetness")) m.SetFloat("_Wetness", wU >= 0f ? wU : WetValue(HeadWetT0));
            }
            else if (body)
            {
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", SkiViewGame.SKIN125_BODY_SMOOTH);
                if (m.HasProperty("_TransMaskG")) m.SetFloat("_TransMaskG", 0f);   // body MaskMS.G is not a scalp mask
                if (m.HasProperty("_PoreStrength")) m.SetFloat("_PoreStrength", 0f);
                if (m.HasProperty("_Wetness")) m.SetFloat("_Wetness", wU >= 0f ? wU : WetValue(BodyWetT0));
                if (TintOn && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", BodyTintTowardHead);
                else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            }
            else
            {
                // SV_Head / other athletes: only the wet A/B, leave authored maps and tints alone.
                if (m.HasProperty("_Wetness"))
                {
                    float rest;
                    if (!otherRest.TryGetValue(m.GetInstanceID(), out rest)) { float authored = m.GetFloat("_Wetness"); rest = authored > 0.01f ? authored : HeadWetT0; otherRest[m.GetInstanceID()] = rest; }
                    m.SetFloat("_Wetness", WetValue(rest));
                }
            }
            // v4e: keep _WetAge in lockstep with any late _Wetness refresh (OptIn may have run earlier with a stale key).
            if (m.HasProperty("_WetAge")) m.SetFloat("_WetAge", N6WetAge());
        }

        // Legacy (non-_N6) materials, i.e. SV_Head / roster / SKIN6N=0: relative A/B on the authored rest value, unchanged from 6d2n
        //   (dry 0, t0 / no key = rest, t6 = rest x 0.30). Only OSPREY _N6 materials take Justin's absolute values.
        static string WetKeyScaleTxt() => Wet == "dry" ? "x0" : Wet == "t6" ? "x0.30" : "x1";
        static float WetValue(float t0)
        {
            if (Wet == "dry") return 0f;
            if (Wet == "t6") return t0 * 0.30f;   // ~6 s drying proxy for non-_N6 materials; _N6 uses N6Wet() + N6WetAge()
            return t0;
        }
    }
}
