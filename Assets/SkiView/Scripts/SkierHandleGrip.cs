// #125 Diego (proposal, not in repo): HANDS-GRIP v4. Bones-driven grip around the 27 mm ski handle, so body AND glove follow.
// Base: karthik skier-realism-125 29017ca (v3 in). Keeps Karthik's GRIP RULING (Ray master-pass/GRIP-CHECK.md): mixed grip held gate to exit,
// no regrip, FRONT-foot hand OVERHAND, REAR-foot hand UNDERHAND. Lead foot = LEFT (SkierRig.LeftFootForward) -> left overhand, right underhand.
// v4 changes (HANDS-GRIP-V4.md, measured on v3m 8451b058 in a scratch copy of 29017ca):
//  * FIST: v1-v3 curled each joint toward the palm normal about Cross(current bone dir, n). Once a chain passes 90 deg (Index 24+72, Middle 38+56)
//    that axis flips and the distal joint EXTENDS (Unity f277: RightHandMiddle3 local x = 286 = -74 deg) -> open hook / splayed look.
//    v4: one fixed flex axis per finger (bind, hand-local), each joint flexed about it until its child joint touches the bar (analytic wrap,
//    2 deg steps, contact radius = bar + glove + fingerRadius). Thumb: same wrap about its own bind axis toward the bar.
//  * HOLDING HAND IS NEVER FADED: the 15-50 mm curl gate only ever applies to the hand that is actually releasing (Release > 0), and is
//    measured against the KEPT hand's bar line, not the pre-IK target (v3 gated the right hand at f277/f287 because its bar centre was
//    50+ mm from the unreachable straight-arm target). Free hand = relaxed partial curl (relaxDeg), never flat.
//  * BAR IN THE PALM: BarCentre/BarAxis are exposed; SkiViewGame places the handle on them (v3 game handle sat on wrist->knuckle 0.6, 50 mm off).
//  * WRIST: forearmTwistShare 0.5 -> 0.95 and a swing clamp maxWristBendDeg 35 (hand->MiddleProximal vs forearm, Karthik's axes.txt metric).
using UnityEngine;
namespace SkiView
{
    [DisallowMultipleComponent]
    public class SkierHandleGrip : MonoBehaviour
    {
        public enum Body { V3m, V2, Custom }   // kept for v3 compatibility; v4 wrap is analytic (no per-body tables)
        public Animator animator;
        public Body body = Body.V3m;
        [Range(0f, 1f)] public float weight = 1f;
        [Range(0f, 1f)] public float seatWeight = 1f;
        public bool leftFootForward = true;
        [Range(0f, 1f)] public float forearmTwistShare = 0.95f;
        public float maxWristBendDeg = 35f;
        public float curlGateNear = 0.015f, curlGateFar = 0.05f, holdRelease = 0.05f;        // releasing hand only: its bar centre to the kept hand's bar line
        public float barRadius = 0.0105f, glovePad = 0.0015f, fingerRadius = 0.0080f;
        public float palmSkinL = 0.0120f, palmSkinR = 0.0135f;         // barfit.py: v2, v3 and v3m all 14.0 / 15.8 mm
        public float[] wrapLimit = { 95, 105, 85 }, thumbLimit = { 45, 55, 80 };
        public float thumbAlongBar = 1f, thumbSink = -0.003f, thumbBand = 0.004f;   // THUMB-v1: 0 = v4 thumb axis (folds INTO the bar), 1 = axis projected onto the bar axis (thumb rolls AROUND the bar like the fingers)
        [Range(0f, 1f)] public float thumbHandleLine = 1f;   // GRIP-ELBOW-v1f: each thumb must also clear the palm-to-palm handle line (the visible handle), not only its hand's own bar axis (they differ by the hand tilt)
        public float fingerClearPad = 0.004f;   // GRIP-WRAP-v1: LOD0 finger mesh is thicker than fingerRadius (aligned frames: 0.2 mm bare with the pad at 0, 2.4 at 3 mm). Thumb unchanged (THUMB-v2).
        public float fingerSeg = 1f;    // GRIP-WRAP-v1: finger wrap tests the whole segment (midpoints + downstream joints + tip), not only the child joint
        public float[] relaxDeg = { 22, 30, 18 }, relaxThumbDeg = { 10, 8, 8 };   // free hand: natural partial curl
        static readonly HumanBodyBones[] L = {
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
            HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
            HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal };
        static readonly HumanBodyBones[] R = {
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
            HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal };
        Transform[] tl = new Transform[15], tr = new Transform[15]; Quaternion[] bl = new Quaternion[15], br = new Quaternion[15];
        Transform[] tipL = new Transform[5], tipR = new Transform[5];
        Vector3[] fxL = new Vector3[5], fxR = new Vector3[5];          // hand-local fixed flex axis per finger (bind)
        Transform hL, hR, fL, fR, mL, mR; bool inited;
        Vector3 oL, oR, aL, aR, dL, dR;
        Quaternion relBL, relBR;
        Quaternion seatRotL, seatRotR; bool seatedL, seatedR;
        Vector3 barAx = Vector3.right;
        readonly System.Collections.Generic.List<Vector3> gripDs = new System.Collections.Generic.List<Vector3>(16);
        static readonly float[] ThumbSigns = { 1f, -1f };
        public bool Seated => seatedL || seatedR;
        public float CurlGateL { get; private set; } public float CurlGateR { get; private set; }
        public float CurlL { get; private set; } public float CurlR { get; private set; }   // 0 relaxed .. 1 wrapped (applied)
        public Vector3 BarCentreL => hL ? hL.position + hL.rotation * oL : Vector3.zero;
        public Vector3 BarCentreR => hR ? hR.position + hR.rotation * oR : Vector3.zero;
        /// <summary>World bar axis through one palm, signed toward the character's right (same sign as SkierRig's bar).</summary>
        public Vector3 BarAxis(bool left) { var h = left ? hL : hR; if (!h) return barAx; Vector3 a = h.rotation * (left ? aL : aR); return Vector3.Dot(a, barAx) < 0f ? -a : a; }

