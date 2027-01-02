using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// new-lakes-r1 (Colin, PROPOSAL, Dec 11 2026; Scott greenlit NIGHTFIRE ARENA, GLACIER MIRROR, CALDERA COVE 9:30 PM CT via Karthik).
    /// Look, lighting, water grade, skybox and FX layer for the 3 new lakes (lakeIds nightfire / glaciermirror / calderacove, scenes
    /// SkiViewLake_&lt;lakeId&gt;.unity). Stock URP Lit + C# for all kit materials; custom HLSL only for sky (SkiView/NewLakeSky), water FX
    /// (SkiView/WaterfallScroll) and particle-class cards (SkiView/LightCone). No Shader Graph.
    ///  - Sky: runtime instance of NL_Keep_Sky (Resources) graded per lake + condition; RenderSettings.skybox swapped (restored on destroy).
    ///  - Key: the scene's ONE directional (its own azimuth kept), Kelvin colour, intensity, elevation; soft shadows PC/Phone-H, hard on Phone-L.
    ///    Zero point / spot lights. Optional skier-only rim directional (layers 29/31, no shadows) on PC Med/High when no -timeofday rim exists.
    ///  - Ambient trilight + Exponential fog per brief. Water: SkiView/Water runtime instance (colours, depth fade, reflection tint, glint
    ///    sharpness, ripple / wave steepness); never _Wake*, _SVW1*, _SVWind, _SunSpec (authored per lake .mat, see DIEGO-APPLY.md).
    ///  - Emissive: Nora's kit atlases (NF_Emissive, ALP_CedarStone, CAL_BambooTeak + their *_impostor) get _EmissionColor = white x gain via ONE
    ///    clone per source material (batch keys unchanged). Nightfire: runtime course-buoy materials (BuoyTournamentOrange, JumpBuoy) get a subtle
    ///    self-emission (base colour x 0.35) so balls stay legible on black water; edited in place (runtime instances, never assets), restored.
    ///  - FX: nightfire floodlight cones on nf_cone_anchor* (ONE combined mesh, additive, Phone-L: every other anchor, 14 m, no depth fade);
    ///    waterfall ribbons (alp_waterfall_ribbon*, cal_waterfall_twin*) get SV_WaterfallScroll; mist cards on nl_mist_anchor* plus the glacier
    ///    valley-mist band / caldera rim-haze band in ONE combined mesh. Nothing inside the course corridor (|x| &lt; 42 m): anchors there are skipped,
    ///    cone tips are shortened to stop at |x| = 42 m. No colliders, no shadow casters, no probes.
    ///  - Conditions: -newlakescond finals|dusk|midnight (nightfire) / midday|mist (glacier, caldera) or ConditionOverride (UI, set before load).
    ///    nightfire is always night: a pending SkiViewTimeOfDay (-timeofday) is removed on frame 1 before it writes; glacier / caldera layer
    ///    Morning Glass / Golden Hour on top of this lake default (they snapshot our values on their frame 2). Explicit -weather wins (sky/sun/fog/water skipped).
    /// Kill switch: -newlakes 0 / SKIVIEW_NEW_LAKES=0 =&gt; no object, no write. Partial: -newlakes nosky,nokey,nofog,nowater,noglow,nobuoyglow,nocones,
    /// nofalls,nomist,norim. One log line per lake load: [SkiView] new-lakes ... Logs are developer-only; nothing here is player-visible.
    /// Never touches the skier sim, boat path, Kelvin wake, scoring or the spray quality scale. Zero per-frame CPU after setup (disables itself).
    /// </summary>
    [DefaultExecutionOrder(10040)]
    public class SkiViewNewLakes : MonoBehaviour
    {
        public const float CorridorX = 42f;
        static readonly int SkierLayers = (1 << 29) | (1 << 31);
        public static string ConditionOverride;   // UI (Sol) sets before scene load; null = arg / env / lake default
        static SkiViewNewLakes live;

        string lake, args, condSrc; SkiViewNewLakesTable.Look look; int frames; bool applied, phoneL, mobile, weatherWins, todRemoved, done;
        Light sun; Quaternion sunRot; Color sunCol; float sunInt, sunShadowStr; LightShadows sunShadows; bool sunSaved;
        Material skySrc, skyInst; AmbientMode aMode; Color aSky, aEq, aGround; bool fogOn; FogMode fogMode; float fogDen; Color fogCol; bool envSaved;
        Light rim;
        readonly List<(Renderer r, Material[] src)> swaps = new List<(Renderer, Material[])>();
        readonly Dictionary<Material, Material> clones = new Dictionary<Material, Material>();
        readonly List<Object> owned = new List<Object>();
        readonly List<(Material m, bool kw, Color c)> buoyEdits = new List<(Material, bool, Color)>();
        int nWater, nEmis, nBuoy, nCones, nConesCut, nFalls, nMist, nSkipped, draws;

        public static bool Enabled { get { var a = Arg(); return a == null || !(a == "0" || a == "off" || a == "false" || a == "no"); } }
        static string Arg() { var a = SkiViewArgs.Get("newlakes") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_NEW_LAKES"); return a?.Trim().ToLowerInvariant(); }
        static bool Has(string a, string flag) { if (a == null) return false; foreach (var p in a.Split(',')) if (p.Trim() == flag) return true; return false; }
        bool On(string part) => !Has(args, "no" + part);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { live = null; ConditionOverride = null; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init() { SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene; OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
        static void OnScene(Scene s, LoadSceneMode m)
        {
            string id = SkiViewWave2Lakes.LakeOf(s.name); if (id == null || !SkiViewNewLakesTable.IsNewLake(id)) return;
            if (!Enabled) { Debug.Log("[SkiView] new-lakes OFF (kill switch -newlakes 0 / SKIVIEW_NEW_LAKES=0) lake=" + id); return; }
            if (live != null) return;
            var go = new GameObject("SkiViewNewLakes") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, s);
            var c = go.AddComponent<SkiViewNewLakes>(); c.lake = id; c.args = Arg(); live = c;
            string raw = ConditionOverride; c.condSrc = "ui";
            if (raw == null) { raw = SkiViewArgs.Get("newlakescond"); c.condSrc = "arg -newlakescond"; }
            if (raw == null) { raw = System.Environment.GetEnvironmentVariable("SKIVIEW_NEWLAKES_COND"); c.condSrc = "env SKIVIEW_NEWLAKES_COND"; }
            if (raw == null) c.condSrc = "lake default";
            c.look = SkiViewNewLakesTable.For(id, SkiViewNewLakesTable.Normalize(id, raw));
            c.mobile = Application.isMobilePlatform;
            c.phoneL = c.mobile && SkiViewQuality.Current == SkiViewQuality.Preset.Low;
            c.weatherWins = SkiViewTimeOfDay.ExplicitWeather(SkiViewArgs.Get("weather"), System.Environment.GetEnvironmentVariable("SV_WEATHER"));
        }

        /// <summary>Edit-mode captures never tick LateUpdate. Apply the lake look as soon as the scene is open.</summary>
        public static void EnsureApplied()
        {
            OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
            if (live == null || live.applied) return;
            if (live.lake == SkiViewNewLakesTable.Nightfire) live.RemoveTimeOfDay();
            live.Apply();
            live.applied = true;
        }

        void LateUpdate()
        {
            frames++;
            if (!applied)
            {
                if (lake == SkiViewNewLakesTable.Nightfire) RemoveTimeOfDay();
                Apply(); applied = true;
            }
            if (!done && (frames % 10 == 1 || frames >= 120))
            {
                bool buoysDone = lake != SkiViewNewLakesTable.Nightfire || !On("buoyglow") || look.buoyGlow <= 0f || BuoyGlow() > 0;
                if (buoysDone || frames >= 120) { done = true; Log(); enabled = false; }   // zero per-frame work from here on
            }
        }

        void RemoveTimeOfDay()
        {
            if (SkiViewTimeOfDay.Current == SkiViewTimeOfDay.Preset.Default) return;
            foreach (var t in Resources.FindObjectsOfTypeAll<SkiViewTimeOfDay>())
                if (t != null && t.gameObject.scene == gameObject.scene) { Destroy(t.gameObject); todRemoved = true; }   // not applied yet (it writes on its frame 2)
        }

        void Apply()
        {
            bool atmo = !weatherWins;
            if (atmo && On("key")) ApplyKey();
            if (atmo && On("sky")) ApplySky();
            if (atmo) ApplyEnv();
            if (atmo && On("water")) ApplyWater();
            if (On("glow")) ApplyKitEmission();
            if (On("cones") && look.coneInt > 0f) BuildCones();
            if (On("falls") && look.fallBase.a > 0f) ApplyFalls();
            if (On("mist") && look.mistA > 0f) BuildMist();
            if (On("rim") && !mobile && Application.platform != RuntimePlatform.WebGLPlayer && SkiViewQuality.Current != SkiViewQuality.Preset.Low
                && (SkiViewTimeOfDay.Current == SkiViewTimeOfDay.Preset.Default || todRemoved)) ApplyRim();
        }

        static Vector3 ToDir(float el, float az) { el *= Mathf.Deg2Rad; az *= Mathf.Deg2Rad; return new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az)); }
        float OwnAz() { if (sun == null) return 0f; Vector3 f = sunRot * Vector3.forward; return f.x * f.x + f.z * f.z > 1e-6f ? Mathf.Repeat(Mathf.Atan2(-f.x, -f.z) * Mathf.Rad2Deg, 360f) : 0f; }

        void FindSun()
        {
            if (sun != null) return;
            sun = RenderSettings.sun;
            if (sun == null) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l != null && l.type == LightType.Directional) { sun = l; break; }
            if (sun != null && !sunSaved) { sunRot = sun.transform.rotation; sunCol = sun.color; sunInt = sun.intensity; sunShadowStr = sun.shadowStrength; sunShadows = sun.shadows; sunSaved = true; }
        }
        void ApplyKey()
        {
            FindSun(); if (sun == null) return;
            sun.transform.rotation = Quaternion.LookRotation(-ToDir(look.keyEl, OwnAz()), Vector3.up);
            sun.color = Mathf.CorrelatedColorTemperatureToRGB(look.keyK); sun.intensity = look.keyInt; sun.shadowStrength = look.shadowStr;
            sun.shadows = phoneL ? LightShadows.Hard : LightShadows.Soft;   // single directional caster; hard on Phone-L
        }
        void ApplySky()
        {
            var keep = Resources.Load<Material>("SkiViewNL/NL_Keep_Sky");
            Shader sh = keep != null ? keep.shader : Shader.Find("SkiView/NewLakeSky"); if (sh == null) return;
            skySrc = RenderSettings.skybox;
            skyInst = keep != null ? new Material(keep) : new Material(sh); skyInst.name = "NL_Sky_" + lake + " (runtime)"; skyInst.hideFlags = HideFlags.DontSave; owned.Add(skyInst);
            skyInst.SetColor("_ZenithColor", look.zen); skyInst.SetColor("_MidColor", look.mid); skyInst.SetColor("_HorizonColor", look.hor); skyInst.SetColor("_GroundColor", look.ground);
            skyInst.SetFloat("_MidHeight", look.midH); skyInst.SetColor("_GlowColor", look.glow); skyInst.SetFloat("_Glow", look.glowS); skyInst.SetFloat("_GlowWidth", look.glowW); skyInst.SetFloat("_GlowSunBias", look.glowSunBias);
            FindSun(); Vector3 toSun = ToDir(look.keyEl, OwnAz());
            skyInst.SetVector("_SunDir", new Vector4(toSun.x, toSun.y, toSun.z, 0f));
            skyInst.SetColor("_SunColor", look.sunDisc); skyInst.SetFloat("_SunSize", look.sunSize); skyInst.SetFloat("_SunBloom", look.sunBloom); skyInst.SetFloat("_SunBloomPow", look.sunBloomPow);
            skyInst.SetColor("_CirrusColor", look.cirrusCol); skyInst.SetFloat("_Cirrus", look.cirrus); skyInst.SetFloat("_CirrusEl", look.cirrusEl); skyInst.SetFloat("_CirrusWidth", look.cirrusW);
            skyInst.SetFloat("_Stars", phoneL ? look.stars * 0.6f : look.stars); skyInst.SetFloat("_Exposure", look.skyExposure);
            RenderSettings.skybox = skyInst;
        }
        void ApplyEnv()
        {
            aMode = RenderSettings.ambientMode; aSky = RenderSettings.ambientSkyColor; aEq = RenderSettings.ambientEquatorColor; aGround = RenderSettings.ambientGroundColor;
            fogOn = RenderSettings.fog; fogMode = RenderSettings.fogMode; fogDen = RenderSettings.fogDensity; fogCol = RenderSettings.fogColor; envSaved = true;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = look.ambSky; RenderSettings.ambientEquatorColor = look.ambEq; RenderSettings.ambientGroundColor = look.ambGround;
            if (On("fog")) { RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = look.fogDen; RenderSettings.fogColor = look.fogCol; }
        }

        Material CloneOf(Material src, string suffix)
        {
            if (clones.TryGetValue(src, out var c)) return c;
            c = new Material(src) { name = src.name + suffix, hideFlags = HideFlags.DontSave }; clones[src] = c; owned.Add(c); return c;
        }
        void Swap(Renderer r, Material[] sm) { swaps.Add((r, r.sharedMaterials)); r.sharedMaterials = sm; }

        static readonly string[] WaveProps = { "_WaveA", "_WaveB", "_WaveC", "_WaveD" };
        static void SetF(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
        static void SetC(Material m, string p, Color v) { if (m.HasProperty(p)) m.SetColor(p, v); }
        void ApplyWater()
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var mat = r != null ? r.sharedMaterial : null;
                if (mat == null || mat.shader == null || mat.shader.name != "SkiView/Water") continue;
                bool fresh = !clones.ContainsKey(mat);
                var inst = CloneOf(mat, " (new-lakes)");
                if (fresh)
                {
                    SetC(inst, "_DeepColor", look.deep); SetC(inst, "_ShallowColor", look.shallow); SetC(inst, "_ReflTint", look.reflTint);
                    SetF(inst, "_DepthFade", look.depthFade); SetF(inst, "_SunSharpness", look.sunSharp);
                    if (inst.HasProperty("_BedClarity")) inst.SetFloat("_BedClarity", lake == SkiViewNewLakesTable.Nightfire ? 0.45f : 0.72f); if (look.reflMax > 0f) SetF(inst, "_ReflMax", look.reflMax); if (look.sunSpec > 0f) SetF(inst, "_SunSpec", look.sunSpec);
                    SetF(inst, "_RippleStrength", look.ripple); SetF(inst, "_GlassyRipple", look.glassyRipple);
                    if (inst.HasProperty("_ReflDistort")) inst.SetFloat("_ReflDistort", mat.GetFloat("_ReflDistort") * look.reflDistortMul);
                    foreach (var w in WaveProps) if (inst.HasProperty(w)) { var v = mat.GetVector(w); v.z *= look.waveMul; inst.SetVector(w, v); }
                }
                var sm = r.sharedMaterials; for (int i = 0; i < sm.Length; i++) if (sm[i] == mat) sm[i] = inst;
                Swap(r, sm); nWater++;
            }
        }

        static bool EmissiveKitMat(string lake, string n)
        {
            if (string.IsNullOrEmpty(n)) return false;
            if (lake == SkiViewNewLakesTable.Nightfire) return n == "NF_Emissive" || n == "NF_impostor";
            if (lake == SkiViewNewLakesTable.Glacier) return n == "ALP_CedarStone" || n == "ALP_impostor";
            return n == "CAL_BambooTeak" || n == "CAL_impostor";
        }
        void ApplyKitEmission()
        {
            Color e = Color.white * look.emisGain; e.a = 1f;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r == null || ((1 << r.gameObject.layer) & SkierLayers) != 0) continue;
                var sm = r.sharedMaterials; bool any = false;
                for (int i = 0; i < sm.Length; i++)
                {
                    var m = sm[i]; if (m == null || !EmissiveKitMat(lake, m.name) || !m.HasProperty("_EmissionColor") || !m.HasProperty("_EmissionMap") || m.GetTexture("_EmissionMap") == null) continue;   // no mask = never a whole-mesh glow
                    bool fresh = !clones.ContainsKey(m); var c = CloneOf(m, " (new-lakes)");
                    if (fresh) { c.EnableKeyword("_EMISSION"); c.SetColor("_EmissionColor", e); c.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; nEmis++; }
                    sm[i] = c; any = true;
                }
                if (any) Swap(r, sm);
            }
        }

        /// <summary>Nightfire only. Edits the game's runtime buoy materials in place; returns how many were lit (0 = not created yet).</summary>
        int BuoyGlow()
        {
            if (nBuoy > 0) return nBuoy;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r != null ? r.sharedMaterial : null;
                if (m == null || !(m.name == "BuoyTournamentOrange" || m.name == "JumpBuoy") || !m.HasProperty("_EmissionColor")) continue;
                bool seen = false; foreach (var b in buoyEdits) if (b.m == m) { seen = true; break; }
                if (seen) continue;
                buoyEdits.Add((m, m.IsKeywordEnabled("_EMISSION"), m.GetColor("_EmissionColor")));
                Color bc = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(bc.r * look.buoyGlow, bc.g * look.buoyGlow, bc.b * look.buoyGlow, 1f));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            nBuoy = buoyEdits.Count; return nBuoy;
        }
        /// <summary>Call after the W3-09 High-Contrast buoy toggle swaps buoy colours so the floodlit self-emission follows the new base colour.</summary>
        public static void RefreshBuoyGlow()
        {
            if (live == null || live.lake != SkiViewNewLakesTable.Nightfire) return;
            foreach (var b in live.buoyEdits) if (b.m != null) { Color bc = b.m.HasProperty("_BaseColor") ? b.m.GetColor("_BaseColor") : Color.white; b.m.SetColor("_EmissionColor", new Color(bc.r * live.look.buoyGlow, bc.g * live.look.buoyGlow, bc.b * live.look.buoyGlow, 1f)); }
        }

        List<Transform> Anchors(string prefix)
        {
            var l = new List<Transform>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t != null && t.name.StartsWith(prefix) && t.gameObject.scene == gameObject.scene) l.Add(t);
            l.Sort((a, b) => string.CompareOrdinal(a.name, b.name) != 0 ? string.CompareOrdinal(a.name, b.name) : a.GetInstanceID().CompareTo(b.GetInstanceID()));
            return l;
        }
        Material FxMat(bool cone)
        {
            var keep = Resources.Load<Material>(cone ? "SkiViewNL/NL_Keep_Cone" : "SkiViewNL/NL_Keep_Mist");
            Shader sh = keep != null ? keep.shader : Shader.Find("SkiView/LightCone"); if (sh == null) return null;
            var m = keep != null ? new Material(keep) : new Material(sh); m.name = (cone ? "NL_Cone_" : "NL_Mist_") + lake + " (runtime)"; m.hideFlags = HideFlags.DontSave; owned.Add(m);
            m.SetFloat("_Mode", cone ? 0f : 1f); m.SetFloat("_SrcBlend", cone ? (float)BlendMode.One : (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", cone ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (phoneL) m.DisableKeyword("_SV_DEPTHFADE"); else m.EnableKeyword("_SV_DEPTHFADE");
            return m;
        }
        void Emit(string n, List<Vector3> v, List<Vector3> nr, List<Vector2> uv, List<Color> col, List<int> tri, Material m)
        {
            if (tri.Count == 0 || m == null) return;
            var mesh = new Mesh { name = n, hideFlags = HideFlags.DontSave }; mesh.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(v); mesh.SetNormals(nr); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject(n); SceneManager.MoveGameObjectToScene(go, gameObject.scene); owned.Add(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            draws++;
        }
        static void Quad(List<Vector3> v, List<Vector3> nr, List<Vector2> uv, List<Color> col, List<int> tri, Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, Vector3 n, Color c)
        {   // a = v 0 edge (u 0 -> 1), b = v 1 edge
            int i = v.Count; v.Add(a0); v.Add(a1); v.Add(b0); v.Add(b1);
            for (int k = 0; k < 4; k++) { nr.Add(n); col.Add(c); }
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1));
            tri.Add(i); tri.Add(i + 2); tri.Add(i + 1); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i + 3);
        }

        void BuildCones()
        {
            var anchors = Anchors("nf_cone_anchor"); if (anchors.Count == 0) return;
            var m = FxMat(true); if (m == null) return;
            m.SetColor("_BaseColor", look.coneCol); m.SetFloat("_Intensity", look.coneInt);
            var v = new List<Vector3>(); var nr = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            float len0 = phoneL ? 14f : look.coneLen, tanH = Mathf.Tan(14f * Mathf.Deg2Rad);
            for (int k = 0; k < anchors.Count; k++)
            {
                if (phoneL && (k & 1) == 1) continue;   // Phone-L: thinned
                var a = anchors[k]; Vector3 p = a.position, f = a.forward;
                if (Mathf.Abs(p.x) < CorridorX) { nSkipped++; continue; }
                float len = len0; Vector3 tip = p + f * len;
                if (Mathf.Abs(tip.x) < CorridorX && Mathf.Abs(f.x) > 1e-4f)
                {   // stop the beam card at the corridor edge (same side as the tower)
                    float lim = (Mathf.Sign(p.x) * CorridorX - p.x) / f.x; len = Mathf.Clamp(lim, 2f, len); nConesCut++;
                }
                Vector3 side0 = Vector3.Cross(f, Mathf.Abs(f.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                for (int q = 0; q < 3; q++)
                {
                    Vector3 s = Quaternion.AngleAxis(q * 60f, f) * side0, n = Vector3.Cross(s, f).normalized;
                    float w0 = 0.35f, w1 = len * tanH; Vector3 e = p + f * len;
                    Quad(v, nr, uv, col, tri, p - s * w0, p + s * w0, e - s * w1, e + s * w1, n, new Color(1f, 1f, 1f, 1f));
                }
                nCones++;
            }
            Emit("NL_FloodCones", v, nr, uv, col, tri, m);
        }

        void ApplyFalls()
        {
            var keep = Resources.Load<Material>("SkiViewNL/NL_Keep_Waterfall");
            Shader sh = keep != null ? keep.shader : Shader.Find("SkiView/WaterfallScroll"); if (sh == null) return;
            Material wf = null;
            string pre = lake == SkiViewNewLakesTable.Glacier ? "alp_waterfall_ribbon" : "cal_waterfall_twin";
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.name.StartsWith(pre)) continue;
                if (wf == null)
                {
                    wf = keep != null ? new Material(keep) : new Material(sh); wf.name = "NL_Waterfall_" + lake + " (runtime)"; wf.hideFlags = HideFlags.DontSave; owned.Add(wf);
                    wf.SetColor("_BaseColor", look.fallBase); wf.SetColor("_FoamColor", look.fallFoam);
                    if (phoneL) wf.SetFloat("_Ripple", 0f);
                }
                var sm = r.sharedMaterials; for (int i = 0; i < sm.Length; i++) sm[i] = wf;
                Swap(r, sm); r.shadowCastingMode = ShadowCastingMode.Off; nFalls++;
            }
        }

        void BuildMist()
        {
            var m = FxMat(false); if (m == null) return;
            m.SetColor("_BaseColor", new Color(look.mistCol.r, look.mistCol.g, look.mistCol.b, look.mistA)); m.SetFloat("_Intensity", 1f);
            m.SetFloat("_NearClear", 30f); m.SetFloat("_FarStart", 2400f); m.SetFloat("_FarEnd", 3200f); m.SetFloat("_SoftDepth", 12f);
            var v = new List<Vector3>(); var nr = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            foreach (var a in Anchors("nl_mist_anchor"))
            {
                Vector3 p = a.position; if (Mathf.Abs(p.x) < CorridorX) { nSkipped++; continue; }
                Vector3 f = a.forward; f.y = 0f; if (f.sqrMagnitude < 1e-4f) f = Vector3.forward; f.Normalize();
                Vector3 s = Vector3.Cross(Vector3.up, f) * 9f, up = Vector3.up * 10f;
                Quad(v, nr, uv, col, tri, p - s, p + s, p - s + up, p + s + up, -f, new Color(1f, 1f, 1f, 0.9f));
                nMist++;
            }
            if (look.bandR > 0f)
            {   // one ring band centred on the course (origin), far outside the corridor and both turn islands
                const int seg = 48; float R = look.bandR, Hh = look.bandH;
                for (int i = 0; i < seg; i++)
                {
                    float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                    Vector3 p0 = new Vector3(Mathf.Sin(a0) * R, 0f, Mathf.Cos(a0) * R), p1 = new Vector3(Mathf.Sin(a1) * R, 0f, Mathf.Cos(a1) * R);
                    Vector3 n = -(p0 + p1).normalized;
                    Quad(v, nr, uv, col, tri, p0, p1, p0 + Vector3.up * Hh, p1 + Vector3.up * Hh, n, new Color(1f, 1f, 1f, 0.5f + 0.5f * Mathf.Abs(Mathf.Sin(i * 1.7f))));
                }
                nMist++;
            }
            // band quads use u across each segment: the mist shader's sin(pi*u) seam softening breaks up the ring into soft lobes (intended)
            Emit("NL_MistCards", v, nr, uv, col, tri, m);
        }

        void ApplyRim()
        {
            FindSun();
            var go = new GameObject("NL_SkierRim"); SceneManager.MoveGameObjectToScene(go, gameObject.scene); owned.Add(go);
            rim = go.AddComponent<Light>(); rim.type = LightType.Directional; rim.shadows = LightShadows.None; rim.color = look.rimCol; rim.intensity = look.rimInt;
            rim.cullingMask = SkierLayers;   // skier only
            go.transform.rotation = Quaternion.LookRotation(-ToDir(look.rimEl, OwnAz() + 180f), Vector3.up);
        }

        static string F(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        void Log()
        {
            string tier = phoneL ? "phoneL" : mobile ? "phoneH" : "pc-" + SkiViewQuality.Current;
            Debug.Log("[SkiView] new-lakes ON lake=" + lake + " cond=" + look.cond + " (\"" + SkiViewNewLakesTable.DisplayName(look.cond) + "\", " + condSrc + ") tier=" + tier +
                      (weatherWins ? " atmo=skipped(explicit -weather wins)" : " key=" + F(look.keyK) + "K/" + F(look.keyInt) + "/el" + F(look.keyEl) + (sun != null ? "" : "(no directional!)") +
                       " sky=" + (skyInst != null ? "on" : "off") + " fog=exp " + F(look.fogDen) + " water=" + nWater) +
                      " emis=" + nEmis + " buoyGlow=" + nBuoy + " cones=" + nCones + (nConesCut > 0 ? "(cut " + nConesCut + ")" : "") + " falls=" + nFalls + " mist=" + nMist +
                      " corridorSkip=" + nSkipped + " fxDraws=+" + draws + " rim=" + (rim != null ? F(look.rimInt) : "off") + " points/spots=0" +
                      (todRemoved ? " timeofday=removed(nightfire is night-only)" : "") + (args != null ? " args=" + args : "") + " (render-only)");
        }

        static bool quitting;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetQuitFlag() { quitting = false; }
        void OnApplicationQuit() { quitting = true; }

        void OnDestroy()
        {
            if (live == this) live = null;
            if (!applied) return;
            if (quitting || !gameObject.scene.isLoaded)
            {
                swaps.Clear();
                buoyEdits.Clear();
                owned.Clear();
                clones.Clear();
                return;
            }
            foreach (var s in swaps) if (s.r != null) s.r.sharedMaterials = s.src;
            swaps.Clear();
            foreach (var b in buoyEdits) if (b.m != null) { b.m.SetColor("_EmissionColor", b.c); if (!b.kw) b.m.DisableKeyword("_EMISSION"); }
            buoyEdits.Clear();
            if (sun != null && sunSaved) { sun.transform.rotation = sunRot; sun.color = sunCol; sun.intensity = sunInt; sun.shadowStrength = sunShadowStr; sun.shadows = sunShadows; }
            if (skyInst != null && RenderSettings.skybox == skyInst) RenderSettings.skybox = skySrc;
            if (envSaved)
            {
                RenderSettings.ambientMode = aMode; RenderSettings.ambientSkyColor = aSky; RenderSettings.ambientEquatorColor = aEq; RenderSettings.ambientGroundColor = aGround;
                RenderSettings.fog = fogOn; RenderSettings.fogMode = fogMode; RenderSettings.fogDensity = fogDen; RenderSettings.fogColor = fogCol;
            }
            foreach (var o in owned) if (o != null) Destroy(o);
            owned.Clear(); clones.Clear();
        }
    }
}
