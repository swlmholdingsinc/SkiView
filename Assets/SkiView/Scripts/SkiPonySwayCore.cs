// STAGED, NOT APPLIED. r12 LINNET card-ponytail sway: the pure math (Sol Park, Sat Dec 5 2026; Justin Hale ask, Holly 12:35 AM CT steer).
// No UnityEngine: floats only, so the box tests compile this exact file (tests/PonySwayTests.cs). Unity glue = SkiViewGame.PonySway12.cs.
//
// DATA (units metres / seconds; "head space" = mixamorig:Head bone local, +Y up the head, +Z forward, X mirrored by the FBX import so every constant is X-symmetric):
//   State  : tip offset x[3] (head space), its velocity v[3], last pivot world position p[3], last pivot world velocity w[3],
//            static-gravity-in-head reference g[3] (low-pass). 15 floats + 2 flags. Hot every frame; one struct, no heap.
//   Input  : pivot world position (the tie point = Head.TransformPoint(Tie), so head ROTATION moves it too), head world axes (X,Y,Z as world vectors), dt.
//   Output : tip offset in head space, |o| < P.MaxOffset, perpendicular to the authored strand axis (so the strand length is preserved to first order). Soft-sat is identity below SoftKnee (40 mm), then a C1 tanh ease into MaxOffset (60 mm) so the tip does not pin on the ceiling.
// MODEL: the strand is a pendulum hung from the tie. The pivot accelerates (head carve, landing jolt, rotation about the neck) so the strand's rest
//   direction becomes the "effective gravity" ge = g - a_pivot, read in head space. The reference is the STATIC gravity direction in head space,
//   low-passed (TauRef): a head that tilts and stays tilted relaxes back to Holly's authored pose, while a sustained acceleration (a carve) holds the
//   strand out for as long as it lasts, to the outside of the turn. A damped spring (exact closed form: stable at ANY dt) follows the target
//   xeq = Gain * Length * perp(ge/g - gref),  perp = remove the component along the authored strand axis.
// INVARIANTS (asserted by tests): output finite; |o| <= MaxOffset; zero input motion -> zero output; after motion stops it settles to ~0 (within ~TauRef);
//   dt <= 0 / NaN changes nothing; a non-finite pivot or a teleport resets (never propagates NaN); zero allocation (value types only).
// Cost: ~130 flops + 1 exp + 1 sin + 1 cos + 1 sqrt + up to 2 tanh per frame, ONE skier. No per-vertex CPU work; the GPU cost is in SkiViewAnisoHair.shader.
// Soft-sat lives here (once, on the tip vector). The shader only scales that already-eased vector by w*w; it must not apply the curve again.
using System;

namespace SkiView
{
    public static class SkiPonySwayCore
    {
        public const string Env = "SKIVIEW_PONYSWAY", Arg = "ponysway";   // 0/off/false = kill switch; dev env + URL/CLI; release APK via SetPonySwayOverride (CP1 reader)

        /// <summary>Per-athlete geometry (head space) + feel. Defaults = LINNET r2 (fitted on the real MH_LINNET_Hair.fbx, see PROPOSAL.md section 3).</summary>
        public struct Params
        {
            public float TieX, TieY, TieZ;        // pivot: where the ponytail leaves the head (authored tie)
            public float AxisX, AxisY, AxisZ;     // tie -> tip (NOT unit; |axis| = strand length L)
            public float StartT;                  // distance-weight source only: fraction of L that stays rigid below the tie (nape cards end at 0.43, so 0.35 + lateral gate = 0 on them)
            public float LatLo, LatHi;            // distance-weight source only: lateral gate in metres, 1 below LatLo, 0 above LatHi
            public float FreqHz, Zeta;            // spring: natural frequency, damping ratio (clamped to 0.05..0.95, underdamped)
            public float Gain, MaxOffset;         // fraction of geometric swing used; hard bound on tip offset (m)
            public float SoftKnee;                 // soft-sat starts here (m); identity below, C1 tanh ease into MaxOffset (Justin 12:56 AM CT)
            public float AccelMax, TauRef;        // clamp on |pivot accel| (m/s^2); how fast a sustained head tilt relaxes to the authored pose (s)
            public float DtReset, TeleSpeed;      // dt above this (s) or pivot speed above this (m/s) = discontinuity -> reset
        }
        public static Params Linnet()
        {
            return new Params
            {
                TieX = 0f, TieY = 0.101f, TieZ = -0.120f,
                AxisX = 0f, AxisY = -0.240f, AxisZ = -0.033f,
                StartT = 0.35f, LatLo = 0.040f, LatHi = 0.060f,
                FreqHz = 1.6f, Zeta = 0.6f,
                Gain = 0.30f, MaxOffset = 0.06f, SoftKnee = 0.040f,
                AccelMax = 35f, TauRef = 1.5f,
                DtReset = 0.25f, TeleSpeed = 80f,
            };
        }

