using UnityEngine;

namespace SkiView.Wave3
{
    /// <summary>w3_trick_crest_air: hang-time-synced airborne spin rate (Karthik 27 Nov 2026; replaces "420 deg/s while airborne").
    /// While the skier is airborne the yaw rate is NOT a constant: it is the rotation still requested divided by the airtime still
    /// available, so a 540 / 720 finishes inside the hang window instead of after touchdown. Pure and stateless.
    ///   airtime left : counted with the REAL integrator (W3Trick.AirStep, semi-implicit, fixed step dt), not 2 vy / g, so it is
    ///                  exact for the step the game runs. Closed form of that integrator from y = 0: n = ceil(2 vy / (g dt)) - 1 steps.
    ///   order        : TrickStep runs W3AirStep(dt) THEN AdvanceTrickSpin(dt). At an AdvanceTrickSpin call with the skier still airborne,
    ///                  n = AirStepsToTouchdown(y, vy, dt) future AirSteps remain and the n-th one is the touchdown (contact) frame, so
    ///                  n airborne spin updates remain, the last one is on frame (contact - 1).
    ///   margin       : the rotation must be complete at least LandingMarginFrames (= 1) frame before the contact frame, i.e. on or
    ///                  before the update at frame (contact - LandingMarginFrames). usable = n - LandingMarginFrames + 1 updates (>= 1).
    ///   rate         : max(surface 420, |remain| / (usable dt)), capped at MaxRateDegS(dt). Never below the live surface rate
    ///                  (so a 180 does not crawl and a chain tap that arrives late still has headroom).
    ///   clamp        : [DERIVED] MaxRateDegS(dt) = MaxChartDeg / (HangTime(LaunchVyMin) - LandingMarginFrames dt).
    ///                  MaxChartDeg = the largest rotation any chart code requests (720 = 4 x 180: W7B, SL7F; no code needs 900).
    ///                  HangTime(LaunchVyMin) = 2 x 2.4 / 9.81 = 0.489 s is the SHORTEST predicted airtime in the spec launch range
    ///                  (flips are x1.25 longer). The dt term makes the clamp exact for the frame step: usable dt >= T - LandingMarginFrames dt,
    ///                  so no request made at launch inside the spec range can need more than the clamp. Pending HD-footage refinement
    ///                  (SPIN_RATE_MEASUREMENTS.md): this is the minimum rate the constraint allows, not a measured skier rate.
    ///   late taps    : v3.1. A chain tap (+180) whose need would exceed the clamp is rejected by W3AirTapGate before it touches the chain,
    ///                  so AirRate never saturates for a chain; the committed rotation always finishes >= 1 frame before contact.
    ///                  v3.2: the same rule for a fresh spin start while airborne (BeginSpin, W3KeyTap Begin, R reverse), so no airborne
    ///                  rotation can ever be requested that the clamp would cut.</summary>
    public static class W3AirSpin
    {
        public const float SurfaceRateDegS = 420f;     // [LIVE] SkiViewGame.Trick.cs trickSpinSpeed; used on the water and as the airborne floor
        public const int LandingMarginFrames = 1;      // finish at least 1 frame before the contact frame (Karthik 27 Nov 2026)
        public const int MaxSteps = 100000;            // runaway guard for the integrator loop

        /// <summary>Largest rotation any of the 13 keyed codes or the starters requests (4 taps x 180 = 720; W5B-class codes are not charted).</summary>
        public static float MaxChartDeg
        {
            get
            {
                float m = 180f;
                for (int i = 0; i < W3TrickKeys.Rows.Length; i++) m = Mathf.Max(m, W3TrickKeys.Rows[i].Degrees);
                return m;
            }
        }

        /// <summary>Shortest predicted airtime in the spec launch range: the wake (non-flip) launch at LaunchVyMin.</summary>
        public static float ShortestHangS => W3Trick.HangTime(W3Trick.LaunchVyMin);

        /// <summary>[DERIVED] clamp (deg/s) for frame step dt: MaxChartDeg / (ShortestHangS - LandingMarginFrames dt).</summary>
        public static float MaxRateDegS(float dt) => MaxChartDeg / (ShortestHangS - LandingMarginFrames * Mathf.Max(0f, dt));

