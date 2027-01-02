using UnityEngine;

namespace SkiView
{
    /// <summary>Pass 13: the tournament jump ramp's water (film sheeting down the waxed surface, drips off the top edge,
    /// droplets at the foot, foam along the waterline). Scene refs are wired by SkiViewBuilder.</summary>
    public partial class SkiViewGame
    {
        [Header("Jump ramp (pass 13)")]
        public Transform jumpRamp;
        [Tooltip("Pass 17: boat-path direction of the jump run (+1 = the baked 'southbound' pass, -1 = the return pass).")] public int jumpDir = 1;
        [Tooltip("Pass 17: a pass may start this far (m) before the course centre at the latest (186 = the home lake; short run-ins use less)")]
        public float passWindowLate = 186f;
        /// <summary>Compass word for a course direction ("SOUTHBOUND", "NORTHWESTBOUND", ...).</summary>
        public static string Bound(Vector3 d)
        {
            string[] n = { "NORTH", "NORTHEAST", "EAST", "SOUTHEAST", "SOUTH", "SOUTHWEST", "WEST", "NORTHWEST" };
            float az = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);
            return n[Mathf.RoundToInt(az / 45f) % 8] + "BOUND";
        }
        public GameObject jumpCourse;
        public float rampHeight = 1.65f, rampLenOut = 6.85f, rampWidth = 4.22f, rampUnder = 0.6f;
        public ParticleSystem[] rampFx;
        public ParticleSystem rampFoam;
        public Vector3[] rampWaterline;
        float rampFoamAcc;
        bool rampBaseSet; Vector3 rampBasePos; Quaternion rampBaseRot;
        bool rampFxClamped; Transform rampFxClampRoot;
        public float RampRatio => rampHeight / Mathf.Max(0.1f, rampLenOut);

