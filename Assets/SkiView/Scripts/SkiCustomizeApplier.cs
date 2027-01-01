// SOL next-wave #3: SkiCustomizeApplier, non-destructive Ski / Vest / Boat look. STAGED. Compiled only with SKIVIEW_CUSTOMIZE.
// Writes: ONLY per-material-slot MaterialPropertyBlocks (one cached block, GetPropertyBlock first so other writers' values survive) on
//   ski hulls/topsheets/sidewalls (never fins, bindings, boots, plates, spray) and the vest material slots; boat colours go THROUGH BoatPalette
//   (band / accent / accentMetallic + its own Apply), so BoatPalette stays the gelcoat owner and BoatLookWave1's clear coat is untouched.
// Never: shared materials, material instances, keywords, meshes, heads (MetaHuman r12), skin (SkinUnify6d2n), hair, shorts, gloves, rope, SkierSim, SkierRig.
// Stock item on a slot = identity: the slot's block is removed (or, if another writer had a block first, the material's own values are written back).
// Hot path (LateUpdate): int compares + a renderer-count walk every 30 frames. 0 B allocated after the first bind.
#if SKIVIEW_CUSTOMIZE
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    [DefaultExecutionOrder(32000)]   // after WetnessDriver / BoatLookWave1 LateUpdates
    public sealed class SkiCustomizeApplier : MonoBehaviour
    {
        struct Slot
        {
            public Renderer r; public int mi; public byte role;
            public bool hasBase, hasSmooth, hasMetal, masked, foreign, written;
        }
        struct Pal { public BoatPalette p; public Color band, accent; public float accentMetallic; public bool written; }

        public const int MaxSlots = 256, PollFrames = 30;
        static readonly int P_BaseColor = Shader.PropertyToID("_BaseColor"), P_Color = Shader.PropertyToID("_Color"), P_BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int P_Smooth = Shader.PropertyToID("_Smoothness"), P_Metal = Shader.PropertyToID("_Metallic"), P_MaskMap = Shader.PropertyToID("_MetallicGlossMap");

        public SkiViewGame Game;
        public CustomizeCatalog Catalog;
        readonly Slot[] slots = new Slot[MaxSlots]; int n;
        readonly List<Pal> pals = new List<Pal>(4);
        readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        readonly List<Renderer> rbuf = new List<Renderer>(128);
        readonly List<Material> mbuf = new List<Material>(8);
        readonly List<BoatPalette> pbuf = new List<BoatPalette>(4);
        readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        Transform bSkier, bSki, bJumpL, bJumpR, bBoat; int bCount = -1, poll;
        WetnessDriver wet; int wetSeen;
        CustomizeSel shown; bool haveShown;
        public int Binds, Shows, Reasserts, Overflow;   // diagnostics (dev log + box tests)
        public int SlotCount => n;

        public void Configure(SkiViewGame g, CustomizeCatalog cat) { Game = g; Catalog = cat; Rebind(); }

        int RootRendererCount()
        {
            int c = 0;
            if (bSkier != null) { bSkier.GetComponentsInChildren(true, rbuf); c += rbuf.Count; }
            if (bSki != null) { bSki.GetComponentsInChildren(true, rbuf); c += rbuf.Count; }
            if (bJumpL != null) { bJumpL.GetComponentsInChildren(true, rbuf); c += rbuf.Count; }
            if (bJumpR != null) { bJumpR.GetComponentsInChildren(true, rbuf); c += rbuf.Count; }
            if (bBoat != null) { bBoat.GetComponentsInChildren(true, pbuf); c += pbuf.Count << 16; }
            return c;
        }

        void AddRoot(Transform root, bool ski)
        {
            if (root == null) return;
            root.GetComponentsInChildren(true, rbuf);
            for (int k = 0; k < rbuf.Count; k++)
            {
                var r = rbuf[k];
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                r.GetSharedMaterials(mbuf);
                for (int i = 0; i < mbuf.Count; i++)
                {
                    var m = mbuf[i]; if (m == null) continue;
                    byte role = ski ? SkiCustomizeCore.ClassifySki(r.name, m.name) : SkiCustomizeCore.ClassifyVest(m.name);
                    if (role == SkiCustomizeCore.RoleNone) continue;
                    if (n >= MaxSlots) { Overflow++; continue; }
                    r.GetPropertyBlock(mpb, i);
                    slots[n++] = new Slot
                    {
                        r = r, mi = i, role = role, hasBase = m.HasProperty(P_BaseColor) || m.HasProperty(P_Color),
                        hasSmooth = m.HasProperty(P_Smooth), hasMetal = m.HasProperty(P_Metal),
                        masked = m.IsKeywordEnabled("_METALLICSPECGLOSSMAP") || (m.HasProperty(P_MaskMap) && m.GetTexture(P_MaskMap) != null),
                        foreign = !mpb.isEmpty, written = false
                    };
                }
            }
        }

        /// <summary>Re-collect every slot (lake load, skier respawn, gear spawn). Restores nothing: the next Show(force) re-writes.</summary>
        public void Rebind()
        {
            RestoreAll();
            n = 0; pals.Clear();
            if (Game == null) return;
            bSkier = Game.skier; bSki = Game.ski; bJumpL = Game.jumpSkiL; bJumpR = Game.jumpSkiR; bBoat = Game.boat;
            AddRoot(bSkier, false); AddRoot(bSki, true); AddRoot(bJumpL, true); AddRoot(bJumpR, true);
            if (bBoat != null)
            {
                bBoat.GetComponentsInChildren(true, pbuf);
                for (int k = 0; k < pbuf.Count; k++) { var p = pbuf[k]; if (p != null) pals.Add(new Pal { p = p, band = p.band, accent = p.accent, accentMetallic = p.accentMetallic }); }
            }
            wet = FindFirstObjectByType<WetnessDriver>(); wetSeen = wet != null ? wet.Writes + wet.Clears : 0;
            bCount = RootRendererCount(); haveShown = false; Binds++;
        }

        static Color ToColor(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        Texture2D Tex(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!texCache.TryGetValue(key, out var t)) { t = Resources.Load<Texture2D>("SkiViewCustomize/Tex/" + key); texCache[key] = t; }   // selection change only
            return t;
        }

        void WriteSlot(int k, CustomizeItem it)
        {
            ref Slot s = ref slots[k];
            if (s.r == null) return;
            if (it == null || it.IsStock) { RestoreSlot(k); return; }
            bool accent = s.role == SkiCustomizeCore.RoleSkiAccent;
            Color c = ToColor(accent ? it.Accent : it.Primary);
            var tex = accent ? null : Tex(it.TextureKey);
            s.r.GetPropertyBlock(mpb, s.mi);
            if (tex != null) { mpb.SetTexture(P_BaseMap, tex); c = Color.white; }
            mpb.SetColor(P_BaseColor, c); mpb.SetColor(P_Color, c);
            if (s.role != SkiCustomizeCore.RoleVest && !s.masked)   // vest: tint only (6h vest + G125 wet values stay authoritative); masked maps own smooth/metal
            {
                if (s.hasSmooth) mpb.SetFloat(P_Smooth, SkiCustomizeCore.Smoothness(it.Finish));
                if (s.hasMetal) mpb.SetFloat(P_Metal, SkiCustomizeCore.Metallic(it.Finish));
            }
            s.r.SetPropertyBlock(mpb, s.mi); s.written = true;
        }

        void RestoreSlot(int k)
        {
            ref Slot s = ref slots[k];
            if (!s.written || s.r == null) { s.written = false; return; }
            if (!s.foreign) { s.r.SetPropertyBlock(null, s.mi); s.written = false; return; }   // exact legacy (SRP Batcher compatible again)
            s.r.GetSharedMaterials(mbuf);
            var m = s.mi < mbuf.Count ? mbuf[s.mi] : null;
            if (m != null)
            {
                s.r.GetPropertyBlock(mpb, s.mi);
                if (m.HasProperty(P_BaseColor)) mpb.SetColor(P_BaseColor, m.GetColor(P_BaseColor));
                if (m.HasProperty(P_Color)) mpb.SetColor(P_Color, m.GetColor(P_Color));
                if (m.HasProperty(P_BaseMap)) { var t = m.GetTexture(P_BaseMap); if (t != null) mpb.SetTexture(P_BaseMap, t); }
                if (s.hasSmooth) mpb.SetFloat(P_Smooth, m.GetFloat(P_Smooth));
                if (s.hasMetal) mpb.SetFloat(P_Metal, m.GetFloat(P_Metal));
                s.r.SetPropertyBlock(mpb, s.mi);
            }
            s.written = false;
        }

        void WriteBoat(CustomizeItem it)
        {
            for (int k = 0; k < pals.Count; k++)
            {
                var q = pals[k]; if (q.p == null) continue;
                if (it == null || it.IsStock)
                {
                    if (!q.written) continue;
                    q.p.band = q.band; q.p.accent = q.accent; q.p.accentMetallic = q.accentMetallic; q.written = false;
                }
                else
                {
                    q.p.band = ToColor(it.Primary); q.p.accent = ToColor(it.Accent); q.p.accentMetallic = SkiCustomizeCore.AccentMetallic(it.Finish); q.written = true;
                }
                pals[k] = q; q.p.Apply();   // selection change only (BoatPalette.Apply allocates its own block; never per frame)
            }
        }

        /// <summary>Show a selection. Writes only the slots whose item changed unless force.</summary>
        public void Show(CustomizeSel sel, bool force)
        {
            if (Catalog == null) return;
            sel = SkiCustomizeCore.Sanitize(sel, Catalog);
            bool dSki = force || !haveShown || sel.Ski != shown.Ski, dVest = force || !haveShown || sel.Vest != shown.Vest, dBoat = force || !haveShown || sel.Boat != shown.Boat;
            var ski = Catalog.Get(CustomizeSlot.Ski, sel.Ski); var vest = Catalog.Get(CustomizeSlot.Vest, sel.Vest);
            for (int k = 0; k < n; k++)
            {
                bool isVest = slots[k].role == SkiCustomizeCore.RoleVest;
                if (isVest ? dVest : dSki) WriteSlot(k, isVest ? vest : ski);
            }
            if (dBoat) WriteBoat(Catalog.Get(CustomizeSlot.Boat, sel.Boat));
            shown = sel; haveShown = true; Shows++;
        }

        public void RestoreAll()
        {
            for (int k = 0; k < n; k++) RestoreSlot(k);
            WriteBoat(null);
            haveShown = false;
        }

        void LateUpdate()
        {
            if (!haveShown) return;
            // WetnessDriver (SKIVIEW_WET4E, default off) replaces the vest LOD0 block with its own cached one and clears it with null:
            // re-assert the vest tint on the frames it wrote (GetPropertyBlock first, so its wet floats stay).
            if (wet != null)
            {
                int w = wet.Writes + wet.Clears;
                if (w != wetSeen)
                {
                    wetSeen = w; var vest = Catalog.Get(CustomizeSlot.Vest, shown.Vest);
                    if (!vest.IsStock) for (int k = 0; k < n; k++) if (slots[k].role == SkiCustomizeCore.RoleVest) WriteSlot(k, vest);
                    Reasserts++;
                }
            }
            if (++poll < PollFrames) return;
            poll = 0;
            if (Game == null) return;
            if (!SkiViewGame.CuTitleInjected) SkiViewGame.CuInjectTitleButton();   // bounded retry (40 polls), then never again
            bool moved = Game.skier != bSkier || Game.ski != bSki || Game.jumpSkiL != bJumpL || Game.jumpSkiR != bJumpR || Game.boat != bBoat;
            if (moved || RootRendererCount() != bCount) { var s = shown; Rebind(); Show(s, true); }
        }

        void OnDisable() { RestoreAll(); }
    }
}
#endif
