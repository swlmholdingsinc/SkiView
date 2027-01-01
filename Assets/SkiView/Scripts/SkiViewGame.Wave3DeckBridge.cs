using UnityEngine;

namespace SkiView
{
    /// <summary>Fold-in store rebase (Diego, 27 Nov 2026): compile bridge between Raymond's Wave 3 trick layer and the store Trick Deck.
    ///
    /// The Booster store SkiViewGame.Trick.cs is the "Trick Deck" engine (LatchTrickKeys / TriggerTrickAction / ExecuteTrickAction / StartTrickAnim,
    /// TPhase Off-Armed-Active-PassDone-Results). Raymond's W3 trick partials (Wave3Trick, Wave3Keys, Wave3KeysV2, Wave3AirSpin) were written against
    /// main's spin engine (ReadTrickInput / BeginSpin / AdvanceTrickSpin / CompleteSpin / FailTrick, trickSpin* state), which the store does not have.
    /// This partial declares the main-engine members those partials reference so the assembly compiles, mapped onto the store deck where a safe analog
    /// exists (side slide / spins / reverse become deck actions; toasts become the banner; denials go into the store trickLog).
    ///
    /// GATE: W3TrickDeckPorted = true since the store port 10c-store (Raymond, Q-RAY-T1, 28 Nov 2026): the W3 trick layer runs on the deck
    /// (SkiViewGame.Wave3DeckEngine.cs) and W3DeckGate passes the w3_trick_* switches through unchanged. OFF stays OFF: every w3_trick_* switch still
    /// defaults OFF and follows only w3_all (Booster test gate, missing / failed / stale = OFF), its own CLI / env override, or ForcedOff; w3_trick_keys
    /// additionally needs gate w3_trick_keys=1 and w3_trick_rules. With them all OFF no deck hook runs. Setting W3TrickDeckPorted back to false
    /// re-imposes the hard gate (all four forced OFF; -w3_trick_deck_bridge 1 / SKIVIEW_W3_TRICK_DECK_BRIDGE=1 is then the diagnostic override).
    /// The W3 jump sub-switches (w3_jump_*) are not affected: their hooks are re-anchored on the store jump (authored/store-rebase/10).</summary>
    public partial class SkiViewGame
    {
        public const bool W3TrickDeckPorted = true;   // 10c-store (Q-RAY-T1): ported; switches still default OFF
        static string w3DeckNote = "";
        static string w3DeckGuardNote = "";
        public static string W3DeckNote => w3DeckNote + w3DeckGuardNote;

        static W3Flags W3DeckGate(W3Flags f)
        {
            bool over = SkiViewArgs.On("w3_trick_deck_bridge");
            bool want = f.TrickCrestAir || f.TrickPoses || f.TrickRules || f.TrickKeys;
            // 10c-store-fix-v2 ship rule: the rig has no Flip branch (SkierRig.Wave3.cs W3TrickRig), so w3_trick_poses on the deck (which carries BFL / FFL / BFLB)
            // needs w3_trick_crest_air; otherwise poses are held OFF (it can only turn poses OFF, never anything ON). DIEGO_FLIP_BRANCH.md.
            bool posesWas = f.TrickPoses;
            f.TrickPoses = SkiView.Wave3.W3Trick.PosesAllowed(f.TrickPoses, f.TrickCrestAir, W3TrickDeckPorted);
            w3DeckGuardNote = posesWas && !f.TrickPoses ? " poses_guard=OFF(w3_trick_poses needs w3_trick_crest_air for deck flips)" : "";
            if (W3TrickDeckPorted || over) { w3DeckNote = "trick_deck=" + (W3TrickDeckPorted ? "ported" : "bridge-override"); return f; }
            f.TrickCrestAir = false; f.TrickPoses = false; f.TrickRules = false; f.TrickKeys = false;
            w3DeckNote = "trick_deck=gated" + (want ? "(w3_trick_* requested; held for the store Trick Deck port Q-RAY-T1)" : "");
            return f;
        }

        // ---- main spin-engine state referenced by the W3 partials (inert on the store deck unless the override is set) ----
        float trickSpinRemain;
        float trickSpinSpeed = 420f;   // main trickSpinSpeed (W3AirSpin.SurfaceRateDegS floor)
        float trickSpinTarget;
        TrickCode? trickSpinCode;
        bool trickSpinWake, trickSpinRev, trickFacingBack;
        float trickSlideT, trickCrestWindow;
        float trickLastCreditT = -99f;
        string trickLastBasicKey;
        bool trickFallThisPass, trickPopArmed;
        Vector2 trickSwipe0; float trickSwipeT;

        public bool TrickSpinning => Mathf.Abs(trickSpinRemain) > 0.5f || trickAnimating;

        // 10c-store: BeginSideSlide / BeginSpin are the ported main pipeline in SkiViewGame.Wave3DeckEngine.cs (the bridge mapped them to deck actions).

        /// <summary>Main FailTrick on the W3 deck engine (only reachable with a w3_trick_* switch ON): log, clear, end the pass as a fall
        /// (main EndTrickPass(true) = store FinishTrickPass(fell: true), which runs the IWWF 9.17 W3PendingOnFall and the 9.08 pass rule).</summary>
        void FailTrick(string reason)
        {
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewMicroCoach.NoteTrickFail(reason == "Fell after finish", leanRightDeg, Mathf.DeltaAngle(trickFacingBack ? 180f : 0f, trickYaw) * (trickSpinTarget < 0f ? -1f : 1f)); SetCoach(SkiViewMicroCoach.ResolveTrickFall(), 5f); SkiViewClinicJT.OnTrickFall();   // W3-11 / W3-13
#endif
            if (W3.TrickKeys && W3KeysFailLog(reason)) trickSpinCode = null;
            if (trickSpinCode != null) LogDenied(trickSpinCode.Value, trickSpinRev, 0, reason);
            trickSpinRemain = 0f; trickSpinCode = null; trickSlideT = 0f;
            trickFallThisPass = true;
            W3DeckSpinEnd();
            SkiAudio.Instance?.TrickFall();
            FinishTrickPass(fell: true);
        }

        void LogDenied(TrickCode code, bool reverse, int pts, string reason)
        {
            trickLog.Add(new TrickEntry { code = (reverse ? "R" : "") + code, name = TrickDisplayName(code), pts = 0, credited = false, reason = reason, reverse = reverse, pass = trickPass });
            ShowTrickToast(string.IsNullOrEmpty(reason) ? "✕ Denied" : $"✕ Denied · {reason}", false);
        }

        void ShowTrickToast(string msg, bool ok)
        {
            banner = msg; bannerT = 0.9f;
        }
    }
}
