using System;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Wave 2 Game-Feel: Asymmetric short-line carve response curve, ~80 ms touch input buffers
    /// (buoy-apex edge changes &amp; trick wake-pop windows), and diegetic feedback beat detector
    /// (clean buoy clearance &amp; max edge load). Zero heap allocations per frame/step.
    /// </summary>
    public sealed class SkiCarveInput
    {
        /// <summary>Touch input buffer window (seconds) for buoy-apex edge changes and trick wake-pop.</summary>
        public const float BUFFER_WINDOW_S = 0.080f;

        // Asymmetric carve shaper state
        float shapedSteer;
        int latestTouchDir;
        int lastActiveTouchId = -1;

        // 80 ms buoy-apex edge-change buffer
        int apexBufDir;
        float apexBufT;

        // 80 ms trick wake-pop buffer
        float trickPopBufT;

        // Diegetic beat tracking (clean buoy clearance & max edge load)
        int prevRoundedBalls;
        bool maxEdgeArmed = true;
        float maxEdgeCooldown;
        float maxEdgePulse;

        /// <summary>Current smoothed 0..1 peak edge-load envelope for diegetic spray/feel.</summary>
        public float MaxEdgeLoad01 => maxEdgePulse;

        /// <summary>Last shaped steer value emitted to SkierSim.Step.</summary>
        public float ShapedSteer => shapedSteer;

        /// <summary>Remaining seconds on the buoy-apex edge-change buffer.</summary>
        public float ApexBufferRemaining => apexBufT;

        /// <summary>Remaining seconds on the trick wake-pop buffer.</summary>
        public float TrickPopBufferRemaining => trickPopBufT;

        public void ResetPass()
        {
            shapedSteer = 0f;
            apexBufDir = 0;
            apexBufT = 0f;
            trickPopBufT = 0f;
            prevRoundedBalls = 0;
            maxEdgeArmed = true;
            maxEdgeCooldown = 0f;
            maxEdgePulse = 0f;
        }

        /// <summary>
        /// Record a fresh touch-down side (+1 = left, -1 = right) so two-thumb overlap during
        /// rapid side switches resolves to the newest thumb instead of cancelling to 0.
        /// </summary>
        public void NoteTouchBegan(int fingerId, int sideDir, float currentTheta, bool inSlalomPass)
        {
            if (sideDir == 0) return;
            latestTouchDir = sideDir;
            lastActiveTouchId = fingerId;
            if (inSlalomPass) TryBufferApexEdgeChange(sideDir, currentTheta);
        }

        public void NoteTouchEnded(int fingerId)
        {
            if (fingerId == lastActiveTouchId) lastActiveTouchId = -1;
        }

        /// <summary>
        /// Resolve raw touch steer when two thumbs overlap briefly: prefer the newest thumb
        /// rather than summing +1 + (-1) = 0.
        /// </summary>
        public float ResolveTouchSteer(float rawSum, int activeNonUiTouchCount)
        {
            if (activeNonUiTouchCount >= 2 && Mathf.Abs(rawSum) < 0.01f && latestTouchDir != 0)
                return latestTouchDir;
            return Mathf.Clamp(rawSum, -1f, 1f);
        }

        /// <summary>
        /// Latch an 80 ms buoy-apex edge-change buffer when the player initiates an inward cut
        /// near the wide side of the course (|theta| >= 0.70 rad, opposite sign to theta).
        /// </summary>
        public void TryBufferApexEdgeChange(int dir, float theta)
        {
            if (dir == 0) return;
            if (Mathf.Abs(theta) >= 0.70f && dir * theta < 0f)
            {
                apexBufDir = dir;
                apexBufT = BUFFER_WINDOW_S;
            }
        }

        /// <summary>Latch an 80 ms wake-pop buffer in Trick mode.</summary>
        public void BufferTrickPop()
        {
            trickPopBufT = BUFFER_WINDOW_S;
        }

        /// <summary>
        /// Advance the 80 ms trick wake-pop buffer and consume it if the skier is inside the wake
        /// crest window. Returns true on the frame the buffered pop fires.
        /// </summary>
        public bool TickAndConsumeTrickPop(float dt, bool inCrestWindow)
        {
            if (trickPopBufT <= 0f) return false;
            if (inCrestWindow)
            {
                trickPopBufT = 0f;
                return true;
            }
            trickPopBufT = Mathf.Max(0f, trickPopBufT - dt);
            return false;
        }

        /// <summary>
        /// Pure stateless asymmetric short-line carve response curve:
        /// - Fine center tracking for low-to-mid magnitudes (stronger precision at short line).
        /// - Crisp full-edge commit past 0.55 magnitude, especially when cutting inward across the wake.
        /// </summary>
        public static float EvaluateAsymmetricCurve(float rawSteer, int ropeIndex, bool cuttingIn)
        {
            float a = Mathf.Clamp01(Mathf.Abs(rawSteer));
            if (a < 1e-4f) return 0f;
            float sign = rawSteer >= 0f ? 1f : -1f;
            // Short-line factor: 0 at 15-off/22-off (idx 0..1), ramping to 1 at 39.5/41-off (idx 6..7)
            float short01 = Mathf.Clamp01((ropeIndex - 1) / 5f);

            float y;
            if (a < 0.55f)
            {
                // Fine center tracking zone: higher exponent at short line widens fine micro-control
                float u = a / 0.55f;
                float centerExp = Mathf.Lerp(1.15f, 1.85f, short01);
                float midOut = Mathf.Lerp(0.46f, 0.38f, short01);
                y = Mathf.Pow(u, centerExp) * midOut;
            }
            else
            {
                // Full-edge commit zone: steep S-shoulder into full 1.0 lock; snappier on inward cut
                float u = (a - 0.55f) / 0.45f;
                float midOut = Mathf.Lerp(0.46f, 0.38f, short01);
                float commitPow = cuttingIn ? Mathf.Lerp(0.72f, 0.55f, short01) : Mathf.Lerp(0.85f, 0.72f, short01);
                y = midOut + (1f - midOut) * Mathf.Pow(u, commitPow);
            }
            return sign * Mathf.Clamp01(y);
        }

        /// <summary>
        /// Fixed-step slalom steering processor: combines the 80 ms buoy-apex edge-change buffer
        /// with the asymmetric short-line response curve and asymmetric attack/release dynamics.
        /// </summary>
        public float StepSlalomSteer(float rawSteer, float dt, int ropeIndex, float theta, float omega)
            => StepSlalomSteer(rawSteer, dt, ropeIndex, theta, omega, true, true);

        /// <summary>Switch-aware overload (SkiFeatureFlags w2carve / w2buffer). Both off returns the raw command untouched,
        /// i.e. the pre-Wave-2 behaviour, and clears any latched state so re-enabling mid-pass starts clean.</summary>
        public float StepSlalomSteer(float rawSteer, float dt, int ropeIndex, float theta, float omega, bool useCurve, bool useBuffer)
        {
            float cmd = Mathf.Clamp(rawSteer, -1f, 1f);
            if (!useBuffer) { apexBufT = 0f; apexBufDir = 0; }
            if (!useCurve && !useBuffer) { shapedSteer = cmd; return cmd; }
            // Tick & apply 80 ms buoy-apex edge-change buffer
            if (useBuffer && Mathf.Abs(cmd) > 0.35f)
            {
                int dir = cmd > 0f ? 1 : -1;
                if (Mathf.Abs(theta) >= 0.70f && dir * theta < 0f && apexBufDir != dir)
                    TryBufferApexEdgeChange(dir, theta);
            }

            if (apexBufT > 0f)
            {
                apexBufT = Mathf.Max(0f, apexBufT - dt);
                // Hold the buffered inward cut through a brief thumb lift / apex transition
                bool apexReady = Mathf.Abs(theta) >= 0.55f && apexBufDir * theta < 0f;
                if (apexReady && Mathf.Abs(cmd) < 0.25f)
                    cmd = apexBufDir;
                else if (cmd * apexBufDir > 0f && Mathf.Abs(omega) > 0.15f && omega * apexBufDir > 0f)
                    apexBufT = 0f; // cut is fully underway, consume buffer
                if (apexBufT <= 0f) apexBufDir = 0;
            }

            bool cuttingIn = Mathf.Abs(theta) > 0.18f && Mathf.Abs(cmd) > 0.05f && (cmd * theta < 0f);
            if (!useCurve) { shapedSteer = cmd; return cmd; }   // buffer only: linear response, no extra smoothing
            float target = EvaluateAsymmetricCurve(cmd, ropeIndex, cuttingIn);
            float short01 = Mathf.Clamp01((ropeIndex - 1) / 5f);

            // Asymmetric reversal snap: crossing zero drops old side immediately for crisp buoy-apex edge change
            if (shapedSteer * target < -0.01f) shapedSteer = 0f;

            float tau;
            if (Mathf.Abs(target) < 0.01f)
                tau = 0.085f; // gentle release at apex / center tracking
            else if (cuttingIn)
                tau = Mathf.Lerp(0.055f, 0.028f, short01); // crisp short-line inward commit
            else
                tau = Mathf.Lerp(0.070f, 0.050f, short01); // controlled outward tracking

            float alpha = 1f - Mathf.Exp(-dt / Mathf.Max(0.005f, tau));
            shapedSteer += (target - shapedSteer) * alpha;
            if (Mathf.Abs(target) > 0.95f && Mathf.Abs(shapedSteer) > 0.96f) shapedSteer = target;
            return Mathf.Clamp(shapedSteer, -1f, 1f);
        }

        /// <summary>
        /// Diegetic feedback beat detector (called once per fixed step after SkierSim.CheckCourse):
        /// - Fires onCleanBuoy(buoyIndex0Based, clearanceMarginM) on each clean buoy clearance.
        /// - Fires onMaxEdgeLoad(load01) once per carve arc when hitting peak carving load.
        /// </summary>
        public void TickDiegeticBeats(
            float dt,
            bool inPass,
            int roundedBalls,
            float lastBallX,
            float buoyClearNeed,
            float lean,
            float omega,
            float maxOmega,
            float theta,
            out int cleanBuoyIdx,
            out float cleanBuoyMarginM,
            out float maxEdgeBeatIntensity)
        {
            cleanBuoyIdx = -1;
            cleanBuoyMarginM = 0f;
            maxEdgeBeatIntensity = 0f;

            if (!inPass)
            {
                prevRoundedBalls = roundedBalls;
                maxEdgeArmed = true;
                maxEdgeCooldown = Mathf.Max(0f, maxEdgeCooldown - dt);
                maxEdgePulse = Mathf.MoveTowards(maxEdgePulse, 0f, dt * 4f);
                return;
            }

            // 1. Clean buoy clearance beat
            if (roundedBalls > prevRoundedBalls)
            {
                cleanBuoyIdx = Mathf.Clamp(roundedBalls - 1, 0, 5);
                cleanBuoyMarginM = Mathf.Max(0f, lastBallX - buoyClearNeed);
                prevRoundedBalls = roundedBalls;
            }
            else if (roundedBalls < prevRoundedBalls)
            {
                prevRoundedBalls = roundedBalls;
            }

            // 2. Max edge load beat (hysteresis + cooldown; once per inward carve arc)
            if (maxEdgeCooldown > 0f) maxEdgeCooldown = Mathf.Max(0f, maxEdgeCooldown - dt);
            float absLean = Mathf.Abs(lean);
            float omega01 = Mathf.Clamp01(Mathf.Abs(omega) / Mathf.Max(0.1f, maxOmega));
            bool cuttingIn = Mathf.Abs(theta) > 0.15f && (lean * theta < 0f);
            float load01 = cuttingIn ? Mathf.Clamp01(absLean * 0.55f + omega01 * 0.45f) : 0f;

            // Smooth diegetic envelope for spray wall surge
            float envRate = load01 > maxEdgePulse ? 10f : 3.5f;
            maxEdgePulse += (Mathf.InverseLerp(0.65f, 0.96f, load01) - maxEdgePulse) * (1f - Mathf.Exp(-dt * envRate));

            if (load01 < 0.62f) maxEdgeArmed = true;
            if (maxEdgeArmed && maxEdgeCooldown <= 0f && cuttingIn && absLean >= 0.88f && omega01 >= 0.72f)
            {
                maxEdgeArmed = false;
                maxEdgeCooldown = 0.45f;
                maxEdgeBeatIntensity = Mathf.Clamp01(Mathf.InverseLerp(0.75f, 1f, load01) * 0.65f + 0.35f);
            }
        }
    }
}
