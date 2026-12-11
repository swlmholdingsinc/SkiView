// Wave 1a r2 (Colin, Dec 4 2026) - cut foam lace driver for SkiView/Water.
// r3.2 PROPOSAL (Colin, Dec 4 2026 ~5:35 PM CT) on Sol r2v4.1 a0dbc55e (+ r1v4 db595b87; fallback r1v3 a98d13cb). NOT in the
// apply order. File-only; no live, no player. Karthik 5:20 PM rulings on r3 + Justin COLIN-R2-LOOK-RISK-RULINGS.md 423e0524.
// Sol-owned and taken from r2v4 AS WRITTEN (= r2v3 + Sol's QScale fix), not changed: QScale, foam tail (endFade Foam=true), side sign (W1CutSideRule), FALL DECAY of the
// emission (W1CutLaceFall). r3.2 = r3.1 + Karthik 5:33 PM CT: KEEP THE HOLD THAT WAS ALREADY RUNNING (deposited foam ages from when
// it was laid; StepFallen does not restart the hold). TrailHoldS 1.6 s / TrailDecayS 0.6 s, not shortened by a fall. New emission (z)
// = Sol's W1CutLaceFall only. ONE global: trail in _SVW1CutPos.w (W1CutPack). No _SVW1CutTrail. See proposals/r3.2/SPEC-DELTA.md.
// Additive to r1 (WaterLookWave1Cut, exec 10006). Does NOT edit r1. Publishes ONE shader global:
//
//     float4 _SVW1CutPos   x,y = world X,Z of the cut foam (r1 cutFoam position: skier - away*0.05)
//                          z   = foam drive 0..1 (r1 spec section 3 drive, End fade included); 0 = off
//                          w   = side -1 / 0 / +1 (sign of LeanDeg, else sim.lean)
//                          r3.1 PROPOSAL: w = sideSign * (1 + trail), sideSign = Side >= 0 ? +1 : -1 (Sol OutSign(0) branch), trail 0..1.
//                          Zero writes stay (0,0,0,0) => trail 0. Shader: sideSign = w >= 0 ? 1 : -1, trail = saturate(|w| - 1).
//
// Drive (identical to r1 / spec section 3): edgeC = smoothstep(0.25,0.85,SprayEdge);
// speedC = saturate((v-4)/10) * clamp((v/15.2)^2, 0.8, 1.3); loadC = 0.65 + 0.35*Stretch01;
// phaseMul matches r1 / spec section 3 exactly: Start 0.70 and Apex 1.00 that event frame only;
// continuous 0.20*edgeC; End 0.35 fading over the rope's wall release (W1CutWallClock.ReleaseS, was 0.25 s); Fall: Sol r2v3 W1CutLaceFall decay.
// r3 PROPOSAL amendment: the LACE Start/Apex value is peak-held (FlashHoldS then FlashDecayS); r1 particles keep one-frame Start/Apex.
// SOL TIMING (Dec 4 2026): requires the retuned r1 (W1CutWallClock, W1CutEndFade). Start/Apex/End come from the same r1 source, so they sit on the SkiSpray #125 wall clock.
// q = SkiViewQuality.Spray (= Low 0.40 / Med 0.70 / High 1, applied once; SOL v4).   z = saturate(edgeC*speedC*loadC*phaseMul*q).
//
// Off path: env SKIVIEW_W1CUT unset / 0 / off (WaterLookWave1Cut.Enabled false) => this file creates nothing,
// attaches nothing and calls NO Shader.SetGlobal*. On: one SetGlobalVector per frame; fallen, no sample,
// no skier or drive 0 write zeros so a previous frame cannot stick (SOL r2v3: a FALL no longer zero-writes; the lace decays in place, see W1CutLaceFall); OnDisable writes zeros once (only if it ever wrote).
//
// Not written here: _SVW1On/_SVW1Tier/_SVW1DualCrest/_SVW1PropWash/_SVW1FoamGlint, _WakeAmp, _WakeLambda,
// _WakePts, _SkiPts, _SVSplash, any SkiSpray / boatSpray / boatSheet rate.
//
// Execution order 10006, same as r1. There is no integer between r1 (10006) and 1B weather (10007),
// so this is not placed after weather. Same order as r1, plus the per-frame cache, keeps 1a before weather
// and makes r1/r2 sample order safe either way. Reads only; writes only _SVW1CutPos.
//
// Double-sampling guard: the default W1CutSourceStub is stateful (wasCutting / apexCool). If r1 and r2 both called
// it in one frame, the second call would miss the Start/End edge. r2 therefore wraps W1CutHooks.Source in a
// per-frame cache (W1CutFrameCache) at Boot when Enabled, and again at Attach / LateUpdate. r1 keeps calling W1CutHooks.Resolve().TrySample
// unchanged and gets the same sample r2 reads. A later official Source is re-wrapped automatically.
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>Per-frame cache around any IW1CutSource, so r1 and r2 read the same sample (one underlying TrySample per frame).</summary>
    public sealed class W1CutFrameCache : IW1CutSource
    {
        public readonly IW1CutSource Inner;
        int frame = -1; bool ok; W1CutSample cached; SkiViewGame cachedGame;
        public W1CutFrameCache(IW1CutSource inner) { Inner = inner; }
        public bool TrySample(SkiViewGame game, out W1CutSample sample)
        {
            int f = Time.frameCount;
            if (f != frame || !ReferenceEquals(game, cachedGame))
            {
                ok = Inner.TrySample(game, out cached);
                frame = f; cachedGame = game;
            }
            sample = cached;
            return ok;
        }
    }

    /// <summary>SOL r2v3 (Justin Q4, COLIN-R2-LOOK-RISK-RULINGS.md:14): "Short lace decay on fall with no burst, frozen at the last position.
    /// Do not hard-cut. ... Keep the zero write for skier == null / no sample (CS L112 path)."
    /// Pure per-frame lace decision, split out of r2v2:112 so it can be tested without Unity. No game / no sample / no skier: zero write (unchanged).
    /// Fallen: hold the last live x, z and side; drive = lastDrive * (1 - SmoothStep(age / rel)), age 0 on the first fallen frame (no drop that frame),
    /// rel = W1CutWallClock.ReleaseS(rope) latched at the fall: the EXISTING per-rope wall release and the same falling curve as SkiSpray.cs:742 /
    /// W1CutEndFade. No new tuned number. Live: pass through and remember. No allocation.</summary>
    public struct W1CutLaceFall
    {
        float lastX, lastZ, lastDrive, lastSide, age, rel, drive0;
        bool falling;
        public void Reset() { lastX = lastZ = lastDrive = lastSide = 0f; falling = false; }
        public void Step(bool haveGame, bool haveSample, bool haveSkier, bool fallen, float liveX, float liveZ, float liveDrive, float liveSide,
                         float dt, int rope, out float x, out float z, out float drive, out float side)
        { Step(haveGame, haveSample, haveSkier, fallen, false, liveX, liveZ, liveDrive, liveSide, dt, rope, out x, out z, out drive, out side); }
        /// <summary>SOL r2v5: fallEvent = the SkiViewEvents Fall event arrived this frame (W1CutPhase.Fall from r1v5). It (re)starts the decay at age 0
        /// from the last live lace, even if the fallen state was already set, so the decay is anchored on the real fall transition.</summary>
        public void Step(bool haveGame, bool haveSample, bool haveSkier, bool fallen, bool fallEvent, float liveX, float liveZ, float liveDrive, float liveSide,
                         float dt, int rope, out float x, out float z, out float drive, out float side)
        {
            if (!haveGame || !haveSample || !haveSkier) { Reset(); x = z = drive = side = 0f; return; }   // Q4: keep the zero write
            if (fallen || fallEvent)
            {
                if (!falling || fallEvent) { if (!falling) drive0 = lastDrive; falling = true; age = 0f; rel = W1CutWallClock.ReleaseS(rope); }
                else age += dt;
                float t = rel > 1e-4f ? age / rel : 1f;
                drive = t >= 1f ? 0f : drive0 * (1f - Mathf.SmoothStep(0f, 1f, t));
                x = drive > 0f ? lastX : 0f; z = drive > 0f ? lastZ : 0f; side = drive > 0f ? lastSide : 0f;
                return;
            }
            falling = false;
            lastX = liveX; lastZ = liveZ; lastDrive = liveDrive; lastSide = liveSide;
            x = liveX; z = liveZ; drive = liveDrive; side = liveSide;
        }
    }

    /// <summary>r3.2 PROPOSAL. Deposited (in-place, water-anchored) trail foam level. Peak-hold of the emission drive, held HoldS,
    /// then 1 - SmoothStep over DecayS. The hold restarts (at the current level, never raised) on the release (End) frame only.
    /// A fall does NOT restart the clock (Karthik 5:33 PM CT: KEEP THE HOLD THAT WAS ALREADY RUNNING; foam ages from when it was laid).
    /// A fall's decaying emission can never raise it. Pure per-frame, no allocation, testable without Unity.</summary>
    public struct W1CutTrailHold
    {
        /// <summary>1.6 s = Sol FOAM-TAIL-TUNING-PROPOSAL.md 0a266466 row V8 (38 off, surface foam >= 1.6 s, lower bound). Windows are Sol's (spec 5).</summary>
        public const float HoldS = 1.6f, DecayS = 0.6f;
        float peak, age;
        public void Reset() { peak = 0f; age = 0f; }
        float Env() { if (age <= HoldS) return 1f; float x = DecayS > 1e-4f ? (age - HoldS) / DecayS : 1f; return x >= 1f ? 0f : 1f - Mathf.SmoothStep(0f, 1f, x); }
        public float Level { get { return peak * Env(); } }
        public float StepLive(float drive, bool releaseFrame, float dt)
        {
            float l = Level;
            if (drive >= l) { peak = drive; age = 0f; }
            else if (releaseFrame) { peak = l; age = 0f; }      // restart the hold at the current level (no step up)
            else age += dt;
            return Clean();
        }
        public float StepFallen(float dt)
        {
            age += dt;   // Karthik 5:33 PM CT: KEEP THE HOLD THAT WAS ALREADY RUNNING. Do not restart age or re-latch peak.
            return Clean();
        }
        float Clean() { float l = Level; if (l <= 1e-4f) { peak = 0f; l = 0f; } return l; }
    }

    /// <summary>r3.1/r3.2 PROPOSAL. Packs the deposited-trail level into _SVW1CutPos.w next to the side sign, so W1CUT stays ONE global.</summary>
    public static class W1CutPack
    {
        public static float W(float side, float trail) { return (side >= 0f ? 1f : -1f) * (1f + Mathf.Clamp01(trail)); }
        public static float Side(float w) { return w >= 0f ? 1f : -1f; }
        public static float Trail(float w) { return Mathf.Clamp01(Mathf.Abs(w) - 1f); }
    }

    [DefaultExecutionOrder(10006)]
    public sealed class WaterLookWave1CutFoam : MonoBehaviour
    {
        static readonly int CutPosId = Shader.PropertyToID("_SVW1CutPos");
        // EndFadeS 0.25 -> W1CutWallClock.ReleaseS(rope) in r1 (one definition for r1 and r2). Legacy 0.25 = W1CutWallClock.LegacyEndFadeS.

        SkiViewGame game;
        W1CutEndFade endFade = new W1CutEndFade { Foam = true };   // SOL r1v2: foam tail = W1CutWallClock.FoamTailS (max(2 x wall release, 0.8 s)), same clock as r1 foam (SOL r2v4.1: comment synced to r1v3/r1v4 floor)
        bool wrote;
        W1CutLaceFall lace;   // SOL r2v3: fall decay state (struct, no allocation)
        // r3 PROPOSAL state (fields only, no allocation). Windows are Sol's (spec section 5): untuned starting points. No fall constant here.
        const float FlashHoldS = 0.06f, FlashDecayS = 0.15f;
        float flashPeak, flashAge;                                     // Start/Apex peak-hold
        W1CutTrailHold trail;                                          // r3.1: deposited trail foam (struct, no allocation)
        int evCursor = -1; public int EvDropped;                       // SOL r2v5-on-r32: own SkiViewEvents reader (no allocation)
        float lastLiveSide;                                            // r3.1: side sign kept for the deposited trail once Sol's lace has decayed to (0,0,0,0)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            WaterLookWave1Cut.Parse();   // reuse r1 parse: one env read, r1 and r2 cannot disagree
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            if (WaterLookWave1Cut.Enabled)
            {
                EnsureCache();   // install before any LateUpdate, even if WaterLookWave1.Attach() is still null
                Attach();
            }
        }
        static void OnScene(Scene s, LoadSceneMode m) { if (WaterLookWave1Cut.Enabled) { EnsureCache(); Attach(); } }

        public static WaterLookWave1CutFoam Attach()
        {
            WaterLookWave1Cut.Parse();
            if (!WaterLookWave1Cut.Enabled) return null;   // off: create nothing
            var w1 = WaterLookWave1.Attach();               // same GO as WaterLookWave1 / WaterLookWave1Cut
            if (w1 == null) return null;
            var c = w1.GetComponent<WaterLookWave1CutFoam>();
            if (c == null) c = w1.gameObject.AddComponent<WaterLookWave1CutFoam>();
            c.hideFlags = HideFlags.DontSave;
            c.game = w1.GetComponent<SkiViewGame>();
            EnsureCache();
            return c;
        }

        static void EnsureCache()
        {
            var cur = W1CutHooks.Resolve();
            if (!(cur is W1CutFrameCache)) W1CutHooks.Source = new W1CutFrameCache(cur);
        }

        void LateUpdate()
        {
            if (!WaterLookWave1Cut.Enabled) { ZeroIfWrote(); return; }   // off: no work, no globals
            EnsureCache();
            if (W1CutEventDrive.Enabled && DrainAbort()) { flashPeak = 0f; flashAge = 0f; }   // SOL r2v5-on-r32 (events-v2): a mid-air reset drops the held Start/Apex flash
            if (game == null)
            {
                var w1 = WaterLookWave1.Attach();
                if (w1 != null) game = w1.GetComponent<SkiViewGame>();
                if (game == null) { lace.Reset(); ResetR3(); Write(0f, 0f, 0f, 0f); return; }
            }
            W1CutSample s;
            if (!W1CutHooks.Resolve().TrySample(game, out s)) { lace.Reset(); ResetR3(); Write(0f, 0f, 0f, 0f); return; }

            endFade.Step(s.Phase == W1CutPhase.End, game, Time.deltaTime);

            // SOL r2v3: r2v2:112 split. skier == null keeps the zero write; a fall decays the lace in place (W1CutLaceFall, Justin Q4).
            float ox, oz, od, osd;
            bool fallEv = s.Phase == W1CutPhase.Fall;   // SOL r2v5: r1v5 sets Phase.Fall from the SkiViewEvents Fall event
            if (game.skier == null || s.Fallen || fallEv)
            {
                lace.Step(true, true, game.skier != null, s.Fallen, fallEv, 0f, 0f, 0f, 0f, Time.deltaTime, W1CutWallClock.Rope(game), out ox, out oz, out od, out osd);
                // r3.1 split: new emission (od) = Sol's W1CutLaceFall decay, unchanged. Deposited foam keeps its own hold (no ratio scaling).
                // skier == null: Sol's zero write, and the deposited trail is reset too (Q4: keep the zero write). A held flash cannot re-arm.
                flashPeak = 0f; flashAge = 0f;
                if (game.skier == null) { trail.Reset(); Write(ox, oz, od, osd); return; }
                float tf = trail.StepFallen(Time.deltaTime);
                Write(ox, oz, od, W1CutPack.W(od > 0f ? osd : lastLiveSide, tf)); return;
            }

            float edgeC = Smooth01(s.Edge01, 0.25f, 0.85f);
            float speedC = Mathf.Clamp01((s.SpeedMs - 4f) / 10f);
            speedC *= Mathf.Clamp(s.SpeedMs > 0.5f ? (s.SpeedMs / 15.2f) * (s.SpeedMs / 15.2f) : 0f, 0.8f, 1.3f);
            float loadC = 0.65f + 0.35f * Mathf.Clamp01(s.Load01);
            // Same phaseMul as r1 LateUpdate / spec section 3. Start and Apex replace for that frame only.
            float phaseMul = 0.20f * edgeC;
            if (s.Phase == W1CutPhase.Start) phaseMul = 0.70f;
            else if (s.Phase == W1CutPhase.Apex) phaseMul = 1.00f;
            else if (endFade.Fade > 0f) phaseMul = Mathf.Max(phaseMul, 0.35f * endFade.Fade);
            // r3 flash: the event frame value is unchanged; the hold only stops it falling back to 0.20*edgeC on the next frame.
            // Lower lace gain in the shader (1.4, was 2.2) keeps Apex from clipping. Ruling "Also": peak-hold with decay plus lower gain.
            if (s.Phase == W1CutPhase.Start || s.Phase == W1CutPhase.Apex) { flashPeak = Mathf.Max(flashPeak * FlashEnv(), phaseMul); flashAge = 0f; }
            else if (flashPeak > 0f)
            {
                flashAge += Time.deltaTime;
                float fe = FlashEnv();
                if (fe <= 0f) flashPeak = 0f; else phaseMul = Mathf.Max(phaseMul, flashPeak * fe);
            }
            float drive = Mathf.Clamp01(edgeC * speedC * loadC * phaseMul * QScale());

            // r1 Place(): foam sits at skier - away*0.05, away = OUT = away from the lean (SOL r3, W1CutSideRule), so the foam is on the lean side.
            Vector3 p = game.skier.position;
            Vector3 away = game.skier.right * W1CutSideRule.OutSign(s.Side); away.y = 0f;
            if (away.sqrMagnitude < 1e-4f) away = Vector3.right;
            away.Normalize();
            Vector3 fp = p - away * 0.05f;
            float tl = trail.StepLive(drive, s.Phase == W1CutPhase.End, Time.deltaTime);   // r3.1 deposited trail level
            lace.Step(true, true, true, false, fp.x, fp.z, drive, (float)s.Side, Time.deltaTime, W1CutWallClock.Rope(game), out ox, out oz, out od, out osd);
            lastLiveSide = osd;
            Write(ox, oz, od, W1CutPack.W(osd, tl));   // live: x, y, z identical to r2v3 pass-through; w = side sign packed with the trail
        }

        /// <summary>SOL r2v5-on-r32: drain SkiViewEvents; true if an Abort (mid-air reset closing an open Takeoff) arrived. The trail hold is not touched
        /// (r3.2 rule: deposited foam ages from when it was laid); only the held flash is dropped.</summary>
        bool DrainAbort()
        {
            if (evCursor < 0) evCursor = SkiViewEvents.Head;
            bool abort = false; SkiViewEvent e;
            while (SkiViewEvents.TryRead(ref evCursor, out e, ref EvDropped)) if (e.Kind == SkiViewEventKind.Abort) abort = true;
            return abort;
        }

        void ResetR3() { flashPeak = 0f; flashAge = 0f; trail.Reset(); lastLiveSide = 0f; }

        float FlashEnv()
        {
            if (flashAge <= FlashHoldS) return 1f;
            float x = FlashDecayS > 1e-4f ? (flashAge - FlashHoldS) / FlashDecayS : 1f;
            return x >= 1f ? 0f : 1f - Mathf.SmoothStep(0f, 1f, x);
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

        void Write(float x, float z, float drive, float side)
        {
            Shader.SetGlobalVector(CutPosId, new Vector4(x, z, drive, side));
            wrote = true;
        }

        void ZeroIfWrote()
        {
            if (!wrote) return;
            Shader.SetGlobalVector(CutPosId, Vector4.zero);
            wrote = false;
        }

        void OnDisable() { ZeroIfWrote(); }
    }
}
