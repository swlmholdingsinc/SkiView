using UnityEngine;

namespace SkiView
{
    /// <summary>SKIVIEW 6e motion pass hooks on SkierRig (constants, switches and spring in SkierMotion6e.cs). Three call sites in SkierRig.Drive:
    ///   Motion6eRelRestore()  after the DT0-HOLD line  : puts the rig's own releaseW back so its release smoother never integrates the 6e value
    ///   Motion6eRelease(..)   after the POSE-FIX line  : J3 release envelope on top of the final base releaseW (all rig clocks already applied)
    ///   Motion6eLate(..)      after EDGEHANDLE6N       : J1 -> J2 -> J4 -> leg re-solve -> J2 arms -> J3 free hand, on the final 6d2n pose
    /// With SKIVIEW_MOTION6E=0 each hook returns at its first line: no state is created and no transform is written (6d2n byte-for-byte).
    /// Mirrors 6e-motion-work/verify/motion6e_core.py (Motion6e.update / apply / j3_release).</summary>
    public partial class SkierRig
    {
        Motion6eState m6e; bool m6eRelSet; float m6eRelBase, m6eRel; Transform m6eClavL, m6eClavR; bool m6eClavInit;
        readonly Vector3[] m6eUps = new Vector3[Motion6eState.NSEG], m6eFws = new Vector3[Motion6eState.NSEG];
        readonly Transform[] m6eSb = new Transform[Motion6eState.NSEG];
        readonly Quaternion[] m6eQs = new Quaternion[Motion6eState.NSEG];
        static string m6eLogPath; static bool m6eLogInit;
        public float Motion6eReleaseW => m6eRel;

        void Motion6eRelRestore()
        {
            if (!Motion6e.Master) return;
            if (m6eRelSet) { releaseW = m6eRelBase; m6eRelSet = false; }
        }

        void Motion6eRelease(bool on, float carve, float inbound, float dt)
        {
            if (!Motion6e.Master) return;
            if (m6e == null) m6e = new Motion6eState();
            m6eRel = releaseW;
            if (!on || !Motion6e.J3 || !lUL || !rUL) return;
            Transform hipS = releaseSide > 0f ? rUL : lUL;
            float hipBar = Vector3.Distance(hipS.position, HandleCentre5());
            float r = m6e.J3Release(releaseW, carve, inbound, ballTau, hipBar, dt);
            if (!Motion6e.Finite(r)) return;
            m6eRelBase = releaseW; m6eRelSet = true; releaseW = Mathf.Clamp01(r); m6eRel = releaseW;
        }