        public struct State
        {
            public float X0, X1, X2, V0, V1, V2;       // tip offset / velocity, head space
            public float P0, P1, P2;                   // last pivot, world
            public float W0, W1, W2;                   // last pivot velocity, world
            public float G0, G1, G2;                   // gravity-in-head reference (low-pass)
            public bool Primed, HaveVel;
        }
        public static void Reset(ref State s) { s = default(State); }

        public static bool Finite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }

        /// <summary>One frame. Writes the head-space tip offset to o0..o2. axes: head local X/Y/Z as world vectors (orthonormal, as Transform.rotation gives).</summary>
        public static void Step(ref State s, in Params P, float dt,
            float px, float py, float pz,
            float xx, float xy, float xz, float yx, float yy, float yz, float zx, float zy, float zz,
            out float o0, out float o1, out float o2)
        {
            o0 = s.X0; o1 = s.X1; o2 = s.X2;
            if (!(dt > 1e-5f)) return;                                                   // paused / zero / NaN dt: change nothing
            if (!(Finite(px) && Finite(py) && Finite(pz) && Finite(xx + xy + xz + yx + yy + yz + zx + zy + zz) && dt < 1e6f))
            { Reset(ref s); o0 = o1 = o2 = 0f; return; }
            const float G = 9.81f;
            if (dt > P.DtReset) { Reset(ref s); o0 = o1 = o2 = 0f; }                                      // hitch / tab-away: re-prime instead of inventing a huge acceleration
            float wx = 0f, wy = 0f, wz = 0f, ax = 0f, ay = 0f, az = 0f; bool tele = false;
            if (s.Primed)
            {
                float inv = 1f / dt;
                wx = (px - s.P0) * inv; wy = (py - s.P1) * inv; wz = (pz - s.P2) * inv;
                tele = wx * wx + wy * wy + wz * wz > P.TeleSpeed * P.TeleSpeed;           // respawn / replay seek / origin shift
                if (!tele && s.HaveVel) { ax = (wx - s.W0) * inv; ay = (wy - s.W1) * inv; az = (wz - s.W2) * inv; }
            }
            if (tele) { Reset(ref s); o0 = o1 = o2 = 0f; }
            if (tele || !s.Primed)
            {
                s.P0 = px; s.P1 = py; s.P2 = pz; s.Primed = true; s.HaveVel = false;
                float gx = xy * -1f, gy = yy * -1f, gz = zy * -1f;                         // world down in head space = (-X.y, -Y.y, -Z.y)
                s.G0 = gx; s.G1 = gy; s.G2 = gz;
                return;
            }
            float a2 = ax * ax + ay * ay + az * az, am = P.AccelMax;
            if (a2 > am * am) { float k = am / (float)Math.Sqrt(a2); ax *= k; ay *= k; az *= k; }
            // effective gravity ge = (0,-G,0) - a ; in head space e_i = ge . axis_i / G
            float ex = ((0f - ax) * xx + (-G - ay) * xy + (0f - az) * xz) / G;
            float ey = ((0f - ax) * yx + (-G - ay) * yy + (0f - az) * yz) / G;
            float ez = ((0f - ax) * zx + (-G - ay) * zy + (0f - az) * zz) / G;
            float kr = 1f - (float)Math.Exp(-dt / Math.Max(P.TauRef, 1e-3f));
            s.G0 += (-xy - s.G0) * kr; s.G1 += (-yy - s.G1) * kr; s.G2 += (-zy - s.G2) * kr;   // reference follows STATIC gravity in head space only
            float d0 = ex - s.G0, d1 = ey - s.G1, d2 = ez - s.G2;
            // perp to the authored strand axis, scaled by strand length * gain; soft-saturated so the target never exceeds MaxOffset
            float L2 = P.AxisX * P.AxisX + P.AxisY * P.AxisY + P.AxisZ * P.AxisZ;
            float Lq = (float)Math.Sqrt(L2); float il = 1f / Math.Max(Lq, 1e-6f);
            float rx = P.AxisX * il, ry = P.AxisY * il, rz = P.AxisZ * il;
            float dr = d0 * rx + d1 * ry + d2 * rz;
            float t0 = (d0 - dr * rx) * P.Gain * Lq, t1 = (d1 - dr * ry) * P.Gain * Lq, t2 = (d2 - dr * rz) * P.Gain * Lq;
            float m = P.MaxOffset, tm2 = t0 * t0 + t1 * t1 + t2 * t2;
            ScaleTo(SoftSat((float)Math.Sqrt(tm2), P.SoftKnee, m), ref t0, ref t1, ref t2);   // C1 knee (identity below SoftKnee, tanh ease into MaxOffset)
            // exact underdamped spring step toward the (held) target
            float zt = Math.Min(Math.Max(P.Zeta, 0.05f), 0.95f), w = 6.2831853f * Math.Max(P.FreqHz, 0.05f);
            float wd = w * (float)Math.Sqrt(1f - zt * zt), zw = zt * w, e = (float)Math.Exp(-zw * dt);
            float c = (float)Math.Cos(wd * dt), sn = (float)Math.Sin(wd * dt), w2 = w * w;
            Spring(ref s.X0, ref s.V0, t0, e, c, sn, wd, zw, w2);
            Spring(ref s.X1, ref s.V1, t1, e, c, sn, wd, zw, w2);
            Spring(ref s.X2, ref s.V2, t2, e, c, sn, wd, zw, w2);
            s.P0 = px; s.P1 = py; s.P2 = pz; s.W0 = wx; s.W1 = wy; s.W2 = wz; s.HaveVel = true;
            // never let NaN live in the state; with a knee, ease the state (and velocity) with the same C1 curve so overshoot does not pin on MaxOffset.
            // SoftKnee <= 0 keeps the previous behaviour: sat the target only, hard-bound the output (used by the dwell comparison).
            if (!(Finite(s.X0 + s.X1 + s.X2 + s.V0 + s.V1 + s.V2 + s.G0 + s.G1 + s.G2))) { Reset(ref s); o0 = o1 = o2 = 0f; return; }
            if (P.SoftKnee > 0f)
            {
                float sk = ScaleTo(SoftSat((float)Math.Sqrt(s.X0 * s.X0 + s.X1 * s.X1 + s.X2 * s.X2), P.SoftKnee, m), ref s.X0, ref s.X1, ref s.X2);
                s.V0 *= sk; s.V1 *= sk; s.V2 *= sk;
            }
            float n2 = s.X0 * s.X0 + s.X1 * s.X1 + s.X2 * s.X2;                          // belt: hard bound (the C1 curve stays at or below max)
            float lim = n2 > m * m ? m / (float)Math.Sqrt(n2) : 1f;
            o0 = s.X0 * lim; o1 = s.X1 * lim; o2 = s.X2 * lim;
        }
        static void Spring(ref float x, ref float v, float target, float e, float c, float sn, float wd, float zw, float w2)
        {
            float y = x - target, a = (v + zw * y) / wd;
            x = target + e * (y * c + a * sn);
            v = e * (v * c - (zw * v + w2 * y) / wd * sn);
        }


