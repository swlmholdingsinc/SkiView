using SkiView.Wave3;
using UnityEngine;

namespace SkiView
{
    /// <summary>w3_trick_crest_air: hang-time-synced airborne spin rate (W3AirSpin). Lives behind w3_trick_crest_air, not w3_trick_keys:
    /// that switch owns the crest launch and the air parabola (w3Airborne / w3AirY / w3AirVy), i.e. the only source of a predicted airtime,
    /// and both the legacy wake 180s and the keyed 13 codes rotate in that air. Without it there is no trajectory, so the live 420 deg/s runs.
    /// Surface spins are never touched. Called only from AdvanceTrickSpin with W3.TrickCrestAir && w3Airborne.</summary>
    public partial class SkiViewGame
    {
        static bool w3AirSpinNoted; bool w3AirSpinSatLogged;

        // v3.1 / v3.2 / v3.3 late-tap + airborne-spin-start rule. dt is the TrickStep step, captured at the top of ReadTrickInput (same frame as the tap).
        float w3AirDt;
        readonly W3AirTapGate w3AirTapGate = new W3AirTapGate();
        /// <summary>'Too late' cue: fires once per rejected late chain tap. No asset; bind UI / audio here later.</summary>
        public event System.Action<W3TapRejection> OnW3TapRejected { add { w3AirTapGate.Rejected += value; } remove { w3AirTapGate.Rejected -= value; } }
        public int W3TapsRejected => w3AirTapGate.RejectedCount;

        /// <summary>W3KeyTap hook (w3_trick_keys AND w3_trick_crest_air, airborne, chain tap that would extend): true = rejected, nothing else runs.
        /// The chain, trickSpinTarget, trickSpinRemain, the rate and the pose inputs are untouched, so the frame is exactly the frame with no tap.</summary>
        bool W3AirTapRejected(int dir)
        {
            float add = 180f * Mathf.Sign(dir);
            if (w3AirTapGate.TryAccept(W3.TrickCrestAir, w3Airborne, w3Chain.n + 1, trickSpinRemain, trickSpinTarget, add, w3AirY, w3AirVy, w3AirDt, !w3Airborne, trickSpinCode != null)) return false;
            Debug.Log("[SkiView] w3_trick_crest_air: tap " + (w3Chain.n + 1) + " rejected ("
                + (w3AirTapGate.Last.reason == W3TapRejectReason.TrickCommitted ? "on the contact frame, the committed trick is landing" : "too late: needs " + w3AirTapGate.Last.needDegS.ToString("0") + " deg/s > derived clamp " + w3AirTapGate.Last.clampDegS.ToString("0"))
                + "); landing the committed " + Mathf.Abs(trickSpinTarget).ToString("0") + " deg. Pending HD-footage refinement.");
            return true;
        }

        /// <summary>v3.4 (S-5): true in the air AND on the touchdown (contact) frame. W3AirStep clears w3Airborne and sets w3TouchT = 0 on the contact frame; ReadTrickInput
        /// then runs BEFORE AdvanceTrickSpin credits the committed trick, so a tap there would otherwise start a surface spin that replaces it. w3TouchT is exactly 0 on that one
        /// frame only (-1 while airborne, 99 after reset, dt or more from the next frame on). Only used behind W3.TrickCrestAir (switch off: never evaluated).</summary>
        bool W3AirOrTouchdown => w3Airborne || w3TouchT == 0f;

        /// <summary>A spin START while airborne (BeginSpin, W3KeyTap Begin, R reverse). true = rejected: the cue fired once, nothing was started,
        /// nothing changed, and the already-committed trick lands and is credited. v3.3 (S-4 = A, v3.4 S-5): while a trick is committed (trickSpinCode != null), in the air or on the contact frame,
        /// EVERY such start is rejected whatever the clamp says; with nothing committed the v3.2 clamp rule applies. trickSpinCode, not trickSpinTarget:
        /// the target is stale after FailTrick. Never called on the water (the launching BeginSpin sees w3Airborne false).</summary>
        bool W3AirStartRejected(float degrees)
        {
            bool committed = trickSpinCode != null;
            if (w3AirTapGate.TryAcceptStart(W3.TrickCrestAir, w3Airborne, committed, trickSpinTarget, degrees, w3AirY, w3AirVy, w3AirDt, !w3Airborne)) return false;
            Debug.Log("[SkiView] w3_trick_crest_air: spin start of " + Mathf.Abs(degrees).ToString("0") + " deg rejected ("
                + (w3AirTapGate.Last.reason == W3TapRejectReason.TrickCommitted ? "a trick is already committed in this air" : "needs " + w3AirTapGate.Last.needDegS.ToString("0") + " deg/s > derived clamp " + w3AirTapGate.Last.clampDegS.ToString("0"))
                + "); landing the committed " + Mathf.Abs(trickSpinTarget).ToString("0") + " deg. Pending HD-footage refinement.");
            return true;
        }

        float W3AirSpinRate(float dt)
        {
            if (!w3AirSpinNoted)
            {
                w3AirSpinNoted = true;
                Debug.Log("[SkiView] w3_trick_crest_air: airborne spin rate is hang-time-synced (remaining rotation / remaining airtime, 1 frame landing margin). "
                    + "Max-rate clamp is DERIVED = " + W3AirSpin.MaxRateDegS(dt).ToString("0") + " deg/s at dt " + dt.ToString("0.0000")
                    + " (MaxChartDeg " + W3AirSpin.MaxChartDeg + " / (shortest hang " + W3AirSpin.ShortestHangS.ToString("0.000") + " s - margin)); PENDING HD-footage refinement.");
            }
            if (w3AirT <= 0f) w3AirSpinSatLogged = false;
            float r = W3AirSpin.EffectiveRate(true, true, trickSpinSpeed, trickSpinRemain, w3AirY, w3AirVy, dt, out bool sat);
            if (sat && !w3AirSpinSatLogged)
            {
                w3AirSpinSatLogged = true;
                Debug.LogWarning("[SkiView] w3_trick_crest_air: airborne spin hit the derived max rate (" + r.ToString("0") + " deg/s); " + Mathf.Abs(trickSpinRemain).ToString("0")
                    + " deg cannot finish before touchdown (a spin STARTED too late in the hang; late chain taps are rejected by W3AirTapGate and cannot get here). Pending HD-footage refinement.");
            }
            return r;
        }
    }
}