        /// <summary>Future W3Trick.AirStep calls until touchdown (the touchdown step included), by running the integrator itself.</summary>
        public static int AirStepsToTouchdown(float y, float vy, float dt)
        {
            if (dt <= 0f) return 0;
            int n = 0;
            while (n < MaxSteps) { n++; if (W3Trick.AirStep(ref y, ref vy, dt)) break; }
            return n;
        }

        /// <summary>Spin updates left on or before frame (contact - LandingMarginFrames), counting this one. Always &gt;= 1.</summary>
        public static int UsableUpdates(float y, float vy, float dt) => Mathf.Max(1, AirStepsToTouchdown(y, vy, dt) - LandingMarginFrames + 1);

        /// <summary>Airborne yaw rate (deg/s, positive) for the rotation still requested. saturated = the clamp cut the demand, so the
        /// rotation will NOT finish before touchdown (only possible when a chain tap arrives too late; never for a request made at launch).</summary>
        public static float AirRate(float remainDeg, float y, float vy, float dt, out bool saturated)
        {
            saturated = false;
            if (dt <= 0f) return SurfaceRateDegS;
            float need = Mathf.Abs(remainDeg) / (UsableUpdates(y, vy, dt) * dt);
            float cap = MaxRateDegS(dt);
            if (need > cap) { saturated = true; return cap; }
            return Mathf.Max(SurfaceRateDegS, need);
        }

        /// <summary>Rate the game applies this step. Switch off, or on the water: exactly the live surface rate (trickSpinSpeed).</summary>
        public static float EffectiveRate(bool crestAirOn, bool airborne, float surfaceRate, float remainDeg, float y, float vy, float dt, out bool saturated)
        {
            saturated = false;
            if (!crestAirOn || !airborne) return surfaceRate;
            return AirRate(remainDeg, y, vy, dt, out saturated);
        }

        /// <summary>v3.1: would a chain tap that adds addDeg (same direction as the running spin) still be finishable? The need is exactly the
        /// expression AirRate evaluates one statement later in the same frame (TrickStep: W3AirStep, ReadTrickInput, AdvanceTrickSpin share one
        /// y / vy), so a tap that passes here can never make AirRate saturate. needDegS is the rate the extended rotation would demand.</summary>
        public static bool ExtendWithinClamp(float remainDeg, float addDeg, float y, float vy, float dt, out float needDegS)
        {
            needDegS = 0f;
            if (dt <= 0f) return true;
            needDegS = Mathf.Abs(remainDeg + addDeg) / (UsableUpdates(y, vy, dt) * dt);
            return needDegS <= MaxRateDegS(dt);
        }
    }

    /// <summary>Why a request was rejected (v3.3). OverClamp = the +180 / fresh start would need more than the [DERIVED] clamp (v3.1 chain tap, v3.2 uncommitted start);
    /// TrickCommitted = a trick is already committed in this air, so EVERY fresh start is refused whatever the clamp says (Karthik ruling S-4 = A, 27 Nov 2026).</summary>
    public enum W3TapRejectReason { OverClamp = 0, TrickCommitted = 1 }

    /// <summary>Payload of the 'too late' cue (v3.1). No asset: a log line and this event for UI / audio to bind to later.</summary>
    public readonly struct W3TapRejection
    {
        public readonly int tapIndex;          // 1-based index the rejected tap would have had in the chain (2..4)
        public readonly float committedDeg;    // rotation already committed (signed target) when the tap was rejected
        public readonly float requestedDeg;    // the +180 that was refused
        public readonly float needDegS;        // rate the extended rotation would have demanded
        public readonly float clampDegS;       // [DERIVED] clamp for this frame step
        public readonly W3TapRejectReason reason; // v3.3: OverClamp (default, v3.1/v3.2 behaviour) or TrickCommitted
        public W3TapRejection(int tapIndex, float committedDeg, float requestedDeg, float needDegS, float clampDegS, W3TapRejectReason reason = W3TapRejectReason.OverClamp)
        { this.tapIndex = tapIndex; this.committedDeg = committedDeg; this.requestedDeg = requestedDeg; this.needDegS = needDegS; this.clampDegS = clampDegS; this.reason = reason; }
    }

