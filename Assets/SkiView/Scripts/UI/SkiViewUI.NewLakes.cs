#if SKIVIEW_NEW_LAKES
namespace SkiView.UI
{
    public partial class SkiViewUI
    {
        /// <summary>New lakes pack: contract check of the LAKES table (13 rows, unique a-z ids, home lake first, caps names / regions,
        /// blurbs, #RRGGBB livery, the 3 new lakes present with a jump course). For an editor contract test, e.g.
        /// F(SkiViewUI.NewLakesCheck(out int row) == SkiNewLakes.Fault.None, "LAKES table"). Allocates 8 small arrays; never call per frame.</summary>
        public static SkiNewLakes.Fault NewLakesCheck(out int row)
        {
            int n = LAKES.Length;
            var ids = new string[n]; var names = new string[n]; var regions = new string[n]; var blurbs = new string[n];
            var jump = new bool[n]; var decks = new string[n]; var bands = new string[n]; var accents = new string[n];
            for (int i = 0; i < n; i++)
            {
                var l = LAKES[i];
                ids[i] = l.id; names[i] = l.name; regions[i] = l.region; blurbs[i] = l.blurb;
                jump[i] = l.jump; decks[i] = l.deck; bands[i] = l.band; accents[i] = l.accent;
            }
            return SkiNewLakes.Validate(ids, names, regions, blurbs, jump, decks, bands, accents, out row);
        }
    }
}
#endif
