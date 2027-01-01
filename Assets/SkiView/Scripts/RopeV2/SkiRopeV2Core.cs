// SKI VIEW Rope V2 - SkiRopeV2Core.cs. Pure C# (no UnityEngine): tournament rope layout + catenary sag + snap whip + trailing end.
// Compiles to nothing unless the scripting define SKIVIEW_ROPE_V2 is set (OFF by default). Reads nothing from SkierSim / SkierRig.
//
// DATA (units SI, world metres, Y up). Hot = touched every rendered frame, cold = only on a layout change (rope / mode change).
//   hot : RopeV2State.f, fv (sag at mid-span m, m/s), end, endV (free rope end m, m/s), pos[MainRings] (ring centres), x (catenary shape)
//   cold: ringU[MainRings] 0..1 (pylon -> handle), ringR[MainRings] radius scale (1 or TagScale), ringRgba[MainRings] 0xRRGGBBAA
//   MainRings = 29 uniform grid rings + 10 boundary slots x 4 rings = 69 (constant, so the index buffer is built once).
// TABLE (index = table index t; sim.ropeIndex i maps to t = i + 1):
//   t 0 Long/0 off 23.00 m, 1 15 off 18.25, 2 22 off 16.00, 3 28 off 14.25, 4 32 off 13.00, 5 35 off 12.00,
//   6 38 off 11.25, 7 39.5 off 10.75, 8 41 off 10.25, 9 43 off 9.75   (lengths = SkierSim.ROPE_M, IWWF 2026 5.09e)
//   Section k (k >= t) runs from its loop at LengthM[k] (pylon side) to LengthM[k+1] (handle side), colour k. The 43 off section is
//   Loop43M long. Everything from there to the handle is the neutral mainline. Each loop boundary carries a short thicker tag band.
// STATE MACHINE (end of rope):  Attached --attached=false--> Trailing (critically damped follower to the trail point, no overshoot)
//                               Trailing --attached=true--> Attached (end pinned to the handle apex exactly, same frame)
//   Invariants (checked by tests): pos[0] == pylon and pos[last] == end exactly; every interior ring y >= floor; no NaN ever written;
//   f in [-LiftCap, S/2]; 0 heap bytes per Step.
// COST: 69 rings x (1 cosh + ~20 flops) + <= 60 sag substeps x 8 flops = ~3 k flops per frame (< 5 us on a phone core).
#if SKIVIEW_ROPE_V2
using System;

namespace SkiView.RopeV2
{
    public struct RV3
    {
        public float x, y, z;
        public RV3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static RV3 operator +(RV3 a, RV3 b) => new RV3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static RV3 operator -(RV3 a, RV3 b) => new RV3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static RV3 operator *(RV3 a, float s) => new RV3(a.x * s, a.y * s, a.z * s);
        public static float Dot(RV3 a, RV3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static RV3 Cross(RV3 a, RV3 b) => new RV3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public float Length => (float)Math.Sqrt(x * x + y * y + z * z);
        public bool Finite => IsF(x) && IsF(y) && IsF(z);
        public static bool IsF(float v) => v - v == 0f;   // false for NaN and +-Inf
    }

    public static class RopeTable
    {
        public const int Count = 10, Long = 0;
        public static readonly float[] LengthM = { 23.00f, 18.25f, 16.00f, 14.25f, 13.00f, 12.00f, 11.25f, 10.75f, 10.25f, 9.75f };
        // IWWF colours, same sRGB values as SkiViewGame.RopeColorsW1 (Christopher / Nora table), index t = sim index + 1. 0xRRGGBBAA.
        public static readonly uint[] DefaultRgba = {
            0xDCE6F5FFu,   // Long / 0 off: neutral blue-white
            0xC82828FFu,   // 15 off  red
            0xE06A1EFFu,   // 22 off  orange
            0xE2B926FFu,   // 28 off  yellow
            0x2B8A44FFu,   // 32 off  green
            0x235EB5FFu,   // 35 off  blue
            0x6B3FA0FFu,   // 38 off  violet
            0xD6D8DCFFu,   // 39.5 off silver / white
            0xD94F8AFFu,   // 41 off  pink
            0x26282CFFu,   // 43 off  black
        };
        public const uint MainlineRgba = 0xDCE6F5FFu, JumpRgba = 0xF2D11AFFu;   // jump: builder yellow, like ApplyRopeColor (no loop colours)
        public const float Loop43M = 0.50f;
        public static int FromSim(int simIndex) => simIndex < 0 ? 1 : simIndex > Count - 2 ? Count - 1 : simIndex + 1;
    }

