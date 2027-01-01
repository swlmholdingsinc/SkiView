using SkiView.Wave3;
using UnityEngine;

namespace SkiView
{
    /// <summary>Wave 3 trick (TRICK_WAVE3_SPEC.md): wake-crest launch + air (w3_trick_crest_air), TrickPoseState rig targets
    /// (w3_trick_poses), IWWF 9.08 / 9.15-9.22 validation (w3_trick_rules). Called only from guarded hook lines in
    /// SkiViewGame.Trick.cs / SkiViewGame.Jump.cs (JumpRigParams) / SkiViewGame.cs (handle); math in SkiView.Wave3.</summary>
    public partial class SkiViewGame
    {
        // ---- rules state (w3_trick_rules)
        readonly W3TrickRules w3Rules = new W3TrickRules();
        W3PendingCredit w3Pending; string w3PendingLabel, w3PendingName; bool w3HornHeld;   // label/name: starter enum codes AND the keyed IWWF 9.22 codes
        static readonly int[] W3RowOfCode = BuildW3RowOfCode();
        static int[] BuildW3RowOfCode()
        {
            var names = System.Enum.GetNames(typeof(TrickCode)); var rows = new int[names.Length];
            for (int i = 0; i < names.Length; i++) rows[i] = W3TrickRules.IndexOf(names[i]);
            return rows;
        }
        // ---- crest / air state (w3_trick_crest_air)
        float w3EdgeLoad, w3EdgeLatched, w3AirY, w3AirVy, w3AirPeak, w3LastAirPeak, w3AirT, w3AirHang, w3TouchT = 99f;
        bool w3Airborne, w3AirFlip; float w3FlipDir = -1f;
        // ---- pose state (w3_trick_poses)
        float w3FlipPitch, w3HandFloorW = 1f, w3ToeGap, w3ToeGap6d2n, w3ToeT0 = -1f;
        int w3ForceRow = -1;

        /// <summary>BeginTrickRound hook.</summary>
        void W3TrickBeginRound() { w3Rules.BeginRound(); W3TrickClearPass(); w3ForceRow = -1; }
        /// <summary>ArmTrickPass hook (pass 1 and pass 2).</summary>
        void W3TrickBeginPass() { w3Rules.BeginPass(trickPass); W3TrickClearPass(); }
        void W3TrickClearPass()
        {
            SkiViewEvents.AbortOpen(SkiViewEventSrc.Wave3, sim != null ? sim.ropeIndex : 0);   // SkiViewEvents v2 (observe-only): W3 air reset closes an open Takeoff
            w3Pending = default; w3HornHeld = false;
            w3EdgeLoad = w3EdgeLatched = 0f; w3Airborne = false; w3AirY = w3AirVy = w3AirPeak = w3AirT = 0f; w3LastAirPeak = 0f; w3TouchT = 99f;
            w3FlipPitch = 0f; w3HandFloorW = 1f;
            W3KeysReset();   // w3_trick_keys chain state (no-op while the switch is off)
            W3DeckReset();   // store port: W3 deck-engine state (state only; inert while every w3_trick_* switch is off)
        }

        // ================= w3_trick_crest_air =================
        /// <summary>TrickStep: replaces the |theta| &lt; 0.25 crest window with the two-crest crossing detector (spec 2.1-2.3).</summary>
        void W3CrestStep(float dt)
        {
            float thC = W3Trick.CrestTheta(sim.ropeM);
            w3EdgeLoad = W3Trick.EdgeLoadStep(w3EdgeLoad, W3Trick.Inward(sim.theta, sim.omega), dt);
            if (W3Trick.CrestWindowOpens(sim.theta, sim.omega, thC, w3EdgeLoad))
            {
                if (trickCrestWindow <= 0f) { w3EdgeLatched = w3EdgeLoad; SkiViewEvents.Emit(SkiViewEventKind.CrestOpen, SkiViewEventSrc.Wave3, 0, 0, sim.ropeIndex, -1, w3EdgeLoad); }   // launch strength = load when the window opened; SkiViewEvents
                trickCrestWindow = W3Trick.CrestWindowS;
            }
            else trickCrestWindow = Mathf.Max(0f, trickCrestWindow - dt);
        }

