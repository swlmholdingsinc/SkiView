// SkiCamPolishCore: pure C# math for the W3-07 Camera Polish Pack (Sol, Wave 3 P1, Fri Dec 11 2026 CT).
// Compiled only with SKIVIEW_CAM_POLISH. No UnityEngine: every function here is box-testable and deterministic.
// Data (all hot fields are floats on one small class; no arrays touched per frame except the cold vignette / label builders):
//   clearance  ClearDist  m, -1 = free (camera exactly where the game put it), Hold s
//   trick cam  TPos/TLook m (+ velocities), TBlend 0..1, cycle position 0..CamCycle (0 = Trick Chase)
//   carve FOV  Fov deg 0..MaxBoostDeg (+ velocity)
//   impulse    ImpY m (|ImpY| <= ImpMaxY), ImpV m/s, fixed 1/240 s substeps (<= 60 per frame)
//   vignette   VigT s since the last splash (>= VigDur = idle), VigK 0..1 strength
// Invariants (asserted by tests): ReducedMotion => Fov == 0, ImpY == 0, ImpV == 0; free clearance => output distance == desired bit-exact;
// every output finite for any input (NaN / Inf inputs reset the state and pass the game's pose through).
#if SKIVIEW_CAM_POLISH
namespace SkiView.CamPolish
{
    public struct CpV3
    {
        public float X, Y, Z;
        public CpV3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public bool Finite => CamPolishCore.Finite(X) && CamPolishCore.Finite(Y) && CamPolishCore.Finite(Z);
    }

    public sealed class CamPolishCore
    {
        // ---- feature bits (runtime switches; all on by default when the define is compiled) ----
        public const int F_CLEAR = 1, F_TRICK = 2, F_FOV = 4, F_IMPULSE = 8, F_LINES = 16, F_VIGNETTE = 32, F_ALL = 63;

        // ---- 1. obstacle spherecast clearance (brief: radius 0.35 m, smooth pull-in, gentle recovery, zero jitter) ----
        public const float ClearRadius = 0.35f, SoftMargin = 0.25f, MinDist = 0.6f, TauIn = 0.08f, TauOut = 0.60f, HoldS = 0.25f;
        public const float WaterClear = 0.3f, GroundClear = 0.5f, PivotUp = 1.2f, CutJumpM = 20f;
        // ---- 2. Trick Chase (brief: ~6.2 m aft, 2.3 m high, slight bias toward the skier's lateral offset) ----
        public const float TrickBack = 6.2f, TrickHeight = 2.3f, TrickLatShare = 0.35f, TrickLatMax = 3f, TrickLookUp = 1.05f, TrickLookLead = 1.5f;
        public const float TrickFov = 58f, TrickPosTau = 0.10f, TrickPosTauRm = 0.18f, TrickLookTau = 0.07f, TrickLookTauRm = 0.14f, TrickBlendS = 0.7f;
        // ---- 3. carve-load FOV (+0..+3 deg at the 52 deg reference lens) + wake micro impulse; both exactly 0 under ReducedMotion ----
        public const float MaxBoostDeg = 3f, RefFov = 52f, LeanLo = 18f, LeanHi = 40f, FovAttack = 0.18f, FovRelease = 0.45f, JumpCutBoost = 0.8f;
        public const float ImpHz = 7f, ImpZeta = 0.55f, ImpBase = 0.012f, ImpGain = 0.03f, ImpMaxY = 0.06f, ImpStep = 1f / 240f;
        public const int ImpMaxSub = 60;
        /// <summary>First-dip / (v0 / omega) of the 240 Hz semi-implicit integrator below for zeta 0.55 (analytic continuous value 0.5216; the
        /// fixed-step scheme damps a little more, measured 0.430).</summary>
        public const float ImpPeak = 0.430f;
        // ---- 4. first-person splash beat (brief: 0.4 s droplet / blur vignette on wake-spray hits and Mode.Fallen) ----
        public const float VigDur = 0.4f, VigAttack = 0.06f, VigMaxA = 0.55f, VigMaxARm = 0.35f, VigSprayMin = 0.25f, VigFall = 1f, VigSprayGain = 0.6f;
        // ---- 5. broadcast jump water distance lines (brief: 50 m, 60 m, gold PB line when a PB exists) ----
        public const float LipOffset = 2.1f, LineHalfSpan = 10f, LineWidth = 0.22f, LineY = 0.03f, PbMin = 5f, PbMax = 150f;
        public const int LineSegs = 48, MaxLines = 3, KIND_MARK = 0, KIND_PB = 1;
        static readonly float[] Marks = { 50f, 60f };

