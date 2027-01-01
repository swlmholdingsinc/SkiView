using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// Local "Block" list (Apple 1.2 / Play UGC: let a player hide an abusive name). Stored only on this device in PlayerPrefs
    /// (never uploaded, never part of any request). v2: a block is keyed on the server's opaque PLAYER ID (the row's pid), not the
    /// handle, so a blocked player who renames stays blocked and two players with the same handle cannot be confused.
    /// Format: one line per block, "pid TAB label" (label = the handle as it was shown, only to list it in "Blocked players").
    /// Hiding is applied in SvLbLegal.Sanitize on every leaderboard response, fresh or cached. Capped at 200 players (oldest drops off).
    /// </summary>
    public static class SvBlockList
    {
        public const string Pref = "sv.lb.blocked.v2";
        public const int Max = 200;
        static HashSet<string> set; static readonly List<string> order = new List<string>(), labels = new List<string>();

        /// <summary>The key for a pid: lower case, 8 to 32 letters/digits. Anything else is not a player id (null).</summary>
        public static string Key(string pid)
        {
            if (string.IsNullOrEmpty(pid)) return null;
            string k = pid.Trim().ToLowerInvariant();
            if (k.Length < 8 || k.Length > 32) return null;
            for (int i = 0; i < k.Length; i++) { char c = k[i]; if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) return null; }
            return k;
        }

        static string CleanLabel(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length && sb.Length < 32; i++) { char c = s[i]; sb.Append(c == '\t' || c == '\n' || c == '\r' ? ' ' : c); }
            return sb.ToString().Trim();
        }

        static void Load()
        {
            if (set != null) return;
            set = new HashSet<string>(); order.Clear(); labels.Clear();
            string raw = PlayerPrefs.GetString(Pref, "");
            if (raw.Length == 0) return;
            foreach (var line in raw.Split('\n'))
            {
                int tab = line.IndexOf('\t'); string k = Key(tab >= 0 ? line.Substring(0, tab) : line);
                if (k != null && set.Add(k)) { order.Add(k); labels.Add(tab >= 0 ? CleanLabel(line.Substring(tab + 1)) : ""); }
            }
        }

        static void Save()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < order.Count; i++) { if (i > 0) sb.Append('\n'); sb.Append(order[i]).Append('\t').Append(labels[i]); }
            PlayerPrefs.SetString(Pref, sb.ToString()); PlayerPrefs.Save();
        }

        /// <summary>Test hook: forget the in-memory copy so the next call re-reads PlayerPrefs.</summary>
        public static void Reload() { set = null; }

        public static bool IsBlocked(string pid) { string k = Key(pid); if (k == null) return false; Load(); return set.Contains(k); }
        public static int Count { get { Load(); return order.Count; } }

        /// <summary>Blocks the player with this id. <paramref name="label"/> is the name shown on the row (kept only to list the block).</summary>
        public static bool Block(string pid, string label)
        {
            string k = Key(pid); if (k == null) return false; Load();
            if (set.Contains(k)) return true;
            if (order.Count >= Max) { set.Remove(order[0]); order.RemoveAt(0); labels.RemoveAt(0); }   // oldest drops off
            set.Add(k); order.Add(k); labels.Add(CleanLabel(label)); Save(); return true;
        }

        public static bool Unblock(string pid)
        {
            string k = Key(pid); if (k == null) return false; Load();
            if (!set.Remove(k)) return false;
            int i = order.IndexOf(k); order.RemoveAt(i); labels.RemoveAt(i); Save(); return true;
        }

        /// <summary>For the "Blocked players" list: pids and the names they had when blocked.</summary>
        public static void Snapshot(List<string> pids, List<string> names) { Load(); pids.Clear(); names.Clear(); pids.AddRange(order); names.AddRange(labels); }
    }
}
