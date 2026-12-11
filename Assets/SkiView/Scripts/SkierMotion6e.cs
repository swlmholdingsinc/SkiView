using UnityEngine;

namespace SkiView
{
    /// <summary>SKIVIEW 6e fluid-motion pass (J1-J4, audit AUDIT-RIG-BIOMECHANICS-20261127, Ray/Justin footage specs). Pose layer only:
    /// runs once at the end of SkierRig.Drive (after EDGEHANDLE6N, before the last wrist cap) on the final 6d2n pose, plus one J3 release hook
    /// after the rig's release clock. Never reads or writes SkierSim / physics.
    /// Switches (env, read once, "0" = off, default on): SKIVIEW_MOTION6E (master: 0 = byte-for-byte 6d2n, no 6e code runs past the switch test),
    /// SKIVIEW_J1_CHAIN6E, SKIVIEW_J2_TRIANGLE6E, SKIVIEW_J3_REGRAB6E, SKIVIEW_J4_KNEES6E. One init line is logged.
    /// Python mirror (same constants, order, integrator, clamps): 6e-motion-work/verify/motion6e_core.py (const parity is checked).</summary>
    public static class Motion6e
    {
        // frame / fade
        public const float DT_MAX = 0.1f;
        public const float SUB_H = 1f / 120f;
        public const float MASTER_RATE = 4.0f;
        // J1 kinetic chain: omega (rad/s), zeta, max lag (deg) per segment, root -> head (pelvis hips, lumbar Spine, thorax Spine2, head Head)
        public const float J1_W_PELVIS = 30.0f;
        public const float J1_Z_PELVIS = 0.7f;
        public const float J1_MAX_PELVIS = 3.0f;
        public const float J1_W_LUMBAR = 24.0f;
        public const float J1_Z_LUMBAR = 0.62f;
        public const float J1_MAX_LUMBAR = 5.0f;
        public const float J1_W_THORAX = 20.0f;
        public const float J1_Z_THORAX = 0.58f;
        public const float J1_MAX_THORAX = 6.0f;
        public const float J1_W_HEAD = 16.0f;
        public const float J1_Z_HEAD = 0.62f;
        public const float J1_MAX_HEAD = 6.0f;
        public const float J1_NECK_SHARE = 0.5f;
        public const float J1_LOAD_STIFF = 1.0f;
        // J2 power triangle: hip flex under rope load, counter-rotation, scapular depression, elbow tuck
        public const float J2_FLEX_DEG = 11.0f;
        public const float J2_W_LOAD = 18.0f;
        public const float J2_LOAD_LO = 0.2f;
        public const float J2_LOAD_HI = 0.7f;
        public const float J2_Z_LOAD = 1.0f;
        public const float J2_CR_DEG = 6.0f;
        public const float J2_CR_PELVIS = 0.4f;
        public const float J2_W_CR = 8.0f;
        public const float J2_Z_CR = 0.9f;
        public const float J2_CR_PULL = -0.6f;
        public const float J2_SCAP_DEG = 5.0f;
        public const float J2_TUCK = 0.35f;
        // J3 load-cued release, free hand to the outside hip at the apex, hip-cued re-grab
        public const float J3_TPROXY_W = 8.0f;
        public const float J3_TPROXY_Z = 1.0f;
        public const float J3_TREL = 0.45f;
        public const float J3_REL_S = 0.2f;
        public const float J3_EARLY_TAU = 0.06f;
        public const float J3_REGRAB_M = 0.3f;
        public const float J3_REGRAB_S = 0.22f;
        public const float J3_HAND_W = 16.0f;
        public const float J3_HAND_Z = 0.85f;
        public const float J3_HOLD_OUT = 0.12f;
        public const float J3_HOLD_FWD = 0.05f;
        public const float J3_HOLD_W = 0.6f;
        // J4 independent front/rear knee springs: wake pulse, pre-turn sink, exit drive, guards
        public const float J4_W_FRONT = 16.0f;
        public const float J4_Z_FRONT = 0.45f;
        public const float J4_W_REAR = 14.0f;
        public const float J4_Z_REAR = 0.5f;
        public const float J4_KICK_FRONT = -7.0f;
        public const float J4_KICK_REAR = -6.0f;
        public const float J4_KICK_S = 0.12f;
        public const float J4_WAKE_L01 = 0.113f;
        public const float J4_KICK_OUT = -0.4f;
        public const float J4_SINK_DEG = 8.0f;
        public const float J4_SINK_T0 = 0.7f;
        public const float J4_SINK_T1 = 0.45f;
        public const float J4_SINK_T2 = 0.1f;
        public const float J4_SINK_T3 = 0.02f;
        public const float J4_DRIVE_FRONT = 2.0f;
        public const float J4_DRIVE_REAR = 4.0f;
        public const float J4_DRIVE_T0 = -0.04f;
        public const float J4_DRIVE_T1 = -0.12f;
        public const float J4_DRIVE_T2 = -0.3f;
        public const float J4_DRIVE_T3 = -0.45f;
        public const float J4_MAX_DEG = 12.0f;
        public const float J4_MAX_OFF_M = 0.06f;
        public const float J4_DLS = 0.05f;
        public const float J4_KNEE_MIN = 104.0f;
        public const float J4_GUARD_PAD = 2.0f;
        public const float J4_GUARD_FADE = 10.0f;
        public const float J4_RATE_DPS = 90.0f;
        static int sw = -1; static bool master, j1, j2, j3, j4;
        static bool Env(string n) { return System.Environment.GetEnvironmentVariable(n) != "0"; }
        static void Init()
        {
            if (sw >= 0) return; sw = 1;
            master = Env("SKIVIEW_MOTION6E"); j1 = Env("SKIVIEW_J1_CHAIN6E"); j2 = Env("SKIVIEW_J2_TRIANGLE6E"); j3 = Env("SKIVIEW_J3_REGRAB6E"); j4 = Env("SKIVIEW_J4_KNEES6E");
            Debug.Log("[SkiView] motion6e " + (master ? "ON" : "OFF (6d2n pose, byte-for-byte)") + " J1 chain " + (master && j1 ? "ON" : "OFF") + " J2 triangle " + (master && j2 ? "ON" : "OFF")
                + " J3 regrab " + (master && j3 ? "ON" : "OFF") + " J4 knees " + (master && j4 ? "ON" : "OFF")
                + " (SKIVIEW_MOTION6E, SKIVIEW_J1_CHAIN6E, SKIVIEW_J2_TRIANGLE6E, SKIVIEW_J3_REGRAB6E, SKIVIEW_J4_KNEES6E), 6e");
        }
        public static bool Master { get { Init(); return master; } }
        public static bool J1 { get { Init(); return master && j1; } }
        public static bool J2 { get { Init(); return master && j2; } }
        public static bool J3 { get { Init(); return master && j3; } }
        public static bool J4 { get { Init(); return master && j4; } }

