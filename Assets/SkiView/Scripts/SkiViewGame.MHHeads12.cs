// STAGED, NOT APPLIED. r12 MetaHuman heads: per-athlete head select + root-LODGroup wiring + role registration (Sol Park, Fri Dec 4 2026;
// Karthik 9:24 PM CT, Holly 9:25 PM CT). Unity glue only; every decision is in SkiMhHeadCore.cs (pure, box-tested).
//  * WHEN: SetAthlete() end (MhHeads12OnAthlete), crew bind once Crew12 made its seats, and a jump-mode change. Allocation happens only there.
//  * PER FRAME (UpdateMhHeads12, after the OSPREY re-assert in UpdateCamera): bool / int compares, a re-hide pass over the cached legacy renderer
//    array, and ForceLOD only when the wanted level changes. Zero allocation.
//  * Pattern = OSPREY MH 6d2i (OspreyMH211.cs): SV_Head / Hair125 GameObjects stay active, only their renderers go off; the head + hair renderers join
//    the skier ROOT LODGroup with MH_ROOT_LOD_H 0.99 / 0.30 / 0.01 (per-tier, overridable; applied at rebuild only), fadeMode from FadeModeOf
//    (Phone-L wants CrossFade but the MH shaders do not compile LOD_FADE_CROSSFADE yet, so the effective mode is a hard cut; see holly-crossfade-review/).
//    Face cam is ForceLOD(0) everywhere; close-chase uses the ChaseLod table (Phone-M/L = 1 as of Justin 12:07, other cells 0). Release APKs use the table + MhHeads12SetChaseOverride (CP1); env/URL are dev-only.
//    Justin 12:07 took Mateo's interim (Phone-M/L close-chase LOD1 until a device measures LOD0). Further flips are still one table cell. The real LOD0/1/2 meshes stay in their slots (no substitution).
//    Head, hair and body stay on the same group, so the neck seam cannot always at the same LOD (no neck-seam LOD mismatch). The Phone-H floor 1
//    is an auto-only cap; it does not raise ForceLOD(0).
//  * Fail closed: any missing manifest / name / bone / texture / budget = that athlete keeps the legacy head, with one log line naming the reason.
//  * Never: SkierRig / SkierSim, SetColor, a skin-hold or hair-static property, renderer.material (instancing), WebGL (build define), OSPREY.
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        const string MH12_RES = "MHHeads12/";                       // Assets/SkiView/Resources/MHHeads12/<FOLDER>/ (DIEGO-APPLY-MHHEADS.md step 2)
        static bool mh12Read; static int mh12Explicit = -1, mh12Kill, mh12DiagPin = -1;
        static float mh12H0 = float.NaN, mh12H1 = float.NaN, mh12H2 = float.NaN;
        static int mh12ChaseOver = SkiMhHeadCore.ChaseLodUnset; static bool mh12ChaseHooked;
        [System.NonSerialized] readonly float[] mh12HResolved = new float[3];
        [System.NonSerialized] int mh12RootFade = int.MinValue;
        [System.NonSerialized] Renderer[][] mh12GrpR; [System.NonSerialized] bool mh12Bypass;
#if UNITY_WEBGL
        [System.NonSerialized] static bool mh12WebGlExcludedLogged;   // one "mhheads12 WEBGL excluded" line per player
