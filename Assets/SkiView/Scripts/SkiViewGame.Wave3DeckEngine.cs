using SkiView.Wave3;
using UnityEngine;

namespace SkiView
{
    /// <summary>Store port 10c-store (Raymond, OWNER-INTENT Q-RAY-T1, 28 Nov 2026): the W3 trick layer on the Booster store Trick Deck.
    ///
    /// The store deck animates every trick on a fixed-duration smoothstep (StartTrickAnim) on its own ballistic hop. The W3 behaviours (v3.4 FINAL:
    /// hang-synced airborne rate with the 420 deg/s floor and the DERIVED clamp, the three rejection gates with OnW3TapRejected, credit only back
    /// on the water, the keyed IWWF 9.22 chain) are defined on main's rate-based spin pipeline. So, ONLY while w3_trick_crest_air or w3_trick_keys
    /// is ON (W3DeckEngine), the store TrickStep runs that pipeline, ported here with main's names and v3.4 hooks verbatim:
    ///   store TrickStep : sim.Step, PlaceSkier, KeepSkierOnWater
    ///                   -> W3DeckAirStep (crest detector + W3 parabola; replaces the store ballistic, trickAirY mirrors w3AirY)  [w3_trick_crest_air]
    ///                   -> ReadTrickInput (w3AirDt, latched w3_trick_keys input)
    ///                   -> W3DeckAction (store deck action -> BeginSpin / BeginSideSlide; BeginSpin's FIRST statement is the v3.4 gate)
    ///                   -> W3DeckAdvance (AdvanceTrickSpin, side-slide hold, flip visual) -> W3PendingStep -> clock (W3TrickHoldAtHorn)
    ///   = main's order AirStep -> ReadTrickInput -> AdvanceTrickSpin -> W3PendingStep -> clock, the order W3AirTapTests.Go mirrors.
    /// Every deck action keeps its store key / HUD button / autopilot entry (store bindings win) and its store code and chart; the deck's own
    /// yaw / flip / duration table is replaced by the W3 rotation (rate engine) and air (crest window + parabola). w3_trick_rules / w3_trick_poses
    /// alone keep the store deck engine (rules hook the store CreditTrick, poses read the deck anim through W3SpinTargetDeg / W3SpinDoneDeg).
    /// All switches OFF: no hook runs, the store deck path executes unchanged (each Trick.cs hook is `if (W3...) ... else &lt;store statement&gt;`
    /// or a guarded call before / after an unchanged store statement).
    /// Numbers: none new. Store pop speeds (crest_air OFF only) are [LIVE store] SkiViewGame.Trick.cs:582-693 (LaunchWakePop calls in ExecuteTrickAction); 420 / clamp / gates are v3.4.</summary>
    public partial class SkiViewGame
    {
        /// <summary>The switches that need main's rate-based spin pipeline on the deck. Read once per session (W3 is a cached struct).</summary>
        bool W3DeckEngine => W3.TrickCrestAir || W3.TrickKeys;

        // one-call arguments from W3DeckAction to BeginSpin (cleared right after the call)
        string w3DeckAct; float w3DeckFlipReq, w3DeckPopV; TrickCode w3DeckRevCode;
        // running trick (set in BeginSpin, cleared on credit / fail / pass reset)
        float w3SpinFlip; bool w3SpinStartBack, w3SpinDeck; float w3StoreAirV0;
        bool w3DeckAnimVoid;   // w3_trick_rules on the deck engine: an airborne deck anim at the horn is void (IWWF 9.15)
        W3Trick.SideSlide w3Slide;   // 10c-store-fix-v2: side slide blends in AND out, each <= W3Trick.SideSlideBlendS in whole frames

        /// <summary>W3TrickClearPass: engine state per pass (the store ResetTrickState resets yaw / stance / air).</summary>
        void W3DeckReset()
        {
            trickSpinRemain = 0f; trickSpinTarget = 0f; trickSpinCode = null; trickSpinWake = false; trickSpinRev = false;
            trickFacingBack = false; trickSlideT = 0f; trickCrestWindow = 0f; trickPopArmed = false;
            w3SpinFlip = 0f; w3SpinDeck = false; w3StoreAirV0 = 0f; w3DeckAnimVoid = false; w3DeckAct = null;
            w3Slide = default;
            W3KeysLatchClear();
        }

