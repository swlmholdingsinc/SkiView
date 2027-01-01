using System;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// One tuner for skier poses. Footage estimates (±5–10°), not locked constants in the IK:
    /// slalom Will Asher (Hb3kTRenFAA, 154–192 s); jumps Freddy Krueger, Ryan Dodd, Jacinta Carroll.
    /// Knee angles are included degrees (180 = straight). Lean is degrees from vertical.
    /// Scott: buoys 1, 3, 5 reach toward the boat; 2, 4, 6 reach away. Hookup uses the buoy just taken.
    /// </summary>
    [Serializable]
    public class SkierPoses
    {
        [Header("Slalom lean from vertical")]
        public float turnFinishLean = 42f;   // #125 MASTER-PASS v2.3 apex 42° broadside (Nate 1080p), mirrored, one value
        public float pullLean = 33f;         // REF211 (Karthik ruling 2): Nate n05 broadside 33. Was 32 (v2.2 f0335, outbound frame AFTER the edge change)
        public float wakeLean = 34f;         // wake lean, top of the 30-35 deg footage band so the ski stays edged through both wakes
        public float edgeLean = 8f;          // 0–15
        public float glideLean = 8f;         // 5–10
        // #125 Scott rule: lean MORE to reach/round the ball as the rope shortens. Per-rope LUT indexed like SkiViewGame.SetupRope
        // (0=15 off .. 7=41 off). PLACEHOLDERS = today's 41-off master values everywhere, so results are unchanged until Ray's MASTER-PASS v2.8 table lands.
        // MASTER-PASS v2.8 (md5 eb77f8a5): only 41 off (index 7) is measured: reach 67, apex 42 ±6. TODO v2.9: rows 0-6 are placeholders = 41-off values.
        public float[] reachLeanByRope = { 67f, 67f, 67f, 67f, 67f, 67f, 67f, 67f, 67f }   /* PM 2:13: B2-REACH line 31 -> 21, tilt whole body onto the edge */;   // MASTER-PASS v2.11 (md5 e85cc040): 41/43 = 67 measured; longer lines est. <=67, 67 placeholder
        public float[] apexLeanByRope  = { 63f, 63f, 63f, 63f, 67f, 67f, 69f, 69f, 69f };   // MASTER-PASS v2.11: 15/22/28 = 63 est. cap, 32 = 63, 35/38 = 67, 39.5/41/43 = 69 (true 3D, +/-6)
        [System.NonSerialized] public int liveRopeIndex125 = -1;   // r6b7 P2: live sim.ropeM row (Challenge row 8 / progression)
        float ByRope(float[] t, float fallback) { int i = liveRopeIndex125 >= 0 ? liveRopeIndex125 : SkiViewGame.SetupRope; if (t == null || t.Length == 0) return fallback; return t[Mathf.Clamp(i, 0, t.Length - 1)]; }
        public float SlalomLeanCap125 => Mathf.Min(69f, Mathf.Max(peakSkiRoll, Mathf.Max(ByRope(reachLeanByRope, reachLean), ByRope(apexLeanByRope, turnFinishLean))));
        public float reachLean = 60f;        // v2.2 reach 67° torso (rig lean + hip fold)
        public float peakSkiRoll = 60f;      // v2.2 reach 67° torso needs more body lean than the old 38–50 cap
        public float bodyExtraDeg = 2f;      // extra hinge past the ski roll; keep this small so the board stays straight

        [Header("Slalom knees (180 = straight)")]
        public float turnFinishKnee = 169f;  // v2.3 apex provisional knee 169, hip 140
        public float pullKnee = 137f;        // REF211 (Karthik ruling 2): pull = Nate n05 33/162/137. Was 123 (POSE-206 / MP v2.7 f335, outbound, not a pull); 131 before that (v2.2)
        public float wakeKnee = 123f;
        public float edgeKnee = 120f;
        public float glideKnee = 135f;
        public float reachKnee = 135f;   // run25 silhouette gate: master B2-REACH head ~0.45 of standing height -> deep knee (was 134, Ray v2.1 side-on)       // #125 Ray v2.1 side-on 131–138

        [Header("Slalom hip, included shoulder-hip-knee (180 = straight)")]
        public float turnHip = 140f /* POSE-206: MASTER-PASS v2.7 apex hip ~140 (Nate n06), was 155 */, pullHip = 162f /* REF211: n05 162, was 142 (f335) */, wakeHip = 142f, edgeHip = 140f, glideHip = 150f, reachHip = 144f;

        // REF211 (MOTION-REF.md sha 59b84dae, Karthik ruling 2, Nov 13 2026): pull pose = Nate n05, lean/hip/knee 33/162/137.
        // Old 32/142/123 came from Asher f335, which is outbound after the edge change. The scenes serialize pullLean 32 / pullHip 142 /
        // pullKnee 131, which override the field defaults, so SkierRig.Drive calls ApplyRef211Pull() once per rig to enforce the ruling in code.
        public const float REF211_PULL_LEAN = 33f, REF211_PULL_HIP = 162f, REF211_PULL_KNEE = 137f;
        public const float REF211_PULL_LEAN_OLD = 32f, REF211_PULL_HIP_OLD = 142f, REF211_PULL_KNEE_OLD = 123f;
        public void ApplyRef211Pull() { pullLean = REF211_PULL_LEAN; pullHip = REF211_PULL_HIP; pullKnee = REF211_PULL_KNEE; }

        // POSE-210m6b #3 (Blake QA-210m5 #3, Karthik): at 38 OFF the lat01/inbound pull window is already behind the skier at ball +0.9..+1.5 s (offline replay of
        // EvaluateSlalom on the SkierSim autopilot track: N(pull) median 0.00 at 38 OFF vs 0.75-0.80 at 15 OFF), so the n05 pull pose (33/162/137) never blended in.
        // Real-time floor on the pull weight from MOTION-REF phase 5 (pull key frame +0.83..+0.93, handle at the hip by +0.83, first wake +1.13..+1.30, edge change
        // +1.46..+1.56): full from +0.80 to +1.30 s, smoothstep in from +0.55, out by +1.55. Rope-independent (MOTION-REF: cycle is the same at every rope).
        public const float PULL211_T0 = 0.55f, PULL211_T1 = 0.80f, PULL211_T2 = 1.30f, PULL211_T3 = 1.55f;
        public static float PullFloorW211(float tReal)
        {
            if (float.IsNaN(tReal) || tReal <= PULL211_T0 || tReal >= PULL211_T3) return 0f;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PULL211_T0, PULL211_T1, tReal)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PULL211_T2, PULL211_T3, tReal)));
        }
        /// <summary>POSE-210m6b #3: raise the normalized pull share of p (p.straight = N(pull)) to at least w by blending lean/knee/hip/arm/straight/shoulderToBoat toward
        /// the pure pull pose. turn, free and handleDrop are left alone (turn/free drive the world-lean and pivot paths). Returns the blend amount (0 = unchanged).</summary>
        public float ApplyPullFloor211(ref Phase p, float w, bool direct6c = false)
        {
            float np = Mathf.Clamp01(p.straight); w = Mathf.Clamp01(w);
            if (!direct6c && w <= np + 1e-4f) return 0f;
            float a = direct6c ? w : (w - np) / Mathf.Max(1e-4f, 1f - np);   // POSE-210m6c #3a: direct6c = blend by the floor weight (1.0 over +0.80..+1.30 s)
            if (a <= 1e-4f) return 0f;
            p.lean = Mathf.Lerp(p.lean, Mathf.Min(pullLean, SlalomLeanCap125), a); p.knee = Mathf.Lerp(p.knee, pullKnee, a); p.hip = Mathf.Lerp(p.hip, pullHip, a);
            p.arm = Mathf.Lerp(p.arm, pullArm, a); p.straight = Mathf.Lerp(p.straight, 1f, a); p.shoulderToBoat = Mathf.Lerp(p.shoulderToBoat, 1f, a);
            return a;
        }

        [Header("Slalom arms (1 = locked straight) and handle")]
        public float turnFinishArm = 0.78f;  // elbows bent
        public float pullArm = 0.84f;        // elbows tucked, hips into the handle
        public float wakeArm = 0.95f;
        public float edgeArm = 0.86f;        // handle at the waist
        public float glideArm = 0.94f;
        public float reachArm = 1.0f;        // #125 Bitch rev3: inside arm straight toward the boat
        public float handleFwd = 0.20f;
        public float handleDrop = 0.16f;     // low, at the hip / below the navel
        public float edgeHandleDrop = 0.12f;
        public float freeArmFwd = 0.50f;     // free arm out and forward, not behind or overhead
        public float freeArmOut = 0.70f;
        public float shoulderYawRate = 80f;  // shoulders finish the turn last
        public float headTiltWithBody = 0.06f;
        public float headPitchDownDeg = 2f;
        public float gazeToBoat = 0.12f;

        [Header("Jump approach and takeoff")]
        public float approachLean = 30f;
        public float approachKnee = 140f;
        public float approachArm = 0.95f;
        public float approachHandleIn = 0.12f;
        public float approachTip = 4f;
        public float takeoffKneeIn = 136f;   // K4 S3: 136 -> 171 extending (JUMP-POSE-KEYFRAMES)
        public float takeoffKneeOut = 171f;
        public float takeoffHip = 109f;      // study hip; chest pitch below is what the rig applies so the chest stays up
        public float takeoffChestPitch = 10f;   // legacy, unused since #125 v1.2
        public float takeoffTorsoContact = 41f;   // K3 v1.2: world, from vertical, +-4
        public float takeoffTorsoLip = 49f;       // K4 v1.2: eases 41 -> 49 into early flight
        public float takeoffArm = 0.94f;
        public float takeoffHandleIn = 0.15f;

        [Header("Jump flight (body lean from vertical, ski tip from horizontal)")]
        public float earlyFlightLean = 49f;  // v1.2: continues from the lip (49) and settles to the K5 peak 30-35
        public float peakFlightLean = 24f;   // r5 Pro Tour V-flight ~24 deg (Dodd/Carroll)
        public float preLandLean = 20f;      // 15–25
        public float earlyFlightTip = 51f;   // K4 ski incline 20 -> 51 at the lip, settling to K5
        public float peakFlightTip = 22f;    // 20–25, tips up on the body line
        public float preLandTip = 8f;        // K7 v1.1: tails touch first, tips up
        public float flightKnee = 170f;      // legs straight
        public float preLandKnee = 170f;    // K6/K7 v1.1: almost straight just before contact
        public float peakSkiV = 24f;         // r5 +/-12 deg V-ski (24 deg total)
        public float flightArm = 0.94f;      // long to the handle, not overhead, not locked
        public float flightHandleIn = 0.2f;

        [Header("Jump landing")]
        public float landKnee = 110f;        // K8 PLACEHOLDER 95-115, hips stay above the knees
        public float landTorso = 20f;        // K8 v1.1: torso forward in the absorb, hips above knees
        public float landTip = 4f;           // K8 v1.1: tips still raised in the early absorb
        public float landArm = 0.9f;
        public float landHandleIn = 0.25f;
        public float landRecoverSec = 0.44f; // K9 v1.3: upright ~0.44 s after contact
        public float landMaxRoll = 12f;
        public float jumpHandleFwd = 0.26f;
        public float jumpHandleDrop = 0.04f;
        public float waterTip = 4f;

        /// <summary>#125 (Ray's per-buoy table): the boat is always inside the turn, so the reach goes inward toward the boat path
        /// at EVERY buoy. Odd/even only mirror the course side (BuoyX), which the toBoat vector already carries.</summary>
        public static int ReachTowardBoat(int buoy1to6) => 1;

        /// <summary>Buoy being turned. After the ball is taken, pendingHalf stays set until the centreline, so the hookup still belongs to that buoy.</summary>
        public static int ActiveTurnBuoy(int nextBuoy, float pendingHalf)
        {
            if (Mathf.Abs(pendingHalf) > 0.01f && nextBuoy >= 1 && nextBuoy <= 6) return nextBuoy;
            if (nextBuoy >= 0 && nextBuoy < 6) return nextBuoy + 1;
            return Mathf.Clamp(nextBuoy < 1 ? 1 : nextBuoy, 1, 6);
        }

        /// <summary>Horizontal unit direction of the free arm. Dot with toBoat is positive only on odd buoys.</summary>
        public static Vector3 FreeArmDir(Vector3 toBoatHorizontal, int buoy1to6)
        {
            Vector3 t = toBoatHorizontal; t.y = 0f;
            if (t.sqrMagnitude < 1e-6f) t = Vector3.forward;
            else t.Normalize();
            return t * ReachTowardBoat(buoy1to6);
        }

        /// <summary>+1 = hookup elbow tucks to the skier's right hip. Odd and even buoys are mirrors for the same boat direction.</summary>
        public static float HookupHipSign(int buoy1to6, Vector3 toBoatHorizontal, Vector3 skierRight)
        {
            Vector3 t = toBoatHorizontal; t.y = 0f;
            float boatOnRight = t.sqrMagnitude < 1e-6f ? 1f : Mathf.Sign(Vector3.Dot(t.normalized, skierRight));
            if (Mathf.Abs(boatOnRight) < 0.01f) boatOnRight = 1f;
            return boatOnRight * ReachTowardBoat(buoy1to6);
        }

        public static float CrouchForKnee(float includedDeg) => Mathf.Sin(Mathf.Clamp(includedDeg, 70f, 175f) * 0.5f * Mathf.Deg2Rad);

        public struct Phase
        {
            public float lean, knee, hip, arm, handleDrop, free, straight, shoulderToBoat, turn;
        }

        /// <summary>Blend of the six slalom shapes. lat01 0 = centreline, 1 = at the buoy. inbound 1 = cutting back toward the boat.</summary>
        public Phase EvaluateSlalom(float lat01, float inbound, float carve, float edge01, int reachTowardBoat, float ballTau = float.NaN)
        {
            lat01 = Mathf.Clamp01(lat01); inbound = Mathf.Clamp01(inbound); carve = Mathf.Clamp01(carve); edge01 = Mathf.Clamp01(edge01);
            float reach = Mathf.Clamp01(Mathf.InverseLerp(0.62f, 0.92f, lat01)) * (1f - inbound);
            float hook = Mathf.Clamp01(Mathf.InverseLerp(0.70f, 0.96f, lat01)) * inbound;
            if (!float.IsNaN(ballTau))
            {
                // #125 PM run21: time-to-ball drives the turn. Reach peaks 0.4 s before the ball (master f270 vs f282), the apex (42°) AT the ball.
                // run23: plateau (full 0.25-0.60 s before the ball, ramps to 0 at 0.05 / 0.85) so ±0.15 s alignment drift can't zero it
                // run24: turn timing matched to the master's event frames under gate-only alignment (wip/precheck24.py):
                // reach full from 0.38 s before the ball to just past it, apex (42°) centred 0.24 s after the ball.
                reach = Mathf.Clamp01(Mathf.Min((ballTau + 0.06f) / 0.08f, (1.00f - ballTau) / 0.30f));   // pre24: ballTau runs ~2x fast near the ball, so the plateau starts earlier
                hook = Mathf.Clamp01(1f - Mathf.Abs(ballTau + 0.24f) / 0.30f);
            }
            float pull = Mathf.Clamp01(Mathf.InverseLerp(0.22f, 0.5f, lat01)) * Mathf.Clamp01(Mathf.InverseLerp(0.92f, 0.62f, lat01)) * inbound * (1f - hook);
            float wake = Mathf.Clamp01(Mathf.InverseLerp(0.42f, 0.08f, lat01)) * carve * (1f - hook);
            float edge = (1f - edge01) * Mathf.Clamp01(Mathf.InverseLerp(0.06f, 0.28f, lat01)) * Mathf.Clamp01(Mathf.InverseLerp(0.55f, 0.28f, lat01)) * carve;
            float glide = Mathf.Clamp01((1f - inbound) * (1f - reach) * (1f - wake) * (1f - edge));
            float sum = reach + hook + pull + wake + edge + glide;
            if (sum < 1e-3f) { glide = 1f; sum = 1f; }
            float N(float x) => x / sum;
            float buoyOpen = reachTowardBoat < 0 ? -1f : 1f;
            var p = new Phase
            {
                lean = N(hook) * ByRope(apexLeanByRope, turnFinishLean) + N(pull) * pullLean + N(wake) * wakeLean + N(edge) * edgeLean + N(glide) * glideLean + N(reach) * ByRope(reachLeanByRope, reachLean),
                knee = N(hook) * turnFinishKnee + N(pull) * pullKnee + N(wake) * wakeKnee + N(edge) * edgeKnee + N(glide) * glideKnee + N(reach) * reachKnee,
                hip = N(hook) * turnHip + N(pull) * pullHip + N(wake) * wakeHip + N(edge) * edgeHip + N(glide) * glideHip + N(reach) * reachHip,
                arm = N(hook) * turnFinishArm + N(pull) * pullArm + N(wake) * wakeArm + N(edge) * edgeArm + N(glide) * glideArm + N(reach) * reachArm,
                handleDrop = Mathf.Lerp(handleDrop, edgeHandleDrop, N(edge)),
                free = N(reach),
                straight = N(pull),
                turn = Mathf.Clamp01(N(reach) + N(hook)),
                shoulderToBoat = N(pull) * 1f + N(hook) * buoyOpen + N(wake) * 0.85f + N(glide) * 0.35f + N(edge) * 0.15f + N(reach) * buoyOpen
            };
            p.lean = Mathf.Min(p.lean, SlalomLeanCap125);
            return p;
        }

        public void FlightPose(float post, float prep, out float bodyFwd, out float tip, out float knee, out float vHalf)
        {
            post = Mathf.Clamp01(post); prep = Mathf.Clamp01(prep);
            bodyFwd = Mathf.Lerp(Mathf.Lerp(earlyFlightLean, peakFlightLean, post), preLandLean, prep);
            tip = Mathf.Lerp(Mathf.Lerp(earlyFlightTip, peakFlightTip, post), preLandTip, prep);
            knee = Mathf.Lerp(flightKnee, preLandKnee, prep);
            vHalf = Mathf.Lerp(0f, peakSkiV * 0.5f, post) * (1f - prep);
        }
    }
}