#endif
        [System.NonSerialized] readonly GameObject[] mh12Root = new GameObject[SkiMhHeadCore.AthleteCount];
        [System.NonSerialized] readonly Renderer[][][] mh12Lods = new Renderer[SkiMhHeadCore.AthleteCount][][];   // [athlete][sourceLOD][]
        [System.NonSerialized] readonly byte[] mh12Reason = new byte[SkiMhHeadCore.AthleteCount];
        [System.NonSerialized] readonly bool[] mh12Tried = new bool[SkiMhHeadCore.AthleteCount];
        [System.NonSerialized] readonly SkiMhHeadCore.Manifest[] mh12Man = new SkiMhHeadCore.Manifest[SkiMhHeadCore.AthleteCount];
        [System.NonSerialized] int mh12Preset = -1;
        static int Mh12LivePreset => (int)SkiViewQuality.Current;                 // live preset, same source as the tier applier (SkiTierLookApplier.Apply)
        [System.NonSerialized] int mh12Shown = -1, mh12Floor, mh12Forced = int.MinValue, mh12HideN;
        [System.NonSerialized] Renderer[] mh12Hide = new Renderer[0];
        [System.NonSerialized] float[] mh12RootH;
        [System.NonSerialized] bool mh12Jump, mh12Osprey, mh12CrewDone; [System.NonSerialized] CamMode mh12Cam = (CamMode)(-1);
        [System.NonSerialized] readonly List<Renderer> mh12R = new List<Renderer>(64); [System.NonSerialized] readonly List<Material> mh12M = new List<Material>(8);

        static void Mh12ReadArgs()
        {
            if (mh12Read) return; mh12Read = true;
            mh12Explicit = SkiMhHeadCore.ParseExplicit(System.Environment.GetEnvironmentVariable(SkiMhHeadCore.Env), SkiViewArgs.Has(SkiMhHeadCore.Arg) ? SkiViewArgs.Get(SkiMhHeadCore.Arg) : null);
            mh12Kill = SkiMhHeadCore.ParseKillMask(System.Environment.GetEnvironmentVariable(SkiMhHeadCore.OffEnv), SkiViewArgs.Has(SkiMhHeadCore.OffArg) ? SkiViewArgs.Get(SkiMhHeadCore.OffArg) : null);
            mh12H0 = SkiMhHeadCore.ParseHeight(System.Environment.GetEnvironmentVariable(SkiMhHeadCore.LodH0Env), SkiViewArgs.Has(SkiMhHeadCore.LodH0Arg) ? SkiViewArgs.Get(SkiMhHeadCore.LodH0Arg) : null);
            mh12H1 = SkiMhHeadCore.ParseHeight(System.Environment.GetEnvironmentVariable(SkiMhHeadCore.LodH1Env), SkiViewArgs.Has(SkiMhHeadCore.LodH1Arg) ? SkiViewArgs.Get(SkiMhHeadCore.LodH1Arg) : null);
            mh12H2 = SkiMhHeadCore.ParseHeight(System.Environment.GetEnvironmentVariable(SkiMhHeadCore.LodH2Env), SkiViewArgs.Has(SkiMhHeadCore.LodH2Arg) ? SkiViewArgs.Get(SkiMhHeadCore.LodH2Arg) : null);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            // Dev/editor only: env SKIVIEW_MHLOD_CHASE and URL/CLI mhlod_chase do not reach a release APK (Mateo 12:03 AM CT).
            // Compiled out of release. The release path is the per-tier ChaseLod table, plus MhHeads12SetChaseOverride for Diego's CP1 args reader.
            if (!mh12ChaseHooked)
                mh12ChaseOver = SkiMhHeadCore.ParseChaseLod(System.Environment.GetEnvironmentVariable(SkiMhHeadCore.ChaseLodEnv), SkiViewArgs.Has(SkiMhHeadCore.ChaseLodArg) ? SkiViewArgs.Get(SkiMhHeadCore.ChaseLodArg) : null);
            int v; if (int.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_MHHEAD_FORCELOD"), out v) && v >= 0 && v <= 2) mh12DiagPin = v;   // diag pin, dev only
#endif
            Debug.Log("[SkiView] mhheads12 build=" + (SkiMhHeadCore.BuildForcesLegacy ? "LEGACY(define)" : "native") + " mhhead=" + mh12Explicit + " killMask=" + mh12Kill + " diagPin=" + mh12DiagPin);
#if UNITY_WEBGL
            if (!mh12WebGlExcludedLogged) { mh12WebGlExcludedLogged = true; Debug.Log("[SkiView] mhheads12 WEBGL excluded"); }
#endif
        }

        byte Mh12Policy(int a)
        {
            Mh12ReadArgs();
            return SkiMhHeadCore.Policy(a, SkiR12Defaults.Platform, Mh12LivePreset, SkiR12Defaults.Master, mh12Explicit, mh12Kill, SkiMhHeadCore.BuildForcesLegacy, jumpMode, RosterHeadOn);
        }


        /// <summary>Release-safe hook for Diego's CP1 args reader (Karthik-approved). Pass the raw <c>mhlod_chase</c> value,
        /// or null/empty to clear the override (table default applies). Does not read SkiViewArgs or the environment.
        /// Safe at boot or later; the next ForceLOD uses it. Compiled in release. Does not allocate on the steady path.</summary>
        public void MhHeads12SetChaseOverride(string raw)
        {
            Mh12ReadArgs();
            mh12ChaseHooked = true;
            mh12ChaseOver = SkiMhHeadCore.ParseChaseLod(null, raw);
            if (mh12ChaseHooked) mh12Forced = int.MinValue;
        }

        /// <summary>Body id for the live lineup slot (bind-time only). Roster uses RosterIds; Current/V5 uses the bound GameObject name or the sexed V5 key.</summary>
        string Mh12BodyKey(int idx)
        {
            if (RosterBodyBound && idx >= 0 && idx < RosterIds.Length) return RosterIds[idx];
            var go = SkierV5Active211();
            if (go != null && !string.IsNullOrEmpty(go.name)) return go.name;
            if (idx >= 0 && idx < Athletes.Length) return Athletes[idx].female ? SkiMhHeadCore.BodyV5F : SkiMhHeadCore.BodyV5M;
            return "";
        }
        static string Mh12DisplayName(int idx)
        {
            return idx >= 0 && idx < Athletes.Length && Athletes[idx].name != null ? Athletes[idx].name : "?";
        }
        void Mh12BindLog(string display, string body, int athlete, byte reason)
        {
            Mh12BindLog(display, body, athlete, reason, false, null);
        }

        /// <summary>Call at the END of SetAthlete(idx) (after the hair / vest loop, which disables any non-live "hair" renderer).
        /// Binds by athlete NAME (Holly 1:41 AM CT, LEGACY-HEAD-MAP.md): HANNAH BROOKS -> LINNET, SOFIA -> KESTREL. Always logs one line; never returns silently.
        /// A V5_F body alone is not a unique key (both READY heads declare it).</summary>
        public void MhHeads12OnAthlete(int idx) { if (IsMHSkierPackage) return; MhHeads12OnAthlete_Impl(idx); } void MhHeads12OnAthlete_Impl(int idx) { MhHeads12OnAthleteCore(idx); Mh12BodyWetApply(idx); }   // r2: head + body wet pair, body synced AFTER the head bind (SkiViewGame.MHLook12.cs)
        void MhHeads12OnAthleteCore(int idx)
        {
            Mh12HideCurrent();
            mh12Preset = Mh12LivePreset; mh12Jump = jumpMode;
            string display = Mh12DisplayName(idx);
            string body = Mh12BodyKey(idx);
            if (SkiMhHeadCore.BuildForcesLegacy)
            {
#if UNITY_WEBGL
                if (!mh12WebGlExcludedLogged) { mh12WebGlExcludedLogged = true; Debug.Log("[SkiView] mhheads12 WEBGL excluded"); }
#endif
                Mh12BindLog(display, body, -1, SkiMhHeadCore.BuildLegacy); return;
            }
            bool prov, conflict; string src;
            int lineup = RosterBodyBound ? SkiMhHeadCore.LineupRoster : SkiMhHeadCore.LineupCurrent;
            bool female = idx >= 0 && idx < Athletes.Length && Athletes[idx].female;
            int a = SkiMhHeadCore.ResolveBind(display, body, lineup, idx, female, Mh12BindEnv(), out prov, out src, out conflict);   // r4d: name table, then unique body, then PROVISIONAL V5_F fallback
            if (conflict) { Debug.LogError("[SkiView] " + SkiMhHeadCore.EnvConflictLine(display)); Mh12BindLog(display, body, -1, 0, false, "env-conflict"); return; }
            if (a < 0) { Mh12BindLog(display, body, -1, 0, prov, src); return; }   // reason text is "not in map" (or PROVISIONAL with no slot)
            byte why = Mh12Policy(a);
            if (why == SkiMhHeadCore.OK && rig != null && rig.animator != null) why = Mh12Ensure(a, rig.animator.transform);
            mh12Reason[a] = why;
            if (why != SkiMhHeadCore.OK) { Mh12BindLog(display, body, a, why, prov, src); return; }
            string disagree; if (SkiMhHeadCore.BindManifestDisagree(display, a, mh12Man[a], out disagree)) Debug.LogError("[SkiView] " + SkiMhHeadCore.BindConflictLine(display, a, disagree));   // table wins
            Mh12Show(a);
            Mh12TexCheck(a, mh12Man[a], SkiMhHeadCore.NeedsTex1k(SkiR12Defaults.Platform));   // r4c mhtex: live sharedMaterials after SHOW, including Eye._UseEyeTex
            why = Mh12SV_HeadCheck(a);
            if (why != SkiMhHeadCore.OK) { mh12Reason[a] = why; Mh12HideCurrent(); Mh12BindLog(display, body, a, why, prov, src); return; }
            Mh12BindLog(display, body, a, SkiMhHeadCore.OK, prov, src);
        }
        /// <summary>SKIVIEW_MHHEAD_LINNET=&lt;display&gt; and SKIVIEW_MHHEAD_HANNAH_BROOKS=LINNET style overrides. Skips SKIVIEW_MHHEAD, _OFF, _FORCELOD.</summary>
        static string Mh12BindEnv()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < SkiMhHeadCore.AthleteCount; i++) Mh12BindEnvOne(sb, SkiMhHeadCore.BindEnvPrefix + SkiMhHeadCore.AthleteKey[i]);
            for (int i = 0; i < SkiMhHeadCore.BindName.Length; i++) Mh12BindEnvOne(sb, SkiMhHeadCore.BindEnvPrefix + SkiMhHeadCore.NormalizeBindName(SkiMhHeadCore.BindName[i]));
            return sb.Length == 0 ? null : sb.ToString();
        }
        static void Mh12BindEnvOne(System.Text.StringBuilder sb, string key)
        {
            string v = System.Environment.GetEnvironmentVariable(key); if (string.IsNullOrEmpty(v)) return;
            if (sb.Length > 0) sb.Append(';'); sb.Append(key).Append('=').Append(v);
        }
        void Mh12BindLog(string display, string body, int athlete, byte reason, bool provisional, string source)
        {
            Debug.Log("[SkiView] " + SkiMhHeadCore.BindLogLine(display, body, athlete, reason, provisional, source));
        }

        /// <summary>Spawn once per athlete (allocates; rebuild only). OK or the reason it stays legacy.</summary>
        byte Mh12Ensure(int a, Transform root)
        {
            if (mh12Tried[a]) return mh12Root[a] != null ? SkiMhHeadCore.OK : mh12Reason[a];
            mh12Tried[a] = true;
            string folder = SkiMhHeadCore.HandoffFolder[a];
            if (folder == null || SkiMhHeadCore.PathIsWork(folder) || SkiMhHeadCore.PathIsWork(MH12_RES + folder)) return SkiMhHeadCore.ManifestMissing;
            var ta = Resources.Load<TextAsset>(MH12_RES + folder + "/materials");
            SkiMhHeadCore.Manifest man = null;
            if (ta != null) { try { man = JsonUtility.FromJson<SkiMhHeadCore.Manifest>(ta.text); } catch (System.Exception) { man = null; } }
            string detail; int plat = SkiR12Defaults.Platform;
            byte why = SkiMhHeadCore.ValidateManifest(man, a, plat, out detail);
            if (why != SkiMhHeadCore.OK) { Mh12MissLog(a, ta != null, ta == null ? "materials.json missing" : SkiMhHeadCore.ReasonName[why], ta == null ? "Resources/" + MH12_RES + folder + "/materials (TextAsset)" : detail); return why; }   // r4c: READY head = MANIFEST ERROR (LogError) + visible legacy; no handoff = one quiet line
            if (SkiMhHeadCore.ManifestAthleteFolderMismatch(man, a)) Debug.LogError("[SkiView] mhheads12 MANIFEST ERROR folder=" + folder + " athlete='" + man.athlete + "' (athlete must be the folder key; display name belongs in display_name)");
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            bool tex1k = SkiMhHeadCore.NeedsTex1k(plat);
            var heads = new List<GameObject>(2);
            why = Mh12Spawn(man, man.prefab, folder, root, bones, tex1k, heads); if (why != SkiMhHeadCore.OK) return Mh12Drop(heads, why);
            if (!string.IsNullOrEmpty(man.hair_prefab)) { why = Mh12Spawn(man, man.hair_prefab, folder, root, bones, tex1k, heads); if (why != SkiMhHeadCore.OK) return Mh12Drop(heads, why); }
            why = Mh12Lods(a, heads); if (why != SkiMhHeadCore.OK) return Mh12Drop(heads, why);
            why = Mh12BootCheck(a, man, heads, tex1k); if (why != SkiMhHeadCore.OK) return Mh12Drop(heads, why);   // r4c: boot summary line + every listed role / texture bound, else MANIFEST ERROR + legacy (SkiViewGame.MHBoot12.cs)
            var go = new GameObject("SkiView_MHHead12_" + SkiMhHeadCore.AthleteKey[a]); go.transform.SetParent(root, false);
            for (int i = 0; i < heads.Count; i++) heads[i].transform.SetParent(go.transform, true);
            go.SetActive(false); mh12Root[a] = go; mh12Man[a] = man;
            return SkiMhHeadCore.OK;
        }
        static byte Mh12Drop(List<GameObject> heads, byte why) { for (int i = 0; i < heads.Count; i++) if (heads[i] != null) Destroy(heads[i]); heads.Clear(); return why; }

        static byte Mh12Spawn(SkiMhHeadCore.Manifest man, string prefab, string folder, Transform root, Dictionary<string, Transform> bones, bool tex1k, List<GameObject> outHeads)
        {
            var src = Resources.Load<GameObject>(MH12_RES + folder + "/" + prefab);
            if (src == null) return SkiMhHeadCore.PrefabMissing;
            foreach (var smr in src.GetComponentsInChildren<SkinnedMeshRenderer>(true))   // same mixamorig rig: EVERY skin bone must exist on the skier (else Spawn would freeze the mesh)
            {
                var bn = smr.bones; var names = new string[bn != null ? bn.Length : 0];
                for (int i = 0; i < names.Length; i++) { var b = bn[i]; if (b == null || !bones.ContainsKey(b.name)) { Debug.Log("[SkiView] mhheads12 " + prefab + ": bone " + (b != null ? b.name : "null") + " not on the rig"); return SkiMhHeadCore.RigMismatch; } names[i] = b.name; }
                if (names.Length > 0 && !SkiMhHeadCore.BonesIncludeNeckAndHead(names, names.Length)) { Debug.Log("[SkiView] mhheads12 " + prefab + ": must skin to mixamorig:Neck and mixamorig:Head"); return SkiMhHeadCore.RigMismatch; }
            }
            foreach (var r in src.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) if (m == null || SkiMhHeadCore.RoleOfMaterial(man, m.name) < 0) { Mh12Miss(man.athlete, "role missing", "FBX slot '" + (m != null ? m.name : "null") + "' on " + r.name + " (" + prefab + ") has no role in materials.json"); return SkiMhHeadCore.SlotUnmapped; }
            var built = new Dictionary<string, Material>(); byte fail = SkiMhHeadCore.OK;
            var go = Spawn(MH12_RES + folder + "/" + prefab, root, bones, _ => null);   // Hair125.cs:152 (bones by name, duplicate armature dropped)
            if (go == null) return SkiMhHeadCore.PrefabMissing;
            outHeads.Add(go);
            var fbxLg = go.GetComponent<LODGroup>(); if (fbxLg != null) { fbxLg.SetLODs(System.Array.Empty<LOD>()); fbxLg.enabled = false; Destroy(fbxLg); }   // OspreyMH211.cs:139-140
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var sm = r.sharedMaterials; var nm = new Material[sm.Length];
                for (int i = 0; i < sm.Length; i++)
                {
                    string slot = sm[i] != null ? sm[i].name : null; Material m;
                    if (slot == null) { fail = SkiMhHeadCore.SlotUnmapped; break; }
                    if (!built.TryGetValue(slot, out m)) { m = Mh12BuildMat(man, slot, tex1k); built[slot] = m; }
                    if (m == null) { fail = SkiMhHeadCore.AssetMissing; break; }
                    nm[i] = m;
                }
                if (fail != SkiMhHeadCore.OK) break;
                r.sharedMaterials = nm;
            }
            return fail;
        }

        /// <summary>One runtime material per FBX slot name, named EXACTLY as the slot (the role table and the seams match exact names). Proto copy, then only
        /// the manifest's textures / floats / vectors, each only if the shader has it. Vectors go RAW through SetVector (Holly 8:52 / 9:14 PM CT); colour
        /// tints the manifest does not set (e.g. _N6ScatterTint, held) keep the proto's raw value bit-exact, i.e. the legacy GPU value. Never SetColor.</summary>
        static Material Mh12BuildMat(SkiMhHeadCore.Manifest man, string slot, bool tex1k)
        {
            SkiMhHeadCore.Role r = null;
            for (int i = 0; i < man.roles.Length && r == null; i++) { var x = man.roles[i]; if (x != null && x.materials != null) for (int j = 0; j < x.materials.Length; j++) if (x.materials[j] == slot) { r = x; break; } }
            if (r == null) return null;
            Material proto = !string.IsNullOrEmpty(r.proto) ? Resources.Load<Material>(r.proto) : null;
            Shader sh = proto == null && !string.IsNullOrEmpty(r.shader) ? Shader.Find(r.shader) : null;
            if (proto == null && sh == null) { Mh12Miss(man.athlete, "proto/shader missing", slot + ": proto '" + r.proto + "' / shader '" + r.shader + "' not found"); return null; }
            var m = proto != null ? new Material(proto) : new Material(sh); m.name = slot;
            var tex = tex1k ? r.textures_1k : r.textures;
            if (tex != null) for (int i = 0; i < tex.Length; i++)
            {
                var t = tex[i]; if (t == null || string.IsNullOrEmpty(t.path)) continue;
                var tx = Resources.Load<Texture2D>(t.path); if (tx == null) { Mh12Miss(man.athlete, "texture missing", slot + ": '" + t.path + "' not found under Resources"); return null; }
                if (!m.HasProperty(t.prop)) { Mh12Miss(man.athlete, "texture property missing", slot + ": shader '" + m.shader.name + "' has no " + t.prop + " for '" + t.path + "'"); return null; }   // r4c: a declared texture that cannot bind is a half-bound head
                m.SetTexture(t.prop, tx);
            }
            if (r.floats != null) for (int i = 0; i < r.floats.Length; i++) if (m.HasProperty(r.floats[i].prop)) m.SetFloat(r.floats[i].prop, r.floats[i].value);
            if (r.vectors != null) for (int i = 0; i < r.vectors.Length; i++) { var v = r.vectors[i]; if (m.HasProperty(v.prop)) m.SetVector(v.prop, new Vector4(v.x, v.y, v.z, v.w)); }
            if (SkiMhLook12.KindOf(slot) == SkiMhLook12.Kind.Skin) { Mh12LookSkin(m); SkiMhLook3.SkinR34(m); }   // r3.4: head skin _BaseColor white like the body (SKIVIEW_MHLOOK34=0 = off). r2: pair-gated _N6 (real wet mask R + WET4E, never smoothness) or forced legacy; always runs (Holly's manifest ships _N6Wet=1)
            else if (!Env6nOff("SKIVIEW_MHLOOK12")) m = SkiMhLook3.Apply(m, slot, !Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer, 2000);   // r2: slot render state, eye UV scale + sclera
            // Diego: r12 legacy fallback only when the r2/r3 look path is off (SKIVIEW_MHLOOK12=0).
            else if (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f) { m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest; }
            Mh12PonySwayMat(m, slot, man);   // r12-ponysway: AFTER Look3.Apply (and Diego's legacy alpha-test fallback), on the final instance. Arms _PonySway on Hair_Cards and sets _PonyWeightSrc (manifest float wins; else LINNET/KESTREL default 1, everyone else 0).
            return m;
        }

        /// <summary>Sort renderers by LOD tag, check the measured budget (runtime index counts, not the manifest's word), LOD2 / Cards / Wisps cast no shadows.</summary>
        byte Mh12Lods(int a, List<GameObject> heads)
        {
            var l = new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() }; var tri = new int[3];
            for (int h = 0; h < heads.Count; h++)
                foreach (var r in heads[h].GetComponentsInChildren<Renderer>(true))
                {
                    int lod = SkiMhHeadCore.LodOfName(r.name);
                    if (lod < 0 || !SkiMhHeadCore.NameMatchesRenderer(a, r.name)) { Debug.Log("[SkiView] mhheads12 renderer '" + r.name + "' is not MH_" + SkiMhHeadCore.AthleteKey[a] + "_Head/_Hair_LOD0..2"); return SkiMhHeadCore.LodTag; }
                    l[lod].Add(r); tri[lod] += MeshTris211(r);                                     // OspreyMH211.cs:203-209
                    if (lod == 2 || r.name.Contains("Cards") || r.name.Contains("Wisps")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // OspreyMH211.cs:153,162
                    if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = lod == 0;
                }
            byte b = SkiMhHeadCore.CheckBudget(tri[0], tri[1], tri[2]);
            Debug.Log("[SkiView] mhheads12 " + SkiMhHeadCore.AthleteKey[a] + " tris LOD0 " + tri[0] + " / LOD1 " + tri[1] + " / LOD2 " + tri[2] + " (budget 41590 / 7996 / 3260) -> " + SkiMhHeadCore.ReasonName[b]);
            if (b != SkiMhHeadCore.OK) return b;
            if (l[0].Count == 0 || l[1].Count == 0 || l[2].Count == 0) return SkiMhHeadCore.LodTag;
            mh12Lods[a] = new[] { l[0].ToArray(), l[1].ToArray(), l[2].ToArray() };
            return SkiMhHeadCore.OK;
        }

        void Mh12Show(int a)
        {
            mh12Shown = a; mh12Preset = Mh12LivePreset; mh12Floor = SkiMhHeadCore.LodFloor(SkiR12Defaults.Platform, mh12Preset); mh12Forced = int.MinValue;
            mh12Root[a].SetActive(true);
            for (int k = 0; k < 3; k++) foreach (var r in mh12Lods[a][k]) r.enabled = true;   // all 3 levels stay in the group; ForceLOD(0) must be able to show real LOD0 (Justin 10:05)
            Mh12CollectHide();
            Mh12ApplyRootLods(true);
            Mh12CorneaSplit(a);   // r2: cornea twin for the EyeCatch (SkiViewGame.MHCatch12.cs)
            Mh12Register(a, true);
            Mh12PonySwayBind(a);   // r12-ponysway: find the Head bone once (bind time)
            Debug.Log("[SkiView] mhheads12 " + SkiMhHeadCore.AthleteKey[a] + " SHOW floor=LOD" + mh12Floor + " hide=" + mh12HideN + " (root LODGroup 0.99/0.30/0.01, fade None)");
            SkiMhLook3.LogOnce(SkiMhHeadCore.AthleteKey[a]);   // r3: one `[SkiView] mheyes` proof line (iris / brow textures, keywords, queues)
        }

        void Mh12HideCurrent()
        {
            if (mh12Shown < 0) return;
            int a = mh12Shown; mh12Shown = -1;
            Mh12CatchSet(false);   // r2: light off, cornea slots back
            Mh12ApplyRootLods(false);
            if (mh12Root[a] != null) mh12Root[a].SetActive(false);
            for (int i = 0; i < mh12HideN; i++) if (mh12Hide[i] != null) mh12Hide[i].enabled = true;
            mh12HideN = 0;
            Mh12PonySwayUnbind();   // r12-ponysway: zero the globals, drop the Head ref
            Mh12Register(a, false);
            if (mh12Forced != int.MinValue && rig != null && rig.animator != null) { var lg = rig.animator.GetComponent<LODGroup>(); if (lg != null) { Mh12RestoreLodGroup(lg); if (camMode != CamMode.FaceCloseUp) lg.ForceLOD(-1); } }
            mh12Forced = int.MinValue;
        }

        void Mh12CollectHide()
        {
            mh12HideN = 0; if (rig == null || rig.animator == null) return;
            rig.animator.GetComponentsInChildren(true, mh12R);
            if (mh12Hide.Length < mh12R.Count) mh12Hide = new Renderer[mh12R.Count];
            var names = new string[8];
            for (int i = 0; i < mh12R.Count; i++)
            {
                var r = mh12R[i]; if (r == null || !r.enabled) continue;
                if (mh12Shown >= 0 && mh12Root[mh12Shown] != null && r.transform.IsChildOf(mh12Root[mh12Shown].transform)) continue;
                bool under = (faceMale125 != null && r.transform.IsChildOf(faceMale125.transform)) || (faceFemale125 != null && r.transform.IsChildOf(faceFemale125.transform))
                          || (ponytail125 != null && r.transform.IsChildOf(ponytail125.transform)) || (hair125 != null && r.transform.IsChildOf(hair125.transform));
                r.GetSharedMaterials(mh12M); if (names.Length < mh12M.Count) names = new string[mh12M.Count];
                for (int j = 0; j < mh12M.Count; j++) names[j] = mh12M[j] != null ? mh12M[j].name : null;
                if (!SkiMhHeadCore.HideLegacy(under, names, mh12M.Count)) continue;
                r.enabled = false; mh12Hide[mh12HideN++] = r;
            }
            mh12R.Clear(); mh12M.Clear();
        }

        /// <summary>After the swap: no VISIBLE renderer on the skier may still draw a SV_Head material (test 5c). Rebuild only.</summary>
        byte Mh12SV_HeadCheck(int a)
        {
            if (rig == null || rig.animator == null) return SkiMhHeadCore.OK;
            rig.animator.GetComponentsInChildren(true, mh12R); int bad = 0;
            var names = new string[8];
            for (int i = 0; i < mh12R.Count; i++)
            {
                var r = mh12R[i]; if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                r.GetSharedMaterials(mh12M); if (names.Length < mh12M.Count) names = new string[mh12M.Count];
                for (int j = 0; j < mh12M.Count; j++) names[j] = mh12M[j] != null ? mh12M[j].name : null;
                bad += SkiMhHeadCore.CountSV_Head(names, mh12M.Count);
            }
            mh12R.Clear(); mh12M.Clear();
            return bad == 0 ? SkiMhHeadCore.OK : SkiMhHeadCore.SV_HeadLeft;
        }

        /// <summary>Put the shown head into the skier root LODGroup (OspreyMH211.cs:175-191 pattern) or take it out and restore the saved thresholds.</summary>
        void Mh12ApplyRootLods(bool on)
        {
            var lg = rig != null && rig.animator != null ? rig.animator.GetComponent<LODGroup>() : null; if (lg == null) return;
            Mh12RestoreLodGroup(lg);   // re-enable the group before GetLODs / SetLODs (bypass leaves it disabled)
            var lods = lg.GetLODs(); if (lods == null || lods.Length < 3) return;
            if (on && mh12RootH == null)   // save the LEGACY thresholds once; if OSPREY still shows (its restore runs next frame), take OSPREY's saved legacy copy
                mh12RootH = mhShown211 && rootLodH211 != null ? (float[])rootLodH211.Clone() : new[] { lods[0].screenRelativeTransitionHeight, lods[1].screenRelativeTransitionHeight, lods[2].screenRelativeTransitionHeight };
            int pre = mh12Preset >= 0 ? mh12Preset : Mh12LivePreset;
            if (on)
            {
                if (mh12RootFade == int.MinValue) mh12RootFade = (int)lg.fadeMode;
                SkiMhHeadCore.ResolveLodH(SkiR12Defaults.Platform, pre, mh12H0, mh12H1, mh12H2, mh12HResolved);   // boot / rebuild only (SetLODs allocates)
            }
            else if (mh12RootFade != int.MinValue) lg.fadeMode = (LODFadeMode)mh12RootFade;
            var nl = new LOD[3];
            for (int k = 0; k < 3; k++)
            {
                var L = new List<Renderer>(lods[k].renderers);
                for (int a = 0; a < SkiMhHeadCore.AthleteCount; a++) if (mh12Lods[a] != null) for (int j = 0; j < 3; j++) foreach (var r in mh12Lods[a][j]) L.Remove(r);
                if (on) L.AddRange(mh12Lods[mh12Shown][k]);   // real LOD k meshes (no floor substitution)
                float h = on ? mh12HResolved[k] : (mh12RootH != null ? mh12RootH[k] : lods[k].screenRelativeTransitionHeight);
                nl[k] = new LOD(h, L.ToArray());
            }
            if (on) lg.fadeMode = (LODFadeMode)Mh12FadeMode(nl, SkiR12Defaults.Platform, pre);   // per-shader gated cross-fade on the final group contents (bind / rebuild only)
            lg.SetLODs(nl); lg.RecalculateBounds();
            mh12GrpR = new Renderer[][] { nl[0].renderers, nl[1].renderers, nl[2].renderers };   // rebuild only; used by the maxLOD bypass (zero-alloc per frame)
            if (!on) { Mh12RestoreLodGroup(lg); mh12GrpR = null; }
            mh12Osprey = mhShown211;
        }

        /// <summary>Role table -> tier applier r3 + wet-4e r2 seams (exact names), then re-run the applier on the skier (TIERAPPLIER.md: OnSkierRebuilt).</summary>
        void Mh12Register(int a, bool on)
        {
            if (!on) { SkiTierLookTable.ClearRoleMaterials(); WetnessDriver.ClearRoleMaterials(); SkiTierLookApplier.OnSkierRebuilt(skier); return; }
            int n = 0;
            var names = new List<string>(16); var cls = new List<int>(16); var kinds = new List<byte>(16); var wnames = new List<string>(16);
            foreach (var r in mh12Root[a].GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || names.Contains(m.name) || wnames.Contains(m.name)) continue;
                    int role = Mh12RoleOfRuntime(a, m.name); if (role < 0) continue;
                    if (SkiMhHeadCore.RoleTierClass[role] != SkiMhHeadCore.Tier_None) { names.Add(m.name); cls.Add(SkiMhHeadCore.RoleTierClass[role]); }
                    if (SkiMhHeadCore.RoleWetKind[role] != SkiMhHeadCore.Wet_None) { wnames.Add(m.name); kinds.Add(SkiMhHeadCore.RoleWetKind[role]); }
                    n++;
                }
            SkiTierLookTable.SetRoleMaterials(names.ToArray(), cls.ToArray(), names.Count);
            WetnessDriver.SetRoleMaterials(wnames.ToArray(), kinds.ToArray(), wnames.Count);
            SkiTierLookApplier.OnSkierRebuilt(skier);
            Debug.Log("[SkiView] mhheads12 roles registered: tier " + names.Count + " wet " + wnames.Count + " (of " + n + " role materials)");
        }
        int Mh12RoleOfRuntime(int a, string matName) { return SkiMhHeadCore.RoleOfMaterial(mh12Man[a], matName); }

        /// <summary>PER FRAME (UpdateCamera, after the OSPREY re-assert). Zero allocation on the steady path.</summary>
        void UpdateMhHeads12() { if (IsMHSkierPackage) return; UpdateMhHeads12_Impl(); } void UpdateMhHeads12_Impl()
        {
            if (SkiMhHeadCore.BuildForcesLegacy) return;
            if (!mh12CrewDone && crewBodyDriver12 != null && crewBodySpotter12 != null) MhHeads12BindCrew();
            if (jumpMode != mh12Jump || (mh12Preset >= 0 && Mh12LivePreset != mh12Preset))   // rebuild path only (jump hides MH like OSPREY; a preset change re-gates + re-floors)
            { mh12Jump = jumpMode; mh12Preset = Mh12LivePreset; if (AthleteIdx >= 0) MhHeads12OnAthlete(AthleteIdx); }
            if (mh12Shown < 0) return;
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Heads.Catch");
            Mh12CatchUpdate();   // r2: EyeCatch on at the face cam / hero close chase
            SkiViewGcTrace.End("SkiView.Cam.Mode.Heads.Catch");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Heads.Hide");
            for (int i = 0; i < mh12HideN; i++) { var r = mh12Hide[i]; if (r != null && r.enabled) r.enabled = false; }   // SetHair125 / the OSPREY restore re-enable them
            SkiViewGcTrace.End("SkiView.Cam.Mode.Heads.Hide");
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Heads.Pony");
            Mh12PonySwayTick();   // r12-ponysway: LINNET card ponytail (one spring, skier only, 0 B)
            SkiViewGcTrace.End("SkiView.Cam.Mode.Heads.Pony");
            if (mhShown211 != mh12Osprey) Mh12ApplyRootLods(true);                                                     // OSPREY restore rewrote the root sets (event, not polling)
            if (camMode != mh12Cam) { mh12Cam = camMode; mh12Forced = int.MinValue; }
            // Face cam: UpdateFaceCamera (Athletes.cs:320) does ForceLOD(Max(0, maximumLODLevel)) AFTER our previous hook site,
            // which would hide LOD0 on Phone-M (maxLOD 1) and Phone-L (maxLOD 2). This method must run after UpdateFaceCamera
            // and re-assert HeadForceLod (face = 0; close-chase = ChaseLod table). Unity's own ForceLOD is not engine-clamped
            // (see FORCELOD-MAXLOD-EVIDENCE.md); the clamp that would bite us is Diego's script line.
            SkiViewGcTrace.Begin("SkiView.Cam.Mode.Heads.Lod");
            int code = camMode == CamMode.FaceCloseUp ? SkiMhHeadCore.Cam_Face
                : camMode == CamMode.CloseChase ? (HeroCloseChase6n() ? SkiMhHeadCore.Cam_CloseChaseHero : SkiMhHeadCore.Cam_CloseChase)
                : SkiMhHeadCore.Cam_Other;
            int maxL = QualitySettings.maximumLODLevel;
            int f = SkiMhHeadCore.HeadForceLod(code, SkiR12Defaults.Platform, mh12Preset, mh12Floor, maxL, mh12DiagPin, mh12ChaseOver);
            int eff = SkiMhHeadCore.EffectiveForcedLod(f, maxL);
            if (f != mh12Forced)
            {
                mh12Forced = f;
                var lg = rig != null && rig.animator != null ? rig.animator.GetComponent<LODGroup>() : null;
                if (lg != null) Mh12ApplyForcedLod(lg, f, maxL);
                if (f >= 0)
                {
                    int plat = SkiR12Defaults.Platform, pre = mh12Preset;
                    string platN = plat >= 0 && plat < SkiMhHeadCore.PlatformName.Length ? SkiMhHeadCore.PlatformName[plat] : "?" + plat;
                    string preN = pre >= 0 && pre < SkiMhHeadCore.PresetName.Length ? SkiMhHeadCore.PresetName[pre] : "?" + pre;
                    string shot = code == SkiMhHeadCore.Cam_Face ? "face" : "chase";
                    string who = mh12Shown >= 0 ? SkiMhHeadCore.AthleteKey[mh12Shown] : "?";
                    Debug.Log("[SkiView] " + SkiMhHeadCore.ForceLodLogLine(who, shot, platN + "/" + preN, f, eff, maxL));
                }
            }
            SkiViewGcTrace.End("SkiView.Cam.Mode.Heads.Lod");
        }

        /// <summary>Apply a forced LOD without writing QualitySettings. If the requested level is finer than maximumLODLevel,
        /// disable the LODGroup and enable only that level's cached renderers so Diego's script clamp (and any engine clamp)
        /// cannot raise face-cam 0 or Phone-L close-chase 1. Zero allocation; renderer lists were cached at rebuild.</summary>
        void Mh12ApplyForcedLod(LODGroup lg, int requested, int maximumLODLevel)
        {
            int eff = SkiMhHeadCore.EffectiveForcedLod(requested, maximumLODLevel);
            if (eff < 0) { Mh12RestoreLodGroup(lg); lg.ForceLOD(-1); return; }
            lg.ForceLOD(eff);
            if (SkiMhHeadCore.NeedsLodBypass(eff, maximumLODLevel)) Mh12BypassLodGroup(lg, eff);
            else Mh12RestoreLodGroup(lg);
        }
        void Mh12BypassLodGroup(LODGroup lg, int level)
        {
            if (lg == null || mh12GrpR == null || level < 0 || level > 2) return;
            lg.enabled = false;
            for (int k = 0; k < 3; k++)
            {
                var rs = mh12GrpR[k]; if (rs == null) continue;
                bool on = k == level;
                for (int i = 0; i < rs.Length; i++) if (rs[i] != null && rs[i].enabled != on) rs[i].enabled = on;
            }
            mh12Bypass = true;
        }
        void Mh12RestoreLodGroup(LODGroup lg)
        {
            if (!mh12Bypass) return;
            if (mh12GrpR != null)
                for (int k = 0; k < 3; k++)
                {
                    var rs = mh12GrpR[k]; if (rs == null) continue;
                    for (int i = 0; i < rs.Length; i++) if (rs[i] != null && !rs[i].enabled) rs[i].enabled = true;
                }
            if (lg != null && !lg.enabled) lg.enabled = true;
            mh12Bypass = false;
        }

        // ---- crew (Diego Crew12: driver + spotter seats, mixamorig Hips..Head chain, 32-vert weld ring 0.70 m above the seat, 100 % Neck) ---------------
        [System.NonSerialized] readonly LODGroup[] mh12CrewLg = new LODGroup[2];
        void MhHeads12BindCrew()
        {
            mh12CrewDone = true;
            Mh12BindCrewOne(SkiMhHeadCore.A_DRIVER, crewBodyDriver12, 0);
            Mh12BindCrewOne(SkiMhHeadCore.A_SPOTTER, crewBodySpotter12, 1);
        }
        // Per-shader cross-fade gate. Runs at bind / rebuild only (never per frame). Caches the shader verdicts by shader instance in a small fixed table.
        [System.NonSerialized] Shader[] mh12FadeSh; [System.NonSerialized] bool[] mh12FadeOk; [System.NonSerialized] int mh12FadeShN;
        [System.NonSerialized] readonly List<Material> mh12FadeM = new List<Material>(8);
        static bool Mh12ShaderDeclaresLodFade(Shader s)
        {
            if (s == null) return false;
            var kws = s.keywordSpace.keywords;   // bind / rebuild only; verdict cached per shader instance
            if (kws == null) return false;
            for (int i = 0; i < kws.Length; i++) if (kws[i].name == "LOD_FADE_CROSSFADE") return true;
            return false;
        }
        bool Mh12ShaderDeclares(Shader s)
        {
            if (s == null) return false;
            if (mh12FadeSh == null) { mh12FadeSh = new Shader[16]; mh12FadeOk = new bool[16]; }
            for (int i = 0; i < mh12FadeShN; i++) if (mh12FadeSh[i] == s) return mh12FadeOk[i];
            bool ok = Mh12ShaderDeclaresLodFade(s);
            if (mh12FadeShN < mh12FadeSh.Length) { mh12FadeSh[mh12FadeShN] = s; mh12FadeOk[mh12FadeShN] = ok; mh12FadeShN++; }
            return ok;
        }
        bool Mh12AllDeclare(Renderer[] rs, ref int checkedN)
        {
            if (rs == null) return true;
            bool all = true;
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i]; if (r == null) continue;
                r.GetSharedMaterials(mh12FadeM);
                for (int j = 0; j < mh12FadeM.Count; j++)
                {
                    var m = mh12FadeM[j]; if (m == null) continue;
                    checkedN++;
                    if (!Mh12ShaderDeclares(m.shader)) all = false;
                }
            }
            mh12FadeM.Clear();
            return all;
        }
        int Mh12FadeMode(LOD[] lods, int platform, int preset)
        {
            int n = 0; bool all = true;
            if (lods != null) for (int k = 0; k < lods.Length; k++) all &= Mh12AllDeclare(lods[k].renderers, ref n);
            return Mh12FadeLog(platform, preset, all && n > 0, n);
        }
                int Mh12FadeLog(int platform, int preset, bool all, int n)
        {
            int mode = SkiMhHeadCore.FadeModeForShaders(platform, preset, all);
            Debug.Log("[SkiView] mhheads12 lodfade shaders=" + n + " allDeclare=" + (all ? "1" : "0") + " want=" + (SkiMhHeadCore.FadeWanted(platform, preset) == SkiMhHeadCore.FadeCross ? "CrossFade" : "None") + " mode=" + (mode == SkiMhHeadCore.FadeCross ? "CrossFade" : "None"));
            return mode;
        }

        void Mh12BindCrewOne(int a, SkinnedMeshRenderer body, int slot)
        {
            byte why = Mh12Policy(a);
            if (why == SkiMhHeadCore.OK) why = Mh12Ensure(a, body.transform);   // bones = this seat's CrewBody_* chain (Crew12.cs:47-54); head parents under CrewBody_*
            mh12Reason[a] = why;
            if (why != SkiMhHeadCore.OK) { if (why != SkiMhHeadCore.ManifestMissing || SkiMhHeadCore.HandoffReady[a]) Debug.Log("[SkiView] mhheads12 " + SkiMhHeadCore.AthleteKey[a] + " LEGACY (no crew head): " + SkiMhHeadCore.ReasonName[why]); return; }   // r4c: no handoff = the one quiet line Ensure already logged
            int floor = SkiMhHeadCore.LodFloor(SkiR12Defaults.Platform, Mh12LivePreset);
            mh12Root[a].SetActive(true);
            for (int k = 0; k < 3; k++) foreach (var r in mh12Lods[a][k]) r.enabled = true;
            var lg = body.gameObject.GetComponent<LODGroup>(); if (lg == null) lg = body.gameObject.AddComponent<LODGroup>();
            var nl = new LOD[3]; var hh = new float[3];
            SkiMhHeadCore.ResolveLodH(SkiR12Defaults.Platform, Mh12LivePreset, mh12H0, mh12H1, mh12H2, hh);
            for (int k = 0; k < 3; k++) { var L = new List<Renderer>(mh12Lods[a][k]); if (k < 2) L.Add(body); nl[k] = new LOD(hh[k], L.ToArray()); }
            lg.fadeMode = (LODFadeMode)Mh12FadeMode(nl, SkiR12Defaults.Platform, Mh12LivePreset); lg.SetLODs(nl); lg.RecalculateBounds(); mh12CrewLg[slot] = lg;
            body.enabled = true;   // Crew12.cs:10 "The placeholder renderer is OFF by default; a crew head bind turns it on"
            Debug.Log("[SkiView] mhheads12 " + SkiMhHeadCore.AthleteKey[a] + " crew head bound under " + body.name + " floor=LOD" + floor + " (own LODGroup 0.99/0.30/0.01, auto; wet / tier applier do not scan the boat)");
        }
    }
}
