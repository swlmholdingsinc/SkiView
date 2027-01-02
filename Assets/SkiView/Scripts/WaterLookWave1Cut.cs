// Wave 1a r1 (Colin, Dec 3 2026) — cut-reactive foam and spray.
// Additive extension. Execution order 10006, after WaterLookWave1 (10003), BoatRoosterWave1 (10004)
// and BoatLookWave1 (10005). Does not edit SkierSim, BoatPath, Kelvin, SkiViewGame or any
// existing emission rate. Does not write _SVW1On/_SVW1Tier/_SVW1DualCrest/_SVW1PropWash/_SVW1FoamGlint,
// _WakeAmp, _WakeLambda, _WakePts or boatSpray/boatSheet rates.
//
// SOL TIMING RETUNE (Dec 4 2026, 1A spec section 5): cut Start / Apex / End and the End fade sit on the SkiSpray #125 turn-wall clock.
// Start = SkiSpray.WallStart125Evt, Apex = WallPeak125Evt, End = WallEnd125Evt (published, 4a; fired from SkiSpray.WallStart125 / WallPeak125 /
// WallStop125 indexed by sim.ropeIndex). End fade = that rope's wall release (WallStop125 - WallPeak125, same 0.02 s floor as SkiSpray).
// No Wall*125 value is copied: edit the arrays and the cut clock follows. W1CutWallClock.Enabled = false restores Colin's r1 predicate and 0.25 s fade.
//
// SOL r1v2 (Dec 4 2026, Justin SOL-1A-CODE-REVIEW A3/A4): (1) EDGE GATE: a wall Start/Apex is held until the skier is on the turn edge
// (W1CutEdgeGate: LeanDeg sign == sign(sim.theta), the TURNWALL-C turn side, and SprayEdge >= 0.25, r1's edgeC zero point); an End only
// fires for a ball whose Start or Apex fired. No burst before the edge change. (2) SIDE: one convention (W1CutSideRule): Side +1 = lean to
// the skier's right; the spray goes OUT = away from the lean (-Side * skier.right), the #125 wall's away = -leanH (SkiViewGame.cs:1015)
// and spec line 54. The sim.lean fallback is negated (SkierSim.cs:220 steer/lean +1 = LEFT). SKIVIEW_W1CUT unset/0: nothing here runs.
//
// Env SKIVIEW_W1CUT: unset or "0"/"off" => off. Off path creates nothing and writes no globals
// (byte-identical to the current Wave 1 look). "1" or "on" => drive the private foam/spray pair
// from IW1CutSource and log [SkiView] w1cut.
//
// Material rule (mistfix): never leave AddComponent<ParticleSystem>() on the built-in default
// particle shader (magenta under URP). Clone a built SkiView/SprayParticle material, else
// Shader.Find if isSupported, else disable the renderer and emission (fail closed).
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    public enum W1CutPhase : byte { None = 0, Start = 1, Apex = 2, End = 3, Fall = 4 }

    public struct W1CutSample
    {
        public int Frame;          // Time.frameCount
        public float Time;         // Time.unscaledTime, seconds
        public W1CutPhase Phase;   // event this frame, else None
        public int Side;           // -1 left, +1 right, 0 unknown (sign of LeanDeg / sim.lean)
        public float Edge01;       // 0..1, SkiViewGame.SprayEdge (roll / 55 deg, uncompressed)
        public float EdgeDeg;      // deg, SkiViewGame.LeanDeg
        public float SpeedMs;      // m/s, SkiViewGame.SkierSpeed
        public float Load01;       // 0..1, SkierSim.Stretch01 (instantaneous stretch; see hook contract)
        public float Omega01;      // 0..1, |sim.omega| / maxOmega
        public bool Fallen;
    }

    /// <summary>Read-only cut source. The stub reads published Game/Sim fields only.
    /// Diego replaces it by setting W1CutHooks.Source when official events land. No SkierSim edit.</summary>
    public interface IW1CutSource
    {
        bool TrySample(SkiViewGame game, out W1CutSample sample);
    }

    /// <summary>SOL TIMING: reads the #125 turn-wall per-rope arrays by the same index SkiViewGame passes to DriveTurnWall125
    /// (sim.ropeIndex, SkiViewGame.cs L1023) and the same clamp and 0.02 s gaps as SkiSpray.DriveTurnWall125 (SkiSpray.cs L710 / L741).
    /// Values are read live, never copied. Shared by r1 and r2 so their constants cannot diverge.</summary>
    public static class W1CutWallClock
    {
        /// <summary>true = cut Start/Apex/End and End fade follow the wall clock; false = Colin r1 predicate (theta 0.15, lean 0.88, omega 0.72, 0.45 s cooldown) and 0.25 s fade.</summary>
        /// <summary>SOL r1v2 (Justin ruling 3): runtime, not const. Reads SKIVIEW_W1CUT once (first access) and caches it; "1"/"on" = on,
        /// unset/"0"/anything else = off. Unsetting the flag is the rollback, no recompile. The only flag read in the pack:
        /// WaterLookWave1Cut.Parse() (and SkiAudio via it) uses this same cached value. No per-frame allocation (string work happens once).</summary>
        public static bool Enabled { get { if (!flagRead) ReadFlag(); return flagOn; } }
        static bool flagRead, flagOn;
        static void ReadFlag()
        {
            flagRead = true;
            int r12 = SkiR12Defaults.Resolve(SkiR12Defaults.W1CUT);   // SOL r12-defaults: -1 = SKIVIEW_R12DEFAULTS=0, legacy read below
            if (r12 >= 0) { flagOn = r12 != 0; return; }
            string env = System.Environment.GetEnvironmentVariable("SKIVIEW_W1CUT");
            flagOn = env == "1" || (env != null && env.ToLowerInvariant() == "on");
        }
        /// <summary>Test / editor domain-reload only: forget the cached read so the next access re-reads the environment.</summary>
        public static void ResetFlagCache() { flagRead = false; SkiR12Defaults.Reread(); }
        /// <summary>Justin ruling 2 (Q3): foam-only tail past the wall release, per rope: max(FoamTailMul x release, FoamTailMinS). UNTUNED, needs a render.</summary>
        public const float FoamTailMul = 2f, FoamTailMinS = 0.8f;   // SOL r1v3: floor 0.5 -> 0.8 s, sourced (FOAM-TAIL-TUNING-PROPOSAL.md); 2x stays an unverified assumption
        public static float FoamTailS(int rope) { return Mathf.Max(FoamTailMul * ReleaseS(rope), FoamTailMinS); }
        public const float LegacyEndFadeS = 0.25f;   // r1 original EndFadeS; used only when Enabled is false or the arrays are missing
        const float MinGapS = 0.02f;                 // SkiSpray.cs L741: tp >= t0 + 0.02, t1 >= tp + 0.02

        static float At(float[] a, int rope)
        {
            if (a == null || a.Length == 0) return float.NaN;
            int i = rope < 0 ? 0 : (rope >= a.Length ? a.Length - 1 : rope);   // SkiSpray.RopeLerp125
            return a[i];
        }
        public static int Rope(SkiViewGame g) { return g != null && g.sim != null ? g.sim.ropeIndex : 0; }
        /// <summary>Seconds after the ball (rig.ballTau = 0, negative = before).</summary>
        public static float StartS(int rope) { return At(SkiSpray.WallStart125, rope); }
        public static float PeakS(int rope)
        {
            float t0 = StartS(rope), tp = At(SkiSpray.WallPeak125, rope);
            return float.IsNaN(t0) || float.IsNaN(tp) ? float.NaN : Mathf.Max(t0 + MinGapS, tp);
        }
        public static float EndS(int rope)
        {
            float tp = PeakS(rope), t1 = At(SkiSpray.WallStop125, rope);
            return float.IsNaN(tp) || float.IsNaN(t1) ? float.NaN : Mathf.Max(tp + MinGapS, t1);
        }
        /// <summary>Wall release = the time the wall envelope falls from its peak to 0 (SkiSpray.cs L742 second branch).</summary>
        public static float ReleaseS(int rope)
        {
            float tp = PeakS(rope), t1 = EndS(rope);
            return float.IsNaN(tp) || float.IsNaN(t1) ? LegacyEndFadeS : t1 - tp;
        }
    }

    /// <summary>End fade shared by r1 and r2. 1 on the End frame, then 1 - SmoothStep over the wall release of the rope in play,
    /// the same falling shape as SkiSpray.cs L742 (1 - SmoothStep). Legacy mode: linear over 0.25 s (r1 original). No allocation.</summary>
    public struct W1CutEndFade
    {
        public float Fade;
        /// <summary>SOL r1v2: true = foam fade, length W1CutWallClock.FoamTailS (foam lingers past the spray, spec section 3).</summary>
        public bool Foam;
        float age, relS;
        public void Step(bool endFrame, SkiViewGame game, float dt)
        {
            if (endFrame)
            {
                relS = W1CutWallClock.Enabled ? (Foam ? W1CutWallClock.FoamTailS(W1CutWallClock.Rope(game)) : W1CutWallClock.ReleaseS(W1CutWallClock.Rope(game))) : W1CutWallClock.LegacyEndFadeS;
                age = 0f; Fade = 1f;
            }
            else if (Fade > 0f)
            {
                age += dt;
                float x = relS > 1e-4f ? age / relS : 1f;
                Fade = x >= 1f ? 0f : (W1CutWallClock.Enabled ? 1f - Mathf.SmoothStep(0f, 1f, x) : 1f - x);
            }
        }
    }

    /// <summary>SOL r1v2 edge gate. Open when the visual lean is on the TURN edge for the ball the skier is on (LeanDeg sign == sign(sim.theta);
    /// SkierSim.Lateral = -R sin(theta) (SkierSim.cs:208), so this is SkiViewGame TURNWALL-C preSide = -sign(Lateral), SkiViewGame.cs:924) and the
    /// ski is on edge (SprayEdge >= EdgeMin01 = 0.25, the zero point of r1's edgeC smoothstep). Existing published state only; no 4b event.</summary>
    public static class W1CutEdgeGate
    {
        /// <summary>true = r3 gate; false = Sol r1 behaviour (every wall event passes on its own frame).</summary>
        public static bool Enabled = true;
        public const float EdgeMin01 = 0.25f;
        public static bool Open(float leanDeg, float edge01, float theta)
        {
            return leanDeg * theta > 0f && edge01 >= EdgeMin01;
        }
        public static bool Open(SkiViewGame g)
        {
            return g != null && g.sim != null && Open(g.LeanDeg, g.SprayEdge, g.sim.theta);
        }
    }

    /// <summary>SOL r1v2 side convention, stated once: Side = +1 when the skier leans to the skier's right (SkiViewGame.LeanDeg > 0, SkiViewGame.cs:57),
    /// -1 to the left. SkierSim.lean is +1 = LEFT (SkierSim.cs:220-231), so the fallback is negated. OutSign = -Side: the cut spray goes out on the
    /// away-from-lean side, the same as the #125 wall (away = -leanH, SkiViewGame.cs:1014-1015) and spec line 54. Foam sits 0.05 m on the lean side.</summary>
    public static class W1CutSideRule
    {
        public static int FromLean(float leanDeg, float simLean, bool hasSim)
        {
            int side = leanDeg > 0.5f ? 1 : (leanDeg < -0.5f ? -1 : 0);
            if (side == 0 && hasSim) side = simLean > 0.02f ? -1 : (simLean < -0.02f ? 1 : 0);
            return side;
        }
        /// <summary>Multiplier on skier.right for the OUT (spray) direction. Side 0 keeps r1's default branch (Side >= 0) and mirrors it.</summary>
        public static float OutSign(int side) { return side >= 0 ? -1f : 1f; }
    }

    /// <summary>SOL r1v5 (HUGE UPDATE events-v1): with the flag on, the cut Start comes from the real SkierSim edge change
    /// (SkiViewEvents Cut, Edge = +1 inbound, Src Sim) instead of SkiSpray's WallStart125, and the Fall phase comes from the SkiViewEvents Fall
    /// event (SkierSim.Fall, once per fall). Apex and End stay on SkiSpray's #125 WallPeak / WallEnd events: r10 has no sim apex or
    /// edge-release transition (EVENTS-API.md). The edge gate and the side rule are unchanged. false = r1v4 behaviour (test switch).</summary>
    public static class W1CutEventDrive
    {
        public static bool Enabled = true;
    }

    public static class W1CutHooks
    {
        public static IW1CutSource Source;
        public static IW1CutSource Resolve() { return Source ?? (Source = new W1CutSourceStub()); }
    }

    /// <summary>Default source. Derives Start/Apex/End/Fall from fields already public on
    /// SkiViewGame / SkierSim (same cuttingIn / max-edge predicates as SkiCarveInput.TickDiegeticBeats).
    /// Does not invent sim fields. Official events are a Diego ask (see 1A-WAVE1-WATER-SPEC.md).</summary>
    public sealed class W1CutSourceStub : IW1CutSource
    {
        bool wasCutting, wasFallen, apexArmed = true;
        float apexCool;

        // SOL TIMING: wall-clock events (SkiSpray #125, published 4a). Fixed 8-slot FIFO, no allocation. One phase per sample;
        // a second event in the same frame (Start+Peak after a long frame, End of ball n + Start of ball n+1) is delivered next frame, in order.
        SkiSpray hooked;
        readonly System.Action<int, float, float> onStart, onPeak, onEnd;
        readonly byte[] fifo = new byte[8];
        int fifoHead, fifoCount;
        // SOL r1v2 edge gate state for the ball in play (no allocation)
        bool startPend, apexPend, firedBall;
        // SOL r1v5: SkiViewEvents reader (own cursor; no allocation)
        int evCursor = -1;
        public int EvDropped;
        /// <summary>One wall event in (or None), at most one phase out. Start/Apex wait for the gate; if the Apex is already due when the gate
        /// opens, only the Apex fires (no Start+Apex double flash). End fires only if this ball's Start or Apex fired, and clears the ball.</summary>
        W1CutPhase Gate(W1CutPhase ev, bool open)
        {
            if (ev == W1CutPhase.Start) { startPend = true; if (!W1CutEventDrive.Enabled) { apexPend = false; firedBall = false; } }   // r1v5: a Cut never cancels this ball's pending Apex; End clears the ball
            else if (ev == W1CutPhase.Apex) apexPend = true;
            else if (ev == W1CutPhase.End)
            {
                bool fired = firedBall; startPend = apexPend = firedBall = false;
                return fired || !W1CutEdgeGate.Enabled ? W1CutPhase.End : W1CutPhase.None;   // gate off = Sol r1 (every End passes)
            }
            if (!open) return W1CutPhase.None;
            if (apexPend) { apexPend = startPend = false; firedBall = true; return W1CutPhase.Apex; }
            if (startPend) { startPend = false; firedBall = true; return W1CutPhase.Start; }
            return W1CutPhase.None;
        }
        public W1CutSourceStub()
        {
            onStart = OnWallStart; onPeak = OnWallPeak; onEnd = OnWallEnd;
        }
        void OnWallStart(int ball, float amp, float h) { if (!W1CutEventDrive.Enabled) Push((byte)W1CutPhase.Start); }   // r1v5: Start = real Cut event
        /// <summary>r1v5: drain SkiViewEvents since the last call. Inbound sim Cut -> Start into the same FIFO; returns true if a Fall event arrived.
        /// r1v5.1 (events-v2): an Abort (mid-air reset) clears the FIFO and the gate state for the ball in play, like a fall but with no Fall phase.</summary>
        bool DrainEvents()
        {
            if (evCursor < 0) evCursor = SkiViewEvents.Head;
            bool fell = false; SkiViewEvent e;
            while (SkiViewEvents.TryRead(ref evCursor, out e, ref EvDropped))
            {
                if (e.Kind == SkiViewEventKind.Cut && e.Src == SkiViewEventSrc.Sim && e.Edge > 0) Push((byte)W1CutPhase.Start);
                else if (e.Kind == SkiViewEventKind.Fall) fell = true;
                else if (e.Kind == SkiViewEventKind.Abort) { fifoHead = 0; fifoCount = 0; startPend = apexPend = firedBall = false; }   // r1v5.1: mid-air reset, drop this ball's pending phases (no phase fires)
            }
            return fell;
        }
        void OnWallPeak(int ball, float amp, float h) { Push((byte)W1CutPhase.Apex); }
        void OnWallEnd(int ball, float amp, float h) { Push((byte)W1CutPhase.End); }
        void Push(byte p)
        {
            if (fifoCount == fifo.Length) { fifoHead = (fifoHead + 1) & 7; fifoCount--; }   // overflow: drop the oldest
            fifo[(fifoHead + fifoCount) & 7] = p; fifoCount++;
        }
        W1CutPhase Pop()
        {
            if (fifoCount == 0) return W1CutPhase.None;
            var p = (W1CutPhase)fifo[fifoHead]; fifoHead = (fifoHead + 1) & 7; fifoCount--; return p;
        }
        void Hook(SkiSpray sp)
        {
            if (sp == hooked) return;
            if (hooked != null) { hooked.WallStart125Evt -= onStart; hooked.WallPeak125Evt -= onPeak; hooked.WallEnd125Evt -= onEnd; }
            hooked = sp; fifoHead = 0; fifoCount = 0; startPend = apexPend = firedBall = false; evCursor = -1;   // r1v5: a new wall starts reading at Head
            if (sp != null) { sp.WallStart125Evt += onStart; sp.WallPeak125Evt += onPeak; sp.WallEnd125Evt += onEnd; }
        }

        public bool TrySample(SkiViewGame game, out W1CutSample s)
        {
            s = default;
            if (game == null) return false;
            var sim = game.sim;
            s.Frame = Time.frameCount;
            s.Time = Time.unscaledTime;
            s.Edge01 = game.SprayEdge;
            s.EdgeDeg = game.LeanDeg;
            s.SpeedMs = game.SkierSpeed;
            s.Load01 = sim != null ? sim.Stretch01 : 0f;
            s.Fallen = game.mode == SkiViewGame.Mode.Fallen || (sim != null && sim.fallen);
            s.Side = W1CutSideRule.FromLean(s.EdgeDeg, sim != null ? sim.lean : 0f, sim != null);   // SOL r1v2: sim.lean +1 = left, negated
            float maxO = (sim != null && sim.maxOmega > 0.1f) ? sim.maxOmega : 2.45f;
            s.Omega01 = sim != null ? Mathf.Clamp01(Mathf.Abs(sim.omega) / maxO) : 0f;

            W1CutPhase phase = W1CutPhase.None;
            var wallSpray = W1CutWallClock.Enabled ? game.Spray125 : null;
            if (wallSpray != null)
            {
                // SOL TIMING: Start / Apex / End are the #125 wall events (one per ball per stage). Fall wins and clears the queue
                // (the wall's own End on a fall is not a cut End, same as the legacy "!s.Fallen" rule).
                Hook(wallSpray);
                bool evFall = W1CutEventDrive.Enabled && DrainEvents();   // r1v5
                if (s.Fallen || evFall) { fifoHead = 0; fifoCount = 0; startPend = apexPend = firedBall = false; if (W1CutEventDrive.Enabled ? evFall : !wasFallen) phase = W1CutPhase.Fall; }
                else phase = Gate(Pop(), !W1CutEdgeGate.Enabled || W1CutEdgeGate.Open(game));
                wasCutting = false; apexArmed = true; apexCool = 0f;
            }
            else
            {
                Hook(null);
                // Legacy r1 predicate. Same as SkiCarveInput.TickDiegeticBeats (lean * theta < 0, |theta| > 0.15), Pass only.
                bool cutting = false;
                float absLean = 0f;
                if (game.mode == SkiViewGame.Mode.Pass && sim != null)
                {
                    absLean = Mathf.Abs(sim.lean);
                    cutting = Mathf.Abs(sim.theta) > 0.15f && (sim.lean * sim.theta < 0f);
                }

                float dt = Time.deltaTime;
                if (apexCool > 0f) apexCool = Mathf.Max(0f, apexCool - dt);
                if (!cutting) apexArmed = true;

                if (s.Fallen && !wasFallen) phase = W1CutPhase.Fall;
                else if (cutting && !wasCutting) phase = W1CutPhase.Start;
                else if (cutting && apexArmed && apexCool <= 0f && absLean >= 0.88f && s.Omega01 >= 0.72f)
                {
                    phase = W1CutPhase.Apex;
                    apexArmed = false;
                    apexCool = 0.45f;
                }
                else if (!cutting && wasCutting && !s.Fallen) phase = W1CutPhase.End;
                wasCutting = cutting;
            }

            s.Phase = phase;
            wasFallen = s.Fallen;
            return true;
        }
    }

    [DefaultExecutionOrder(10006)]
    public sealed class WaterLookWave1Cut : MonoBehaviour
    {
        public static bool Parsed;
        public static bool Enabled;

        SkiViewGame game;
        ParticleSystem cutSpray, cutFoam;
        string matSrc = "none";
        bool auditedApexArt1;
        bool loggedParse, loggedOn;
        int lastBurstFrame = -999;
        W1CutPhase lastBurstPhase;
        W1CutEndFade foamFade = new W1CutEndFade { Foam = true };   // SOL r1v2: foam tail (FoamTailS), spray keeps the wall release
        W1CutEndFade endFade; // 1 at End, then 1 - SmoothStep over the rope wall release (W1CutWallClock.ReleaseS)

        // EndFadeS 0.25 -> W1CutWallClock.ReleaseS(rope) (WallStop125 - WallPeak125 by sim.ropeIndex); legacy 0.25 kept as W1CutWallClock.LegacyEndFadeS
        const float RateSpray = 120f;
        const float RateFoam = 80f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Parse();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            if (Enabled) Attach();
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (Enabled) Attach(); }

        public static void Parse()
        {
            if (Parsed) return; Parsed = true;
            Enabled = W1CutWallClock.Enabled;   // SOL r1v2: one cached read of SKIVIEW_W1CUT (W1CutWallClock), no second source
            Debug.Log($"[SkiView] w1cut master={(Enabled ? 1 : 0)} (SKIVIEW_W1CUT unset/0 = off, byte-identical; =1 drives cut foam/spray)");
        }

        public static WaterLookWave1Cut Attach()
        {
            // Reuse WaterLookWave1.Attach() so this file does not add a new FindFirstObjectByType call.
            var w1 = WaterLookWave1.Attach();
            if (w1 == null) return null;
            var c = w1.GetComponent<WaterLookWave1Cut>();
            if (c == null) c = w1.gameObject.AddComponent<WaterLookWave1Cut>();
            c.hideFlags = HideFlags.DontSave;
            c.game = w1.GetComponent<SkiViewGame>();
            return c;
        }

        public static bool DiagLog = false;
        void LateUpdate()
        {
            if (!Enabled) return;   // off: no systems, no globals, no work
            if (game == null)
            {
                var w1 = WaterLookWave1.Attach();
                if (w1 == null) return;
                game = w1.GetComponent<SkiViewGame>();
                if (game == null) return;
            }
            W1CutSample s;
            if (!W1CutHooks.Resolve().TrySample(game, out s)) return;

            endFade.Step(s.Phase == W1CutPhase.End, game, Time.deltaTime);
            foamFade.Step(s.Phase == W1CutPhase.End, game, Time.deltaTime);

            if (s.Phase != W1CutPhase.None)
            {
                if (DiagLog) Debug.Log($"[SkiView] w1cut phase={s.Phase} side={s.Side} edge={s.Edge01:0.00} deg={s.EdgeDeg:0.0} speed={s.SpeedMs:0.00} load={s.Load01:0.00} omega={s.Omega01:0.00} frame={s.Frame}");
                loggedOn = true;
            }

            // Fall: Game.WaterFx already emits crash sheet/drops/mist. Do not double it.
            if (s.Fallen)
            {
                SetRates(0f, 0f);
                return;
            }

            EnsureSystems();
            if (cutSpray == null && cutFoam == null) return;

            Place(s);
            float edgeC = Smooth01(s.Edge01, 0.25f, 0.85f);
            float speedC = Mathf.Clamp01((s.SpeedMs - 4f) / 10f);
            speedC *= Mathf.Clamp(s.SpeedMs > 0.5f ? (s.SpeedMs / 15.2f) * (s.SpeedMs / 15.2f) : 0f, 0.8f, 1.3f);
            float loadC = 0.65f + 0.35f * Mathf.Clamp01(s.Load01);
            float phaseMul = 0.20f * edgeC;
            if (s.Phase == W1CutPhase.Start) phaseMul = 0.70f;
            else if (s.Phase == W1CutPhase.Apex) phaseMul = 1.00f;
            else if (endFade.Fade > 0f) phaseMul = Mathf.Max(phaseMul, 0.35f * endFade.Fade);
            float q = QScale();
            float drive = edgeC * speedC * loadC * phaseMul * q;
            float foamMul = phaseMul;
            if (s.Phase != W1CutPhase.Start && s.Phase != W1CutPhase.Apex && foamFade.Fade > 0f) foamMul = Mathf.Max(0.20f * edgeC, 0.35f * foamFade.Fade);
            float foamDrive = edgeC * speedC * loadC * foamMul * q;
            SetRates(RateSpray * drive, RateFoam * foamDrive);

            // Pass test (c): visible foam/spray within 2 frames of a logged cut. Emit a burst on the event frame.
            if (s.Phase == W1CutPhase.Start || s.Phase == W1CutPhase.Apex || s.Phase == W1CutPhase.End)
            {
                if (s.Frame != lastBurstFrame || s.Phase != lastBurstPhase)
                {
                    if (s.Phase == W1CutPhase.Apex && !auditedApexArt1) { auditedApexArt1 = true; SprayTexGuard.Audit("w1cut-first-apex"); }   // ART-1 audit (-spraytexaudit only)
                    Burst(cutSpray, s.Phase == W1CutPhase.Apex ? 16 : 10);
                    Burst(cutFoam, s.Phase == W1CutPhase.End ? 14 : 8);
                    lastBurstFrame = s.Frame;
                    lastBurstPhase = s.Phase;
                }
            }

            if (!loggedOn && !loggedParse)
            {
                loggedParse = true;
                Debug.Log($"[SkiView] w1cut listening quality={SkiViewQuality.Current} sprayMat={matSrc}");
            }
        }

        static float QScale()
        {
            // SOL v4 (QScale fix, Colin report 5:20 PM CT): single application. SkiViewQuality.Spray IS the Low 0.40 / Med 0.70 / High 1 table
            // (SPRAY_RATE, fold-in SkiViewQuality.cs:20, :65; spec section 3 line 44). r1v3/r2v3 multiplied the same table in twice (Med 0.49, Low 0.16).
            return SkiViewQuality.Spray;
        }

        static float Smooth01(float x, float a, float b)
        {
            if (b <= a) return x >= b ? 1f : 0f;
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        void Place(W1CutSample s)
        {
            if (game.skier == null) return;
            Vector3 p = game.skier.position; p.y = 0.05f;
            Vector3 away = game.skier.right * W1CutSideRule.OutSign(s.Side); away.y = 0f;   // SOL r1v2: OUT = away from the lean (#125, spec line 54)
            if (away.sqrMagnitude < 1e-4f) away = Vector3.right;
            away.Normalize();
            Quaternion rot = Quaternion.LookRotation(away, Vector3.up);
            if (cutSpray != null) cutSpray.transform.SetPositionAndRotation(p + away * 0.15f, rot);
            if (cutFoam != null) cutFoam.transform.SetPositionAndRotation(p - away * 0.05f, rot);
        }

        void SetRates(float spray, float foam)
        {
            if (cutSpray != null) { var e = cutSpray.emission; e.rateOverTime = spray; }
            if (cutFoam != null) { var e = cutFoam.emission; e.rateOverTime = foam; }
        }

        static void Burst(ParticleSystem ps, int n)
        {
            if (ps == null || n <= 0) return;
            ps.Emit(n);
        }

        void EnsureSystems()
        {
            if (cutSpray != null) return;
            var mat = SprayTexGuard.Guarded(CutMaterial(), "w1cut", true);   // ART-1 rev2: unbound / white / no-alpha _BaseMap -> 1x1 transparent (logged); never a visible fallback
            cutSpray = MakePS("WaterLookWave1Cut_Spray", 0.25f, 0.55f, 1.2f, 3.4f, 0.05f, 0.14f, 160, 110, 60, new Color(0.88f, 0.92f, 0.95f, 0.55f), mat);
            cutFoam  = MakePS("WaterLookWave1Cut_Foam",  0.45f, 0.90f, 0.3f, 1.0f, 0.08f, 0.22f, 120, 80, 48, new Color(0.95f, 0.97f, 0.98f, 0.70f), mat);
        }

        ParticleSystem MakePS(string name, float life0, float life1, float spd0, float spd1, float sz0, float sz1,
            int capH, int capM, int capL, Color col, Material mat)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            var ps = go.AddComponent<ParticleSystem>();
            SkiSpray.RegisterSpraySystem(ps);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life0, life1);
            main.startSpeed = new ParticleSystem.MinMaxCurve(spd0, spd1);
            main.startSize = new ParticleSystem.MinMaxCurve(sz0, sz1);
            main.startColor = col;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var q = SkiViewQuality.Current;
            main.maxParticles = q == SkiViewQuality.Preset.Low ? capL : q == SkiViewQuality.Preset.Med ? capM : capH;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 22f;
            sh.radius = 0.35f;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            W1CutSoftLife.Apply(ps, name.EndsWith("Foam") ? 0.90f : 0.92f, name.EndsWith("Foam") ? 1.10f : 1.08f);   // ART-1 rev2: soft-life default ON every tier (kill: -w1cutsoft 0); size near 1 so volume stays
            if (mat != null) r.sharedMaterial = mat;
            else
            {
                r.enabled = false;
                em.enabled = false;
                Debug.LogWarning("[SkiView] w1cut mistfix: no SkiView/SprayParticle material available -> cut foam/spray OFF (no magenta)");
            }
            return ps;
        }

        Material CutMaterial()
        {
            Material src = null;
            ParticleSystem[] listed = {
                game != null ? game.boatSpray : null,
                game != null ? game.boatSheet : null
            };
            for (int i = 0; i < listed.Length; i++)
            {
                if (listed[i] == null) continue;
                var pr = listed[i].GetComponent<ParticleSystemRenderer>();
                var sm = pr != null ? pr.sharedMaterial : null;
                if (sm != null && sm.shader != null && sm.shader.name == "SkiView/SprayParticle" && sm.shader.isSupported)
                {
                    src = sm; matSrc = "boatSpray-material"; break;
                }
            }
            if (src != null) return new Material(src) { name = "WaterLookWave1Cut_Mat", hideFlags = HideFlags.HideAndDontSave };
            var sh = Shader.Find("SkiView/SprayParticle");
            if (sh != null && sh.isSupported)
            {
                matSrc = "Shader.Find";
                return new Material(sh) { name = "WaterLookWave1Cut_Mat", hideFlags = HideFlags.HideAndDontSave };
            }
            matSrc = "none";
            return null;
        }

        void OnDisable()
        {
            SetRates(0f, 0f);
        }
    }
}