        /// <summary>BeginSpin: a wake trick launches only inside the crest window (pop alone never launches: missed-crest
        /// denial, spec 2.4); outside it the 180/360 runs as a surface spin. Returns the wake flag for the classifier.</summary>
        bool W3WakeLaunch(bool flip)
        {
            if (w3Airborne) return true;
            if (trickCrestWindow <= 0f) return false;
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewClinicJT.OnTrickPop(Mathf.Abs(sim.theta), true);   // W3-13 crest-window launch
#endif
            w3AirVy = W3Trick.LaunchVy(w3EdgeLatched, flip); w3AirHang = W3Trick.HangTime(w3AirVy);
            w3AirY = 0f; w3AirPeak = 0f; w3LastAirPeak = 0f; w3AirT = 0f; w3TouchT = -1f;
            w3Airborne = true; w3AirFlip = flip; trickCrestWindow = 0f;
            SkiViewEvents.Emit(SkiViewEventKind.WakePop, SkiViewEventSrc.Wave3, 0, 0, sim.ropeIndex, -1, w3AirVy); SkiViewEvents.Emit(SkiViewEventKind.Takeoff, SkiViewEventSrc.Wave3, 0, 0, sim.ropeIndex, -1, w3AirVy);   // SkiViewEvents (observe-only)
            return true;
        }

        /// <summary>TrickStep after PlaceSkier: step the parabola and lift the skier (KeepSkierOnWater's lateral land clamp
        /// already ran). Touchdown: ring + flip land SFX; wake spins credit in CompleteSpin (live TrickWakeLand there).</summary>
        void W3AirStep(float dt)
        {
            if (w3TouchT >= 0f) w3TouchT += dt;
            if (!w3Airborne) return;
            w3AirT += dt;
            bool down = W3Trick.AirStep(ref w3AirY, ref w3AirVy, dt);
            w3AirPeak = Mathf.Max(w3AirPeak, w3AirY);
            trickAirY = w3AirY; trickAirV = 0f;   // store port: the store root pose lifts by trickAirY (TrickRootPose); the store ballistic is skipped under this switch
            if (!down) return;
            w3Airborne = false; w3LastAirPeak = w3AirPeak; w3TouchT = 0f;
            SkiViewEvents.Emit(SkiViewEventKind.Land, SkiViewEventSrc.Wave3, 0, 0, sim.ropeIndex, -1, Mathf.Abs(w3AirVy));   // SkiViewEvents (observe-only)
            splash[5] = new Vector4(skierPos.x, skierPos.z, simTime, W3Jump.LiveRingW);   // [LIVE store] Jump.cs:749 jump ring weight 0.85 reused (spec 4 contact ring; main :441 was 0.75)
            if (w3AirFlip) SkiAudio.Instance?.TrickFlipLand();
        }

        // ================= w3_trick_rules =================
        /// <summary>CreditTrick replacement under w3_trick_rules. Keeps the live gates (Active phase, wake-not-airborne) and
        /// judges with W3TrickRules; a credit goes pending for the 9.17 confirm.</summary>
        void W3CreditTrick(TrickCode code, bool reverse, bool wake, bool rotationOk)
            => W3CreditCore((int)code < W3RowOfCode.Length ? W3RowOfCode[(int)code] : -1, code.ToString(), TrickDisplayName(code), reverse, wake, rotationOk);   // store: TrickDisplayName; W3RowOfCode is IndexOf(enum name), so store-deck rows added in 10c-store-rules resolve

