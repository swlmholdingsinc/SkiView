namespace SkiView.Wave3
{
    /// <summary>Snapshot read by Blake's Play Mode angle probes (03 section 2). Filled by SkiViewGame (Assembly-CSharp) so the
    /// probe assembly only needs SkiView.Wave3.Logic (the project has no runtime asmdef to reference).</summary>
    public struct W3ProbeSample
    {
        public int mode, jphase;                  // (int)SkiViewGame.Mode / (int)SkiViewGame.JPhase
        public float jT, rampTau, jumpCrouch, jumpPitch, jumpVYaw, skiPitchFly, touchdownVz;
        public string jumpResult;                 // "", "RIDE OUT", "SCORED", "OUT THE FRONT", "FELL BACK", ...
        public int fallPresent;                   // -1 none, else the game's fall-presentation enum value (OtfTipdig, EdgeBack...)
        public float trickAirY, trickFlipPitch, worldUpBlend, handFloorW, elbowL, elbowR, elbowPlaneDeltaL, elbowPlaneDeltaR, toeAnchorGap, toeAnchorGap6d2n, absorb, pelvisRollDeg;
        public bool trickAirborne, trickFallThisPass, slalomFallUi;
        public int trickPass, trickScore; public float trickClock;
    }

    public interface IW3PoseProbe
    {
        W3ProbeSample W3Sample();
        /// <summary>Probe driver: "w3:all|none|&lt;csv&gt;" (switch override), "setup:jump" / "setup:trick" (mode + autopilot),
        /// "jump:pop=&lt;tau&gt;" (tau &lt; 0 = no pop), "trick:&lt;CODE&gt;" / "trick:none" (force a pose / crest launch).
        /// Returns false when the switches it needs are off or the scene can't start it.</summary>
        bool W3Drive(string command);
        /// <summary>Re-read the w3_* switches after SkiViewArgs.Set (tests only).</summary>
        void W3RefreshSwitches();
    }
}