        public static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static float Clamp01(float v) => v > 0f ? (v < 1f ? v : 1f) : 0f;   // NaN -> 0
        public static float Clamp(float v, float lo, float hi) => v > lo ? (v < hi ? v : hi) : lo;
        /// <summary>Frame-rate independent exponential follow share for step dt and time constant tau (0..1).</summary>
        public static float Follow(float dt, float tau) => tau <= 0f ? 1f : 1f - (float)System.Math.Exp(-dt / tau);
        public static float SafeDt(float dt) => Finite(dt) && dt > 0f ? (dt < 0.25f ? dt : 0.25f) : 0f;

        /// <summary>"0/off/false/no" -> false, "1/on/true/yes" -> true, anything else -> def.</summary>
        public static bool ParseOnOff(string s, bool def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            string v = s.Trim().ToLowerInvariant();
            if (v == "0" || v == "off" || v == "false" || v == "no") return false;
            if (v == "1" || v == "on" || v == "true" || v == "yes") return true;
            return def;
        }
        /// <summary>Master switch: default on; env SKIVIEW_CAM_POLISH overrides; ?campolish= / -campolish wins.</summary>
        public static bool ResolveMaster(string env, string arg) => ParseOnOff(arg, ParseOnOff(env, true));
        /// <summary>Per-feature bit: cleared when its switch reads off.</summary>
        public static int ApplySwitch(int flags, int bit, string arg) => ParseOnOff(arg, true) ? flags : flags & ~bit;

        // ================= 1. clearance =================
        public float ClearDist = -1f, Hold;
        public void ResetClear() { ClearDist = -1f; Hold = 0f; }

        /// <summary>One frame of camera clearance. desired = pivot -> wanted camera distance; hit = sphere-centre distance at the first
        /// blocking hit along that ray (+Inf / >= desired = clear). Returns the distance to place the camera at. Never more than the hard
        /// limit (the sphere touching the obstacle), eases in TauIn toward a 0.25 m softer limit, holds 0.25 s, then recovers over TauOut.
        /// Returns desired exactly when nothing blocks and recovery is complete.</summary>
        public float StepClearance(float desired, float hit, float dt, bool reduced)
        {
            if (!Finite(desired) || desired <= MinDist || float.IsNaN(hit) || !Finite(dt) || dt < 0f) { ResetClear(); return desired; }
            dt = SafeDt(dt);
            float hard = hit < desired ? (hit > MinDist ? hit : MinDist) : desired;
            float soft = hit - SoftMargin < desired ? Clamp(hit - SoftMargin, MinDist, desired) : desired;
            if (ClearDist < 0f) { if (hit >= desired) return desired; ClearDist = desired; }
            if (ClearDist > desired) ClearDist = desired;
            if (soft < ClearDist) { ClearDist += (soft - ClearDist) * Follow(dt, TauIn); Hold = HoldS; }
            else if (Hold > 0f) Hold -= dt;
            else ClearDist += (soft - ClearDist) * Follow(dt, reduced ? TauOut * 1.5f : TauOut);
            if (ClearDist > hard) ClearDist = hard;
            if (hit >= desired && Hold <= 0f && desired - ClearDist < 0.005f) { ClearDist = -1f; return desired; }   // fully recovered: exact pass-through
            return ClearDist;
        }
        /// <summary>Final height clamp: at least 0.3 m over the water and 0.5 m over the terrain heightfield.</summary>
        public static float ClampY(float y, float waterY, float groundY)
        {
            if (!Finite(y)) return y;
            float lo = Finite(waterY) ? waterY + WaterClear : y;
            if (Finite(groundY) && groundY + GroundClear > lo) lo = groundY + GroundClear;
            return y > lo ? y : lo;
        }

