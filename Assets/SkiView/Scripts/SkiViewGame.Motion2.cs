// STAGED, NOT APPLIED. motion2 hook partial (Sol). New file, owned by Sol. Default OFF (SKIVIEW_MOTION2 unset = every member returns the legacy value).
// Used by the motion2 one-token edits in SkiViewGame.cs (lean block, rig.Drive inputs) and SkiViewGame.Cams.cs (close-chase sway).
// Presentation only: reads presenting / iPresLat / iPresOmega (P1a render interpolation) and sim; writes only m2Rate.
namespace SkiView
{
    public partial class SkiViewGame
    {
        Motion2RateBlend m2Rate;
        /// <summary>sim.Lateral for presentation: render-interpolated under motion2, raw otherwise.</summary>
        float M2Lat => Motion2.Pick(presenting, iPresLat, sim.Lateral);
        /// <summary>sim.omega for presentation: render-interpolated under motion2, raw otherwise.</summary>
        float M2Om => Motion2.Pick(presenting, iPresOmega, sim.omega);
        /// <summary>Slalom visual lean-rate cap with the motion2 edge-change onset ramp (raw when off).</summary>
        float M2LeanRate(float raw, float vlean) => Motion2.LeanRate(ref m2Rate, raw, vlean, leanRightDeg);
    }
}
