// Staged drop-in for Wave 1 Low/Med/High URP quality-tier switching.
// Destination (proposed): Assets/SkiView/Scripts/SkiViewQualityTierApplier.cs
// Do not apply until after 6d2n 60 fps/LOD QA. Offline staging only; not compiled here.
//
// Verified touch points (read-only, box /workspace/SkiView @ 73aaba723d90a84f88c7b1e06387077c20ea2bd8
// unless noted):
//   SkiViewQuality presets Low/Med/High and spray/reflection/tree scales
//     (Assets/SkiView/Scripts/SkiViewQuality.cs). Box main has no RenderScale
//     property. A later 6d2m copy at
//     /workspace/skiview-qa/diego/6d2n-work/src-6d2m/Scripts/SkiViewQuality.cs
//     adds RENDER_SCALE {0.85, 0.92, 1.00} and a RenderScale getter, but a
//     search of box SkiView + diego trees found no caller that writes
//     UniversalRenderPipelineAsset.renderScale (gap this applier closes).
//   LakeDetail applies TreeKeep / NearBand and, on phone tier 2, shortens
//     URP shadowDistance and sets shadowCascadeCount (LakeDetail.cs).
//   SkiSpray.Drive multiplies emission rates by SkiViewQuality.Spray
//     (SkiSpray.cs). Spray presence/height/timing are not gated here.
//   QualitySettings has only two levels, "Mobile" (index 0) and "PC"
//     (index 1). WebGL / Android / iPhone default to Mobile
//     (ProjectSettings/QualitySettings.asset). There is no Low/Med/High
//     Unity quality level today.
//   Mobile_RPAsset.asset m_RenderScale: 0.8; PC_RPAsset.asset and
//     UniversalRP.asset m_RenderScale: 1. Additional lights stay Per Pixel
//     (m_AdditionalLightsRenderingMode: 1) — keep them on (6d2m comment:
//     #125 skier rim/fill needs PerPixel light layers).
//
// Owner-set LOD policy (Justin): Mid phone and WebGL start at LOD1; Low
// phone starts at LOD2; LOD2 shadows OFF. QualitySettings.maximumLODLevel
// skips this many finest LODs (Unity docs: 0 = use LOD0, 1 = skip LOD0).
//
// Spray rule (Karthik, owner-set): never cut spray wall height, timing, or
// presence; only particle count and resolution scale.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SkiView
{
    public static class SkiViewQualityTierApplier
    {
        // Proposed render-scale table, used when SkiViewQuality.RenderScale
        // is not present (box main). Values match the 6d2m copy (cited).
        static readonly float[] ProposedRenderScale = { 0.85f, 0.92f, 1.00f };

        // Proposed particle max-count scale (emission rate is already
        // multiplied by SkiViewQuality.Spray: Low 0.4, Med 0.7, High 1.0 —
        // cited SkiViewQuality.cs). This only scales maxParticles.
        static readonly float[] ProposedParticleCapScale = { 0.4f, 0.7f, 1.0f };

        static bool applied;
        static float savedRenderScale = -1f;
        static int savedMaxLod = -1;
        static readonly List<Renderer> lod2ShadowTouched = new List<Renderer>();
        static readonly List<ParticleSystem> particleTouched = new List<ParticleSystem>();
        static readonly List<int> particleSavedMax = new List<int>();

        // Rank #3 LOD/bone only (file-only patch, not applied to the fold-in).
        // Default implements only owner-set LOD starts and the rank #3 rule
        // (Karthik 11:16 PM CT 3 Dec). Does NOT run Apply(), so it never writes URP
        // renderScale or spray particle caps. Does NOT turn SKIVIEW_W1TIERS on.
        // No SKIVIEW_RANK3 OptIn.
        // Caller: SkiViewResolution.Start, after the quality-level branch, so a desktop
        // SetQualityLevel("PC") cannot put a later preset back on FourBones. WebGL no
        // longer takes that branch. Also re-applies on SkiViewQuality.Changed.
        public static void ApplyRank3LodBones()
        {
            var preset = SkiViewQuality.Current;
            bool phone = Application.isMobilePlatform;
            bool webgl = Application.platform == RuntimePlatform.WebGLPlayer;
            SkinWeights bones;
            int maxLod;
            if (webgl)
            {
                // Rank #3 / owner-set: WebGL must not take the PC quality level or 4 bones.
                // Starts at LOD1 (maximumLODLevel 1) even on High.
                bones = SkinWeights.TwoBones;
                maxLod = 1;
            }
            else if (phone)
            {
                bones = SkinWeights.TwoBones; // Mobile quality; do not inherit PC FourBones
                if (preset == SkiViewQuality.Preset.Low) maxLod = 2;       // owner-set: Low phone starts at LOD2
                else if (preset == SkiViewQuality.Preset.High) maxLod = 0;  // owner-set: High phone may use LOD0
                else maxLod = 1;                                           // owner-set: Mid phone starts at LOD1
            }
            else
            {
                // PC, every preset. Owner-set names PC High LOD0. Live PC Low/Med are also
                // FourBones and maximumLODLevel 0 from the PC quality level. Leave that.
                // PROPOSED in RANK3-POLICY.md 9be051b9, NOT the default, do not lock:
                //   if (preset != High) { bones = TwoBones; maxLod = 1; }
                bones = SkinWeights.FourBones;
                maxLod = 0;
            }
            QualitySettings.skinWeights = bones;
            QualitySettings.maximumLODLevel = maxLod;
            if (rank3LodBonesLogged != (int)preset || rank3LodBonesPhone != phone || rank3LodBonesWebgl != webgl)
            {
                rank3LodBonesLogged = (int)preset;
                rank3LodBonesPhone = phone;
                rank3LodBonesWebgl = webgl;
                Debug.Log($"[SkiView] rank3 lod/bones preset={preset} phone={phone} webgl={webgl} skinWeights={QualitySettings.skinWeights} maxLOD={QualitySettings.maximumLODLevel} (W1TIERS not used; renderScale and spray untouched)");
            }
        }
        static int rank3LodBonesLogged = -99;
        static bool rank3LodBonesPhone, rank3LodBonesWebgl;

        // Early apply so ForceLOD clamp and maxLOD are in place before scene Awake.
        // SkiViewResolution.Start still re-applies after SetQualityLevel("PC"), which resets skinWeights.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BootRank3LodBones()
        {
            ApplyRank3LodBones();
            SkiViewQuality.Changed -= ApplyRank3LodBones;
            SkiViewQuality.Changed += ApplyRank3LodBones;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!SkiFoldInSwitches.W1Tiers) { Debug.Log("[SkiView] foldin w1tiers OFF (SKIVIEW_W1TIERS=1 to enable; Mateo: after the 6d2n 60 fps/LOD QA)"); return; }
            Apply();
            SkiViewQuality.Changed -= Apply;
            SkiViewQuality.Changed += Apply;
        }

        public static void Apply()
        {
            var preset = SkiViewQuality.Current;
            int idx = Mathf.Clamp((int)preset, 0, 2);
            bool phone = Application.isMobilePlatform;
            bool webgl = Application.platform == RuntimePlatform.WebGLPlayer;

            ApplyRenderScale(idx);
            ApplyLodPolicy(preset, phone, webgl);
            ApplyLod2ShadowsOff();
            ApplySprayParticleCaps(idx);
            applied = true;
            Debug.Log($"[SkiView] quality-tier apply preset={preset} phone={phone} webgl={webgl} renderScale={CurrentRenderScale(idx):0.00} maxLOD={QualitySettings.maximumLODLevel}");
        }

        static float CurrentRenderScale(int idx)
        {
            // Prefer the 6d2m property when the live script has it.
            var prop = typeof(SkiViewQuality).GetProperty("RenderScale");
            if (prop != null && prop.PropertyType == typeof(float))
                return (float)prop.GetValue(null);
            return ProposedRenderScale[idx];
        }

        static void ApplyRenderScale(int idx)
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;
            if (savedRenderScale < 0f) savedRenderScale = urp.renderScale;
            urp.renderScale = CurrentRenderScale(idx);
        }

        static void ApplyLodPolicy(SkiViewQuality.Preset preset, bool phone, bool webgl)
        {
            if (savedMaxLod < 0) savedMaxLod = QualitySettings.maximumLODLevel;

            // Owner-set (Justin):
            //   Low phone  -> start at LOD2 (skip LOD0 and LOD1) => maximumLODLevel = 2
            //   Mid phone and WebGL -> start at LOD1 => maximumLODLevel = 1
            //   High phone / PC High -> allow LOD0 => maximumLODLevel = 0
            // Med on PC follows Mid (start LOD1) so the Mid table is consistent;
            // High remains 0. This Med-on-PC choice is proposed, not owner-set.
            int maxLod;
            if (preset == SkiViewQuality.Preset.Low && phone) maxLod = 2;
            else if (preset == SkiViewQuality.Preset.Low && webgl) maxLod = 1; // proposed: WebGL Low still starts at LOD1, not LOD2
            else if (preset == SkiViewQuality.Preset.High && !webgl) maxLod = 0;
            else if (preset == SkiViewQuality.Preset.High && webgl) maxLod = 1; // owner-set: WebGL starts at LOD1 even on High
            else maxLod = 1; // Med, or anything else mid-tier
            QualitySettings.maximumLODLevel = maxLod;
        }

        /// <summary>Owner-set: LOD2 (and coarser) renderers do not cast shadows.</summary>
        public static void ApplyLod2ShadowsOff()
        {
            RestoreLod2Shadows();
            var groups = Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < groups.Length; i++)
            {
                var g = groups[i];
                if (g == null) continue;
                var lods = g.GetLODs();
                for (int li = 2; li < lods.Length; li++)
                {
                    var rs = lods[li].renderers;
                    if (rs == null) continue;
                    for (int r = 0; r < rs.Length; r++)
                    {
                        var rend = rs[r];
                        if (rend == null) continue;
                        if (rend.shadowCastingMode == ShadowCastingMode.Off) continue;
                        lod2ShadowTouched.Add(rend);
                        rend.shadowCastingMode = ShadowCastingMode.Off;
                    }
                }
            }
        }

        static void RestoreLod2Shadows()
        {
            // We do not restore previous modes across Apply() because the
            // owner-set rule is "LOD2 shadows OFF" for the session. The list
            // is only used so a later editor test can inspect touched
            // renderers. Re-running Apply will skip already-Off renderers.
            lod2ShadowTouched.Clear();
        }

        /// <summary>Scale particle caps only. Does not disable systems or change
        /// emission direction, lifetime, or the Drive() wall/rooster/foam timing.</summary>
        static void ApplySprayParticleCaps(int idx)
        {
            for (int i = 0; i < particleTouched.Count; i++)
            {
                var ps = particleTouched[i];
                if (ps == null) continue;
                var main = ps.main;
                main.maxParticles = particleSavedMax[i];
            }
            particleTouched.Clear();
            particleSavedMax.Clear();

            float capScale = ProposedParticleCapScale[idx];
            if (capScale >= 0.999f) return;

            var sprays = Object.FindObjectsByType<SkiSpray>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sprays.Length; i++)
            {
                ScalePs(sprays[i].sheet, capScale);
                ScalePs(sprays[i].rooster, capScale);
                ScalePs(sprays[i].foam, capScale);
                ScalePs(sprays[i].legs, capScale);
                ScalePs(sprays[i].mist, capScale);
            }
        }

        static void ScalePs(ParticleSystem ps, float capScale)
        {
            if (ps == null) return;
            var main = ps.main;
            particleTouched.Add(ps);
            particleSavedMax.Add(main.maxParticles);
            main.maxParticles = Mathf.Max(1, Mathf.RoundToInt(main.maxParticles * capScale));
        }

        public static bool Lod2ShadowsOffVerified()
        {
            var groups = Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < groups.Length; i++)
            {
                var g = groups[i];
                if (g == null) continue;
                var lods = g.GetLODs();
                for (int li = 2; li < lods.Length; li++)
                {
                    var rs = lods[li].renderers;
                    if (rs == null) continue;
                    for (int r = 0; r < rs.Length; r++)
                    {
                        if (rs[r] != null && rs[r].shadowCastingMode != ShadowCastingMode.Off)
                            return false;
                    }
                }
            }
            return true;
        }
    }
}