        // ================= 2. Trick Chase =================
        public CpV3 TPos, TPosVel, TLook, TLookVel; public float TBlend; public bool TInit;
        int cycPos, lastCam = int.MinValue; bool lastTrick;
        public int CyclePos => cycPos;

        /// <summary>Trick Chase is the default view of a Tricks round and one stop of the CAM / C / RB cycle (read-only on camMode):
        /// round start = Trick Chase; each camMode change the player makes moves one stop; after cycleLen changes it is Trick Chase again.</summary>
        public bool TrickWanted(bool trickMode, int camMode, bool playerCam, int cycleLen)
        {
            if (!trickMode) { lastTrick = false; lastCam = camMode; cycPos = 0; return false; }
            if (!lastTrick) { lastTrick = true; cycPos = 0; lastCam = camMode; }
            else if (camMode != lastCam) { cycPos = (cycPos + 1) % (cycleLen < 1 ? 2 : cycleLen + 1); lastCam = camMode; }
            return playerCam && cycPos == 0;
        }

        /// <summary>Trick Chase framing target: 6.2 m aft along the boat heading, 2.3 m up, 35% of the skier's lateral offset (max 3 m) toward
        /// the wake side he is on; aim 1.05 m up, 1.5 m ahead (wake table centred).</summary>
        public static void TrickTarget(CpV3 skier, float fx, float fz, float lat, out CpV3 pos, out CpV3 look)
        {
            float n = (float)System.Math.Sqrt(fx * fx + fz * fz);
            if (!(n > 1e-4f)) { fx = 0f; fz = 1f; } else { fx /= n; fz /= n; }
            float rx = fz, rz = -fx;   // right of heading (Unity: Cross(up, fwd))
            float b = Finite(lat) ? -Clamp(lat * TrickLatShare, -TrickLatMax, TrickLatMax) : 0f;   // lat > 0 = skier right of the boat line: camera shifts toward the centre
            pos = new CpV3(skier.X - fx * TrickBack + rx * b, skier.Y + TrickHeight, skier.Z - fz * TrickBack + rz * b);
            look = new CpV3(skier.X + fx * TrickLookLead, skier.Y + TrickLookUp, skier.Z + fz * TrickLookLead);
        }

        static float Damp(float cur, float target, ref float vel, float tau, float dt)
        {   // critically damped follow (Game Programming Gems 4 ch 1.10, as Unity SmoothDamp, no max speed)
            float omega = 2f / tau, x = omega * dt, e = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
            float ch = cur - target, tmp = (vel + omega * ch) * dt;
            vel = (vel - omega * tmp) * e;
            return target + (ch + tmp) * e;
        }
        static CpV3 Damp3(CpV3 c, CpV3 t, ref CpV3 v, float tau, float dt)
        {
            c.X = Damp(c.X, t.X, ref v.X, tau, dt); c.Y = Damp(c.Y, t.Y, ref v.Y, tau, dt); c.Z = Damp(c.Z, t.Z, ref v.Z, tau, dt); return c;
        }
        public void ResetTrick() { TInit = false; TBlend = 0f; TPosVel = default; TLookVel = default; }