        public static bool Finite(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
        public static bool Finite(Vector3 v) { return Finite(v.x) && Finite(v.y) && Finite(v.z); }
        public static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        public static float MinJerk(float x) { x = Mathf.Clamp01(x); return x * x * x * (10f + x * (-15f + 6f * x)); }
        /// <summary>0 outside, smoothstep up t0->t1 and down t2->t3 (also for a decreasing clock t0 > t1 > t2 > t3).</summary>
        public static float Window(float t, float t0, float t1, float t2, float t3)
        {
            if (t0 > t3) { t = -t; t0 = -t0; t1 = -t1; t2 = -t2; t3 = -t3; }
            return Smooth01((t - t0) / Mathf.Max(t1 - t0, 1e-6f)) * (1f - Smooth01((t - t2) / Mathf.Max(t3 - t2, 1e-6f)));
        }
        public static float QAngle(Quaternion q) { return Mathf.Rad2Deg * 2f * Mathf.Acos(Mathf.Min(1f, Mathf.Abs(q.w))); }
        /// <summary>Rotation q limited to maxDeg about its own axis (identity-anchored slerp).</summary>
        public static Quaternion ClampRot(Quaternion q, float maxDeg)
        {
            float ang = QAngle(q); if (ang <= maxDeg || ang < 1e-9f) return q;
            if (q.w < 0f) { q.x = -q.x; q.y = -q.y; q.z = -q.z; q.w = -q.w; }
            Vector3 ax = new Vector3(q.x, q.y, q.z); if (ax.sqrMagnitude < 1e-24f) return Quaternion.identity;
            return Quaternion.AngleAxis(maxDeg, ax.normalized);
        }
        public static Quaternion FromTo(Vector3 a, Vector3 b)
        {
            float na = a.magnitude, nb = b.magnitude; if (na < 1e-9f || nb < 1e-9f) return Quaternion.identity;
            float ang = Mathf.Rad2Deg * Mathf.Acos(Mathf.Clamp(Vector3.Dot(a, b) / (na * nb), -1f, 1f)); if (ang < 1e-6f) return Quaternion.identity;
            Vector3 ax = Vector3.Cross(a, b);
            if (ax.magnitude < 1e-9f) ax = Mathf.Abs(a.x) < 0.9f ? Vector3.Cross(a, Vector3.right) : Vector3.Cross(a, Vector3.up);
            return Quaternion.AngleAxis(ang, ax.normalized);
        }
        public static float KneeAng(Transform ul, Transform ll, Transform f) { return Vector3.Angle(ul.position - ll.position, f.position - ll.position); }
    }