        // jump-control-20261110 v2: two visual/physics mismatches on the jump ramp.
        // (1) SkiViewBuilderRamp.TryHotSwapRampV1 put the Ramp_V1 LipCentre (prefab y 1.74675) on the JumpRamp root, which sits at the
        //     waterline, so the Ramp_V1 meshes (Merged_RampV1_*, baked root-local) sit 1.74675 m under the water. Un-sink them: put the prefab's
        //     waterline origin (Origin_WaterlineBelowLip) back on the root's y = 0.
        // (2) The ramp is baked for one height (Ramp_V1: 1.74675 m lip) but rampHeight is 1.50 / 1.65 / 1.80 (JUMP_RAMP_M, Setup.cs:19).
        //     A plain lift (v1) leaves the foot floating or sunk at every other height. Instead scale the whole JumpRamp root vertically
        //     about the waterline (root y = 0): the foot stays on the water and the lip lands on rampHeight. Every baked mesh under the root
        //     is root-local (MergeRig), so this is an exact vertical scale of the ramp, film sheet and FX emitter positions; particle sizes
        //     and the physics (which only reads jumpRamp.position / forward) are unchanged.
        // (3) The water-film sheet (Merged_RampWaterFilm) was built 6 mm over the procedural plate, which sits ~13 mm under the Ramp_V1 slat
        //     tops, so on Ramp_V1 it is hidden inside the surface. Raise it so its top edge meets the Ramp_V1 surface's top edge (~6 mm over
        //     the slats, tools/geometry_check_v2.py); the root scale then carries it with the ramp.
        // (4) v3: fit the visible TOP SURFACE, not the LipCentre marker. The Ramp_V1 slat skin is ~19 mm proud of LipCentre (skin height at the
        //     lip = Surface mesh bounds top, 1.76675 m over the waterline origin; slope = LipCentre / ToeWaterline markers, 0.26372). The scale
        //     and a small vertical offset put that skin line through the physics toe (y 0 at rampLenOut*cos A before the lip) and the physics
        //     lip (rampHeight), so the skier's ski runs on the visible surface from foot to lip. The structure's waterline origin then sits
        //     4-25 mm under the water (tools/geometry_check_v3.py), which is under the skin. Procedural-only lakes keep the v2 fit.
        // Runs on scenes baked before the builder fix; on a fixed bake the un-sink is ~0 and only the height fit remains.
        [Tooltip("Fit the baked ramp visuals to the physics ramp: un-sink Ramp_V1 and scale the ramp vertically about the waterline to rampHeight.")]
        public bool rampVisualLipFix = true;
        Transform rampV1, rampFilm; Transform[] rampV1Merged; Vector3[] rampV1MergedBase; Vector3 rampV1Base, rampFilmBase, rampRootScaleBase;
        float rampBakedLipH = -1f, rampFilmLift, rampSinkY, rampSkinLipH = -1f, rampSkinSlope; bool rampV1Looked;
        /// <summary>Root-local height the baked ramp visuals' lip sits at once un-sunk (the value FixRampVisualHeight scales to rampHeight).</summary>
        public float RampBakedLipHeight => rampBakedLipH;
        void FixRampVisualHeight()
        {
            if (jumpRamp == null) return;
            if (!rampV1Looked)
            {
                rampV1Looked = true;
                rampRootScaleBase = jumpRamp.localScale;
                rampV1 = jumpRamp.Find("Ramp_V1");
                var merged = new System.Collections.Generic.List<Transform>();
                for (int i = 0; i < jumpRamp.childCount; i++) { var c = jumpRamp.GetChild(i); if (c.name.StartsWith("Merged_RampV1")) merged.Add(c); }
                rampV1Merged = merged.ToArray(); rampV1MergedBase = new Vector3[rampV1Merged.Length];
                for (int i = 0; i < rampV1Merged.Length; i++) rampV1MergedBase[i] = rampV1Merged[i].localPosition;
                rampFilm = jumpRamp.Find("Merged_RampWaterFilm");
                if (rampFilm != null) rampFilmBase = rampFilm.localPosition;
                if (rampV1 != null) rampV1Base = rampV1.localPosition;
                Transform lip = rampV1 != null ? rampV1.Find("LipCentre") : null, org = rampV1 != null ? rampV1.Find("Origin_WaterlineBelowLip") : null;
                if (lip != null)
                {
                    float sy = rampV1.localScale.y, orgY = org != null ? org.localPosition.y : 0f;   // both are direct, unrotated children of Ramp_V1
                    rampSinkY = rampV1Base.y + orgY * sy;   // root-local y of the Ramp_V1 waterline origin as baked (-1.74675 sunk, 0 on a fixed bake)
                    rampBakedLipH = (lip.localPosition.y - orgY) * sy;
                    Transform toe = rampV1.Find("ToeWaterline");
                    float run = toe != null ? lip.localPosition.z - toe.localPosition.z : 0f;
                    rampSkinSlope = run > 1f ? (lip.localPosition.y - toe.localPosition.y) * sy / run : 0f;   // rise / run of the ramp plane
                    // film (3): top edge to the Ramp_V1 surface's top edge (bounds are root-local: merged meshes have identity transforms)
                    Transform surf = null; for (int i = 0; i < rampV1Merged.Length; i++) if (rampV1Merged[i].name.EndsWith("_Surface")) surf = rampV1Merged[i];
                    var sf = surf != null ? surf.GetComponent<MeshFilter>() : null; var ff = rampFilm != null ? rampFilm.GetComponent<MeshFilter>() : null;
                    if (sf != null && sf.sharedMesh != null)
                        rampSkinLipH = sf.sharedMesh.bounds.max.y + rampV1MergedBase[System.Array.IndexOf(rampV1Merged, surf)].y - rampSinkY;   // skin top at the lip, over the origin
                    if (sf != null && sf.sharedMesh != null && ff != null && ff.sharedMesh != null)
                        rampFilmLift = Mathf.Clamp(sf.sharedMesh.bounds.max.y + rampV1MergedBase[System.Array.IndexOf(rampV1Merged, surf)].y - rampSinkY
                                                   - (ff.sharedMesh.bounds.max.y + rampFilmBase.y), 0f, 0.05f);
                }
                else
                {
                    // procedural ramp only (no Ramp_V1): the builder made the plate for the scene's rampHeight; TopEdgeCap sits 12 mm under it
                    var cap = jumpRamp.Find("TopEdgeCap");
                    var ff = rampFilm != null ? rampFilm.GetComponent<MeshFilter>() : null;
                    rampBakedLipH = cap != null ? cap.localPosition.y + 0.012f : ff != null && ff.sharedMesh != null ? ff.sharedMesh.bounds.max.y + 0.003f : -1f;
                }
            }
            bool on = rampVisualLipFix;   // off = exactly the baked transforms
            // absolute, not relative to the current scale: the un-sink, film lift, skin fit and this scale are all measured from transforms
            // the fix itself does not change the meaning of, so running it again (or on a scene saved in edit mode after it ran) gives the same result
            float s = on && rampBakedLipH > 0.5f ? rampHeight / rampBakedLipH : 1f, dy = 0f;
            if (on && rampSkinLipH > 0.5f && rampSkinSlope > 0.05f)
            {
                // y' = s*y + dy through (physics toe, 0) and (lip, rampHeight) on the skin line y = rampSkinLipH + slope*z (z = 0 at the lip)
                float toeRun = rampLenOut * Mathf.Sqrt(1f - Mathf.Clamp01(rampHeight / Mathf.Max(0.1f, rampLenOut)) * Mathf.Clamp01(rampHeight / Mathf.Max(0.1f, rampLenOut)));
                s = rampHeight / (rampSkinSlope * toeRun);
                dy = rampHeight - s * rampSkinLipH;
            }
            Vector3 unsink = on ? Vector3.up * (-rampSinkY + dy / s) : Vector3.zero;   // child offsets are multiplied by the root scale
            if (rampV1 != null) rampV1.localPosition = rampV1Base + unsink;
            for (int i = 0; i < rampV1Merged.Length; i++) if (rampV1Merged[i] != null) rampV1Merged[i].localPosition = rampV1MergedBase[i] + unsink;
            if (rampFilm != null) rampFilm.localPosition = rampFilmBase + (on ? Vector3.up * (rampFilmLift + dy / s) : Vector3.zero);
            jumpRamp.localScale = new Vector3(rampRootScaleBase.x, s, rampRootScaleBase.z);   // the JumpRamp root is baked at y scale 1
        }

