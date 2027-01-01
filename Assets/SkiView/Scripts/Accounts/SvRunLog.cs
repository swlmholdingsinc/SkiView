using System;
using System.Collections.Generic;

namespace SkiView.Accounts
{
    /// <summary>
    /// Compact run log ("SVRL" v1) sent with every score so the server can keep it beside the run ticket from day one
    /// (replay review of a winning 43 OFF pass, later server-side re-simulation). Engine-free.
    /// Layout: header 12 B = 'S''V''R''L', version 1, event (1 slalom, 2 trick, 3 jump), sample Hz, flags (bit0 truncated), uint32 LE unix seconds.
    /// Records: 0x01 sample  = tick u16, steer i8 (-127..127), theta i8 (rad * 78), x i16 (cm), z i16 (dm)          (9 B)
    ///          0x02 event   = tick u16, code u8, arg i16                                                             (6 B)
    /// Ticks are 60 Hz fixed steps since the run began (wraps at 65536 = 18 min, longer than any run).
    /// </summary>
    public sealed class SvRunLog
    {
        public const int MaxBytes = 60000;   // server cap is 65536
        public const byte EvSlalom = 1, EvTrick = 2, EvJump = 3;
        public const byte EvtBegin = 1, EvtEnd = 2, EvtTrick = 3, EvtAutopilot = 4, EvtPass = 5, EvtFall = 6;
        readonly List<byte> b = new List<byte>(4096);
        public int Tick { get; private set; }
        public bool Truncated { get; private set; }
        public byte EventCode { get; }

        public SvRunLog(byte eventCode, byte hz, long unixSeconds)
        {
            EventCode = eventCode;
            b.Add((byte)'S'); b.Add((byte)'V'); b.Add((byte)'R'); b.Add((byte)'L');
            b.Add(1); b.Add(eventCode); b.Add(hz); b.Add(0);
            uint t = (uint)Math.Max(0, Math.Min(uint.MaxValue, unixSeconds));
            b.Add((byte)t); b.Add((byte)(t >> 8)); b.Add((byte)(t >> 16)); b.Add((byte)(t >> 24));
        }

        public void Step() { Tick++; }

        bool Room(int n) { if (b.Count + n <= MaxBytes) return true; if (!Truncated) { Truncated = true; b[7] |= 1; } return false; }
        void U16(int v) { b.Add((byte)v); b.Add((byte)(v >> 8)); }
        static sbyte Q8(float v, float scale) { float q = v * scale; if (float.IsNaN(q)) q = 0f; return (sbyte)Math.Max(-127, Math.Min(127, (int)Math.Round(q))); }
        static short Q16(float v, float scale) { float q = v * scale; if (float.IsNaN(q)) q = 0f; return (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, (int)Math.Round(q))); }

        public void Sample(float steer, float theta, float x, float z)
        {
            if (!Room(9)) return;
            b.Add(0x01); U16(Tick & 0xFFFF);
            b.Add((byte)Q8(steer, 127f)); b.Add((byte)Q8(theta, 78f));
            short xs = Q16(x, 100f), zs = Q16(z, 10f); U16(xs); U16(zs);
        }

        public void Event(byte code, int arg = 0)
        {
            if (!Room(6)) return;
            b.Add(0x02); U16(Tick & 0xFFFF); b.Add(code); U16((short)Math.Max(short.MinValue, Math.Min(short.MaxValue, arg)));
        }

        /// <summary>r6b22: record the server-issued 16-byte run seed (32 hex chars) so a server replay can bind the log to its ticket.</summary>
        public void WriteSeed(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 32) return;
            var bytes = new byte[16];
            for (int i = 0; i < 16; i++)
            {
                int d0 = HexNibble(hex[i * 2]), d1 = HexNibble(hex[i * 2 + 1]);
                if (d0 < 0 || d1 < 0) return;
                bytes[i] = (byte)((d0 << 4) | d1);
            }
            if (!Room(17)) return;
            b.Add(0x03);
            b.AddRange(bytes);
        }
        static int HexNibble(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        public int Length => b.Count;
        public byte[] ToArray() => b.ToArray();
        public string ToBase64() => Convert.ToBase64String(b.ToArray());
    }
}
