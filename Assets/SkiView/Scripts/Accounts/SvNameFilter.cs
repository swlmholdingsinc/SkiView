using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SkiView.Accounts
{
    /// <summary>
    /// Player-name filter (English only). Same algorithm and same wordlist as the Worker (server/src/nameFilter.ts); the shared test
    /// vectors in tests/name-filter-vectors.tsv are run against both so they cannot drift.
    /// Pipeline: (1) charset and length, (2) personal data on the RAW text (email, URL, phone), (3) normalise (lower case, accents,
    /// leet, separators dropped, repeats collapsed) and match the editable wordlist, (4) reserved / impersonation words.
    /// Wordlist: Resources/SvNameFilter/wordlist.txt, sections "[category:mode]", modes contains | word | raw, plus [allow] (exemptions).
    /// This is a baseline, not a guarantee: Report + Block + the server queue are the backstop (Apple 1.2).
    /// </summary>
    public static class SvNameFilter
    {
        public enum Verdict { Ok = 0, Format = 1, Profanity = 2, Hate = 3, Sexual = 4, Violence = 5, Pii = 6, Reserved = 7, Unavailable = 8, Protected = 9 }

        public const int MinLen = 3, MaxLen = 16;
        public const string ResourcePath = "SvNameFilter/wordlist";

        sealed class Term { public string t; public Verdict v; }
        static readonly List<Term> contains = new List<Term>(), words = new List<Term>(), raws = new List<Term>();
        static readonly List<string> allow = new List<string>();
        static bool loaded, available;

        // Protected real people (Spencer Dec 10 Q6): the WHOLE normalised name must equal a protected name ("Jane Doe" is refused if listed,
        // "Jane Doeson" is fine). The list ships as SHA-256 hashes (Resources/SvNameFilter/protected.txt, generated from server/protected-names.txt)
        // so the shipped game does not carry a readable list of real people. Same normalisation as server/src/protected.ts; shared vectors in tests/protected-vectors.tsv.
        public const string ProtectedResourcePath = "SvNameFilter/protected";
        const string ProtectedSalt = "svp1|";
        static readonly HashSet<string> protectedHashes = new HashSet<string>();
        static bool protectedLoaded;

        /// <summary>Tests and tools feed the list directly; the game loads the Resources TextAsset on first use.</summary>
        public static void SetWordlist(string text) { Parse(text); }
        public static void Reset() { loaded = false; available = false; contains.Clear(); words.Clear(); raws.Clear(); allow.Clear(); protectedHashes.Clear(); protectedLoaded = false; }

        static void EnsureLoaded()
        {
            if (loaded) return;
            var ta = Resources.Load<TextAsset>(ResourcePath);
            if (ta == null) { loaded = true; available = false; Debug.LogWarning("[SkiView] name filter: Resources/" + ResourcePath + " missing, names fail closed"); return; }
            Parse(ta.text);
        }

        static void Parse(string text)
        {
            contains.Clear(); words.Clear(); raws.Clear(); allow.Clear();
            Verdict cat = Verdict.Profanity; string mode = "contains"; bool isAllow = false;
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw; int hash = line.IndexOf('#'); if (hash >= 0) line = line.Substring(0, hash);
                line = line.Trim(); if (line.Length == 0) continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    string[] p = line.Substring(1, line.Length - 2).Trim().ToLowerInvariant().Split(':');
                    isAllow = p[0] == "allow"; mode = p.Length > 1 ? p[1] : "contains";
                    cat = p[0] == "hate" ? Verdict.Hate : p[0] == "sexual" ? Verdict.Sexual : p[0] == "violence" ? Verdict.Violence
                        : p[0] == "reserved" ? Verdict.Reserved : p[0] == "pii" ? Verdict.Pii : Verdict.Profanity;
                    continue;
                }
                string term = line.ToLowerInvariant();
                if (isAllow) { allow.Add(Collapse(Compact(Leet(term, false)))); continue; }
                if (mode == "raw") raws.Add(new Term { t = term, v = cat });
                else if (mode == "word") words.Add(new Term { t = Compact(Leet(term, false)), v = cat });          // whole token, repeats NOT collapsed ("ass" must not match "as")
                else contains.Add(new Term { t = Collapse(Compact(Leet(term, false))), v = cat });                 // anywhere in the name, repeats collapsed (fuuuck)
            }
            loaded = true; available = contains.Count + words.Count + raws.Count > 0;
        }

        /// <summary>Tests feed the hash list directly; the game loads the Resources TextAsset on first use.</summary>
        public static void SetProtected(string text)
        {
            protectedHashes.Clear();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw; int h = line.IndexOf('#'); if (h >= 0) line = line.Substring(0, h);
                line = line.Trim().ToLowerInvariant(); if (line.Length == 64) protectedHashes.Add(line);
            }
            protectedLoaded = true;
        }

        static void EnsureProtected()
        {
            if (protectedLoaded) return;
            var ta = Resources.Load<TextAsset>(ProtectedResourcePath);
            if (ta == null) { protectedLoaded = true; Debug.LogWarning("[SkiView] name filter: Resources/" + ProtectedResourcePath + " missing, protected names are only checked by the server"); return; }
            SetProtected(ta.text);
        }

        static string StripTrailing(string lower)
        {
            int e = lower.Length;
            while (e > 0) { char c = lower[e - 1]; if ((c >= '0' && c <= '9') || c == ' ' || c == '.' || c == '_' || c == '-') e--; else break; }
            return e == lower.Length ? lower : lower.Substring(0, e);
        }

        static string HashHex(string v)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] d = sha.ComputeHash(Encoding.UTF8.GetBytes(ProtectedSalt + v));
                var sb = new StringBuilder(64); for (int i = 0; i < d.Length; i++) sb.Append(d[i].ToString("x2")); return sb.ToString();
            }
        }

        /// <summary>True if the WHOLE name (ignoring case, spaces, dots, leet digits, repeated letters and a trailing number) is a protected person's name.
        /// Not per frame: called when a name is saved and once per leaderboard row when a board is fetched.</summary>
        public static bool IsProtected(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            EnsureProtected(); if (protectedHashes.Count == 0) return false;
            string lower = name.Trim().ToLowerInvariant(); string stripped = StripTrailing(lower);
            for (int pass = 0; pass < 2; pass++)
                for (int form = 0; form < 2; form++)
                {
                    string v = Collapse(Compact(Leet(form == 0 ? lower : stripped, pass == 1)));
                    if (v.Length >= 4 && protectedHashes.Contains(HashHex(v))) return true;
                }
            return false;
        }

        /// <summary>Full check for a name the player is about to save.</summary>
        public static Verdict Check(string name)
        {
            EnsureLoaded(); if (!available) return Verdict.Unavailable;
            if (name == null) return Verdict.Format;
            string n = name.Trim();
            if (n.Length < MinLen || n.Length > MaxLen) return Verdict.Format;
            for (int i = 0; i < n.Length; i++)
            {
                char c = n[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == ' ' || c == '.' || c == '_' || c == '-';
                if (!ok) return Verdict.Format;
            }
            var v = Content(n);
            return v == Verdict.Ok && IsProtected(n) ? Verdict.Protected : v;
        }

        /// <summary>Content-only check for a name that came from the server (a legacy name may be outside today's charset).</summary>
        public static Verdict CheckDisplay(string name)
        {
            EnsureLoaded(); if (!available) return Verdict.Ok;   // the server already filtered; do not blank the board if the list is missing
            if (string.IsNullOrEmpty(name)) return Verdict.Ok;
            return Content(name.Trim());
        }

        static Verdict Content(string n)
        {
            string lower = n.ToLowerInvariant();
            // 2. personal data on the raw text
            if (HasPii(lower)) return Verdict.Pii;
            foreach (var r in raws) if (lower.IndexOf(r.t, StringComparison.Ordinal) >= 0) return r.v;
            // 3. wordlist on normalised text, both readings of '1' (i and l)
            for (int pass = 0; pass < 2; pass++)
            {
                string spaced = Leet(lower, pass == 1);                 // separators kept, to find whole words
                string plain = Compact(spaced);                          // separators dropped
                string compact = Collapse(plain);                        // ...and repeats collapsed
                foreach (var a in allow) compact = compact.Replace(a, "");
                foreach (var t in contains) if (compact.IndexOf(t.t, StringComparison.Ordinal) >= 0) return t.v;
                foreach (var t in words)
                {
                    if (SameWord(plain, t.t)) return t.v;                // "a s s" / "a.s.s"
                    if (HasWord(spaced, t.t)) return t.v;
                }
            }
            return Verdict.Ok;
        }

        /// <summary>True when a whole token (split on anything that is not a letter or digit) equals the term, allowing a stretched run (assss).</summary>
        static bool HasWord(string spaced, string term)
        {
            int i = 0, n = spaced.Length;
            while (i < n)
            {
                while (i < n && !IsAlnum(spaced[i])) i++;
                int s = i; while (i < n && IsAlnum(spaced[i])) i++;
                if (i > s && SameWord(spaced.Substring(s, i - s), term)) return true;
            }
            return false;
        }

        static bool SameWord(string token, string term) { return token == term || Reduce(token, 2) == term || Reduce(token, 1) == term; }

        /// <summary>Shorten every run of 3 or more equal characters to <paramref name="to"/> (1 or 2); shorter runs are untouched.</summary>
        static string Reduce(string s, int to)
        {
            var sb = new StringBuilder(s.Length); int i = 0;
            while (i < s.Length)
            {
                int j = i; while (j < s.Length && s[j] == s[i]) j++;
                int run = j - i; int keep = run >= 3 ? to : run;
                for (int k = 0; k < keep; k++) sb.Append(s[i]);
                i = j;
            }
            return sb.ToString();
        }

        static bool IsAlnum(char c) { return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'); }

        // ---------------------------------------------------------------- personal data
        static readonly string[] Tlds = { "com", "net", "org", "io", "gg", "co", "me", "tv", "xyz", "app", "info", "us", "uk", "ca", "ly", "to", "link", "gl", "be", "ru", "cn", "de", "fr", "edu", "gov", "biz", "dev", "ai", "shop", "site", "online" };

        static bool HasPii(string s)
        {
            if (s.IndexOf('@') >= 0) return true;
            if (s.Contains("://") || s.Contains("www.") || s.StartsWith("www") || s.Contains("http")) return true;
            if (s.Contains("(at)") || s.Contains("[at]") || s.Contains("(dot)") || s.Contains("[dot]") || s.Contains(" dot com") || s.Contains(" dot net") || s.Contains(" dot org")) return true;
            int digits = 0; for (int i = 0; i < s.Length; i++) if (s[i] >= '0' && s[i] <= '9') digits++;
            if (digits >= 7) return true;                                 // a phone number is at least 7 digits
            // ".tld" at the end of a token (name.com, my.site/xyz)
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '.') continue;
                int j = i + 1, k = j; while (k < s.Length && s[k] >= 'a' && s[k] <= 'z') k++;
                if (k > j && (k == s.Length || s[k] == '/' || s[k] == ' ' || s[k] == '.'))
                {
                    string tld = s.Substring(j, k - j);
                    for (int t = 0; t < Tlds.Length; t++) if (Tlds[t] == tld) return true;
                }
            }
            return false;
        }

        // ---------------------------------------------------------------- normalisation
        static char Accent(char c)
        {
            if (c < 0x80) return c;
            const string from = "àáâãäåçèéêëìíîïñòóôõöùúûüýÿ", to = "aaaaaaceeeeiiiinooooouuuuyy";
            int i = from.IndexOf(c); return i >= 0 ? to[i] : c;
        }

        /// <summary>Lower-case, accents and leet to letters. Separators survive (space . _ - and other symbols become ' ').</summary>
        static string Leet(string s, bool oneIsL)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = Accent(char.ToLowerInvariant(s[i]));
                switch (c)
                {
                    case '0': c = 'o'; break; case '1': c = oneIsL ? 'l' : 'i'; break; case '3': c = 'e'; break; case '4': c = 'a'; break;
                    case '5': c = 's'; break; case '7': c = 't'; break; case '@': c = 'a'; break; case '$': c = 's'; break; case '!': c = 'i'; break; case '+': c = 't'; break;
                }
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) c = ' ';
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Drop everything that is not a letter or digit.</summary>
        static string Compact(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++) { char c = s[i]; if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c); }
            return sb.ToString();
        }

        static string Collapse(string s)
        {
            if (s.Length < 2) return s;
            var sb = new StringBuilder(s.Length); char prev = '\0';
            for (int i = 0; i < s.Length; i++) { if (s[i] != prev) sb.Append(s[i]); prev = s[i]; }
            return sb.ToString();
        }

        /// <summary>"Skier" + 4 digits, stable for the same input (FNV-1a), used for names that fail the filter.</summary>
        public static string FallbackName(string seed)
        {
            uint h = 2166136261u; string s = (seed ?? "").ToLowerInvariant();
            for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619u; }
            return "Skier" + (1000 + (int)(h % 9000u));
        }

        /// <summary>Short upper-case message in the existing sign-in UI voice (same strings the server errors already map to).</summary>
        public static string Message(Verdict v)
        {
            switch (v)
            {
                case Verdict.Format: return "3–16 LETTERS, NUMBERS, SPACES, . _ -";
                case Verdict.Pii: return "NO EMAILS, PHONE NUMBERS OR LINKS IN A NAME";
                case Verdict.Unavailable: return "COULDN'T CHECK THE NAME · TRY AGAIN";
                case Verdict.Ok: return "";
                case Verdict.Protected: return "PLEASE PICK ANOTHER NAME";   // neutral on purpose: never says why or reveals the list
                default: return "PLEASE PICK ANOTHER NAME";
            }
        }
    }
}