    public struct RopeV2Input
    {
        public RV3 pylon, apex, trailDir;   // apex = handle tow point (bridle apex); trailDir = unit, horizontal, pointing back from the boat
        public float nominalM;              // pylon -> apex arc length when taut (m)
        public float tension01;             // 1 = full pull, 0 = no load
        public float dt;                    // rendered frame delta (s)
        public bool attached, released, reducedMotion;
    }

    public sealed class RopeV2State
    {
        public const int Grid = 28, GridRings = Grid + 1, Slots = 10, SlotRings = 4, MainRings = GridRings + Slots * SlotRings;
        public readonly float[] ringU = new float[MainRings], ringR = new float[MainRings], sortKey = new float[MainRings];
        public readonly uint[] ringRgba = new uint[MainRings];
        public readonly RV3[] pos = new RV3[MainRings];
        public readonly uint[] palette = new uint[RopeTable.Count];
        public float floorY = 0.015f, radius = 0.0045f;
        public float f, fv, x, fTarget, arcS, chordD;
        public RV3 end, endV, sagDir;
        public bool hasPrev, trailing;
        public int layoutTable = -1, layoutJump = -1, invalidFrames, steps;
        public RopeV2State() { Array.Copy(RopeTable.DefaultRgba, palette, RopeTable.Count); }
    }

    public static class RopeV2Core
    {
        public const float TagM = 0.06f, TagScale = 1.8f;
        public const float TautTolM = 0.50f;          // geometric slack only past this much chord shortfall (game rope geometry is not exact)
        public const float SlackFrac = 0.0054f;       // fully slack: S - D = 0.54% of D -> sag 4.5% of D (legacy pass-7 full-slack look)
        public const float WeightOverT = 0.35f / 1500f;   // wet 9 mm rope 0.35 N/m over a 1.5 kN pull: taut floor sag w D^2 / 8T
        public const float FallSlackM = 1.2f;         // handle let go: extra arc, the line lies on the water
        public const float SnapHz = 3.2f, SnapZeta = 0.22f, SnapZetaRm = 1.0f, FallHz = 1.2f, FallZeta = 1.0f;
        public const float LiftCap = 0.10f, LiftCapRm = 0.015f, TrailHz = 0.6f, SubH = 1f / 240f, MaxDt = 0.25f, MaxR = 50f;

        /// <summary>Catenary through two points D apart with arc S >= D: returns mid-span sag f, and x = D / 2a (shape parameter).</summary>
        public static float SolveSag(float D, float S, out float x)
        {
            x = 0f;
            if (!(D > 1e-3f) || !(S > D)) return 0f;
            double r = S / D; if (r > MaxR) r = MaxR;
            double xr = Math.Sqrt(6.0 * (r - 1.0));          // sinh x >= x + x^3/6 -> upper bound; Newton from above is monotone
            for (int i = 0; i < 24; i++) { double g = Math.Sinh(xr) - r * xr, d = Math.Cosh(xr) - r; if (!(d > 1e-12)) break; xr -= g / d; }
            if (xr < 1e-4) { x = 0f; return (float)Math.Sqrt(3.0 * D * (S - D) / 8.0); }
            x = (float)xr;
            return (float)(D / (2.0 * xr) * (Math.Cosh(xr) - 1.0));
        }

        /// <summary>Sag depth fraction at u (0 at both ends, 1 at mid span). x = 0 is the parabola limit.</summary>
        public static float Shape(float x, float u)
        {
            if (x < 1e-3f) return 4f * u * (1f - u);
            double c = Math.Cosh(x);
            return (float)((c - Math.Cosh(x * (2f * u - 1f))) / (c - 1.0));
        }

