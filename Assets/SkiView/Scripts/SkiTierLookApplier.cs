// STAGED, NOT APPLIED. r12 tier look applier (Sol Park, Fri Dec 4 2026; Karthik ruling 8:28 PM CT): the missing RUNTIME READER for four look features that
// exist only as shader properties today: R4 SSS (_R4SSS*), 4c thickness translucency (_N6Scatter*), 5b eyes (_R5Eye / _R5EYE_ON, Face125 ONLY) and hair
// wet clump (_HairClump). Hair statics (_HairWetDarken / _HairWetSpecExpGain) are fully legacy in r3 (not written).
// r3 (Justin 9:13 PM CT + Holly 9:14 PM CT): R4 and 4c are default OFF on every tier (SkinHold, held until the head/body fix passes Justin's grade);
// hair statics are fully legacy on every tier (HairStaticsPcHM = false; dry idle hair is bit-exact legacy); _HairClump is never written to a material (this file only ARMS
// WetnessCore.HairClumpCap, the wet driver writes cap x hair ramp while wet, LOD0-only); _N6ScatterTint is written RAW with SetVector (SetColor would linear-convert it).
// STAGE-ONLY: r12 is held for the skier heads. Needs WetnessCore.cs (wet-4e r2, pure C#) in the same assembly.
// All numbers, tiers, caps and sources live in SkiTierLookTable.cs; this file is only the Unity glue.
//
//  * Static class, NO MonoBehaviour, NO Update / LateUpdate: it runs at boot, on SkiViewQuality.Changed, on sceneLoaded and when the game calls
//    OnSkierRebuilt(skier) (TIERAPPLIER.md DIEGO-APPLY call sites). Nothing runs per frame.
//  * Materials are found by EXACT name (SkiTierLookTable.ClassOf) under the skier root, shared materials only (never renderer.material, never a
//    MaterialPropertyBlock, so the SRP Batcher is untouched). Only EXISTING properties are written (HasProperty gate); a missing property is skipped and counted.
//  * Every touched value is RECORDED FIRST (float via GetFloat, the colour via GetVector = the raw stored value, the keyword via IsKeywordEnabled) and
//    Apply() starts by writing every recorded original back: flag off, master off, applier disabled or a lower preset = the exact legacy values (bit-exact, no residue).
//  * Never written: _Wetness, _WetAge, _N6Wet, _N6SmoothCap, _Cutoff, _G125Wet*, _N6ThickFloor, _N6ThickSel, _HairClump (wet-4e driver / shader constants, SkiTierLookTable.NeverWritten).
//    The applier sets STATIC values; the wet-4e driver modulates its own properties (a MaterialPropertyBlock, only while wet) on top. No overlap.
//  * Keyword only if the shader declares it (_R5EYE_ON exists only in the keyword variant d2292dc0); the branch variant cd0306a6 has none.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkiView
{
    public static class SkiTierLookApplier
    {
        static readonly int[] Id = BuildIds();
        static int[] BuildIds() { var n = SkiTierLookTable.PropNames; var a = new int[n.Length]; for (int i = 0; i < n.Length; i++) a[i] = Shader.PropertyToID(n[i]); return a; }

        sealed class Rec
        {
            public Material mat; public int n;
            public readonly int[] prop = new int[8]; public readonly byte[] kind = new byte[8];
            public readonly float[] f = new float[8]; public readonly Vector4[] v = new Vector4[8];
            public bool kwWrote, kwOrig; public LocalKeyword kw;
        }

        // ---- state (all static, all small, allocated at boot / first rebuild) --------------------------------------------------------------------------------
        static readonly List<Rec> pool = new List<Rec>(16); static int used;
        static readonly SkiTierLookTable.Plan plan = new SkiTierLookTable.Plan();
        static readonly SkiTierLookTable.Write[] wbuf = new SkiTierLookTable.Write[8];
        static readonly int[] explicitV = { -1, -1, -1, -1, -1 };
        static readonly List<Renderer> rendList = new List<Renderer>(64); static readonly List<Material> matList = new List<Material>(8);
        static Transform root; static bool booted, disabled; static int lastSig = -1, lastMats = -1, lastWrites = -1;
        public static int Mats, Writes, MissingProp, SkippedNoN6, MissingKeyword, KeywordsSet;   // diagnostics of the last Apply()
        public static SkiTierLookTable.Plan LastPlan { get { return plan; } }
        public static bool IsDisabled { get { return disabled; } }

        // ---- boot -----------------------------------------------------------------------------------------------------------------------------------------------
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { WetnessCore.HairClumpCap = 0f; booted = false; disabled = false; root = null; used = 0; pool.Clear(); lastSig = lastMats = lastWrites = -1; SceneManager.sceneLoaded -= OnScene; SkiViewQuality.Changed -= OnQuality; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (booted) return; booted = true;
            SkiTierLookTable.ReadExplicit(System.Environment.GetEnvironmentVariable, a => SkiViewArgs.Has(a) ? SkiViewArgs.Get(a) : null, explicitV);   // once; Apply() never re-reads env
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            SkiViewQuality.Changed -= OnQuality; SkiViewQuality.Changed += OnQuality;
            BindGame();
            Apply();
        }
        static void OnScene(Scene s, LoadSceneMode m) { BindGame(); Apply(); }
        static void OnQuality() { Apply(); }
        static void BindGame()
        {
#if UNITY_6000_0_OR_NEWER
            var g = Object.FindFirstObjectByType<SkiViewGame>();
#else
            var g = Object.FindObjectOfType<SkiViewGame>();
#endif
            if (g != null && g.skier != null) root = g.skier;
        }

        /// <summary>Call after the skier (or its materials) was rebuilt: SetAthlete, the OSPREY hero show / hide, a retarget. Idempotent.</summary>
        public static void OnSkierRebuilt(Transform skierRoot) { if (skierRoot != null) root = skierRoot; Apply(); }

        /// <summary>Turn the applier off for the rest of the session: every recorded original is written back (exact legacy), nothing is written again.</summary>
        public static void Disable() { disabled = true; RestoreAll(); }
        public static void Enable() { disabled = false; Apply(); }
        /// <summary>Write every recorded original back and forget it.</summary>
        public static void RestoreLegacy() { RestoreAll(); }

        // ---- apply ----------------------------------------------------------------------------------------------------------------------------------------------
        public static void Apply()
        {
            RestoreAll();                                    // start from exact legacy every time, so a flag / tier change leaves no residue
            Mats = Writes = MissingProp = SkippedNoN6 = MissingKeyword = KeywordsSet = 0;
            int plat = SkiR12Defaults.Platform, pre = (int)SkiViewQuality.Current;
            SkiTierLookTable.Compute(plan, plat, pre, !disabled && SkiR12Defaults.Master, explicitV);
            WetnessCore.HairClumpCap = plan.ClumpCap;       // ARM the wet driver's clump (0 = off = legacy); never written to a material
            if (plan.Any && root != null) Scan();
            int sig = plan.Signature;
            if (sig != lastSig || Mats != lastMats || Writes != lastWrites)   // log only on a change (steady-state Apply allocates nothing)
            {
                lastSig = sig; lastMats = Mats; lastWrites = Writes;
                Debug.Log("[SkiView] tierlook " + (disabled ? "DISABLED (legacy)" : plan.Master ? "master=on" : "master=OFF (legacy)") + " platform=" + plat + " preset=" + pre
                    + " skinhold=" + (SkiTierLookTable.SkinHold ? 1 : 0) + " r4sss=" + plan.R4 + " trans4c=" + plan.Trans + " eyes5b=" + plan.Eyes + " hairclump=" + plan.Clump + " clumpcap=" + plan.ClumpCap.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " hairstatics=" + (plan.HairStaticsOn ? 1 : 0)
                    + " r4mix=" + plan.R4Mix.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " r4tint=" + plan.R4Tint.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + " darken=" + plan.Darken.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " gain=" + plan.Gain.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + " mats=" + Mats + " writes=" + Writes + " missingProp=" + MissingProp + " skippedNoN6=" + SkippedNoN6 + " missingKeyword=" + MissingKeyword + " keywordsSet=" + KeywordsSet
                    + (root == null ? " (no skier yet: call OnSkierRebuilt)" : ""));
            }
        }

        static void Scan()
        {
            root.GetComponentsInChildren(true, rendList);
            for (int ri = 0; ri < rendList.Count; ri++)
            {
                var r = rendList[ri]; if (r == null) continue;
                r.GetSharedMaterials(matList);
                for (int mi = 0; mi < matList.Count; mi++)
                {
                    var m = matList[mi]; if (m == null) continue;
                    int cls = SkiTierLookTable.ClassOf(m.name); if (cls == SkiTierLookTable.C_None || Seen(m)) continue;
                    int nw = plan.Writes(cls, wbuf); if (nw == 0) continue;
                    WriteMaterial(m, nw);
                }
            }
            rendList.Clear(); matList.Clear();
        }
        static bool Seen(Material m) { for (int i = 0; i < used; i++) if (ReferenceEquals(pool[i].mat, m)) return true; return false; }

        static void WriteMaterial(Material m, int nw)
        {
            if (used == pool.Count) pool.Add(new Rec());
            var rec = pool[used]; rec.n = 0; rec.kwWrote = false;
            bool n6 = m.HasProperty(Id[SkiTierLookTable.P_N6SSS]) && m.GetFloat(Id[SkiTierLookTable.P_N6SSS]) > 0.5f;   // 4c values only on the N6 path (otherwise they are inert and SkinUnify would not treat the skin as N6)
            for (int k = 0; k < nw; k++)
            {
                var w = wbuf[k];
                if (w.Kind == SkiTierLookTable.KKeyword)
                {
                    LocalKeyword kw;
                    if (!FindKeyword(m, SkiTierLookTable.KeywordNames[w.Prop], out kw)) { MissingKeyword++; continue; }
                    rec.kw = kw; rec.kwOrig = m.IsKeywordEnabled(kw); m.SetKeyword(kw, w.X > 0.5f); rec.kwWrote = true; KeywordsSet++;
                    continue;
                }
                int id = Id[w.Prop];
                if (!m.HasProperty(id)) { MissingProp++; continue; }
                if (w.NeedsN6 && !n6) { SkippedNoN6++; continue; }
                int j = rec.n++;
                rec.prop[j] = id; rec.kind[j] = w.Kind;
                if (w.Kind == SkiTierLookTable.KFloat) { rec.f[j] = m.GetFloat(id); m.SetFloat(id, w.X); }
                else { Vector4 o = m.GetVector(id); rec.v[j] = o; m.SetVector(id, new Vector4(w.X, w.Y, w.Z, o.w)); }   // RAW value (what the shader sees), via SetVector, NOT SetColor (sRGB->linear in a Linear project; Holly 8:52 PM CT); alpha kept; snapshot = GetVector = raw
                Writes++;
            }
            if (rec.n > 0 || rec.kwWrote) { rec.mat = m; used++; Mats++; }
        }

        static bool FindKeyword(Material m, string name, out LocalKeyword kw)
        {
            kw = default(LocalKeyword);
            var sh = m.shader; if (sh == null) return false;
            var arr = sh.keywordSpace.keywords;
            for (int i = 0; i < arr.Length; i++) if (arr[i].name == name) { kw = arr[i]; return true; }
            return false;
        }

        static void RestoreAll()
        {
            WetnessCore.HairClumpCap = 0f;   // Apply() re-arms it from the new plan
            for (int i = 0; i < used; i++)
            {
                var r = pool[i]; var m = r.mat;
                if (m != null)
                {
                    for (int j = 0; j < r.n; j++) { if (r.kind[j] == SkiTierLookTable.KFloat) m.SetFloat(r.prop[j], r.f[j]); else m.SetVector(r.prop[j], r.v[j]); }
                    if (r.kwWrote) m.SetKeyword(r.kw, r.kwOrig);
                }
                r.mat = null; r.n = 0; r.kwWrote = false;
            }
            used = 0;
        }

        /// <summary>Box tests only.</summary>
        public static void ResetForTests(Transform skierRoot, int[] explicitOverrides)
        {
            RestoreAll(); disabled = false; root = skierRoot; lastSig = lastMats = lastWrites = -1;
            for (int i = 0; i < explicitV.Length; i++) explicitV[i] = explicitOverrides != null ? explicitOverrides[i] : -1;
        }
    }
}