        // ================= air (w3_trick_crest_air) =================
        /// <summary>Store TrickStep, in place of the store ballistic: crest detector, then the W3 parabola (W3AirStep writes trickAirY).</summary>
        void W3DeckAirStep(float dt)
        {
            W3CrestStep(dt);
            W3AirStep(dt);
        }

        // ================= input =================
        /// <summary>Main ReadTrickInput, store port: the step dt for the v3.x late-spin gate, then the latched w3_trick_keys input
        /// (W3KeysLatch ran in Update, the store LatchTrickKeys pattern). The store deck keys / HUD / autopilot arrive as trickPendingAction.</summary>
        void ReadTrickInput(float dt)
        {
            w3AirDt = dt;   // Wave 3 (w3_trick_crest_air): step for the late-spin gate (SkiViewGame.Wave3AirSpin.cs)
            if (tphase != TPhase.Armed && tphase != TPhase.Active) { W3KeysLatchClear(); return; }
            if (W3.TrickKeys) W3KeysRead(dt);   // Wave 3 (w3_trick_keys): U/I chain, chords H/J/G/K, stick, swipe, pad, O reverse
        }

        /// <summary>Store ExecuteTrickAction under W3DeckEngine. Same entry for keys, HUD deck and autopilot; same store codes.</summary>
        void W3DeckAction(string act)
        {
            if (autopilot && trickSpinCode != null) return;   // the demo waits for the committed trick to land (no cue every step)
            if (act == "pop")
            {
                if (TrickSpinning || trickSlideT > 0f) return;   // store: pop only when not animating
                if (tphase == TPhase.Armed) tphase = TPhase.Active;   // [LIVE store] ExecuteTrickAction pop (Trick.cs:581)
                trickPopArmed = true;   // main: Space arms the next spin; with w3_trick_crest_air a pop alone never launches (spec 2.4)
                if (!W3.TrickCrestAir)
                {   // crest_air OFF (w3_trick_keys alone): the store pure wake hop stays, [LIVE store] Trick.cs:582-584
                    LaunchWakePop(4.55f);
                    banner = NearWake ? "WAKE POP! · PRESS W BACKFLIP / F FRONTFLIP / 3 360" : "HOP! · CUT ACROSS WAKES FOR BIGGER AIR";
                    bannerT = 1.6f;
                }
                return;
            }
            if (TrickSpinning || trickSlideT > 0f) return;   // main ReadTrickInput / store "if (trickAnimating) return;": busy = ignored
            if (tphase == TPhase.Armed) tphase = TPhase.Active;   // [LIVE store] ExecuteTrickAction
            if (tphase != TPhase.Active) return;
            if (act == "slide") { BeginSideSlide(1); return; }
            float yaw = 0f, dir = 1f, flip = 0f, pop = 0f; bool wakeReq = false, rev = false;
            switch (act)
            {
                // [LIVE store] SkiViewGame.Trick.cs ExecuteTrickAction yaw / flip / pop speed per action (pop speed used with w3_trick_crest_air OFF only)
                case "spinL": yaw = 180f; dir = -1f; pop = 3.9f; rev = !W3.TrickRules; break;   // store credits spinL with rev = dirSgn < 0
                case "spinR": yaw = 180f; dir = 1f; pop = 3.9f; break;
                case "spin360": yaw = 360f; pop = 4.45f; break;
                case "wake360": yaw = 360f; pop = 4.85f; wakeReq = true; break;
                case "wake540": yaw = 540f; pop = 5.35f; wakeReq = true; break;
                case "backflip": flip = -1f; pop = 5.65f; wakeReq = true; break;
                case "frontflip": flip = 1f; pop = 5.85f; wakeReq = true; break;
                case "flip180": yaw = 180f; flip = -1f; pop = 5.80f; wakeReq = true; break;
                case "toe360": yaw = 360f; pop = 3.6f; break;
                case "toeWakeBack": yaw = 180f; dir = -1f; pop = 4.6f; wakeReq = true; break;
                case "reverse":
                {
                    if (trickLast == null || trickLastHadRev) { banner = "DO A SPIN OR FLIP FIRST, THEN PRESS R FOR REVERSE"; bannerT = 1.6f; return; }   // [LIVE store]
                    TrickCode c = trickLast.Value;
                    if (c == TrickCode.S) { BeginSideSlide(1, true); return; }
                    float dy = (c == TrickCode.O || c == TrickCode.BB || c == TrickCode.WO || c == TrickCode.WBB) ? -360f
                             : (c == TrickCode.W5B) ? -540f
                             : (c == TrickCode.BFL || c == TrickCode.FFL) ? 0f : -180f;   // [LIVE store] reverse table
                    flip = c == TrickCode.BFL ? -1f : c == TrickCode.FFL ? 1f : c == TrickCode.BFLB ? -1f : 0f;
                    yaw = Mathf.Abs(dy); dir = -1f; rev = true; w3DeckRevCode = c;
                    wakeReq = flip != 0f || c == TrickCode.WO || c == TrickCode.WBB || c == TrickCode.W5B || c == TrickCode.WB || c == TrickCode.WF;
                    pop = flip != 0f ? 5.70f : 4.45f;
                    break;
                }
                default: return;
            }
            w3DeckAct = act; w3DeckFlipReq = flip; w3DeckPopV = pop;
            BeginSpin(yaw, dir, wakeReq, rev);
            w3DeckAct = null; w3DeckFlipReq = 0f; w3DeckPopV = 0f;
        }