        /// <summary>Section colour and radius scale at u along the nominal line of table t. Cold path (layout only).</summary>
        public static void Classify(uint[] palette, int t, bool jump, float u, out uint rgba, out float rs)
        {
            rs = 1f; rgba = jump ? RopeTable.JumpRgba : RopeTable.MainlineRgba;
            if (jump) return;
            float L = RopeTable.LengthM[t], d = L * (1f - u);   // distance from the handle end
            for (int k = t; k < RopeTable.Count; k++)
            {
                float lo = k + 1 < RopeTable.Count ? RopeTable.LengthM[k + 1] : RopeTable.LengthM[k] - RopeTable.Loop43M;
                if (d <= RopeTable.LengthM[k] && d > lo) rgba = palette[k];
            }
            for (int k = t + 1; k <= RopeTable.Count; k++)
            {
                float ub = BoundaryU(t, k);
                if (u >= ub - TagM * 0.5f / L && u < ub + TagM * 0.5f / L) { rs = TagScale; rgba = k < RopeTable.Count ? palette[k] : RopeTable.MainlineRgba; }   // tag band takes the loop colour (handle side), like its explicit rings
            }
        }

        /// <summary>u of boundary k (k = t+1..9 = loop k, k = 10 = end of the 43 off section) on table t.</summary>
        public static float BoundaryU(int t, int k)
        {
            float L = RopeTable.LengthM[t], d = k < RopeTable.Count ? RopeTable.LengthM[k] : RopeTable.LengthM[RopeTable.Count - 1] - RopeTable.Loop43M;
            return (L - d) / L;
        }

        /// <summary>Rebuild ringU / ringR / ringRgba for table t. Cold path: only when t or jump changes. No allocation.</summary>
        public static void BuildLayout(RopeV2State s, int t, bool jump)
        {
            if (t < 0) t = 0; if (t > RopeTable.Count - 1) t = RopeTable.Count - 1;
            int n = 0; float[] key = s.sortKey;
            for (int i = 0; i <= RopeV2State.Grid; i++)
            {
                float u = i / (float)RopeV2State.Grid; Classify(s.palette, t, jump, u, out s.ringRgba[n], out s.ringR[n]);
                s.ringU[n] = u; key[n] = u * 4f + 0.5f / 1024f; n++;   // grid ring sorts between the two rings of a boundary pair at equal u
            }
            int b = 0, L0 = t + 1;
            for (int k = L0; k <= RopeTable.Count && !jump; k++, b++)
            {
                float ub = BoundaryU(t, k), h = TagM * 0.5f / RopeTable.LengthM[t];
                uint prev = s.palette[k - 1], next = k < RopeTable.Count ? s.palette[k] : RopeTable.MainlineRgba;
                Ring(s, ref n, key, ub - h, 0, prev, 1f); Ring(s, ref n, key, ub - h, 1, next, TagScale);
                Ring(s, ref n, key, ub + h, 0, next, TagScale); Ring(s, ref n, key, ub + h, 1, next, 1f);
            }
            for (; b < RopeV2State.Slots; b++)
                for (int j = 0; j < RopeV2State.SlotRings; j++) Ring(s, ref n, key, 1f, 2, jump ? RopeTable.JumpRgba : RopeTable.MainlineRgba, 1f);
            for (int i = 1; i < n; i++)   // insertion sort by key (69 rings, once per layout change)
            {
                float k0 = key[i], u0 = s.ringU[i], r0 = s.ringR[i]; uint c0 = s.ringRgba[i]; int j = i - 1;
                while (j >= 0 && key[j] > k0) { key[j + 1] = key[j]; s.ringU[j + 1] = s.ringU[j]; s.ringR[j + 1] = s.ringR[j]; s.ringRgba[j + 1] = s.ringRgba[j]; j--; }
                key[j + 1] = k0; s.ringU[j + 1] = u0; s.ringR[j + 1] = r0; s.ringRgba[j + 1] = c0;
            }
            s.layoutTable = t; s.layoutJump = jump ? 1 : 0;
        }

        static void Ring(RopeV2State s, ref int n, float[] key, float u, int sub, uint c, float r)
        {
            if (u < 0f) u = 0f; if (u > 1f) u = 1f;
            s.ringU[n] = u; s.ringRgba[n] = c; s.ringR[n] = r; key[n] = u * 4f + sub * (1f / 1024f); n++;
        }