        /// <summary>Step the Trick Chase rig. Returns the blend weight (smoothstep of a 0.7 s ramp, x1.5 with ReducedMotion) of the trick pose
        /// over the game's pose; pos / look are the smoothed trick framing.</summary>
        public float StepTrick(bool want, CpV3 skier, float fx, float fz, float lat, float dt, bool reduced, out CpV3 pos, out CpV3 look)
        {
            TrickTarget(skier, fx, fz, lat, out CpV3 tp, out CpV3 tl);
            dt = SafeDt(dt);
            if (!skier.Finite || !tp.Finite) { ResetTrick(); pos = TPos; look = TLook; return 0f; }
            if (!TInit) { TPos = tp; TLook = tl; TPosVel = default; TLookVel = default; TInit = true; }
            else if (dt > 0f)
            {
                TPos = Damp3(TPos, tp, ref TPosVel, reduced ? TrickPosTauRm : TrickPosTau, dt);
                TLook = Damp3(TLook, tl, ref TLookVel, reduced ? TrickLookTauRm : TrickLookTau, dt);
            }
            float rate = dt / (TrickBlendS * (reduced ? 1.5f : 1f));
            TBlend = Clamp01(TBlend + (want ? rate : -rate));
            if (!want && TBlend <= 0f) TInit = false;   // fully out: next entry starts on target (no stale lag)
            pos = TPos; look = TLook;
            return TBlend * TBlend * (3f - 2f * TBlend);
        }

        // ================= 3a. carve-load FOV =================
        public float Fov, FovVel;
        /// <summary>Boost in degrees at the 52 deg reference: 0 below 18 deg lean, 3 at 40+ deg (peak edge load); a jump cut holds at least
        /// 0.8 x 3. Exactly 0 (state cleared) when ReducedMotion or not eligible-and-settled.</summary>
        public float StepFov(float leanAbsDeg, bool jumpCut, bool eligible, bool reduced, float dt)
        {
            if (reduced || !Finite(leanAbsDeg) || !Finite(dt)) { Fov = 0f; FovVel = 0f; return 0f; }
            dt = SafeDt(dt);
            float t = eligible ? Clamp01((leanAbsDeg - LeanLo) / (LeanHi - LeanLo)) : 0f;
            if (eligible && jumpCut && t < JumpCutBoost) t = JumpCutBoost;
            float target = MaxBoostDeg * t;
            if (dt > 0f) Fov = Damp(Fov, target, ref FovVel, target > Fov ? FovAttack : FovRelease, dt);
            if (!(Fov > 1e-4f)) { Fov = 0f; if (target <= 0f) FovVel = 0f; }
            if (Fov > MaxBoostDeg) Fov = MaxBoostDeg;
            return Fov;
        }
        /// <summary>Scale the game's lens so +boost deg at 52 deg becomes a proportional widening at any lens (telephoto jump approach too).</summary>
        public static float ApplyFov(float fov, float boostDeg)
        {
            if (!(boostDeg > 0f) || !Finite(fov)) return fov;
            return Clamp(fov * (1f + boostDeg / RefFov), 1f, 100f);
        }

        // ================= 3b. wake micro impulse =================
        public float ImpY, ImpV, ImpAcc;
        /// <summary>Wake crossing kick: downward velocity so the camera dips 1.2..4.2 cm then settles (7 Hz, zeta 0.55). No-op under ReducedMotion.</summary>
        public void Kick(float strength01, bool reduced)
        {
            if (reduced) { ImpY = 0f; ImpV = 0f; return; }
            float a = ImpBase + ImpGain * Clamp01(strength01);
            ImpV -= a * 2f * (float)System.Math.PI * ImpHz / ImpPeak;   // initial velocity whose first dip is exactly a (zeta 0.55)
        }
        public float StepImpulse(float dt, bool reduced)
        {
            if (reduced || !Finite(ImpY) || !Finite(ImpV) || !Finite(dt)) { ImpY = 0f; ImpV = 0f; ImpAcc = 0f; return 0f; }
            ImpAcc += SafeDt(dt);
            float w = 2f * (float)System.Math.PI * ImpHz;
            for (int i = 0; i < ImpMaxSub && ImpAcc >= ImpStep; i++)
            {   // semi-implicit Euler, fixed step: deterministic at any frame rate
                ImpV += (-w * w * ImpY - 2f * ImpZeta * w * ImpV) * ImpStep;
                ImpY += ImpV * ImpStep;
                ImpAcc -= ImpStep;
            }
            if (ImpAcc >= ImpStep) ImpAcc = 0f;   // > 60 substeps owed (hitch): drop the rest
            if (ImpY > ImpMaxY) { ImpY = ImpMaxY; if (ImpV > 0f) ImpV = 0f; }
            if (ImpY < -ImpMaxY) { ImpY = -ImpMaxY; if (ImpV < 0f) ImpV = 0f; }
            if (ImpY * ImpY + ImpV * ImpV * 1e-4f < 1e-12f) { ImpY = 0f; ImpV = 0f; }
            return ImpY;
        }

