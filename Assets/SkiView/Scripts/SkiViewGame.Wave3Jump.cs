using SkiView.Wave3;
using UnityEngine;

namespace SkiView
{
    /// <summary>Wave 3 jump K1-K9 (JUMP_K1_K9_WAVE3_SPEC.md). Called only from guarded hook lines in SkiViewGame.Jump.cs;
    /// all math is in SkiView.Wave3.W3Jump (EditMode-tested). State written here: w3* fields below and, under the switches,
    /// jumpPitch / jumpCrouch / jumpVYaw (the same fields the live phase code writes each step).</summary>
    public partial class SkiViewGame
    {
        float w3RampPitch;                 // rate-limited local ramp pitch (deg), reset at the approach
        float w3LandPrevT = -1f;           // jT of the previous landing frame (peak-straddle sample)
        float w3TouchdownVz = float.NaN;   // sink speed at the last touchdown (m/s), set for every touchdown
        float w3ImpactT = -99f;            // simTime of the last touchdown / crash (camera + spray shock clock)
        W3Jump.Tier w3Tier;
        W3Jump.Release w3Release;

        /// <summary>StartApproach hook: clear per-run Wave 3 state (no effect on live fields).</summary>
        void W3JumpReset()
        {
            w3RampPitch = 0f; w3TouchdownVz = float.NaN; w3ImpactT = -99f;
            w3Tier = W3Jump.Tier.CleanRideOut; w3Release = W3Jump.SkiRelease(W3Jump.Tier.CleanRideOut, 0f);
        }

        /// <summary>w3_jump_pose, JPhase.Ramp (10c-store-fix-v2 J1): steps the rendered local ramp pitch toward the WORLD trunk target
        /// (jumpTorsoTarget = W3Jump.RampTrunkWorldDeg, K3 41 -> K4 49), converted with W3Jump.RampLocalFromWorldSign [DESIGN TARGET until TRK-CAP-01].
        /// JumpRigParams renders w3RampPitch directly in the Ramp phase.</summary>
        float W3RampPitch(float worldTargetDeg, float dt)
        {
            w3RampPitch = W3Jump.RampRenderStepDeg(w3RampPitch, worldTargetDeg, RampSinA, dt);
            return w3RampPitch;
        }

        /// <summary>Touchdown: record vz / impact clock for every landing; with w3_jump_release decide the fall from the tier.</summary>
        bool W3TouchdownFalls()
        {
            w3Tier = W3Jump.ReleaseTier(skiPitchFly, w3TouchdownVz, W3.JumpReleaseCorners);
            w3Release = W3Jump.SkiRelease(w3Tier, w3TouchdownVz);
            return W3Jump.IsFall(w3Tier);
        }

        void W3RecordTouchdown(float vz) { w3TouchdownVz = vz; w3ImpactT = simTime; w3LandPrevT = -1f; }

        float W3LandingEndS => W3.JumpPose ? W3Jump.LandingToRideOutS : W3Jump.LegacyLandingToRideOutS;

        /// <summary>w3_jump_pose, JPhase.Landing: asymmetric K7 -> K8 -> K9 absorb, depth from vz (hips above knees, Blake 0.60 cap).</summary>
        void W3LandingPose()
        {
            if (jphase != JPhase.Landing) return;
            float vz = float.IsNaN(w3TouchdownVz) ? W3Jump.HeavyVzLo : w3TouchdownVz;
            jumpCrouch = W3Jump.LandingCrouchFrame(w3LandPrevT, jT, vz);
            w3LandPrevT = jT;
            jumpPitch = W3Jump.LandingPitchDeg(jT);
        }

        float W3Shock => W3Jump.Shock(float.IsNaN(w3TouchdownVz) ? W3Jump.ShockVzRef : w3TouchdownVz);

        /// <summary>w3_jump_shock: touchdown bursts scaled by vz (replaces the fixed 85 / 260 / 32 and splash 0.75).</summary>
        void W3TouchdownBursts(Vector3 hv)
        {
            float s = W3Shock; Vector3 f = hv.sqrMagnitude > 1e-4f ? hv.normalized : boatFwd;
            splash[5] = new Vector4(jPos.x, jPos.z, simTime, W3Jump.SplashWeight(s));
            // Q-RAY-J2: base = the store OFF burst (Jump.cs:750-752, counts AND size / speed / life args), scaled by shock per spec 5.2.
            EmitBurst(crashSheet, jPos + f * 0.6f, W3Jump.BurstCount(W3Jump.LiveSheetN, s), hv * (0.45f * W3Jump.SheetSpeedScale(s)), 2.0f, 1.4f, 3.4f, 0.95f, fxRnd);
            EmitBurst(crashDrops, jPos + f * 0.4f, W3Jump.BurstCount(W3Jump.LiveDropsN, s), hv * (0.55f * s), 2.6f, 1.6f, 4.4f, 0.95f, fxRnd);
            EmitBurst(crashMist, jPos + f * 0.8f + Vector3.up * 0.4f, W3Jump.BurstCount(W3Jump.LiveMistN, s), hv * 0.35f, 2.4f, 0.5f, 1.8f, 1f, fxRnd);
        }