        /// <summary>One rendered frame, top to bottom: inputs guard, end point, slack, sag dynamics, ring positions. No allocation.</summary>
        public static void Step(RopeV2State s, in RopeV2Input i)
        {
            float dt = i.dt; if (!(dt >= 0f)) dt = 0f; if (dt > MaxDt) dt = MaxDt;
            if (!i.pylon.Finite || !i.apex.Finite || !i.trailDir.Finite || !RV3.IsF(i.nominalM) || !RV3.IsF(i.tension01)) { s.invalidFrames++; return; }
            float nom = i.nominalM < 1f ? 1f : i.nominalM, ten = i.tension01 < 0f ? 0f : i.tension01 > 1f ? 1f : i.tension01;
            float floorY = s.floorY + s.radius;
            int sub = (int)Math.Ceiling(dt / SubH); if (sub > 60) sub = 60; float h = sub > 0 ? dt / sub : 0f;

            // 1. end of the rope: pinned to the handle, or trailing behind the boat on the water
            if (i.attached || !s.hasPrev)
            {
                RV3 v = s.hasPrev && dt > 1e-5f ? (i.apex - s.end) * (1f / dt) : new RV3();
                float vl = v.Length; if (vl > 50f) v = v * (50f / vl);
                s.end = i.apex; s.endV = v; s.trailing = false;
            }
            else
            {
                RV3 td = i.trailDir; td.y = 0f; float tl = td.Length; td = tl > 1e-4f ? td * (1f / tl) : new RV3(0f, 0f, -1f);
                RV3 tgt = i.pylon + td * nom; tgt.y = floorY;
                float w = 2f * (float)Math.PI * TrailHz;
                for (int k = 0; k < sub; k++) { RV3 a = (tgt - s.end) * (w * w) - s.endV * (2f * w); s.endV = s.endV + a * h; s.end = s.end + s.endV * h; }
                s.trailing = true;
            }

            // 2. slack arc: max(geometric shortfall, taut weight floor + tension slack) + let-go slack
            RV3 C = s.end - i.pylon; float D = C.Length; s.chordD = D;
            float geo = i.attached ? nom - D - TautTolM : 0f; if (geo < 0f) geo = 0f;
            float fMin = WeightOverT * D * D / 8f, sFloor = D > 1e-3f ? 8f * fMin * fMin / (3f * D) : 0f;
            float sTen = D * SlackFrac * (1f - ten) * (1f - ten), slack = sFloor + sTen; if (geo > slack) slack = geo;
            if (i.released || !i.attached) slack += FallSlackM;
            s.arcS = D + slack;
            s.fTarget = SolveSag(D, s.arcS, out float x); s.x = x;

            // 3. sag dynamics: snapping taut is underdamped (whip + lift), falling slack is critically damped; ReducedMotion = no ringing
            float cap = i.reducedMotion ? LiftCapRm : LiftCap;
            if (!s.hasPrev) { s.f = s.fTarget; s.fv = 0f; }
            for (int k = 0; k < sub; k++)
            {
                bool snap = s.fTarget < s.f;
                float w = 2f * (float)Math.PI * (snap ? SnapHz : FallHz), z = snap ? (i.reducedMotion ? SnapZetaRm : SnapZeta) : FallZeta;
                float a = w * w * (s.fTarget - s.f) - 2f * z * w * s.fv; s.fv += a * h; s.f += s.fv * h;
                if (s.f < -cap) { s.f = -cap; if (s.fv < 0f) s.fv = 0f; }
            }
            float fMax = s.arcS * 0.5f; if (s.f > fMax) { s.f = fMax; if (s.fv > 0f) s.fv = 0f; }

            // 4. ring centres: chord lerp + sag along the in-plane downward perpendicular; ends pinned exactly, interior floats on the water
            RV3 down = new RV3(0f, -1f, 0f), sd = down;
            if (D > 1e-3f)
            {
                RV3 c = C * (1f / D); sd = down - c * RV3.Dot(down, c); float sl = sd.Length;
                sd = sl > 1e-3f ? sd * (1f / sl) : RV3.Cross(c, new RV3(1f, 0f, 0f));
                float l2 = sd.Length; sd = l2 > 1e-4f ? sd * (1f / l2) : new RV3(0f, 0f, 1f);
            }
            s.sagDir = sd;
            int last = RopeV2State.MainRings - 1;
            for (int r = 0; r <= last; r++)
            {
                float u = s.ringU[r];
                RV3 p = i.pylon + C * u + sd * (s.f * Shape(x, u));
                if (p.y < floorY && r > 0 && r < last) p.y = floorY;
                s.pos[r] = p;
            }
            s.pos[0] = i.pylon; s.pos[last] = s.end;
            for (int r = last - 1; r > 0 && s.ringU[r] >= 1f; r--) s.pos[r] = s.end;   // padded slots sit on the end pin
            s.hasPrev = true; s.steps++;
        }
    }
}
#endif