        /// <summary>Store clock start (the store has no StartTrickClock: any trick action turns Armed into Active, ExecuteTrickAction).</summary>
        void StartTrickClock(string why) { if (tphase == TPhase.Armed) tphase = TPhase.Active; }

        // ================= main spin pipeline (main 92325a51 SkiViewGame.Trick.cs + v3.4 hooks, verbatim where it applies) =================
        void BeginSideSlide(int dir, bool asReverse = false)
        {
            if (tphase == TPhase.Armed) StartTrickClock("side slide");
            if (tphase != TPhase.Active) return;
            trickSpinRemain = 0f; trickSlideT = 0.85f; trickSpinCode = TrickCode.S; trickSpinRev = asReverse;
            w3Slide = W3Trick.SideSlide.Begin(trickYaw, dir >= 0 ? 90f : -90f, trickFacingBack ? 180f : 0f);   // 10c-store-fix-v2: blend in and out, no snap either way
            SkiAudio.Instance?.TrickCarve();
            SkiAudio.Instance?.TrickSlide(true);
        }

        void FinishSideSlide()
        {
            SkiAudio.Instance?.TrickSlide(false);
            trickYaw = trickFacingBack ? 180f : 0f;   // already there: the exit blend (W3Trick.SideSlide) landed on this yaw, so this is a 0 deg step, not a 90 deg snap
            W3DeckCredit(TrickCode.S, trickSpinRev, false, true);
            trickSpinCode = null;
        }