    /// <summary>Implicit (backward-Euler) 2nd-order spring x'' = w^2 (T - x) - 2 z w x', substeps of at most SUB_H, dt clamped to [0, DT_MAX].
    /// A-stable for any step: NaN-free for every dt; a non-finite target is ignored (state held), a non-finite state resets to the target.</summary>
    public class Spring6e
    {
        public float w, z; public Vector3 x, v; public bool init; public int resets;
        public Spring6e(float w, float z) { this.w = w; this.z = z; }
        public void Snap(Vector3 T) { if (!Motion6e.Finite(T)) return; x = T; v = Vector3.zero; init = true; }
        public Vector3 Step(Vector3 T, float dt)
        {
            if (!Motion6e.Finite(T)) return x;
            if (!init) { Snap(T); return x; }
            dt = Mathf.Clamp(dt, 0f, Motion6e.DT_MAX); if (dt <= 0f) return x;
            int n = Mathf.Max(1, Mathf.CeilToInt(dt / Motion6e.SUB_H)); float h = dt / n, den = 1f + 2f * z * w * h + w * w * h * h;
            for (int i = 0; i < n; i++) { v = (v + h * w * w * (T - x)) / den; x = x + h * v; }
            if (!Motion6e.Finite(x) || !Motion6e.Finite(v)) { resets++; Snap(T); }
            return x;
        }
        public float Step1(float T, float dt) { return Step(new Vector3(T, 0f, 0f), dt).x; }
        public void Snap1(float T) { Snap(new Vector3(T, 0f, 0f)); }
    }