        /// <summary>Shared credit path: starter enum codes (W3CreditTrick) and the keyed IWWF 9.22 codes (w3_trick_keys) both land
        /// here, so one Judge / pending / log path handles every code.</summary>
        void W3CreditCore(int row, string label, string name, bool reverse, bool wake, bool rotationOk)
        {
            if (tphase != TPhase.Active) return;
            if (row >= 0 && W3TrickRules.Table[row].Airborne && !wake && !trickSpinWake) { W3LogDenied(label, name, reverse, "Rotation incomplete"); return; }   // [LIVE] Trick.cs:491
            W3ResolvePending(w3Pending.ForceConfirm());   // he is skiing the next trick: the previous one stood
            var a = new TrickAttempt
            {
                row = row, reverse = reverse, rotationOk = rotationOk,
                wasAirborne = W3.TrickCrestAir && row >= 0 && W3TrickRules.Table[row].Airborne,
                airPeakM = W3.TrickCrestAir ? w3LastAirPeak : float.PositiveInfinity,
                clockAtFinish = w3HornHeld ? -1f : TrickClock,
            };
            TrickVerdict v = w3Rules.Judge(a);
            if (!v.credited)
            {
                if (v.reason == TrickReason.Repeat) { ShowTrickToast("↻ Repeat · 0", false); trickLog.Add(new TrickEntry { code = (reverse ? "R" : "") + label, name = name, pts = 0, credited = false, reason = "Repeat", reverse = reverse, pass = trickPass }); }
                else W3LogDenied(label, name, reverse, W3TrickRules.ReasonText(v.reason));
                return;
            }
            if (!v.asReverse) trickLastBasicKey = $"{trickPass}:{label}";   // reverse prompt input (R key / TryReversePrompt)
            w3Pending.Start(v); w3PendingLabel = label; w3PendingName = name;
            ShowTrickToast($"✓ Landed +{v.pts}", true);
        }

        void W3LogDenied(string label, string name, bool reverse, string reason)
        {
            trickLog.Add(new TrickEntry { code = (reverse ? "R" : "") + label, name = name, pts = 0, credited = false, reason = reason, reverse = reverse, pass = trickPass });
            ShowTrickToast(string.IsNullOrEmpty(reason) ? "✕ Denied" : $"✕ Denied · {reason}", false);
        }

        void W3ResolvePending(W3PendingCredit.Outcome o)
        {
            if (o == W3PendingCredit.Outcome.Confirmed)
            {
                TrickVerdict v = w3Pending.Verdict; w3Rules.Commit(v);
                trickScore += v.pts; if (trickPass == 1) trickPass1Score += v.pts; else trickPass2Score += v.pts; trickLastCreditT = Time.time;   // store: TrickScore is get-only over trickScore
                trickLog.Add(new TrickEntry { code = (v.asReverse ? "R" : "") + w3PendingLabel, name = w3PendingName, pts = v.pts, credited = true, reason = "", reverse = v.asReverse, pass = trickPass });
                SkiAudio.Instance?.TrickCredited(v.pts, W3TrickRules.Table[v.row].flip);
            }
            else if (o == W3PendingCredit.Outcome.Zeroed)
                W3LogDenied(w3PendingLabel, w3PendingName, w3Pending.Verdict.asReverse, W3TrickRules.ReasonText(TrickReason.FellAfterFinish));
        }

        /// <summary>TrickStep: advance the 9.17 confirm. A post-landing fall uses the live spin fall test (|lean| &gt; 55 deg,
        /// Trick.cs:452) and ends the pass as a fall.</summary>
        void W3PendingStep(float dt)
        {
            if (!w3Pending.Active) return;
            bool fell = !TrickSpinning && Mathf.Abs(leanRightDeg) > 55f;
            W3PendingCredit.Outcome o = w3Pending.Step(dt, fell);
            W3ResolvePending(o);
            if (o == W3PendingCredit.Outcome.Zeroed) FailTrick("Fell after finish");
        }

