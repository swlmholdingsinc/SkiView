#if SKIVIEW_INSTANT_RESTART
using System;

// Wave 4 U1 - Instant Restart Flow (<1.0 s) and Retry / Next buttons for Ski View(TM). Pure C# (no UnityEngine): flag, scenario rules,
// CTA table, labels and glyphs, input mapping, quick-bar rules, reduced-motion fade and the input-to-controllable latency tracker.
// Everything here is allocation-free per frame; strings are only built by IrText on a label change (cold).
namespace SkiView.InstantRestart
{
    public static class IrFlag
    {
        /// <summary>Runtime switch when compiled in: env SKIVIEW_INSTANT_RESTART, then ?irestart= / -irestart (last wins). Default on.</summary>
        public static bool Resolve(string env, string arg) { return Apply(Apply(true, env), arg); }
        static bool Apply(bool v, string s)
        {
            if (s == null) return v;
            s = s.Trim();
            if (s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "no", StringComparison.OrdinalIgnoreCase)) return false;
            if (s == "1" || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "yes", StringComparison.OrdinalIgnoreCase)) return true;
            return v;
        }
    }

    public enum IrDiscipline : byte { Slalom = 0, Jump = 1, Trick = 2 }
    public enum IrScenario : byte { None = 0, SlalomCleared = 1, SlalomFailed = 2, JumpPassesLeft = 3, RoundComplete = 4, DailyUsed = 5 }
    public enum IrAction : byte { None = 0, NextPass = 1, RetryPass = 2, RestartRound = 3, NextJump = 4, RetryRound = 5, ChangeLake = 6, PracticeRun = 7, Standings = 8 }
    public enum IrDevice : byte { Touch = 0, Keyboard = 1, Gamepad = 2 }
    public enum IrBar : byte { None = 0, SlalomRetry = 1, JumpNext = 2 }

    /// <summary>Per-frame inputs to the rules (filled by the Unity glue from read-only game / UI state).</summary>
    public struct IrState
    {
        public IrDiscipline disc;
        public bool resultsOpen, fallen, lastClean, challenge, clinic, tutorial, menu, capture, dailyUsed, ropeChoiceOpen, jumpResultsOpen;
        public int lastRope, jumpPassCount, jumpPasses;
    }

    /// <summary>Key-down bits for one frame. Pad buttons use the legacy Input Manager numbering: 0 = A / Cross, 2 = X / Square, 3 = Y / Triangle.</summary>
    public struct IrKeys
    {
        public bool enter, r, y, padA, padX, padY;
        public bool Any => enter || r || y || padA || padX || padY;
    }

    public static class IrRules
    {
        public const int RopeCount = 9;
        /// <summary>Ignore CTA keys for this long after the row appears, so a key held from the run cannot fire it (0.10 s, inside the 0.08 s + reset budget only after the plate is up).</summary>
        public const float InputGuardS = 0.10f;

        /// <summary>The Results-plate scenario (spec 04 table). None = leave the r12 buttons alone (Challenge ladder, Clinic, tutorial, captures).</summary>
        public static IrScenario Classify(in IrState s)
        {
            if (s.challenge || s.clinic || s.tutorial || s.capture) return IrScenario.None;
            if (s.dailyUsed) return IrScenario.DailyUsed;
            if (s.disc == IrDiscipline.Slalom) return s.lastClean ? IrScenario.SlalomCleared : IrScenario.SlalomFailed;
            if (s.disc == IrDiscipline.Jump) return s.jumpPassCount >= s.jumpPasses ? IrScenario.RoundComplete : IrScenario.JumpPassesLeft;
            return IrScenario.RoundComplete;
        }

        static readonly IrAction[] PrimaryOf = { IrAction.None, IrAction.NextPass, IrAction.RetryPass, IrAction.NextJump, IrAction.RetryRound, IrAction.PracticeRun };
        static readonly IrAction[] SecondaryOf = { IrAction.None, IrAction.RetryPass, IrAction.RestartRound, IrAction.RestartRound, IrAction.ChangeLake, IrAction.Standings };
        public static IrAction Primary(IrScenario sc) { int i = (int)sc; return i < PrimaryOf.Length ? PrimaryOf[i] : IrAction.None; }
        public static IrAction Secondary(IrScenario sc) { int i = (int)sc; return i < SecondaryOf.Length ? SecondaryOf[i] : IrAction.None; }

        /// <summary>Quick bar while the skier is in the water (Mode.Fallen) and no Results plate is up: slalom RETRY PASS pill (R / Y),
        /// or for jump with passes left NEXT JUMP / RESTART ROUND (the r12 fall otherwise waits out 3.4 s before the next run).</summary>
        public static IrBar Bar(in IrState s)
        {
            if (!s.fallen || s.resultsOpen || s.menu || s.clinic || s.tutorial || s.capture || s.ropeChoiceOpen) return IrBar.None;
            if (s.disc == IrDiscipline.Slalom) return IrBar.SlalomRetry;
            if (s.disc == IrDiscipline.Jump && !s.jumpResultsOpen && !s.challenge && s.jumpPassCount < s.jumpPasses) return IrBar.JumpNext;
            return IrBar.None;
        }

        /// <summary>Keys to an action. The Results row wins (Enter / A = left primary, R / X = right secondary); then the quick bar
        /// (slalom pill: R / Y / pad Y = RETRY PASS; jump bar: Enter / A = NEXT JUMP, R / X = RESTART ROUND). guardOk = past InputGuardS.</summary>
        public static IrAction Resolve(IrScenario rowScenario, bool rowLive, IrBar bar, bool guardOk, in IrKeys k)
        {
            if (!guardOk) return IrAction.None;
            if (rowLive && rowScenario != IrScenario.None)
            {
                if (k.enter || k.padA) return Primary(rowScenario);
                if (k.r || k.padX) return Secondary(rowScenario);
                return IrAction.None;
            }
            if (bar == IrBar.SlalomRetry) return (k.r || k.y || k.padY) ? IrAction.RetryPass : IrAction.None;
            if (bar == IrBar.JumpNext)
            {
                if (k.enter || k.padA) return IrAction.NextJump;
                if (k.r || k.padX) return IrAction.RestartRound;
            }
            return IrAction.None;
        }

        /// <summary>Sticky last-used device (glyphs follow it). Touch began beats keys beats pad in the same frame.</summary>
        public static IrDevice Device(IrDevice prev, bool touchBegan, bool keyDown, bool padDown)
        {
            if (touchBegan) return IrDevice.Touch;
            if (keyDown) return IrDevice.Keyboard;
            if (padDown) return IrDevice.Gamepad;
            return prev;
        }

        public static int ClampRope(int r) { return r < 0 ? 0 : r >= RopeCount ? RopeCount - 1 : r; }
        public static int NextRope(int r) { r = ClampRope(r); return r + 1 < RopeCount ? r + 1 : r; }

        /// <summary>The round's starting rope: the rope of the first pass of the session (latched by the glue), else the Run Setup rope.</summary>
        public static int StartRope(int latched, int setupRope) { return ClampRope(latched >= 0 ? latched : setupRope); }

        /// <summary>Controllable = the skier is up on the towed line with live steering and no menu or plate over him (r12 Mode.Turn / Pass / Jump / Trick).</summary>
        public static bool Controllable(byte mode, bool menu, bool resultsOpen) { return (mode == ModeTurn || mode == ModePass || mode == ModeJump || mode == ModeTrick) && !menu && !resultsOpen; }
        public const byte ModeTurn = 0, ModePass = 1, ModeFallen = 2, ModeDeepStart = 3, ModeJump = 4, ModeSink = 5, ModeTrick = 6;   // r12 SkiViewGame.Mode order
    }

    /// <summary>Copy (cold). Rope labels equal r12 SkierSim.ROPE_LABEL (checked by tests/run-tests.sh).</summary>
    public static class IrText
    {
        public static readonly string[] RopeLabel = { "15 OFF", "22 OFF", "28 OFF", "32 OFF", "35 OFF", "38 OFF", "39.5 OFF", "41 OFF", "43 OFF" };
        public const string Arrow = " \u2192 ";
        static readonly string[] Names = { "", "NEXT PASS", "RETRY PASS", "RESTART ROUND", "NEXT JUMP", "RETRY ROUND", "CHANGE LAKE", "PRACTICE RUN", "STANDINGS" };
        public static string Label(IrAction a) { int i = (int)a; return i < Names.Length ? Names[i] : ""; }

        /// <summary>Second line under a CTA. null = none.</summary>
        public static string Sub(IrAction a, int lastRope, int startRope, int jumpPassCount, int jumpPasses)
        {
            int r = IrRules.ClampRope(lastRope);
            switch (a)
            {
                case IrAction.NextPass: { int n = IrRules.NextRope(r); return n == r ? RopeLabel[r] + " \u00B7 SHORTEST ROPE" : RopeLabel[r] + Arrow + RopeLabel[n]; }
                case IrAction.RetryPass: return "SAME ROPE \u00B7 " + RopeLabel[r];
                case IrAction.RestartRound: return startRope < 0 ? (jumpPasses > 0 ? "PASS 1 OF " + jumpPasses : null) : "STARTING ROPE \u00B7 " + RopeLabel[IrRules.ClampRope(startRope)];
                case IrAction.NextJump: { int p = jumpPassCount + 1; if (p < 1) p = 1; if (p > jumpPasses) p = jumpPasses; return "PASS " + p + " OF " + jumpPasses; }
                case IrAction.PracticeRun: return "UNSCORED";
                default: return null;
            }
        }

        /// <summary>Button glyph for the active device. Touch shows none.</summary>
        public static string Glyph(IrDevice d, bool primary)
        {
            if (d == IrDevice.Keyboard) return primary ? "ENTER" : "R";
            if (d == IrDevice.Gamepad) return primary ? "A" : "X";
            return null;
        }
        public const string PillGlyph = "R / Y";
        public static string PillText(IrDevice d) { return d == IrDevice.Touch ? "RETRY PASS" : "RETRY PASS (" + PillGlyph + ")"; }
    }

    /// <summary>Quick-bar / row appearance. Show: 0.12 s ease-out opacity, or instant with ReducedMotion. Hide is always instant
    /// (spec: zero exit tween wait). AlphaQ quantises to 1/32 so the glue only writes style on change.</summary>
    public struct IrFade
    {
        public const float InS = 0.12f;
        public float Alpha, T; public bool Visible;
        public void Show(bool reduced) { if (Visible) return; Visible = true; T = reduced ? InS : 0f; Alpha = reduced ? 1f : 0f; }
        public void Hide() { Visible = false; T = 0f; Alpha = 0f; }
        public void Tick(float dt, bool reduced)
        {
            if (!Visible) return;
            if (!(dt >= 0f)) dt = 0f;
            if (dt > 1f) dt = 1f;
            if (reduced) { Alpha = 1f; T = InS; return; }
            T += dt;
            float x = T >= InS ? 1f : T / InS;
            Alpha = 1f - (1f - x) * (1f - x);
        }
        public int AlphaQ => (int)(Alpha * 32f + 0.5f);
    }

    /// <summary>RETRY input-to-controllable latency (Mateo, spec 04 budget). Phases: 0 input->UI dismiss, 1 dismiss->sim reset,
    /// 2 reset->camera snap, 3 snap->controllable. Times in seconds from any monotonic clock (glue: Time.realtimeSinceStartupAsDouble).
    /// Keeps the last Capacity totals for median / p95 with no allocation after construction.</summary>
    public sealed class IrLatency
    {
        public static readonly float[] Budget = { 0.08f, 0.12f, 0.15f, 0.60f };
        public const float TotalBudget = 0.95f, HardLimit = 1.0f, TimeoutS = 5f;
        public const int Capacity = 256, Phases = 4;
        public enum St : byte { Idle = 0, Pressed = 1, Dismissed = 2, Reset = 3, Snapped = 4 }
        public St State { get; private set; }
        public IrAction Action { get; private set; }
        readonly double[] t = new double[5]; readonly int[] f = new int[5];
        readonly float[] ring = new float[Capacity], scratch = new float[Capacity];
        int head, count;
        public int Completed { get; private set; }
        public int Timeouts { get; private set; }
        public int OverBudget { get; private set; }
        public readonly float[] Last = new float[Phases];
        public float LastTotal { get; private set; }
        public int LastFrames { get; private set; }

        public void Begin(IrAction a, double now, int frame) { Action = a; State = St.Pressed; t[0] = now; f[0] = frame; }
        public void Dismissed(double now, int frame) { if (State != St.Pressed) return; t[1] = now; f[1] = frame; State = St.Dismissed; }
        public void ResetDone(double now, int frame) { if (State != St.Dismissed) return; t[2] = now; f[2] = frame; State = St.Reset; }
        public void Cancel() { State = St.Idle; }

        /// <summary>Per frame. camSnapped = the game consumed its snap request (or never needed one); controllable = IrRules.Controllable.
        /// Returns true on the frame a measurement completes.</summary>
        public bool Tick(double now, int frame, bool camSnapped, bool controllable)
        {
            if (State == St.Idle) return false;
            if (!(now - t[0] <= TimeoutS)) { State = St.Idle; Timeouts++; return false; }
            if (State == St.Reset && camSnapped) { t[3] = now; f[3] = frame; State = St.Snapped; }
            if (State == St.Snapped && controllable)
            {
                t[4] = now; f[4] = frame; State = St.Idle;
                for (int i = 0; i < Phases; i++) Last[i] = (float)(t[i + 1] - t[i]);
                LastTotal = (float)(t[4] - t[0]); LastFrames = f[4] - f[0];
                ring[head] = LastTotal; head = (head + 1) % Capacity; if (count < Capacity) count++;
                Completed++; if (!(LastTotal < HardLimit)) OverBudget++;
                return true;
            }
            return false;
        }
        public int Count => count;
        public bool PhaseOver(int i) { return Last[i] > Budget[i]; }
        /// <summary>Index of the phase that used the most of its budget in the last measurement (the bottleneck to log).</summary>
        public int Bottleneck()
        {
            int b = 0; float w = -1f;
            for (int i = 0; i < Phases; i++) { float r = Last[i] / Budget[i]; if (r > w) { w = r; b = i; } }
            return b;
        }
        /// <summary>Nearest-rank percentile (0..100) of the kept totals; NaN when empty. Insertion sort into a preallocated scratch.</summary>
        public float Percentile(float p)
        {
            if (count == 0) return float.NaN;
            for (int i = 0; i < count; i++)
            {
                float v = ring[i]; int j = i - 1;
                while (j >= 0 && scratch[j] > v) { scratch[j + 1] = scratch[j]; j--; }
                scratch[j + 1] = v;
            }
            if (!(p > 0f)) return scratch[0];
            if (p >= 100f) return scratch[count - 1];
            int k = (int)Math.Ceiling(p / 100f * count) - 1;
            return scratch[k < 0 ? 0 : k];
        }
        public float Median => Percentile(50f);
        public float P95 => Percentile(95f);
        public static readonly string[] PhaseName = { "input->dismiss", "dismiss->reset", "reset->camera", "camera->control" };
    }

    /// <summary>Hooks for later packages (Daily Challenge R3, Season R1). Nothing in r12 sets them; null = button does nothing.</summary>
    public static class IrContext
    {
        public static bool DailyAttemptUsed;
        public static Action OnPracticeRun, OnStandings;
    }
}
#endif