        void BeginSpin(float degrees, float dirSign, bool wake, bool asReverse = false)
        {
            if (W3.TrickCrestAir && W3AirOrTouchdown && W3AirStartRejected(degrees)) return;   // Wave 3 (w3_trick_crest_air): a spin started too late in the hang is rejected (cue, no rotation)
            if (tphase == TPhase.Armed) StartTrickClock("spin");
            if (tphase != TPhase.Active && tphase != TPhase.Armed) return;
            if (tphase == TPhase.Armed) StartTrickClock("spin");
            bool flip = w3DeckFlipReq != 0f;
            wake = wake || trickPopArmed || trickCrestWindow > 0f;
            if (W3.TrickCrestAir) { if (flip) w3FlipDir = w3DeckFlipReq; wake = W3WakeLaunch(flip) && (!flip || w3AirFlip); }   // Wave 3: wake only off the crest (launches the air); a deck flip needs a flip launch
            else { wake = wake || NearWake; if (wake && w3DeckPopV > 0f) { LaunchWakePop(w3DeckPopV); w3StoreAirV0 = trickAirV; } }   // store port, crest_air OFF: store wake test + store pop
            trickPopArmed = false;
            float d = degrees * Mathf.Sign(dirSign == 0 ? 1 : dirSign);
            trickSpinRemain = d; trickSpinTarget = d; trickSpinWake = wake; trickSpinRev = asReverse;
            bool back = trickFacingBack;
            w3SpinStartBack = back; w3SpinDeck = w3DeckAct != null; w3SpinFlip = flip && wake ? w3DeckFlipReq : 0f;
            // classify
            if (w3DeckAct != null) trickSpinCode = W3DeckClassify(w3DeckAct, wake, back);
            else if (Mathf.Abs(degrees - 360f) < 1f)
                trickSpinCode = back ? TrickCode.BB : TrickCode.O;
            else
            {
                // 180: F→B or B→F
                if (wake) trickSpinCode = back ? TrickCode.WF : TrickCode.WB;
                else trickSpinCode = back ? TrickCode.F : TrickCode.B;
            }
            if (flip && !wake)
            {   // a flip needs the air: missed crest (spec 2.4) / not at the wake = denied, nothing rotates
                LogDenied(trickSpinCode.Value, asReverse, 0, "Rotation incomplete");
                trickSpinCode = null; trickSpinRemain = 0f; trickSpinTarget = 0f; w3SpinDeck = false;
                return;
            }
            W3DeckToe(trickSpinCode.Value);
            if (w3SpinFlip != 0f) { trickFlipGoal = 360f * w3SpinFlip; SkiAudio.Instance?.TrickFlipWhoosh(); }   // store rig.trickAirborne125 reads trickFlipGoal
            SkiAudio.Instance?.TrickSpin(Mathf.RoundToInt(degrees));
            if (wake) SkiAudio.Instance?.TrickWakePop();
        }

        void AdvanceTrickSpin(float dt)
        {
            if (Mathf.Abs(trickSpinRemain) < 0.5f) { if (trickSpinCode != null && trickSlideT <= 0f && (trickSpinTarget != 0f || w3SpinFlip != 0f)) CompleteSpin(); return; }   // store port: a pure flip has no yaw
            float step = Mathf.Sign(trickSpinRemain) * (W3.TrickCrestAir && w3Airborne ? W3AirSpinRate(dt) : trickSpinSpeed) * dt;   // Wave 3 (w3_trick_crest_air): hang-synced airborne rate; surface = trickSpinSpeed
            if (Mathf.Abs(step) > Mathf.Abs(trickSpinRemain)) step = trickSpinRemain;
            trickSpinRemain -= step;
            trickYaw += step;
            // fall check: roll while spinning [DA]
            if (Mathf.Abs(leanRightDeg) > 55f) { FailTrick("Fell"); return; }
        }

