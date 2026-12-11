using NUnit.Framework;

namespace SkiView.Wave3.Tests
{
    /// <summary>IWWF 9.08 / 9.15-9.22 validation (TRICK_WAVE3_SPEC.md section 4) - the rules half of Blake's TRK-EVT-02 and the
    /// spec's engineering deltas.</summary>
    public class W3TrickRulesTests
    {
        static int Row(string c) { int r = W3TrickRules.IndexOf(c); Assert.GreaterOrEqual(r, 0, c); return r; }
        static TrickAttempt A(string code, bool rev = false, float clock = 5f, float peak = float.PositiveInfinity, bool air = false)
            => new TrickAttempt { row = Row(code), reverse = rev, rotationOk = true, airPeakM = peak, clockAtFinish = clock, wasAirborne = air };
        static W3TrickRules Fresh() { var r = new W3TrickRules(); r.BeginRound(); r.BeginPass(1); return r; }
        static TrickVerdict Credit(W3TrickRules r, TrickAttempt a) { var v = r.Judge(a); r.Commit(v); return v; }

        [Test] public void IWWF915_in_time_only_with_ski_on_water_by_0()
        {
            var r = Fresh();
            Assert.IsTrue(r.Judge(A("B", clock: 0f)).credited, "on the water at exactly 0.00");
            Assert.AreEqual(TrickReason.OutOfTime, r.Judge(A("B", clock: -0.001f)).reason);
            Assert.AreEqual(TrickReason.OutOfTimeAirborne, r.Judge(A("WB", clock: -0.001f, air: true)).reason);
        }

        [Test] public void Spec24_no_wake_points_without_air_peak()
        {
            var r = Fresh();
            Assert.AreEqual(TrickReason.NoWakeLift, r.Judge(A("WB", peak: 0.249f, air: true)).reason);
            Assert.IsTrue(r.Judge(A("WB", peak: 0.25f, air: true)).credited);
            Assert.AreEqual(TrickReason.NoWakeLift, r.Judge(A("BFLO", peak: 0.49f, air: true)).reason);
            Assert.IsTrue(r.Judge(A("BFLO", peak: 0.50f, air: true)).credited);
            Assert.IsTrue(r.Judge(A("B", peak: 0f)).credited, "surface tricks need no air");
        }

        [Test] public void IWWF919_reverse_scores_after_basic_in_the_same_pass_without_a_time_cap()
        {
            var r = Fresh();
            Assert.IsTrue(Credit(r, A("O")).credited);
            var v = Credit(r, A("O", rev: true));   // any time later in the pass: the live 1.2 s cap is gone
            Assert.IsTrue(v.credited); Assert.IsTrue(v.asReverse); Assert.AreEqual(90, v.pts);
        }

        [Test] public void IWWF919_reverse_in_pass2_of_a_pass1_basic_scores_nothing()
        {
            var r = Fresh(); Credit(r, A("B")); r.BeginPass(2);
            Assert.AreEqual(TrickReason.ReverseNeedsBasicSamePass, r.Judge(A("B", rev: true)).reason);
        }

        [Test] public void IWWF919_reverse_without_basic_is_downgraded_to_the_basic()
        {
            var r = Fresh();
            var v = Credit(r, A("F", rev: true));
            Assert.IsTrue(v.credited); Assert.IsFalse(v.asReverse);
            Assert.IsTrue(r.BasicInRound(Row("F"))); Assert.IsFalse(r.ReverseInRound(Row("F")));
            Assert.IsTrue(Credit(r, A("F", rev: true)).asReverse, "now the reverse scores");
        }

        [Test] public void IWWF919_no_repeat_across_the_round()
        {
            var r = Fresh(); Credit(r, A("BB")); Credit(r, A("BB", rev: true)); r.BeginPass(2);
            Assert.AreEqual(TrickReason.Repeat, r.Judge(A("BB")).reason);
            Assert.AreEqual(TrickReason.Repeat, r.Judge(A("BB", rev: true)).reason);
        }

