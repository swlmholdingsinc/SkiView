#if SKIVIEW_TRICK_ONBOARDING
using System;

namespace SkiView.UI
{
    // W3-03 Tricks onboarding core: pure C# (no UnityEngine), so every rule here runs in the box tests.
    // Data (hot = touched every frame by SkiViewUI.TrickOnboarding.cs):
    //   TrickTutFrame  ~20 B of game values copied once per frame (phase = SkiViewGame.TPhase ordinal, pass = trickPass, dt in seconds).
    //   TrickOnboarding  1 byte state + 2 ints + 2 floats + 1 byte. No strings are built, no collections, nothing is allocated after Begin().
    // State machine (initial = Idle, or Off when the feature is off / SkiView_TrickTutDone is already 1):
    //   Idle  --Tick: Trick run, Pass 1 Armed/Active, not blocked-->  Step1
    //   Step1 --first credited surface (non-wake, non-reverse) trick, or 5 s of running clock-->  Step2
    //   Step2 --first credited reverse, or 5 s of running clock-->  Step3   (entering Step3 is the ONE persist: SkiView_TrickTutDone = 1)
    //   Step3 --first wake trick attempt (credited or denied)-->  Off
    //   (prevPhase is only read while a step is showing, and a step only shows after a live tick wrote it, so non-live ticks need not write it.)
    //   Step1/Step2 --Pass 1 ends (fall, PassDone, Results), leaves Trick mode, restart of Pass 1, or a blocker (main tutorial)-->  Idle (re-armed, nothing persisted)
    //   Step3 --any of those exits-->  Off (all 3 steps were shown, the key is already written)
    // Invariants: Visible <=> State in Step1..Step3; Off is absorbing until Begin(); the key is written at most once per Begin(), never in
    //   Replay mode, never before Step3; outside Trick mode nothing changes (State, Version, prefs).
    // Cost: Tick() is about 15 compares and 0 allocations (well under 0.1 us against a 16.67 ms frame).

    /// <summary>Runtime switch. Compiled default ON (only reached when SKIVIEW_TRICK_ONBOARDING is defined); env SKIVIEW_TRICK_ONBOARDING, then ?tricktut=
    /// (last wins, the same order as SkiFeatureFlags and HUD v2). 0 = off, 1 = on, 2 = replay (QA: shows even when SkiView_TrickTutDone is 1 and never
    /// writes it). Unknown values keep the previous value.</summary>
    public static class TrickOnboardingFlag
    {
        public const int Off = 0, On = 1, Replay = 2;
        public static int Resolve(string env, string arg) { return Apply(Apply(On, env), arg); }
        static bool Is(string s, string w) { return string.Equals(s, w, StringComparison.OrdinalIgnoreCase); }
        static int Apply(int v, string s)
        {
            if (string.IsNullOrEmpty(s)) return v;
            if (s == "0" || Is(s, "off") || Is(s, "false")) return Off;
            if (s == "1" || Is(s, "on") || Is(s, "true")) return On;
            if (s == "2" || Is(s, "replay")) return Replay;
            return v;
        }
    }

    /// <summary>The 4 Tricks loading tips (Mamta Desai copy, W3-03 brief section 1), appended after the 13 existing tips in SkiViewLoadingUI.TIPS.</summary>
    public static class TrickTips
    {
        public const int FirstIndex = 13, Count = 4;
        static readonly string[] touch =
        {
            "Tricks: two 20-second passes. Each trick scores once per round — throw the reverse for a second score.",
            "Tricks: land a spin and trigger the opposite direction right away to score the reverse.",
            "Tricks: cut into the wake and trigger a wake trick right at the crest for clean air.",
            "Tricks: rear toe strap unlocks toe-hold tricks; double boot gives steadier wake landings.",
        };
        static readonly string[] desktop =
        {
            "Tricks: two 20-second passes. Each trick scores once per round — throw the reverse for a second score.",
            "Tricks: land a spin and trigger the opposite direction right away to score the reverse.",
            "Tricks: cut into the wake and trigger a wake trick right at the crest for clean air.",
            "Tricks: rear toe strap unlocks toe-hold tricks; double boot gives steadier wake landings.",
        };
        public static string Touch(int i) { return touch[i]; }
        public static string Desktop(int i) { return desktop[i]; }
        /// <summary>Tip k may show: the 4 Tricks tips only while the feature is on (so ?tricktut=0 also drops them from the rotation).</summary>
        public static bool Allowed(int k, bool on) { return on || k < FirstIndex; }
    }

    /// <summary>The 3 micro-tutorial steps (Mamta Desai copy, W3-03 brief section 2). Title / touch / desktop are verbatim from the brief.</summary>
    public static class TrickTutCopy
    {
        public const int Steps = 3;
        static readonly string[] crumb = { "TRICKS · STEP 1 OF 3", "TRICKS · STEP 2 OF 3", "TRICKS · STEP 3 OF 3" };
        static readonly string[] title = { "TWO 20-SECOND PASSES", "SCORE THE REVERSE", "POP THE WAKE CREST" };
        static readonly string[] touch =
        {
            "Each trick scores once per round. Tap a surface spin to start your run.",
            "Trigger the opposite spin right after landing to bank the reverse for full points.",
            "Cut across the wake and tap a wake trick right at the crest for bigger scores.",
        };
        static readonly string[] keys =
        {
            "Each trick scores once per round. Press Q or E for a surface 180 to start your run.",
            "Press the opposite spin key right after landing to bank the reverse for full points.",
            "Cut across the wake and press 4 (Wake 360) or W (Backflip) right at the crest.",
        };
        public static string Crumb(int s) { return crumb[s]; }
        public static string Title(int s) { return title[s]; }
        public static string Body(int s, bool touchUi) { return touchUi ? touch[s] : keys[s]; }
    }