        void Motion6eLate(bool on, float lateral01, float dt)
        {
            if (!Motion6e.Master) return;
            if (!hips || !spine || !spine2 || !neck || !head || !lUL || !lLL || !lF || !rUL || !rLL || !rF || !lUA || !lLA || !lH || !rUA || !rLA || !rH) return;
            if (m6e == null) m6e = new Motion6eState();
            var st = m6e; bool snap = snapAll || !st.seg[0].init;
            m6eSb[0] = hips; m6eSb[1] = spine; m6eSb[2] = spine2; m6eSb[3] = head;
            for (int k = 0; k < Motion6eState.NSEG; k++) { m6eUps[k] = m6eSb[k].rotation * Vector3.up; m6eFws[k] = m6eSb[k].rotation * Vector3.forward; }
            float kF0 = Motion6e.KneeAng(lUL, lLL, lF), kR0 = Motion6e.KneeAng(rUL, rLL, rF);   // LeftFootForward: left = FRONT
            st.Update(m6eUps, m6eFws, pullFloorW6c, apexW211, ballTau, lateral01, kF0, kR0, dt, on, snap);
            float m = Motion6e.Smooth01(st.master);   // eased fade: C1 at both ends of the master ramp
            if (m <= 0f) { M6eLog(st, 0f, 0f, 0f, Vector3.zero); return; }
            if (!m6eClavInit) { m6eClavInit = true; if (animator && animator.isHuman) { m6eClavL = animator.GetBoneTransform(HumanBodyBones.LeftShoulder); m6eClavR = animator.GetBoneTransform(HumanBodyBones.RightShoulder); } }

            Vector3 ankF0 = lF.position, ankR0 = rF.position; Quaternion qF0 = lF.rotation, qR0 = rF.rotation;
            Vector3 hpL0 = lH.position, hpR0 = rH.position; Quaternion hqL0 = lH.rotation, hqR0 = rH.rotation;
            Vector3 bd = (hpL0 + hpR0) * 0.5f - (lUL.position + rUL.position) * 0.5f; bd.y = 0f;   // boat direction (horizontal hip -> bar), from the base pose
            bool legs = false; float wl = 0f, dF = 0f, dR = 0f; Vector3 off = Vector3.zero;
            // J1 kinetic chain: each segment's +Y follows its own base with a 2nd-order lag (heading frame = the segment's own yaw), root -> head
            if (Motion6e.J1)
            {
                for (int k = 0; k < Motion6eState.NSEG; k++)
                {
                    Vector3 u = st.Hq[k] * st.seg[k].x;
                    m6eQs[k] = Motion6e.ClampRot(Motion6e.ClampRot(Motion6e.FromTo(m6eUps[k], u), Motion6eState.MAX[k]), Motion6eState.MAX[k] * m);
                }
                Quaternion relH = m6eQs[Motion6eState.HEAD] * Quaternion.Inverse(m6eQs[Motion6eState.THORAX]);
                Quaternion rn = Motion6e.ClampRot(relH, Motion6e.QAngle(relH) * Motion6e.J1_NECK_SHARE);
                hips.rotation = m6eQs[Motion6eState.PELVIS] * hips.rotation;
                spine.rotation = (m6eQs[Motion6eState.LUMBAR] * Quaternion.Inverse(m6eQs[Motion6eState.PELVIS])) * spine.rotation;
                spine2.rotation = (m6eQs[Motion6eState.THORAX] * Quaternion.Inverse(m6eQs[Motion6eState.LUMBAR])) * spine2.rotation;
                neck.rotation = rn * neck.rotation; head.rotation = (relH * Quaternion.Inverse(rn)) * head.rotation; legs = true;
            }
            // J2 power triangle (1/2): hip flex under rope load + counter-rotation (shoulders to the boat, pelvis 40% the other way)
            if (Motion6e.J2)
            {
                wl = Mathf.Clamp01(st.load.x.x);
                Vector3 sh = (lUA.position + rUA.position) * 0.5f, hipm = (lUL.position + rUL.position) * 0.5f, knm = (lLL.position + rLL.position) * 0.5f;
                Vector3 ax = Vector3.Cross(sh - hipm, knm - hipm); float th = Motion6e.J2_FLEX_DEG * wl * m;
                if (ax.magnitude > 1e-6f) spine.rotation = Quaternion.AngleAxis(th, ax.normalized) * spine.rotation;
                if (bd.sqrMagnitude > 1e-8f)
                {
                    bd.Normalize(); Vector3 spax = neck.position - hipm; spax /= Mathf.Max(spax.magnitude, 1e-9f);
                    Vector3 cf = spine2.rotation * Vector3.forward;
                    float sgd = Vector3.Dot(Vector3.Cross(cf - Vector3.Dot(cf, spax) * spax, bd - Vector3.Dot(bd, spax) * spax), spax);
                    float sg = sgd > 0f ? 1f : sgd < 0f ? -1f : 1f;
                    float psi = Motion6e.J2_CR_DEG * Mathf.Clamp(st.cr.x.x, -1f, 1f) * m * sg;
                    spine2.rotation = Quaternion.AngleAxis(psi, spax) * spine2.rotation;
                    hips.rotation = Quaternion.AngleAxis(-Motion6e.J2_CR_PELVIS * psi, Vector3.up) * hips.rotation; legs = true;
                }
            }
            // J4 independent front/rear knees: pelvis offset that changes each knee by its spring with both ankles fixed
            if (Motion6e.J4)
            {
                float kFa = Motion6e.KneeAng(lUL, lLL, lF), kRa = Motion6e.KneeAng(rUL, rLL, rF);
                dF = Motion6eState.KneeGuard(st.kF.x.x, kFa) * m; dR = Motion6eState.KneeGuard(st.kR.x.x, kRa) * m;
                if (snap || !st.dPrevSet) { st.dPrevSet = true; }
                else
                {   // rate limit on the applied knee delta: a fast base knee dive through the guard can't jump the pelvis
                    float lim = Motion6e.J4_RATE_DPS * Mathf.Clamp(dt, 0f, Motion6e.DT_MAX);
                    dF = st.dPrevF + Mathf.Clamp(dF - st.dPrevF, -lim, lim); dR = st.dPrevR + Mathf.Clamp(dR - st.dPrevR, -lim, lim);
                }
                st.dPrevF = dF; st.dPrevR = dR;
                off = Motion6eState.PelvisOffset(lUL, lLL, lF, rUL, rLL, rF, ankF0, ankR0, dF, dR);
                if (off.magnitude > 1e-7f) { hips.position += off; legs = true; }
            }
            if (legs)
            {   // legs back to the captured ankles, feet keep their world rotation (board contact unchanged)
                TwoBone(lUL, lLL, lF, ankF0, lLL.position + (lLL.position - (lUL.position + ankF0) * 0.5f)); lF.rotation = qF0;
                TwoBone(rUL, rLL, rF, ankR0, rLL.position + (rLL.position - (rUL.position + ankR0) * 0.5f)); rF.rotation = qR0;
            }
            int free = releaseW > 1e-3f ? (releaseSide > 0f ? 1 : -1) : 0;   // +1 right hand free, -1 left
            // arms back to the captured hands (J1/J2/J4 moved the torso); J2 (2/2) adds scapular depression + elbow tuck toward the torso
            if (legs || Motion6e.J2)
            {
                float w2 = Motion6e.J2 ? wl * m : 0f;
                Vector3 hipm = (lUL.position + rUL.position) * 0.5f, sh = (lUA.position + rUA.position) * 0.5f, tax = sh - hipm; float tl = Mathf.Max(tax.magnitude, 1e-6f); tax /= tl;
                for (int s = 0; s < 2; s++)
                {
                    int side = s == 0 ? -1 : 1; if (Motion6e.J3 && free == side && releaseW > 0.5f) continue;   // J3 owns the free hand
                    Transform ua = s == 0 ? lUA : rUA, la = s == 0 ? lLA : rLA, hd = s == 0 ? lH : rH, cl = s == 0 ? m6eClavL : m6eClavR;
                    if (cl && Motion6e.J2)
                    {
                        Vector3 ax = Vector3.Cross(ua.position - cl.position, Vector3.down);
                        if (ax.magnitude > 1e-6f) cl.rotation = Quaternion.AngleAxis(Motion6e.J2_SCAP_DEG * w2, ax.normalized) * cl.rotation;
                    }
                    Vector3 e = la.position, cpt = hipm + tax * Mathf.Clamp(Vector3.Dot(e - hipm, tax), 0f, tl), pole = e + (cpt - e) * Motion6e.J2_TUCK * w2;
                    Vector3 ht = s == 0 ? hpL0 : hpR0; if (pfActive211 && BarKeep125 == side) ht = KeptStraight211(s == 0, ht, pfKw211);   // the torso layers above move the shoulder: keep the one-handed arm straight
                    TwoBone(ua, la, hd, ht, pole); hd.rotation = s == 0 ? hqL0 : hqR0;
                }
            }
            // J3 free hand: spring in the Spine2 frame from the bar toward the outside hip at the apex, weighted by the 6e release envelope
            if (Motion6e.J3 && free != 0)
            {
                float rw = Mathf.Clamp01(releaseW); Transform ua = free > 0 ? rUA : lUA, la = free > 0 ? rLA : lLA, hd = free > 0 ? rH : lH, ulS = free > 0 ? rUL : lUL;
                Vector3 hp0 = free > 0 ? hpR0 : hpL0; Quaternion hq0 = free > 0 ? hqR0 : hqL0;
                Quaternion S2q = spine2.rotation, S2i = Quaternion.Inverse(S2q); Vector3 S2p = spine2.position;
                Vector3 baseLocal = S2i * (hp0 - S2p), hipS = ulS.position, outv = hipS - (lUL.position + rUL.position) * 0.5f; outv /= Mathf.Max(outv.magnitude, 1e-9f);
                Vector3 fwd = S2q * Vector3.forward, holdLocal = S2i * (hipS + outv * Motion6e.J3_HOLD_OUT + fwd * Motion6e.J3_HOLD_FWD - S2p);
                Vector3 tgt = baseLocal + (holdLocal - baseLocal) * (Motion6e.J3_HOLD_W * Mathf.Clamp01(apexW211));
                if (snap || !st.hand.init || rw < 1e-3f || st.handSide != free) { st.hand.Snap(baseLocal); st.handSide = free; } else st.hand.Step(tgt, dt);
                Vector3 wpos = S2p + S2q * st.hand.x, hp = hp0 + (wpos - hp0) * (rw * m);
                TwoBone(ua, la, hd, hp, la.position); hd.rotation = hq0;
            }
            M6eLog(st, dF, dR, wl, off);
        }

