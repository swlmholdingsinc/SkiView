using NUnit.Framework;

namespace SkiView.Wave3.Tests
{
    /// <summary>10c-store-rules: each store-deck code that had no W3 row is transcribed from IWWF Waterski Rules 2026
    /// (Version 1, 1 March 2026) rule 9.22 Trick Value Chart, 1 SKI columns (Pag. 44-46), and checked against that cite.
    /// Values never guessed: a code without a sourced 1-ski row is absent from the table (Judge = UnknownCode).
    /// None of these rows appear in the 27 Apr 2026 amendments 9.22 table (effective 31 Mar 2027), so they do not change on that date.</summary>
    public class W3StoreCodeValueTests
    {
        // IWWF name is the 9.22 DESCRIPTION cell, with the section heading when the cell itself is abbreviated (e.g. "B-B").
        public struct Cite
        {
            public string code, iwwfCode, iwwfName, no, page, section, cite, status;
            public short bas, rev;
            public bool wake, flip, toe;
        }

        const string Book = "IWWF Waterski Rules 2026 (Version 1, 1 March 2026)";
        const string Rule = "rule 9.22 Trick Value Chart";
        const string Amend = "unchanged by 2026 Amendments Pag. 1 (effective 31 Mar 2027; this code is not in that table)";

        static Cite C(string code, string iwwfCode, string iwwfName, string no, string page, string section, short bas, short rev, bool wake, bool flip, bool toe, string status = "SOURCED")
            => new Cite
            {
                code = code, iwwfCode = iwwfCode, iwwfName = iwwfName, no = no, page = page, section = section,
                bas = bas, rev = rev, wake = wake, flip = flip, toe = toe, status = status,
                cite = $"{Book}, {Rule}, {page}, {section}, code {iwwfCode}, No. {no}, 1 SKI BAS {bas} / REV {rev}. {Amend}."
            };

        // Visual confirmation: store-port/refs/pages/p-049.png .. p-052.png (PDF pp. 49-52 = printed Pag. 44-47).
        public static readonly Cite[] StoreDeckCites =
        {
            C("WO",   "WO",          "360 F-F (Wake Turns)",                 "16", "Pag. 45", "WAKE TURNS",  150, 150, true,  false, false),
            C("WBB",  "WBB",         "B-B (Wake Turns, 360)",                "17", "Pag. 45", "WAKE TURNS",  150, 150, true,  false, false),
            C("W5B",  "W5B",         "540 F-B (Wake Turns)",                 "18", "Pag. 45", "WAKE TURNS",  310, 310, true,  false, false),
            C("BFL",  "BFL/WFLIPB",  "Backward Somersault",                  "52", "Pag. 46", "FLIPS",       500, 500, true,  true,  false),
            C("FFL",  "FFL/WFLIPF",  "Forward Somersault",                   "59", "Pag. 46", "FLIPS",       800, 800, true,  true,  false),
            C("BFLB", "BFLB",        "180 Wake Flip Half Twist F-B",         "53", "Pag. 46", "FLIPS",       750, 750, true,  true,  false),
            C("TS",   "TS",          "Toehold side slide",                   "2",  "Pag. 44", "SURFACE TURNS",130,130, false, false, true),
            C("TB",   "TB",          "180 F-B Toehold",                      "8",  "Pag. 44", "SURFACE TURNS",100,100, false, false, true),
            C("TF",   "TF",          "B-F Toehold",                          "9",  "Pag. 44", "SURFACE TURNS",100,100, false, false, true),
            C("TO",   "TO",          "360 F-F Toehold",                      "10", "Pag. 44", "SURFACE TURNS",200,200, false, false, true),
            C("TBB",  "TBB",         "B-B Toehold",                          "11", "Pag. 44", "SURFACE TURNS",200,200, false, false, true),
            C("TWB",  "TWB",         "180 F-B Toehold (Wake Turns)",         "29", "Pag. 45", "WAKE TURNS",  150, 150, true,  false, true),
            C("TWF",  "TWF",         "B-F Toehold (Wake Turns)",             "30", "Pag. 45", "WAKE TURNS",  150, 150, true,  false, true),
            C("TWO",  "TWO",         "360 F-F Toehold (Wake Turns)",         "31", "Pag. 45", "WAKE TURNS",  300, 300, true,  false, true),
            C("TWBB", "TWBB",        "B-B Toehold (Wake Turns)",             "32", "Pag. 45", "WAKE TURNS",  330, 330, true,  false, true),
        };