    /// <summary>w3_trick_crest_air, v3.1 late-tap rule (Karthik 27 Nov 2026): a chain tap whose +180 would need more than the [DERIVED] clamp
    /// to finish at least 1 frame before predicted landing is REJECTED: no extra rotation, no chain count, no state change at all (so the frame
    /// is exactly the frame without the tap), a 'too late' cue fires once, and the skier lands the trick already committed and is credited
    /// for it. No look-ahead. Switch off, or on the water: always accepts, touches nothing, fires nothing.</summary>
    public sealed class W3AirTapGate
    {
        public event System.Action<W3TapRejection> Rejected;
        public int RejectedCount { get; private set; }
        public bool HasLast { get; private set; }
        public W3TapRejection Last { get; private set; }

        /// <summary>true = the tap may extend the chain (caller applies it); false = rejected (cue already fired, caller must change NOTHING).</summary>
        /// <summary>v3.4 (S-5): contactFrame = the touchdown frame (the caller has already cleared airborne but the committed trick is not credited yet); with trickCommitted a chain
        /// tap there is rejected (TrickCommitted). On the water otherwise, or on the contact frame with nothing committed: accepts.</summary>
        public bool TryAccept(bool crestAirOn, bool airborne, int tapIndex, float remainDeg, float targetDeg, float addDeg, float y, float vy, float dt, bool contactFrame = false, bool trickCommitted = false)
        {
            if (!crestAirOn) return true;
            bool contact = !airborne && contactFrame && trickCommitted;
            if (!airborne && !contact) return true;
            bool within = W3AirSpin.ExtendWithinClamp(remainDeg, addDeg, y, vy, dt, out float need);
            if (!contact && within) return true;
            return Reject(tapIndex, targetDeg, addDeg, need, dt, contact ? W3TapRejectReason.TrickCommitted : W3TapRejectReason.OverClamp);
        }

        /// <summary>A FRESH spin start while already airborne (BeginSpin, W3KeyTap Begin, R reverse of startDeg total).
        /// v3.3 (ruling S-4 = A): trickCommitted (a trick is committed in this air) => ALWAYS rejected, whatever the clamp says: cue once (tapIndex 1,
        /// committedDeg = the trick already committed), caller starts nothing and changes nothing, the committed trick lands and is credited.
        /// Nothing committed (airborne without a trick): the v3.2 clamp rule, need = startDeg / (usable x dt) over the clamp -> rejected.
        /// On the water / switch off: always accepts, touches nothing, fires nothing. Launch-time requests see airborne == false and are never gated.</summary>
        /// <summary>v3.4 (S-5): contactFrame = the touchdown frame (airborne already cleared, committed trick not credited yet). With trickCommitted a start there is rejected too
        /// (TrickCommitted, cue once). With nothing committed on the contact frame, and on the water on any other frame (incl. the very next one), it always accepts.</summary>
        public bool TryAcceptStart(bool crestAirOn, bool airborne, bool trickCommitted, float committedDeg, float startDeg, float y, float vy, float dt, bool contactFrame = false)
        {
            if (!crestAirOn) return true;
            if (!airborne && !(contactFrame && trickCommitted)) return true;
            bool within = W3AirSpin.ExtendWithinClamp(0f, startDeg, y, vy, dt, out float need);
            if (!trickCommitted && within) return true;
            return Reject(1, committedDeg, startDeg, need, dt, trickCommitted ? W3TapRejectReason.TrickCommitted : W3TapRejectReason.OverClamp);
        }

        bool Reject(int tapIndex, float committedDeg, float requestedDeg, float need, float dt, W3TapRejectReason reason)
        {
            Last = new W3TapRejection(tapIndex, committedDeg, requestedDeg, need, W3AirSpin.MaxRateDegS(dt), reason); HasLast = true; RejectedCount++;
            Rejected?.Invoke(Last);
            return false;
        }

        public void Reset() { RejectedCount = 0; HasLast = false; Last = default; }
    }
}