        void CompleteSpin()
        {
            if (trickSpinCode == null) { trickSpinTarget = 0f; return; }
            if (W3.TrickCrestAir && w3Airborne) return;   // Wave 3 IWWF 9.15: credit only once the ski is back on the water
            if (w3SpinFlip != 0f && (trickAirY > 0f || trickAirV > 0f)) return;   // store port (crest_air OFF): a flip on the store hop credits on touchdown
            if (W3.TrickKeys && W3KeysComplete()) { W3DeckSpinEnd(); return; }   // Wave 3 (w3_trick_keys): the 13 IWWF 9.22 codes / uncharted chains
            var code = trickSpinCode.Value;
            bool wake = trickSpinWake;
            // update facing for 180s
            if (code == TrickCode.B || code == TrickCode.WB) trickFacingBack = true;
            if (code == TrickCode.F || code == TrickCode.WF) trickFacingBack = false;
            if (w3SpinDeck && (Mathf.RoundToInt(Mathf.Abs(trickSpinTarget) / 180f) & 1) == 1 && code != TrickCode.B && code != TrickCode.WB && code != TrickCode.F && code != TrickCode.WF)
                trickFacingBack = !w3SpinStartBack;   // store port: deck 540 / flip 180 / toe wake back end facing the other way
            // 10c-store-fix: measure yaw error BEFORE the 0/180 snap (main's CompleteSpin snapped first, so err was always 0)
            W3Trick.YawCompletion yc = W3Trick.CompleteYaw(trickYaw, trickFacingBack);   // pure, executed by W3StoreFixTests
            if (yc.falls) { FailTrick("Fell"); return; }
            bool ok = yc.rotationOk;
            trickYaw = yc.snapYaw;   // snap after the error is measured
            if (wake) SkiAudio.Instance?.TrickWakeLand();
            bool rev = trickSpinRev;
            W3DeckSpinEnd();
            W3DeckCredit(code, rev, wake, ok);
            trickSpinCode = null; trickSpinTarget = 0f; trickSpinRemain = 0f;
        }

        /// <summary>Main CreditTrick(code, reverse, wake, rotationOk) on the store chart. w3_trick_rules: W3CreditTrick (IWWF 9.15-9.22). Off: the store
        /// CreditTrick (store chart, repeat rule, banner) after main's live denials (rotation, wake not airborne).</summary>
        void W3DeckCredit(TrickCode code, bool reverse, bool wake, bool rotationOk)
        {
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewClinicJT.OnTrickLanded((int)code, reverse, wake, rotationOk, W3.TrickCrestAir ? w3LastAirPeak : float.NaN);   // W3-13 deck engine
#endif
            if (W3.TrickRules) { W3DeckRulesCredit(code, reverse, wake, rotationOk); return; }
            if (tphase != TPhase.Active) return;
            if (!rotationOk) { LogDenied(code, reverse, 0, "Rotation incomplete"); return; }
            if (W3WakeCode(code) && !wake) { LogDenied(code, reverse, 0, "Rotation incomplete"); return; }   // wake not airborne - 0, not surface downgrade (main)
            CreditTrick(code, reverse);
        }

        /// <summary>w3_trick_rules on either engine: judge with W3TrickRules, and keep the store reverse prompt input (trickLast) current.</summary>
        void W3DeckRulesCredit(TrickCode code, bool reverse, bool wake, bool rotationOk)
        {
            W3CreditTrick(code, reverse, wake, rotationOk);
            trickLast = code; trickLastHadRev = reverse;
        }

        /// <summary>Store CreditTrick hook (deck engine, w3_trick_rules): the store anim credits through W3. A deck anim voided at the horn credits nothing.</summary>
        void W3DeckStoreCredit(TrickCode c, bool rev)
        {
            if (w3DeckAnimVoid) { w3DeckAnimVoid = false; return; }
            W3DeckRulesCredit(c, rev, true, true);   // the store anim only reaches CreditTrick launched (wake codes pop) and aligned (r6b6 30 deg)
        }

        /// <summary>Store deck codes that need the air (store chart: every W* code, the flips and the toe wake codes).</summary>
        static bool W3WakeCode(TrickCode c)
            => c == TrickCode.WB || c == TrickCode.WF || c == TrickCode.WO || c == TrickCode.WBB || c == TrickCode.W5B || c == TrickCode.BFL || c == TrickCode.FFL
            || c == TrickCode.BFLB || c == TrickCode.TWB || c == TrickCode.TWF || c == TrickCode.TWO || c == TrickCode.TWBB;