        [Test] public void Every_store_deck_code_has_a_row_matching_its_IWWF_922_cite()
        {
            Assert.AreEqual(15, StoreDeckCites.Length, "WO WBB W5B BFL FFL BFLB + 9 toe codes");
            foreach (Cite c in StoreDeckCites)
            {
                int i = W3TrickRules.IndexOf(c.code);
                Assert.GreaterOrEqual(i, 0, c.code + " must be in the table: " + c.cite);
                TrickRow r = W3TrickRules.Table[i];
                Assert.AreEqual(c.bas, r.bas, c.code + " basic: " + c.cite);
                Assert.AreEqual(c.rev, r.rev, c.code + " reverse: " + c.cite);
                Assert.AreEqual(c.wake, r.wake, c.code + " wake flag from section " + c.section);
                Assert.AreEqual(c.flip, r.flip, c.code + " flip flag from section " + c.section);
                Assert.AreEqual(c.toe, r.toe, c.code);
                Assert.AreEqual("SOURCED", c.status, c.code);
                StringAssert.Contains("9.22", c.cite);
                StringAssert.Contains(c.page, c.cite);
                StringAssert.Contains("No. " + c.no, c.cite);
                StringAssert.Contains("1 SKI BAS " + c.bas, c.cite);
                StringAssert.Contains("REV " + c.rev, c.cite);
                StringAssert.Contains("31 Mar 2027", c.cite);
            }
        }

        [Test] public void Store_deck_codes_map_to_the_cited_IWWF_code_name()
        {
            foreach (Cite c in StoreDeckCites)
            {
                StringAssert.Contains(c.code == "BFL" ? "BFL" : c.code == "FFL" ? "FFL" : c.code, c.iwwfCode, c.code);
                Assert.IsFalse(string.IsNullOrEmpty(c.iwwfName), c.code);
                StringAssert.Contains(c.page, c.cite);
            }
            // official alternate names printed in the CODE cell
            Assert.AreEqual("BFL/WFLIPB", StoreDeckCites[3].iwwfCode);
            Assert.AreEqual("FFL/WFLIPF", StoreDeckCites[4].iwwfCode);
            Assert.AreEqual("Backward Somersault", StoreDeckCites[3].iwwfName);
            Assert.AreEqual("Forward Somersault", StoreDeckCites[4].iwwfName);
            Assert.AreEqual("180 Wake Flip Half Twist F-B", StoreDeckCites[5].iwwfName);
        }

        [Test] public void No_store_deck_add_on_row_changes_on_31_Mar_2027()
        {
            // The amendments 9.22 table (Pag. 1; also printed in the March 2026 book Pag. 47 with an earlier date) lists only
            // W7B, TWLF, SL7F, BFLO, BFL5B, BFL5F, FFLB, FFLBB, FFL5F, BFLSLBB, BFLSLO, BFLSL5F, FFLSL5F.
            string[] changed = { "W7B", "TWLF", "SL7F", "BFLO", "BFL5B", "BFL5F", "FFLB", "FFLBB", "FFL5F", "BFLSLBB", "BFLSLO", "BFLSL5F", "FFLSL5F" };
            foreach (Cite c in StoreDeckCites)
            {
                CollectionAssert.DoesNotContain(changed, c.code, c.code + " must not be treated as a 31 Mar 2027 change");
                Assert.AreEqual("SOURCED", c.status);
            }
        }

        [Test] public void Still_uncharted_codes_stay_zero_and_UnknownCode_never_guessed()
        {
            foreach (string c in new[] { "5F", "5B", "W5F", "W7F", "BFLF", "BFLBB", "FFLF" })
            {
                Assert.AreEqual(-1, W3TrickRules.IndexOf(c), c + " stays out of the table (UNSOURCED for this add-on / not a store-deck code)");
            }
            var j = new W3TrickRules(); j.BeginRound(); j.BeginPass(1);
            var v = j.Judge(new TrickAttempt { row = -1, rotationOk = true, clockAtFinish = 5f, airPeakM = float.PositiveInfinity });
            Assert.IsFalse(v.credited);
            Assert.AreEqual(TrickReason.UnknownCode, v.reason);
            Assert.AreEqual(0, v.pts);
        }

        [Test] public void Sourced_rows_credit_the_cited_points()
        {
            foreach (Cite c in StoreDeckCites)
            {
                var j = new W3TrickRules(); j.BeginRound(); j.BeginPass(1);
                var a = new TrickAttempt { row = W3TrickRules.IndexOf(c.code), rotationOk = true, clockAtFinish = 5f, wasAirborne = c.wake || c.flip, airPeakM = 2f };
                var b = j.Judge(a);
                Assert.IsTrue(b.credited, c.code + " " + c.cite);
                Assert.AreEqual(c.bas, b.pts, c.cite);
                j.Commit(b);
                a.reverse = true;
                var r = j.Judge(a);
                Assert.IsTrue(r.credited, c.code + " reverse " + c.cite);
                Assert.IsTrue(r.asReverse);
                Assert.AreEqual(c.rev, r.pts, c.cite);
            }
        }
    }
}
