// r2 PROPOSAL (Colin Reid, Sat Dec 5 2026), STAGED AS A FILE ONLY. partial SkiViewGame: the R12DEFAULTS-gated head + body wet-parity PAIR.
// Rules it implements (Justin 12:10 AM CT, Karthik 12:10 AM CT):
//   * _N6 only with a REAL wetness mask (MaskMS.R, painted) driven by WET4E. It never reads smoothness: the _N6WetSel selector is (1,0,0,0) = R (Skin6nOptIn), not the A x 1.4286 default.
//   * The MetaHuman head and every V5 roster body take the same _N6 terms TOGETHER or not at all (SkiMhWet12Core.Decide). WET4E (WetnessDriver Classify KHead / KBody) drives both: it only
//     touches a material whose _N6Wet > 0.5, so opting the body in is what engages it.
//   * R12DEFAULTS=0: SkiMhHeadCore.Policy = MasterOff -> no MetaHuman head is built (Mh12BuildMat never runs), and Mh12BodyWetApply returns before it touches anything: head AND body legacy,
//     zero writes. Pair off with the master on (WET4E off, e.g. phones/WebGL): the head is forced to _N6Wet = 0 (legacy), the body is untouched.
// Body method: per-renderer COPY of the roster body skin material (name preserved so WetnessDriver.BodyM still matches), assigned to the body SMR; the shared SkinV3/V5 material is never
// written. Restore = put the original sharedMaterials back. Bind-time only; no per-frame work, no allocation after the first bind.
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        static int mh12PairState = -1; static byte mh12PairWhy; static Texture2D mh12WetMask;
        [System.NonSerialized] readonly List<SkinnedMeshRenderer> mh12BodyR = new List<SkinnedMeshRenderer>(4);
        [System.NonSerialized] readonly List<Material[]> mh12BodyOrig = new List<Material[]>(4);
        [System.NonSerialized] readonly Dictionary<Material, Material> mh12BodyClone = new Dictionary<Material, Material>();

        /// <summary>The pair decision, evaluated once (master, WET4E, SKIN6N and the env are fixed at boot; SkiR12Defaults injects the WET4E env before the first read).</summary>
        static bool Mh12PairOn()
        {
            if (mh12PairState >= 0) return mh12PairState == 1;
            bool master = SkiR12Defaults.Master, w4 = master && WetnessDriver.Enabled, s6 = master && Skin6nOn;
            mh12WetMask = null;
            if (master && w4 && s6) for (int i = 0; i < SkiMhWet12Core.BodyWetMaskRes.Length && mh12WetMask == null; i++) mh12WetMask = Resources.Load<Texture2D>(SkiMhWet12Core.BodyWetMaskRes[i]);
            mh12PairWhy = SkiMhWet12Core.Decide(master, w4, s6, mh12WetMask != null);
            mh12PairState = mh12PairWhy == SkiMhWet12Core.On ? 1 : 0;
            if (master) Debug.Log("[SkiView] " + SkiMhWet12Core.StateLine(mh12PairWhy, SkiMhWet12Core.BodyScope) + (mh12WetMask != null ? " maskTex=" + mh12WetMask.name : ""));
            return mh12PairState == 1;
        }

        /// <summary>Head skin material (called from Mh12BuildMat for the Skin role, only when the master is on). Same SV_Head prelude as r1, then EITHER the _N6 pair terms OR forced legacy.</summary>
        internal static void Mh12LookSkin(Material m)
        {
            if (m == null) return;
            ApplySkinRedesign125(m, m.HasProperty("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap") : null);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", SKIN125_BODY_SMOOTH);
            if (m.HasProperty("_PoreStrength")) m.SetFloat("_PoreStrength", 0f);
            if (m.HasProperty("_ClipHeadUV")) m.SetFloat("_ClipHeadUV", 0f);
            if (Mh12PairOn())
            {
                Skin6nOptIn(m, true);                                   // _N6WetSel (1,0,0,0) = MaskMS.R, thickness G, cavity B; _N6Wet = 1 so WET4E (KHead) drives it
                if (m.HasProperty("_Wetness")) m.SetFloat("_Wetness", 0f);   // dry until WET4E writes; Skin6nOptIn's static 0.60 baseline would show on a dry plate
            }
            else
            {   // Holly's manifest ships _N6Wet = 1 (the A-channel path Justin rejected): force every _N6 term off = the legacy SV_Head behaviour
                for (int i = 0; i < Mh12N6Off.Length; i++) if (m.HasProperty(Mh12N6Off[i])) m.SetFloat(Mh12N6Off[i], 0f);
            }
        }
        static readonly string[] Mh12N6Off = { "_N6SSS", "_N6Cavity", "_N6Wet", "_N6Detail", "_N6Droplets", "_N6WetLook", "_N6WetView", "_N6DropNrm", "_N6S6" };

        bool Mh12IsOspreyBody(int idx) { return Mh12BodyKey(idx) == "OSPREY" || Mh12DisplayName(idx) == "OSPREY"; }

        /// <summary>Call AFTER MhHeads12OnAthleteCore (so mh12Shown is known and the role registration is current). Restores the previous body, then opts the new one in when the pair is on.</summary>
        void Mh12BodyWetApply(int idx)
        {
            bool changed = Mh12BodyWetRestore();
            if (!SkiR12Defaults.Master) return;                                                       // R12DEFAULTS=0: nothing built, nothing written
            if (!SkiMhWet12Core.BodyShouldOptIn(Mh12PairOn(), SkiMhWet12Core.BodyScope, mh12Shown >= 0, Mh12IsOspreyBody(idx)))
            { if (changed) Mh12WetRebind(); return; }
            int n = 0;
            if (rig != null)
                foreach (var smr in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!SkiMhWet12Core.IsBodyRenderer(smr.name)) continue;
                    var sm = smr.sharedMaterials; Material[] nm = null;
                    for (int i = 0; i < sm.Length; i++)
                    {
                        var m = sm[i]; if (m == null || m.shader == null || !SkiMhWet12Core.IsBodyMaterial(m.name, m.shader.name)) continue;
                        if (m.HasProperty("_N6Wet") && m.GetFloat("_N6Wet") > 0.5f) continue;     // already on an _N6 path (OSPREY Body6n): not ours
                        Material c;
                        if (!mh12BodyClone.TryGetValue(m, out c) || c == null)
                        {
                            c = new Material(m) { name = m.name };                                  // name kept: WetnessDriver.BodyM matches the exact runtime name
                            if (c.HasProperty("_MetallicGlossMap")) c.SetTexture("_MetallicGlossMap", mh12WetMask);   // MaskMS with the painted R wet film
                            // r3.1: the inherited V5 body has _CavityFromR 1 (cavAO pack: R = cavity). WET12 and OSPREY6d2n are _N6 layout (R = wet film, B = cavity).
                            // On the live shader this property does not exist (HasProperty false, no-op; cavity is _N6CavSel = B after Skin6nOptIn). If an older shader still has it, 0 turns the R-cavity term off (occlusion 1), it does not read B.
                            if (c.HasProperty("_CavityFromR") && SkiMhWet12Core.MaskNameIsN6Layout(mh12WetMask != null ? mh12WetMask.name : null)) c.SetFloat("_CavityFromR", 0f);
                            Skin6nOptIn(c, false);
                            if (c.HasProperty("_Wetness")) c.SetFloat("_Wetness", 0f);
                            mh12BodyClone[m] = c;
                        }
                        if (nm == null) nm = (Material[])sm.Clone();
                        nm[i] = c;
                    }
                    if (nm != null) { mh12BodyR.Add(smr); mh12BodyOrig.Add(sm); smr.sharedMaterials = nm; n++; }
                }
            Debug.Log("[SkiView] r12 wetpair body renderers opted in=" + n + " idx=" + idx);
            if (n > 0 || changed) Mh12WetRebind();
        }

        /// <summary>Put the original body materials back. True if anything was restored.</summary>
        bool Mh12BodyWetRestore()
        {
            bool any = false;
            for (int k = 0; k < mh12BodyR.Count; k++)
            {
                var r = mh12BodyR[k]; if (r == null) continue;
                var cur = r.sharedMaterials; var orig = mh12BodyOrig[k]; bool ch = false;
                for (int i = 0; i < cur.Length && i < orig.Length; i++)
                {
                    Material c; if (orig[i] != null && mh12BodyClone.TryGetValue(orig[i], out c) && ReferenceEquals(cur[i], c)) { cur[i] = orig[i]; ch = true; }
                }
                if (ch) { r.sharedMaterials = cur; any = true; }
            }
            mh12BodyR.Clear(); mh12BodyOrig.Clear();
            return any;
        }

        /// <summary>WET4E binds slots at a generation change; the role registration bumps it. Re-register the shown head (or clear) so the body opt-in is seen on the next Tick.</summary>
        void Mh12WetRebind() { if (mh12Shown >= 0) Mh12Register(mh12Shown, true); else WetnessDriver.ClearRoleMaterials(); }
    }
}