        /// <summary>FailTrick hook: a fall zeros a still-pending trick (IWWF 9.17).</summary>
        void W3PendingOnFall() { if (w3Pending.Active) W3ResolvePending(w3Pending.Step(0f, true)); }

        /// <summary>Clock hit 0.00. IWWF 9.15: airborne at the horn = 0. IWWF 9.17: hold the pass end while a landed trick is in
        /// its confirm window. Returns true to keep the pass open this step.</summary>
        bool W3TrickHoldAtHorn()
        {
            if (!W3.TrickRules) return false;
            if (w3Airborne && trickSpinCode != null)
            {
                if (!(W3.TrickKeys && W3KeysFailLog(W3TrickRules.ReasonText(TrickReason.OutOfTimeAirborne))))   // keyed trick: log its own code, not the 180 proxy
                    LogDenied(trickSpinCode.Value, trickSpinRev, 0, W3TrickRules.ReasonText(TrickReason.OutOfTimeAirborne));
                trickSpinCode = null; trickSpinRemain = 0f; trickSpinTarget = 0f;
                W3DeckSpinEnd();
            }
            else if (!W3DeckEngine && trickAnimating && TrickAirborne && !w3DeckAnimVoid)
            {   // store port, store deck engine: the deck anim in the air at the horn is void (it lands after 0.00)
                W3LogDenied(trickAnimCode.ToString(), TrickDisplayName(trickAnimCode), trickAnimRev, W3TrickRules.ReasonText(TrickReason.OutOfTimeAirborne));
                w3DeckAnimVoid = true;
            }
            if (!w3Pending.Active) return false;
            w3HornHeld = true; trickClock = 0f;   // store: TrickClock is get-only over trickClock
            return true;
        }

        // ================= w3_trick_poses =================
        /// <summary>JumpRigParams hook (every visual frame, before rig.Drive): pose targets for the current trick state.</summary>
        void W3TrickRigParams()
        {
            if (rig == null) return;
            bool on = W3.TrickPoses && trickMode && mode == Mode.Trick && (tphase == TPhase.Armed || tphase == TPhase.Active) && trickSlideT <= 0f;
            var p = new SkierRig.W3TrickRig { leadGrip = 1f, worldUpBlend = 1f, handFloorW = 1f, crouch = W3Trick.SurfaceCrouch };
            w3FlipPitch = 0f; w3HandFloorW = 1f;
            if (!on) { rig.w3Trick = p; return; }
            // 10c-store-fix: a running rules-table code (including rules-only deck flips) keeps its table pose (Flip, not SurfaceSpin). Does not force poses on (the `on` gate above is still W3.TrickPoses).
            string running = trickSpinCode != null ? trickSpinCode.Value.ToString() : (trickAnimating ? trickAnimCode.ToString() : null);
            TrickPoseMode pm = W3Trick.PoseMode(w3ForceRow, W3KeysPose(), trickToeHandsFree, TrickSpinning, W3SpinTargetDeg, running);
            bool air = w3Airborne || (w3TouchT >= 0f && w3TouchT < W3Trick.FlipLandS);
            p.on = pm != TrickPoseMode.None || air;
            float airFrac = w3AirHang > 0f ? w3AirT / w3AirHang : 0f;
            p.crouch = air ? W3Trick.AirCrouch(w3AirFlip, w3Airborne ? w3AirT : -1f, airFrac, w3Airborne ? -1f : w3TouchT) : pm == TrickPoseMode.ToeHold ? W3Trick.ToeStandCrouch : W3Trick.SurfaceCrouch;
            if (w3Airborne && w3AirFlip) w3FlipPitch = W3Trick.FlipPitchDeg(airFrac, w3FlipDir);
            p.worldUpBlend = W3Trick.WorldUpBlend(w3FlipPitch);
            w3HandFloorW = p.handFloorW = W3Trick.HandFloorWeight(w3Airborne && w3AirFlip, w3TouchT < 0f ? 0f : w3TouchT);
            if (pm == TrickPoseMode.HandleWrap)
            {
                p.wrap01 = W3Trick.WrapPhase(W3SpinDoneDeg);
                p.leadSide = W3SpinTargetDeg >= 0f ? 1 : -1;   // [DESIGN TARGET] CCW (+) spin -> right hand leads; Diego to confirm
                p.leadGrip = W3Trick.WrapLeadGrip(p.wrap01); p.trailGrip = W3Trick.WrapTrailGrip(p.wrap01); p.handleBack = W3Trick.WrapHandleBack(p.wrap01);
            }
            if (pm == TrickPoseMode.ToeHold)
            {
                if (w3ToeT0 < 0f) { w3ToeT0 = simTime; SkiAudio.Instance?.TrickToeStrapOn(); }
                float ts = simTime - w3ToeT0;
                p.toeFoot = W3Trick.ToeFootLift(ts); p.toeHandle = W3Trick.ToeHandleTransfer(ts); p.armsFree = true;
            }
            else w3ToeT0 = -1f;
            rig.w3Trick = p;
            if (w3FlipPitch != 0f && skier != null)
            {
                // flip about the body centre (0.95 m: [LIVE] Jump.cs:303 hand height) around the skier's lateral axis
                Quaternion R = Quaternion.AngleAxis(w3FlipPitch, skier.right);
                Vector3 piv = skier.position + skier.up * 0.95f;
                skier.SetPositionAndRotation(piv + R * (skier.position - piv), R * skier.rotation);
            }
        }