        /// <summary>Store deck classification ([LIVE store] ExecuteTrickAction), with the W3 wake result in place of NearWake / forced pops.</summary>
        TrickCode W3DeckClassify(string act, bool wake, bool back)
        {
            switch (act)
            {
                case "spinL": case "spinR": return wake ? (back ? TrickCode.WF : TrickCode.WB) : (back ? TrickCode.F : TrickCode.B);
                case "spin360": case "wake360": return wake ? (back ? TrickCode.WBB : TrickCode.WO) : (back ? TrickCode.BB : TrickCode.O);
                case "wake540": return TrickCode.W5B;
                case "backflip": return TrickCode.BFL;
                case "frontflip": return TrickCode.FFL;
                case "flip180": return TrickCode.BFLB;
                case "toe360": return TrickCode.TO;
                case "toeWakeBack": return TrickCode.TWB;
                default: return w3DeckRevCode;   // "reverse": the store credits the reverse of trickLast
            }
        }

        /// <summary>Store toe-hold flag (StartTrickAnim sets it for the toe codes): rig hands-free + lean cap while the toe trick runs.</summary>
        void W3DeckToe(TrickCode c)
        {
            trickToeHandsFree = c == TrickCode.TO || c == TrickCode.TWB || c == TrickCode.TS || c == TrickCode.TB || c == TrickCode.TF || c == TrickCode.TBB || c == TrickCode.TWF || c == TrickCode.TWO || c == TrickCode.TWBB;
            if (rig != null) rig.toeHandsFree125 = trickToeHandsFree;
        }

        /// <summary>End of a trick on the W3 engine (credit, keyed credit, fail): flip and toe visuals back to the store neutral.</summary>
        void W3DeckSpinEnd()
        {
            w3SpinFlip = 0f; w3SpinDeck = false; trickFlipGoal = 0f; trickFlipPitch = 0f;
            trickStance = trickFacingBack ? TrickStance.Back : TrickStance.Front;
            trickToeHandsFree = false; if (rig != null) rig.toeHandsFree125 = false;
        }

        /// <summary>Store TrickStep after the action: AdvanceTrickSpin, main's side-slide hold, and the flip pitch on the store root pose.</summary>
        void W3DeckAdvance(float dt)
        {
            AdvanceTrickSpin(dt);
            if (w3Slide.started && !w3Slide.done)
            {
                trickYaw = w3Slide.Step(dt);   // entry blend, hold, exit blend (each <= 0.25 s, whole frames)
                trickSlideT -= dt;
                if (!W3Trick.SideSlideMayFinish(w3Slide.done, trickSlideT)) trickSlideT = Mathf.Max(trickSlideT, 1e-4f);   // 10c-store-fix-v3: countdown must not end the slide before the exit blend lands
                else { trickSlideT = 0f; FinishSideSlide(); }
            }
            W3DeckFlipPitch();
        }

        /// <summary>Flip pitch on the store root pose (TrickRootPose reads trickFlipPitch). w3_trick_poses ON: 0 here, the W3 pose applies
        /// w3FlipPitch (no double rotation). crest_air: the W3 air fraction (spec 3.2 FlipPitchDeg). crest_air OFF: the store hop's fraction.</summary>
        void W3DeckFlipPitch()
        {
            float p = 0f;
            if (!W3.TrickPoses)
            {
                if (W3.TrickCrestAir) { if (w3Airborne && w3AirFlip && w3AirHang > 0f) p = W3Trick.FlipPitchDeg(w3AirT / w3AirHang, w3FlipDir); }
                else if (w3SpinFlip != 0f && w3StoreAirV0 > 0f && (trickAirY > 0f || trickAirV > 0f)) p = W3Trick.FlipPitchDeg(Mathf.Clamp01((w3StoreAirV0 - trickAirV) / (2f * w3StoreAirV0)), w3SpinFlip);
            }
            trickFlipPitch = p;
        }

        /// <summary>W3TrickRigParams: the running yaw of either engine (W3 engine trickSpin*, store deck StartTrickAnim).</summary>
        float W3SpinTargetDeg => W3DeckEngine || !trickAnimating ? trickSpinTarget : trickYawGoal - trickYawStart;
        float W3SpinDoneDeg => W3DeckEngine || !trickAnimating ? trickSpinTarget - trickSpinRemain : trickYaw - trickYawStart;
    }
}
