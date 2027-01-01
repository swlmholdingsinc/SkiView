#if SKIVIEW_DAILY_CHALLENGE
using System;
using System.Text;

namespace SkiView.Daily
{
    // SKIVIEW_DAILY_CHALLENGE (Wave 4 R3, Mamta spec 06 + new-lakes brief 04): pure C# core (no UnityEngine). Deterministic UTC-day preset
    // (integer FNV-1a + mixer over the YYYY-MM-DD string, identical on every device offline), 13-lake rotation with no back-to-back repeat and
    // a deterministic fallback for lakes this build does not ship, 1-official-attempt lock, practice rules, local history / streak,
    // crash-safe save (tmp + backup, highest seq wins), clock-rollback pause, 20-skier AI benchmark field. Prestige only: no rewards of any kind.

    /// <summary>Runtime switch when compiled in: env SKIVIEW_DAILY_CHALLENGE, then ?daily= / -daily (the last one wins). Default on.</summary>
    public static class DcFlag
    {
        public static bool Resolve(string env, string arg) { return Apply(Apply(true, env), arg); }
        static bool Apply(bool cur, string v)
        {
            if (v == null) return cur;
            string s = v.Trim();
            if (s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
            if (s == "1" || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
            return cur;
        }
    }

    public static class DcDisc { public const byte Slalom = 0, Jump = 1, Trick = 2; }

    /// <summary>UTC calendar on day numbers (days since 1970-01-01). Integer only.</summary>
    public static class DcCal
    {
        public const long MaxDay = 2932896;   // 9999-12-31
        public const long EpochTicks = 621355968000000000L;
        public static long FloorDiv(long a, long b) { long q = a / b; if ((a % b != 0) && ((a < 0) != (b < 0))) q--; return q; }
        public static long UnixFromTicks(long ticks) { return FloorDiv(ticks - EpochTicks, 10000000L); }
        public static long DayOf(long unix) { long d = FloorDiv(unix, 86400L); return d < 0 ? 0 : d > MaxDay ? MaxDay : d; }
        /// <summary>Seconds into the UTC day, 0..86399 (clamped days give 0).</summary>
        public static int SecOfDay(long unix) { long d = FloorDiv(unix, 86400L); if (d < 0 || d > MaxDay) return 0; return (int)(unix - d * 86400L); }
        /// <summary>0 = Sunday .. 6 = Saturday (1970-01-01 was a Thursday).</summary>
        public static int Weekday(long day) { return (int)((day % 7 + 11) % 7); }
        public static void Civil(long day, out int y, out int m, out int d)
        {   // H. Hinnant civil_from_days
            long z = day + 719468; long era = FloorDiv(z, 146097); long doe = z - era * 146097;
            long yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365; long yy = yoe + era * 400;
            long doy = doe - (365 * yoe + yoe / 4 - yoe / 100); long mp = (5 * doy + 2) / 153;
            d = (int)(doy - (153 * mp + 2) / 5 + 1); m = (int)(mp < 10 ? mp + 3 : mp - 9); y = (int)(yy + (m <= 2 ? 1 : 0));
        }
        public static string Iso(long day)
        {
            Civil(day, out int y, out int m, out int d);
            var c = new char[10]; c[0] = (char)('0' + y / 1000 % 10); c[1] = (char)('0' + y / 100 % 10); c[2] = (char)('0' + y / 10 % 10); c[3] = (char)('0' + y % 10);
            c[4] = '-'; c[5] = (char)('0' + m / 10); c[6] = (char)('0' + m % 10); c[7] = '-'; c[8] = (char)('0' + d / 10); c[9] = (char)('0' + d % 10);
            return new string(c);
        }
        public static readonly string[] Mon = { "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" };
    }

    /// <summary>FNV-1a 32 over "SKIVIEW-DAILY-v1|tag|YYYY-MM-DD" + a 32-bit finaliser. Fixed forever: changing it changes every device's preset.</summary>
    public static class DcHash
    {
        public const string Salt = "SKIVIEW-DAILY-v1|";
        static uint Add(uint h, string s) { for (int i = 0; i < s.Length; i++) { h ^= (uint)(s[i] & 0xFF); h *= 16777619u; } return h; }
        public static uint Fnv(string s) { return Add(2166136261u, s); }
        public static uint Mix(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }
        public static uint Of(string tag, long day) { uint h = Add(Add(Add(2166136261u, Salt), tag), "|"); return Mix(Add(h, DcCal.Iso(day))); }
    }

    /// <summary>Canonical lake table: the 10 live r12 lakes (SkiViewUI.LAKES order) + the 3 hero lakes from Mamta's brief 04 (all jump = true).
    /// The rotation is defined on all 13 forever; a build that does not ship a lake gets a deterministic substitute (DcRotation.Final).</summary>
    public static class DcLakes
    {
        public const int Count = 13;
        public static readonly string[] Ids = { "skiview", "cedarbend", "saltwhite", "villaserena", "tallpine", "heronmarsh", "harrowpond", "gulfwind", "saguaro", "marrowind", "nightfire", "glaciermirror", "calderacove" };
        /// <summary>Display names locked by Scott (Dec 11, 2026, via Karthik): regional names for 9 lakes, home lake stays Ski View, + the 3 hero lakes. Upper case for the card. Internal ids unchanged.</summary>
        public static readonly string[] Names = { "SKI VIEW", "SAMMIS BEND", "TRI-SHOALS", "LUCERNE POINT", "RIO LINDO CUT", "LAUREL LANDING", "PANGARA CLUB", "SAN MARTEL CANAL", "HAVASKI", "OKEELANI BAY", "FLOODLIGHT ARENA", "GLACIER MIRROR", "CALDERA COVE" };
        public static readonly bool[] Jump = { true, false, true, false, true, true, true, true, false, true, true, true, true };
        public static int IndexOf(string id) { if (id == null) return -1; for (int i = 0; i < Count; i++) if (string.Equals(Ids[i], id, StringComparison.Ordinal)) return i; return -1; }
    }

    /// <summary>One day's preset. Rope = slalom start rope index (2..4 = 28 / 32 / 35 OFF: never easier than the 28 OFF ladder start).</summary>
    public struct DcPreset
    {
        public long Day; public byte Disc, Lake, CanonLake, Cond, Rope, JumpKmhIdx, RampIdx, TrickKmhIdx, TrickRopeIdx;
        public bool Substituted => Lake != CanonLake;
    }

    public sealed class DcRotation
    {
        public const int N = DcLakes.Count;
        public static readonly string[] CondNames = { "MORNING GLASS", "MIDDAY", "GOLDEN HOUR", "LIGHT MIST" };
        readonly bool[] avail = new bool[N]; readonly bool degenerate;
        readonly int[] a = new int[N], b = new int[N];
        /// <summary>available[i] = this build ships DcLakes.Ids[i] (read from SkiViewUI.LAKES). null = all 13.</summary>
        public DcRotation(bool[] available)
        {
            int n = 0, nj = 0;
            for (int i = 0; i < N; i++) { avail[i] = available == null || (i < available.Length && available[i]); if (avail[i]) { n++; if (DcLakes.Jump[i]) nj++; } }
            degenerate = n < 3 || nj < 3;   // too few lakes to keep the no-repeat / jump rules: fall back to canonical
            if (degenerate) for (int i = 0; i < N; i++) avail[i] = true;
        }
        public bool Available(int lake) { return lake >= 0 && lake < N && avail[lake]; }
        public bool Degenerate => degenerate;

        /// <summary>5 days a week Slalom, Saturday Jump, Sunday Tricks (UTC weekday).</summary>
        public static byte DisciplineOf(long day) { int w = DcCal.Weekday(day); return w == 6 ? DcDisc.Jump : w == 0 ? DcDisc.Trick : DcDisc.Slalom; }

        /// <summary>Steps 1-2 for one 13-day block: seeded Fisher-Yates over all 13 lakes, then every jump day gets a jump lake by swapping with the
        /// first later non-jump day holding a jump lake. Depends on this block only, so p[N-1] never needs the previous block.</summary>
        static void Base(long block, int[] p)
        {
            long start = block * N; uint seed = DcHash.Of("lakes", start);
            for (int i = 0; i < N; i++) p[i] = i;
            for (int i = N - 1; i > 0; i--) { int j = (int)(DcHash.Mix(seed + (uint)i * 0x9E3779B9u) % (uint)(i + 1)); int t = p[i]; p[i] = p[j]; p[j] = t; }
            for (int pos = 0; pos < N; pos++)
            {
                if (DisciplineOf(start + pos) != DcDisc.Jump || DcLakes.Jump[p[pos]]) continue;
                for (int k = 1; k < N; k++)
                {
                    int q = (pos + k) % N;
                    if (DisciplineOf(start + q) == DcDisc.Jump || !DcLakes.Jump[p[q]]) continue;
                    int t = p[pos]; p[pos] = p[q]; p[q] = t; break;
                }
            }
        }
        /// <summary>Step 3: if day 0 of the block repeats the previous block's last lake, swap it with the first day 1..N-2 that keeps the jump
        /// rule. Never touches p[N-1].</summary>
        void Block(long block, int[] p)
        {
            Base(block, p);
            if (block <= 0) return;
            Base(block - 1, b); int prevLast = b[N - 1];
            if (p[0] != prevLast) return;
            long start = block * N;
            for (int k = 1; k < N - 1; k++)
            {
                bool ok = (DisciplineOf(start) != DcDisc.Jump || DcLakes.Jump[p[k]]) && (DisciplineOf(start + k) != DcDisc.Jump || DcLakes.Jump[p[0]]);
                if (!ok) continue;
                int t = p[0]; p[0] = p[k]; p[k] = t; return;
            }
        }
        /// <summary>Canonical 13-lake rotation for the day (same on every build).</summary>
        public int Canon(long day) { if (day < 0) day = 0; Block(day / N, a); return a[(int)(day % N)]; }

        /// <summary>Lake this build uses: the canonical lake if shipped, else a hash-picked shipped lake that differs from the previous day's final lake
        /// and the next day's canonical lake (when shipped) and fits the jump rule. Unshipped runs are bounded (at most 2 x 3 days), so the walk
        /// back is short.</summary>
        public int Final(long day)
        {
            if (day < 0) day = 0;
            int c = Canon(day); if (avail[c]) return c;
            long e = day; int back = 0;
            while (e > 0 && back < 4 * N && !avail[Canon(e - 1)]) { e--; back++; }
            int prev = e > 0 ? Canon(e - 1) : -1;
            int f = -1;
            for (long d = e; d <= day; d++)
            {
                int cd = Canon(d);
                if (avail[cd]) { f = cd; prev = f; continue; }
                int next = Canon(d + 1); if (!avail[next]) next = -1;
                f = Pick(d, prev, next); prev = f;
            }
            return f;
        }
        int Pick(long day, int prev, int next)
        {
            bool jump = DisciplineOf(day) == DcDisc.Jump; int n = 0;
            for (int i = 0; i < N; i++) if (avail[i] && i != prev && i != next && (!jump || DcLakes.Jump[i])) n++;
            if (n == 0) { for (int i = 0; i < N; i++) if (avail[i] && i != prev && (!jump || DcLakes.Jump[i])) return i; return 0; }   // defensive: unreachable with >= 3 jump lakes
            int k = (int)(DcHash.Of("sub", day) % (uint)n);
            for (int i = 0; i < N; i++) if (avail[i] && i != prev && i != next && (!jump || DcLakes.Jump[i])) { if (k == 0) return i; k--; }
            return 0;
        }

        public void Preset(long day, out DcPreset p)
        {
            if (day < 0) day = 0; if (day > DcCal.MaxDay) day = DcCal.MaxDay;
            p = default; p.Day = day; p.Disc = DisciplineOf(day);
            p.CanonLake = (byte)Canon(day); p.Lake = (byte)Final(day);
            p.Cond = (byte)(DcHash.Of("cond", day) % 4u);
            p.Rope = (byte)(2 + DcHash.Of("rope", day) % 3u);
            p.JumpKmhIdx = 4; p.RampIdx = 2;          // 57.9 km/h, 1.80 m (division caps applied by the game: Open Women 1.65 m)
            p.TrickKmhIdx = 3; p.TrickRopeIdx = 2;    // 31 km/h, 12.5 m (the game's standard tricks defaults)
        }
    }

    /// <summary>Deterministic 20-skier AI benchmark field (offline). Score units: slalom rope x 12 + half-buoys; jump decimetres; tricks points.</summary>
    public static class DcField
    {
        public const int Size = 20;
        public const byte Gold = 1, Silver = 2, Bronze = 3, Unranked = 0;
        public static int Ai(in DcPreset p, int i)
        {
            uint h = DcHash.Mix(DcHash.Of("field", p.Day) ^ DcHash.Mix((uint)i + 1u));
            uint x = h & 0xFFFF, y = h >> 16;
            if (p.Disc == DcDisc.Jump) return 300 + (int)((x % 201u + y % 201u) / 2u);        // 30.0 .. 50.0 m
            if (p.Disc == DcDisc.Trick) return 1500 + (int)(x % 3501u + y % 3501u);            // 1,500 .. 8,500 pts
            int s = p.Rope * 12 + (int)((x % 25u + y % 25u)); return s > 108 ? 108 : s;        // start rope + 0 .. 4 ropes
        }
        public static int Best(in DcPreset p) { int m = 0; for (int i = 0; i < Size; i++) { int v = Ai(p, i); if (v > m) m = v; } return m; }
        /// <summary>1 + AI skiers strictly above the player (ties go to the player).</summary>
        public static int Rank(in DcPreset p, int score) { int r = 1; for (int i = 0; i < Size; i++) if (Ai(p, i) > score) r++; return r; }
        public static byte Tier(int rank) { return rank <= 0 ? Unranked : rank <= 3 ? Gold : rank <= 10 ? Silver : Bronze; }
    }

    public struct DcRecord
    {
        public long Day; public byte Disc, Lake, Rope, Halves; public int Score; public short Rank; public bool Assisted, Abandoned;
    }

    /// <summary>Local history (daily_history_v1.json): last Keep days sorted by day, streak, highest UTC day ever seen, and the checkpoint of an
    /// official attempt in progress (finalised as abandoned on the next boot if the app died mid-attempt).</summary>
    public sealed class DcBook
    {
        public const int Keep = 60, MaxScore = 1000000;
        public long Seq, MaxDay = -1, StreakDay = -1; public int Streak, BestStreak;
        public readonly DcRecord[] Hist = new DcRecord[Keep]; public int Count;
        public bool HasPending; public DcRecord Pending;

        public int Find(long day) { for (int i = 0; i < Count; i++) if (Hist[i].Day == day) return i; return -1; }
        public bool Has(long day) { return Find(day) >= 0; }
        public int StreakOn(long today) { return StreakDay == today || StreakDay == today - 1 ? Streak : 0; }
        public void See(long today) { if (today > MaxDay) MaxDay = today; }
        /// <summary>Stamps one official result. Refuses a day that already has one (never re-scored).</summary>
        public bool Stamp(in DcRecord r)
        {
            if (Has(r.Day)) return false;
            if (Count == Keep) { Array.Copy(Hist, 1, Hist, 0, Keep - 1); Count--; }
            int at = Count; while (at > 0 && Hist[at - 1].Day > r.Day) { Hist[at] = Hist[at - 1]; at--; }
            Hist[at] = r; Count++;
            if (r.Day > StreakDay) { Streak = StreakDay == r.Day - 1 ? Streak + 1 : 1; StreakDay = r.Day; if (Streak > BestStreak) BestStreak = Streak; }
            See(r.Day);
            return true;
        }
        public void CopyFrom(DcBook o)
        {
            Seq = o.Seq; MaxDay = o.MaxDay; StreakDay = o.StreakDay; Streak = o.Streak; BestStreak = o.BestStreak;
            Array.Copy(o.Hist, Hist, Keep); Count = o.Count; HasPending = o.HasPending; Pending = o.Pending;
        }

        static void Rec(StringBuilder s, in DcRecord r)
        {
            s.Append("{\"d\":").Append(r.Day).Append(",\"disc\":").Append(r.Disc).Append(",\"lake\":").Append(r.Lake).Append(",\"rope\":").Append(r.Rope)
             .Append(",\"halves\":").Append(r.Halves).Append(",\"score\":").Append(r.Score).Append(",\"rank\":").Append(r.Rank)
             .Append(",\"asst\":").Append(r.Assisted ? 1 : 0).Append(",\"abn\":").Append(r.Abandoned ? 1 : 0).Append('}');
        }
        public string ToJson()
        {
            var s = new StringBuilder(256 + Count * 96);
            s.Append("{\"v\":1,\"seq\":").Append(Seq).Append(",\"maxDay\":").Append(MaxDay).Append(",\"streak\":").Append(Streak).Append(",\"streakDay\":").Append(StreakDay)
             .Append(",\"bestStreak\":").Append(BestStreak).Append(",\"pending\":");
            if (HasPending) Rec(s, Pending); else s.Append("null");
            s.Append(",\"days\":[");
            for (int i = 0; i < Count; i++) { if (i > 0) s.Append(','); Rec(s, Hist[i]); }
            return s.Append("]}").ToString();
        }

        // ---- strict small parser: objects / arrays / integers / null / plain-ASCII keys; anything else or any out-of-range value rejects the file ----
        sealed class P { public string s; public int i; }
        static void Ws(P p) { while (p.i < p.s.Length && (p.s[p.i] == ' ' || p.s[p.i] == '\n' || p.s[p.i] == '\r' || p.s[p.i] == '\t')) p.i++; }
        static bool Ch(P p, char c) { Ws(p); if (p.i < p.s.Length && p.s[p.i] == c) { p.i++; return true; } return false; }
        static bool Key(P p, out string k)
        {
            k = null; Ws(p); if (p.i >= p.s.Length || p.s[p.i] != '"') return false; int a = ++p.i;
            while (p.i < p.s.Length && p.s[p.i] != '"') { char c = p.s[p.i]; if (c < 0x20 || c > 0x7E || c == '\\' || p.i - a > 32) return false; p.i++; }
            if (p.i >= p.s.Length) return false; k = p.s.Substring(a, p.i - a); p.i++; return Ch(p, ':');
        }
        static bool Int(P p, out long v)
        {
            v = 0; Ws(p); bool neg = false; if (p.i < p.s.Length && p.s[p.i] == '-') { neg = true; p.i++; }
            int a = p.i; while (p.i < p.s.Length && p.s[p.i] >= '0' && p.s[p.i] <= '9') { if (p.i - a >= 12) return false; v = v * 10 + (p.s[p.i] - '0'); p.i++; }
            if (p.i == a) return false; if (neg) v = -v; return true;
        }
        static bool Null(P p) { Ws(p); if (string.CompareOrdinal(p.s, p.i, "null", 0, 4) == 0) { p.i += 4; return true; } return false; }
        static bool In(long v, long lo, long hi) { return v >= lo && v <= hi; }
        static bool ReadRec(P p, out DcRecord r)
        {
            r = default; if (!Ch(p, '{')) return false; int seen = 0;
            if (Ch(p, '}')) return false;
            do
            {
                if (!Key(p, out string k) || !Int(p, out long v)) return false;
                switch (k)
                {
                    case "d": if (!In(v, 0, DcCal.MaxDay)) return false; r.Day = v; seen |= 1; break;
                    case "disc": if (!In(v, 0, 2)) return false; r.Disc = (byte)v; seen |= 2; break;
                    case "lake": if (!In(v, 0, DcLakes.Count - 1)) return false; r.Lake = (byte)v; seen |= 4; break;
                    case "rope": if (!In(v, 0, 8)) return false; r.Rope = (byte)v; break;
                    case "halves": if (!In(v, 0, 12)) return false; r.Halves = (byte)v; break;
                    case "score": if (!In(v, 0, MaxScore)) return false; r.Score = (int)v; seen |= 8; break;
                    case "rank": if (!In(v, 0, DcField.Size + 1)) return false; r.Rank = (short)v; break;
                    case "asst": if (!In(v, 0, 1)) return false; r.Assisted = v == 1; break;
                    case "abn": if (!In(v, 0, 1)) return false; r.Abandoned = v == 1; break;
                    default: break;   // unknown integer key: ignored (forward compatible)
                }
            } while (Ch(p, ','));
            return Ch(p, '}') && seen == 15;
        }
        /// <summary>Parses into a fresh book. Never throws; false on any malformed or out-of-range content.</summary>
        public static bool TryParse(string s, DcBook o)
        {
            if (s == null || s.Length > 65536 || o == null) return false;
            var t = new DcBook(); var p = new P { s = s }; int seen = 0;
            try
            {
                if (!Ch(p, '{')) return false;
                do
                {
                    if (!Key(p, out string k)) return false;
                    if (k == "pending") { if (Null(p)) t.HasPending = false; else { if (!ReadRec(p, out t.Pending)) return false; t.HasPending = true; } seen |= 64; continue; }
                    if (k == "days")
                    {
                        if (!Ch(p, '[')) return false;
                        if (!Ch(p, ']'))
                        {
                            do
                            {
                                if (t.Count >= Keep || !ReadRec(p, out DcRecord r)) return false;
                                if (t.Count > 0 && t.Hist[t.Count - 1].Day >= r.Day) return false;   // sorted, unique
                                t.Hist[t.Count++] = r;
                            } while (Ch(p, ','));
                            if (!Ch(p, ']')) return false;
                        }
                        seen |= 128; continue;
                    }
                    if (!Int(p, out long v)) return false;
                    switch (k)
                    {
                        case "v": if (v != 1) return false; seen |= 1; break;
                        case "seq": if (!In(v, 0, long.MaxValue / 2)) return false; t.Seq = v; seen |= 2; break;
                        case "maxDay": if (!In(v, -1, DcCal.MaxDay)) return false; t.MaxDay = v; seen |= 4; break;
                        case "streak": if (!In(v, 0, 1000000)) return false; t.Streak = (int)v; seen |= 8; break;
                        case "streakDay": if (!In(v, -1, DcCal.MaxDay)) return false; t.StreakDay = v; seen |= 16; break;
                        case "bestStreak": if (!In(v, 0, 1000000)) return false; t.BestStreak = (int)v; seen |= 32; break;
                        default: break;
                    }
                } while (Ch(p, ','));
                if (!Ch(p, '}')) return false; Ws(p); if (p.i != s.Length) return false;
            }
            catch (Exception) { return false; }   // defensive: the parser bounds-checks every index; no reachable throw (fuzzed)
            if (seen != 255) return false;
            if (t.Count > 0 && t.Hist[t.Count - 1].Day > t.MaxDay) return false;
            if (t.BestStreak < t.Streak) return false;
            o.CopyFrom(t); return true;
        }
    }

    /// <summary>File access for DcStore. Read returns null when absent; any method may throw on I/O failure.</summary>
    public interface IDcFiles { string Read(string name); void Write(string name, string text); void Move(string from, string to); }

    /// <summary>Crash-safe persistence: Save writes .tmp, moves main to .bak, moves .tmp to main. Load parses main, .tmp and .bak and keeps the
    /// valid one with the highest seq, so a failure at any step leaves the previous or the new state, never neither.</summary>
    public sealed class DcStore
    {
        public const string Main = "daily_history_v1.json", Tmp = "daily_history_v1.json.tmp", Bak = "daily_history_v1.json.bak";
        readonly IDcFiles f; public int SaveFails, LoadFails;
        public DcStore(IDcFiles files) { f = files; }
        public bool Save(DcBook b)
        {
            if (f == null) return false;
            b.Seq++;
            try { f.Write(Tmp, b.ToJson()); if (f.Read(Main) != null) f.Move(Main, Bak); f.Move(Tmp, Main); return true; }
            catch (Exception) { SaveFails++; return false; }
        }
        public bool Load(DcBook into)
        {
            if (f == null) return false;
            var best = new DcBook(); bool any = false; var t = new DcBook();
            string[] names = { Main, Tmp, Bak };
            for (int i = 0; i < names.Length; i++)
            {
                string s; try { s = f.Read(names[i]); } catch (Exception) { LoadFails++; continue; }
                if (s == null || !DcBook.TryParse(s, t)) continue;
                if (!any || t.Seq > best.Seq) { best.CopyFrom(t); any = true; }
            }
            if (any) into.CopyFrom(best);
            return any;
        }
    }

    /// <summary>Online leaderboard hook. Stays a no-op until Spencer's Dec 10 leaderboard conditions are met; nothing in this package sends data.</summary>
    public interface IDailyScoreSubmitter { void Submit(in DcRecord r); }
    public sealed class NoopDailyScoreSubmitter : IDailyScoreSubmitter { public void Submit(in DcRecord r) { } }

    /// <summary>Per-frame read-only snapshot (game fields from SkiViewGame.DailyRead; title / scene serial from the controller).</summary>
    public struct DcLive
    {
        public bool hasGame, hasSim, jump, trick, gatesCleared, lastClean, jumpResults, assisted, title;
        public int mode, passId, lastRope, jphase, jumpPassCount, tphase, trickScore, lake, scene;
        public float lastBuoys, jumpBest;
    }

    public static class DcSession { public const byte Idle = 0, Practice = 1, Armed = 2, Locked = 3; }

    /// <summary>The daily state machine + card view model. Tick is the per-frame path: integer clock math, a few compares, cached strings.
    /// Everything that allocates (day change, lock, pass checkpoint, finish, taps) is an event.</summary>
    public sealed class DcDaily
    {
        public const int ModePass = 1, JRamp = 2, TActive = 2, TResults = 4, LaunchTimeoutS = 45, ConfirmS = 5;
        public const float CardInS = 0.25f;
        readonly DcRotation rot; readonly DcStore store; readonly string[] ropeLabel; readonly float[] ropeM;
        public readonly DcBook Book = new DcBook();
        public IDailyScoreSubmitter Submitter = new NoopDailyScoreSubmitter();
        readonly string[] resetStr = new string[1440];

        // division numbers from the game (cold, via SetDivision)
        int slalomMph = 36; float jumpKmh = 57.9f, rampM = 1.80f, trickKmh = 31f, trickRopeM = 12.5f;

        public long Today = -1; public DcPreset Today_; public bool Paused;
        public byte State; public long SessDay; public DcPreset Sess; public bool Started; public int Progress, ProgRope, ProgHalves, Seen;
        int startedScene; bool assisted; long launchAt;
        bool confirming; long confirmAt;
        public float CardIn; public bool Confirming => confirming;
        public string DateText = "", LakeText = "", PillText = "", ResetText = "", StreakText = "", StatusText = "", RankText = "", HudPill = "", Note = "";
        public const string ConfirmText = "1 official attempt today. Ready?", PracticePill = "PRACTICE \u00B7 UNSCORED", OfficialPill = "OFFICIAL ATTEMPT \u00B7 COUNTS", ArmedPill = "OFFICIAL ATTEMPT \u00B7 CLEAR THE GATES";
        public const string BtnPractice = "PRACTICE FIRST", BtnPracticeAgain = "PRACTICE AGAIN", BtnOfficial = "START OFFICIAL ATTEMPT", BtnLog = "VIEW LOCAL LOG";
        public int Rebuilds;   // day-change rebuild counter (tests)
        int streakShown = -1; string lastFinishText = "";

        public DcDaily(DcRotation rotation, DcStore st, string[] ropeLabels, float[] ropeMeters)
        {
            rot = rotation ?? new DcRotation(null); store = st; ropeLabel = ropeLabels; ropeM = ropeMeters;
            for (int m = 0; m < 1440; m++) resetStr[m] = "RESETS IN " + (m / 60).ToString("00") + ":" + (m % 60).ToString("00");
        }
        public DcRotation Rotation => rot;

        /// <summary>Boot: load history; an official attempt that was locked when the app died is stamped now (anti-quit) with its checkpoint score.</summary>
        public void Boot(long unix)
        {
            store?.Load(Book);
            if (Book.HasPending) { var r = Book.Pending; r.Abandoned = true; Book.HasPending = false; Book.Stamp(r); store?.Save(Book); }
            Today = -1; Tick(unix, 0f, true, default);
        }
        public void SetDivision(int mph, float jKmh, float ramp, float tKmh, float tRope)
        {
            slalomMph = mph; jumpKmh = jKmh; rampM = ramp; trickKmh = tKmh; trickRopeM = tRope; if (Today >= 0) BuildDay();
        }

        public static int HalvesOf(float b)
        {   // SkierSim.Fmt rule: whole = floor(b + 1e-3), half when b - whole >= 0.49
            if (float.IsNaN(b) || float.IsInfinity(b) || b < 0f) return 0; if (b > 6f) b = 6f;
            int w = (int)Math.Floor(b + 1e-3f); int h = w * 2 + (b - w >= 0.49f ? 1 : 0); return h < 0 ? 0 : h > 12 ? 12 : h;
        }

        public bool CanOfficial => State == DcSession.Idle && !Paused && !Book.Has(Today) && !Book.HasPending;
        public bool Done => Book.Has(Today);
        public bool InRun => State != DcSession.Idle && Started;

        // ---------------- per frame ----------------
        public void Tick(long unix, float dt, bool reduced, in DcLive l)
        {
            long day = DcCal.DayOf(unix);
            if (day != Today) { Today = day; long mx = Book.MaxDay; Book.See(day); if (Book.MaxDay != mx && mx >= 0) store?.Save(Book); rot.Preset(day, out Today_); if (State == DcSession.Armed && !Started) State = DcSession.Idle; confirming = false; BuildDay(); }
            Paused = Today < Book.MaxDay;
            int sec = DcCal.SecOfDay(unix); int left = 86400 - sec; ResetText = resetStr[(left - 1) / 60];
            if (confirming && unix - confirmAt >= ConfirmS) confirming = false;
            if (dt < 0f || float.IsNaN(dt)) dt = 0f;
            float target = l.title && State == DcSession.Idle ? 1f : 0f;
            if (reduced) CardIn = target; else { float s = dt / CardInS; CardIn = CardIn < target ? Math.Min(target, CardIn + s) : Math.Max(target, CardIn - s); }
            if (State == DcSession.Idle) { HudPill = ""; return; }
            if (!Started) { if (unix - launchAt > LaunchTimeoutS) { State = DcSession.Idle; Note = "COULDN'T LOAD THE LAKE \u00B7 ATTEMPT NOT USED"; } HudPill = ""; return; }
            byte disc = l.trick ? DcDisc.Trick : l.jump ? DcDisc.Jump : DcDisc.Slalom;
            bool gone = !l.hasGame || l.title || disc != Sess.Disc || l.lake != Sess.Lake || l.scene != startedScene;
            if (State == DcSession.Practice) { if (gone) { State = DcSession.Idle; HudPill = ""; } else HudPill = PracticePill; return; }
            if (State == DcSession.Armed)
            {
                if (gone) { State = DcSession.Idle; HudPill = ""; return; }   // crash / quit / load error before the gates: not used
                bool lockNow = disc == DcDisc.Slalom ? (l.gatesCleared && l.mode == ModePass) : disc == DcDisc.Jump ? (l.jphase >= JRamp || l.jumpPassCount > 0) : (l.tphase >= TActive);
                if (disc == DcDisc.Slalom && l.passId != Seen) Seen = l.passId;   // gate missed before lock: that pass does not count
                HudPill = ArmedPill;
                if (!lockNow) return;
                State = DcSession.Locked; assisted = l.assisted; Progress = 0; ProgRope = Sess.Rope; ProgHalves = 0;
                Checkpoint();
            }
            // Locked
            HudPill = OfficialPill;
            if (l.assisted) assisted = true;
            if (gone) { Finish(true); return; }
            if (disc == DcDisc.Slalom)
            {
                if (l.passId == Seen) return;
                Seen = l.passId; int rope = l.lastRope < 0 ? 0 : l.lastRope > 8 ? 8 : l.lastRope; int h = HalvesOf(l.lastBuoys); int s = rope * 12 + h;
                if (s > Progress) { Progress = s; ProgRope = rope; ProgHalves = h; }
                if (!l.lastClean) Finish(false); else Checkpoint();
                return;
            }
            if (disc == DcDisc.Jump)
            {
                float jb = float.IsNaN(l.jumpBest) || l.jumpBest < 0f ? 0f : Math.Min(l.jumpBest, 999f); int dm = (int)Math.Floor(jb * 10f + 0.5f);
                if (dm > Progress) { Progress = dm; Checkpoint(); }
                if (l.jumpResults) Finish(false);
                return;
            }
            int ts = l.trickScore < 0 ? 0 : Math.Min(l.trickScore, DcBook.MaxScore);
            if (ts != Progress) { Progress = ts; Checkpoint(); }
            if (l.tphase == TResults) Finish(false);
        }

        // ---------------- taps / controller events (cold) ----------------
        /// <summary>First tap shows the confirmation pill; a second tap within 5 s returns true = launch the official attempt now.</summary>
        public bool OfficialTap(long unix)
        {
            if (!CanOfficial) return false;
            if (!confirming) { confirming = true; confirmAt = unix; return false; }
            confirming = false; Begin(DcSession.Armed, unix); return true;
        }
        public bool PracticeTap(long unix) { if (State != DcSession.Idle) return false; confirming = false; Begin(DcSession.Practice, unix); return true; }
        void Begin(byte st, long unix) { State = st; SessDay = Today; Sess = Today_; Started = false; launchAt = unix; Note = ""; Seen = 0; Progress = 0; assisted = false; }
        /// <summary>The controller launched the run on the right lake (scene serial and current pass id captured: earlier passes never count).</summary>
        public void MarkStarted(int scene, int passId) { if (State == DcSession.Idle) return; Started = true; startedScene = scene; Seen = passId; }
        /// <summary>App quit / pause-kill path: a locked attempt is stamped now with its progress.</summary>
        public void Quit() { if (State == DcSession.Locked) Finish(true); }

        void Checkpoint()
        {
            Book.HasPending = true;
            Book.Pending = new DcRecord { Day = SessDay, Disc = Sess.Disc, Lake = Sess.Lake, Rope = (byte)ProgRope, Halves = (byte)ProgHalves, Score = Progress, Assisted = assisted, Abandoned = true };
            store?.Save(Book);
        }
        void Finish(bool abandoned)
        {
            int rank = assisted ? 0 : DcField.Rank(Sess, Progress);
            var r = new DcRecord { Day = SessDay, Disc = Sess.Disc, Lake = Sess.Lake, Rope = (byte)ProgRope, Halves = (byte)ProgHalves, Score = Progress, Rank = (short)rank, Assisted = assisted, Abandoned = abandoned };
            Book.HasPending = false; Book.Stamp(r); store?.Save(Book);
            Submitter?.Submit(in r);
            State = DcSession.Idle; Started = false; HudPill = "";
            BuildDay();
        }

        // ---------------- text (cold: day change / finish / division) ----------------
        static string Ord(int n) { int t = n % 100; string s = t >= 11 && t <= 13 ? "TH" : (n % 10) == 1 ? "ST" : (n % 10) == 2 ? "ND" : (n % 10) == 3 ? "RD" : "TH"; return n + s; }
        static string Fixed(float v, int dec) { int sc = dec == 2 ? 100 : 10; long q = (long)Math.Floor(v * sc + 0.5f); return (q / sc) + "." + (dec == 2 ? (q % sc).ToString("00") : (q % sc).ToString()); }
        public static string Pts(int v) { return v >= 1000 ? (v / 1000) + "," + (v % 1000).ToString("000") : v.ToString(); }
        public string ScoreText(in DcRecord r)
        {
            if (r.Disc == DcDisc.Jump) { int dm = r.Score; int ft = (int)Math.Floor(dm / 10f / 0.3048f + 0.5f); return (dm / 10) + "." + (dm % 10) + " m (" + ft + " ft)"; }
            if (r.Disc == DcDisc.Trick) return Pts(r.Score) + " PTS";
            int rope = r.Rope; if (ropeLabel == null || ropeM == null || rope >= ropeLabel.Length || rope >= ropeM.Length) return (r.Halves / 2) + "." + (r.Halves % 2 == 1 ? "5" : "0");
            return (r.Halves / 2) + "." + (r.Halves % 2 == 1 ? "5" : "0") + " @ " + Fixed(ropeM[rope], 2) + " m (" + ropeLabel[rope] + ")";
        }
        public static string TierName(byte t) { return t == DcField.Gold ? "GOLD TIER" : t == DcField.Silver ? "SILVER TIER" : t == DcField.Bronze ? "BRONZE TIER" : "UNRANKED"; }
        public string PresetPill(in DcPreset p)
        {
            if (p.Disc == DcDisc.Jump) return "JUMP \u00B7 RAMP " + Fixed(rampM, 2) + " m \u00B7 " + Fixed(jumpKmh, 1) + " KM/H";
            if (p.Disc == DcDisc.Trick) return "TRICKS \u00B7 " + Fixed(trickRopeM, 1) + " m \u00B7 " + (int)Math.Floor(trickKmh + 0.5f) + " KM/H";
            string rope = ropeLabel != null && p.Rope < ropeLabel.Length ? ropeLabel[p.Rope] : "28 OFF";
            return "SLALOM \u00B7 " + rope + " \u00B7 " + slalomMph + " MPH";
        }
        void BuildDay()
        {
            Rebuilds++;
            DcCal.Civil(Today, out _, out int m, out int d);
            DateText = DcCal.Mon[m - 1] + " " + d + " \u00B7 DAILY CHALLENGE";
            LakeText = DcLakes.Names[Today_.Lake] + " \u00B7 " + DcRotation.CondNames[Today_.Cond];
            PillText = PresetPill(Today_);
            int st = Book.StreakOn(Today);
            if (st != streakShown) { streakShown = st; StreakText = "DAILY STREAK \u00B7 " + st + (st == 1 ? " DAY" : " DAYS"); }
            int i = Book.Find(Today);
            if (i >= 0)
            {
                var r = Book.Hist[i]; lastFinishText = ScoreText(r);
                StatusText = "ATTEMPT COMPLETE \u00B7 " + lastFinishText;
                RankText = r.Assisted ? "ASSISTED \u00B7 NOT RANKED" : "FINISHED " + Ord(r.Rank) + " OF " + (DcField.Size + 1) + " TODAY \u00B7 " + TierName(DcField.Tier(r.Rank));
            }
            else if (Today < Book.MaxDay) { StatusText = "CLOCK CHANGED \u00B7 OFFICIAL ATTEMPT PAUSED UNTIL " + DcCal.Iso(Book.MaxDay) + " UTC"; RankText = ""; }
            else { StatusText = "1 OFFICIAL ATTEMPT \u00B7 UNLIMITED PRACTICE"; RankText = ""; }
        }
        /// <summary>Local log lines, newest first (cold: VIEW LOCAL LOG).</summary>
        public int LogLines(string[] into)
        {
            int n = 0;
            for (int i = Book.Count - 1; i >= 0 && n < into.Length; i--)
            {
                var r = Book.Hist[i]; if (r.Day < Today - 29) break;
                DcCal.Civil(r.Day, out _, out int m, out int d);
                into[n++] = DcCal.Mon[m - 1] + " " + d + " \u00B7 " + DcLakes.Names[r.Lake] + " \u00B7 " + ScoreText(r) + " \u00B7 " +
                    (r.Assisted ? "ASSISTED" : Ord(r.Rank) + " OF " + (DcField.Size + 1)) + (r.Abandoned ? " \u00B7 ENDED EARLY" : "");
            }
            return n;
        }
    }
}
#endif
