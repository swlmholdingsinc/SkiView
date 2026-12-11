using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        /// <summary>
        /// Wave 2 diegetic beats, called once per fixed step right after SkierSim.CheckCourse (switch: w2beats).
        /// Clean buoy clearance: water-wash bob on that turn buoy (skipped under ReducedMotion), spray pulse, water-zip accent.
        /// Max edge load: fin-bite accent + haptic tick once per inward arc; the spray wall follows the smoothed load envelope.
        /// Reads SkierSim public fields only (no SkierSim edits). Zero allocation.
        /// </summary>
        void TickWave2Beats(float dt)
        {
            carveInput.TickDiegeticBeats(dt, true, sim.roundedBalls, sim.lastBallX, sim.BuoyClearNeed(), sim.lean, sim.omega, sim.maxOmega, sim.theta,
                out int cleanIdx, out float marginM, out float edgeBeat);
            if (cleanIdx >= 0)
            {
                TriggerBuoyWashBob(cleanIdx);
                spray?.PulseCleanBuoy();
                SkiAudio.Instance?.BuoyCleanBeat(marginM);
            }
            if (edgeBeat > 0f) SkiAudio.Instance?.MaxEdgeBeat(edgeBeat);
            spray?.SetMaxEdgeLoad(carveInput.MaxEdgeLoad01);
        }
    }
}
