#if SKIVIEW_NEW_LAKES
namespace SkiView.UI
{
    /// <summary>New hero lakes pack (Mamta 04 §2, Dec 11 2026): nightfire, glaciermirror, calderacove; LAKES[] goes 10 -> 13, and the 9 regional lakes
    /// carry Scott's locked display names (Dec 11 2026; ids unchanged). Pure C#, no Unity types. Two users: the Run Setup LAKE row caption (SetupHint)
    /// and the LAKES table contract check (Validate, called by SkiViewUI.NewLakesCheck for Diego's editor contract test). Nothing here runs per frame.
    /// Data: 13 rows x 8 fields of interned literals. Validate is O(n^2) on ids (n = 13: 78 compares), 0 bytes allocated.</summary>
    public static class SkiNewLakes
    {
        public const int LakeCount = 13;
        public const string HomeId = "skiview";
        public const string ScenePrefix = "SkiViewLake_";   // SkiViewBoot.SceneKey: "SkiViewLake_" + id for every lake but the home lake
        public static readonly string[] NewIds = { "nightfire", "glaciermirror", "calderacove" };

        public enum Fault : byte { None, Count, HomeNotFirst, Id, DuplicateId, Name, Region, Blurb, Color, MissingNew, NewNoJump }

        /// <summary>Run Setup LAKE row caption: the r12 wording with the count taken from LAKES. SetupHint(10, j) is the r12 literal byte for byte.
        /// Allocates one string (menu build only, never per frame).</summary>
        public static string SetupHint(int count, bool jumpPanel)
        {
            return count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + (jumpPanel ? " LAKES · GREY = NO JUMP COURSE · ALL LAKES FOR DETAILS" : " LAKES · ALL LAKES FOR DETAILS");
        }

        /// <summary>"#RRGGBB", hex digits 0-9 A-F a-f.</summary>
        public static bool IsHex6(string s)
        {
            if (s == null || s.Length != 7 || s[0] != '#') return false;
            for (int i = 1; i < 7; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>Lake id: 1-24 chars, a-z only (it becomes a scene name, a Resources path and a saved-settings key suffix).</summary>
        public static bool IsLakeId(string s)
        {
            if (s == null || s.Length == 0 || s.Length > 24) return false;
            for (int i = 0; i < s.Length; i++) if (s[i] < 'a' || s[i] > 'z') return false;
            return true;
        }

        /// <summary>Display caps line (name, region): non-empty, no a-z, no leading / trailing space.</summary>
        public static bool IsCapsLine(string s)
        {
            if (s == null || s.Length == 0 || s[0] == ' ' || s[s.Length - 1] == ' ') return false;
            for (int i = 0; i < s.Length; i++) if (s[i] >= 'a' && s[i] <= 'z') return false;
            return true;
        }

        /// <summary>Blurb: 20-200 chars, ends with a full stop.</summary>
        public static bool IsBlurb(string s)
        {
            return s != null && s.Length >= 20 && s.Length <= 200 && s[s.Length - 1] == '.';
        }

        /// <summary>The LAKES table split into parallel arrays (row i = LAKES[i]). First fault wins; row = its index, -1 when clean
        /// (Count: row = -1; MissingNew: row = index into NewIds).</summary>
        public static Fault Validate(string[] ids, string[] names, string[] regions, string[] blurbs, bool[] jump,
            string[] decks, string[] bands, string[] accents, out int row)
        {
            row = -1;
            if (ids == null || names == null || regions == null || blurbs == null || jump == null || decks == null || bands == null || accents == null) return Fault.Count;
            int n = ids.Length;
            if (n != LakeCount || names.Length != n || regions.Length != n || blurbs.Length != n || jump.Length != n
                || decks.Length != n || bands.Length != n || accents.Length != n) return Fault.Count;
            if (System.Array.IndexOf(ids, HomeId) < 0) { row = 0; return Fault.HomeNotFirst; }   // Dec 12 2026: new lakes lead the list; home must be present
            for (int i = 0; i < n; i++)
            {
                row = i;
                if (!IsLakeId(ids[i])) return Fault.Id;
                for (int j = i + 1; j < n; j++) if (ids[j] == ids[i]) { row = j; return Fault.DuplicateId; }
                if (!IsCapsLine(names[i])) return Fault.Name;
                if (!IsCapsLine(regions[i])) return Fault.Region;
                if (!IsBlurb(blurbs[i])) return Fault.Blurb;
                if (!IsHex6(decks[i]) || !IsHex6(bands[i]) || !IsHex6(accents[i])) return Fault.Color;
            }
            for (int k = 0; k < NewIds.Length; k++)
            {
                row = k;
                int at = System.Array.IndexOf(ids, NewIds[k]);
                if (at < 0) return Fault.MissingNew;
                if (!jump[at]) { row = at; return Fault.NewNoJump; }
            }
            row = -1;
            return Fault.None;
        }

        /// <summary>How many lakes (home lake excluded) have no "SkiViewLake_" + id entry in sceneNames (Build Settings scene names, no path or
        /// extension). For Diego's §1 Build Settings check. 0 bytes allocated.</summary>
        public static int ScenesMissing(string[] ids, string[] sceneNames)
        {
            if (ids == null) return 0;
            int missing = 0, pl = ScenePrefix.Length;
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (id == HomeId) continue;
                bool found = false;
                for (int j = 0; sceneNames != null && j < sceneNames.Length && !found; j++)
                {
                    string s = sceneNames[j];
                    found = s != null && id != null && s.Length == pl + id.Length
                        && string.CompareOrdinal(s, 0, ScenePrefix, 0, pl) == 0 && string.CompareOrdinal(s, pl, id, 0, id.Length) == 0;
                }
                if (!found) missing++;
            }
            return missing;
        }
    }
}
#endif
