// SkiViewEvents: observe-only gameplay event surface (Sol, HUGE UPDATE events-v1, Dec 4 2026; events-v2 adds Abort, HandleRelease, Src Wave3
// and Takeoff pairing, Karthik 6:28 PM CT).
// Pure C# (no UnityEngine), so SkierSim still compiles headless. One fixed ring of plain-old-data events; no allocation after
// the static array, no locks, main thread only. Writers: SkierSim / SkiViewGame at existing state transitions only (see EVENTS-API.md).
// Writers never read anything back from here, so sim math, state, order and RNG are untouched. The autopilot's look-ahead copies
// (SkierSim.apShadow) never emit. Readers keep their own cursor; reading never changes the buffer.
namespace SkiView
{
    public enum SkiViewEventKind : byte
    {
        None = 0,
        Cut = 1,        // SkierSim lean sign flip (edge change). Side, Edge (+1 inbound cut / -1 outbound edge change), Value = |lean| after the step
        Fall = 2,       // SkierSim.Fall, first call only (sim.fallen false -> true). Value = 0
        Takeoff = 3,    // Jump: JPhase.Flight entered (Value = vertical launch speed m/s). Trick: LaunchWakePop from the surface (Value = up speed m/s)
        Land = 4,       // Jump: touchdown, before the land/crash decision (Value = impact m/s, downward +). Trick: air arc touchdown (Value = |vy| m/s)
        WakePop = 5,    // Sim: wake crossing (theta sign change, Value = crossOmega01). Trick: LaunchWakePop (Value = up speed m/s)
        BallPass = 6,   // SkierSim.CheckCourse: ball rounded (credited). Index = ball 0..5, Value = lastBallX (m outside the ball line)
        WallTouch = 7,  // RESERVED. No wall-touch / stumble transition exists in r10 (F5 stumble parked). Nothing emits it.
        CrestOpen = 8,  // W3CrestStep: trick crest window opens (0 -> open). Exists in r10 but has no caller there (see EVENTS-API.md)
        JumpCut = 9,    // Jump: double-wake cut starts (JumpCutT set from NaN). Rope-slap cue point
        Abort = 10,     // v2: closes an open Takeoff without a Land (mid-air reset). Src = the takeoff's source. Index 0 = reset site, 1 = a new
                        // Takeoff of the same source arrived while one was still open (safety close). Value = 0. Emitted only by AbortOpen / Emit(Takeoff)
        HandleRelease = 11   // v2 / E2 r2 (207 base): the handle really leaves the skier's hands. Index 1 = fall grip break (SkiViewGame.cs Fallen step where actionT
                             // crosses fallGripBreakT, Value = fallGripBreakT), 2 = jump crash (Jump.cs, at once), 0 = legacy b9.1a drop let-go (dropTurnaround false only).
                             // NEVER at the 207 turnaround: he settles holding the handle (Drop.cs :170, DropRopeHidden false).
    }

    /// <summary>v2: Wave3 = the Wave 3 crest-air trick system (SkiViewGame.Wave3Trick.cs), split from Trick so each airborne system pairs its own Takeoff.</summary>
    public enum SkiViewEventSrc : byte { Sim = 0, Jump = 1, Trick = 2, Game = 3, Wave3 = 4 }

    /// <summary>One event, 32 bytes, plain old data.</summary>
    public struct SkiViewEvent
    {
        public SkiViewEventKind Kind;
        public SkiViewEventSrc Src;
        /// <summary>+1 = skier leans to the skier's right, -1 = left (W1CutSideRule convention; SkierSim.lean +1 = LEFT is negated). 0 = n/a.</summary>
        public sbyte Side;
        /// <summary>Cut only: +1 inbound (new lean opposes theta = cutting in toward the wakes), -1 outbound edge change. Else 0.</summary>
        public sbyte Edge;
        /// <summary>SkierSim.ropeIndex at emission (0..8).</summary>
        public byte Rope;
        /// <summary>BallPass: ball 0..5. Else -1.</summary>
        public short Index;
        public float Value;
        /// <summary>SkiViewGame sim time (s) of the fixed step that emitted it (0 in a headless harness that never calls Tick).</summary>
        public float T;
        /// <summary>Fixed-step counter (SkiViewEvents.Tick calls).</summary>
        public int Step;
        /// <summary>Global emission sequence number, 0-based, strictly increasing.</summary>
        public int Seq;
    }

