namespace SkiView
{
    /// <summary>r6b22: on-screen debug text (boot phase box, fps readout, vest QA panel) draws only in the Editor or with the
    /// explicit SKIVIEW_DEV scripting define. Release and Development player builds (TestFlight / App Store / Play / web) never
    /// draw it; the matching console log lines are unchanged.</summary>
    public static class SkiViewDevHud
    {
#if UNITY_EDITOR || SKIVIEW_DEV
        public const bool Allowed = true;
#else
        public const bool Allowed = false;
#endif
    }
}