        [Test] public void IWWF919_six_flip_cap_per_round_and_cap_does_not_touch_other_tricks()
        {
            var r = Fresh();
            string[] flips = { "BFLO", "BFL5B", "BFL5F", "FFLB", "FFLBB", "FFL5F" };
            for (int i = 0; i < flips.Length; i++) { if (i == 3) r.BeginPass(2); Assert.IsTrue(Credit(r, A(flips[i], peak: 1f, air: true)).credited, flips[i]); }
            Assert.AreEqual(6, r.CreditedFlips);
            Assert.AreEqual(TrickReason.FlipCap, r.Judge(A("BFLSLO", peak: 1f, air: true)).reason);
            Assert.IsTrue(r.Judge(A("W7B", peak: 1f, air: true)).credited, "non-flip still scores");
        }

        [Test] public void IWWF922_nov2026_values_exact()
        {
            (string c, int v)[] want =
            {
                ("W7B", 500), ("TWLF", 400), ("SL7F", 900), ("BFLO", 850), ("BFL5B", 950), ("BFL5F", 900), ("FFLB", 900),
                ("FFLBB", 1050), ("FFL5F", 1100), ("BFLSLBB", 950), ("BFLSLO", 950), ("BFLSL5F", 1030), ("FFLSL5F", 1150),
            };
            foreach (var (c, v) in want) Assert.AreEqual(v, W3TrickRules.Table[Row(c)].bas, c);
            Assert.That(W3TrickRules.Table.Length, Is.LessThanOrEqualTo(64), "bitset rows");
        }

        [Test] public void Uncharted_codes_are_denied_not_guessed()
        {
            Assert.AreEqual(-1, W3TrickRules.IndexOf("5F"));
            var r = Fresh();
            Assert.AreEqual(TrickReason.UnknownCode, r.Judge(new TrickAttempt { row = -1, rotationOk = true, clockAtFinish = 5f }).reason);
        }

        [Test] public void Judge_is_pure_and_commit_keeps_invariants()
        {
            var r = Fresh(); var a = A("S");
            var v1 = r.Judge(a); var v2 = r.Judge(a);
            Assert.AreEqual(v1.credited, v2.credited); Assert.IsFalse(r.BasicInRound(a.row), "Judge does not mutate");
            r.Commit(new TrickVerdict { row = a.row, credited = false }); Assert.IsFalse(r.BasicInRound(a.row), "denials never commit");
            r.Commit(v1); Assert.IsTrue(r.BasicInRound(a.row)); Assert.IsTrue(r.BasicThisPass(a.row));
            r.BeginPass(2); Assert.IsFalse(r.BasicThisPass(a.row)); Assert.IsTrue(r.BasicInRound(a.row));
        }

        [Test] public void IWWF917_pending_confirms_after_045s_clean_and_force_confirm()
        {
            var p = new W3PendingCredit(); p.Start(new TrickVerdict { credited = true });
            float t = 0f; W3PendingCredit.Outcome o;
            do { o = p.Step(1f / 60f, false); t += 1f / 60f; } while (o == W3PendingCredit.Outcome.Waiting);
            Assert.AreEqual(W3PendingCredit.Outcome.Confirmed, o);
            Assert.That(t, Is.InRange(W3TrickRules.ConfirmS, W3TrickRules.ConfirmS + 1f / 60f + 1e-4f));
            Assert.AreEqual(W3PendingCredit.Outcome.Idle, p.Step(1f, true), "resolved: a later fall does not zero it");
            p.Start(new TrickVerdict { credited = true });
            Assert.AreEqual(W3PendingCredit.Outcome.Confirmed, p.ForceConfirm());
        }

        [Test] public void Reason_texts_cover_spec_toasts()
        {
            Assert.AreEqual("Out of time — airborne at horn", W3TrickRules.ReasonText(TrickReason.OutOfTimeAirborne));
            Assert.AreEqual("6-flip cap", W3TrickRules.ReasonText(TrickReason.FlipCap));
            Assert.AreEqual("Fell after finish", W3TrickRules.ReasonText(TrickReason.FellAfterFinish));
            Assert.AreEqual("No wake lift", W3TrickRules.ReasonText(TrickReason.NoWakeLift));
        }
    }
}