        // ================= 4. first-person splash vignette =================
        public float VigT = VigDur, VigK;
        /// <summary>Start (or strengthen) the 0.4 s beat. strength 0..1 (fall = 1, spray = 0.6 x wake strength).</summary>
        public void Splash(float strength01)
        {
            float k = Clamp01(strength01);
            if (!(k > 0f)) return;
            if (VigT >= VigDur || k >= CurrentVigShare()) { VigK = k; VigT = 0f; }
        }
        float CurrentVigShare() => VigT >= VigDur ? 0f : VigK * Envelope(VigT);
        /// <summary>0..1 shape: 0.06 s ease-in, then smooth fade to exactly 0 at 0.4 s.</summary>
        public static float Envelope(float t)
        {
            if (!(t >= 0f) || t >= VigDur) return 0f;
            if (t < VigAttack) { float a = t / VigAttack; return a * a * (3f - 2f * a); }
            float d = 1f - (t - VigAttack) / (VigDur - VigAttack); return d * d * (3f - 2f * d);
        }
        /// <summary>Vignette alpha this frame (max 0.55, 0.35 with ReducedMotion).</summary>
        public float StepVignette(float dt, bool reduced)
        {
            if (VigT < VigDur) VigT += SafeDt(dt);
            if (VigT >= VigDur) { VigT = VigDur; return 0f; }
            return VigK * Envelope(VigT) * (reduced ? VigMaxARm : VigMaxA);
        }
        public void ResetVignette() { VigT = VigDur; VigK = 0f; }

