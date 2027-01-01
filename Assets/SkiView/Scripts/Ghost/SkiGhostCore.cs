// SKI VIEW Ghost Runs (next wave #2) - SkiGhostCore.cs. Pure C#: no UnityEngine, no IO, no allocation after construction.
// Compiled only with the SKIVIEW_GHOST scripting define (OFF by default). Never reads or writes SkierSim / SkierRig.
//
// Data (all little-endian):
//   header 48 B | samples count x 14 B | CRC32 (IEEE, reflected 0xEDB88320) over header+samples, 4 B
//   header: 0 'SVGH' u32 | 4 version u16 (=1) | 6 headerSize u16 (=48) | 8 mode u8 (0 Slalom,1 Jump,2 Trick) | 9 hz u8 (10..60)
//           10 flags u16 (=0) | 12 count u32 (2..MaxSamples) | 16 lakeId 16 B ([a-z0-9_-], 1..16 chars, zero padded, no gaps)
//           32 boat speed u16 (km/h x100) | 34 line u16 (cm) | 36 ropeIndex u8 | 37 frameDir i8 (+1/-1) | 38 reserved u16 (=0)
//           40 score i32 (x1000: slalom buoys, jump metres, trick points; >= 0) | 44 durationMs u32 (= (count-1)*1000/hz)
//   sample: x,y,z i16 (course frame, 1/32 m, range +-1024 m) | yaw,lean,pitch i16 (65536 units = 360 deg, wrapping) | hands u8 (bit0 L, bit1 R) | flags u8
// Invariants: count >= 2 on any track that plays; samples are uniform in time (k / hz), so lookup is a direct O(1) index.
//   zMax[] is the running max of z (monotonic) and buoys[] the running buoy count, both rebuilt from samples by BuildDerived().
// Cost: 30 Hz x 180 s cap = 5400 samples = 75.6 KB blob; Sample() is ~40 flops, no branches on data except end clamps.
#if SKIVIEW_GHOST
namespace SkiView.Ghost
{
    public enum GhostMode : byte { Slalom = 0, Jump = 1, Trick = 2 }

    public enum GhostError : byte { None, TooShort, TooLong, Magic, Version, HeaderSize, Mode, Rate, Flags, Reserved, Count, Length, LakeId, Duration, Score, Crc, SampleBits, Capacity, FrameDir }

    public struct GhostSample { public short x, y, z, yaw, lean, pitch; public byte hands, flags; }

    /// <summary>Float pose in the course frame (m, deg). Unity side maps it to world.</summary>
    public struct GhostPose { public float x, y, z, yaw, lean, pitch; public byte hands, flags; }

    public struct GhostDelta { public bool valid; public float distM, aheadS; public int buoys; }

    public sealed class GhostTrack
    {
        public GhostMode mode;
        public byte hz = GhostCore.DefaultHz;
        public ulong lakeA, lakeB;
        public ushort speedCentiKmh, lineCm;
        public byte ropeIndex;
        public sbyte frameDir = 1;
        public int scoreMilli;
        public uint durationMs;
        public int count;
        public readonly GhostSample[] s = new GhostSample[GhostCore.MaxSamples];
        public readonly float[] zMax = new float[GhostCore.MaxSamples];
        public readonly ushort[] buoys = new ushort[GhostCore.MaxSamples];

        public float Duration => count < 2 ? 0f : (count - 1) / (float)hz;

        public void CopyFrom(GhostTrack o)
        {
            mode = o.mode; hz = o.hz; lakeA = o.lakeA; lakeB = o.lakeB; speedCentiKmh = o.speedCentiKmh; lineCm = o.lineCm;
            ropeIndex = o.ropeIndex; frameDir = o.frameDir; scoreMilli = o.scoreMilli; durationMs = o.durationMs; count = o.count;
            System.Array.Copy(o.s, s, o.count); System.Array.Copy(o.zMax, zMax, o.count); System.Array.Copy(o.buoys, buoys, o.count);
        }
    }