    /// <summary>Per-rig 6e state (springs + clocks). Mirrors motion6e_core.Motion6e (update / j3_release).</summary>
    public class Motion6eState
    {
        public const int PELVIS = 0, LUMBAR = 1, THORAX = 2, HEAD = 3, NSEG = 4;
        static readonly float[] W = { Motion6e.J1_W_PELVIS, Motion6e.J1_W_LUMBAR, Motion6e.J1_W_THORAX, Motion6e.J1_W_HEAD };
        static readonly float[] Z = { Motion6e.J1_Z_PELVIS, Motion6e.J1_Z_LUMBAR, Motion6e.J1_Z_THORAX, Motion6e.J1_Z_HEAD };
        public static readonly float[] MAX = { Motion6e.J1_MAX_PELVIS, Motion6e.J1_MAX_LUMBAR, Motion6e.J1_MAX_THORAX, Motion6e.J1_MAX_HEAD };
        public readonly Spring6e[] seg = new Spring6e[NSEG];
        public readonly Quaternion[] Hq = new Quaternion[NSEG]; readonly float[] hy = new float[NSEG]; readonly bool[] hySet = new bool[NSEG];
        public readonly Spring6e load = new Spring6e(Motion6e.J2_W_LOAD, Motion6e.J2_Z_LOAD), cr = new Spring6e(Motion6e.J2_W_CR, Motion6e.J2_Z_CR);
        public readonly Spring6e tp = new Spring6e(Motion6e.J3_TPROXY_W, Motion6e.J3_TPROXY_Z), hand = new Spring6e(Motion6e.J3_HAND_W, Motion6e.J3_HAND_Z);
        public readonly Spring6e kF = new Spring6e(Motion6e.J4_W_FRONT, Motion6e.J4_Z_FRONT), kR = new Spring6e(Motion6e.J4_W_REAR, Motion6e.J4_Z_REAR);
        public float master; float lastLat = float.NaN, kT = -1f, kG; public int handSide; public bool dPrevSet; public float dPrevF, dPrevR;
        float tpPeak, tpPrev, onset = 0.90f, prevBase, relT = -1f, rgT = -1f, rel; bool armed;
        public int NanResets { get { int n = load.resets + cr.resets + tp.resets + hand.resets + kF.resets + kR.resets; for (int i = 0; i < NSEG; i++) n += seg[i].resets; return n; } }
        public Motion6eState() { for (int i = 0; i < NSEG; i++) { seg[i] = new Spring6e(W[i], Z[i]); Hq[i] = Quaternion.identity; } }