        /// <summary>Cold: RGBA32 droplet vignette (size x size, row-major). Edge haze from r 0.55 to 1, plus 26 seeded droplets outside r 0.42
        /// (the centre of the view stays clear). Alpha in 0..255; colour a cool lake white.</summary>
        public static void BuildVignette(byte[] rgba, int size, uint seed)
        {
            if (rgba == null || size < 4 || rgba.Length < size * size * 4) return;
            const int Drops = 26;
            float inv = 2f / size;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) * inv - 1f, v = (y + 0.5f) * inv - 1f, r = (float)System.Math.Sqrt(u * u + v * v);
                    float e = Clamp01((r - 0.55f) / 0.45f); float a = e * e * (3f - 2f * e) * 0.85f;
                    int o = (y * size + x) * 4; rgba[o] = 214; rgba[o + 1] = 232; rgba[o + 2] = 246; rgba[o + 3] = (byte)(a * 255f + 0.5f);
                }
            uint s = seed == 0 ? 0x9E3779B9u : seed;
            for (int i = 0; i < Drops; i++)
            {
                s = s * 1664525u + 1013904223u; float ang = (s >> 8) * (1f / 16777216f) * 6.2831853f;
                s = s * 1664525u + 1013904223u; float rad = 0.46f + (s >> 8) * (1f / 16777216f) * 0.5f;
                s = s * 1664525u + 1013904223u; float dr = 0.018f + (s >> 8) * (1f / 16777216f) * 0.035f;
                float cx = (float)System.Math.Cos(ang) * rad, cy = (float)System.Math.Sin(ang) * rad;
                int x0 = (int)((cx - dr + 1f) / inv) - 1, x1 = (int)((cx + dr + 1f) / inv) + 1, y0 = (int)((cy - dr + 1f) / inv) - 1, y1 = (int)((cy + dr + 1f) / inv) + 1;
                for (int y = y0 < 0 ? 0 : y0; y <= y1 && y < size; y++)
                    for (int x = x0 < 0 ? 0 : x0; x <= x1 && x < size; x++)
                    {
                        float u = (x + 0.5f) * inv - 1f - cx, v = (y + 0.5f) * inv - 1f - cy, q = (float)System.Math.Sqrt(u * u + v * v) / dr;
                        if (q >= 1f) continue;
                        float da = 0.35f + 0.5f * q * q * q;   // clear centre, bright meniscus rim
                        int o = (y * size + x) * 4; byte b = (byte)(da * 255f + 0.5f);
                        if (b > rgba[o + 3]) { rgba[o + 3] = b; rgba[o] = 236; rgba[o + 1] = 246; rgba[o + 2] = 255; }
                    }
            }
        }

        // ================= 5. jump water distance lines =================
        /// <summary>Arc radius around the ramp lip centre for a line at jump distance dist (JumpDistance = |touchdown - lip|xz + 2.1, Jump.cs).</summary>
        public static float LineRadius(float dist) => dist - LipOffset;
        /// <summary>Cold: the line set. 50 m and 60 m always; a gold PB line when the stored best is a finite 5..150 m. Returns the count.</summary>
        public static int LineSet(float pb, float[] dist, byte[] kind)
        {
            if (dist == null || kind == null || dist.Length < MaxLines || kind.Length < MaxLines) return 0;
            int n = 0;
            for (int i = 0; i < Marks.Length; i++) { dist[n] = Marks[i]; kind[n] = KIND_MARK; n++; }
            if (Finite(pb) && pb >= PbMin && pb <= PbMax) { dist[n] = pb; kind[n] = KIND_PB; n++; }
            return n;
        }
        /// <summary>Point on a line's arc: lateral s metres (-10..+10) from the jump axis, on the circle of radius r about the lip centre.</summary>
        public static void ArcPoint(float lipX, float lipZ, float fx, float fz, float r, float s, out float x, out float z)
        {
            float n = (float)System.Math.Sqrt(fx * fx + fz * fz);
            if (!(n > 1e-4f)) { fx = 0f; fz = 1f; } else { fx /= n; fz /= n; }
            if (!(r > 0.5f)) r = 0.5f;
            float th = s / r, c = (float)System.Math.Cos(th), sn = (float)System.Math.Sin(th);
            x = lipX + (fx * c + fz * sn) * r; z = lipZ + (fz * c - fx * sn) * r;
        }
        /// <summary>Cold: label into buf, returns length. Metric: "50 M" / "PB 47.3 M"; imperial: "164 FT" / "PB 155 FT" (Jump.cs rounding).</summary>
        public static int FormatLabel(float dist, bool pb, bool metric, char[] buf)
        {
            if (buf == null || buf.Length < 16 || !Finite(dist) || dist < 0f || dist > 999f) return 0;
            int n = 0;
            if (pb) { buf[n++] = 'P'; buf[n++] = 'B'; buf[n++] = ' '; }
            if (metric)
            {
                int t = (int)(dist * 10f + 0.5f);
                if (pb) { n = Digits(t / 10, buf, n); buf[n++] = '.'; buf[n++] = (char)('0' + t % 10); }
                else n = Digits((t + 5) / 10, buf, n);
                buf[n++] = ' '; buf[n++] = 'M';
            }
            else
            {
                n = Digits((int)System.Math.Floor(dist / 0.3048f + 0.5f), buf, n);
                buf[n++] = ' '; buf[n++] = 'F'; buf[n++] = 'T';
            }
            return n;
        }
        static int Digits(int v, char[] buf, int n)
        {
            if (v >= 100) buf[n++] = (char)('0' + v / 100);
            if (v >= 10) buf[n++] = (char)('0' + v / 10 % 10);
            buf[n++] = (char)('0' + v % 10);
            return n;
        }

        /// <summary>Everything exactly idle (menu, pause, replay, unbind, disable).</summary>
        public void Silence() { ResetClear(); ResetTrick(); Fov = 0f; FovVel = 0f; ImpY = 0f; ImpV = 0f; ImpAcc = 0f; ResetVignette(); }
    }
}
#endif
