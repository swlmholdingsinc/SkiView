using SkiView.Wave3;
using UnityEngine;

namespace SkiView
{
    /// <summary>Wave 3 TrickPoseState on the rig (TRICK_WAVE3_SPEC.md section 3; Blake 02 TRK-TOE / TRK-FLP gates).
    /// SkiViewGame sets w3Trick every frame before Drive (on = false outside w3_trick_poses). The blend weight w3W eases
    /// 0 -&gt; 1 at the live clip rate; while it is 0 every hook below returns the live values untouched.</summary>
    public partial class SkierRig
    {
        public struct W3TrickRig
        {
            public bool on, armsFree;
            public float crouch, wrap01, leadGrip, trailGrip, handleBack, toeFoot, toeHandle, worldUpBlend, handFloorW;
            public int leadSide;   // +1 right hand leads the wrap, -1 left
        }
        public W3TrickRig w3Trick;
        float w3W; Vector3 w3PlaneL, w3PlaneR, w3HandL, w3HandR;
        public float W3Weight => w3W;
        public float W3ElbowL { get; private set; } = 180f;
        public float W3ElbowR { get; private set; } = 180f;
        public float W3ElbowPlaneDeltaL { get; private set; }
        public float W3ElbowPlaneDeltaR { get; private set; }
        public Vector3 W3ToeAnchor { get; private set; }   // ToeLoopAnchorWorld: rear (free) foot
        public float W3ToeHandleW { get; private set; }

        /// <summary>Hook after the jump crouch override: blend toward the trick crouch.</summary>
        float W3Crouch(float crouch, float dt)
        {
            float want = w3Trick.on ? 1f : 0f;
            w3W = dt <= 0f ? want : W3Trick.SmoothToward(w3W, want, dt);
            if (w3W < 1e-3f && !w3Trick.on) w3W = 0f;
            return w3W > 0f ? Mathf.Lerp(crouch, w3Trick.crouch, w3W) : crouch;
        }

        /// <summary>Hook before the leg IK: toe-hold free (rear) leg extends toward the boat along the rope line.</summary>
        Vector3 W3ToeFoot(Vector3 aR, Vector3 dirP, float legLen)
        {
            if (w3W <= 0f || w3Trick.toeFoot <= 0f || rUL == null) return aR;
            Vector3 lifted = rUL.position + dirP * (legLen * 0.95f);   // [DESIGN TARGET] near-straight free leg; refs pending (spec 3 gap)
            return Vector3.Lerp(aR, lifted, w3Trick.toeFoot * w3W);
        }

        /// <summary>Hook before the arm IK: handle-wrap hand swap, toe-hold free arms, then Blake's pre-IK elbow band clamp.</summary>
        void W3TrickHands(ref Vector3 tL, ref Vector3 tR, Vector3 fH, Vector3 right)
        {
            if (w3W <= 0f || lUA == null || rUA == null || hips == null) return;
            Vector3 liveL = tL, liveR = tR;
            Vector3 front = (tL + tR) * 0.5f, half = (tR - tL) * 0.5f;
            Vector3 back = hips.position - fH * W3Trick.SmallOfBackM;
            Vector3 handle = Vector3.Lerp(front, back, w3Trick.handleBack);
            bool rightLeads = w3Trick.leadSide > 0;
            Vector3 lead = rightLeads ? tR : tL, trail = rightLeads ? tL : tR;
            Vector3 leadOn = handle + (rightLeads ? half : -half), trailOn = handle + (rightLeads ? -half : half);
            lead = Vector3.Lerp(lead, leadOn, w3Trick.leadGrip);
            trail = Vector3.Lerp(trail, trailOn, Mathf.Max(w3Trick.trailGrip, 1f - w3Trick.leadGrip));
            Vector3 wL = rightLeads ? trail : lead, wR = rightLeads ? lead : trail;
            float upL = Vector3.Distance(lUA.position, lLA.position), foL = Vector3.Distance(lLA.position, lH.position);
            float upR = Vector3.Distance(rUA.position, rLA.position), foR = Vector3.Distance(rLA.position, rH.position);
            if (w3Trick.armsFree)
            {
                // toe-hold: both arms off the handle, raised laterally at shoulder height, elbows soft (spec 3)
                Vector3 fL = lUA.position - right * W3Trick.FreeArmReach(upL, foL), fR = rUA.position + right * W3Trick.FreeArmReach(upR, foR);
                wL = Vector3.Lerp(wL, fL, w3Trick.toeHandle); wR = Vector3.Lerp(wR, fR, w3Trick.toeHandle);
            }
            wL = ClampArm(lUA.position, wL, upL, foL); wR = ClampArm(rUA.position, wR, upR, foR);
            wL = ClampElbowPlane(lUA.position, wL, upL, foL, ref w3HandL);
            wR = ClampElbowPlane(rUA.position, wR, upR, foR, ref w3HandR);
            tL = Vector3.Lerp(liveL, wL, w3W); tR = Vector3.Lerp(liveR, wR, w3W);
        }

        static Vector3 ClampArm(Vector3 shoulder, Vector3 target, float upper, float fore)
        {
            Vector3 d = target - shoulder; float m = d.magnitude;
            if (m < 1e-4f) return target;
            return shoulder + d * (W3Trick.ClampReach(upper, fore, m) / m);
        }

        /// <summary>Rate-limit the hand target so the elbow plane cannot flip more than Blake's 20 deg/frame (W3Trick.ElbowPlaneStep).
        /// Applied to the W3 target offset; the 120-175 / 20 deg bands are not loosened.</summary>
        static Vector3 ClampElbowPlane(Vector3 shoulder, Vector3 target, float upper, float fore, ref Vector3 lastHand)
        {
            Vector3 want = target - shoulder;
            if (lastHand != Vector3.zero)
            {
                Vector3 prev = lastHand - shoulder;
                float maxRad = W3Trick.ElbowFlipMaxDegPerFrame * Mathf.Deg2Rad * Time.deltaTime / W3Trick.BlakeFrameS;
                want = Vector3.RotateTowards(prev, want, maxRad, float.MaxValue);
            }
            float m = want.magnitude;
            if (m > 1e-4f) want *= W3Trick.ClampReach(upper, fore, m) / m;
            lastHand = shoulder + want;
            return lastHand;
        }

        /// <summary>Hook after the arm IK: probe values (elbow angles, elbow-plane delta per frame, toe anchor). Read-only.</summary>
        void W3Measure()
        {
            W3ToeHandleW = w3Trick.toeHandle * w3W;
            if (rF != null) W3ToeAnchor = SkiFoldInSwitches.W3ToeSpecAnchor ? rF.position : ToeLoopAnchorWorld125;
            if (lUA == null || rUA == null) return;
            W3ElbowL = Vector3.Angle(lUA.position - lLA.position, lH.position - lLA.position);
            W3ElbowR = Vector3.Angle(rUA.position - rLA.position, rH.position - rLA.position);
            Vector3 nL = Vector3.Cross(lLA.position - lUA.position, lH.position - lLA.position).normalized;
            Vector3 nR = Vector3.Cross(rLA.position - rUA.position, rH.position - rLA.position).normalized;
            W3ElbowPlaneDeltaL = w3PlaneL == Vector3.zero ? 0f : Vector3.Angle(w3PlaneL, nL);
            W3ElbowPlaneDeltaR = w3PlaneR == Vector3.zero ? 0f : Vector3.Angle(w3PlaneR, nR);
            w3PlaneL = nL; w3PlaneR = nR;
        }
    }
}
