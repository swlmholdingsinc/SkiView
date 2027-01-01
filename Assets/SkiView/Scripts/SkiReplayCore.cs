// SkiReplayCore: Pro Tour-style broadcast replay logic (Sol, next-wave Deliverable #1, Dec 11 2026).
// Pure C# (no UnityEngine): ring buffer, highlight detector, slow-mo clock, director state machine, broadcast camera math.
// Compiled only with the SKIVIEW_REPLAY scripting define; without it this file is empty.
// Data (hot = touched every rendered frame while recording or playing):
//   ReplayRing   SoA float arrays sized once at construction: T[cap], RootPos[cap*roots*3], RootRot[cap*roots*4],
//                BoneRot[cap*bones*4], Rope[cap*ropeMax*3], RopeN[cap], Meta[cap]. 720 samples = 12 s at 60 Hz.
//                With 5 roots, 55 bones, 24 rope points: 720 * (4 + 60 + 80 + 880 + 288 + 1 + 24) B ~ 0.94 MB, allocated once.
//   Detector     8-slot candidate ring (struct), jump/buoy trackers (scalars). No allocation after construction.
//   Director     Idle -> Playing -> Idle. Invariants: Playing implies Clip.T0 <= Clock <= Clip.T1; at most one replay per safe window;
//                input on the first playing frame never skips (the key that triggered a manual replay).
// Cost: per recorded frame ~ (5*7 + 55*4 + 24*3) float copies ~ 330 stores, < 2 us. Per playback frame: one binary search over 720 + the same
// number of lerps/slerps (Unity side) ~ 5 us. Budget 16.67 ms: fits with > 3 orders of margin.
#if SKIVIEW_REPLAY
using System;

namespace SkiView.Replay
{
    public enum ReplayKind : byte { None = 0, Buoy = 1, Jump = 2, Manual = 3 }
    public enum ReplayPreset : byte { BuoySide = 0, JumpLaunchOrbit = 1, BoatPylon = 2 }
    public enum ReplayGameMode : byte { Slalom = 0, Jump = 1, Trick = 2 }
    public enum ReplayAction : byte { None = 0, Begin = 1, Play = 2, EndDone = 3, EndSkip = 4, EndMenu = 5 }

    /// <summary>Per-sample scalar channels (cold relative to transforms; used by the detector and the camera).</summary>
    public struct ReplayMeta
    {
        public float Lean01, Spray01, Speed, JumpH;
        public sbyte Buoy;
        public byte Mode, Rope;
    }

    /// <summary>One highlight clip in sim time (s).</summary>
    public struct ReplayClip
    {
        public ReplayKind Kind;
        public short Index;
        public float T0, Focus, T1, Score, Hold;
    }