        /// <summary>Springs only. ups/fws: base world +Y / +Z of hips, Spine, Spine2, Head before any 6e write.</summary>
        public void Update(Vector3[] ups, Vector3[] fws, float pullFloorW, float apexW, float ballTau, float lat01, float kneeF, float kneeR, float dt, bool active, bool snap)
        {
            if (snap) master = active ? 1f : 0f; else master = Mathf.Clamp01(master + (active ? 1f : -1f) * Motion6e.MASTER_RATE * Mathf.Max(dt, 0f));
            for (int k = 0; k < NSEG; k++)
            {   // per-segment heading frame (yaw of the segment's own +Z): pure yaw never reads as lag
                Vector3 f = fws[k]; if (f.x * f.x + f.z * f.z > 1e-6f) { hy[k] = Mathf.Atan2(f.x, f.z); hySet[k] = true; } else if (!hySet[k]) hy[k] = 0f;
                Hq[k] = Quaternion.AngleAxis(hy[k] * Mathf.Rad2Deg, Vector3.up);
            }
            float stiff = 1f + Motion6e.J1_LOAD_STIFF * Mathf.Clamp01(load.x.x);   // stacked under rope load: segments couple tighter
            for (int k = 0; k < NSEG; k++)
            {
                Vector3 dloc = Quaternion.Inverse(Hq[k]) * ups[k]; seg[k].w = W[k] * stiff;
                if (snap || !seg[k].init) seg[k].Snap(dloc); else seg[k].Step(dloc, dt);
            }
            float crT = apexW + Motion6e.J2_CR_PULL * pullFloorW, ldT = Motion6e.Smooth01((pullFloorW - Motion6e.J2_LOAD_LO) / (Motion6e.J2_LOAD_HI - Motion6e.J2_LOAD_LO));
            if (!Motion6e.Finite(pullFloorW)) ldT = float.NaN;   // Smooth01 would clamp NaN to a value: hold instead (Python: non-finite target ignored)
            if (snap) { load.Snap1(ldT); cr.Snap1(crT); } else { load.Step1(ldT, dt); cr.Step1(crT, dt); }
            int kd = 0;   // wake-line crossing: +1 inbound (into the wakes) = compression pulse, -1 outbound (off the 2nd wake) = small extension pop
            if (Motion6e.Finite(lat01) && Motion6e.Finite(lastLat) && dt > 0f && (lastLat - Motion6e.J4_WAKE_L01) * (lat01 - Motion6e.J4_WAKE_L01) < 0f) kd = lat01 < lastLat ? 1 : -1;
            if (Motion6e.Finite(lat01)) lastLat = lat01;
            if (kd != 0) { kG = kd > 0 ? 1f : Motion6e.J4_KICK_OUT; kT = 0f; }   // smooth Hann force pulse (no velocity step -> no jerk spike)
            float pulse = 0f;
            if (kT >= 0f) { pulse = kG * 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * Mathf.Min(1f, kT / Motion6e.J4_KICK_S))); kT += Mathf.Max(dt, 0f); if (kT > Motion6e.J4_KICK_S) kT = -1f; }
            bool bv = Motion6e.Finite(ballTau);
            float sink = bv ? Motion6e.Window(ballTau, Motion6e.J4_SINK_T0, Motion6e.J4_SINK_T1, Motion6e.J4_SINK_T2, Motion6e.J4_SINK_T3) : 0f;
            float drv = bv ? Motion6e.Window(ballTau, Motion6e.J4_DRIVE_T0, Motion6e.J4_DRIVE_T1, Motion6e.J4_DRIVE_T2, Motion6e.J4_DRIVE_T3) : 0f;
            float tF = -Motion6e.J4_SINK_DEG * sink + Motion6e.J4_DRIVE_FRONT * drv + Motion6e.J4_KICK_FRONT * pulse;
            float tR = -Motion6e.J4_SINK_DEG * sink + Motion6e.J4_DRIVE_REAR * drv + Motion6e.J4_KICK_REAR * pulse;
            if (Motion6e.Finite(kneeF)) tF = Mathf.Max(tF, Mathf.Min(0f, Motion6e.J4_KNEE_MIN + Motion6e.J4_GUARD_PAD - kneeF));   // guard on the TARGET (spring-smoothed)
            if (Motion6e.Finite(kneeR)) tR = Mathf.Max(tR, Mathf.Min(0f, Motion6e.J4_KNEE_MIN + Motion6e.J4_GUARD_PAD - kneeR));
            if (snap) { kF.Snap1(tF); kR.Snap1(tR); } else { kF.Step1(tF, dt); kR.Step1(tR, dt); }
        }

        /// <summary>J3: base releaseW (after every rig clock incl. POSE-FIX) -> 6e releaseW. Load-cued release (rope-tension proxy carve^2 falling
        /// after the inbound peak), may lead the base onset by at most J3_EARLY_TAU of ball clock; hip-cued re-grab (free hip within J3_REGRAB_M
        /// of the bar after the ball); min-jerk shaped; never holds the hand off the bar after the base re-grabbed.</summary>
        public float J3Release(float baseRel, float carve, float inbound, float ballTau, float hipBarDist, float dt)
        {
            if (!Motion6e.J3) return baseRel;
            if (dt <= 0f) return relT >= 0f ? rel : baseRel;
            float tpv = tp.Step1(carve * carve, dt), dtp = (tpv - tpPrev) / dt; tpPrev = tpv;
            if (inbound >= 0.99f) { tpPeak = Mathf.Max(tpPeak, tpv); armed = true; }
            bool valid = Motion6e.Finite(ballTau);
            if (valid && ballTau > 0f && baseRel > 1e-3f && prevBase <= 1e-3f) onset = ballTau;   // learn the base onset (ball clock)
            prevBase = baseRel;
            bool cue = armed && tpv < Motion6e.J3_TREL * tpPeak && dtp < 0f && inbound < 0.5f && valid && ballTau > 0f && ballTau <= onset + Motion6e.J3_EARLY_TAU;
            if (relT < 0f && (cue || baseRel > 1e-3f)) relT = 0f; else if (relT >= 0f) relT += dt;
            if (relT >= 0f && rgT < 0f && valid && ballTau < 0f && (hipBarDist < Motion6e.J3_REGRAB_M || baseRel < 1f - 1e-3f)) rgT = 0f; else if (rgT >= 0f) rgT += dt;
            float o = relT >= 0f ? Motion6e.MinJerk(relT / Motion6e.J3_REL_S) : 0f;
            if (rgT >= 0f) { o *= 1f - Motion6e.MinJerk(rgT / Motion6e.J3_REGRAB_S); if (baseRel < 1f - 1e-3f) o = Mathf.Min(o, baseRel); }
            if (rgT > Motion6e.J3_REGRAB_S && baseRel <= 1e-3f) { relT = -1f; rgT = -1f; armed = false; tpPeak = 0f; o = 0f; }
            if (valid && ballTau > 0f && relT < 0f) o = 0f;
            rel = o; return o;
        }