        public void Init()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) return;
            hL = animator.GetBoneTransform(HumanBodyBones.LeftHand); hR = animator.GetBoneTransform(HumanBodyBones.RightHand);
            fL = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm); fR = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            for (int i = 0; i < 15; i++)
            {
                tl[i] = animator.GetBoneTransform(L[i]); tr[i] = animator.GetBoneTransform(R[i]);
                if (tl[i]) bl[i] = tl[i].localRotation; if (tr[i]) br[i] = tr[i].localRotation;
            }
            inited = hL && hR && tl[0] && tl[9] && tl[12] && tr[0] && tr[9] && tr[12];
            if (!inited) { Debug.LogWarning("[SkierHandleGrip] #125 hand bones missing; grip off"); return; }
            mL = tl[3]; mR = tr[3];
            Bind(hL, tl, palmSkinL, out oL, out aL, out dL, tipL, fxL); Bind(hR, tr, palmSkinR, out oR, out aR, out dR, tipR, fxR);
            relBL = fL ? Quaternion.Inverse(fL.rotation) * hL.rotation : Quaternion.identity;
            relBR = fR ? Quaternion.Inverse(fR.rotation) * hR.rotation : Quaternion.identity;
        }

        void Bind(Transform hand, Transform[] t, float skin, out Vector3 o, out Vector3 a, out Vector3 d, Transform[] tip, Vector3[] fx)
        {
            Vector3 c, n, ax; Bar(hand, t, skin, out c, out n, out ax);
            var inv = Quaternion.Inverse(hand.rotation);
            o = inv * (c - hand.position); a = inv * ax; d = inv * (t[3].position - hand.position).normalized;
            for (int f = 0; f < 5; f++)
            {
                var b0 = t[f * 3]; var b2 = t[f * 3 + 2]; tip[f] = b2 && b2.childCount > 0 ? b2.GetChild(0) : null;
                var b1 = t[f * 3 + 1]; if (!b0 || !b1) continue;
                Vector3 dd = (b1.position - b0.position).normalized, tgt = f == 4 ? (c - b0.position).normalized : n;
                Vector3 k = Vector3.Cross(dd, tgt); fx[f] = k.sqrMagnitude > 1e-10f ? inv * k.normalized : Vector3.zero;
            }
        }

        void Bar(Transform hand, Transform[] t, float skin, out Vector3 c, out Vector3 n, out Vector3 ax)
        {
            Vector3 wr = hand.position, i1 = t[0].position, p1 = t[9].position;
            n = Vector3.Cross(i1 - wr, p1 - wr).normalized;
            if (Vector3.Dot(n, t[13] ? t[13].position - wr : t[12].position - wr) < 0f) n = -n;
            Vector3 km = (t[0].position + t[3].position + t[6].position + t[9].position) * 0.25f;
            c = km + n * (skin + barRadius + glovePad); ax = (p1 - i1).normalized;
        }

        Quaternion SeatRot(Transform hand, Vector3 a, Vector3 d, Vector3 axisWant, Vector3 reach)
        {
            Quaternion r1 = Quaternion.FromToRotation(hand.rotation * a, axisWant) * hand.rotation;
            Vector3 cur = Vector3.ProjectOnPlane(r1 * d, axisWant), want = Vector3.ProjectOnPlane(reach, axisWant);
            if (cur.sqrMagnitude < 1e-8f || want.sqrMagnitude < 1e-8f) return r1;
            return Quaternion.AngleAxis(Vector3.SignedAngle(cur, want, axisWant), axisWant) * r1;
        }

        public void Seat(Vector3 bar, Vector3 shL, Vector3 shR, ref Vector3 tL, ref Vector3 tR)
        {
            seatedL = seatedR = false;
            if (!inited || seatWeight <= 0.001f || bar.sqrMagnitude < 1e-8f) return;
            Vector3 ax = leftFootForward ? -bar : bar;   // GRIP RULING (v3, unchanged)
            barAx = bar.normalized;
            seatRotL = SeatRot(hL, aL, dL, ax, tL - shL); seatRotR = SeatRot(hR, aR, dR, ax, tR - shR);
            tL -= (seatRotL * oL) * seatWeight; tR -= (seatRotR * oR) * seatWeight;
            seatedL = seatedR = true;
        }

        /// <summary>p4e (#125): read-only - the palm offset Seat() would subtract from wrist target t (no state change).</summary>
        public Vector3 SeatOffset(bool left, Vector3 bar, Vector3 sh, Vector3 t) { if (!inited || seatWeight <= 0.001f || bar.sqrMagnitude < 1e-8f) return Vector3.zero; Vector3 ax = leftFootForward ? -bar : bar; return left ? (SeatRot(hL, aL, dL, ax, t - sh) * oL) * seatWeight : (SeatRot(hR, aR, dR, ax, t - sh) * oR) * seatWeight; }

        float Gate(Vector3 c, Vector3 p, Vector3 a)
        {
            Vector3 v = c - p; float d = (v - a * Vector3.Dot(v, a)).magnitude;
            float t = Mathf.Clamp01((d - curlGateNear) / (curlGateFar - curlGateNear)); return 1f - t * t * (3f - 2f * t);
        }

        /// <summary>After the arm solve. wL/wR 0..1 = how much each hand is on the handle (SkierRig: 1 - ReleaseL/R).</summary>
        public void Apply(float wL, float wR)
        {
            if (!inited) return;
            if (seatedL && wL > 0.001f) { hL.rotation = Quaternion.Slerp(hL.rotation, seatRotL, wL * seatWeight); Twist(fL, hL, relBL, wL * seatWeight); ClampBend(fL, hL, mL); }
            if (seatedR && wR > 0.001f) { hR.rotation = Quaternion.Slerp(hR.rotation, seatRotR, wR * seatWeight); Twist(fR, hR, relBR, wR * seatWeight); ClampBend(fR, hR, mR); }
            // curl gate: ONLY the releasing hand (w < 1), measured to the kept hand's bar line. A holding hand (w == 1) is always fully wrapped.
            bool relL = wL < 1f - holdRelease, relR = wR < 1f - holdRelease;   // Release under holdRelease (re-grab tail) counts as holding
            CurlGateL = relL && seatedL && !relR ? Gate(BarCentreL, BarCentreR, BarAxis(false)) : 1f;
            CurlGateR = relR && seatedR && !relL ? Gate(BarCentreR, BarCentreL, BarAxis(true)) : 1f;
            CurlL = (relL ? Mathf.Clamp01(wL * CurlGateL) : 1f) * weight; CurlR = (relR ? Mathf.Clamp01(wR * CurlGateR) : 1f) * weight;
            Vector3 hl = thumbHandleLine > 0.5f && seatedL && seatedR ? BarCentreR - BarCentreL : Vector3.zero; hl = hl.sqrMagnitude > 1e-6f ? hl.normalized : Vector3.zero;
            Hand(hL, tl, bl, tipL, fxL, oL, aL, CurlL, hl);
            Hand(hR, tr, br, tipR, fxR, oR, aR, CurlR, hl);
        }

        void Twist(Transform fore, Transform hand, Quaternion relBind, float w)
        {
            if (fore == null || forearmTwistShare <= 0.001f || w <= 0.001f) return;
            Vector3 axL = hand.localPosition; if (hand.parent != fore || axL.sqrMagnitude < 1e-10f) return; axL.Normalize();
            Quaternion dq = Quaternion.Inverse(fore.rotation) * hand.rotation * Quaternion.Inverse(relBind);
            Vector3 v = new Vector3(dq.x, dq.y, dq.z), p = axL * Vector3.Dot(v, axL);
            var tw = new Quaternion(p.x, p.y, p.z, dq.w); float m = Mathf.Sqrt(tw.x * tw.x + tw.y * tw.y + tw.z * tw.z + tw.w * tw.w);
            if (m < 1e-6f) return; tw = new Quaternion(tw.x / m, tw.y / m, tw.z / m, tw.w / m);
            if (tw.w < 0f) tw = new Quaternion(-tw.x, -tw.y, -tw.z, -tw.w);
            Quaternion keep = hand.rotation;
            fore.localRotation = fore.localRotation * Quaternion.Slerp(Quaternion.identity, tw, forearmTwistShare * w);
            hand.rotation = keep;
        }

        // swing clamp: angle(forearm dir, hand -> MiddleProximal) <= maxWristBendDeg (same metric as KarthikOverlay125 axes.txt)
        public float PreClampBendL { get; private set; } public float PreClampBendR { get; private set; }   // QA: wrist bend before the 35 deg clamp
        void ClampBend(Transform fore, Transform hand, Transform mid)
        {
            if (!fore || !mid || maxWristBendDeg >= 179f) return;
            Vector3 fd = (hand.position - fore.position).normalized, hd = (mid.position - hand.position).normalized;
            float b = Vector3.Angle(fd, hd); if (hand == hL) PreClampBendL = b; else PreClampBendR = b; if (b <= maxWristBendDeg) return;
            Vector3 k = Vector3.Cross(hd, fd); if (k.sqrMagnitude < 1e-10f) return;
            hand.rotation = Quaternion.AngleAxis(b - maxWristBendDeg, k.normalized) * hand.rotation;
        }

        static float LineDist(Vector3 p, Vector3 c, Vector3 a) { Vector3 v = p - c; return (v - a * Vector3.Dot(v, a)).magnitude; }

        void Hand(Transform hand, Transform[] t, Quaternion[] bind, Transform[] tip, Vector3[] fx, Vector3 o, Vector3 a, float k, Vector3 hl)
        {
            for (int i = 0; i < 15; i++) if (t[i]) t[i].localRotation = bind[i];   // fingers from bind every frame (clip fingers are flat/splayed)
            Vector3 c = hand.position + hand.rotation * o, ax = (hand.rotation * a).normalized;
            float rT0 = barRadius + glovePad + fingerRadius;
            for (int f = 0; f < 5; f++)
            {
                if (fx[f] == Vector3.zero) continue;
                Vector3 kx = (hand.rotation * fx[f]).normalized;   // fixed flex axis: invariant under rotations about itself, so valid for all 3 joints
                float[] lim = f == 4 ? thumbLimit : wrapLimit, rel = f == 4 ? relaxThumbDeg : relaxDeg;
                float rT = f == 4 ? rT0 : rT0 + fingerClearPad;
                bool roll = f == 4 && thumbAlongBar > 0f && k > 0.001f && t[3];
                Vector3 kFold = kx, pal = roll ? Vector3.ProjectOnPlane(t[3].position - c, ax).normalized : Vector3.zero;
                for (int j = 0; j < 3; j++)
                {
                    var b = t[f * 3 + j]; if (!b) continue;
                    Transform ch = j < 2 ? t[f * 3 + j + 1] : tip[f]; if (!ch) continue;
                    float wrap = 0f;
                    if (k > 0.001f)
                    {
                        Vector3 p = b.position, q = ch.position - p; float best = float.MaxValue, bestA = 0f;
                        if (roll)
                        {   // THUMB-v2: search axis blend (fold axis -> bar-parallel axis, both signs) x angle. A candidate is VALID only if every downstream
                            // joint, the tip and each segment midpoint (carried rigidly) stay >= rT - thumbSink from the bar axis (v1 only tested the child and
                            // stopped at the first inside sample, so a Thumb2 that started inside kept 0 deg and the IP joint sat 9-16 mm inside the bar).
                            // Among valid: child within the surface band -> maximise wrap from the palm side; else closest to the surface; none valid -> furthest out.
                            var ds = gripDs; ds.Clear(); Vector3 prev = p;
                            for (int jj = j + 1; jj <= 3; jj++) { Transform dn = jj < 3 ? t[f * 3 + jj] : tip[f]; if (!dn) continue; ds.Add((prev + dn.position) * 0.5f - p); ds.Add(dn.position - p); prev = dn.position; }
                            float bestW = -1f, bestErr = float.MaxValue, bestOut = -1f; Vector3 bestK = kFold; float errA = 0f, outA = 0f; Vector3 errK = kFold, outK = kFold;
                            foreach (float sg in ThumbSigns)
                            for (int bi = 0; bi <= 4; bi++)
                            {
                                Vector3 kk = Vector3.Slerp(kFold, sg * ax, bi * 0.25f * thumbAlongBar).normalized; if (kk.sqrMagnitude < 0.5f) continue;
                                for (float g = 0f; g <= lim[j]; g += 3f)
                                {
                                    var Q = Quaternion.AngleAxis(g, kk); Vector3 cp = p + Q * q; float r = LineDist(cp, c, ax), e = Mathf.Abs(r - rT), rmin = r;
                                    foreach (var d in ds) rmin = Mathf.Min(rmin, LineDist(p + Q * d, c, ax));
                                    if (hl != Vector3.zero) { rmin = Mathf.Min(rmin, LineDist(cp, c, hl)); foreach (var d in ds) rmin = Mathf.Min(rmin, LineDist(p + Q * d, c, hl)); }
                                    if (rmin < rT - thumbSink) { if (bestW < 0f && bestErr == float.MaxValue && rmin > bestOut) { bestOut = rmin; outA = g; outK = kk; } continue; }
                                    if (r <= rT + thumbBand) { float w = Vector3.Angle(pal, Vector3.ProjectOnPlane(cp - c, ax)); if (w > bestW) { bestW = w; bestA = g; bestK = kk; } }
                                    else if (bestW < 0f && e < bestErr) { bestErr = e; errA = g; errK = kk; }
                                }
                            }
                            if (bestW < 0f) { if (bestErr < float.MaxValue) { bestA = errA; bestK = errK; } else { bestA = outA; bestK = outK; } }
                            kx = bestK;
                        }
                        else if (fingerSeg > 0f)
                        {   // GRIP-WRAP-v1: the chord between joints sagged into the bar (child on rT, segment middle 10-15 mm inside). Close until ANY sample
                            // of this and the downstream segments would go inside rT, or the child reaches the surface band.
                            var ds = gripDs; ds.Clear(); Vector3 prev = p;
                            for (int jj = j + 1; jj <= 3; jj++) { Transform dn = jj < 3 ? t[f * 3 + jj] : tip[f]; if (!dn) continue; for (int s4 = 1; s4 <= 4; s4++) ds.Add(Vector3.Lerp(prev, dn.position, s4 * 0.25f) - p); prev = dn.position; }
                            for (float g = 0f; g <= lim[j]; g += 1f)
                            {
                                var Q = Quaternion.AngleAxis(g, kx); float rmin = float.MaxValue;
                                foreach (var d in ds) rmin = Mathf.Min(rmin, LineDist(p + Q * d, c, ax));
                                if (rmin < rT) break;
                                bestA = g; if (LineDist(p + Q * q, c, ax) <= rT + thumbBand) break;
                            }
                        }
                        else
                        for (float g = 0f; g <= lim[j]; g += 2f)
                        {
                            float r = LineDist(p + Quaternion.AngleAxis(g, kx) * q, c, ax);
                            if (r <= rT) { bestA = g; best = -1f; break; }
                            if (r < best) { best = r; bestA = g; }
                        }
                        wrap = bestA;
                    }
                    float ang = Mathf.Lerp(rel[j], fingerSeg > 0f && f < 4 ? wrap : Mathf.Max(wrap, rel[j]), k);
                    b.rotation = Quaternion.AngleAxis(ang, kx) * b.rotation;
                }
            }
        }
    }
}