        /// <summary>w3_jump_shock: sustained K8 twin spray during JPhase.Landing (edge boost, SkiSpray clamps to 0..1).</summary>
        float W3SprayBoost()
        {
            if (mode != Mode.Jump || jphase != JPhase.Landing) return 0f;
            float a = W3.JumpPose ? W3Jump.Absorb(jT) : W3Jump.AbsorbLegacy(jT);
            return W3Jump.SprayEdgeBoost(a, W3Shock);
        }

        /// <summary>w3_jump_shock: damped vertical look dip + FOV punch after touchdown / crash (output only; the smoothed
        /// jcLook / jcFov state is untouched, so switching it off mid-run cannot leave an offset behind).</summary>
        void W3CamShock(ref Vector3 look, ref float fov)
        {
            float t = simTime - w3ImpactT, s = W3Shock;
            look.y += W3Jump.CamShakeY(t, s);
            fov += W3Jump.CamFovPunch(t, s);
        }

        /// <summary>w3_jump_release: per-ski release after a crash. Bound skis (delay &lt; 0) stay with the skier; a released ski
        /// waits its delay, then pops like the live JumpSkisFloat with the tier's hop. Returns true when it drove the skis.</summary>
        bool W3JumpSkisFloat(Vector3 flat)
        {
            if (jumpSkiL == null || jumpSkiR == null) return false;
            float tt = actionT - fallImpactT; Vector3 side = Vector3.Cross(Vector3.up, fallFace);
            for (int k = 0; k < 2; k++)
            {
                Transform t = k == 0 ? jumpSkiL : jumpSkiR;
                float sg = k == 0 ? -1f : 1f, dur = k == 0 ? 0.55f : 0.4f;   // [LIVE] Jump.cs:596
                float delay = k == 0 ? w3Release.delayA : w3Release.delayB, hop = k == 0 ? w3Release.hopA : w3Release.hopB;
                Vector3 dirF = (fallFace + side * sg * (k == 0 ? 0.5f : 0.9f)).normalized;
                Quaternion floatRot = Quaternion.LookRotation(dirF) * Quaternion.Euler(Mathf.Sin(simTime * 1.7f + k) * 2f, 0f, 4f * sg + Mathf.Sin(simTime * 2.3f) * 3f);
                if (delay < 0f || tt < delay)
                {
                    // still bound: the ski lies with the skier, beside him at stance width
                    Vector3 bound = flat + side * (sg * jumpStanceHalf) + Vector3.up * 0.02f;
                    Quaternion qb = Quaternion.LookRotation(fallFace) * Quaternion.Euler(0f, 0f, 4f * sg);
                    t.SetPositionAndRotation(bound - qb * new Vector3(0, 0, jumpSkiAnkleZ), qb);
                    continue;
                }
                float tr = tt - delay;
                Vector3 rest = flat + fallFace * (k == 0 ? 2.6f : 1.4f) + side * sg * (k == 0 ? 1.2f : 2.0f) + dirF * (0.4f * (1f - Mathf.Exp(-tr * 0.6f)));
                rest.y = 0.02f + Mathf.Sin(simTime * 2.3f + k) * 0.012f;
                float pop = Mathf.Clamp01(tr / dur);
                Vector3 p = Vector3.Lerp(flat + Vector3.up * 0.2f, rest, pop) + Vector3.up * (Mathf.Sin(pop * Mathf.PI) * hop);
                Quaternion spin = Quaternion.LookRotation(dirF) * Quaternion.Euler(-50f + 50f * pop, pop * (k == 0 ? 260f : 120f), sg * 40f * (1f - pop));
                Quaternion q = pop < 1f ? spin : floatRot;
                t.SetPositionAndRotation(p - q * new Vector3(0, 0, 1.0f), q);
                if (tr >= dur && k == 0 && splash[2].w == 0f) splash[2] = new Vector4(rest.x, rest.z, simTime, 0.3f);
            }
            return true;
        }
    }
}