        // Capture-only per-frame log (SKIVIEW_MOTION6E_LOG=<csv path>; unset = nothing written). Not a store/runtime setting.
        void M6eLog(Motion6eState st, float dF, float dR, float wl, Vector3 off)
        {
            if (!m6eLogInit) { m6eLogInit = true; m6eLogPath = System.Environment.GetEnvironmentVariable("SKIVIEW_MOTION6E_LOG"); if (!string.IsNullOrEmpty(m6eLogPath)) System.IO.File.WriteAllText(m6eLogPath, "dt,ballTau,master,lagP,lagL,lagT,lagH,j2load,j2cr,j4dF,j4dR,j4offcm,releaseW,nanResets\n"); }
            if (string.IsNullOrEmpty(m6eLogPath)) return;
            var ic = System.Globalization.CultureInfo.InvariantCulture; float[] lag = new float[Motion6eState.NSEG];
            for (int k = 0; k < Motion6eState.NSEG; k++) lag[k] = Vector3.Angle(m6eUps[k], st.Hq[k] * st.seg[k].x);
            System.IO.File.AppendAllText(m6eLogPath, string.Format(ic, "{0:0.00000},{1:0.0000},{2:0.000},{3:0.00},{4:0.00},{5:0.00},{6:0.00},{7:0.000},{8:0.000},{9:0.00},{10:0.00},{11:0.00},{12:0.000},{13}\n",
                driveDt, ballTau, st.master, lag[0], lag[1], lag[2], lag[3], wl, st.cr.x.x, dF, dR, off.magnitude * 100f, releaseW, st.NanResets));
        }
    }
}
