// SKI VIEW Ghost Runs - SkiGhostStore.cs. Local personal-best ghost slots + the read-only leaderboard ghost interface.
// Pure C# (System.IO only behind IGhostFs). Runs only at run start / run end, never per frame. SKIVIEW_GHOST only.
// Privacy: PB ghosts stay on the device in <persistentDataPath>/ghosts/. Nothing here opens a socket, uploads, or logs telemetry.
// Leaderboard ghosts come in read-only through IGhostBlobProvider (injected bytes, or files the player put in ghosts/import/),
// and go through the same strict GhostCore.Decode as everything else.
//
// Slot: <dir>/pb_<mode>_<lakeId>.svgh   (mode = slalom|jump|trick). Write = <slot>.tmp, read back + verify, then Replace/Move.
// Corrupt slot -> renamed to <slot>.corrupt (one kept; older one deleted), load reports Corrupt, the game plays no PB ghost.
// Budget: the sum of all files in <dir> after the write must stay <= budgetBytes; .corrupt and stale .tmp files are dropped first.
#if SKIVIEW_GHOST
using System;
using System.IO;

namespace SkiView.Ghost
{
    public interface IGhostFs
    {
        bool Exists(string path);
        long Length(string path);
        /// <summary>Reads the whole file into buf. Returns its length, or -1 when the file is larger than buf.</summary>
        int ReadInto(string path, byte[] buf);
        void Write(string path, byte[] buf, int len);
        void Move(string src, string dst);       // dst must not exist
        void Replace(string src, string dst);    // dst exists; atomic swap where the platform supports it
        void Delete(string path);
        string[] List(string dir);
        void EnsureDir(string dir);
    }

