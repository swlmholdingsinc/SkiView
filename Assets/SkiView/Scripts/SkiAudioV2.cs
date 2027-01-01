// SkiAudioV2: SKI VIEW Wave 2 Audio & Soundscape layer (Miles Brooks, Sound Designer, 11 Dec 2026).
// OFF by default. Everything below compiles only with the scripting define SKIVIEW_AUDIO_V2. Without it this file is a single empty
// static class whose one method is [Conditional], so any call site compiles away and nothing runs, loads or allocates.
//
// When ON, it is an additive, observe-only layer beside SkiAudio v4.1 (67a8e7a2). It never calls, reads or changes SkiAudio,
// SkiAudioBank or SkiAudioPick; it never writes to SkiViewGame, SkierSim or SkiViewEvents (no physics or scoring effect).
// Inputs: public read-only SkiViewGame telemetry (BoatSpeed, Throttle, mode, jphase, SkierSpeed, SprayEdge, SkierDepth, JumpGearOn,
// JumpDistance, BoatPos, SkierPos, lakeId, sim.theta/omega/lean/Radius/Stretch01) and its own cursor on the SkiViewEvents ring
// (WakePop, Takeoff, Land). Clips: Resources/SkiViewAudioV2/<id> (31 Vorbis clips, loaded once in Setup).
// Zero per-frame heap allocation: all sources, clips, pickers and smoothing state are created in Setup(); Update/LateUpdate only
// do float math, AudioSource property writes, Play/PlayOneShot-free voice reuse, Pause/UnPause and a ring read.
// 3-lake extension (11 Dec 2026, wave2-audio-new-lakes): 13 lake beds (adds nightfire, glaciermirror, calderacove from Mamta's
// new-lakes build brief) and a per-lake acoustic profile: up to two delayed, quieter replays ("echo taps") of the deep-start surge
// (and, on Glacier Mirror, heavy jump landings) on two pre-made 2D voices. No filters, no mixer effects, no new DSP; the 10 original
// lakes have no taps, so their behaviour is unchanged. Clips: 31 (28 Wave 2 + 3 new beds).
// Integration: NOT TESTED on device.

