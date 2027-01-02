using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// Tournament slalom &amp; jump water spray off the ski (world-space particles, URP Soft Particles):
    ///   - sheet:   tall sunlit carving spray wall thrown out and up off the engaged rail (Charlie Ross / Joel Poland / Chris Parrish fan)
    ///   - rooster: crisp tail jet off the fin/tail of the ski at speed
    ///   - foam:    water-plane whitewater trail clinging to the cut
    ///   - legs:    boot/ankle spray around the bindings
    ///   - mist:    fine sunlit mist hanging off the upper edge of the spray wall
    /// Preserves exact serialized field layout for 10-lake baked scene compatibility while upgrading live particle modules on first Drive().
    /// </summary>
    [DefaultExecutionOrder(32100)]   // after Drive / cut / boat / camera writers; last spray clamp before render
    public class SkiSpray : MonoBehaviour
    {
        /// <summary>Hard mobile caps. Baked lake scenes still serialize sheetCap125=2400 / wallCap125=2000 and
        /// m_MaxParticleSize=2; ApplyQualityCaps125 used to write those highs back after the earlier Min() clamp.</summary>
        public const int SkierSprayParticleCap = 950;
        public const int SceneSprayParticleCap = 1900;
        public const int SpraySystemCap = 10;
        public const float SpraySizeCap = 0.475f;
        public ParticleSystem sheet, rooster, foam, legs;
        public ParticleSystem mist;
        public float turnBoost = 1f;
        public float tailZ = 0.05f, sheetZ = 0.55f, bootsZ = 0.85f;   // 0 = tail, 1 = tip along a 1.70 m ski
        float cleanBuoyPulseT;
        float maxEdgeSurge01;

        /// <summary>Wave 2 diegetic beat: brief +18% spray crest snap on clean buoy clearance.</summary>
        public void PulseCleanBuoy() { cleanBuoyPulseT = 0.14f; }

        /// <summary>Wave 2 diegetic beat: smooth 0..1 peak edge-load spray wall surge (sheet only; the #125 TURNWALL emitter is untouched).</summary>
        public void SetMaxEdgeLoad(float load01) { maxEdgeSurge01 = Mathf.Clamp01(load01); }

        [System.NonSerialized] bool proTuned;

        // ---- #125 TURNWALL (Scott, Nov 10 2026: "there needs to be a large wall of water when the skier turns the buoy"; 5:14 AM: "every line
        // length should have a wall of water when the skier goes around the buoy"). Spec: ray/turnwall-20261110/SPRAY-WALL-SPEC.md.
        // Per rope index 0..8 = 15/22/28/32/35/38/39.5/41/43 off. Times are seconds after the ball (rig.ballTau = 0; negative = before it).
        // Heights are the wall top above the water (m) at 34 mph. M = measured on footage, I = interpolated (see the spec, section 3).
        //                                            15M    22M    28I    32M    35M    38I    39.5I  41M    43M
        public static float[] WallStart125 = {  -0.70f, -0.30f, -0.09f, 0.05f, 0.00f, -0.02f, -0.03f, -0.04f, -0.04f };   // 43: start = 41 (ball not visible)
        public static float[] WallPeak125  = {   0.20f,  0.27f,  0.26f, 0.25f, 0.18f,  0.18f,  0.17f,  0.17f,  0.20f };
        public static float[] WallStop125  = {   0.50f,  0.72f,  0.60f, 0.52f, 0.38f,  0.37f,  0.36f,  0.36f,  0.40f };   // emission stops (sheet detaches)
        // TURNWALL-C: heights rebased to 34 mph from each clip's own speed, H34 = H_measured x (34 / v_clip)^2, so the speed scale below
        // gives back the measured height at the measured speed (turnwall used the raw values as 34 mph values: 22/28/43 OFF were filmed at
        // 36 mph and came out 12 % too tall at 36). 15: 3.06 m @32.3; 22: >=3.2 @36; 28: 2.89 @36; 32: >=2.31 @34; 35: 2.04 @34 (women's
        // 55 km/h, assumed); 41: 2.07 @36 (men's 58 km/h, assumed); 43: 2.47 @36. 32 = its measured lower bound; 38/39.5 interpolated 35<->41.
        public static float[] WallH125     = {   3.39f,  2.85f,  2.58f, 2.31f, 2.04f,  1.95f,  1.90f,  1.85f,  2.20f };
        /// <summary>TURNWALL-C: the wall height stays inside the measured footage band (2.0-3.5 m dense wall at the turn, footage_wall.csv;
        /// real footage overrides the 12-17 ft comment in SkiViewGame.Colin125.cs). Applied after rope, speed and edge scaling.</summary>
        public float wallMinH125 = 2.05f, wallMaxH125 = 3.5f;   // r4 (Karthik option c): floor 2.00 -> 2.05 so apex p50 (~0.975 H) stays >= 2.0 m
        public float wallEdgeFloor125 = 0.75f;      // amplitude at a flat ski (edge01 <= 0.5); 1 at edge01 >= 1. Never 0: every ball throws a wall
        public float wallSpeedRefMS125 = 15.20f;    // 34 mph; height scales with (boat speed / ref)^2, clamped 0.8..1.3 (ballistic, derived)
        public float wallRate125 = 16000f;          // droplet curtain: dense enough to read as a wall of water off the rail
        public int wallCap125 = 240;              // core alive cap, High. Final clamp ignores baked 2000 and holds skier total <= 950.
        public float wallEdgeRate125 = 7200f;       // edge droplets, same launch as the core
        public int wallEdgeCap125 = 80;
        public float wallOutM125 = 0.80f;           // outward drift of the wall top at its apex (m), off the outside edge, away from the turn
        public float sheetMaxH125 = 1.70f;          // cut/pull sheet apex cap (m); the tall wall is the turn wall only
        /// <summary>TURNWALL-B: floor on the preset count scale for the wall (SkiViewQuality.Spray is 0.4 / 0.7 / 1). Guards presence if a
        /// lower preset is ever added. Count only.</summary>
        public const float WallMinCountScale125b = 0.25f;
        public int sheetCap125 = 220, roosterCap125 = 140, mistCap125 = 70, legsCap125 = 50, foamCap125 = 150;   // High wall-on budget; final clamp ignores baked 2400/1400
        /// <summary>COLIN-TW1: set by SkiViewGame each frame (slalom Pass only). Gates the sheetMaxH125 apex cap so jump/trick/ramp sprays keep their look.</summary>
        [System.NonSerialized] public bool passLook125;
        [System.NonSerialized] public ParticleSystem wall125;
        [System.NonSerialized] public ParticleSystem wallEdge125;   // COLIN-WD206: droplet fringe; same launch/shape/timing as the core
        /// <summary>0..1 wall envelope this frame (for audio/VFX sync).</summary>
        public float WallW125 { get; private set; }
        /// <summary>Seconds until the wall peak of the current ball (negative once past it); NaN outside a pass.</summary>
        public float WallTimeToPeak125 { get; private set; } = float.NaN;
        /// <summary>(ball index 0..5, amplitude 0..1, wall height m). Start = envelope leaves 0, Peak = ballTau crosses the peak time, End = emission stops.</summary>
        public event System.Action<int, float, float> WallStart125Evt, WallPeak125Evt, WallEnd125Evt;
        [System.NonSerialized] int wallBallLatched = -99, wallStage = 0; [System.NonSerialized] float capQ = -1f, wallSince = -1f, wallTauPrev = float.NaN;
        // COLIN-OCC210: camera view corridor (SprayOcclusion125). Set each frame by SkiViewGame after the camera update; applied in LateUpdate.
        [System.NonSerialized] bool occOn125, occDirty125;
        [System.NonSerialized] Vector3 occCam125;
        [System.NonSerialized] readonly Vector3[] occAnchors125 = new Vector3[SprayOcclusion125.MaxAnchors];
        [System.NonSerialized] int occN125;
        [System.NonSerialized] ParticleSystem.Particle[] occBuf125;
        /// <summary>COLIN-OCC210: wall particles faded by the view corridor last frame (core + edge; QA / dev HUD).</summary>
        public int OccFaded125 { get; private set; }


        // COLIN-HAZE206: Heron Marsh backlit slalom spray read as a broad golden haze in low sun (buoy 4);
        // home was fine. Flagged in r6b21 REPORT.md, deferred from 205 ("left as is"). Look only: startColor
        // and runtime SprayParticle _Tint/_Scatter/_AlphaMul, from sun elevation and sun colour. Rates, speeds,
        // caps, wallMinH125 (2.05), randomDirection and maxParticleSize are unchanged. Jump/trick/ramp go
        // through Drive() so they get the same look and no behaviour change.
        [System.NonSerialized] bool sunLookMats, sunLookBases;
        [System.NonSerialized] float sunLookElCached = -999f;
        [System.NonSerialized] int sunLookCountCached = -1, sunLookColCountCached = -1;
        [System.NonSerialized] System.Collections.Generic.List<SunLookMat> sunLookMatList;
        [System.NonSerialized] System.Collections.Generic.List<SunLookCol> sunLookColList;
        struct SunLookMat { public Material mat; public float sun, scatter, alpha; public Color tint; public bool isMist; }
        struct SunLookCol { public ParticleSystem ps; public Color baseCol; }

        /// <summary>COLIN-J9: hard ceiling for every SkiSpray emitter (m above the water, particle centre). Justin 6:15 AM CT: no spray above ~4 m.</summary>
        public const float SprayMaxHJ9 = 3.6f, MistMaxHJ9 = 3.0f;
        /// <summary>COLIN-J9: largest launch speed whose ballistic apex stays under hMax, for a launch direction with up-component dirY
        /// widened by the emitter's cone/random spread (deg). Gravity only, no upward force (every SkiSpray system: velocity/force/noise
        /// modules off), so apex = y0 + (v sin)^2 / 2g is exact.</summary>
        public static float ApexSpeedCapJ9(float gravityMul, float dirY, float spreadDeg, float y0, float hMax)
        {
            float g = 9.81f * Mathf.Max(0.05f, gravityMul);
            float up = Mathf.Sin(Mathf.Min(90f, Mathf.Asin(Mathf.Clamp(dirY, -1f, 1f)) * Mathf.Rad2Deg + spreadDeg) * Mathf.Deg2Rad);
            if (up <= 0.02f) return 1e4f;
            return Mathf.Sqrt(2f * g * Mathf.Max(0.05f, hMax - y0)) / up;
        }
        static ParticleSystem.MinMaxCurve CapSpeedJ9(float lo, float hi, float cap) => new ParticleSystem.MinMaxCurve(Mathf.Min(lo, 0.66f * cap), Mathf.Min(hi, cap));

        public static SkiSpray Create(Transform ski, Material drop, Material sheetMat = null, Material mistMat = null, Material foamMat = null)
        {
            var s = ski.gameObject.AddComponent<SkiSpray>();
            var shM = sheetMat != null ? sheetMat : drop;
            s.sheet   = MakeSystem("SpraySheet", ski, shM,   320, 0.85f, 1.02f, new Vector2(0.14f, 0.30f), 0.58f, 2.10f, streak: true);
            s.rooster = MakeSystem("Rooster",    ski, shM,   180, 0.72f, 1.00f, new Vector2(0.09f, 0.18f), 0.42f, 1.85f, streak: true);
            s.foam    = MakeFlatSystem("FoamTrail", ski, foamMat != null ? foamMat : shM, 220, 2.4f, new Vector2(0.10f, 0.18f), 0.16f, 1.6f);
            s.legs    = MakeSystem("BootSpray",  ski, drop,  110, 0.45f, 1.05f, new Vector2(0.04f, 0.09f), 0.32f, 1.35f, streak: true);
            if (mistMat != null) s.mist = MakeSystem("SprayMist", ski, mistMat, 120, 1.25f, 0.16f, new Vector2(0.18f, 0.42f), 0.14f, 2.6f, streak: false);
            s.EnsureProSprayTuning();
            return s;
        }

        public static ParticleSystem MakeSystem(string name, Transform parent, Material mat, int max, float life, float gravity,
            Vector2 size, float alpha, float grow, bool streak = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();

            var m = ps.main;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.playOnAwake = true;
            m.loop = true;
            m.maxParticles = Mathf.Min(max, SceneSprayParticleCap);
            m.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.65f, life * 1.12f);
            m.startSpeed = 0f;
            m.startSize = new ParticleSystem.MinMaxCurve(Mathf.Min(size.x, SpraySizeCap), Mathf.Min(size.y, SpraySizeCap));
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.startColor = new Color(0.97f, 0.99f, 1f, alpha);
            m.gravityModifier = gravity;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 9f;
            sh.radius = 0.06f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.93f, 0.97f, 1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(0.76f, 0.48f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.48f, 1f, grow));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Application.isPlaying ? SprayTexGuard.Guarded(mat, "skispray:" + name) : mat;   // ART-1: player only; the edit-time builder keeps the shared asset
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = 2f;
            if (streak)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.064f;
                r.lengthScale = 1.88f;
            }
            else r.renderMode = ParticleSystemRenderMode.Billboard;
            r.maxParticleSize = SpraySizeCap;   // Unity default is 0.5; baked lake scenes serialize 2
            RegisterSpraySystem(ps);
            return ps;
        }

        public static ParticleSystem MakeFlatSystem(string name, Transform parent, Material mat, int max, float life,
            Vector2 size, float alpha, float grow)
        {
            var ps = MakeSystem(name, parent, mat, max, life, 0f, size, alpha, grow);
            var m = ps.main;
            m.startRotation3D = true;
            m.startRotationX = Mathf.PI * 0.5f;
            m.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.startRotationZ = 0f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = FlatQuad();
            r.alignment = ParticleSystemRenderSpace.World;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(0.28f, 0.01f, 0.28f);
            return ps;
        }

        static Mesh flatQuad;
        static Mesh FlatQuad()
        {
            if (flatQuad != null) return flatQuad;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var src = q.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Object.Destroy(q); else Object.DestroyImmediate(q);
            flatQuad = Instantiate(src);
            flatQuad.name = "SprayQuad";
            return flatQuad;
        }

        void EnsureProSprayTuning()
        {
            if (proTuned) return;
            proTuned = true;
            if (sheet != null)
            {
                var sm = sheet.main;
                sm.maxParticles = Mathf.Min(sm.maxParticles, 320);
                sm.startLifetime = new ParticleSystem.MinMaxCurve(0.68f, 1.06f);
                sm.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.30f);   // separate droplets, large enough to read at chase distance
                sm.startColor = new Color(0.97f, 0.99f, 1f, 0.62f);
                sm.gravityModifier = 1.08f;
                var slv = sheet.limitVelocityOverLifetime;
                slv.enabled = false;
                var noise = sheet.noise;
                noise.enabled = true;
                noise.strength = 0.42f;
                noise.frequency = 0.55f;
                noise.scrollSpeed = 0.35f;
                noise.damping = true;
                noise.octaveCount = 2;
                var ssol = sheet.sizeOverLifetime;
                ssol.enabled = true;
                ssol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.85f, 1f, 1.25f));
                var sr = sheet.GetComponent<ParticleSystemRenderer>();
                if (sr != null)
                {
                    // Round droplets, small on screen, so the carve reads as a curtain rather than a white sheet.
                    sr.renderMode = ParticleSystemRenderMode.Stretch;
                    sr.velocityScale = 0.075f;
                    sr.lengthScale = 2.15f;
                    sr.maxParticleSize = Mathf.Min(0.16f, SpraySizeCap);
                    var dropTex = WallCoreTex125();
                    if (dropTex != null && sr.sharedMaterial != null && sr.sharedMaterial.HasProperty("_BaseMap"))
                    {
                        var dropMat = new Material(sr.sharedMaterial) { name = sr.sharedMaterial.name + " (droplet)", hideFlags = HideFlags.HideAndDontSave };
                        dropMat.SetTexture("_BaseMap", dropTex);
                        sr.sharedMaterial = dropMat;
                    }
                }
            }
            if (rooster != null)
            {
                var rm = rooster.main;
                rm.maxParticles = Mathf.Min(rm.maxParticles, 180);
                rm.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.90f);
                rm.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.18f);
                rm.startColor = new Color(0.97f, 0.99f, 1f, 0.38f);
                var rlv = rooster.limitVelocityOverLifetime;
                rlv.enabled = false;
                var rsol = rooster.sizeOverLifetime;
                rsol.enabled = true;
                rsol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.8f, 1f, 1.2f));
                var rr = rooster.GetComponent<ParticleSystemRenderer>();
                if (rr != null)
                {
                    rr.renderMode = ParticleSystemRenderMode.Stretch;
                    rr.velocityScale = 0.075f;
                    rr.lengthScale = 2.10f;
                    rr.maxParticleSize = Mathf.Min(0.26f, SpraySizeCap);
                }
            }
            if (mist != null)
            {
                var mm = mist.main;
                mm.maxParticles = Mathf.Min(mm.maxParticles, 120);
                mm.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.38f);
                mm.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);   // haze between droplets, not cotton puffs
                mm.startColor = new Color(0.97f, 0.99f, 1f, 0.10f);
                var mlv = mist.limitVelocityOverLifetime;
                mlv.enabled = false;
                // COLIN-J9 SMOKE PLUME (Blake D-210m3-03, rel-close-15off f293/f641): the scene-baked mist has gravityModifier 0.05 and a
                // 0.5 m/s ClampVelocity (dampen 0.1) that held it near the ski; the line above turns the clamp off, so the mist flew at its
                // Drive() startSpeed (up to 4.8 + 6.2 x 1.95 = 16.9 m/s, ~0.74-0.93 upward) against 0.05 g for 0.85-1.38 s: 10-17 m high,
                // world space, growing x3.2 to ~1.5 m puffs = a smoke trail above the treeline. Water falls: gravity 1, smaller growth,
                // screen-size clamp like the wall. The launch speed is capped to the apex budget in Drive() (ApexSpeedCapJ9).
                mm.gravityModifier = 1.0f;
                var msol = mist.sizeOverLifetime;
                msol.enabled = true;
                msol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.8f, 1f, 1.8f));
                var mr = mist.GetComponent<ParticleSystemRenderer>();
                if (mr != null) mr.maxParticleSize = Mathf.Min(0.08f, SpraySizeCap);
            }
        }


        const float SunLookLoEl125 = 10f;   // full treatment (heronmarsh / marrowind sunEl)
        const float SunLookHiEl125 = 30f;   // identity (home is 38 deg)

        static float SunLookK125(float el) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SunLookLoEl125, SunLookHiEl125, el));

        static Light sunLookLightCached;
        static readonly int ID_Tint = Shader.PropertyToID("_Tint");
        static readonly int ID_Scatter = Shader.PropertyToID("_Scatter");
        static readonly int ID_AlphaMul = Shader.PropertyToID("_AlphaMul");
        static readonly int ID_Sun = Shader.PropertyToID("_Sun");
        static Light SunLookLight125()
        {
            if (sunLookLightCached != null && sunLookLightCached.enabled) return sunLookLightCached;
            if (RenderSettings.sun != null && RenderSettings.sun.enabled) { sunLookLightCached = RenderSettings.sun; return sunLookLightCached; }
            Light best = null; float bestLum = -1f;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l == null || !l.enabled || l.type != LightType.Directional) continue;
                float lum = l.intensity * (0.2126f * l.color.r + 0.7152f * l.color.g + 0.0722f * l.color.b);
                if (lum > bestLum) { bestLum = lum; best = l; }
            }
            sunLookLightCached = best;
            return best;
        }

        void EnsureSunLookMats125()
        {
            if (sunLookMatList == null) sunLookMatList = new System.Collections.Generic.List<SunLookMat>(6);
            if (sunLookColList == null) sunLookColList = new System.Collections.Generic.List<SunLookCol>(6);
            // instance SprayParticle materials so shared assets (Spray_sheet / Spray_mist / …) are never written
            if (!sunLookMats)
            {
                var map = new System.Collections.Generic.Dictionary<Material, Material>();
                InstSunLookMat125(sheet, map); InstSunLookMat125(rooster, map); InstSunLookMat125(foam, map); InstSunLookMat125(legs, map); InstSunLookMat125(mist, map); InstSunLookMat125(wall125, map); InstSunLookMat125(wallEdge125, map);
                sunLookMats = true;
            }
            else
            {
                // wall / edge are created after the first Drive(); inherit an already-instanced mat, or instance now
                LateSunLookMat125(wall125); LateSunLookMat125(wallEdge125);
            }
            if (!sunLookBases)
            {
                BaseSunLookCol125(sheet); BaseSunLookCol125(rooster); BaseSunLookCol125(foam); BaseSunLookCol125(legs); BaseSunLookCol125(mist); BaseSunLookCol125(wall125); BaseSunLookCol125(wallEdge125);
                sunLookBases = true;
            }
            else
            {
                BaseSunLookCol125(wall125); BaseSunLookCol125(wallEdge125);
            }
        }

        void InstSunLookMat125(ParticleSystem ps, System.Collections.Generic.Dictionary<Material, Material> map)
        {
            if (ps == null) return;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r == null || r.sharedMaterial == null) return;
            var src = r.sharedMaterial;
            if (!src.HasProperty("_Scatter") || !src.HasProperty("_Tint")) return;
            if (!map.TryGetValue(src, out var inst))
            {
                inst = new Material(src);
                inst.name = src.name + " (haze206)";
                inst.hideFlags = HideFlags.HideAndDontSave;
                map[src] = inst;
                AddSunLookMat125(inst);
            }
            r.sharedMaterial = inst;
        }

        void LateSunLookMat125(ParticleSystem ps)
        {
            if (ps == null) return;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r == null || r.sharedMaterial == null) return;
            for (int i = 0; i < sunLookMatList.Count; i++) if (sunLookMatList[i].mat == r.sharedMaterial) return;
            var src = r.sharedMaterial;
            if (!src.HasProperty("_Scatter") || !src.HasProperty("_Tint")) return;
            var inst = new Material(src);
            inst.name = src.name + " (haze206)";
            inst.hideFlags = HideFlags.HideAndDontSave;
            r.sharedMaterial = inst;
            AddSunLookMat125(inst);
        }

        void AddSunLookMat125(Material inst)
        {
            float alpha = inst.HasProperty("_AlphaMul") ? inst.GetFloat("_AlphaMul") : 1f;
            float scatter = inst.GetFloat("_Scatter");
            sunLookMatList.Add(new SunLookMat {
                mat = inst,
                sun = inst.HasProperty("_Sun") ? inst.GetFloat("_Sun") : 0.45f,
                scatter = scatter,
                alpha = alpha,
                tint = inst.GetColor("_Tint"),
                isMist = inst.name.IndexOf("mist", System.StringComparison.OrdinalIgnoreCase) >= 0 || (alpha <= 0.45f && scatter >= 3.2f)
            });
        }

        void BaseSunLookCol125(ParticleSystem ps)
        {
            if (ps == null) return;
            for (int i = 0; i < sunLookColList.Count; i++) if (sunLookColList[i].ps == ps) return;
            sunLookColList.Add(new SunLookCol { ps = ps, baseCol = ps.main.startColor.color });
        }

        /// <summary>COLIN-HAZE206: tint particle colour/alpha and SprayParticle _Tint/_Scatter/_AlphaMul from the
        /// main sun's elevation. At &gt;= 30 deg this is a no-op (authored values). At &lt;= 10 deg it cancels the
        /// golden stain from L.color * high _Scatter (shader: sky*Ambient + L.color * (_Sun + _Scatter * fwd^6)),
        /// which turned the Heron Marsh (sunEl 10, sunColor 1.00/0.76/0.52, intensity 1.15) backlit mist into a
        /// broad golden haze, and it trims mist alpha / scatter so the wall stays a readable fan. Footage target
        /// (Hb3kTRenFAA 36/44/52 s; holly Hazelwood backlit spray): a slightly warm white sheet, not a gold volume
        /// (Hb3k 44 s bright spray mean RGB 225, 219, 210).</summary>
        void ApplySunLook125()
        {
            EnsureSunLookMats125();
            var sun = SunLookLight125();
            if (sun == null) return;
            // Builder uses LookRotation(-toSun), so the sun's elevation in the sky is asin(-forward.y)
            float el = Mathf.Asin(Mathf.Clamp(-sun.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            // re-apply when the sun moves, or when the turn wall was created after the first Drive()
            int nM = sunLookMatList != null ? sunLookMatList.Count : 0, nC = sunLookColList != null ? sunLookColList.Count : 0;
            if (Mathf.Abs(el - sunLookElCached) < 0.05f && nM == sunLookCountCached && nC == sunLookColCountCached) return;
            sunLookElCached = el; sunLookCountCached = nM; sunLookColCountCached = nC;
            float k = SunLookK125(el);
            // URP GetMainLight().color is the light's colour * intensity
            Color L = sun.color * sun.intensity;
            float lum = 0.2126f * L.r + 0.7152f * L.g + 0.0722f * L.b;
            // mild gold from the footage chromaticity, at the sun's luminance
            Color mild = new Color(lum * 1.00f, lum * 0.976f, lum * 0.932f);
            float stain = (1f - k) * 0.85f;
            Color Ladj = Color.Lerp(L, mild, stain);
            float scMul = Mathf.Lerp(0.42f, 1f, k);
            float mistA = Mathf.Lerp(0.62f, 1f, k);
            float sheetA = Mathf.Lerp(0.90f, 1f, k);
            float dropA = Mathf.Lerp(0.92f, 1f, k);
            for (int i = 0; i < sunLookMatList.Count; i++)
            {
                var e = sunLookMatList[i]; if (e.mat == null) continue;
                float lr = Mathf.Max(1e-3f, L.r), lg = Mathf.Max(1e-3f, L.g), lb = Mathf.Max(1e-3f, L.b);
                Color tint = new Color(
                    Mathf.Clamp(e.tint.r * Ladj.r / lr, 0.35f, 2.2f),
                    Mathf.Clamp(e.tint.g * Ladj.g / lg, 0.35f, 2.2f),
                    Mathf.Clamp(e.tint.b * Ladj.b / lb, 0.35f, 2.2f),
                    e.tint.a);
                e.mat.SetColor(ID_Tint, tint);
                e.mat.SetFloat(ID_Scatter, e.scatter * scMul);
                // mist is the haze source (large puffs, _Scatter 3.5, _AlphaMul 0.35); sheets/drops keep authored alpha
                e.mat.SetFloat(ID_AlphaMul, e.alpha * (e.isMist ? mistA : 1f));
                if (e.mat.HasProperty(ID_Sun)) e.mat.SetFloat(ID_Sun, e.sun);
            }
            for (int i = 0; i < sunLookColList.Count; i++)
            {
                var e = sunLookColList[i]; if (e.ps == null) continue;
                float aMul = dropA;
                if (e.ps == mist) aMul = mistA;
                else if (e.ps == sheet || e.ps == wall125 || e.ps == wallEdge125) aMul = sheetA;
                else if (e.ps == foam) aMul = 1f;
                var m = e.ps.main;
                var c = e.baseCol; c.a = e.baseCol.a * aMul;
                m.startColor = c;
            }
        }

        /// <param name="speed">skier ground speed (m/s)</param>
        /// <param name="edge">0 = flat ski, 1 = hard lean (~55 deg)</param>
        /// <param name="carve">0..1 extra burst at buoy apex</param>
        /// <param name="awayFromLean">horizontal unit vector pointing out of the ski's engaged rail (away from the lean)</param>
        public void Drive(float speed, float edge, float carve, Vector3 awayFromLean, Vector3 skiFwd, float dt, bool active)
        {
            if (sheet == null) return;
            EnsureProSprayTuning();
            ApplySunLook125();

            Vector3 up = Vector3.up;
            Vector3 back = -skiFwd; back.y = 0f; back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.back;
            awayFromLean.y = 0f;
            if (awayFromLean.sqrMagnitude < 1e-4f) awayFromLean = Vector3.Cross(up, skiFwd).normalized;
            else awayFromLean.Normalize();

            float sp01 = Mathf.InverseLerp(4f, 22f, speed);
            float e = Mathf.Clamp01(edge), c = Mathf.Clamp01(carve);

            Vector3 pTail  = Vector3.Lerp(transform.position - skiFwd * 0.72f, transform.position + skiFwd * 0.95f, tailZ);
            Vector3 pSheet = Vector3.Lerp(transform.position - skiFwd * 0.72f, transform.position + skiFwd * 0.95f, sheetZ);
            Vector3 pBoots = Vector3.Lerp(transform.position - skiFwd * 0.72f, transform.position + skiFwd * 0.95f, bootsZ);
            pTail.y = 0.03f; pSheet.y = 0.04f; pBoots.y = 0.05f;

            // --- Pro Slalom Carving Wall (Charlie Ross / Joel Poland / Chris Parrish 13-17 ft sunlit fan off the engaged rail) ---
            // r5: tall carving wall only at apex; upright glides emit flat-ski V-mist
            float wall = Mathf.SmoothStep(0f, 1f, (c - 0.42f) / 0.35f);
            if (cleanBuoyPulseT > 0f) cleanBuoyPulseT = Mathf.Max(0f, cleanBuoyPulseT - dt);
            float diegeticBoost = 1f + (cleanBuoyPulseT > 0f ? 0.18f * (cleanBuoyPulseT / 0.14f) : 0f) + 0.22f * maxEdgeSurge01;   // Wave 2 beats; 1 when w2beats is off
            float sheetAmt = active ? sp01 * Mathf.Clamp01((Mathf.Pow(e, 1.12f) * 0.86f + c * 0.92f) * diegeticBoost) * turnBoost * Mathf.Lerp(0.22f, 1f, wall) : 0f;
            float sClamp = Mathf.Min(sheetAmt, 1.95f);
            sheet.transform.position = pSheet + awayFromLean * 0.08f;
            Vector3 sheetDir = (awayFromLean * 1.00f + up * (0.64f + 0.56f * e + 0.20f * c) + back * 0.36f).normalized;
            // COLIN-SHEET1: a Box shape emits along its local +Z and ShapeModule.scale also scales the emission direction. The legacy
            // LookRotation(sheetDir, up) + shape.rotation y = SignedAngle(sheetDir, skiFwd) put +Z on the ski axis: measured launch -9.7 deg
            // (along the ski, ~80 deg off outward) instead of sheetDir (42-48 deg up, outward). Slalom pass only: transform +Z = sheetDir,
            // +X = ski axis, the 1.18 m run on local X, no shape rotation, no random direction (the legacy 1.18 m Z scale made the 0.065
            // random term ~0.1 deg; on a 0.05 m Z scale it would fan +-60 deg). Jump/trick/ramp sprays keep the legacy setup (no apex cap there).
            bool sheetFix = passLook125;
            if (sheetFix)
            {
                Vector3 sheetUp = Vector3.Cross(sheetDir, -back);
                if (sheetUp.sqrMagnitude < 1e-4f) sheetUp = Vector3.Cross(sheetDir, awayFromLean);
                sheet.transform.rotation = Quaternion.LookRotation(sheetDir, sheetUp);
            }
            else sheet.transform.rotation = Quaternion.LookRotation(sheetDir, up);
            var sm = sheet.main;
            // #125 TURNWALL: cap the cut/pull sheet apex at sheetMaxH125 (footage: ~0.7-1.0 skier length; the old curve reached 5-11 m at the wakes)
            if (passLook125 && sheetMaxH125 > 0f)   // COLIN-TW1: slalom pass only (JumpSpray L/R and ramp sprays also call Drive)
            {
                float g125 = 9.81f * Mathf.Max(0.1f, sm.gravityModifier.constant), vCap125 = Mathf.Sqrt(2f * g125 * sheetMaxH125) / Mathf.Max(0.2f, sheetDir.y);
                sm.startSpeed = new ParticleSystem.MinMaxCurve(Mathf.Min(4.9f + 6.4f * sClamp, 0.66f * vCap125), Mathf.Min(7.6f + 9.6f * sClamp, vCap125));
            }
            else   // COLIN-J9: jump/trick/ramp/end-of-course cut sheet had no ceiling (up to 26 m/s); keep it under SprayMaxHJ9
                sm.startSpeed = CapSpeedJ9(4.9f + 6.4f * sClamp, 7.6f + 9.6f * sClamp, ApexSpeedCapJ9(sm.gravityModifier.constant, sheetDir.y, 6f, pSheet.y, SprayMaxHJ9));
            ApplyQualityCaps125();
            ApplyInstanceBudget125();
            var ssh = sheet.shape;
            ssh.shapeType = ParticleSystemShapeType.Box;
            ssh.scale = sheetFix ? new Vector3(1.18f, 0.04f, 0.05f) : new Vector3(0.05f, 0.04f, 1.18f);
            ssh.rotation = sheetFix ? Vector3.zero : new Vector3(0f, Vector3.SignedAngle(sheetDir, skiFwd, up), 0f);
            ssh.randomDirectionAmount = sheetFix ? 0.18f : 0.065f;   // fan the droplets into a curved curtain off the rail
            var sem = sheet.emission;
            // Slalom keeps a thinner droplet fan; the turn wall carries the carve. Jump/trick keep the denser sheet.
            float sheetRate = passLook125 ? 1400f : 1600f;
            sem.rateOverTime = sheetRate * Mathf.Min(sheetAmt, 2.25f) * SkiViewQuality.Spray;

            if (mist != null)
            {
                Vector3 mistDir = (awayFromLean * 0.90f + up * (0.76f + 0.44f * e) + back * 0.45f).normalized;
                Vector3 mistPos = pSheet + awayFromLean * 0.32f + up * 0.26f;
                mist.transform.SetPositionAndRotation(mistPos, Quaternion.LookRotation(mistDir, up));
                var mm = mist.main;
                // COLIN-J9: apex <= MistMaxHJ9 (cone 20 deg); was uncapped (10-17 m smoke plume, see EnsureProSprayTuning)
                mm.startSpeed = CapSpeedJ9(2.8f + 3.8f * sClamp, 4.8f + 6.2f * sClamp, ApexSpeedCapJ9(mm.gravityModifier.constant, mistDir.y, 20f, mistPos.y + 0.32f, MistMaxHJ9));
                var msh = mist.shape; msh.angle = 20f; msh.radius = 0.32f;
                var mem = mist.emission;
                mem.rateOverTime = 680f * Mathf.Min(sheetAmt, 2.0f) * SkiViewQuality.Spray;
            }

            // --- Rooster tail off the fin/tail ---
            float roosterAmt = active ? sp01 * (1f - 0.38f * e) : 0f;
            if (rooster != null)
            {
                rooster.transform.position = pTail;
                Vector3 rDir = (back + up * (0.34f + 0.16f * sp01) + awayFromLean * (0.16f * e)).normalized;
                rooster.transform.rotation = Quaternion.LookRotation(rDir, up);
                var rm = rooster.main;
                rm.startSpeed = CapSpeedJ9(3.2f + 4.4f * roosterAmt, 5.2f + 6.8f * roosterAmt, ApexSpeedCapJ9(rm.gravityModifier.constant, rDir.y, 12f, pTail.y, SprayMaxHJ9));   // COLIN-J9 ceiling (binds only at gravity < ~0.3)
                var rsh = rooster.shape; rsh.angle = 6.5f + 5f * e; rsh.radius = 0.05f;
                var rem = rooster.emission;
                rem.rateOverTime = 1400f * roosterAmt * SkiViewQuality.Spray;
            }

            // --- Foam ribbon on the water ---
            if (foam != null)
            {
                foam.transform.position = new Vector3(pTail.x, 0.02f, pTail.z) + back * 0.3f;
                foam.transform.rotation = Quaternion.identity;
                var fem = foam.emission;
                fem.rateOverTime = (active ? sp01 * (18f + 28f * e) : 0f) * SkiViewQuality.Spray;
            }

            // --- Boot / binding spray ---
            if (legs != null)
            {
                float legAmt = active ? sp01 * (0.4f + 0.6f * e) : 0f;
                legs.transform.position = pBoots;
                Vector3 lDir = (back * 0.8f + up * 0.55f + awayFromLean * (0.45f * e)).normalized;
                legs.transform.rotation = Quaternion.LookRotation(lDir, up);
                var lm = legs.main;
                lm.startSpeed = CapSpeedJ9(1.4f + 2.2f * legAmt, 2.8f + 3.8f * legAmt, ApexSpeedCapJ9(lm.gravityModifier.constant, lDir.y, 26f, pBoots.y, SprayMaxHJ9));   // COLIN-J9 ceiling
                var lsh = legs.shape; lsh.angle = 26f; lsh.radius = 0.10f;
                var lem = legs.emission;
                lem.rateOverTime = 520f * legAmt * SkiViewQuality.Spray;
            }

            if (!Application.isPlaying && dt > 0f)
            {
                int n = Mathf.CeilToInt(dt * 60f);
                float sub = dt / n;
                for (int i = 0; i < n; i++)
                {
                    sheet.Simulate(sub, false, false, false);
                    if (rooster != null) rooster.Simulate(sub, false, false, false);
                    if (foam != null) foam.Simulate(sub, false, false, false);
                    if (legs != null) legs.Simulate(sub, false, false, false);
                    if (mist != null) mist.Simulate(sub, false, false, false);
                }
            }
            ApplyFinalSprayClamp();
        }

        // #125 TURNWALL: alive caps scale with the preset (SkiViewQuality.Spray 0.4 / 0.7 / 1). The old code scaled rates only, so Low kept
        // the High caps. High skier total is held at SkierSprayParticleCap (950). Baked scenes serialize sheetCap125=2400 / wallCap125=2000;
        // those serialized highs are ignored here so they cannot raise the runtime cap.
        void ApplyQualityCaps125()
        {
            ApplyInstanceBudget125();
        }

        void ApplyInstanceBudget125()
        {
            float q = Mathf.Clamp01(SkiViewQuality.Spray);
            bool wallOn = wall125 != null && WallW125 > 0.001f;
            if (wallOn)
            {
                CapParticles125(sheet, 220, q); CapParticles125(rooster, 140, q); CapParticles125(mist, 70, q); CapParticles125(legs, 50, q); CapParticles125(foam, 150, q);
                CapParticles125(wall125, 240, q); CapParticles125(wallEdge125, 80, q);
            }
            else
            {
                CapParticles125(sheet, 320, q); CapParticles125(rooster, 180, q); CapParticles125(mist, 120, q); CapParticles125(legs, 110, q); CapParticles125(foam, 220, q);
                CapParticles125(wall125, 1, q); CapParticles125(wallEdge125, 1, q);
            }
            capQ = q;
        }

        static int CapN125(int n, float q) { return Mathf.Max(1, Mathf.RoundToInt(n * q)); }

        static void CapParticles125(ParticleSystem ps, int n, float q)
        {
            if (ps == null) return;
            var m = ps.main;
            int want = CapN125(n, q);
            if (m.maxParticles != want) m.maxParticles = want;
        }

        // COLIN-WC206: dense curtain texture for the wall CORE instance only. Lives in Resources so a player build includes it
        // without touching Spray_sheet / spray_sheet.png. Loaded once.
        static Texture2D wallCoreTexCached125;
        static Texture2D WallCoreTex125()
        {
            if (wallCoreTexCached125 != null) return wallCoreTexCached125;
            wallCoreTexCached125 = Resources.Load<Texture2D>("spray_drop");
            if (wallCoreTexCached125 == null) wallCoreTexCached125 = Resources.Load<Texture2D>("spray_wallcore");
            return wallCoreTexCached125;
        }

        // COLIN-J9 (Justin, Nov 13 2026: "turn spray reads as stacked opaque white spheres, like cotton balls"): the wall core moves from the
        // round, dense spray_wallcore puff (alpha 1, held near-opaque to 62 % of life) to a translucent streaked water-sheet flipbook
        // (Resources/spray_wallsheet.png, 2x2 tiles, random tile per particle, no animation). Look only: count, caps, rates, launch, timing,
        // wall height, Box shape, maxParticleSize 0.25 and SprayOcclusion125 are unchanged. Falls back to spray_wallcore if the texture is missing.
        public const float WallCoreAlphaJ9 = 0.60f, WallEdgeAlphaJ9 = 0.55f;
        static Texture2D wallSheetTexCachedJ9;
        static bool wallSheetTexTriedJ9;
        static Texture2D WallSheetTexJ9()
        {
            if (wallSheetTexTriedJ9) return wallSheetTexCachedJ9;
            wallSheetTexTriedJ9 = true;
            wallSheetTexCachedJ9 = Resources.Load<Texture2D>("spray_wallsheet");
            return wallSheetTexCachedJ9;
        }

        /// <summary>COLIN-J9: 2x2 flipbook, one random tile per particle for its whole life (frameOverTime 0, startFrame 0..3 in frames).</summary>
        static void WallSheetFlipbookJ9(ParticleSystem ps)
        {
            var ts = ps.textureSheetAnimation;
            ts.enabled = true;
            ts.mode = ParticleSystemAnimationMode.Grid;
            ts.numTilesX = 2; ts.numTilesY = 2;
            ts.animation = ParticleSystemAnimationType.WholeSheet;
            ts.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            ts.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.999f);
            ts.cycleCount = 1;
        }

        // COLIN-WD206: same Box / randomDirection 0 / maxParticleSize 0.25 as r4. Density only (alpha, size, core/edge, soft/mat alpha).
        static void WallBox125(ParticleSystem ps)
        {
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(2.35f, 0.28f, 0.38f); sh.rotation = Vector3.zero; sh.randomDirectionAmount = 0.16f;
        }

        static void WallCoreLifetime125(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            // COLIN-J9: alpha falls off with age (the curtain thins as it rises, tears and falls) instead of holding 1.0 to 62 % of life,
            // which stacked into opaque white spheres. Colour drifts slightly warm with age so the torn top / rim catches the low sun.
            // (wall-core-206 was: alpha 0 / 1 @0.05 / 1 @0.62 / 0.72 @0.84 / 0, colour white -> 0.96/0.98/1, size 0.70 -> 1.35.)
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.97f, 0.99f, 1f), 0f), new GradientColorKey(Color.white, 0.45f), new GradientColorKey(new Color(1f, 0.965f, 0.91f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.04f), new GradientAlphaKey(0.80f, 0.32f), new GradientAlphaKey(0.50f, 0.62f), new GradientAlphaKey(0.18f, 0.86f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.75f, 1f, 1.30f));
        }

        void EnsureWall125()
        {
            if (wall125 != null || sheet == null) return;
            var mat = sheet.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            // dense billboard core: fills as a sheet. Shape, launch and timing stay with DriveTurnWall125 / r4.
            // COLIN-J9: size 0.16-0.24 -> 0.14-0.22 and alpha 1.0 -> WallCoreAlphaJ9 (same cap / rate: phone fill <= 210m3, see J9 README)
            // Droplet curtain, not a filled sheet: velocity-stretched droplets, noise so the fan curves off the rail.
            wall125 = MakeSystem("TurnWall125", transform, mat, wallCap125, 1.20f, 1.10f, new Vector2(0.034f, 0.062f), 0.86f, 1.18f, streak: true);
            WallBox125(wall125);
            WallCoreLifetime125(wall125);
            {
                var wm = wall125.main;
                wm.startRotation = new ParticleSystem.MinMaxCurve(-0.30f, 0.30f);
                var noise = wall125.noise;
                noise.enabled = true;
                noise.strength = 0.48f;
                noise.frequency = 0.50f;
                noise.scrollSpeed = 0.28f;
                noise.damping = true;
                noise.octaveCount = 2;
                var wsh = wall125.shape;
                wsh.randomDirectionAmount = 0.22f;
            }
            var r = wall125.GetComponent<ParticleSystemRenderer>();
            // Billboard droplets. Stretch merged the carve into a flat white sheet.
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.068f;
            r.lengthScale = 2.05f;
            r.maxParticleSize = Mathf.Min(0.34f, SpraySizeCap);
            if (mat != null)
            {
                // wall-only instance: do not write the shared Spray_sheet mat or spray_sheet.png.
                // COLIN-WC206: swap in spray_wallcore (Resources) — dense feathered curtain texture, core only.
                var coreMat = new Material(mat);
                coreMat.name = mat.name + " (wall-core-206)";
                coreMat.hideFlags = HideFlags.HideAndDontSave;
                if (coreMat.HasProperty("_AlphaMul")) coreMat.SetFloat("_AlphaMul", 1.0f);
                if (coreMat.HasProperty("_SoftDist")) coreMat.SetFloat("_SoftDist", 0.22f);   // COLIN-J9: 0.18 -> 0.22 m (far fade 0.15-0.25, <= maxParticleSize)
                if (coreMat.HasProperty("_ScatterPow")) coreMat.SetFloat("_ScatterPow", 4f); // COLIN-J9: 6 -> 4, wider backlit lobe (sun rim on the thin sheet)
                // Soft droplet, not the opaque wall-core puff that read as cotton balls.
                var coreTex = WallCoreTex125();
                if (coreTex != null && coreMat.HasProperty("_BaseMap")) coreMat.SetTexture("_BaseMap", coreTex);
                if (coreMat.HasProperty("_AlphaMul")) coreMat.SetFloat("_AlphaMul", 1.0f);
                coreMat = SprayTexGuard.Guarded(coreMat, "wall125-core", true);
                r.sharedMaterial = coreMat;
            }
            // edge droplets: the old streak look, slightly smaller / lower alpha, same box and launch
            // COLIN-J9: thinner, longer droplet streaks: size 0.08-0.16 -> 0.06-0.12, alpha 0.62 -> 0.55, velocityScale 0.06 -> 0.085, lengthScale 1.9 -> 1.6
            wallEdge125 = MakeSystem("TurnWallEdge125", transform, mat, wallEdgeCap125, 1.15f, 1.08f, new Vector2(0.018f, 0.034f), 0.74f, 1.16f, streak: true);
            WallBox125(wallEdge125);
            var re = wallEdge125.GetComponent<ParticleSystemRenderer>();
            re.renderMode = ParticleSystemRenderMode.Stretch; re.velocityScale = 0.055f; re.lengthScale = 1.75f; re.maxParticleSize = 0.22f;
            re.velocityScale = 0f;
            re.lengthScale = 1f;
            re.maxParticleSize = Mathf.Min(0.030f, SpraySizeCap);
            {
                var noise = wallEdge125.noise;
                noise.enabled = true;
                noise.strength = 0.36f;
                noise.frequency = 0.62f;
                noise.octaveCount = 2;
            }
            capQ = -1f;
            clampDirty = true;
            SprayTexGuard.Audit("wall125-ensure");   // ART-1 audit (-spraytexaudit only)
            if (!wall125.isPlaying) wall125.Play();   // COLIN-TW1: runtime-created system; do not rely on playOnAwake after AddComponent
            if (!wallEdge125.isPlaying) wallEdge125.Play();
        }

        /// <summary>COLIN-OCC210: the player camera and the skier's body for this frame. <paramref name="on"/> = high chase or close chase
        /// during a slalom pass (SkiViewGame). feet = skier root on the water, head = head bone (or root + up x 1.65), handle = handle.</summary>
        public void SetOcclusionView125(bool on, Vector3 cam, Vector3 feet, Vector3 head, Vector3 handle)
        {
            occOn125 = on && wall125 != null;
            occCam125 = cam;
            occN125 = occOn125 ? SprayOcclusion125.BodyAnchors(feet, head, handle, occAnchors125) : 0;
        }

        void OnEnable()
        {
            // Create() AddComponent runs OnEnable before sheet/rooster are assigned; baked scenes already have refs.
            if (sheet == null) return;
            EnsureProSprayTuning();
            ApplyInstanceBudget125();
            ClampOwnSizes125();
            RegisterSpraySystem(sheet); RegisterSpraySystem(rooster); RegisterSpraySystem(foam); RegisterSpraySystem(legs); RegisterSpraySystem(mist);
            RegisterSpraySystem(wall125); RegisterSpraySystem(wallEdge125);
        }

        void ClampOwnSizes125()
        {
            void One(ParticleSystem ps)
            {
                if (ps == null) return;
                ClampStartSize(ps);
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (r != null && r.maxParticleSize > SpraySizeCap) r.maxParticleSize = SpraySizeCap;
            }
            One(sheet); One(rooster); One(foam); One(legs); One(mist); One(wall125); One(wallEdge125);
        }

        void LateUpdate()
        {
            ApplyOcclusion125();
            if (HeightProbeJ9) ProbeHeightJ9();
            if (Application.isPlaying && clampLateFrame == Time.frameCount) return;
            clampLateFrame = Time.frameCount;
            ApplyFinalSprayClamp();   // after Drive / cut / boat / camera writers and this frame's particle sim
            CullIdleSprayRenderers(); // disable zero-particle transparent renderers (0 B/frame)
        }

        // COLIN-J9 verification probe, OFF unless the player is started with -sprayHeightLog. Logs one line per frame per SkiSpray:
        // max particle centre height above the water (y = 0) over all its systems, the system holding it, and the count above 4 m.
        static readonly bool HeightProbeJ9 = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sprayHeightLog") >= 0;
        [System.NonSerialized] ParticleSystem.Particle[] probeBufJ9;
        void ProbeHeightJ9()
        {
            float maxY = 0f; int over4 = 0, n = 0; string who = "-";
            void One(ParticleSystem ps)
            {
                if (ps == null) return;
                int c = ps.particleCount; if (c <= 0) return;
                if (probeBufJ9 == null || probeBufJ9.Length < c) probeBufJ9 = new ParticleSystem.Particle[Mathf.Max(c, 1024)];
                int got = ps.GetParticles(probeBufJ9, c); n += got;
                bool world = ps.main.simulationSpace == ParticleSystemSimulationSpace.World;
                for (int i = 0; i < got; i++)
                {
                    float y = world ? probeBufJ9[i].position.y : ps.transform.TransformPoint(probeBufJ9[i].position).y;
                    if (y > 4f) over4++;
                    if (y > maxY) { maxY = y; who = ps.name; }
                }
            }
            One(sheet); One(rooster); One(foam); One(legs); One(mist); One(wall125); One(wallEdge125);
            if (n > 0) Debug.Log($"[SPRAYH-J9] {name} f={Time.frameCount} t={Time.time:F3} n={n} maxY={maxY:F2} sys={who} over4m={over4}");
        }

        /// <summary>COLIN-OCC210: fade the wall core / edge inside the camera-to-skier corridor (or restore once when it turns off).
        /// Wall-owning (slalom) instance only; jump / ramp sprays never own wall125. Idle cost: two bool checks.</summary>
        public void ApplyOcclusion125()
        {
            if (wall125 == null || (!occOn125 && !occDirty125)) return;
            int a = SprayOcclusion125.Apply(wall125, ref occBuf125, occOn125, occCam125, occAnchors125, occN125, SprayOcclusion125.AMinCore);
            int b = SprayOcclusion125.Apply(wallEdge125, ref occBuf125, occOn125, occCam125, occAnchors125, occN125, SprayOcclusion125.AMinEdge);
            OccFaded125 = Mathf.Max(0, a) + Mathf.Max(0, b);
            occDirty125 = occOn125;   // one restore pass after the corridor turns off, then idle
        }

        static float RopeLerp125(float[] t, int rope) => t[Mathf.Clamp(rope, 0, t.Length - 1)];

        /// <summary>#125 TURNWALL: the buoy-turn spray wall. ballTau = rig.ballTau (s to the next ball, + before / - after), NaN = off.
        /// edge = 0..1 (ski tilt / 55 deg, SkiViewGame.SprayEdge); boatSpeed m/s; away = horizontal, out of the engaged rail (away from the turn).</summary>
        public void DriveTurnWall125(float ballTau, int ball, int rope, float boatSpeed, float edge, Vector3 away, Vector3 skiFwd, float dt, bool active)
        {
            EnsureWall125();
            if (wall125 == null) return;
            ApplySunLook125();
            ApplyQualityCaps125();
            ApplyInstanceBudget125();
            if (!active || float.IsNaN(ballTau))
            {
                var emOff = wall125.emission; emOff.rateOverTime = 0f;
                if (wallEdge125 != null) { var ee = wallEdge125.emission; ee.rateOverTime = 0f; }
                WallW125 = 0f; WallTimeToPeak125 = float.NaN;
                if (wallStage == 1 || wallStage == 2) { WallEnd125Evt?.Invoke(wallBallLatched, 0f, 0f); }
                wallStage = 0; wallBallLatched = -99; wallSince = -1f; wallTauPrev = float.NaN;
                if (!Application.isPlaying && dt > 0f)
                {
                    wall125.Simulate(dt, false, false, false);
                    if (wallEdge125 != null) wallEdge125.Simulate(dt, false, false, false);
                }
                ApplyInstanceBudget125();
                ApplyFinalSprayClamp();
                return;
            }
            // seconds since the ball: before it, -ballTau (prediction); after it, real elapsed time from the frame ballTau crossed 0
            // (ballTau is distance-based, SkiViewGame.cs rig.ballTau, and stalls while the skier's down-course speed drops in the turn)
            if (!float.IsNaN(wallTauPrev) && wallTauPrev > 0f && ballTau <= 0f) wallSince = 0f;
            else if (ballTau > 0f) wallSince = -1f;
            else if (wallSince >= 0f) wallSince += Mathf.Max(0f, dt);
            wallTauPrev = ballTau;
            float t = ballTau > 0f || wallSince < 0f ? -ballTau : wallSince;
            float t0 = RopeLerp125(WallStart125, rope), tp = Mathf.Max(t0 + 0.02f, RopeLerp125(WallPeak125, rope)), t1 = Mathf.Max(tp + 0.02f, RopeLerp125(WallStop125, rope));
            float w = t < t0 || t > t1 ? 0f : (t <= tp ? Mathf.SmoothStep(0f, 1f, (t - t0) / (tp - t0)) : 1f - Mathf.SmoothStep(0f, 1f, (t - tp) / (t1 - tp)));
            float amp = Mathf.Lerp(wallEdgeFloor125, 1f, Mathf.SmoothStep(0f, 1f, (Mathf.Clamp01(edge) - 0.5f) / 0.5f));
            float vr = Mathf.Clamp(boatSpeed / Mathf.Max(1f, wallSpeedRefMS125), 0.894f, 1.140f);   // (vr^2 clamped 0.8..1.3)
            float H = Mathf.Clamp(RopeLerp125(WallH125, rope) * amp * vr * vr, wallMinH125, Mathf.Max(wallMinH125, wallMaxH125));   // TURNWALL-C: footage band
            H = Mathf.Min(H, SprayMaxHJ9 - 0.1f);   // COLIN-J9: hard ceiling even if a scene serializes a larger wallMaxH125 (code default 3.5 is unchanged)
            WallW125 = w * amp; WallTimeToPeak125 = tp - t;

            // events (one Start / Peak / End per ball)
            if (ball != wallBallLatched) { if (wallStage == 1 || wallStage == 2) WallEnd125Evt?.Invoke(wallBallLatched, amp, H); wallBallLatched = ball; wallStage = 0; }
            if (wallStage == 0 && t >= t0 && t < t1) { wallStage = 1; WallStart125Evt?.Invoke(ball, amp, H); }
            if (wallStage == 1 && t >= tp) { wallStage = 2; WallPeak125Evt?.Invoke(ball, amp, H); }
            if ((wallStage == 1 || wallStage == 2) && t > t1) { wallStage = 3; WallEnd125Evt?.Invoke(ball, amp, H); }

            // launch: vertical speed reaches H; outward drift wallOutM125 at the apex; a little backward along the ski
            Vector3 up = Vector3.up;
            Vector3 back = -skiFwd; back.y = 0f; back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.back;
            away.y = 0f; away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.Cross(up, skiFwd).normalized;
            var mm = wall125.main;
            float g = 9.81f * Mathf.Max(0.1f, mm.gravityModifier.constant), vUp = Mathf.Sqrt(2f * g * Mathf.Max(0.1f, H)), tUp = vUp / g;
            float vOut = wallOutM125 / Mathf.Max(0.1f, tUp);
            // More outward drift so the turn reads as a curtain leaving the rail, not a vertical fountain.
            Vector3 v = up * (vUp * 0.82f) + away * (vOut * 1.85f) + back * (0.35f * vOut);
            float spd = v.magnitude;
            // COLIN-TW1 r3 (Karthik spec: apex p50 ~95-100 % of H, p90 <= H): H stays the ceiling. Speeds are 0.98-1.00 of the speed that
            // reaches H from the 0.04 m launch point (pMid.y below); was 0.82-1.00 of spd, whose median apex was only ~84 % of H (Booster probe).
            float kReq125 = Mathf.Sqrt(Mathf.Max(0.1f, H - 0.04f) / Mathf.Max(0.1f, H));
            Vector3 dir = v / spd;
            Vector3 pMid = Vector3.Lerp(transform.position - skiFwd * 0.72f, transform.position + skiFwd * 0.95f, Mathf.Lerp(tailZ, sheetZ, 0.5f));
            pMid.y = 0.04f;
            // COLIN-TW1: +Z = launch direction, +X = ski axis (perpendicular to dir). The old shape.rotation y = SignedAngle(dir, skiFwd) is ~90 deg
            // for a near-vertical dir, which turns a Box emitter's +Z (its emission direction) onto the horizontal ski axis: a flat fore/aft jet, no wall.
            Vector3 fH = back.sqrMagnitude > 1e-4f ? -back : Vector3.forward, upHint = Vector3.Cross(dir, fH);
            if (upHint.sqrMagnitude < 1e-4f) upHint = Vector3.Cross(dir, away);
            var pose = Quaternion.LookRotation(dir, upHint);
            var pos = pMid + away * 0.06f;
            // TURNWALL-B (Karthik, Nov 10): the wall's height, timing and presence are never cut for performance on any tier. Only the
            // particle COUNT scales with the preset. Nothing above this line (t0/tp/t1, w, amp, H, vUp, tUp, lifetime, launch, events) reads
            // SkiViewQuality. The count is also held under what the alive cap can carry over one mean lifetime (1.3 tUp), so the cap can
            // never clip the wall mid-turn (a clipped emitter would drop particles = a hole in the wall).
            float q125b = Mathf.Max(WallMinCountScale125b, SkiViewQuality.Spray);
            // COLIN-WD206: same launch/lifetime/pose on core and edge. Rates split; each emitter fits under its own cap.
            DriveWallOne125(wall125, wallRate125, kReq125, spd, tUp, pos, pose, w, amp, q125b, dt);
            DriveWallOne125(wallEdge125, wallEdgeRate125, kReq125, spd, tUp, pos, pose, w, amp, q125b, dt);
            if (mist != null && w > 0f) { var me = mist.emission; me.rateOverTime = me.rateOverTime.constant + 4200f * w * amp * q125b; }
            ApplyInstanceBudget125();
            ApplyFinalSprayClamp();
        }

        static void DriveWallOne125(ParticleSystem ps, float rate, float kReq125, float spd, float tUp, Vector3 pos, Quaternion pose, float w, float amp, float q125b, float dt)
        {
            if (ps == null) return;
            var psm = ps.main;
            psm.startSpeed = new ParticleSystem.MinMaxCurve(0.98f * kReq125 * spd, kReq125 * spd);
            psm.startLifetime = new ParticleSystem.MinMaxCurve(1.1f * tUp, 1.5f * tUp);
            ps.transform.SetPositionAndRotation(pos, pose);
            var em = ps.emission;
            float rateFit = 0.95f * ps.main.maxParticles / Mathf.Max(0.05f, 1.3f * tUp);
            em.rateOverTime = Mathf.Min(rate * w * amp * q125b, rateFit);
            if (!Application.isPlaying && dt > 0f)
            {
                int n = Mathf.CeilToInt(dt * 60f); float sub = dt / n;
                for (int i = 0; i < n; i++) ps.Simulate(sub, false, false, false);
            }
        }

        // ---- final runtime clamp: runs after every writer of maxParticles / emission / size ----
        const byte KindOther = 0, KindSkier = 1, KindWake = 2;
        static ParticleSystem[] clampPs;
        static ParticleSystemRenderer[] clampR;
        static byte[] clampKind;
        static int[] clampPri;
        static int[] clampOtherMax;
        static int clampN;
        static ParticleSystem[] clampPrevPs;
        static ParticleSystemRenderer[] clampPrevR;
        static byte[] clampPrevKind;
        static int[] clampPrevPri;
        static int[] clampPrevOtherMax;
        static int clampPrevN;
        static int clampLateFrame = -1;
        static ParticleSystem.Particle[] clampBuf;
        static List<ParticleSystem> sprayRegistry;
        static List<ParticleSystemRenderer> sprayRendRegistry;
        static bool clampDirty = true;
        static bool registryWarmed;
        static int registryScene = int.MinValue;

        static void EnsureSprayRegistryList()
        {
            if (sprayRegistry == null) sprayRegistry = new List<ParticleSystem>(256);
            if (sprayRendRegistry == null) sprayRendRegistry = new List<ParticleSystemRenderer>(256);
        }

        /// <summary>Runtime particle systems call this when they are created. Capacity is reserved up front so a steady frame does not grow the list.</summary>
        public static void RegisterSpraySystem(ParticleSystem ps)
        {
            if (ps == null) return;
            EnsureSprayRegistryList();
            for (int i = 0; i < sprayRegistry.Count; i++) if (sprayRegistry[i] == ps) return;
            sprayRegistry.Add(ps);
            sprayRendRegistry.Add(ps.GetComponent<ParticleSystemRenderer>());
            clampDirty = true;
        }

        static void WarmSprayRegistry()
        {
            EnsureSprayRegistryList();
            int scene = SceneManager.GetActiveScene().handle;
            if (registryWarmed && scene == registryScene) return;
            registryWarmed = true;
            registryScene = scene;
            sprayRegistry.Clear();
            sprayRendRegistry.Clear();
            clampDirty = true;
            // One scan at level load. Steady frames read the registry and do not call FindObjectsByType.
            var found = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int n = found != null ? found.Length : 0;
            for (int i = 0; i < n; i++) RegisterSpraySystem(found[i]);
        }

        static void CullIdleSprayRenderers()
        {
            if (sprayRegistry == null || sprayRendRegistry == null) return;
            int n = Mathf.Min(sprayRegistry.Count, sprayRendRegistry.Count);
            for (int i = 0; i < n; i++)
            {
                var ps = sprayRegistry[i]; var psr = sprayRendRegistry[i];
                if (ps == null || psr == null) continue;
                bool want = ps.particleCount > 0;
                if (psr.enabled != want) psr.enabled = want;
            }
        }

        static bool NameHas(string nm, string token) => nm != null && nm.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) >= 0;

        static bool IsWakeName(string nm) =>
            NameHas(nm, "Boat") || NameHas(nm, "Wake") || NameHas(nm, "Prop");

        static bool IsSkierSprayName(string nm)
        {
            if (nm == null) return false;
            if (NameHas(nm, "TurnWall")) return true;
            if (NameHas(nm, "Spray_Sheet") || nm == "SpraySheet") return true;
            if (NameHas(nm, "Spray_Rooster") || nm == "Rooster") return true;
            if (NameHas(nm, "Spray_Legs") || nm == "BootSpray") return true;
            if (NameHas(nm, "Spray_TailFoam") || nm == "FoamTrail") return true;
            if (NameHas(nm, "Spray_Mist") || nm == "SprayMist") return true;
            return false;
        }

        /// <summary>Spray / foam / water FX, including ramp systems spawned after start. Wake names stay in the wake bucket.</summary>
        static bool IsSprayFoamWaterFx(ParticleSystem ps, string nm)
        {
            if (ps == null) return false;
            if (IsSkierSprayName(nm) || IsWakeName(nm)) return true;
            if (NameHas(nm, "Spray") || NameHas(nm, "Foam") || NameHas(nm, "Ramp") || NameHas(nm, "Crash")
                || NameHas(nm, "Plow") || NameHas(nm, "Mist") || NameHas(nm, "Film") || NameHas(nm, "Drip")
                || NameHas(nm, "Splash") || NameHas(nm, "Droplet") || NameHas(nm, "WaterLook") || NameHas(nm, "Rooster"))
                return true;
            var tag = ps.gameObject.tag;
            if (NameHas(tag, "Spray") || NameHas(tag, "Foam") || NameHas(tag, "Water")) return true;
            var t = ps.transform;
            for (int i = 0; i < 6 && t != null; i++, t = t.parent)
            {
                if (t.GetComponent<SkiSpray>() != null) return true;
                string pn = t.name;
                if (NameHas(pn, "JumpRamp") || NameHas(pn, "SkierWaterFx") || NameHas(pn, "Spray") || NameHas(pn, "Foam"))
                    return true;
            }
            return false;
        }

        /// <summary>Call when ramp / water FX are spawned after start so the next clamp rebuilds from the registry.</summary>
        public static void NotifySprayFxChanged() { clampDirty = true; }

        /// <summary>Run the final cap pass now. RampWaterFx calls this after Emit so PerfLog.Tick (end of Update) sees the caps.</summary>
        public static void ClampSprayFxNow() { ApplyFinalSprayClamp(); }

        static int SprayPriority(string nm)
        {
            if (nm == null) return 0;
            if (NameHas(nm, "Crash_Sheet")) return 98;
            if (NameHas(nm, "TurnWall125") && !NameHas(nm, "Edge")) return 96;
            if (NameHas(nm, "Spray_Sheet") || nm == "SpraySheet") return 94;
            if (NameHas(nm, "Crash_Droplets")) return 90;
            if (NameHas(nm, "TurnWallEdge")) return 88;
            if (NameHas(nm, "Spray_Rooster") || nm == "Rooster") return 86;
            if (NameHas(nm, "Spray_TailFoam") || nm == "FoamTrail") return 82;
            if (NameHas(nm, "Spray_Mist") || nm == "SprayMist") return 78;
            if (NameHas(nm, "Boat_Transom")) return 74;
            if (NameHas(nm, "Boat_Prop")) return 70;
            if (NameHas(nm, "Spray_Legs") || nm == "BootSpray") return 66;
            if (NameHas(nm, "WaterLookWave1Cut_Spray")) return 62;
            if (NameHas(nm, "DWS_PlowSpray")) return 58;
            if (NameHas(nm, "Ramp_WaterFilm")) return 54;
            if (NameHas(nm, "WaterLookWave1Cut_Foam")) return 50;
            if (NameHas(nm, "Crash_Mist")) return 46;
            if (NameHas(nm, "Ramp_WaterlineFoam")) return 30;
            if (NameHas(nm, "Ramp_FootSplash")) return 26;
            if (NameHas(nm, "Ramp_EdgeDrips")) return 22;
            if (NameHas(nm, "TransitionMist")) return 18;
            return 10;
        }

        static int OtherSprayMax(string nm)
        {
            if (NameHas(nm, "Crash_Sheet")) return 200;
            if (NameHas(nm, "Crash_Mist")) return 90;
            if (NameHas(nm, "Crash_Droplets")) return 220;
            if (NameHas(nm, "DWS_PlowSpray")) return 160;
            if (NameHas(nm, "Ramp_WaterFilm")) return 180;
            if (NameHas(nm, "Ramp_EdgeDrips")) return 80;
            if (NameHas(nm, "Ramp_FootSplash")) return 80;
            if (NameHas(nm, "Ramp_WaterlineFoam")) return 120;
            if (NameHas(nm, "WaterLookWave1Cut_Spray")) return 160;
            if (NameHas(nm, "WaterLookWave1Cut_Foam")) return 120;
            return 80;
        }

        static void ClampStartSize(ParticleSystem ps)
        {
            var m = ps.main;
            var ss = m.startSize;
            if (ss.mode == ParticleSystemCurveMode.Constant)
            {
                if (ss.constant > SpraySizeCap) { ss.constant = SpraySizeCap; m.startSize = ss; }
            }
            else if (ss.mode == ParticleSystemCurveMode.TwoConstants)
            {
                float lo = ss.constantMin, hi = ss.constantMax;
                if (lo > SpraySizeCap || hi > SpraySizeCap)
                {
                    ss.constantMin = Mathf.Min(lo, SpraySizeCap);
                    ss.constantMax = Mathf.Min(hi, SpraySizeCap);
                    m.startSize = ss;
                }
            }
            else if (ss.curveMultiplier > SpraySizeCap)
            {
                ss.curveMultiplier = SpraySizeCap;
                m.startSize = ss;
            }
        }

        static void CullParticles(ParticleSystem ps, int keep)
        {
            int c = ps.particleCount;
            if (c <= keep) return;
            if (keep <= 0) { ps.Clear(false); return; }
            if (clampBuf == null || clampBuf.Length < c) clampBuf = new ParticleSystem.Particle[Mathf.Max(c, 1024)];
            int got = ps.GetParticles(clampBuf, c);
            if (got > keep) ps.SetParticles(clampBuf, keep);
        }

        static void CompactSprayRegistry()
        {
            if (sprayRegistry == null) return;
            int w = 0;
            for (int i = 0; i < sprayRegistry.Count; i++)
            {
                var ps = sprayRegistry[i];
                if (ps == null) continue;
                if (sprayRendRegistry != null && i < sprayRendRegistry.Count) sprayRendRegistry[w] = sprayRendRegistry[i];
            sprayRegistry[w++] = ps;
            }
            if (w == sprayRegistry.Count) return;
            sprayRegistry.RemoveRange(w, sprayRegistry.Count - w);
            if (sprayRendRegistry != null && sprayRendRegistry.Count > w) sprayRendRegistry.RemoveRange(w, sprayRendRegistry.Count - w);
            clampDirty = true;
        }

        static void RefreshClampCache()
        {
            WarmSprayRegistry();
            CompactSprayRegistry();
            if (!clampDirty && clampPs != null) return;
            int n = sprayRegistry.Count;
            int cap = Mathf.Max(n, 32);
            int keep = clampPs != null ? clampN : 0;
            if (clampPrevPs == null || clampPrevPs.Length < Mathf.Max(keep, cap))
            {
                int prevCap = Mathf.Max(keep, cap);
                clampPrevPs = new ParticleSystem[prevCap];
                clampPrevR = new ParticleSystemRenderer[prevCap];
                clampPrevKind = new byte[prevCap];
                clampPrevPri = new int[prevCap];
                clampPrevOtherMax = new int[prevCap];
            }
            clampPrevN = keep;
            for (int p = 0; p < keep; p++)
            {
                clampPrevPs[p] = clampPs[p];
                clampPrevR[p] = clampR[p];
                clampPrevKind[p] = clampKind[p];
                clampPrevPri[p] = clampPri[p];
                clampPrevOtherMax[p] = clampOtherMax[p];
            }
            if (clampPs == null || clampPs.Length < n)
            {
                clampPs = new ParticleSystem[cap];
                clampR = new ParticleSystemRenderer[cap];
                clampKind = new byte[cap];
                clampPri = new int[cap];
                clampOtherMax = new int[cap];
            }
            clampN = 0;
            for (int i = 0; i < n; i++)
            {
                var ps = sprayRegistry[i];
                if (ps == null) continue;
                int prev = -1;
                for (int p = 0; p < clampPrevN; p++) if (clampPrevPs[p] == ps) { prev = p; break; }
                if (prev >= 0)
                {
                    clampPs[clampN] = ps;
                    clampR[clampN] = clampPrevR[prev];
                    clampKind[clampN] = clampPrevKind[prev];
                    clampPri[clampN] = clampPrevPri[prev];
                    clampOtherMax[clampN] = clampPrevOtherMax[prev];
                    clampN++;
                    continue;
                }
                string nm = ps.name;
                // Keep every ParticleSystem in the cache so the 10-system cap matches PerfLog, including ramp FX
                // spawned after start. Spray/foam/water names and JumpRamp children are treated as water FX.
                bool waterFx = IsSprayFoamWaterFx(ps, nm);
                byte kind = IsWakeName(nm) ? KindWake : (IsSkierSprayName(nm) || (waterFx && ps.GetComponentInParent<SkiSpray>() != null) ? KindSkier : KindOther);
                clampPs[clampN] = ps;
                clampR[clampN] = ps.GetComponent<ParticleSystemRenderer>();
                clampKind[clampN] = kind;
                clampPri[clampN] = SprayPriority(nm);
                clampOtherMax[clampN] = kind == KindOther ? OtherSprayMax(nm) : 320;
                clampN++;
            }
            clampDirty = false;
        }

        static int CountAlive(byte kind, bool matchKind)
        {
            int n = 0;
            for (int i = 0; i < clampN; i++)
            {
                var ps = clampPs[i];
                if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                if (matchKind && clampKind[i] != kind) continue;
                if (!matchKind && clampKind[i] == KindWake) continue;   // scene spray = PerfLog particles_spray (everything except Boat/Wake/Prop)
                n += ps.particleCount;
            }
            return n;
        }

        static void ScaleAlive(byte kind, bool matchKind, int cap, bool skipSkier)
        {
            int alive = 0;
            for (int i = 0; i < clampN; i++)
            {
                var ps = clampPs[i];
                if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                if (skipSkier && clampKind[i] == KindSkier) continue;
                if (matchKind && clampKind[i] != kind) continue;
                if (!matchKind && clampKind[i] == KindWake) continue;
                alive += ps.particleCount;
            }
            if (alive <= cap) return;
            for (int i = 0; i < clampN; i++)
            {
                var ps = clampPs[i];
                if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                if (skipSkier && clampKind[i] == KindSkier) continue;
                if (matchKind && clampKind[i] != kind) continue;
                if (!matchKind && clampKind[i] == KindWake) continue;
                int c = ps.particleCount;
                if (c <= 0) continue;
                int keep = cap <= 0 ? 0 : (int)((long)c * cap / alive);
                CullParticles(ps, keep);
            }
            // rounding residue: trim lowest-priority systems first
            int guard = 0;
            while (guard++ < 12)
            {
                int now = 0;
                int worst = -1, worstPri = int.MaxValue, worstCount = 0;
                for (int i = 0; i < clampN; i++)
                {
                    var ps = clampPs[i];
                    if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                    if (skipSkier && clampKind[i] == KindSkier) continue;
                    if (matchKind && clampKind[i] != kind) continue;
                    if (!matchKind && clampKind[i] == KindWake) continue;
                    int c = ps.particleCount;
                    now += c;
                    if (c > 0 && (clampPri[i] < worstPri || (clampPri[i] == worstPri && c > worstCount)))
                    { worst = i; worstPri = clampPri[i]; worstCount = c; }
                }
                if (now <= cap || worst < 0) break;
                int extra = now - cap;
                CullParticles(clampPs[worst], Mathf.Max(0, clampPs[worst].particleCount - extra));
            }
        }

        static void EnforceSystemCap()
        {
            int guard = 0;
            while (guard++ < 32)
            {
                int active = 0, worst = -1, worstPri = int.MaxValue;
                for (int i = 0; i < clampN; i++)
                {
                    var ps = clampPs[i];
                    if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                    if (ps.particleCount <= 0) continue;
                    active++;
                    if (clampPri[i] < worstPri) { worst = i; worstPri = clampPri[i]; }
                }
                if (active <= SpraySystemCap || worst < 0) break;
                clampPs[worst].Clear(false);
            }
        }

        static void ApplyFinalSprayClamp()
        {
            RefreshClampCache();

            int skierMaxSum = 0;
            for (int i = 0; i < clampN; i++)
            {
                var ps = clampPs[i];
                if (ps == null) continue;
                ClampStartSize(ps);
                var r = clampR[i];
                if (r != null && r.maxParticleSize > SpraySizeCap) r.maxParticleSize = SpraySizeCap;

                var m = ps.main;
                if (clampKind[i] == KindSkier)
                {
                    int cap = m.maxParticles;
                    if (cap > SkierSprayParticleCap) cap = SkierSprayParticleCap;
                    if (m.maxParticles != cap) m.maxParticles = cap;
                    skierMaxSum += cap;
                }
                else if (clampKind[i] == KindOther)
                {
                    int cap = Mathf.Min(m.maxParticles, clampOtherMax[i]);
                    if (m.maxParticles != cap) m.maxParticles = cap;
                }
                else
                {
                    int cap = Mathf.Min(m.maxParticles, 320);
                    if (m.maxParticles != cap) m.maxParticles = cap;
                }
            }

            if (skierMaxSum > SkierSprayParticleCap)
            {
                for (int i = 0; i < clampN; i++)
                {
                    if (clampKind[i] != KindSkier) continue;
                    var ps = clampPs[i];
                    if (ps == null) continue;
                    var m = ps.main;
                    int scaled = Mathf.Max(4, (int)((long)m.maxParticles * SkierSprayParticleCap / skierMaxSum));
                    m.maxParticles = scaled;
                }
            }

            ScaleAlive(KindSkier, true, SkierSprayParticleCap, false);
            int skierAlive = CountAlive(KindSkier, true);
            int sceneCapLeft = SceneSprayParticleCap;
            ScaleAlive(KindOther, true, Mathf.Max(0, sceneCapLeft - skierAlive), false);
            int sceneAlive = CountAlive(KindOther, false);
            if (sceneAlive > SceneSprayParticleCap)
                ScaleAlive(KindOther, false, SceneSprayParticleCap, false);

            EnforceSystemCap();
        }
    }
}