    public sealed class SystemGhostFs : IGhostFs
    {
        public bool Exists(string p) => File.Exists(p);
        public long Length(string p) => new FileInfo(p).Length;
        public int ReadInto(string p, byte[] buf)
        {
            using (var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read, 4096))
            {
                long n = f.Length;
                if (n > buf.Length) return -1;
                int o = 0;
                while (o < n) { int r = f.Read(buf, o, (int)n - o); if (r <= 0) break; o += r; }
                return o;
            }
        }
        public void Write(string p, byte[] buf, int len)
        {
            using (var f = new FileStream(p, FileMode.Create, FileAccess.Write, FileShare.None, 4096))
            {
                f.Write(buf, 0, len);
                f.Flush(true);
            }
        }
        public void Move(string s, string d) => File.Move(s, d);
        public void Replace(string s, string d) => File.Replace(s, d, null);
        public void Delete(string p) { if (File.Exists(p)) File.Delete(p); }
        public string[] List(string dir) => Directory.Exists(dir) ? Directory.GetFiles(dir) : new string[0];
        public void EnsureDir(string dir) => Directory.CreateDirectory(dir);
    }

    public enum GhostLoad : byte { Ok, Missing, Corrupt, Mismatch, IoError }
    public enum GhostSave : byte { Saved, KeptBetter, Invalid, OverBudget, IoError }

    public sealed class GhostStore
    {
        public const long DefaultBudgetBytes = 4L * 1024 * 1024;
        readonly IGhostFs fs;
        readonly string dir;
        readonly long budget;
        readonly byte[] io = new byte[GhostCore.MaxBlob + 1];       // one reusable serialization buffer
        readonly byte[] verify = new byte[GhostCore.MaxBlob + 1];
        readonly GhostTrack scratch = new GhostTrack();
        public GhostError lastError;

        public GhostStore(IGhostFs fs, string dir, long budgetBytes = DefaultBudgetBytes) { this.fs = fs; this.dir = dir; budget = budgetBytes; }

        public static string ModeName(GhostMode m) => m == GhostMode.Jump ? "jump" : m == GhostMode.Trick ? "trick" : "slalom";
        public string SlotPath(GhostMode m, ulong lakeA, ulong lakeB) => Path.Combine(dir, "pb_" + ModeName(m) + "_" + GhostCore.UnpackLakeId(lakeA, lakeB) + ".svgh");

        /// <summary>Loads the PB slot into dst. dst is only written on Ok.</summary>
        public GhostLoad TryLoadPb(GhostMode m, ulong lakeA, ulong lakeB, GhostTrack dst)
        {
            string p = SlotPath(m, lakeA, lakeB);
            int n;
            try
            {
                if (!fs.Exists(p)) return GhostLoad.Missing;
                n = fs.ReadInto(p, io);
            }
            catch (Exception) { return GhostLoad.IoError; }
            GhostError e = n < 0 ? GhostError.TooLong : GhostCore.Decode(io, n, scratch);
            lastError = e;
            if (e == GhostError.None && (scratch.mode != m || scratch.lakeA != lakeA || scratch.lakeB != lakeB)) { Quarantine(p); return GhostLoad.Mismatch; }
            if (e != GhostError.None) { Quarantine(p); return GhostLoad.Corrupt; }
            dst.CopyFrom(scratch);
            return GhostLoad.Ok;
        }

        void Quarantine(string p)
        {
            try { string q = p + ".corrupt"; fs.Delete(q); fs.Move(p, q); }
            catch (Exception) { try { fs.Delete(p); } catch (Exception) { } }
        }

        /// <summary>Writes candidate as the PB for its (mode, lake) when it beats the stored valid PB (or none is stored).</summary>
        public GhostSave SavePbIfBetter(GhostTrack c)
        {
            int len = GhostCore.Encode(c, io);
            if (len < 0) return GhostSave.Invalid;
            var cur = TryLoadPb(c.mode, c.lakeA, c.lakeB, scratch);
            if (cur == GhostLoad.IoError) return GhostSave.IoError;
            if (cur == GhostLoad.Ok && !GhostCore.IsBetter(c.scoreMilli, scratch.scoreMilli)) return GhostSave.KeptBetter;
            len = GhostCore.Encode(c, io);   // TryLoadPb reused io
            string p = SlotPath(c.mode, c.lakeA, c.lakeB), tmp = p + ".tmp";
            try
            {
                fs.EnsureDir(dir);
                long others = OtherBytes(p, false);
                if (others + len > budget) others = OtherBytes(p, true);
                if (others + len > budget) return GhostSave.OverBudget;
                fs.Delete(tmp);
                fs.Write(tmp, io, len);
                int back = fs.ReadInto(tmp, verify);
                if (back != len || !Same(io, verify, len)) { fs.Delete(tmp); return GhostSave.IoError; }
                if (fs.Exists(p)) fs.Replace(tmp, p); else fs.Move(tmp, p);
                return GhostSave.Saved;
            }
            catch (Exception)
            {
                try { fs.Delete(tmp); } catch (Exception) { }
                return GhostSave.IoError;
            }
        }

        static bool Same(byte[] a, byte[] b, int n) { for (int i = 0; i < n; i++) if (a[i] != b[i]) return false; return true; }

        /// <summary>Bytes in dir excluding the slot itself and its .tmp. purge: delete .corrupt / .tmp files first.</summary>
        long OtherBytes(string slot, bool purge)
        {
            long sum = 0;
            foreach (var f in fs.List(dir))
            {
                if (f == slot || f == slot + ".tmp") continue;
                bool junk = f.EndsWith(".corrupt", StringComparison.Ordinal) || f.EndsWith(".tmp", StringComparison.Ordinal);
                if (purge && junk) { fs.Delete(f); continue; }
                sum += fs.Length(f);
            }
            return sum;
        }
    }

    /// <summary>Read-only source of leaderboard ghost blobs. Implementations copy into the caller's buffer and return the length,
    /// or -1 (missing / too large / any failure). They never upload, never write, never phone home.</summary>
    public interface IGhostBlobProvider
    {
        int TryRead(GhostMode mode, ulong lakeA, ulong lakeB, byte[] dst);
    }

    /// <summary>Bytes handed in by code (e.g. a future, separately approved leaderboard client). One blob per provider.</summary>
    public sealed class BytesGhostBlobProvider : IGhostBlobProvider
    {
        byte[] blob; int len;
        public void Set(byte[] src, int length)
        {
            if (src == null || length <= 0 || length > GhostCore.MaxBlob || length > src.Length) { len = 0; return; }
            if (blob == null) blob = new byte[GhostCore.MaxBlob];
            Buffer.BlockCopy(src, 0, blob, 0, length); len = length;
        }
        public int TryRead(GhostMode mode, ulong lakeA, ulong lakeB, byte[] dst)
        {
            if (len <= 0 || dst == null || dst.Length < len) return -1;
            Buffer.BlockCopy(blob, 0, dst, 0, len);
            return len;
        }
    }

    /// <summary>Files the player imported by hand: <dir>/import/lb_<mode>_<lakeId>.svgh. Read-only.</summary>
    public sealed class FileGhostBlobProvider : IGhostBlobProvider
    {
        readonly IGhostFs fs; readonly string dir;
        public FileGhostBlobProvider(IGhostFs fs, string ghostDir) { this.fs = fs; dir = Path.Combine(ghostDir, "import"); }
        public int TryRead(GhostMode mode, ulong lakeA, ulong lakeB, byte[] dst)
        {
            try
            {
                string p = Path.Combine(dir, "lb_" + GhostStore.ModeName(mode) + "_" + GhostCore.UnpackLakeId(lakeA, lakeB) + ".svgh");
                if (!fs.Exists(p)) return -1;
                return fs.ReadInto(p, dst);
            }
            catch (Exception) { return -1; }
        }
    }

    public static class GhostLeaderboard
    {
        /// <summary>Fail-safe load: any provider failure, oversize, decode error or (mode, lake) mismatch returns false and leaves dst untouched.</summary>
        public static bool TryLoad(IGhostBlobProvider p, GhostMode mode, ulong lakeA, ulong lakeB, byte[] buf, GhostTrack scratch, GhostTrack dst, out GhostError err)
        {
            err = GhostError.TooShort;
            if (p == null || buf == null) return false;
            int n;
            try { n = p.TryRead(mode, lakeA, lakeB, buf); }
            catch (Exception) { return false; }
            if (n < 0) return false;
            if (n > GhostCore.MaxBlob) { err = GhostError.TooLong; return false; }
            err = GhostCore.Decode(buf, n, scratch);
            if (err != GhostError.None) return false;
            if (scratch.mode != mode || scratch.lakeA != lakeA || scratch.lakeB != lakeB) { err = GhostError.LakeId; return false; }
            dst.CopyFrom(scratch);
            return true;
        }
    }
}
#endif