    public static class GhostCore
    {
        public const uint Magic = 0x48475653;   // "SVGH" little-endian
        public const ushort Version = 1;
        public const int HeaderBytes = 48, SampleBytes = 14, CrcBytes = 4;
        public const byte DefaultHz = 30, MinHz = 10, MaxHz = 60;
        public const int MaxSamples = 5400;     // 180 s at 30 Hz
        public const int MaxBlob = HeaderBytes + SampleBytes * MaxSamples + CrcBytes;   // 75652
        public const float PosScale = 32f, PosLimit = 1023.9f;
        public const float AngScale = 65536f / 360f;
        public const byte FlagAirborne = 1, FlagFallen = 2, FlagBuoy = 4, FlagSpray = 8, FlagMask = 15, HandsMask = 3;
        public const float FadeHideM = 1.0f, FadeFullM = 2.5f;   // proximity fade: invisible at <= 1.0 m, full at >= 2.5 m
        public const int MaxScoreMilli = 100000000;

        static readonly uint[] crcTable = BuildCrcTable();
        static uint[] BuildCrcTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }

        public static uint Crc32(byte[] b, int off, int len)
        {
            uint c = 0xFFFFFFFFu;
            for (int i = off; i < off + len; i++) c = crcTable[(c ^ b[i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }

        public static int BlobLength(int count) => HeaderBytes + SampleBytes * count + CrcBytes;

        // ---- lake id: 1..16 chars of [a-z0-9_-] packed into two u64 (byte i of the 16 at bits 8*(i%8)). Init-time only. ----
        static bool LakeChar(int c) => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';

        public static bool PackLakeId(string id, out ulong a, out ulong b)
        {
            a = 0; b = 0;
            if (id == null || id.Length < 1 || id.Length > 16) return false;
            for (int i = 0; i < id.Length; i++)
            {
                int c = id[i];
                if (!LakeChar(c)) return false;
                if (i < 8) a |= (ulong)c << (8 * i); else b |= (ulong)c << (8 * (i - 8));
            }
            return true;
        }

        /// <summary>Allocates (file names only, never per frame).</summary>
        public static string UnpackLakeId(ulong a, ulong b)
        {
            var ch = new char[16]; int n = 0;
            for (int i = 0; i < 16; i++)
            {
                int c = (int)(((i < 8 ? a : b) >> (8 * (i & 7))) & 0xFF);
                if (c == 0) break;
                ch[n++] = (char)c;
            }
            return new string(ch, 0, n);
        }

        static bool LakeBytesValid(byte[] src, int off)
        {
            bool ended = false; int n = 0;
            for (int i = 0; i < 16; i++)
            {
                int c = src[off + i];
                if (c == 0) { ended = true; continue; }
                if (ended || !LakeChar(c)) return false;
                n++;
            }
            return n >= 1;
        }

        // ---- little-endian helpers ----
        static ushort U16(byte[] b, int o) => (ushort)(b[o] | (b[o + 1] << 8));
        static short S16(byte[] b, int o) => (short)(b[o] | (b[o + 1] << 8));
        static uint U32(byte[] b, int o) => (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        static ulong U64(byte[] b, int o) => U32(b, o) | ((ulong)U32(b, o + 4) << 32);
        static void W16(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
        static void W32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        static void W64(byte[] b, int o, ulong v) { W32(b, o, (uint)v); W32(b, o + 4, (uint)(v >> 32)); }

        public static uint DurationMsFor(int count, int hz) => (uint)((long)(count - 1) * 1000 / hz);

        /// <summary>Encodes t into dst. Returns the byte length, or -1 if t is not a valid playable track or dst is too small.</summary>
        public static int Encode(GhostTrack t, byte[] dst)
        {
            int n = t.count;
            if (n < 2 || n > MaxSamples || t.hz < MinHz || t.hz > MaxHz || (byte)t.mode > 2) return -1;
            if (t.scoreMilli < 0 || t.scoreMilli > MaxScoreMilli || (t.frameDir != 1 && t.frameDir != -1)) return -1;
            int len = BlobLength(n);
            if (dst == null || dst.Length < len) return -1;
            W32(dst, 0, Magic); W16(dst, 4, Version); W16(dst, 6, HeaderBytes); dst[8] = (byte)t.mode; dst[9] = t.hz; W16(dst, 10, 0);
            W32(dst, 12, (uint)n); W64(dst, 16, t.lakeA); W64(dst, 24, t.lakeB);
            if (!LakeBytesValid(dst, 16)) return -1;
            W16(dst, 32, t.speedCentiKmh); W16(dst, 34, t.lineCm); dst[36] = t.ropeIndex; dst[37] = (byte)t.frameDir; W16(dst, 38, 0);
            W32(dst, 40, (uint)t.scoreMilli); W32(dst, 44, DurationMsFor(n, t.hz));
            int o = HeaderBytes;
            for (int i = 0; i < n; i++, o += SampleBytes)
            {
                GhostSample q = t.s[i];
                if ((q.flags & ~FlagMask) != 0 || (q.hands & ~HandsMask) != 0) return -1;
                W16(dst, o, q.x); W16(dst, o + 2, q.y); W16(dst, o + 4, q.z); W16(dst, o + 6, q.yaw); W16(dst, o + 8, q.lean); W16(dst, o + 10, q.pitch);
                dst[o + 12] = q.hands; dst[o + 13] = q.flags;
            }
            W32(dst, o, Crc32(dst, 0, o));
            return len;
        }

        /// <summary>Validates every byte first; writes dst only when the whole blob is valid (dst is untouched on any error).
        /// Untrusted input (leaderboard / imported files) goes through exactly this path.</summary>
        public static GhostError Decode(byte[] src, int len, GhostTrack dst)
        {
            if (src == null || len < BlobLength(2) || len > src.Length) return GhostError.TooShort;
            if (len > MaxBlob) return GhostError.TooLong;
            if (U32(src, 0) != Magic) return GhostError.Magic;
            if (U16(src, 4) != Version) return GhostError.Version;
            if (U16(src, 6) != HeaderBytes) return GhostError.HeaderSize;
            if (src[8] > 2) return GhostError.Mode;
            int hz = src[9];
            if (hz < MinHz || hz > MaxHz) return GhostError.Rate;
            if (U16(src, 10) != 0) return GhostError.Flags;
            if (U16(src, 38) != 0) return GhostError.Reserved;
            uint n = U32(src, 12);
            if (n < 2 || n > MaxSamples) return GhostError.Count;
            if (len != BlobLength((int)n)) return GhostError.Length;
            if (!LakeBytesValid(src, 16)) return GhostError.LakeId;
            sbyte dir = (sbyte)src[37];
            if (dir != 1 && dir != -1) return GhostError.FrameDir;
            int score = (int)U32(src, 40);
            if (score < 0 || score > MaxScoreMilli) return GhostError.Score;
            if (U32(src, 44) != DurationMsFor((int)n, hz)) return GhostError.Duration;
            int end = len - CrcBytes;
            if (U32(src, end) != Crc32(src, 0, end)) return GhostError.Crc;
            for (int o = HeaderBytes; o < end; o += SampleBytes)
                if ((src[o + 12] & ~HandsMask) != 0 || (src[o + 13] & ~FlagMask) != 0) return GhostError.SampleBits;
            if (dst == null || dst.s.Length < n) return GhostError.Capacity;

            dst.mode = (GhostMode)src[8]; dst.hz = (byte)hz; dst.count = (int)n; dst.lakeA = U64(src, 16); dst.lakeB = U64(src, 24);
            dst.speedCentiKmh = U16(src, 32); dst.lineCm = U16(src, 34); dst.ropeIndex = src[36]; dst.frameDir = dir;
            dst.scoreMilli = score; dst.durationMs = U32(src, 44);
            int k = 0;
            for (int o = HeaderBytes; o < end; o += SampleBytes, k++)
            {
                dst.s[k].x = S16(src, o); dst.s[k].y = S16(src, o + 2); dst.s[k].z = S16(src, o + 4);
                dst.s[k].yaw = S16(src, o + 6); dst.s[k].lean = S16(src, o + 8); dst.s[k].pitch = S16(src, o + 10);
                dst.s[k].hands = src[o + 12]; dst.s[k].flags = src[o + 13];
            }
            BuildDerived(dst);
            return GhostError.None;
        }

        public static void BuildDerived(GhostTrack t)
        {
            float m = float.NegativeInfinity; int b = 0;
            for (int i = 0; i < t.count; i++)
            {
                float z = t.s[i].z / PosScale;
                if (z > m) m = z;
                if ((t.s[i].flags & FlagBuoy) != 0 && b < ushort.MaxValue) b++;
                t.zMax[i] = m; t.buoys[i] = (ushort)b;
            }
        }

        // ---- quantization ----
        public static bool QuantPos(float v, out short q)
        {
            q = 0;
            if (!(v >= -PosLimit && v <= PosLimit)) return false;   // also rejects NaN
            q = (short)System.Math.Round(v * PosScale);
            return true;
        }

        /// <summary>Angle in degrees to wrapping i16 (mod 360). NaN or infinity maps to 0.</summary>
        public static short QuantAng(float deg)
        {
            if (!(deg > -1e6f && deg < 1e6f)) return 0;
            double r = deg - 360.0 * System.Math.Floor(deg / 360.0);   // [0, 360)
            return unchecked((short)(int)System.Math.Round(r * AngScale));
        }

        public static float AngDeg(short q) => q / AngScale;

        /// <summary>Shortest-arc blend of two wrapping angles (the single-axis slerp). Result in degrees, may exceed +-180 by less than one step.</summary>
        public static float LerpAng(short a, short b, float f) => (a + unchecked((short)(b - a)) * f) / AngScale;

        static float CatmullRom(float p0, float p1, float p2, float p3, float f)
        {
            float f2 = f * f, f3 = f2 * f;
            return 0.5f * (2f * p1 + (p2 - p0) * f + (2f * p0 - 5f * p1 + 4f * p2 - p3) * f2 + (3f * p1 - p0 - 3f * p2 + p3) * f3);
        }

        /// <summary>Pose at time tSec (clamped to the track). Uniform samples: direct index, O(1) worst case, no allocation.
        /// Position: Catmull-Rom (Hermite with central-difference tangents, end neighbours extrapolated). Angles: shortest-arc lerp.
        /// hands / flags: nearest sample; a buoy flag is only reported on its own sample.</summary>
        public static void Sample(GhostTrack t, float tSec, out GhostPose p)
        {
            p = default;
            int n = t.count;
            if (n < 2) return;
            float u = tSec * t.hz;
            if (!(u > 0f)) u = 0f;
            if (u > n - 1) u = n - 1;
            int i = (int)u;
            if (i > n - 2) i = n - 2;
            float f = u - i;
            GhostSample a = t.s[i], b = t.s[i + 1];
            // end neighbours are linearly extrapolated (2a - b), so the end tangents keep the run's speed instead of halving it
            GhostSample c0 = t.s[i > 0 ? i - 1 : i], d = t.s[i + 2 < n ? i + 2 : i + 1];
            const float inv = 1f / PosScale;
            p.x = CatmullRom(i > 0 ? c0.x : 2f * a.x - b.x, a.x, b.x, i + 2 < n ? d.x : 2f * b.x - a.x, f) * inv;
            p.y = CatmullRom(i > 0 ? c0.y : 2f * a.y - b.y, a.y, b.y, i + 2 < n ? d.y : 2f * b.y - a.y, f) * inv;
            p.z = CatmullRom(i > 0 ? c0.z : 2f * a.z - b.z, a.z, b.z, i + 2 < n ? d.z : 2f * b.z - a.z, f) * inv;
            p.yaw = LerpAng(a.yaw, b.yaw, f);
            p.lean = LerpAng(a.lean, b.lean, f);
            p.pitch = LerpAng(a.pitch, b.pitch, f);
            GhostSample near = f < 0.5f ? a : b;
            p.hands = near.hands; p.flags = near.flags;
        }

        /// <summary>Ghost time (s) when its running-max progress first reached z. NaN if the ghost never got that far.
        /// cursor: caller-owned; forward queries scan forward (amortized O(1)), a backward query falls back to binary search.</summary>
        public static float TimeAtProgress(GhostTrack t, float z, ref int cursor)
        {
            int n = t.count;
            if (n < 2 || float.IsNaN(z)) return float.NaN;
            float[] m = t.zMax;
            if (z <= m[0]) { cursor = 0; return 0f; }
            if (z > m[n - 1]) return float.NaN;
            int c = cursor;
            if (c < 0 || c > n - 2 || m[c] >= z)
            {
                int lo = 0, hi = n - 1;   // invariant: m[lo] < z <= m[hi]
                while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (m[mid] < z) lo = mid; else hi = mid; }
                c = lo;
            }
            while (m[c + 1] < z) c++;
            cursor = c;
            float span = m[c + 1] - m[c];
            return (c + (z - m[c]) / span) / t.hz;
        }

        /// <summary>Live vs ghost: distM = live z - ghost z at the same time (+ = live ahead); aheadS = ghost time to reach the live z
        /// minus live time (+ = live ahead); buoys = live buoys - ghost buoys so far. valid = false when the ghost cannot answer.</summary>
        public static void Compare(GhostTrack t, float tLive, float zLive, int liveBuoys, ref int cursor, out GhostDelta d)
        {
            d = default;
            if (t.count < 2 || !(tLive >= 0f)) return;
            Sample(t, tLive, out GhostPose g);
            float u = tLive * t.hz;
            int i = u >= t.count - 1 ? t.count - 1 : (int)u;
            float tg = TimeAtProgress(t, zLive, ref cursor);
            d.valid = true;
            d.distM = zLive - g.z;
            d.aheadS = float.IsNaN(tg) ? float.NaN : tg - tLive;
            d.buoys = liveBuoys - t.buoys[i];
        }

        /// <summary>Ghost alpha from the distance to the live skier: 0 at or under FadeHideM, base at or over FadeFullM, smoothstep between.</summary>
        public static float ProximityAlpha(float distM, float baseAlpha)
        {
            if (!(distM > FadeHideM)) return 0f;   // NaN -> hidden
            if (distM >= FadeFullM) return baseAlpha;
            float x = (distM - FadeHideM) / (FadeFullM - FadeHideM);
            return baseAlpha * x * x * (3f - 2f * x);
        }

        /// <summary>Score to fixed point (x1000), clamped to [0, MaxScoreMilli]; NaN -> 0.</summary>
        public static int ScoreMilli(float score)
        {
            if (!(score > 0f)) return 0;
            double v = System.Math.Round(score * 1000.0);
            return v >= MaxScoreMilli ? MaxScoreMilli : (int)v;
        }

        /// <summary>Every mode: higher is better; ties keep the stored ghost.</summary>
        public static bool IsBetter(int newScoreMilli, int oldScoreMilli) => newScoreMilli > oldScoreMilli;
    }

    /// <summary>Records a run at exact k/hz times by linear interpolation between rendered frames (frame-rate independent).
    /// State: Idle -> Recording (Begin) -> Done (Finish) ; overflow / bad pose -> Recording with ok=false (never saveable).</summary>
    public sealed class GhostRecorder
    {
        public readonly GhostTrack track = new GhostTrack();
        public bool recording, ok;
        float t, period, nextT;
        GhostPose prev;
        byte pendingFlags;

        public void Begin(GhostMode mode, byte hz, ulong lakeA, ulong lakeB, ushort speedCentiKmh, ushort lineCm, byte ropeIndex, sbyte frameDir, in GhostPose first)
        {
            var k = track;
            k.mode = mode; k.hz = hz < GhostCore.MinHz ? GhostCore.MinHz : hz > GhostCore.MaxHz ? GhostCore.MaxHz : hz;
            k.lakeA = lakeA; k.lakeB = lakeB; k.speedCentiKmh = speedCentiKmh; k.lineCm = lineCm; k.ropeIndex = ropeIndex;
            k.frameDir = frameDir < 0 ? (sbyte)-1 : (sbyte)1; k.scoreMilli = 0; k.durationMs = 0; k.count = 0;
            period = 1f / k.hz; t = 0f; nextT = 0f; prev = first; pendingFlags = 0; recording = true; ok = true;
            Emit(first, first, 0f);
            nextT = period;
        }

        /// <summary>Advance by dt to pose p. Emits every sample time in (t, t+dt]. Returns false once the recording is no longer usable.</summary>
        public bool Push(float dt, in GhostPose p)
        {
            if (!recording || !ok) return false;
            pendingFlags |= (byte)(p.flags & GhostCore.FlagBuoy);
            if (!(dt > 0f)) { return true; }
            float t1 = t + dt;
            while (nextT <= t1 + 1e-6f && ok)
            {
                Emit(prev, p, (nextT - t) / dt);
                nextT = track.count * period;
            }
            t = t1; prev = p;
            return ok;
        }

        void Emit(in GhostPose a, in GhostPose b, float f)
        {
            var k = track;
            if (k.count >= GhostCore.MaxSamples) { ok = false; return; }
            if (f < 0f) f = 0f; else if (f > 1f) f = 1f;
            bool good = GhostCore.QuantPos(a.x + (b.x - a.x) * f, out short x)
                      & GhostCore.QuantPos(a.y + (b.y - a.y) * f, out short y)
                      & GhostCore.QuantPos(a.z + (b.z - a.z) * f, out short z);
            if (!good) { ok = false; return; }
            short ya = GhostCore.QuantAng(a.yaw), yb = GhostCore.QuantAng(b.yaw);
            short la = GhostCore.QuantAng(a.lean), lb = GhostCore.QuantAng(b.lean);
            short pa = GhostCore.QuantAng(a.pitch), pb = GhostCore.QuantAng(b.pitch);
            ref GhostSample s = ref k.s[k.count];
            s.x = x; s.y = y; s.z = z;
            s.yaw = GhostCore.QuantAng(GhostCore.LerpAng(ya, yb, f));
            s.lean = GhostCore.QuantAng(GhostCore.LerpAng(la, lb, f));
            s.pitch = GhostCore.QuantAng(GhostCore.LerpAng(pa, pb, f));
            GhostPose near = f < 0.5f ? a : b;
            s.hands = (byte)(near.hands & GhostCore.HandsMask);
            s.flags = (byte)(((near.flags & ~GhostCore.FlagBuoy) | pendingFlags) & GhostCore.FlagMask);
            pendingFlags = 0;
            k.count++;
        }

        /// <summary>Stops recording. Returns true when the track is saveable (ok, >= 2 samples); fills score, duration and derived arrays.</summary>
        public bool Finish(int scoreMilli)
        {
            if (!recording) return false;
            recording = false;
            var k = track;
            k.scoreMilli = scoreMilli < 0 ? 0 : scoreMilli > GhostCore.MaxScoreMilli ? GhostCore.MaxScoreMilli : scoreMilli;
            if (!ok || k.count < 2) { ok = false; return false; }
            k.durationMs = GhostCore.DurationMsFor(k.count, k.hz);
            GhostCore.BuildDerived(k);
            return true;
        }

        public void Abort() { recording = false; ok = false; }
    }
}
#endif