        /// <summary>C1, odd, strictly increasing soft ceiling. Identity on [0, knee]; above the knee,
        /// knee + (max-knee)*tanh((r-knee)/(max-knee)), which matches value and first derivative (= 1) at the knee and approaches max but never reaches it.
        /// SoftKnee &lt;= 0 uses the previous formula r*max/sqrt(r^2+max^2) (comparison / rollback only).</summary>
        public static float SoftSat(float r, float knee, float max)
        {
            if (!(Finite(r) && Finite(knee) && Finite(max))) return 0f;
            if (r <= 0f || !(max > 0f)) return 0f;
            if (knee > 0f && knee < max)
            {
                if (r <= knee) return r;
                float span = max - knee;
                return knee + span * (float)Math.Tanh((r - knee) / span);
            }
            return r * max / (float)Math.Sqrt(r * r + max * max);
        }
        /// <summary>Scale (x,y,z) so its length equals want. Returns the scale factor (1 if the vector is ~0).</summary>
        public static float ScaleTo(float want, ref float x, ref float y, ref float z)
        {
            float r = (float)Math.Sqrt(x * x + y * y + z * z);
            if (!(r > 1e-12f) || !Finite(want)) return 1f;
            float k = want / r; x *= k; y *= k; z *= k; return k;
        }

        // ---- distance weight (the Holly-r3-less fallback). The SHADER uses the same formulas on the GPU; this copy is for tests / the offline preview.
        /// <summary>Weight 0..1 at a head-space point: 0 on cap / hairline / nape cards, 0..1 down the ponytail (before the w*w bend shaping in the shader).</summary>
        public static float DistanceWeight(in Params P, float hx, float hy, float hz)
        {
            float qx = hx - P.TieX, qy = hy - P.TieY, qz = hz - P.TieZ;
            float L2 = P.AxisX * P.AxisX + P.AxisY * P.AxisY + P.AxisZ * P.AxisZ;
            float t = (qx * P.AxisX + qy * P.AxisY + qz * P.AxisZ) / L2;
            float lat = (float)Math.Sqrt(Math.Max(qx * qx + qy * qy + qz * qz - t * t * L2, 0f));
            float a = Math.Min(Math.Max((t - P.StartT) / (1f - P.StartT), 0f), 1f);
            float b = Math.Min(Math.Max((P.LatHi - lat) / (P.LatHi - P.LatLo), 0f), 1f);
            return a * b;
        }
    }
}
