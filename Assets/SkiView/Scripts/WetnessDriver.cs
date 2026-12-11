// SOL wet-4e (Justin ranked list 4e): WetnessDriver, an OBSERVE-ONLY consumer of SkiViewEvents API v2 (events-v2).
// STAGED, NOT APPLIED. Default OFF: env SKIVIEW_WET4E must be "1" (name accepted by Karthik 7:09 PM CT; unset/anything else = this file does nothing
// at all: no component, no subscription, no material or renderer touched = bit-exact legacy).
// It reads Fall and HandleRelease (Land / WakePop only if their level is raised; Trick WakePop never) with its own cursor, runs WetnessCore
// and writes ONLY existing shader properties, ONLY through a cached MaterialPropertyBlock per renderer material slot, ONLY on exact LOD0
// renderer + material names from the w123 FBX / runtime C# (no prefab YAML on the box; see WET-HOOK.md), ONLY while a pulse is active
// (the block is removed when that slot's envelope reaches 0, so a dry skier is the exact legacy material, SRP Batcher included).
// Property names are the ones Holly (HumanSkin/AnisoHair) and Nora (Gear125WetLit, H3 f9e6d302) define. Never written: _Cutoff,
// _HairWetDarken, _HairWetSpecExpGain, _G125WetMaskMode, _G125WetPorous, _BaseColor, _BaseMap, any albedo or tint, keywords, shared materials.
// Hair: _Wetness (H 91d6aac4: darken/gain are static per-tier, already multiplied by _Wetness) and, r2 (Justin 8:52 PM CT), _HairClump = WetnessCore.HairClumpCap x
// the hair ramp (0 when dry; rises with the Fall / HandleRelease pulse; the same 20 s curve as the hair wetness). The cap is 0 unless the r12 tier applier armed it
// (PC High / Med), and then no _HairClump is written at all (legacy). The shared material's _HairClump stays 0. Gloves: not written (H3 mode 1 does not
// gate smoothness by G; Justin: skip the glove smooth write if it cannot be confined to the palm). No allocation after Bind.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    public sealed class WetnessDriver : MonoBehaviour
    {
        // ---- toggle (default OFF). Name SKIVIEW_WET4E accepted by Karthik 7:09 PM CT. ---------------------------------------------
        static int on = -1;
        public static bool Enabled
        {
            get
            {
                if (on < 0) { on = SkiR12Defaults.Resolve(SkiR12Defaults.WET4E); if (on < 0) on = System.Environment.GetEnvironmentVariable("SKIVIEW_WET4E") == "1" ? 1 : 0; }   // SOL r12-defaults; -1 = legacy
                return on == 1;
            }
        }
        /// <summary>Test hook only (box tests); the game never calls it.</summary>
        public static void ForceEnabledForTest(bool v) { on = v ? 1 : 0; }

        // ---- property ids (Holly / Nora names, cached once) -------------------------------------------------------------------------
        static readonly int P_Wetness = Shader.PropertyToID("_Wetness");                 // HumanSkin + AnisoHair (existing)
        static readonly int P_WetAge = Shader.PropertyToID("_WetAge");                   // HumanSkin (existing, v4e)
        static readonly int P_N6Wet = Shader.PropertyToID("_N6Wet");                     // HumanSkin opt-in (Holly 2.4: only touch when > 0.5)
        static readonly int P_N6SmoothCap = Shader.PropertyToID("_N6SmoothCap");         // HumanSkin gloss cap (only ever lowered to 0.93)
        static readonly int P_Cutoff = Shader.PropertyToID("_Cutoff");                   // hair cutoff: READ ONLY (diagnostic), never written
        static readonly int P_HairClump = Shader.PropertyToID("_HairClump");             // AnisoHair r5 clump (Holly 8295761a l.19): written ONLY while wet, ONLY when WetnessCore.HairClumpCap > 0
        static readonly int P_GearAmount = Shader.PropertyToID("_G125WetAmount");        // Nora H3
        static readonly int P_GearDarken = Shader.PropertyToID("_G125WetPorousDarken");  // Nora H3
        static readonly int P_GearSmooth = Shader.PropertyToID("_G125WetSmoothTarget");  // Nora H3
        // Intentionally absent as SetFloat ids: _HairWetDarken, _HairWetSpecExpGain (static per-tier; driving them would double-count),
        // _G125WetMaskMode, _G125WetPorous (static on the H3 clone / material).

        const byte KHead = 1, KBody = 2, KHair = 3, KVest = 4, KShorts = 5;
        // ---- r12-mhheads ROLE SEAM (Sol, Dec 4 2026; Holly 9:25 PM CT item 3) --------------------------------------------------------------------------
        // SkiMhHeads12 registers the exact material names of a swapped MetaHuman head by role (skin -> the head kind, hair -> the hair kind) at boot /
        // SetAthlete; the driver re-binds on the next Tick (generation counter, one int compare per frame). Same shader and property gates as the
        // OSPREY head / hair rows, LOD0 renderers only (IsLodAbove0), so _HairClump stays LOD0-only. Empty = r2 behaviour exactly.
        public const byte RoleSkin = KHead, RoleHair = KHair;
        static string[] roleMat = new string[0]; static byte[] roleKind = new byte[0]; static int roleN, roleGen;
        public static int RoleMaterialCount { get { return roleN; } }
        public static void SetRoleMaterials(string[] names, byte[] kinds, int count)
        {
            if (roleMat.Length < count) { roleMat = new string[count]; roleKind = new byte[count]; }
            roleN = 0;
            for (int i = 0; i < count; i++)
            {
                string n = names[i]; byte k = kinds[i];
                if (string.IsNullOrEmpty(n) || (k != KHead && k != KHair) || NameIn(n, HeadM) || NameIn(n, BodyM) || NameIn(n, HairM)) continue;
                roleMat[roleN] = n; roleKind[roleN] = k; roleN++;
            }
            roleGen++;
        }
        public static void ClearRoleMaterials() { roleN = 0; roleGen++; }
        int boundGen;
        // Exact LOD0 renderer names (FBX node names) and exact runtime material names. See WET-HOOK.md for file:line sources.
        static readonly string[] HeadR = { "SkiView_HeadMH_OSPREY_LOD0" };
        static readonly string[] HeadM = { "M_OSPREY_Skin" };
        static readonly string[] BodyR = { "INTERNAL_ONLY_125_Body_LOD0" };
        static readonly string[] BodyM = { "INTERNAL_ONLY_mat_skierBase_Skin_v5_2k", "INTERNAL_ONLY_mat_skierBase_Skin_v5_1k", "INTERNAL_ONLY_mat_skierBase_Skin_v5_F_2k", "INTERNAL_ONLY_mat_skierBase_Skin_v5_F_1k" };
        static readonly string[] HairR = { "SkiView_HairCards_LOD0", "SkiView_HairCap_LOD0", "SkiView_HairWisps_LOD0" };
        static readonly string[] HairM = { "M_OSPREY_HairCards_Aniso6n", "M_OSPREY_HairCap_Aniso6n", "M_OSPREY_HairCap" };
        static readonly string[] VestR = { "INTERNAL_ONLY_125_Gear_Vest_LOD0", "INTERNAL_ONLY_125_Gear_Vest_LOD0.001_lean" };
        static readonly string[] VestM = { "M_125_Vest", "M_125_Vest_G125Wet" };
        static readonly string[] ShortsR = { "INTERNAL_ONLY_125_Gear_Shorts_LOD0", "INTERNAL_ONLY_125_Gear_Shorts_LOD0.001" };
        static readonly string[] ShortsM = { "M_125_Shorts", "M_125_Shorts_G125Wet" };
        static readonly string[] GloveR = { "INTERNAL_ONLY_125_Gear_Gloves_LOD0", "INTERNAL_ONLY_125_Gear_Gloves_LOD0.001" };
        static readonly string[] GloveM = { "M_125_Gloves", "M_125_Gloves_G125Wet" };

        struct Slot
        {
            public Renderer r; public int mi; public byte kind; public Material mat; public MaterialPropertyBlock mpb;
            public bool hasCap; public bool applied; public bool hasClump, clump;
        }

        // ---- state ------------------------------------------------------------------------------------------------------------------
        public readonly WetnessCore Core = new WetnessCore();
        public Transform Root;                      // SkiViewGame.skier (public Transform, fold-in tree SkiViewGame.cs:48)
        Transform boundRoot; Slot[] slots = new Slot[0]; int nSlots;
        readonly List<Renderer> rendList = new List<Renderer>(64); readonly List<Material> matList = new List<Material>(8);
        int cursor = -1, dropped;
        public int Bound, Conflicts, CutoffMismatch, GlovesSkipped, DroppedEvents, Writes, Clears;
        public int SlotCount { get { return nSlots; } }
        SkiViewGame game;

        static bool NameIn(string n, string[] list)
        {
            if (n == null) return false;
            for (int i = 0; i < list.Length; i++) if (n == list[i]) return true;
            return false;
        }
        static bool IsLodAbove0(string n)
        {
            return n.IndexOf("LOD1", System.StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("LOD2", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ---- boot (only when the toggle is on) --------------------------------------------------------------------------------------
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Enabled) return;                   // OFF: nothing subscribed, nothing attached
            SceneManager.sceneLoaded += OnScene;
            Attach();
        }
        static void OnScene(Scene s, LoadSceneMode m) { Attach(); }
        static void Attach()
        {
#if UNITY_6000_0_OR_NEWER
            var g = Object.FindFirstObjectByType<SkiViewGame>();
#else
            var g = Object.FindObjectOfType<SkiViewGame>();
#endif
            if (g == null || g.GetComponent<WetnessDriver>() != null) return;
            var d = g.gameObject.AddComponent<WetnessDriver>();
            d.hideFlags = HideFlags.DontSave; d.game = g;
            Debug.Log("[SkiView] wet4e (observe-only wetness driver, LOD0) ON (SKIVIEW_WET4E=1)");
        }

        void LateUpdate()
        {
            if (!Enabled) return;
            Root = game != null ? game.skier : null;
            Tick(Time.deltaTime);
        }

        /// <summary>One frame: bind if the skier changed, drain events, step the envelope, write/clear the blocks. Zero allocation after Bind.</summary>
        public void Tick(float dt)
        {
            if (Root == null) { if (boundRoot != null) { Unbind(); } return; }
            if (!ReferenceEquals(Root, boundRoot) || boundGen != roleGen) Bind(Root);   // r12-mhheads: a role change re-binds once
            if (dt < 0f) dt = 0f; else if (dt > 0.1f) dt = 0.1f;
            Drain();
            Core.Step(dt);
            float eS = Core.Skin01, eH = Core.Hair01, eG = Core.Gear01, evAge = Core.EventAge, dryAge = Core.DryAge;
            for (int i = 0; i < nSlots; i++)
            {
                if (slots[i].r == null || slots[i].mat == null) continue;
                byte k = slots[i].kind;
                float e = k == KHair ? eH : (k >= KVest ? eG : eS);
                if (e > 0f) Apply(i, k, e, evAge, dryAge); else if (slots[i].applied) Clear(i);
            }
        }

        void Drain()
        {
            if (cursor < 0) cursor = SkiViewEvents.Head;   // start at "now": no replay of old falls
            SkiViewEvent e;
            while (SkiViewEvents.TryRead(ref cursor, out e, ref dropped))
            {
                float lv = 0f;
                if (e.Kind == SkiViewEventKind.Fall) lv = WetnessCore.LevelFall;
                else if (e.Kind == SkiViewEventKind.HandleRelease) lv = WetnessCore.LevelHandleRelease;
                else if (e.Kind == SkiViewEventKind.Land) lv = WetnessCore.LevelLand;
                else if (e.Kind == SkiViewEventKind.WakePop && e.Src == SkiViewEventSrc.Sim) lv = WetnessCore.LevelWakePop;
                if (lv > 0f) Core.Pulse(lv);
            }
            if (dropped != 0) { DroppedEvents += dropped; dropped = 0; }
        }

        void Unbind() { ClearAll(); nSlots = 0; boundRoot = null; }

        /// <summary>Allocates (arrays, MPBs) - runs only when the skier root changes, never per frame.</summary>
        void Bind(Transform root)
        {
            ClearAll(); nSlots = 0; boundRoot = root; boundGen = roleGen; Bound = 0; Conflicts = 0; CutoffMismatch = 0; GlovesSkipped = 0;
            rendList.Clear(); root.GetComponentsInChildren<Renderer>(true, rendList);
            int cap = 0; for (int i = 0; i < rendList.Count; i++) cap += 4;
            if (slots.Length < cap) slots = new Slot[cap];
            for (int i = 0; i < rendList.Count; i++)
            {
                var r = rendList[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (IsLodAbove0(r.name)) continue;                          // LOD0 film only (belt: allowlists also exclude LOD1/LOD2 names)
                matList.Clear(); r.GetSharedMaterials(matList);
                for (int j = 0; j < matList.Count; j++)
                {
                    var m = matList[j]; if (m == null || m.shader == null) continue;
                    byte kind = Classify(m, r.name);
                    if (kind == 0) continue;
                    if (r.HasPropertyBlock()) { Conflicts++; continue; }
                    if (nSlots >= slots.Length) { System.Array.Resize(ref slots, slots.Length * 2); }
                    slots[nSlots] = new Slot
                    {
                        r = r, mi = j, kind = kind, mat = m, mpb = new MaterialPropertyBlock(),
                        hasCap = m.HasProperty(P_N6SmoothCap), hasClump = kind == KHair && m.HasProperty(P_HairClump)
                    };
                    if (kind == KHair && m.HasProperty(P_Cutoff) && Mathf.Abs(m.GetFloat(P_Cutoff) - WetCaps.HairCutoff) > 0.001f) CutoffMismatch++;
                    nSlots++; Bound++;
                }
            }
        }

        byte Classify(Material m, string rn)
        {
            string sn = m.shader.name;
            string mn = m.name;
            if (NameIn(rn, HeadR) && NameIn(mn, HeadM) && sn == "SkiView/HumanSkin")
            {
                if (!m.HasProperty(P_WetAge) || !m.HasProperty(P_N6Wet) || m.GetFloat(P_N6Wet) <= 0.5f) return 0;
                return KHead;
            }
            if (NameIn(rn, BodyR) && NameIn(mn, BodyM) && sn == "SkiView/HumanSkin")
            {
                if (!m.HasProperty(P_WetAge) || !m.HasProperty(P_N6Wet) || m.GetFloat(P_N6Wet) <= 0.5f) return 0;
                return KBody;
            }
            if (NameIn(rn, HairR) && NameIn(mn, HairM) && sn == "SkiView/AnisoHair")
                return m.HasProperty(P_Wetness) ? KHair : (byte)0;
            if (sn == "SkiView/Gear125WetLit" && m.HasProperty(P_GearAmount))
            {
                if (NameIn(rn, VestR) && NameIn(mn, VestM)) return KVest;
                if (NameIn(rn, ShortsR) && NameIn(mn, ShortsM)) return KShorts;
                if (NameIn(rn, GloveR) && NameIn(mn, GloveM)) { GlovesSkipped++; return 0; }   // recognized, not written (palm-only smooth not possible)
            }
            for (int i = 0; i < roleN; i++)   // r12-mhheads role seam: same gates as the OSPREY head / hair rows above
            {
                if (mn != roleMat[i]) continue;
                if (roleKind[i] == KHead && sn == "SkiView/HumanSkin")
                    return m.HasProperty(P_WetAge) && m.HasProperty(P_N6Wet) && m.GetFloat(P_N6Wet) > 0.5f ? KHead : (byte)0;
                if (roleKind[i] == KHair && sn == "SkiView/AnisoHair") return m.HasProperty(P_Wetness) ? KHair : (byte)0;
                return 0;
            }
            return 0;
        }

        void Apply(int i, byte k, float e, float evAge, float dryAge)
        {
            var mpb = slots[i].mpb; var m = slots[i].mat;
            switch (k)
            {
                case KHead:
                    mpb.SetFloat(P_Wetness, WetnessCore.SkinWetness(m.GetFloat(P_Wetness), e));
                    mpb.SetFloat(P_WetAge, WetnessCore.WetAgeValue(evAge, dryAge, m.GetFloat(P_WetAge), true));
                    SkinCap(i, mpb, m);
                    break;
                case KBody:   // H: write _Wetness and _WetAge on head + body; the shader fades the body via _N6S6 using this age
                    mpb.SetFloat(P_Wetness, WetnessCore.SkinWetness(m.GetFloat(P_Wetness), e));
                    mpb.SetFloat(P_WetAge, WetnessCore.WetAgeValue(evAge, dryAge, m.GetFloat(P_WetAge), true));
                    SkinCap(i, mpb, m);
                    break;
                case KHair:   // _Wetness (+ _HairClump when armed); do not write _HairWetDarken / _HairWetSpecExpGain (double-count)
                    mpb.SetFloat(P_Wetness, WetnessCore.HairWetness(m.GetFloat(P_Wetness), e, evAge));
                    if (slots[i].hasClump)
                    {
                        float cap = WetnessCore.HairClumpCap;
                        if (cap > 0f) { mpb.SetFloat(P_HairClump, WetnessCore.HairClumpValue(cap, e, evAge)); slots[i].clump = true; }
                        else if (slots[i].clump) { mpb.SetFloat(P_HairClump, m.GetFloat(P_HairClump)); slots[i].clump = false; }   // cap dropped mid-wet: write the material's own (legacy) value back once
                    }
                    break;
                case KVest:
                    mpb.SetFloat(P_GearAmount, WetnessCore.GearAmount(e));
                    mpb.SetFloat(P_GearDarken, WetnessCore.VestDarken);
                    mpb.SetFloat(P_GearSmooth, WetnessCore.VestSmoothValue(WetnessCore.VestSmooth));
                    break;
                default:      // shorts (gloves are never a slot)
                    mpb.SetFloat(P_GearAmount, WetnessCore.GearAmount(e));
                    mpb.SetFloat(P_GearDarken, WetnessCore.ShortsDarkenValue(WetnessCore.ShortsDarken));
                    mpb.SetFloat(P_GearSmooth, WetnessCore.ShortsSmoothValue(WetnessCore.ShortsSmooth));
                    break;
            }
            slots[i].r.SetPropertyBlock(mpb, slots[i].mi); slots[i].applied = true; Writes++;
        }

        void SkinCap(int i, MaterialPropertyBlock mpb, Material m)
        {
            if (!slots[i].hasCap) return;
            float c0 = m.GetFloat(P_N6SmoothCap);
            if (c0 > WetCaps.SkinGlossMax) mpb.SetFloat(P_N6SmoothCap, WetnessCore.SkinGlossCap(c0));
        }

        void Clear(int i)
        {
            slots[i].r.SetPropertyBlock(null, slots[i].mi); slots[i].applied = false; Clears++;
        }

        void ClearAll()
        {
            for (int i = 0; i < nSlots; i++) if (slots[i].applied && slots[i].r != null) { slots[i].r.SetPropertyBlock(null, slots[i].mi); slots[i].applied = false; Clears++; }
        }

        void OnDisable() { ClearAll(); }
    }
}