    public static class SkiViewEvents
    {
        public const int Capacity = 256;          // power of two; > 4 s of the busiest 60 Hz case
        const int Mask = Capacity - 1;
        static readonly SkiViewEvent[] ring = new SkiViewEvent[Capacity];
        static int seq;
        static int step;
        static float now;
        static int openTakeoff;   // v2: bit per SkiViewEventSrc with a Takeoff not yet closed by a Land or an Abort

        /// <summary>Total events emitted. A new reader starts its cursor here.</summary>
        public static int Head => seq;
        public static int StepIndex => step;
        public static float Now => now;

        /// <summary>SkiViewGame.FixedStep, once per fixed step, after simTime advances.</summary>
        public static void Tick(float simTime) { step++; now = simTime; }

        public static void Emit(SkiViewEventKind kind, SkiViewEventSrc src, int side, int edge, int rope, int index, float value)
        {
            int bit = 1 << (int)src;
            if (kind == SkiViewEventKind.Takeoff)
            {
                if ((openTakeoff & bit) != 0) Write(SkiViewEventKind.Abort, src, 0, 0, rope, 1, 0f);   // safety close: never two open Takeoffs per source
                openTakeoff |= bit;
            }
            else if (kind == SkiViewEventKind.Land) openTakeoff &= ~bit;
            Write(kind, src, side, edge, rope, index, value);
        }

        /// <summary>v2: a mid-air reset. If src has an open Takeoff, emit Abort (Index 0) and close it; otherwise nothing. Observe-only.</summary>
        public static void AbortOpen(SkiViewEventSrc src, int rope)
        {
            int bit = 1 << (int)src;
            if ((openTakeoff & bit) == 0) return;
            openTakeoff &= ~bit;
            Write(SkiViewEventKind.Abort, src, 0, 0, rope, 0, 0f);
        }

        /// <summary>v2: true while src has a Takeoff not yet closed by a Land or an Abort.</summary>
        public static bool TakeoffOpen(SkiViewEventSrc src) { return (openTakeoff & (1 << (int)src)) != 0; }

        static void Write(SkiViewEventKind kind, SkiViewEventSrc src, int side, int edge, int rope, int index, float value)
        {
            ref SkiViewEvent e = ref ring[seq & Mask];
            e.Kind = kind; e.Src = src; e.Side = (sbyte)side; e.Edge = (sbyte)edge; e.Rope = (byte)rope; e.Index = (short)index;
            e.Value = value; e.T = now; e.Step = step; e.Seq = seq;
            seq++;
        }

        /// <summary>Next event after the cursor, oldest first. If the reader fell more than Capacity behind, the cursor jumps to the oldest
        /// event still held and Dropped counts the skipped ones. Returns false when the cursor is at Head.</summary>
        public static bool TryRead(ref int cursor, out SkiViewEvent e, ref int dropped)
        {
            if (cursor < seq - Capacity) { dropped += seq - Capacity - cursor; cursor = seq - Capacity; }
            if (cursor >= seq) { e = default; return false; }
            e = ring[cursor & Mask]; cursor++; return true;
        }
        public static bool TryRead(ref int cursor, out SkiViewEvent e) { int d = 0; return TryRead(ref cursor, out e, ref d); }

        /// <summary>Tests and scene reload only. Clears the counters; readers must reset their cursors to Head.</summary>
        public static void Reset() { seq = 0; step = 0; now = 0f; openTakeoff = 0; System.Array.Clear(ring, 0, Capacity); }

        /// <summary>SkiViewEventSide from SkierSim.lean (+1 = LEFT): +1 = skier's right.</summary>
        public static int SideFromSimLean(float simLean) { return simLean > 0f ? -1 : (simLean < 0f ? 1 : 0); }
    }
}