    public struct V3
    {
        public float x, y, z;
        public V3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static V3 operator *(V3 a, float s) => new V3(a.x * s, a.y * s, a.z * s);
        public float Len => (float)Math.Sqrt(x * x + y * y + z * z);
        public static V3 Lerp(V3 a, V3 b, float t) => new V3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        /// <summary>Horizontal unit vector (y = 0); fallback when degenerate.</summary>
        public static V3 Flat(V3 a, V3 fallback) { float l = (float)Math.Sqrt(a.x * a.x + a.z * a.z); return l > 1e-5f ? new V3(a.x / l, 0f, a.z / l) : fallback; }
        /// <summary>Right-hand horizontal perpendicular of a flat forward (Unity: Cross(up, f)).</summary>
        public static V3 Right(V3 f) => new V3(f.z, 0f, -f.x);
        /// <summary>Rotate about +Y by deg (Unity left-handed convention: Quaternion.Euler(0, deg, 0) * v).</summary>
        public static V3 RotY(V3 v, float deg) { double r = deg * (Math.PI / 180.0); float c = (float)Math.Cos(r), s = (float)Math.Sin(r); return new V3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z); }
    }

    public struct CamPose { public V3 Pos, Look; public float Fov; }

    /// <summary>All tunables in one place (data, not branches).</summary>
    public struct ReplayTuning
    {
        public float SampleHz, Slow, EaseIn, EaseOut, BuoyHold, MinBuoyScore, MinJumpH, MinJumpAir, PreRoll, PostRoll, MinClip, WaterClear, ManualBack;
        public static ReplayTuning Default => new ReplayTuning
        {
            SampleHz = 60f, Slow = 0.30f, EaseIn = 0.60f, EaseOut = 0.50f, BuoyHold = 0.50f, MinBuoyScore = 0.55f, MinJumpH = 1.20f, MinJumpAir = 1.40f,
            PreRoll = 1.40f, PostRoll = 1.10f, MinClip = 1.50f, WaterClear = 0.35f, ManualBack = 6.0f,
        };
        /// <summary>Slow factor is held to the broadcast band 0.25x..0.35x.</summary>
        public float SlowClamped => Slow < 0.25f ? 0.25f : (Slow > 0.35f ? 0.35f : Slow);
    }

    /// <summary>Fixed-capacity struct-of-arrays sample ring. Samples are strictly increasing in time; Begin rejects anything else.</summary>
    public sealed class ReplayRing
    {
        public readonly int Capacity, Roots, Bones, RopeMax;
        public readonly float[] T, RootPos, RootRot, BoneRot, Rope;
        public readonly byte[] RopeN;
        public readonly ReplayMeta[] Meta;
        int head, count;   // head = physical slot of the oldest sample

        public ReplayRing(int capacity, int roots, int bones, int ropeMax)
        {
            if (capacity < 2 || roots < 1 || bones < 0 || ropeMax < 0 || ropeMax > 255) throw new ArgumentOutOfRangeException(nameof(capacity));
            Capacity = capacity; Roots = roots; Bones = bones; RopeMax = ropeMax;
            T = new float[capacity]; RootPos = new float[capacity * roots * 3]; RootRot = new float[capacity * roots * 4];
            BoneRot = new float[capacity * Math.Max(1, bones) * 4]; Rope = new float[capacity * Math.Max(1, ropeMax) * 3];
            RopeN = new byte[capacity]; Meta = new ReplayMeta[capacity];
        }

        public int Count => count;
        public float OldestT => count > 0 ? T[head] : float.NaN;
        public float NewestT => count > 0 ? T[Slot(count - 1)] : float.NaN;
        public long Bytes => 4L * (T.Length + RootPos.Length + RootRot.Length + BoneRot.Length + Rope.Length) + RopeN.Length + 16L * Meta.Length;

        /// <summary>Physical slot of the k-th oldest sample (0 = oldest).</summary>
        public int Slot(int k) { int s = head + k; return s >= Capacity ? s - Capacity : s; }

        public void Clear() { head = 0; count = 0; }

        /// <summary>Claims the slot for a new sample at time t (overwrites the oldest when full). -1 if t is not after the newest.</summary>
        public int Begin(float t)
        {
            if (float.IsNaN(t) || (count > 0 && !(t > T[Slot(count - 1)]))) return -1;
            int s;
            if (count < Capacity) { s = Slot(count); count++; }
            else { s = head; head = head + 1 == Capacity ? 0 : head + 1; }
            T[s] = t;
            return s;
        }

        /// <summary>Bracketing physical slots and blend for time t, clamped to the held range. False when empty.</summary>
        public bool Span(float t, out int s0, out int s1, out float a)
        {
            s0 = s1 = -1; a = 0f;
            if (count == 0) return false;
            if (!(t > T[head])) { s0 = s1 = head; return true; }
            int last = Slot(count - 1);
            if (t >= T[last]) { s0 = s1 = last; return true; }
            int lo = 0, hi = count - 1;   // invariant: T[lo] < t < T[hi]
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (T[Slot(mid)] <= t) lo = mid; else hi = mid; }
            s0 = Slot(lo); s1 = Slot(hi);
            a = (t - T[s0]) / (T[s1] - T[s0]);
            return true;
        }
    }

    /// <summary>Highlight trigger detector. Fed once per recorded sample and once per gameplay event. Keeps the last 8 candidates.</summary>
    public sealed class ReplayDetector
    {
        public const int Slots = 8;
        readonly ReplayClip[] cand = new ReplayClip[Slots];
        int candN, candHead;
        public ReplayTuning Tune;
        // buoy window: peak edge / spray since the last ball
        float peakEdge, peakEdgeT = float.NaN, peakSpray;
        // jump tracker
        bool air; float takeoffT, baseY, peakY, peakT;

        public ReplayDetector(ReplayTuning tune) { Tune = tune; }
        public int Candidates => candN;

        public void Reset() { candN = 0; candHead = 0; peakEdge = 0f; peakEdgeT = float.NaN; peakSpray = 0f; air = false; }

        public void OnSample(float t, float lean01, float spray01, float skierY)
        {
            if (lean01 > peakEdge) { peakEdge = lean01; peakEdgeT = t; }
            if (spray01 > peakSpray) peakSpray = spray01;
            if (air && skierY > peakY) { peakY = skierY; peakT = t; }
        }

        /// <summary>Score of a rounded buoy: edge 45 %, spray wall 35 %, rope length 20 % (rope 0..8, shorter line scores more). Pure.</summary>
        public static float BuoyScore(float edge01, float spray01, int rope)
        {
            float r = rope < 0 ? 0f : (rope > 8 ? 1f : rope / 8f);
            return 0.45f * Clamp01(edge01) + 0.35f * Clamp01(spray01) + 0.20f * r;
        }

        /// <summary>Score of a jump: peak height 60 % (3 m = 1), air time 40 % (2.5 s = 1). Pure.</summary>
        public static float JumpScore(float h, float airS) => 0.6f * Clamp01(h / 3f) + 0.4f * Clamp01(airS / 2.5f);

        public void OnBuoy(float t, int ball, int rope)
        {
            float focus = !float.IsNaN(peakEdgeT) && peakEdgeT >= t - 2.5f && peakEdgeT <= t ? peakEdgeT : t;
            float s = BuoyScore(peakEdge, peakSpray, rope);
            peakEdge = 0f; peakEdgeT = float.NaN; peakSpray = 0f;
            if (s < Tune.MinBuoyScore) return;
            Offer(new ReplayClip { Kind = ReplayKind.Buoy, Index = (short)ball, Focus = focus, T0 = focus - Tune.PreRoll, T1 = focus + Tune.PostRoll, Score = s, Hold = Tune.BuoyHold });
        }

        public void OnTakeoff(float t, float skierY) { air = true; takeoffT = t; baseY = skierY; peakY = skierY; peakT = t; }
        public void OnAbort() { air = false; }

        public void OnLand(float t)
        {
            if (!air) return;
            air = false;
            float h = peakY - baseY, airS = t - takeoffT;
            if (h < Tune.MinJumpH && airS < Tune.MinJumpAir) return;
            Offer(new ReplayClip { Kind = ReplayKind.Jump, Index = -1, Focus = peakT, T0 = takeoffT - Tune.PreRoll, T1 = t + Tune.PostRoll, Score = 1f + JumpScore(h, airS), Hold = 0.6f * airS });
        }

        /// <summary>Manual / instant replay of the last ManualBack seconds. Always outranks automatic highlights.</summary>
        public void Instant(float now)
        {
            float t0 = now - Tune.ManualBack;
            Offer(new ReplayClip { Kind = ReplayKind.Manual, Index = -1, T0 = t0, Focus = now - 0.4f * Tune.ManualBack, T1 = now, Score = 10f, Hold = 1.0f });
        }

        void Offer(in ReplayClip c)
        {
            int s = candHead + candN; if (s >= Slots) s -= Slots;
            if (candN == Slots) { candHead = candHead + 1 == Slots ? 0 : candHead + 1; candN--; }
            cand[s] = c; candN++;
        }

        /// <summary>Best candidate whose focus is held in [oldest + 1 s, newest]; its window is clamped to the held range and must stay
        /// at least MinClip long. Consumes every candidate (one replay per window).</summary>
        public bool TakeBest(float oldest, float newest, out ReplayClip best)
        {
            best = default; bool found = false;
            for (int i = 0; i < candN; i++)
            {
                int s = candHead + i; if (s >= Slots) s -= Slots;
                ReplayClip c = cand[s];
                if (!(c.Focus >= oldest + 1f) || !(c.Focus <= newest)) continue;
                if (c.T0 < oldest) c.T0 = oldest;
                if (c.T1 > newest) c.T1 = newest;
                if (c.T1 - c.T0 < Tune.MinClip) continue;
                if (!found || c.Score > best.Score) { best = c; found = true; }
            }
            candN = 0; candHead = 0;
            return found;
        }

        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    /// <summary>Deterministic slow-mo clock. Content rate is 1 outside the window, Slow through Focus +/- Hold/2, smoothstep in between.</summary>
    public static class ReplaySlowMo
    {
        public const float MaxSubstep = 1f / 240f;

        public static float Smooth(float u) { u = ReplayDetector.Clamp01(u); return u * u * (3f - 2f * u); }

        public static float Rate(float t, float focus, float hold, float slow, float easeIn, float easeOut)
        {
            float half = 0.5f * hold, d = t - focus;
            if (d < -half) return slow + (1f - slow) * Smooth((-half - d) / easeIn);
            if (d > half) return slow + (1f - slow) * Smooth((d - half) / easeOut);
            return slow;
        }

        /// <summary>Advances content time by realDt of wall time in fixed substeps (same dt sequence -> same result).</summary>
        public static float Advance(float t, float realDt, float focus, float hold, float slow, float easeIn, float easeOut)
        {
            if (!(realDt > 0f)) return t;
            if (realDt > 0.25f) realDt = 0.25f;   // hitch guard: a stalled frame never skips the apex
            int n = (int)Math.Ceiling(realDt / MaxSubstep); float h = realDt / n;
            for (int i = 0; i < n; i++) t += h * Rate(t, focus, hold, slow, easeIn, easeOut);
            return t;
        }
    }

    /// <summary>Replay session state machine. Pure: the Unity controller feeds it and performs the returned action.</summary>
    public sealed class ReplayDirector
    {
        public bool Playing { get; private set; }
        public ReplayClip Clip { get; private set; }
        public ReplayPreset Preset { get; private set; }
        public float Clock { get; private set; }
        public int Played { get; private set; }
        bool windowUsed, armed;
        public ReplayTuning Tune;

        public ReplayDirector(ReplayTuning tune) { Tune = tune; }

        public static ReplayPreset ChoosePreset(ReplayKind k, bool reducedMotion, int played)
        {
            if (k == ReplayKind.Jump) return ReplayPreset.JumpLaunchOrbit;
            if (k == ReplayKind.Manual || reducedMotion) return ReplayPreset.BoatPylon;
            return played % 3 == 2 ? ReplayPreset.BoatPylon : ReplayPreset.BuoySide;
        }

        /// <summary>One rendered frame. safe = the game is between scoring phases (and nothing else paused it); menu = a menu is open.</summary>
        public ReplayAction Tick(float realDt, bool anyInput, bool safe, bool menu, bool reducedMotion, ReplayDetector det, float oldest, float newest)
        {
            if (!Playing)
            {
                if (!safe) { windowUsed = false; return ReplayAction.None; }
                if (windowUsed || menu) return ReplayAction.None;
                windowUsed = true;   // one look per window, found or not
                if (!det.TakeBest(oldest, newest, out ReplayClip c)) return ReplayAction.None;
                Clip = c; Clock = c.T0; Preset = ChoosePreset(c.Kind, reducedMotion, Played); Playing = true; armed = false; Played++;
                return ReplayAction.Begin;
            }
            if (menu) { Playing = false; return ReplayAction.EndMenu; }
            if (anyInput && armed) { Playing = false; return ReplayAction.EndSkip; }
            armed = true;
            ReplayClip k = Clip;
            Clock = ReplaySlowMo.Advance(Clock, realDt, k.Focus, k.Hold, Tune.SlowClamped, Tune.EaseIn, Tune.EaseOut);
            if (Clock >= k.T1) { Clock = k.T1; Playing = false; return ReplayAction.EndDone; }
            return ReplayAction.Play;
        }

        /// <summary>External abort (scene unload, controller disabled).</summary>
        public void Abort() { Playing = false; }
    }

    /// <summary>Broadcast camera math. Inputs are replayed sample values; outputs are target poses (the controller smooths them).</summary>
    public static class ReplayCams
    {
        public static readonly V3 Up = new V3(0f, 1f, 0f);

        /// <summary>Critically damped spring toward target (closed form, stable for any dt >= 0).</summary>
        public static void CritDamp(ref V3 x, ref V3 v, V3 target, float omega, float dt)
        {
            if (!(dt > 0f)) return;
            float e = (float)Math.Exp(-omega * dt);
            V3 d = x - target, tmp = (v + d * omega) * dt;
            v = (v - tmp * omega) * e;
            x = target + (d + tmp) * e;
        }

        public static V3 AboveWater(V3 p, float waterY, float clear) { if (p.y < waterY + clear) p.y = waterY + clear; return p; }

        /// <summary>Buoy-side telephoto: water level, outside the turn, slightly up-course of the apex; FOV 33 -> 29 at the apex.</summary>
        public static CamPose BuoySide(V3 apex, V3 courseFwd, float outsideSign, V3 skier, float t, float focus, float waterY, float clear)
        {
            V3 f = V3.Flat(courseFwd, new V3(0f, 0f, 1f)), r = V3.Right(f) * (outsideSign >= 0f ? 1f : -1f);
            V3 pos = apex + r * 11f + f * 4f; pos.y = waterY + 0.55f;
            float near = ReplayDetector.Clamp01(1f - Math.Abs(t - focus) / 1.2f);
            return new CamPose { Pos = AboveWater(pos, waterY, clear), Look = skier + Up * 0.9f, Fov = 33f - 4f * ReplaySlowMo.Smooth(near) };
        }

        /// <summary>Jump: low angle beside the ramp lip, blending into a sweeping orbit through peak and landing. reducedMotion = static low angle.</summary>
        public static CamPose JumpLaunchOrbit(V3 lip, V3 jumpFwd, float sideSign, V3 skier, float t, float takeoffT, float landT, bool reducedMotion, float waterY, float clear)
        {
            V3 f = V3.Flat(jumpFwd, new V3(0f, 0f, 1f)), r = V3.Right(f) * (sideSign >= 0f ? 1f : -1f);
            V3 low = lip + r * 5.5f + f * 2.0f; low.y = waterY + 0.45f;
            float span = landT - takeoffT, p = span > 1e-3f ? ReplayDetector.Clamp01((t - takeoffT) / span) : (t >= takeoffT ? 1f : 0f);
            float w = reducedMotion ? 0f : ReplaySlowMo.Smooth(p * 1.5f);
            V3 orbit = skier + V3.RotY(r * 9f, -75f * sideSign * ReplaySlowMo.Smooth(p)) + Up * (0.6f + 2.0f * ReplaySlowMo.Smooth(p));
            V3 pos = V3.Lerp(low, orbit, w);
            return new CamPose { Pos = AboveWater(pos, waterY, clear), Look = skier + Up * 0.8f, Fov = 34f - 4f * w };
        }

        /// <summary>Boat-pylon broadcast angle: just ahead of and above the pylon, looking back down the rope; FOV frames a ~5 m subject.</summary>
        public static CamPose BoatPylon(V3 boat, V3 boatFwd, V3 skier, float waterY, float clear)
        {
            V3 f = V3.Flat(boatFwd, new V3(0f, 0f, 1f));
            V3 pos = boat + f * 0.8f + Up * 2.3f;
            float dist = (skier - pos).Len;
            float fov = dist > 1e-3f ? (float)(2.0 * Math.Atan(5.0 / dist) * (180.0 / Math.PI)) : 34f;
            if (fov < 14f) fov = 14f; if (fov > 34f) fov = 34f;
            return new CamPose { Pos = AboveWater(pos, waterY, clear), Look = skier + Up * 1.0f, Fov = fov };
        }

        /// <summary>Spring rates (rad/s) for look and position: whip-pan is a fast look spring; reduced motion halves both.</summary>
        public static float LookOmega(ReplayPreset p, bool reducedMotion) => reducedMotion ? 4f : (p == ReplayPreset.BuoySide ? 14f : 8f);
        public static float PosOmega(bool reducedMotion) => reducedMotion ? 3f : 6f;
    }
}
#endif