        /// <summary>Handle hook (SkiViewGame.cs handle position): in toe-hold the handle rides ToeLoopAnchorWorld (rig rear foot).</summary>
        Vector3 W3ToeHandle(Vector3 hp)
        {
            float w = rig != null ? rig.W3ToeHandleW : 0f;
            Vector3 six = rig != null ? rig.ToeLoopAnchorWorld125 : hp;
            if (w <= 0f) { w3ToeGap = 0f; w3ToeGap6d2n = 0f; return hp; }
            // Blake via Karthik: snap to 6d2n ToeLoopAnchorWorld (<=0.03 m) through the toe-hold window.
            // The target offset is the fix; bands stay 0.03 / 120-175 / 20. w3_toe_spec_anchor uses rF (an 8 cm gap FAILs PM-TRK-01).
            Vector3 want = rig.W3ToeAnchor;
            Vector3 h = (w >= 0.5f) ? want : Vector3.Lerp(hp, want, w);
            w3ToeGap = Vector3.Distance(h, want);
            w3ToeGap6d2n = Vector3.Distance(h, six);
            return h;
        }

        /// <summary>Probe driver "trick:&lt;CODE&gt;" / "trick:none": force a pose (toe-hold) or a crest launch (wake / flip) for
        /// Blake's PM-TRK probes. Needs trick mode and the matching switch.</summary>
        bool W3DebugTrick(string code)
        {
            if (code == "none") { w3ForceRow = -1; return true; }
            int row = W3TrickRules.IndexOf(code);
            if (row < 0 || !trickMode || !(W3.TrickPoses || W3.TrickCrestAir)) return false;
            TrickRow r = W3TrickRules.Table[row];
            w3ForceRow = row;
            if (r.Airborne && W3.TrickCrestAir)
            {
                trickCrestWindow = W3Trick.CrestWindowS; w3EdgeLatched = W3Trick.EdgeLoadMin;   // weakest legal launch (worst case)
                w3FlipDir = code.StartsWith("F") ? 1f : -1f;   // BFL.. backflip -360, FFL.. frontflip +360
                W3WakeLaunch(r.flip);
                if (r.flip) SkiAudio.Instance?.TrickFlipWhoosh();
            }
            return true;
        }
    }
}
