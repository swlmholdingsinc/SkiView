using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkiView.EditorTools
{
    /// <summary>w3dev3 (Diego, Dec 12 2026): the 3 new lake scenes (nightfire / glaciermirror / calderacove) cloned from SkiViewLake_saltwhite,
    /// Nora's drop_silhouette_r2 landmark kits (a2aec0dd: 9 URP Lit materials, LODGroup prefabs that KEEP the FBX root x100 scale, placement
    /// outside the course corridor), Holly's W3-04 crowd material, crowd cluster anchors, and a capture-camera list. New files only.</summary>
    public static class W3NewLakes
    {
        const string TEX = "Assets/SkiView/Kits/newlakes-tex/", MATD = "Assets/SkiView/Kits/newlakes-mat/", PFD = "Assets/SkiView/Kits/newlakes-prefabs/", CR = "Assets/SkiView/Resources/SkiViewCrowd/";
        static readonly string[] KITDIRS = { "Assets/SkiView/Kits/nightfire/", "Assets/SkiView/Kits/alpine/", "Assets/SkiView/Kits/caldera/" };
        static readonly string[] MATS = { "NF_Structure", "NF_Emissive", "NF_impostor", "ALP_GraniteSnow", "ALP_CedarStone", "ALP_impostor", "CAL_BasaltMoss", "CAL_BambooTeak", "CAL_impostor" };
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        static readonly StringBuilder cams = new StringBuilder();
        static int placed;
        static void L(string s) { Debug.Log("[W3NL] " + s); }
        static string F(float v) => v.ToString("0.##", IC);
        static string V(Vector3 v) => F(v.x) + "," + F(v.y) + "," + F(v.z);

        public static void Run()
        {
            try
            {
                AssetDatabase.Refresh();
                Textures();
                var mats = Materials();
                mats["M_W3_04_CrowdAtlas"] = CrowdMat();
                AssetDatabase.SaveAssets();
                Models(mats);
                AssetDatabase.Refresh();
                var pf = Prefabs();
                Scenes(pf);
                SkiViewContent.Setup();
                AssetDatabase.SaveAssets();
                string cf = System.Environment.GetEnvironmentVariable("W3NL_CAMS");
                if (!string.IsNullOrEmpty(cf)) File.WriteAllText(cf, cams.ToString());
                L("DONE placed=" + placed);
            }
            catch (System.Exception e) { Debug.LogError("[W3NL] FAIL " + e); if (Application.isBatchMode) EditorApplication.Exit(5); }
        }

        static IEnumerable<string> Files(string dir, string pat) => Directory.Exists(dir) ? Directory.GetFiles(dir, pat).Select(x => x.Replace('\\', '/')) : new string[0];

        static void Textures()
        {
            foreach (var p in Files(TEX, "*.png"))
            {
                var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (ti == null) { L("no importer " + p); continue; }
                bool nrm = p.Contains("_Normal"), mask = p.Contains("_MaskMS");
                ti.textureType = nrm ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = !(nrm || mask); ti.maxTextureSize = 2048; ti.mipmapEnabled = true; ti.anisoLevel = 4;
                ti.SaveAndReimport();
            }
        }

        static Material Load(string path, Shader sh)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            return m;
        }
        static Texture2D T(string tex, string ch) => AssetDatabase.LoadAssetAtPath<Texture2D>(TEX + "T_" + tex + "_" + ch + ".png");

        static Material Mk(Shader lit, string name, string tex, bool ring)
        {
            var m = Load(MATD + name + ".mat", lit);
            m.SetTexture("_BaseMap", T(tex, "BaseColor")); m.SetColor("_BaseColor", Color.white);
            var nm = T(tex, "Normal"); if (nm != null) { m.SetTexture("_BumpMap", nm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            var mk = T(tex, "MaskMS");
            if (mk != null) { m.SetTexture("_MetallicGlossMap", mk); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetTexture("_OcclusionMap", mk); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP"); }
            m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f); m.SetFloat("_Metallic", 1f);
            var em = T(tex, "Emission");
            if (em != null) { m.SetTexture("_EmissionMap", em); m.SetColor("_EmissionColor", Color.black); m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            if (false && ring && nm != null)   // w3dev4: OFF - ring UV is zone-local (700 m / zone), the x36 detail normal sampled the whole atlas and showed as rectangular noise patches
            {   // Justin's Glacier watch item: the ring UV spans 900 m per atlas zone, so add a tiled rock detail normal for close facet variation
                m.SetTexture("_DetailNormalMap", nm); m.SetFloat("_DetailNormalMapScale", 1.25f); m.SetTextureScale("_DetailAlbedoMap", new Vector2(36f, 36f)); m.EnableKeyword("_DETAIL_MULX2");
            }
            m.enableInstancing = true; EditorUtility.SetDirty(m);
            L("mat " + name + " base=" + (m.GetTexture("_BaseMap") != null) + " nrm=" + (nm != null) + " mask=" + (mk != null) + " emis=" + (em != null) + (ring ? " detailNormal x36" : ""));
            return m;
        }

        // w3dev5 (Justin HOLD on Glacier stair-steps): the ring uses SkiView/AlpinePeakRing. It blends rock/snow from world height + slope +
        // SnowMask vertex colour + world-space noise, so the per-piece atlas zone switch no longer shows. Falls back to the old Lit path if missing.
        static Material MkRing(Shader lit)
        {
            var sh = Shader.Find("SkiView/AlpinePeakRing");
            if (sh == null) { L("WARN SkiView/AlpinePeakRing missing - ring falls back to URP Lit"); return Mk(lit, "ALP_GraniteSnow_Ring", "ALP_GraniteSnow", true); }
            var m = Load(MATD + "ALP_GraniteSnow_Ring.mat", sh);
            m.shaderKeywords = new string[0]; m.enableInstancing = true; EditorUtility.SetDirty(m);
            L("mat ALP_GraniteSnow_Ring shader=" + sh.name + " supported=" + sh.isSupported);
            return m;
        }

        static Dictionary<string, Material> Materials()
        {
            Directory.CreateDirectory(MATD);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var d = new Dictionary<string, Material>();
            foreach (var n in MATS) d[n] = Mk(lit, n, n, false);
            d["ALP_GraniteSnow_Ring"] = MkRing(lit);   // w3dev5: SkiView/AlpinePeakRing (smooth world-space rock/snow blend; no atlas UVs)
            var wf = Load(MATD + "NL_WaterfallScroll.mat", lit); wf.SetColor("_BaseColor", new Color(0.8f, 0.9f, 0.95f, 1f)); wf.SetFloat("_Smoothness", 0.85f); EditorUtility.SetDirty(wf);
            d["NL_WaterfallScroll"] = wf;
            return d;
        }

        static Material CrowdMat()
        {
            var sh = Shader.Find("SkiView/CrowdW304"); if (sh == null) throw new System.Exception("crowd shader SkiView/CrowdW304 missing");
            var m = Load(CR + "M_W3_04_CrowdAtlas.mat", sh);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(CR + "T_W3_04_CrowdAtlas_BaseColor_1k.png"));
            m.enableInstancing = true; EditorUtility.SetDirty(m);
            L("crowd mat shader=" + sh.name + " supported=" + sh.isSupported + " base=" + (m.GetTexture("_BaseMap") != null));
            return m;
        }

        static void Models(Dictionary<string, Material> mats)
        {
            foreach (var dir in KITDIRS.Concat(new[] { CR }))
                foreach (var p in Files(dir, "*.fbx"))
                {
                    var mi = AssetImporter.GetAtPath(p) as ModelImporter; if (mi == null) { L("no model importer " + p); continue; }
                    mi.globalScale = 1f; mi.useFileScale = true; mi.importNormals = ModelImporterNormals.Import; mi.isReadable = false; mi.addCollider = false;
                    mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None; mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false;
                    if (dir == CR) mi.importTangents = ModelImporterTangents.CalculateMikk;
                    mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                    bool ring = p.EndsWith("alp_peak_ring_360.fbx");
                    foreach (var kv in mats)
                    {
                        if (kv.Key == "ALP_GraniteSnow_Ring") continue;
                        var m = ring && kv.Key == "ALP_GraniteSnow" ? mats["ALP_GraniteSnow_Ring"] : kv.Value;
                        mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), m);
                    }
                    mi.SaveAndReimport();
                }
        }

        static Dictionary<string, GameObject> Prefabs()
        {
            Directory.CreateDirectory(PFD);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = new Dictionary<string, GameObject>();
            foreach (var dir in KITDIRS)
                foreach (var p in Files(dir, "*.fbx"))
                {
                    string id = Path.GetFileNameWithoutExtension(p);
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(p); if (model == null) { L("no model " + p); continue; }
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                    PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    go.name = id;
                    var lods = new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true)) for (int i = 0; i < 3; i++) if (r.name.EndsWith("_LOD" + i)) lods[i].Add(r);
                    bool ring = id == "alp_peak_ring_360";
                    foreach (var r in lods[2]) r.shadowCastingMode = ShadowCastingMode.Off;
                    if (ring) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
                    var lg = go.GetComponent<LODGroup>(); if (lg == null) lg = go.AddComponent<LODGroup>();
                    lg.SetLODs(new[] { new LOD(0.60f, lods[0].ToArray()), new LOD(0.24f, lods[1].ToArray()), new LOD(0.012f, lods[2].ToArray()) });
                    lg.RecalculateBounds();
                    foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                    var r0 = lods[0].Count > 0 ? lods[0][0] : null;
                    L("prefab " + id + " rootScale=" + F(go.transform.localScale.x) + " lod0 size=" + (r0 != null ? V(r0.bounds.size) : "-") + " slots=" + (r0 != null ? string.Join(",", r0.sharedMaterials.Select(m => m != null ? m.name : "NULL")) : "-") + " lods=" + lods[0].Count + "/" + lods[1].Count + "/" + lods[2].Count);
                    d[id] = PrefabUtility.SaveAsPrefabAsset(go, PFD + id + ".prefab");
                    Object.DestroyImmediate(go);
                }
            return d;
        }

        // course frame of the saltwhite clone (venue.json islands -188.4,159.4 / 196.6,-150.6): u = along the course, n = across it
        static readonly Vector2 C0 = new Vector2(4.05f, 4.37f), U = new Vector2(0.7789f, -0.6271f), N = new Vector2(0.6271f, 0.7789f);
        static Vector3 U3 => new Vector3(U.x, 0f, U.y);
        static Terrain[] terrains = new Terrain[0];
        static float H(Vector3 p)
        {
            float h = -999f;
            foreach (var t in terrains)
            {
                if (t == null || t.terrainData == null) continue; var tp = t.transform.position; var sz = t.terrainData.size;
                if (p.x < tp.x || p.z < tp.z || p.x > tp.x + sz.x || p.z > tp.z + sz.z) continue;
                h = Mathf.Max(h, t.SampleHeight(p) + tp.y);
            }
            return h;
        }
        static Vector3 P(float a, float b) { var q = C0 + U * a + N * b; return new Vector3(q.x, 0f, q.y); }
        static float Shore(float a, float b0) { float s = Mathf.Sign(b0); for (float b = b0; Mathf.Abs(b) < 260f; b += 2f * s) if (H(P(a, b)) >= -0.05f) return b; return b0; }
        static Vector3 Fw(float side) => new Vector3(-side * N.x, 0f, -side * N.y);   // toward the course from that side
        static Vector3 G(Vector3 p) { p.y = Mathf.Max(0f, H(p)); return p; }

        static Transform Put(Dictionary<string, GameObject> pf, Transform par, string id, Vector3 pos, Vector3 fwd)
        {
            if (!pf.TryGetValue(id, out var src) || src == null) { L("MISSING prefab " + id); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, par.gameObject.scene);
            go.transform.SetParent(par, true);
            fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd.normalized, Vector3.up));
            placed++; return go.transform;
        }
        static void Anchor(Transform par, string name, Vector3 pos, Vector3 fwd)
        {
            var a = new GameObject(name).transform; a.SetParent(par, false); fwd.y = 0f;
            a.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd.normalized, Vector3.up));
        }
        static void Cam(string name, string lake, string args, Vector3 cam, Vector3 look, float fov)
        {
            cams.Append(name).Append('|').Append(lake).Append('|').Append(args).Append("|world|").Append(V(cam)).Append('|').Append(V(look)).Append('|').Append(F(fov)).Append('\n');
            L("cam " + name + " " + V(cam) + " -> " + V(look) + " terrainH=" + F(H(cam)));
        }
        static Transform FindDeep(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var r = FindDeep(c, n); if (r != null) return r; } return null; }

        static void Scenes(Dictionary<string, GameObject> pf)
        {
            const string SRC = "Assets/SkiView/Scenes/SkiViewLake_saltwhite.unity";
            var ids = new[] { ("nightfire", "Floodlight Arena"), ("glaciermirror", "Glacier Mirror"), ("calderacove", "Caldera Cove") };
            foreach (var (id, nm) in ids)
            {
                string dst = "Assets/SkiView/Scenes/SkiViewLake_" + id + ".unity";
                if (File.Exists(dst)) AssetDatabase.DeleteAsset(dst);
                if (!AssetDatabase.CopyAsset(SRC, dst)) throw new System.Exception("copy failed " + dst);
                var sc = EditorSceneManager.OpenScene(dst, OpenSceneMode.Single);
                var game = Object.FindFirstObjectByType<SkiViewGame>();
                if (game == null) throw new System.Exception("no SkiViewGame in " + dst);
                game.lakeId = id; game.lakeName = nm; EditorUtility.SetDirty(game);
                var lakeRoot = GameObject.Find("Lake_saltwhite");
                if (lakeRoot != null)
                {
                    lakeRoot.name = "Lake_" + id;
                    var kids = new List<string>(); var del = new List<GameObject>();
                    foreach (Transform c in lakeRoot.transform) { kids.Add(c.name); if (c.name == "KitBuildings" || c.name == "Buildings") del.Add(c.gameObject); }
                    L(id + " root children: " + string.Join(", ", kids));
                    L(id + " removed saltwhite-only: " + string.Join(", ", del.Select(g => g.name)));
                    foreach (var g in del) Object.DestroyImmediate(g);
                }
                else L(id + " WARNING no Lake_saltwhite root");
                terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
                if (id != "calderacove") foreach (var t in terrains) t.drawTreesAndFoliage = false;   // no gulf palms at the alpine / arena lakes
                foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c.farClipPlane < 4500f) { L(id + " camera " + c.name + " far " + F(c.farClipPlane) + " -> 4500"); c.farClipPlane = 4500f; }
                var lm = new GameObject("NewLakeLandmarks").transform;
                int before = placed;
                if (id == "nightfire") Nightfire(pf, lm, lakeRoot != null ? lakeRoot.transform : null);
                else if (id == "glaciermirror") Glacier(pf, lm);
                else Caldera(pf, lm);
                L(id + " placed " + (placed - before) + " landmark pieces; terrains=" + terrains.Length);
                EditorSceneManager.MarkSceneDirty(sc);
                if (!EditorSceneManager.SaveScene(sc)) throw new System.Exception("save failed " + dst);
            }
        }

        static void Nightfire(Dictionary<string, GameObject> pf, Transform lm, Transform root)
        {
            float bs = Shore(0f, 45f) + 4f; var f = Fw(1f); var bays = new List<Vector3>();
            foreach (var a in new[] { -27f, -9f, 9f, 27f }) { var t = Put(pf, lm, "nf_grandstand_bay", G(P(a, bs)), f); if (t != null) bays.Add(t.position); }
            Put(pf, lm, "nf_vip_deck", G(P(55f, Shore(55f, 45f) + 6f)), f);
            foreach (var s in new[] { 1f, -1f }) foreach (var a in new[] { -110f, 0f, 110f }) { if (s > 0 && a == 0f) continue; Put(pf, lm, "nf_floodlight_truss", G(P(a, Shore(a, 45f * s) + 3f * s)), Fw(s)); }
            Put(pf, lm, "nf_floodlight_truss", G(P(-60f, Shore(-60f, 45f) + 3f)), f);
            var jb = Put(pf, lm, "nf_jumbotron_frame", G(P(0f, Shore(0f, -45f) - 6f)), Fw(-1f));
            Put(pf, lm, "nf_turn_pylon_lit", P(247f, -45f), Fw(-1f));
            Put(pf, lm, "nf_turn_pylon_lit", P(-247f, 45f), Fw(1f));
            var ramp = root != null ? FindDeep(root, "JumpRamp") : null;
            if (ramp != null && pf.TryGetValue("nf_ramp_led_trim", out var trim))
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(trim, ramp.gameObject.scene); var s0 = go.transform.localScale;
                go.transform.SetParent(ramp, false); go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
                var ls = ramp.lossyScale; go.transform.localScale = new Vector3(s0.x / ls.x, s0.y / ls.y, s0.z / ls.z); placed++;
                L("nightfire ramp trim under JumpRamp at " + V(ramp.position) + " rampScale " + V(ls));
            }
            else L("nightfire JumpRamp not in scene (ramp trim skipped)");
            Anchor(lm, "w3crowd_cluster_00", G(P(55f, Shore(55f, 45f) - 1f)), f);
            Vector3 c = Vector3.zero; foreach (var b in bays) c += b; if (bays.Count > 0) c /= bays.Count;
            Cam("l_nightfire", "nightfire", "-newlakescond finals", c + f * 95f - U3 * 45f + Vector3.up * 18f, c + Vector3.up * 8f, 55f);
            Cam("c_crowd_wide", "nightfire", "-newlakescond dusk", c + f * 34f + U3 * 6f + Vector3.up * 6f, c + Vector3.up * 3.5f, 55f);
            if (bays.Count > 1) Cam("c_crowd_stands_close", "nightfire", "-newlakescond dusk", bays[1] + f * 9f + U3 * 2f + Vector3.up * 3.2f, bays[1] - f * 3f + Vector3.up * 2.6f, 50f);
        }

        static void Glacier(Dictionary<string, GameObject> pf, Transform lm)
        {
            Put(pf, lm, "alp_peak_ring_360", new Vector3(C0.x, 0f, C0.y), Vector3.forward);
            var f = Fw(1f);
            var lodge = Put(pf, lm, "alp_aframe_lodge", G(P(-30f, Shore(-30f, 40f) + 9f)), f);
            foreach (var a in new[] { -62f, 4f, 40f }) Put(pf, lm, "alp_timber_pier", P(a, Shore(a, 40f)), f);
            for (int k = 0; k < 20; k++) { float a = -76f + 8f * k; Put(pf, lm, "alp_shore_talus_mod", P(a, Shore(a, -40f)), Fw(-1f)); }
            Put(pf, lm, "alp_waterfall_ribbon", P(100f, Shore(100f, -40f) - 2f), Fw(-1f));
            var lp = lodge != null ? lodge.position : P(-30f, 60f);
            Anchor(lm, "w3crowd_cluster_00", G(lp + f * 16f), f);
            Cam("l_glacier", "glaciermirror", "", lp + f * 120f + U3 * 40f + Vector3.up * 22f, lp - f * 300f + Vector3.up * 60f, 55f);
            var n3 = new Vector3(N.x, 0f, N.y); var c0 = new Vector3(C0.x, 0f, C0.y);
            Cam("l_glacier_ring", "glaciermirror", "", c0 + n3 * 30f + Vector3.up * 35f, c0 - n3 * 1000f + Vector3.up * 250f, 60f);
        }

        static void Caldera(Dictionary<string, GameObject> pf, Transform lm)
        {
            var kinds = new[] { "cal_basalt_cliff_A", "cal_basalt_cliff_B", "cal_basalt_cliff_C", "cal_basalt_cliff_D", "cal_basalt_cliff_C", "cal_basalt_cliff_B", "cal_basalt_cliff_A" };
            var fm = Fw(-1f); Vector3 mid = Vector3.zero;
            for (int k = 0; k < kinds.Length; k++) { float a = -72f + 24f * k; var t = Put(pf, lm, kinds[k], P(a, Shore(a, -40f)), fm); if (k == 3 && t != null) mid = t.position; }
            Put(pf, lm, "cal_waterfall_twin", mid + fm * 1f, fm);
            var f = Fw(1f);
            Put(pf, lm, "cal_seastack_arch", P(90f, Shore(90f, 40f) - 10f), f);
            var pav = Put(pf, lm, "cal_teak_pavilion", P(-20f, Shore(-20f, 40f) - 4f), f);
            Put(pf, lm, "cal_blacksand_spit", P(30f, Shore(30f, 40f) - 6f), f);
            Put(pf, lm, "cal_blacksand_spit", P(-80f, Shore(-80f, 40f) - 6f), f);
            var pp = pav != null ? pav.position : P(-20f, 60f);
            var cl = G(P(-2f, Shore(-2f, 40f) + 2f));
            Anchor(lm, "w3crowd_cluster_00", cl, f);
            Cam("l_caldera", "calderacove", "", mid + fm * 115f + U3 * 30f + Vector3.up * 14f, mid + Vector3.up * 28f, 55f);
            Cam("c_crowd_close", "calderacove", "", cl + f * 8f + U3 * 3f + Vector3.up * 2.2f, cl + Vector3.up * 1.1f, 45f);
            Cam("c_crowd_pavilion", "calderacove", "", pp + f * 16f - U3 * 6f + Vector3.up * 6f, pp + Vector3.up * 4f, 50f);
        }
    }
}