        void CapRampSprayFx()
        {
            if (jumpRamp == null) return;
            if (rampFxClamped && rampFxClampRoot == jumpRamp) return;
            rampFxClamped = true;
            rampFxClampRoot = jumpRamp;
            SkiSpray.NotifySprayFxChanged();
            if (rampFx != null) for (int i = 0; i < rampFx.Length; i++) SkiSpray.RegisterSpraySystem(rampFx[i]);
            SkiSpray.RegisterSpraySystem(rampFoam);
            void Cap(ParticleSystem ps, int maxP)
            {
                if (ps == null) return;
                var m = ps.main;
                if (m.maxParticles > maxP) m.maxParticles = maxP;
                var ss = m.startSize;
                if (ss.mode == ParticleSystemCurveMode.TwoConstants)
                {
                    ss.constantMin = Mathf.Min(ss.constantMin, SkiSpray.SpraySizeCap);
                    ss.constantMax = Mathf.Min(ss.constantMax, SkiSpray.SpraySizeCap);
                    m.startSize = ss;
                }
                else if (ss.mode == ParticleSystemCurveMode.Constant && ss.constant > SkiSpray.SpraySizeCap)
                {
                    ss.constant = SkiSpray.SpraySizeCap;
                    m.startSize = ss;
                }
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (r != null && r.maxParticleSize > SkiSpray.SpraySizeCap) r.maxParticleSize = SkiSpray.SpraySizeCap;
            }
            if (rampFx != null) for (int i = 0; i < rampFx.Length; i++) Cap(rampFx[i], 180);
            Cap(rampFoam, 120);
            // Bench-spawned ramps may not wire rampFx/rampFoam; cap every particle child once.
            var kids = jumpRamp.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < kids.Length; i++)
            {
                var ps = kids[i];
                if (ps == null) continue;
                SkiSpray.RegisterSpraySystem(ps);
                string nm = ps.name;
                int maxP = nm.IndexOf("WaterlineFoam", System.StringComparison.OrdinalIgnoreCase) >= 0 ? 120
                    : nm.IndexOf("WaterFilm", System.StringComparison.OrdinalIgnoreCase) >= 0 ? 180 : 80;
                Cap(ps, maxP);
            }
        }

        void RampWaterFx(float bdt)
        {
            if (jumpRamp == null) return;
            CapRampSprayFx();
            // pass 14: the ramp rides on its floats - a slow, small heave and pitch from the lake (anchored, so only cm)
            if (!rampBaseSet) { rampBasePos = jumpRamp.position; rampBaseRot = jumpRamp.rotation; rampBaseSet = true; }
            float heave = 0.010f * Mathf.Sin(simTime * 1.9f) + 0.005f * Mathf.Sin(simTime * 3.1f + 1.2f);
            float pitch = 0.10f * Mathf.Sin(simTime * 1.6f + 0.4f), roll = 0.07f * Mathf.Sin(simTime * 1.2f + 2.0f);
            if (mode == Mode.Jump && jphase == JPhase.Ramp) { heave -= 0.025f; pitch += 0.15f; }   // settles a touch as the skier runs up it
            jumpRamp.SetPositionAndRotation(rampBasePos + Vector3.up * heave, rampBaseRot * Quaternion.Euler(pitch, 0f, roll));
            if (rampFoam != null && rampWaterline != null && rampWaterline.Length > 1 && bdt > 0f)
            {
                // foam where the lake laps the toe, the aprons and the front skirt
                float total = 0f; for (int i = 1; i < rampWaterline.Length; i++) total += Vector3.Distance(rampWaterline[i - 1], rampWaterline[i]);
                rampFoamAcc += total * 9f * bdt;
                int n = Mathf.FloorToInt(rampFoamAcc); rampFoamAcc -= n;
                var ep = new ParticleSystem.EmitParams();
                for (int k = 0; k < n; k++)
                {
                    float d = (float)fxRnd.NextDouble() * total;
                    for (int i = 1; i < rampWaterline.Length; i++)
                    {
                        float L = Vector3.Distance(rampWaterline[i - 1], rampWaterline[i]);
                        if (d > L) { d -= L; continue; }
                        Vector3 p = Vector3.Lerp(rampWaterline[i - 1], rampWaterline[i], d / Mathf.Max(L, 1e-3f));
                        Vector3 outw = Vector3.Cross(rampWaterline[i] - rampWaterline[i - 1], Vector3.up).normalized;
                        ep.position = p + outw * (0.05f + 0.35f * (float)fxRnd.NextDouble()) + Vector3.up * 0.015f;
                        ep.velocity = outw * (0.05f + 0.15f * (float)fxRnd.NextDouble());
                        rampFoam.Emit(ep, 1); break;
                    }
                }
            }
            if (!Application.isPlaying && bdt > 0f)
            {
                int k = Mathf.CeilToInt(Mathf.Min(bdt, 1.5f) * 30f);
                for (int i = 0; i < k; i++)
                {
                    float h = Mathf.Min(bdt, 1.5f) / k;
                    if (rampFx != null) foreach (var ps in rampFx) if (ps != null) ps.Simulate(h, false, false, false);
                    if (rampFoam != null) rampFoam.Simulate(h, false, false, false);
                }
            }
            // WaterFx / RampWaterFx run after SkiSpray.Drive and before PerfLog.Tick. Clamp here so ramp Emit
            // cannot push spray or system counts back over the caps before the logger samples.
            SkiSpray.ClampSprayFxNow();
        }
    }
}