        /// <summary>J4 offset after the guards: |d| <= J4_MAX_DEG; extra flexion fades out continuously over J4_GUARD_FADE deg above J4_KNEE_MIN.</summary>
        public static float KneeGuard(float d, float k0)
        {
            d = Mathf.Clamp(d, -Motion6e.J4_MAX_DEG, Motion6e.J4_MAX_DEG);
            if (d < 0f) d *= Motion6e.Smooth01((k0 - Motion6e.J4_KNEE_MIN) / Motion6e.J4_GUARD_FADE);
            return d;
        }

        /// <summary>World pelvis offset p so the front/rear knee angles change by dF/dR deg with the ankles fixed: |hip_i + p - ank_i| = law-of-cosines
        /// length for (k0_i + d_i) on the fixed bone lengths; 3 damped Gauss-Newton steps (lambda^2 = J4_DLS), |p| <= J4_MAX_OFF_M.</summary>
        public static Vector3 PelvisOffset(Transform lUL, Transform lLL, Transform lF, Transform rUL, Transform rLL, Transform rF, Vector3 ankF, Vector3 ankR, float dF, float dR)
        {
            Vector3 h0 = lUL.position, h1 = rUL.position; float w0 = Want(lUL, lLL, lF, dF), w1 = Want(rUL, rLL, rF, dR); Vector3 p = Vector3.zero;
            for (int it = 0; it < 3; it++)
            {
                Vector3 v0 = h0 + p - ankF, v1 = h1 + p - ankR; float n0 = v0.magnitude, n1 = v1.magnitude;
                Vector3 j0 = v0 / Mathf.Max(n0, 1e-9f), j1 = v1 / Mathf.Max(n1, 1e-9f); float r0 = w0 - n0, r1 = w1 - n1;
                float a = Vector3.Dot(j0, j0) + Motion6e.J4_DLS, b = Vector3.Dot(j0, j1), d = Vector3.Dot(j1, j1) + Motion6e.J4_DLS, det = a * d - b * b;
                if (Mathf.Abs(det) < 1e-12f) break;
                float y0 = (d * r0 - b * r1) / det, y1 = (a * r1 - b * r0) / det; p += j0 * y0 + j1 * y1;
            }
            float n = p.magnitude; if (n > Motion6e.J4_MAX_OFF_M) p *= Motion6e.J4_MAX_OFF_M / n;
            return Motion6e.Finite(p) ? p : Vector3.zero;
        }
        static float Want(Transform ul, Transform ll, Transform f, float dd)
        {
            float a = Vector3.Distance(ul.position, ll.position), b = Vector3.Distance(f.position, ll.position), k1 = Mathf.Clamp(Motion6e.KneeAng(ul, ll, f) + dd, 30f, 179f);
            return Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * Mathf.Cos(k1 * Mathf.Deg2Rad)));
        }
    }
}