    /// <summary>Wake trick = a code whose chart row is a wake trick (W3TrickRules.Table wake column). Prefix rules, so no table and no allocation:
    /// W.. (WB WF WO WBB W5B W7B), TW.. (toe wake), BFL.. / FFL.. (wake flips), SL7F. Surface codes (S B F O BB TS TB TF TO TBB) are not wake.
    /// A reverse entry carries a leading R (SkiViewGame logs "R" + code with reverse = true).</summary>
    public static class TrickCodes
    {
        public static bool IsWake(string code, bool reverse)
        {
            if (code == null) return false;
            int i = reverse && code.Length > 0 && code[0] == 'R' ? 1 : 0, n = code.Length - i;
            if (n <= 0) return false;
            char c = code[i];
            if (c == 'W') return true;
            if (c == 'T') return n > 1 && code[i + 1] == 'W';
            if (c == 'B' || c == 'F') return n > 2 && code[i + 1] == 'F' && code[i + 2] == 'L';
            if (c == 'S') return n > 3 && code[i + 1] == 'L' && code[i + 2] == '7' && code[i + 3] == 'F';
            return false;
        }
    }

    public interface ITrickTutPrefs { int GetInt(string key, int def); void SetInt(string key, int v); void Save(); }

    /// <summary>One frame of game values. phase = (byte)SkiViewGame.TPhase (Off 0, Armed 1, Active 2, PassDone 3, Results 4). blocked = the legacy
    /// tutorial is up, or the run is a capture / deep link. dt is 0 while a menu is open.</summary>
    public struct TrickTutFrame { public bool trickMode; public byte phase; public int pass; public int logCount; public float dt; public bool blocked; }

    public sealed class TrickOnboarding
    {
        public const string PrefKey = "SkiView_TrickTutDone";
        public const float StepSeconds = 5f, MaxDt = 0.25f;
        public const byte PhaseArmed = 1, PhaseActive = 2;
        public const byte Off = 0, Idle = 1, Step1 = 2, Step2 = 3, Step3 = 4;

        public byte State { get; private set; }
        public int Version { get; private set; }   // +1 on every State change (the glue re-renders when it differs from its last copy)
        public int LogSeen { get; private set; }   // TrickLog entries [0, LogSeen) are consumed
        public bool Visible { get { return State >= Step1; } }
        public int Step { get { return State - Step1; } }   // 0..2 while Visible
        ITrickTutPrefs prefs; bool replay; float dwell; byte prevPhase;

        /// <summary>mode: TrickOnboardingFlag.Off / On / Replay. Reads the key once.</summary>
        public void Begin(ITrickTutPrefs p, int mode)
        {
            prefs = p; replay = mode == TrickOnboardingFlag.Replay; LogSeen = 0;
            bool done = !replay && p != null && p.GetInt(PrefKey, 0) != 0;
            Go(mode == TrickOnboardingFlag.Off || done ? Off : Idle);
        }

        void Go(byte s)
        {
            State = s; dwell = 0f; Version++;
            if (s == Step3 && !replay && prefs != null) { prefs.SetInt(PrefKey, 1); prefs.Save(); }
        }
        void Leave() { Go(State == Step3 ? Off : Idle); }

        public void Tick(in TrickTutFrame f)
        {
            if (State == Off) return;
            LogSeen = Visible && f.logCount >= LogSeen ? LogSeen : f.logCount;   // idle: skip old entries; showing: only a shrunk log moves it back
            if (!f.trickMode) { if (Visible) Leave(); return; }
            bool live = f.pass <= 1 && (f.phase == PhaseArmed || f.phase == PhaseActive);
            if (!live || f.blocked) { if (Visible) Leave(); return; }
            if (Visible && prevPhase == PhaseActive && f.phase == PhaseArmed) Leave();   // Pause > RESTART PASS on Pass 1
            prevPhase = f.phase;
            if (State == Idle) { Go(Step1); return; }
            if (f.phase != PhaseActive || State == Step3) return;
            float d = f.dt; d = !(d > 0f) ? 0f : d > MaxDt ? MaxDt : d;
            dwell += d;
            if (dwell >= StepSeconds) Go((byte)(State + 1));
        }

        /// <summary>One TrickLog entry (index = its position). Advances the step it satisfies; entries are ignored unless a step is showing.</summary>
        public void OnEntry(int index, string code, bool credited, bool reverse, int pass)
        {
            LogSeen = index + 1;
            if (!Visible || pass != 1) return;
            if (State == Step1) { if (credited && !reverse && !TrickCodes.IsWake(code, false)) Go(Step2); return; }
            if (State == Step2) { if (credited && reverse) Go(Step3); return; }
            if (TrickCodes.IsWake(code, reverse)) Go(Off);
        }
    }
}
#endif