#if SKIVIEW_AUDIO_V2
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    public sealed class SkiAudioV2 : MonoBehaviour
    {
        public static SkiAudioV2 Instance { get; private set; }

        // ---------------- clip ids (Resources/SkiViewAudioV2/<id>) ----------------
        const string Dir = "SkiViewAudioV2/";
        const string ID_IDLE = "v2_boat_v8_idle_loop", ID_COURSE = "v2_boat_v8_course_loop", ID_PULL = "v2_boat_v8_pull_load_loop", ID_SURGE = "v2_boat_v8_deepstart_surge";
        const string ID_CARVE = "v2_ski_carve_hiss_loop", ID_SPRAY = "v2_ski_spray_roar_loop";
        const string ID_RAMP = "v2_jump_ramp_slide_loop", ID_TAKEOFF = "v2_jump_ramp_takeoff", ID_LAND_MED = "v2_jump_land_med", ID_LAND_HEAVY = "v2_jump_land_heavy", ID_LAND_SUB = "v2_jump_land_sub";
        static readonly string[] ID_WAKE_X = { "v2_wake_cross_01", "v2_wake_cross_02", "v2_wake_cross_03" };
        static readonly string[] ID_POP = { "v2_trick_wakepop_01", "v2_trick_wakepop_02" };
        static readonly string[] ID_TLAND = { "v2_trick_land_01", "v2_trick_land_02" };

        // Lakes: the 9 lake scenes in SkiViewBuilderLakes.LAKES plus the home lake "skiview" (SkiViewGame.lakeId default), then the
        // 3 new lakes (canonical lakeIds from mamta/new-lakes-build-brief/README.md): nightfire = NIGHTFIRE ARENA,
        // glaciermirror = GLACIER MIRROR, calderacove = CALDERA COVE. Index order of the first 10 is unchanged from Wave 2.
        static readonly string[] LAKE_IDS = { "skiview", "cedarbend", "saltwhite", "villaserena", "tallpine", "heronmarsh", "saguaro", "harrowpond", "gulfwind", "marrowind",
                                              "nightfire", "glaciermirror", "calderacove" };
        // Playback gain (dB) per bed. Beds are mastered loud (RMS -22..-29 dBFS) to pass QC; these sit them under the game.
        // Cedarbend: +4 dB over the calm lakes and the richest wind content (fir-wall howl + gust whistle) for the windy look.
        // New beds are mastered at RMS -24 / -24 / -23 dBFS: -19 / -20 / -20 dB lands them at about the calm lakes' -44 dBFS
        // (Nightfire 1 dB forward for night-stadium presence; Caldera's twin falls already carry the most low-mid energy).
        static readonly float[] LAKE_DB = { -18f, -14f, -18f, -18f, -17f, -17f, -18f, -18f, -18f, -18f,
                                            -19f, -20f, -20f };
        // Short scene/kit-folder spellings seen in the brief, mapped to the canonical lake index (exact string ==, no allocation).
        static readonly string[] LAKE_ALIAS = { "glacier", "alpine", "caldera" };
        static readonly int[] LAKE_ALIAS_IDX = { 11, 11, 12 };
        // Per-lake acoustic profile: two echo taps (delay s, level dB re. the dry one-shot), replay pitch, and whether heavy jump
        // landings also get the taps. Delay 0 = no taps (all 10 Wave 2 lakes).
        //  nightfire:     warm low-mid grandstand reflection on the V8 pull-out (0.11 s / 0.24 s slap, -16 / -22 dB).
        //  glaciermirror: alpine canyon echo, ~1.1 s sparse slapback at -18 dB (brief) + a fainter 1.85 s second wall at -25 dB,
        //                 on the "Hit It!" surge and big jump landings; replay pitch 0.985 dulls the repeat slightly.
        //  calderacove:   enclosed caldera wall resonance, ~0.6 s warm decay suggested by 0.13 s / 0.38 s taps (-15 / -21 dB), pitch 0.99.
        static readonly float[] ECHO_S1 = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.11f, 1.10f, 0.13f };
        static readonly float[] ECHO_DB1 = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, -16f, -18f, -15f };
        static readonly float[] ECHO_S2 = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.24f, 1.85f, 0.38f };
        static readonly float[] ECHO_DB2 = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, -22f, -25f, -21f };
        static readonly float[] ECHO_PITCH = { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 0.995f, 0.985f, 0.99f };
        static readonly bool[] ECHO_LAND = { false, false, false, false, false, false, false, false, false, false, false, true, false };

        // ---------------- mix constants ----------------
        public const float MasterDb = -2f;
        const float NAT_IDLE = 750f, NAT_COURSE = 3000f, NAT_PULL = 3360f;    // rpm each engine loop was synthesized at
        const float RPM_IDLE = 750f, RPM_COURSE = 3150f, RPM_LOAD_ADD = 320f, RPM_DWS = 3450f;
        const float ENG_DB = -6f, CARVE_DB = -8f, SPRAY_DB = -7f, RAMP_DB = -6f, ONESHOT_DB = -3f;
        const float WakeCoolS = 0.20f, PopCoolS = 0.25f, LandCoolS = 0.15f, AmbFadeS = 2.5f;
        const int OneShotVoices = 4;

        SkiViewGame game;
        AudioSource engIdle, engCourse, engPull, carve, spray, ramp, ambA, ambB;
        AudioSource[] oneShots; float[] oneShotEnd;
        AudioSource[] echo;   // 2 pre-made 2D voices for the per-lake echo taps (3-lake extension)
        AudioClip surge, takeoff, landMed, landHeavy, landSub;
        AudioClip[] wakeX, pop, tland, lakeClips;
        V2Pick pickWake, pickPop, pickTland;

        float rpm, rpmVel, load01, engDuck, carveEnv, sprayEnv, rampEnv, ambAVol, ambBVol, ambGainA, ambGainB;
        bool ambOnA = false; int lakeIdx = -1; string lakeRef;
        SkiViewGame.Mode modePrev;
        int cursor, dropped;
        float wakeNext, popNext, landNext, tlandNext;
        bool muteEngine, muteSkier, muteJump, muteAmb;

        /// <summary>SplitMix64 no-repeat picker (value type, no allocation).</summary>
        struct V2Pick
        {
            ulong s; int last;
            public V2Pick(ulong seed) { s = seed; last = -1; }
            ulong Next64() { s += 0x9E3779B97F4A7C15ul; ulong z = s; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ul; z = (z ^ (z >> 27)) * 0x94D049BB133111EBul; return z ^ (z >> 31); }
            public int Next(int n)
            {
                if (n <= 1) { last = 0; return 0; }
                int i = (int)(Next64() % (ulong)(last < 0 ? n : n - 1));
                if (last >= 0 && i >= last) i++;
                last = i; return i;
            }
        }

        // ---------------- bootstrap: no edit to any existing r12 file is required ----------------
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }
        static void OnSceneLoaded(Scene s, LoadSceneMode m)
        {
            var g = Object.FindFirstObjectByType<SkiViewGame>();   // scene load only, never per frame (Unity 6000.3)
            if (g != null) Ensure(g);
        }
        /// <summary>Optional explicit hook (next to SkiAudio.Ensure). Safe to call every run start; idempotent.</summary>
        public static void Ensure(SkiViewGame g)
        {
            if (Instance == null)
            {
                var go = new GameObject("SkiAudioV2"); DontDestroyOnLoad(go);
                Instance = go.AddComponent<SkiAudioV2>(); Instance.Setup();
            }
            Instance.Attach(g);
        }

        static AudioClip Clip(string id)
        {
            var c = Resources.Load<AudioClip>(Dir + id);
            if (c == null) Debug.LogWarning("[SkiView] audio v2: missing clip " + id);   // Setup only
            return c;
        }
        AudioSource Src(string name, bool is3D, float min, float max, int pri, AudioClip clip, bool loop)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = is3D ? 1f : 0f; s.minDistance = min; s.maxDistance = max;
            s.rolloffMode = AudioRolloffMode.Logarithmic; s.dopplerLevel = 0f; s.priority = pri; s.clip = clip; s.loop = loop; s.volume = 0f;
            return s;
        }
        void Setup()
        {
            muteEngine = SkiViewArgs.Listed("v2mute", "engine") || SkiViewArgs.Listed("v2mute", "all");
            muteSkier = SkiViewArgs.Listed("v2mute", "skier") || SkiViewArgs.Listed("v2mute", "all");
            muteJump = SkiViewArgs.Listed("v2mute", "jump") || SkiViewArgs.Listed("v2mute", "all");
            muteAmb = SkiViewArgs.Listed("v2mute", "amb") || SkiViewArgs.Listed("v2mute", "all");
            engIdle = Src("V2EngineIdle", true, 8, 250, 90, Clip(ID_IDLE), true);
            engCourse = Src("V2EngineCourse", true, 8, 250, 90, Clip(ID_COURSE), true);
            engPull = Src("V2EnginePull", true, 8, 250, 92, Clip(ID_PULL), true);
            carve = Src("V2CarveHiss", true, 3, 75, 110, Clip(ID_CARVE), true);
            spray = Src("V2SprayRoar", true, 3, 75, 110, Clip(ID_SPRAY), true);
            ramp = Src("V2RampSlide", true, 3, 60, 100, Clip(ID_RAMP), true);
            ambA = Src("V2AmbA", false, 1, 10, 200, null, true); ambB = Src("V2AmbB", false, 1, 10, 200, null, true);
            oneShots = new AudioSource[OneShotVoices]; oneShotEnd = new float[OneShotVoices];
            for (int i = 0; i < OneShotVoices; i++) oneShots[i] = Src("V2Sfx3D", true, 4, 120, 80, null, false);
            echo = new AudioSource[2];
            for (int i = 0; i < echo.Length; i++) { echo[i] = Src("V2Echo", false, 1, 10, 170, null, false); echo[i].panStereo = i == 0 ? -0.35f : 0.35f; }
            surge = Clip(ID_SURGE); takeoff = Clip(ID_TAKEOFF); landMed = Clip(ID_LAND_MED); landHeavy = Clip(ID_LAND_HEAVY); landSub = Clip(ID_LAND_SUB);
            wakeX = new AudioClip[ID_WAKE_X.Length]; for (int i = 0; i < wakeX.Length; i++) wakeX[i] = Clip(ID_WAKE_X[i]);
            pop = new AudioClip[ID_POP.Length]; for (int i = 0; i < pop.Length; i++) pop[i] = Clip(ID_POP[i]);
            tland = new AudioClip[ID_TLAND.Length]; for (int i = 0; i < tland.Length; i++) tland[i] = Clip(ID_TLAND[i]);
            lakeClips = new AudioClip[LAKE_IDS.Length]; for (int i = 0; i < LAKE_IDS.Length; i++) lakeClips[i] = Clip("v2_amb_lake_" + LAKE_IDS[i]);
            pickWake = new V2Pick(0x5EED0002A0D10001ul); pickPop = new V2Pick(0x5EED0002A0D10002ul); pickTland = new V2Pick(0x5EED0002A0D10003ul);
        }
        void Attach(SkiViewGame g)
        {
            game = g; modePrev = g.mode; cursor = SkiViewEvents.Head; dropped = 0;
            carveEnv = sprayEnv = rampEnv = 0f; load01 = 0f;
            if (g.mode == SkiViewGame.Mode.DeepStart) Surge();
        }
        void Awake() { if (Instance == null) Instance = this; }
        void OnDestroy() { if (Instance == this) { Instance = null; SceneManager.sceneLoaded -= OnSceneLoaded; } }

        static float Db(float db) { return db <= -79f ? 0f : Mathf.Pow(10f, db / 20f); }
        static float Env(float cur, float target, float dt, float att, float rel)
        {
            float tau = target > cur ? att : rel; return cur + (target - cur) * (1f - Mathf.Exp(-dt / Mathf.Max(1e-3f, tau)));
        }
        static void Drive(AudioSource s, float vol, float pitch)
        {
            if (s.clip == null) return;
            s.volume = vol; s.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            if (vol > 0.0005f) { if (!s.isPlaying) { if (s.time > 0f) s.UnPause(); else s.Play(); } }
            else if (s.isPlaying) s.Pause();   // silent loops give their voice back
        }
        int Voice(float now)
        {   // a free voice, else steal the one closest to finishing
            int best = 0;
            for (int i = 0; i < oneShots.Length; i++) { if (now >= oneShotEnd[i]) return i; if (oneShotEnd[i] < oneShotEnd[best]) best = i; }
            return best;
        }
        void Shot(AudioClip c, Vector3 at, float db, float pitch)
        {
            if (c == null) return;
            float now = Time.unscaledTime; int v = Voice(now); var s = oneShots[v];
            oneShotEnd[v] = now + c.length / Mathf.Max(0.5f, pitch);
            s.Stop(); s.clip = c; s.transform.position = at; s.volume = Db(db + ONESHOT_DB + MasterDb); s.pitch = pitch; s.time = 0f; s.Play();
        }
        void Surge()
        {
            if (muteEngine || game == null) return;
            Shot(surge, game.BoatPos, 0f, 1f); engDuck = 1f;
            Echo(surge, 0f, false);
        }
        /// <summary>Per-lake echo taps: delayed, quieter replays of a one-shot on the 2 echo voices. No-op on lakes without a profile.</summary>
        void Echo(AudioClip c, float db, bool landing)
        {
            if (c == null || game == null) return;
            int i = lakeIdx >= 0 ? lakeIdx : LakeIndex(game.lakeId);   // Attach can fire the surge before Ambience has resolved the lake
            if (ECHO_S1[i] <= 0f || (landing && !ECHO_LAND[i])) return;
            Tap(echo[0], c, ECHO_S1[i], db + ECHO_DB1[i], ECHO_PITCH[i]);
            Tap(echo[1], c, ECHO_S2[i], db + ECHO_DB2[i], ECHO_PITCH[i]);
        }
        static void Tap(AudioSource s, AudioClip c, float delayS, float db, float pitch)
        {
            if (delayS <= 0f) return;
            s.Stop(); s.clip = c; s.volume = Db(db + ONESHOT_DB + MasterDb); s.pitch = pitch; s.time = 0f; s.PlayDelayed(delayS);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (game == null || !game.isActiveAndEnabled) { FadeAll(dt); return; }
            if (cursor > SkiViewEvents.Head) cursor = SkiViewEvents.Head;   // SkiViewEvents.Reset (scene reload / tests)
            var mode = game.mode;
            if (mode == SkiViewGame.Mode.DeepStart && modePrev != SkiViewGame.Mode.DeepStart) Surge();
            modePrev = mode;
            Engine(dt, mode);
            Skier(dt, mode);
            Events();
            Ambience(dt);
        }

        void FadeAll(float dt)
        {
            float k = dt / 0.3f;
            Drive(engIdle, Mathf.MoveTowards(engIdle.volume, 0f, k), engIdle.pitch); Drive(engCourse, Mathf.MoveTowards(engCourse.volume, 0f, k), engCourse.pitch);
            Drive(engPull, Mathf.MoveTowards(engPull.volume, 0f, k), engPull.pitch); Drive(carve, Mathf.MoveTowards(carve.volume, 0f, k), carve.pitch);
            Drive(spray, Mathf.MoveTowards(spray.volume, 0f, k), spray.pitch); Drive(ramp, Mathf.MoveTowards(ramp.volume, 0f, k), ramp.pitch);
        }

        // ---------------- pillar 1: V8 engine ----------------
        void Engine(float dt, SkiViewGame.Mode mode)
        {
            Vector3 bp = game.BoatPos;
            engIdle.transform.position = bp; engCourse.transform.position = bp; engPull.transform.position = bp;
            float mph = game.BoatSpeed * 2.237f;
            bool dws = mode == SkiViewGame.Mode.DeepStart, sink = mode == SkiViewGame.Mode.Sink;
            // skier pull load: same centripetal / lean estimate SkiAudio uses for the rope bed, read-only from SkierSim
            float pull = 0f; var sim = game.sim;
            if (sim != null && (mode == SkiViewGame.Mode.Pass || mode == SkiViewGame.Mode.Jump) && game.SkierDepth < 0.4f)
            {
                if (sim.theta * sim.omega < 0f)
                    pull = Mathf.Clamp01(0.60f * Mathf.Clamp01(sim.omega * sim.omega * sim.Radius / 42f) + 0.40f * Mathf.Clamp01(Mathf.Abs(sim.lean))) * (1f - 0.5f * sim.Stretch01);
                else pull = 0.15f * Mathf.Clamp01(Mathf.Abs(sim.omega) / 1.5f);
            }
            if (dws) pull = Mathf.Clamp01(game.Throttle);
            load01 = Env(load01, pull, dt, 0.10f, 0.40f);
            float want = Mathf.Lerp(RPM_IDLE, RPM_COURSE, Mathf.Clamp01(mph / 34f)) + RPM_LOAD_ADD * load01;
            if (dws) want = Mathf.Max(want, Mathf.Lerp(RPM_IDLE, RPM_DWS, Mathf.Clamp01(game.Throttle)));
            if (sink) want = Mathf.Min(want, 1100f);
            if (rpm < 1f) rpm = RPM_IDLE;
            rpm = Mathf.SmoothDamp(rpm, want, ref rpmVel, want > rpm ? 0.18f : 0.55f, Mathf.Infinity, dt);
            // 3-layer equal-power crossfade: idle -> course, course -> pull by load
            float up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1000f, 1900f, rpm));
            float pl = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.85f, load01)) * Mathf.InverseLerp(1800f, 2600f, rpm);
            float wIdle = Mathf.Cos(up * 1.5707964f), wHi = Mathf.Sin(up * 1.5707964f);
            float wCourse = wHi * Mathf.Cos(pl * 1.5707964f), wPull = wHi * Mathf.Sin(pl * 1.5707964f);
            engDuck = Mathf.MoveTowards(engDuck, 0f, dt / 1.4f);                 // let the surge one-shot speak, then hand back to the loops
            float g = muteEngine ? 0f : Db(ENG_DB + MasterDb + 1.5f * load01) * (1f - 0.7f * engDuck);
            Drive(engIdle, wIdle * g, rpm / NAT_IDLE);
            Drive(engCourse, wCourse * g, rpm / NAT_COURSE);
            Drive(engPull, wPull * g, rpm / NAT_PULL);
        }

        // ---------------- pillar 2 + ramp slide: skier carve, spray, ramp ----------------
        void Skier(float dt, SkiViewGame.Mode mode)
        {
            Vector3 sp = game.SkierPos;
            carve.transform.position = sp; spray.transform.position = sp; ramp.transform.position = sp;
            float speed = game.SkierSpeed, sp01 = Mathf.InverseLerp(4f, 16f, speed);
            float edge = Mathf.Clamp01(game.SprayEdge);
            var sim = game.sim;
            float carveRate = sim != null ? Mathf.Clamp01(Mathf.Abs(sim.omega) / 1.6f) : 0f;
            bool onWater = !game.JumpGearOn && mode != SkiViewGame.Mode.Fallen && mode != SkiViewGame.Mode.Sink && mode != SkiViewGame.Mode.Jump && game.SkierDepth < 0.4f;
            float hissT = onWater ? sp01 * Mathf.Clamp01(0.30f + 0.70f * edge) : 0f;
            float sheet = onWater ? sp01 * Mathf.Clamp01(Mathf.Pow(edge, 1.5f) * 0.6f + carveRate * 0.9f) : 0f;
            carveEnv = Env(carveEnv, hissT, dt, 0.06f, 0.30f);
            sprayEnv = Env(sprayEnv, sheet, dt, 0.08f, 0.35f);
            float pitch = Mathf.Lerp(0.92f, 1.08f, sp01);
            float gs = muteSkier ? 0f : 1f;
            Drive(carve, gs * carveEnv * Db(CARVE_DB + MasterDb), pitch * (0.97f + 0.06f * edge));
            Drive(spray, gs * sprayEnv * sprayEnv * Db(SPRAY_DB + MasterDb), pitch * (0.94f + 0.12f * edge));
            // jump ramp slide: on the ramp surface only; pitch follows speed (5 seams per loop = 2 Hz at 15 m/s)
            bool onRamp = mode == SkiViewGame.Mode.Jump && game.jphase == SkiViewGame.JPhase.Ramp;
            rampEnv = Env(rampEnv, onRamp ? 1f : 0f, dt, 0.03f, 0.08f);
            Drive(ramp, (muteJump ? 0f : 1f) * rampEnv * Db(RAMP_DB + MasterDb), Mathf.Clamp(speed / 15f, 0.7f, 1.6f));
        }

        // ---------------- pillars 2 + 3: one-shots from the SkiViewEvents ring ----------------
        void Events()
        {
            float now = Time.unscaledTime; SkiViewEvent e;
            while (SkiViewEvents.TryRead(ref cursor, out e, ref dropped))
            {
                if (e.Kind == SkiViewEventKind.WakePop && e.Src == SkiViewEventSrc.Sim)
                {   // wake crossing: Value = crossOmega01
                    if (muteSkier || now < wakeNext) continue; wakeNext = now + WakeCoolS;
                    float k = Mathf.Clamp01(e.Value) * Mathf.InverseLerp(4f, 16f, game.SkierSpeed);
                    Shot(wakeX[pickWake.Next(wakeX.Length)], game.SkierPos, Mathf.Lerp(-12f, 0f, k), Mathf.Lerp(1.04f, 0.94f, k));
                }
                else if ((e.Kind == SkiViewEventKind.WakePop && e.Src == SkiViewEventSrc.Trick) || (e.Kind == SkiViewEventKind.Takeoff && e.Src == SkiViewEventSrc.Wave3))
                {   // trick wake-pop (Trick emits Takeoff + WakePop for one launch: only WakePop is used there). Value = up speed m/s
                    if (muteJump || now < popNext) continue; popNext = now + PopCoolS;
                    float k = Mathf.Clamp01(e.Value / 4f);
                    Shot(pop[pickPop.Next(pop.Length)], game.SkierPos, Mathf.Lerp(-8f, 0f, k), Mathf.Lerp(1.05f, 0.97f, k));
                }
                else if (e.Kind == SkiViewEventKind.Takeoff && e.Src == SkiViewEventSrc.Jump)
                {   // ramp lip takeoff thump. Value = vertical launch speed m/s
                    if (muteJump) continue;
                    Shot(takeoff, game.SkierPos, Mathf.Lerp(-5f, 0f, Mathf.Clamp01(e.Value / 6f)), 1f);
                }
                else if (e.Kind == SkiViewEventKind.Land && e.Src == SkiViewEventSrc.Jump)
                {   // jump touchdown. Value = impact m/s (down +); JumpDistance is set in the same fixed step, before the emit
                    if (muteJump || now < landNext) continue; landNext = now + LandCoolS;
                    float imp = Mathf.Clamp01((e.Value - 2f) / 8f), dist = Mathf.Clamp01((game.JumpDistance - 20f) / 35f);
                    float k = Mathf.Max(imp, dist);
                    bool heavy = k > 0.55f;
                    Shot(heavy ? landHeavy : landMed, game.SkierPos, Mathf.Lerp(-6f, 0f, k), Mathf.Lerp(1.04f, 0.95f, k));
                    if (heavy) Echo(landHeavy, Mathf.Lerp(-6f, 0f, k), true);   // Glacier Mirror canyon echo on big landings
                    if (k > 0.3f) Shot(landSub, game.SkierPos, Mathf.Lerp(-10f, 0f, (k - 0.3f) / 0.7f), 1f);
                }
                else if (e.Kind == SkiViewEventKind.Land && (e.Src == SkiViewEventSrc.Trick || e.Src == SkiViewEventSrc.Wave3))
                {   // trick air touchdown. Value = |vy| m/s
                    if (muteJump || now < tlandNext) continue; tlandNext = now + LandCoolS;
                    float k = Mathf.Clamp01(e.Value / 5f);
                    Shot(tland[pickTland.Next(tland.Length)], game.SkierPos, Mathf.Lerp(-9f, 0f, k), Mathf.Lerp(1.04f, 0.96f, k));
                }
            }
        }

        // ---------------- pillar 4: per-lake ambience ----------------
        static int LakeIndex(string id)
        {
            if (id == null || id.Length == 0) return 0;
            for (int i = 0; i < LAKE_IDS.Length; i++) if (LAKE_IDS[i] == id) return i;   // string ==, no allocation
            for (int i = 0; i < LAKE_ALIAS.Length; i++) if (LAKE_ALIAS[i] == id) return LAKE_ALIAS_IDX[i];
            return 0;
        }
        void Ambience(float dt)
        {
            string id = game.lakeId;
            if (!ReferenceEquals(id, lakeRef))
            {
                lakeRef = id; int idx = LakeIndex(id);
                if (idx != lakeIdx)
                {
                    lakeIdx = idx; ambOnA = !ambOnA;
                    var s = ambOnA ? ambA : ambB;
                    s.Stop(); s.clip = lakeClips[idx]; s.time = 0f;
                    float gain = muteAmb ? 0f : Db(LAKE_DB[idx] + MasterDb);
                    if (ambOnA) ambGainA = gain; else ambGainB = gain;
                }
            }
            float step = dt / AmbFadeS;
            ambAVol = Mathf.MoveTowards(ambAVol, ambOnA ? 1f : 0f, step);
            ambBVol = Mathf.MoveTowards(ambBVol, ambOnA ? 0f : 1f, step);
            // equal-power crossfade; the outgoing bed keeps its own clip and gain until it reaches 0, then pauses (voice freed)
            Drive(ambA, Mathf.Sin(ambAVol * 1.5707964f) * ambGainA, 1f);
            Drive(ambB, Mathf.Sin(ambBVol * 1.5707964f) * ambGainB, 1f);
        }
    }
}
#else
namespace SkiView
{
    /// <summary>SKIVIEW_AUDIO_V2 is not defined: empty stub. Calls to Ensure are removed by the compiler ([Conditional]).</summary>
    public static class SkiAudioV2
    {
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V2")]
        public static void Ensure(SkiViewGame g) { }
    }
}
#endif
