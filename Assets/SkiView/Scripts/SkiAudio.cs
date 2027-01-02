using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Pass 18 + post-6d2n game-feel &amp; audio upgrade (paired with Miles Brooks's audio-6d2n-staged pack):
    /// - Script-faded buses (no AudioMixer, works identically on WebGL), zero per-frame heap allocations.
    /// - Continuous dynamic carving spray / rooster-tail envelope (skier_rooster_roar_loop) scaled by edge angle,
    ///   carve rate, and speed, plus a dedicated 3-voice spray/splash pool (priority 160) that never steals engine,
    ///   rope, wake-thump, or landing voices.
    /// - Crisp double-crest wake-crossing thumps (skier_wake_thump_light/heavy) scaled by crossing omega, speed, and edge.
    /// - Continuous taut rope-tension bed (skier_rope_tension_loop) + buoy-exit load-up snap (skier_rope_tug).
    /// - Touchdown-scaled ski landing slap (skier_ski_landing from 0 s so the flat-ski slap transient is never skipped,
    ///   layered with skier_jump_landing_heavy on heavy landings) + intensity-scaled TrickWakeLand.
    /// - Tournament inboard V8 engine tone: speed01 decoupled from rpm01, Zero Off pylon-load surge, mid-pass
    ///   off-throttle, distant open-water V8 crossfade (boat_engine_distant_loop), and camera-aware Doppler
    ///   (0 on Broadcast/CloseChase/FirstPerson, 0.85 on wide/shore views, 0.1 s mute on camera cuts &amp; SkipCount).
    /// </summary>
    public class SkiAudio : MonoBehaviour
    {
        public static SkiAudio Instance { get; private set; }
        SkiViewGame game; SkiAudioBank bank;
        bool started;
        AudioSource idle, idleOn, idleDrv, cruise, rpmLo, rpmHi, rpmPres, engineDist, trickSlide, title, wake, hull, floatLap, wind, ambA, ambB, music;
        AudioSource roosterSpray, ropeTensionLoop;
        AudioSource[] boatPosSrcs, engineLoopSrcs, dopplerSrcs, ambSrcs;
        float birdAt = -1f; float ambSwapAt = -1f; bool ambOnA = true;
        readonly List<AudioSource> pool3 = new List<AudioSource>(), poolSpray = new List<AudioSource>(), pool2 = new List<AudioSource>();
        float rpm01, rpmVel, lastSpeed, loadBump, skierLoad, offThrottle, camBoat, camSkier, camAmb, duckBoat, duckSkier, duckAmb, duckMusic;
        Camera audioCam; int musicArg = -1; string sfxArg; bool sfxArgRead;
        float duckUntil, duckRelease = 1.2f, dBoat, dSkier, dAmb, dMusic;
        bool ambBedClip;
        bool muteCached;
        float muteBoat, muteSkier, muteAmb, muteUi, muteMusic;
        float sprayPrev, sprayEnv, roosterEnv, ropeLoadEnv, ropeLoadPrev; bool ropeWasSlack;
        int ui = 0; float plowT = -1f, sinkPlungeAt = -1f, washAt = -1f, throttleUpT = -1f;
        float dopplerRestoreAt = -1f; SkiViewGame.CamMode camModePrev; bool camModeInit;
        AudioSource throttleSrc, plowSrc;
        SkiViewGame.Mode modePrev; SkiViewGame.JPhase jPrev; int crossPrev, skipPrev; float buoysPrev; bool gatesPrev; string lakePrev;
        readonly Dictionary<string, float> cool = new Dictionary<string, float>();
        // SOL SkiAudio-patched-v2 (HUGE UPDATE events-v1): skier-contact hooks on SkiViewEvents.
        // SOL v4 (Karthik 11:58 PM CT): read on every tier, SKIVIEW_W1CUT on or off (phones default W1CUT=0 under R12DEFAULTS).
        int contactCursor = -1; int contactDropped;
        const string CoolCrest = "crest_ready", CoolStumble = "stumble";   // P04 f4b75bbf section 8: family keys, not clip ids
        public const float CrestCapS = 0.1936f, CrestCoolS = 0.236f, StumbleCoolS = 1.0f;
        static readonly string[] V_CREST = { "skier_trick_crest_ready_01t", "skier_trick_crest_ready_02t", "skier_trick_crest_ready_03" };
        static readonly string[] V_STUMBLE = { "skier_stumble_touch_01", "skier_stumble_touch_02" };
        // SOL SkiAudio-patched-v3 (events-v2): Miles's cue families (splash / fall, landing, wake-pop, rope) on their own SkiViewEvents cursor.
        // Family keys, not clip ids. Fall 1.0 s and landing 0.15 s = the per-clip cooldowns these exact calls already carry; rope 0.5 s = Miles
        // APP-C row 4 (pool3, cooldown 0.5 s); wake-pop 0.25 s is approved. SOL v4.1: TrickWakePop is called both by the router (WakePop event) and
        // directly by SkiViewGame.Wave3DeckEngine.cs:176 (BeginSpin), so its 0.25 s key is inside the method.
        int milesCursor = -1; int milesDropped; SkiMilesRouter milesRouter;
        const string CoolFall = "fall", CoolLand = "landing", CoolPop = "wake_pop", CoolRope = "rope";
        public const float FallCoolS = 1.0f, LandCoolS = 0.15f, PopCoolS = 0.25f, RopeCoolS = 0.5f, HandleSlapDelayS = 0.5f;
        // SOL v4 (Karthik 11:58 PM CT): variety Pick sets on Miles's hero-water-variants-20261204 pack (manifest 9c764ce0): exact ids and counts.
        // Ids are literals (no runtime string work); availability is resolved once in PickSetup(); a missing variant is skipped and an empty set
        // falls back to the base id. Family cooldowns stay keyed on the base id (same Dictionary key and seconds as v3), so variants never
        // multiply the rate. The RNG is SkiAudioPick's own SplitMix64 stream per set: it never calls UnityEngine.Random and never reads sim state.
        public const string CarveBase = "skier_carve_spray", ThumpLightBase = "skier_wake_thump_light", ThumpHeavyBase = "skier_wake_thump_heavy", RopeLoopBase = "skier_rope_tension_loop";
        public static readonly string[] V_CARVE_SPRAY = { "skier_carve_spray_01", "skier_carve_spray_02", "skier_carve_spray_03", "skier_carve_spray_04" };
        public static readonly string[] V_THUMP_LIGHT = { "skier_wake_thump_light_01", "skier_wake_thump_light_02", "skier_wake_thump_light_03" };
        public static readonly string[] V_THUMP_HEAVY = { "skier_wake_thump_heavy_01", "skier_wake_thump_heavy_02", "skier_wake_thump_heavy_03" };
        public static readonly string[] V_ROPE_LOOP = { "skier_rope_tension_loop_01", "skier_rope_tension_loop_02", "skier_rope_tension_loop_03", "skier_rope_tension_loop_04" };
        /// <summary>Baked wall release per SkierSim.ropeIndex (0..8 = 15/22/28/32/35/38/39.5/41/43 off), as the bake intends (hero README:17-23,
        /// CONSTANTS.md line 15): _05 0.30 s, _01 0.45 s, _02 0.34 s, _03 0.27 s, _04 0.20 s (also 38/39.5/41 off, 0.19 s, no separate clip; 43 off 0.20 s).</summary>
        public static readonly string[] WALL_REL_BY_ROPE = { "skier_wall_release_05", "skier_wall_release_01", "skier_wall_release_02", "skier_wall_release_03",
            "skier_wall_release_04", "skier_wall_release_04", "skier_wall_release_04", "skier_wall_release_04", "skier_wall_release_04" };
        public const ulong PickSeedDefault = 0x5EED5CA1D10A4F17ul;
        SkiAudioPick pickCarve, pickThumpLight, pickThumpHeavy, pickRopeLoop; AudioClip[] ropeLoopClips; AudioClip ropeLoopBaseClip; bool[] wallRelHas;
        // SOL v4.1: Miles sfx-refine-20261210 (manifest 13bf7c0b, MD5SUMS 7 files OK). These sets INCLUDE the base id, so the original take stays in the
        // rotation and a missing variant only shrinks the set (all variants missing = the base, exactly v4). Own SplitMix64 streams (seed ^ 0x55..0x77).
        public const string EdgeBase = "skier_edge_change", LandBase = "skier_ski_landing", SplashFallBase = "skier_splash_fall";
        public static readonly string[] V_EDGE_CHANGE = { "skier_edge_change", "skier_edge_change_02", "skier_edge_change_03" };
        public static readonly string[] V_SKI_LANDING = { "skier_ski_landing", "skier_ski_landing_02" };
        public static readonly string[] V_SPLASH_FALL = { "skier_splash_fall", "skier_splash_fall_02" };
        SkiAudioPick pickEdge, pickLand, pickSplashFall;
        // Wave 3 (Miles wave3-audio-parity): script-fader snapshots, PA voice pool (priority 32), crowd swell bed, PA cue queue
        readonly SkiAudioSnapshots snaps = new SkiAudioSnapshots(); bool snapsOn;
        readonly List<AudioSource> poolPA = new List<AudioSource>();
        AudioSource crowdSwellLoop;
        const int PA_Q = 4; readonly string[] paQId = new string[PA_Q]; readonly float[] paQAt = new float[PA_Q];
        int passRope = -1; bool crowdSwell6Done;
        /// <summary>Tournament jump PA tiers (m). Placeholder thresholds until Raymond / Karthik set them; 40 m matches SpectatorReaction.</summary>
        public static float PaJumpGoodM = 30f, PaJumpBigM = 40f, PaJumpMonsterM = 50f;
        // audio passes 4-8 (T13 §6-§10): RPM layers, title loop, jump-miss sting, wake thumps, rope slap, trick set
        bool rpmLayers; bool titlePrev; string jResPrev = ""; float altStingAt = -1f, slapAt = -1f, planingAt = -1f, chimeAt = -1f; string chimeId; float cutPrev = float.NaN; int beepPrev = 99;

        static readonly string[] UI_CLICKS = { "ui_click_01", "ui_click_02", "ui_click_03", "ui_click_04" };
        static readonly float[] SPRAY_STARTS = { 0f, 0.15f, 0.3f };

        public static SkiAudio Ensure(SkiViewGame g)
        {
            if (Instance == null)
            {
                var b = Resources.Load<SkiAudioBank>("SkiViewAudio/Bank");
                if (b == null) { Debug.LogWarning("[SkiView] audio: Resources/SkiViewAudio/Bank missing, audio off"); return null; }
                var go = new GameObject("SkiAudio"); DontDestroyOnLoad(go);
                Instance = go.AddComponent<SkiAudio>(); Instance.bank = b; Instance.Setup();
            }
            Instance.Attach(g);
            return Instance;
        }
        static float Db(float db) => db <= -79f ? 0f : Mathf.Pow(10f, db / 20f);
        static float SmoothEnv(float cur, float target, float dt, float attackSec, float releaseSec)
        {
            float tau = target > cur ? attackSec : releaseSec;
            float k = 1f - Mathf.Exp(-dt / Mathf.Max(1e-3f, tau));
            return cur + (target - cur) * k;
        }
        AudioSource Src(string name, bool is3D, float min, float max, float doppler, int pri)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = is3D ? 1f : 0f; s.minDistance = min; s.maxDistance = max;
            s.rolloffMode = AudioRolloffMode.Logarithmic; s.dopplerLevel = doppler; s.priority = pri; return s;
        }
        AudioSource Loop(string name, string id, bool is3D, float min, float max, float doppler, int pri)
        {
            var s = Src(name, is3D, min, max, doppler, pri); var e = bank.Get(id); if (e == null) return s;
            s.clip = e.clip; s.loop = true; s.volume = 0f; return s;
        }
        void Setup()
        {
            idle = Loop("EngineIdle", "boat_idle_loop", true, 6, 150, 0f, 20);
            idleOn = Loop("EngineIdleOnboard", "boat_idle_onboard_loop", true, 2, 60, 0f, 20); idleOn.spatialBlend = 0.3f;
            idleDrv = Loop("EngineIdleDriver", "boat_engine_idle_driver_loop", true, 2, 60, 0f, 20); idleDrv.spatialBlend = 0.3f;   // pass 4: layer under the onboard idle (boat cam)
            // pass 8 (T13 §10.1): three RPM layers replace EngineCruise; falls back to the v8 cruise loop if the bank was not rebuilt
            rpmLo = Loop("EngineRpmLow", "boat_engine_rpm_low_loop", true, 8, 250, 0.85f, 15);
            cruise = Loop("EngineRpmMid", "boat_engine_rpm_mid_loop", true, 8, 250, 0.85f, 15);
            rpmHi = Loop("EngineRpmHigh", "boat_engine_rpm_high_loop", true, 8, 250, 0.85f, 15);
            rpmPres = Loop("EngineRpmPresence", "boat_engine_rpm_high_presence_loop", true, 8, 250, 0.85f, 16);   // pass 10: brightness for the slowed high layer, 24-30 mph
            engineDist = Loop("EngineDistant", "boat_engine_distant_loop", true, 16, 400, 0.6f, 24);              // 6d2n: filtered open-water V8 distant bed
            rpmLayers = rpmLo.clip != null && cruise.clip != null && rpmHi.clip != null;
            if (!rpmLayers) { Debug.LogWarning("[SkiView] audio: rpm layers missing from Bank, using boat_cruise_v8_loop"); cruise = Loop("EngineCruise", "boat_cruise_v8_loop", true, 8, 250, 0.85f, 15); }
            trickSlide = Loop("TrickSlide", "skier_trick_slide_loop", true, 3, 60, 0f, 40);
            roosterSpray = Loop("RoosterRoar", "skier_rooster_roar_loop", true, 3, 75, 0f, 38);                   // 6d2n: continuous pressurized carve/rooster bed
            ropeTensionLoop = Loop("RopeTension", "skier_rope_tension_loop", true, 3, 55, 0f, 36);                // 6d2n: continuous taut towline texture
            wake = Loop("WakeHiss", "boat_wake_loop", true, 4, 60, 0f, 40);
            hull = Loop("HullSlap", "boat_hull_slap_loop", true, 3, 30, 0f, 60);
            floatLap = Loop("FloatLap", "skier_float_lap_loop", true, 2, 25, 0f, 60);
            wind = Loop("SpeedWind", "skier_flight_wind_loop", false, 1, 10, 0f, 70);
            music = Loop("MenuMusic", "music_menu_loop", false, 1, 10, 0, 10); music.ignoreListenerPause = true;   // pass 19: title / pause / lake select / results bed
            title = Loop("TitleMusic", "music_title_loop", false, 1, 10, 0, 10); title.ignoreListenerPause = true;   // pass 7: new main-menu loop (Src -4)
            ambA = Src("AmbientA", false, 1, 10, 0, 50); ambB = Src("AmbientB", false, 1, 10, 0, 50);
            boatPosSrcs = new[] { idle, idleOn, idleDrv, cruise, rpmLo, rpmHi, rpmPres, engineDist, hull };
            engineLoopSrcs = new[] { idle, idleOn, idleDrv, cruise, rpmLo, rpmHi, rpmPres, wake, hull };
            dopplerSrcs = new[] { cruise, rpmLo, rpmHi, rpmPres };
            ambSrcs = new[] { ambA, ambB };
            for (int i = 0; i < 10; i++) pool3.Add(Src("Sfx3D_" + i, true, 4, 120, 0, 30));
            for (int i = 0; i < 3; i++) poolSpray.Add(Src("Spray3D_" + i, true, 3, 75, 0, 160));                  // 6d2n: 3-voice cap, priority 160 (never steals engine/rope/landing)
            for (int i = 0; i < 5; i++) { var s = Src("Sfx2D_" + i, false, 1, 10, 0, 128); s.ignoreListenerPause = true; pool2.Add(s); }
            for (int i = 0; i < 2; i++) poolPA.Add(Src("PA2D_" + i, false, 1, 10, 0, 32));                         // Wave 3 §4: announcer never stolen by spray
            crowdSwellLoop = Loop("CrowdSwellPass", "amb_crowd_swell_pass_loop", false, 1, 10, 0, 40);            // Wave 3: tournament pass swell (silent if not in Bank)
            SkiFeatureFlags.EnsureLoaded();
            started = Application.platform != RuntimePlatform.WebGLPlayer;
            PickSetup();   // SOL v4: Pick sets resolved once against the Bank
        }
        void Attach(SkiViewGame g)
        {
            game = g; modePrev = g.mode; jPrev = g.jphase; crossPrev = g.sim != null ? g.sim.wakeCrossings : 0; skipPrev = g.SkipCount;
            buoysPrev = 0f; gatesPrev = false; camModeInit = false;
            sprayEnv = 0f; roosterEnv = 0f; ropeLoadEnv = 0f; ropeLoadPrev = 0f; ropeWasSlack = true; skierLoad = 0f;
            if (lakePrev != g.lakeId) { lakePrev = g.lakeId; StartAmbient(g.ambientClip); }
            if (started && g.mode == SkiViewGame.Mode.DeepStart) ThrottleUp();
        }
        void Awake() { Instance = this; }
        void OnDestroy() { WallUnhook125(); if (Instance == this) Instance = null; }
        void OnDisable() { WallUnhook125(); }   // SOL WALLAUDIO: re-hooked lazily in Wall125() once enabled again
        void OnApplicationPause(bool p) { AudioListener.pause = p; }

        // ---------- one-shots ----------
        bool Cool(string id, float s) { float t; if (cool.TryGetValue(id, out t) && Time.unscaledTime < t) return false; cool[id] = Time.unscaledTime + s; return true; }
        static AudioSource Free(List<AudioSource> pool) { AudioSource best = pool[0]; for (int i = 0; i < pool.Count; i++) { var s = pool[i]; if (!s.isPlaying) return s; if (s.time > best.time) best = s; } return best; }
        static float ReadyLen(AudioClip c) => c != null && c.loadState == AudioDataLoadState.Loaded ? c.length : 0f;
        AudioSource PlayFromPool(List<AudioSource> pool, string id, Vector3? at, float srcDb, float group, float pitch, float jitter, float startTime, float cooldown)
        {
            if (!started || bank == null) return null;
            if (cooldown > 0f && !Cool(id, cooldown)) return null;
            var e = bank.Get(id); if (e == null || e.clip == null) return null;
            var s = Free(pool);
            s.clip = e.clip; s.loop = false; s.pitch = pitch * (1f + Random.Range(-jitter, jitter));
            s.volume = Mathf.Clamp01(Db(srcDb + group)); if (at.HasValue) s.transform.position = at.Value;
            float cl = ReadyLen(e.clip); s.time = cl > 0.06f ? Mathf.Clamp(startTime, 0f, cl - 0.05f) : 0f; s.Play(); return s;
        }
        public AudioSource Play(string id, Vector3? at, float srcDb, float group, float pitch = 1f, float jitter = 0f, float startTime = 0f, float cooldown = 0f)
            => PlayFromPool(at.HasValue ? pool3 : pool2, id, at, srcDb, group, pitch, jitter, startTime, cooldown);
        AudioSource PlaySpray(string id, Vector3 at, float srcDb, float group, float pitch = 1f, float jitter = 0f, float startTime = 0f, float cooldown = 0f)
            => PlayFromPool(poolSpray, id, at, srcDb, group, pitch, jitter, startTime, cooldown);

        // pass 19: ?mute=boat,skier,amb,ui,music and ?solo=<group> (James's captures)
        // Listed() splits and lowercases the mute string. Cache the five group offsets once.
        void EnsureMuteCache()
        {
            if (muteCached) return;
            muteCached = true;
            muteBoat = MuteDb("boat"); muteSkier = MuteDb("skier"); muteAmb = MuteDb("amb"); muteUi = MuteDb("ui"); muteMusic = MuteDb("music");
        }
        static float MuteDb(string g) => (SkiViewArgs.Has("solo") && SkiViewArgs.Get("solo") != g) || SkiViewArgs.Listed("mute", g) || SkiViewArgs.Listed("mute", "all") ? -80f : 0f;
        float GBoat { get { EnsureMuteCache(); return -3f + camBoat + dBoat + muteBoat + Snap(SkiAudioSnapshots.BOAT); } }
        float GSkier { get { EnsureMuteCache(); return camSkier + dSkier + muteSkier + Snap(SkiAudioSnapshots.SKIER); } }
        float GAmb { get { EnsureMuteCache(); return -6f + camAmb + dAmb + muteAmb + Snap(SkiAudioSnapshots.AMB); } }
        float GUI { get { EnsureMuteCache(); return -4f + muteUi + Snap(SkiAudioSnapshots.UI); } }
        float GMusic { get { EnsureMuteCache(); return -2f + dMusic + muteMusic + Snap(SkiAudioSnapshots.MUSIC); } }
        float GPA { get { EnsureMuteCache(); return -2f + muteAmb + Snap(SkiAudioSnapshots.PA); } }   // Wave 3 PA_Crowd group (base -2 dB)
        float Snap(int g) => snapsOn ? snaps.Offset(g) : 0f;
        bool Has(string id) { var e = bank != null ? bank.Get(id) : null; return e != null && e.clip != null; }
        public void UiClick() { ui = (ui + 1 + Random.Range(0, 3)) % 4; Play(UI_CLICKS[ui], null, -10f, GUI, 1f, 0.03f, 0f, 0.05f); }
        public void UiConfirm() => Play("ui_confirm", null, -9f, GUI, 1f, 0.02f, 0f, 0.15f);
        public void UiBack() => Play("ui_back", null, -9f, GUI, 1f, 0f, 0f, 0.15f);
        void Duck(float boat, float skier, float amb, float music, float hold, float release)
        {
            dBoat = Mathf.Min(dBoat, boat); dSkier = Mathf.Min(dSkier, skier); dAmb = Mathf.Min(dAmb, amb); dMusic = Mathf.Min(dMusic, music);
            duckBoat = boat; duckSkier = skier; duckAmb = amb; duckMusic = music; duckUntil = Time.time + hold; duckRelease = release;
        }

        static float TargetDoppler(SkiViewGame.CamMode cm)
        {
            // Miles 6d2n §3: CloseChase / Broadcast / FirstPerson use 0 Doppler on engine/spray/wake; wide/shore views keep 0.85
            if (cm == SkiViewGame.CamMode.Broadcast || cm == SkiViewGame.CamMode.CloseChase || cm == SkiViewGame.CamMode.FirstPerson) return 0f;
            return 0.85f;
        }
        void SetDoppler(float level)
        {
            for (int i = 0; i < dopplerSrcs.Length; i++) if (dopplerSrcs[i] != null) dopplerSrcs[i].dopplerLevel = level;
            if (idle != null) idle.dopplerLevel = level * 0.5f;
            if (engineDist != null) engineDist.dopplerLevel = level * 0.7f;
        }
        static void DriveLoop(AudioSource s, float vol, float pitch)
        {
            if (s == null || s.clip == null) return;
            s.volume = vol; s.pitch = pitch;
            if (vol > 0.001f) { if (!s.isPlaying) { s.time = Random.Range(0f, s.clip.length * 0.85f); s.Play(); } }
            else if (s.isPlaying) s.Stop();
        }

        void ThrottleUp()
        {
            bool onboard = game.camMode == SkiViewGame.CamMode.Broadcast;
            throttleSrc = onboard ? Play("boat_throttle_up_onboard", game.BoatPos, -1.2f, GBoat, 1f, 0.02f, 3.0f, 2f) : Play("boat_throttle_up", game.BoatPos, 0f, GBoat, 1f, 0.02f, 0f, 2f);
            throttleUpT = Time.time; rpm01 = Mathf.Max(rpm01, 0.6f);
            Play("boat_gear_clunk", game.BoatPos, -4f, GBoat, 1f, 0.03f, 0f, 1f);
            Play("skier_rope_tug", game.SkierPos, -4f, GSkier, 1f, 0.05f, 0f, 0.5f);
            Play("skier_dws_rope_tension", game.SkierPos, 4f, GSkier, 1f, 0.04f, 0f, 0.5f);   // pass 4: +4 dB source boost
            PlaySpray("skier_dws_splash", game.SkierPos, 0f, GSkier, 1f, 0.04f, 0f, 0.5f);
            plowT = Time.time + 0.9f; planingAt = Time.time + 1.8f;
        }

        // ---------- per frame ----------
        void LateUpdate()
        {
            SkiViewGcTrace.Begin("SkiView.Audio");
            LateUpdateAudio();
            SkiViewGcTrace.End("SkiView.Audio");
        }

        Camera AudioCam()
        {
            if (game != null && game.cam != null) return game.cam;
            if (audioCam == null) audioCam = Camera.main;
            return audioCam;
        }

        void LateUpdateAudio()
        {
            if (game == null || bank == null) return;
            if (!started)
            {
                if (Input.anyKeyDown || Input.touchCount > 0 || Input.GetMouseButtonDown(0))
                { started = true; StartAmbient(game.ambientClip); if (game.mode == SkiViewGame.Mode.DeepStart || game.mode == SkiViewGame.Mode.Turn) ThrottleUp(); }
                else return;
            }
            float dt = Time.deltaTime; Vector3 bp = game.BoatPos, sp = game.SkierPos;
            for (int i = 0; i < boatPosSrcs.Length; i++) boatPosSrcs[i].transform.position = bp;
            trickSlide.transform.position = sp;
            roosterSpray.transform.position = sp;
            ropeTensionLoop.transform.position = Vector3.Lerp(sp, bp, 0.25f);
            wake.transform.position = bp - game.BoatFwd * 2.5f; floatLap.transform.position = sp;
            // camera offsets (§0.4), blended
            var cm = game.camMode; float tb = 0, ts = 0, ta = 0;
            if (cm == SkiViewGame.CamMode.CloseChase) { tb = -1; ts = 2; } else if (cm == SkiViewGame.CamMode.FirstPerson) { tb = -3; ts = 4; ta = -2; } else if (cm == SkiViewGame.CamMode.Broadcast) { tb = 3; ts = -3; ta = -2; }
            float kc = 1f - Mathf.Exp(-dt / 0.35f); camBoat += (tb - camBoat) * kc; camSkier += (ts - camSkier) * kc; camAmb += (ta - camAmb) * kc;
            if (!camModeInit) { camModeInit = true; camModePrev = cm; SetDoppler(TargetDoppler(cm)); }
            else if (cm != camModePrev) { camModePrev = cm; SetDoppler(0f); dopplerRestoreAt = Time.time + 0.1f; }
            // ducks release
            if (Time.time > duckUntil) { float kr = dt / Mathf.Max(0.1f, duckRelease) * 8f; dBoat = Mathf.MoveTowards(dBoat, 0, kr); dSkier = Mathf.MoveTowards(dSkier, 0, kr); dAmb = Mathf.MoveTowards(dAmb, 0, kr); dMusic = Mathf.MoveTowards(dMusic, 0, kr); }
            Snapshots(dt);
            Events(sp, bp);
            Skier(dt, sp);
            Wall125(dt, sp);   // SOL WALLAUDIO (turn-wall spray audio, after Skier so the carve gate sees this frame's wall)
            Engine(dt, cm, bp);
            Ambient(dt);
            Music(dt); Birds(); SfxArg(); PassBy(); ShowPA(); Pending(); PaQueue(); CrowdSwell(dt);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            DevCueHook();   // SOL v4 DEV HOOK (DevCue: Stumble / Crest + W1CUT dev force); not in release builds
#endif
        }

        // ---------- pass 19: menu music, shore birds, tournament PA / scoreboard / applause ----------
        void Music(float dt)
        {
            if (music == null || music.clip == null) return;
            bool titleOpen = SkiView.UI.SkiViewUI.Instance?.TitleOpen ?? false;
            if (title != null && title.clip != null)
            {   // pass 7: the title screen gets music_title_loop (Src -4), every other menu keeps music_menu_loop (Src -5.3)
                float tt = titleOpen ? Db(-4f + GMusic) : 0f;
                title.volume = Mathf.MoveTowards(title.volume, tt, Time.unscaledDeltaTime / (titleOpen ? 1.0f : 0.8f) * Mathf.Max(Db(-4f + GMusic), 0.05f));
                if (title.volume > 0f && !title.isPlaying) title.Play(); else if (title.volume <= 0f && title.isPlaying && !titleOpen) title.Pause();
            }
            else titleOpen = false;
            if (musicArg < 0) musicArg = SkiViewArgs.On("music") ? 1 : 0;
            bool want = (!titleOpen && (SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false)) || musicArg == 1;
            float target = want ? Db(-5.3f + GMusic) : 0f;
            music.volume = Mathf.MoveTowards(music.volume, target, Time.unscaledDeltaTime / (want ? 1.0f : 0.8f) * Mathf.Max(Db(-5.3f + GMusic), 0.05f));
            if (music.volume > 0f && !music.isPlaying) music.Play(); else if (music.volume <= 0f && music.isPlaying && !want) music.Pause();
        }
        static readonly Dictionary<string, string[]> BIRDS = new Dictionary<string, string[]>
        {
            { "marrowind", new[] { "amb_bird_sandhill_crane", "amb_bird_osprey", "amb_bird_anhinga" } },
            { "heronmarsh", new[] { "amb_bird_sandhill_crane", "amb_bird_osprey", "amb_bird_anhinga" } },
            { "villaserena", new[] { "amb_bird_sandhill_crane" } }, { "harrowpond", new[] { "amb_bird_osprey" } },
        };
        static readonly Dictionary<string, float> BIRD_DB = new Dictionary<string, float> { { "amb_bird_sandhill_crane", -9.1f }, { "amb_bird_osprey", -15f }, { "amb_bird_anhinga", -17f } };
        void Birds()
        {
            if (game == null || !BIRDS.TryGetValue(game.lakeId, out var ids)) return;
            if (birdAt < 0f) { birdAt = Time.time + Random.Range(20f, 60f); return; }
            if (Time.time < birdAt) return; birdAt = Time.time + Random.Range(45f, 120f);
            var cam = AudioCam(); if (cam == null) return;
            float a = Random.Range(0f, Mathf.PI * 2f); Vector3 at = cam.transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(90f, 180f); at.y = 6f;
            string id = ids[Random.Range(0, ids.Length)]; var s = Play(id, at, BIRD_DB[id], GAmb, 1f, 0.03f);
            if (s != null) { s.minDistance = 20f; s.maxDistance = 400f; }
        }
        bool sfxDone; float sfxNext;
        void SfxArg()
        {   // ?sfx=<bank id>[&repeat=<s>]: audition one bank sound (2D, its Target level) for level checks
            if (!sfxArgRead) { sfxArgRead = true; sfxArg = SkiViewArgs.Get("sfx"); }
            string id = sfxArg; if (id == null || (sfxDone && SkiViewArgs.F("repeat", 0f) <= 0f) || Time.time < sfxNext) return;
            var e = bank.Get(id); if (e == null) { sfxDone = true; return; }
            Play(id, null, Mathf.Min(0f, -20f - e.lufs), 0f); sfxDone = true; sfxNext = Time.time + Mathf.Max(0.5f, SkiViewArgs.F("repeat", 0f));
        }
        const float EdgeTrim = 5f;   // James: skier_edge_change sits +5 dB over the skier group
        float paAt = -1f;
        void ShowPA()
        {   // audio pass 3: distant show-PA announcement now and then at the tournament / show lakes
            if (game == null || !(Tournament || game.lakeId == "marrowind")) return;
            if (paAt < 0f) { paAt = Time.time + Random.Range(40f, 90f); return; }
            if (Time.time < paAt) return; paAt = Time.time + Random.Range(90f, 180f);
            Play("amb_show_pa_announce", null, -14f, GAmb, 1f, 0f, 0f, 60f);
        }
        bool jcPrev; float passbyCool = -1f;
        void PassBy()
        {   // §1: BoatPassClose - the jump shore camera cuts in, the boat roars past it (baked Doppler; peak ~22 s into the clip)
            if (game == null) return; bool on = game.JumpCamOn;
            var passCam = AudioCam();
            if (on && !jcPrev && Time.time > passbyCool && passCam != null)
            {
                var cam = passCam.transform.position; var bp = game.BoatPos; float d = Vector3.Distance(cam, bp), v = Mathf.Max(game.BoatSpeed, 5f);
                var s = Play("boat_passby_fast", cam + (bp - cam).normalized * 10f, -0.3f, GBoat, 1f, 0f, Mathf.Max(0f, 22f - d / v), 30f);   // pass 8/9: Src -6.1 -> -0.3 (pass-9 file, CPA loudness matched)
                if (s != null) { s.minDistance = 10f; s.maxDistance = 250f; s.dopplerLevel = 0f; }
                passbyCool = Time.time + 30f;
            }
            jcPrev = on;
            // pass 8: BoatPassDistant when the title screen opens (fixed, distant camera)
            bool tOpen = SkiView.UI.SkiViewUI.Instance?.TitleOpen ?? false;
            var titleCam = AudioCam();
            if (tOpen && !titlePrev && titleCam != null) { var cam = titleCam.transform.position; var bp = game.BoatPos; BoatPassDistant(bp, Vector3.Distance(cam, bp) / Mathf.Max(game.BoatSpeed, 5f)); }
            titlePrev = tOpen;
        }
        /// <summary>Pass 8 (§1 BoatPassDistant): distant boat passby, Src -6.1 (pass 9 file), baked Doppler (closest approach ~20 s into the clip).
        /// TODO caller: lake intro flyover and NextLake load-in should call this with the boat's closest-approach point and the seconds until it.</summary>
        public void BoatPassDistant(Vector3 cpaPoint, float tCPA)
        {
            var s = Play("boat_passby", cpaPoint, -6.1f, GBoat, 1f, 0f, Mathf.Max(0f, 20f - tCPA), 30f);
            if (s != null) { s.minDistance = 15f; s.maxDistance = 400f; s.dopplerLevel = 0f; }
        }
        bool Tournament => game != null && game.lakeId == "saltwhite";

        static float Lerp(float[] xs, float[] ys, float x)
        {
            if (x <= xs[0]) return ys[0]; for (int i = 1; i < xs.Length; i++) if (x <= xs[i]) return Mathf.Lerp(ys[i - 1], ys[i], (x - xs[i - 1]) / (xs[i] - xs[i - 1])); return ys[ys.Length - 1];
        }
        static readonly float[] MPH = { 0, 3, 6, 10, 14, 20, 30, 34, 36 };
        static readonly float[] IDLE_V = { 0, 0, 0, -6, -40, -40, -40, -40, -40 }, IDLE_P = { 0.95f, 1.0f, 1.05f, 1.12f, 1.15f, 1.15f, 1.15f, 1.15f, 1.15f };
        static readonly float[] CRU_V = { -40, -40, -40, -12, -4, -1, 0, 0, 0 }, CRU_P = { 0.74f, 0.74f, 0.74f, 0.78f, 0.84f, 0.90f, 0.97f, 1.0f, 1.02f };
        // pass 9 (T13 §10.1 rev 9): one rpm curve drives all layers, pitch = rpm / layer native rpm (low 2696, mid 3370, high 4811),
        // so the firing orders line up through the crossfades; the new high layer is its own high-load V8, mid hands over 24-34 mph
        static readonly float[] RMPH = { 0, 3, 6, 10, 14, 18, 20, 24, 26, 30, 34, 36 };
        static readonly float[] RPM = { 2793, 2793, 2793, 2944, 3170, 3321, 3397, 3502, 3650, 4100, 4650, 4900 };
        const float NAT_LO = 2696f, NAT_MID = 3370f, NAT_HI = 4811f;
        static readonly float[] LO_V = { -40, -40, -20, -3, 0, -2, -6, -40, -40, -40, -40, -40 };
        static readonly float[] MID_V = { -40, -40, -40, -40, -14, -3, 0, 0, -0.5f, -5, -22, -40 };
        static readonly float[] HI_V = { -40, -40, -40, -40, -40, -40, -40, -13, -4, 0, 1, 1.5f };   // pass 10: +1 / +1.5 at 34 / 36 mph
        // pass 10: presence layer (excited 2-9 kHz top of the high layer) at the high-layer pitch, only where the high layer plays slow
        static readonly float[] PRES_V = { -40, -40, -40, -40, -40, -40, -40, -24, -15, -19, -40, -40 };
        static readonly float[] WAKE_V = { -40, -40, -40, -20, -12, -4, -1, 0, 0 }, WAKE_P = { 0.88f, 0.88f, 0.88f, 0.88f, 0.92f, 0.95f, 0.98f, 1.0f, 1.01f };
        static readonly float[] HULL_V = { 0, -3, -12, -40, -40, -40, -40, -40, -40 };
        void Engine(float dt, SkiViewGame.CamMode cm, Vector3 bp)
        {
            if (dopplerRestoreAt > 0f && Time.time >= dopplerRestoreAt) { dopplerRestoreAt = -1f; SetDoppler(TargetDoppler(cm)); }
            float v = game.BoatSpeed, mph = v * 2.237f;
            float speed01 = Mathf.Clamp(mph / 34f, 0f, 1.15f);
            bool dws = game.mode == SkiViewGame.Mode.DeepStart; bool sink = game.mode == SkiViewGame.Mode.Sink;
            float demand = dws ? 1f : sink ? 0.12f : 0f;
            // Zero Off / PerfectPass pylon-load governor surge when the skier loads the line in Pass or Jump
            float skierPull = (game.mode == SkiViewGame.Mode.Pass || game.mode == SkiViewGame.Mode.Jump) ? ropeLoadEnv : 0f;
            skierLoad = SmoothEnv(skierLoad, skierPull, dt, 0.12f, 0.35f);
            float want = Mathf.Max(speed01 + 0.04f * skierLoad, demand);
            rpm01 = Mathf.SmoothDamp(rpm01, want, ref rpmVel, want > rpm01 ? 0.15f : 0.6f);
            float accel = (v - lastSpeed) / Mathf.Max(1e-3f, dt); lastSpeed = v;
            loadBump = Mathf.MoveTowards(loadBump, accel > 1f && game.mode == SkiViewGame.Mode.Turn ? 1f : 0f, dt / 0.8f);
            bool chop = sink || (!dws && accel < -1.2f);
            offThrottle = Mathf.MoveTowards(offThrottle, chop ? 1f : 0f, dt / 0.3f);
            float m = rpm01 * 34f; bool onboard = cm == SkiViewGame.CamMode.Broadcast;
            float idleDb = Lerp(MPH, IDLE_V, m), idleP = Lerp(MPH, IDLE_P, m);
            if (throttleUpT > 0f && Time.time - throttleUpT < 0.8f) idleDb = Mathf.Lerp(idleDb, -40f, (Time.time - throttleUpT) / 0.8f);
            idle.volume = Mathf.MoveTowards(idle.volume, onboard ? 0f : Db(-6f + idleDb + GBoat), dt / 0.7f); idle.pitch = idleP;
            idleOn.volume = Mathf.MoveTowards(idleOn.volume, onboard ? Db(-4f + idleDb + GBoat) : 0f, dt / 0.7f); idleOn.pitch = idleP;
            idleDrv.volume = Mathf.MoveTowards(idleDrv.volume, onboard ? Db(-10f + idleDb + GBoat) : 0f, dt / 0.7f); idleDrv.pitch = idleP;
            float bend = 0.04f * loadBump + 0.025f * skierLoad - 0.06f * offThrottle;
            float loadDb = 2f * loadBump + 1.5f * skierLoad;
            float rpm = Lerp(RMPH, RPM, m);
            if (rpmLayers)
            {
                rpmLo.volume = Db(-4f + Lerp(RMPH, LO_V, m) + loadDb + GBoat); rpmLo.pitch = rpm / NAT_LO + bend;
                cruise.volume = Db(-4f + Lerp(RMPH, MID_V, m) + loadDb + GBoat); cruise.pitch = rpm / NAT_MID + bend;
                rpmHi.volume = Db(-4f + Lerp(RMPH, HI_V, m) + loadDb + GBoat); rpmHi.pitch = rpm / NAT_HI + bend;
                if (rpmPres.clip != null) { rpmPres.volume = Db(-4f + Lerp(RMPH, PRES_V, m) + loadDb + GBoat); rpmPres.pitch = rpmHi.pitch; }
            }
            else { cruise.volume = Db(-4f + Lerp(MPH, CRU_V, m) + loadDb + GBoat); cruise.pitch = Lerp(MPH, CRU_P, m) + bend; }
            // 6d2n: filtered open-water distant V8 layer crossfades in when camera is far from the boat (>28 m -> 75 m)
            var engCam = AudioCam();
            float camDist = engCam != null ? Vector3.Distance(engCam.transform.position, bp) : 0f;
            float dist01 = !onboard && m > 8f ? Mathf.InverseLerp(28f, 75f, camDist) : 0f;
            DriveLoop(engineDist, SkiFeatureFlags.A6Loops && dist01 > 0.02f ? Db(Mathf.Lerp(-24f, -6f, dist01) + GBoat) : 0f, rpm / NAT_MID + bend);
            // Wake & hull stay strictly on hull speed (speed01 / mph), decoupled from engine rpm01
            wake.volume = Db(-8f + Lerp(MPH, WAKE_V, mph) + GBoat); wake.pitch = Lerp(MPH, WAKE_P, mph);
            hull.volume = Db(-8.9f + Lerp(MPH, HULL_V, mph) + (onboard ? 4f : 0f) + GBoat);
            for (int i = 0; i < engineLoopSrcs.Length; i++)
            {
                var s = engineLoopSrcs[i];
                if (!s.isPlaying && s.clip != null) { float cl = ReadyLen(s.clip); if (cl > 0.1f) s.time = Random.Range(0f, cl * 0.9f); s.Play(); }
            }
            // the throttle-up one-shot fades out 3.0 -> 4.5 s after its trigger (onboard 3.5 -> 5.0)
            if (throttleSrc != null && throttleSrc.isPlaying && throttleUpT > 0f)
            {
                float a = Time.time - throttleUpT, f0 = onboard ? 3.5f : 3.0f; if (a > f0) throttleSrc.volume = Mathf.Max(0f, throttleSrc.volume - dt / 1.5f * Db(GBoat)); throttleSrc.transform.position = bp;
            }
        }
        static readonly float[] SHEET = { 0, 0.10f, 0.25f, 0.40f, 0.60f, 0.85f }, SHEET_V = { -40, -22, -14, -8, -4, 0 };
        static readonly float[] SKMPH = { 15, 25, 34, 45, 55 }, SKP = { 0.90f, 0.95f, 1.0f, 1.04f, 1.08f };
        void Skier(float dt, Vector3 sp)
        {
            var sim = game.sim;
            float speed = game.SkierSpeed, smph = speed * 2.237f, sp01 = Mathf.InverseLerp(4f, 16f, speed);
            float edge = Mathf.Clamp01(game.SprayEdge);
            float carve = sim != null ? Mathf.Clamp01(Mathf.Abs(sim.omega) / 1.6f) : 0f;
            bool sprayOn = !game.JumpGearOn && game.mode != SkiViewGame.Mode.Fallen && game.mode != SkiViewGame.Mode.Sink && game.SkierDepth < 0.4f && game.mode != SkiViewGame.Mode.Jump;
            float sheet = sprayOn ? sp01 * Mathf.Clamp01(Mathf.Pow(edge, 1.5f) * 0.6f + carve * 0.9f) : 0f;
            float rooster = sprayOn ? sp01 * Mathf.Clamp01(0.25f * edge + 0.75f * Mathf.Max(sheet, carve)) : 0f;

            // Continuous pressurized rooster-tail / carving spray envelope (attack 80 ms, release 350 ms)
            sprayEnv = SmoothEnv(sprayEnv, sheet, dt, 0.08f, 0.35f);
            roosterEnv = SmoothEnv(roosterEnv, rooster, dt, 0.08f, 0.35f);
            float basePitch = Lerp(SKMPH, SKP, smph);
            DriveLoop(roosterSpray, SkiFeatureFlags.A6Loops && roosterEnv > 0.03f ? Db(Lerp(SHEET, SHEET_V, roosterEnv) - 2f + GSkier) : 0f, basePitch * (0.94f + 0.14f * edge));

            // Crisp edge-bite spray accent in the 3-voice spray pool (priority 160). Store SOL WALLAUDIO wins: while the turn wall is open the
            // onset accent is deferred and played at WallEnd (Wall125), exactly as the 211 store build.
            bool onset = sprayOn && sprayPrev < 0.25f && sheet >= 0.25f;
            if (onset && WallGate125) { carveDeferred125 = true; carveDb125 = Lerp(SHEET, SHEET_V, sheet); carvePitch125 = basePitch; }   // SOL WALLAUDIO: wall open, play it at WallEnd
            else if (onset || (sprayOn && sheet >= 0.45f && sheet - sprayPrev > 0.12f))
            {   // SOL v4: same 0.55 s key as v3, then a carve_spray variant
                float st = SPRAY_STARTS[Random.Range(0, SPRAY_STARTS.Length)];
                if (Cool(CarveBase, 0.55f)) PlaySpray(pickCarve.Next(), sp, Lerp(SHEET, SHEET_V, sheet), GSkier, basePitch, 0.05f, st, 0f);
            }
            sprayPrev = sheet;

            // Taut rope-tension continuous bed (skier_rope_tension_loop) + buoy-exit load-up snap (skier_rope_tug)
            float ropeTarget = 0f;
            if (game.mode == SkiViewGame.Mode.Pass && sim != null && game.SkierDepth < 0.4f)
            {
                if (sim.theta * sim.omega < 0f)
                {
                    float cent = Mathf.Clamp01((sim.omega * sim.omega * sim.Radius) / 42f);
                    float leanC = Mathf.Clamp01(Mathf.Abs(sim.lean));
                    ropeTarget = Mathf.Clamp01(0.60f * cent + 0.40f * leanC) * (1f - 0.5f * sim.Stretch01);
                }
                else ropeTarget = 0.12f * Mathf.Clamp01(Mathf.Abs(sim.omega) / 1.5f);
            }
            else if (game.mode == SkiViewGame.Mode.DeepStart) ropeTarget = Mathf.Clamp01(game.Throttle * 0.85f);
            else if (game.mode == SkiViewGame.Mode.Jump && game.jphase != SkiViewGame.JPhase.Flight && game.jphase != SkiViewGame.JPhase.Landing)
                ropeTarget = !float.IsNaN(game.JumpCutT) ? 0.85f : 0.35f;

            ropeLoadEnv = SmoothEnv(ropeLoadEnv, ropeTarget, dt, 0.06f, 0.22f);
            if (game.mode == SkiViewGame.Mode.Pass)
            {
                if (ropeLoadEnv < 0.25f) ropeWasSlack = true;
                else if (ropeWasSlack && ropeLoadEnv >= 0.52f && ropeLoadEnv > ropeLoadPrev + 0.02f)
                {
                    ropeWasSlack = false;
                    float snapInt = Mathf.Clamp01((ropeLoadEnv - 0.45f) / 0.55f);
                    Play("skier_rope_tug", sp, Mathf.Lerp(-6f, 1f, snapInt), GSkier, Mathf.Lerp(0.96f, 1.10f, snapInt), 0.04f, 0f, 0.55f);
                    SkiHaptics.RopeSnap(snapInt);
                }
            }
            else ropeWasSlack = true;
            float ropeVol = SkiFeatureFlags.A6Loops && ropeLoadEnv > 0.15f ? Db(Mathf.Lerp(-24f, -4f, Mathf.InverseLerp(0.15f, 1f, ropeLoadEnv)) + GSkier) : 0f;
            RopeLoopPick(ropeVol);   // SOL v4: rope_tension_loop variant on each (re)start
            DriveLoop(ropeTensionLoop, ropeVol, Mathf.Lerp(0.94f, 1.10f, ropeLoadEnv));
            ropeLoadPrev = ropeLoadEnv;

            // floating skier lap (sink / fallen after 1.6 s)
            bool floating = (game.mode == SkiViewGame.Mode.Sink && game.SkierDepth > 0.4f) || (game.mode == SkiViewGame.Mode.Fallen);
            floatLap.volume = Mathf.MoveTowards(floatLap.volume, floating ? Db(-10.2f + GSkier) : 0f, dt / (floating ? 1f : 0.5f));
            if (floatLap.volume > 0f && !floatLap.isPlaying && floatLap.clip != null) floatLap.Play(); else if (floatLap.volume <= 0f && floatLap.isPlaying) floatLap.Stop();
            // speed wind: jump flight, and first person at speed
            bool flight = game.jphase == SkiViewGame.JPhase.Flight; float windDb = flight ? -14f : game.camMode == SkiViewGame.CamMode.FirstPerson ? -14f - 18f * (1f - sp01) : -80f;
            wind.volume = Mathf.MoveTowards(wind.volume, Db(windDb + GSkier), dt / 0.3f);
            if (wind.volume > 0f && !wind.isPlaying && wind.clip != null) wind.Play(); else if (wind.volume <= 0f && wind.isPlaying) wind.Stop();
            // plow rush in the DWS rise
            if (plowT > 0f && Time.time >= plowT) { plowT = -1f; plowSrc = PlaySpray("skier_plow_rush", sp, -2.4f, GSkier, 1f, 0.03f); }
            if (plowSrc != null && plowSrc.isPlaying) { plowSrc.transform.position = sp; if (game.mode != SkiViewGame.Mode.DeepStart) plowSrc.volume = Mathf.Max(0f, plowSrc.volume - dt / 0.3f); }
            if (sinkPlungeAt > 0f && Time.time >= sinkPlungeAt) { sinkPlungeAt = -1f; PlaySpray("skier_splash_fall", sp, -10.6f, GSkier, 0.9f, 0.02f); }
            if (washAt > 0f && Time.time >= washAt) { washAt = -1f; var washCam = AudioCam(); if (game.camMode != SkiViewGame.CamMode.FirstPerson) Play("boat_wake_shore_wash", washCam != null ? washCam.transform.position + washCam.transform.right * 30f : sp, -8.4f, GBoat, 1f, 0.04f, 0f, 25f); }
        }

        void Events(Vector3 sp, Vector3 bp)
        {
            var m = game.mode; var j = game.jphase; var sim = game.sim;
            SkiMilesEvents(sp, sim);   // SOL v4: Miles's cue families on SkiViewEvents on every tier (Karthik 11:58 PM CT: non-spray cues play with W1CUT=0)
            if (m != modePrev)
            {
                if (m == SkiViewGame.Mode.Pass && Tournament) { Play("amb_pa_chime", null, -12.5f, GAmb, 1f, 0f, 0f, 20f); if (SkiFeatureFlags.W3Audio) PaAt("pa_skier_scott_ready", 0.9f); }
                if (m == SkiViewGame.Mode.Pass) { passRope = sim != null ? sim.ropeIndex : -1; crowdSwell6Done = false; }
                if (m == SkiViewGame.Mode.Sink)
                {
                    if (Tournament) { Play("ui_scoreboard_beep", null, -12f, GUI, 1f, 0f, 0f, 2f); }
                    if ((Tournament || game.lakeId == "marrowind") && sim != null && buoysPrev >= 5.99f) Play("amb_crowd_applause_cheer", null, -3.8f, GAmb, 1f, 0.02f, 0f, 10f);   // full pass: results sting + duck, throttle chopped, sink plunge at 0.6 s, decel layer, shore wash 8 s later
                    Play("ui_results_sting", null, -5.1f, GMusic, 1f, 0f, 0f, 3f); if (!snapsOn) Duck(-8, -6, -6, 0, 1.6f, 1.2f);
                    if (SkiFeatureFlags.W3Audio && Tournament && sim != null && buoysPrev >= 5.99f) { PaAt("pa_clean_pass", 0.4f); PaAt(null, 2.2f); }   // null = next-line callout, resolved when it fires
                    Play("boat_engine_decel_v8", bp, -1.9f, GBoat, 1f, 0.02f, 0f, 2f); Play("boat_gear_clunk", bp, -4f, GBoat, 0.95f, 0.02f, 0f, 1f);
                    sinkPlungeAt = Time.time + 0.6f; washAt = Time.time + 8f;
                }
                else if (m == SkiViewGame.Mode.DeepStart && (modePrev == SkiViewGame.Mode.Sink || modePrev == SkiViewGame.Mode.Fallen)) ThrottleUp();
                else if (m == SkiViewGame.Mode.Fallen)
                {
                    // SOL v4: the crash / splash comes from CueFall (SkiViewEvents Fall) on every tier; this legacy poll no longer plays it
                    if (!snapsOn) Duck(-6, 0, -4, -4, 0.8f, 1.5f);
                    if (modePrev == SkiViewGame.Mode.Pass) Play("ui_results_sting_fail", null, -8.6f, GMusic, 1f, 0f, 0f, 3f);
                    washAt = Time.time + 8f;   // pass 8 handle slap: SOL v4 CueFall schedules it (+0.5 s, HandleSlapDelayS) on every tier
                }
                else if (m == SkiViewGame.Mode.Turn && modePrev == SkiViewGame.Mode.Jump) washAt = Time.time + 8f;
                modePrev = m;
            }
            if (j != jPrev)
            {
                if (j == SkiViewGame.JPhase.Ramp) { Play("skier_jump_ramp_hit", sp, game.JumpToeSpeed < 1f ? -3f : 0f, GSkier + 4f, 1f, 0.03f); Play("skier_jump_runup_hiss", sp, -5.7f, GSkier, 1f, 0.03f); SkiHaptics.RampHit(game.JumpToeSpeed >= 1f); }
                else if (j == SkiViewGame.JPhase.Flight) { Play("skier_jump_lip_pop", sp, 0f, GSkier, 1f, 0.03f); Play("skier_jump_whoosh", sp, -5f, GSkier, 1f, 0.03f); if (!snapsOn) Duck(-4, 1, -3, 0, 2.5f, 0.3f); }
                else if (j == SkiViewGame.JPhase.Landing)
                {
                    // SOL v4: the landing slap (+ heavy layer, haptics) comes from CueLand (SkiViewEvents Land, Src Jump) on every tier
                    TouchdownVz = float.NaN;
                    Play("ui_results_sting", null, -5.1f, GMusic, 1f, 0f, 0f, 3f); if (!snapsOn) { duckUntil = Time.time; Duck(-8, -6, -6, 0, 1.6f, 1.2f); }
                    if (SkiFeatureFlags.W3Audio && Tournament) JumpTierPA(game.JumpDistance);
                }
                jPrev = j;
            }
            if (sim != null) SkiContactEvents();   // SOL v2 hooks; SOL v4: on every tier
            if (sim != null)
            {
                if (sim.wakeCrossings != crossPrev)
                {
                    crossPrev = sim.wakeCrossings; float o = sim.crossOmega01;
                    float smph = game.SkierSpeed * 2.237f;
                    if (o > 0.15f && game.SkierDepth < 0.4f && Cool(EdgeBase, 0.35f)) Play(pickEdge.Next(), sp, (o >= 0.8f ? 0f : o >= 0.5f ? Mathf.Lerp(-6f, 0f, (o - 0.5f) / 0.3f) : Mathf.Lerp(-12f, -6f, (o - 0.2f) / 0.3f)), GSkier + EdgeTrim, smph > 45f ? 1.04f : 1f, 0.06f, 0f, 0f);   // SOL v4.1: Pick {base, _02, _03}; 0.35 s key on the base id
                    if (game.SkierDepth < 0.4f && m != SkiViewGame.Mode.Jump)
                    {   // 6d2n: clips carry baked double-crest twin-wake cadence (0 + 118/155 ms); scale gain & pitch by crossing intensity
                        float wInt = Mathf.Clamp01(0.45f * o + 0.35f * Mathf.InverseLerp(18f, 46f, smph) + 0.20f * game.SprayEdge);
                        bool heavy = smph >= 25f || wInt >= 0.55f;
                        if (Cool(heavy ? ThumpHeavyBase : ThumpLightBase, 0.28f))   // SOL v4: same key / 0.28 s as v3, then a variant (no immediate repeat)
                            Play((heavy ? pickThumpHeavy : pickThumpLight).Next(), sp, Mathf.Lerp(-5f, 2f, wInt), heavy ? GSkier + 4f : GSkier, Mathf.Lerp(0.92f, 1.08f, wInt), 0.04f, 0f, 0f);
                        SkiHaptics.WakeThump(heavy, wInt);
                        if (o > 0.5f) Play(Random.value < 0.5f ? "skier_edge_chatter_01" : "skier_edge_chatter_02", sp, Mathf.Lerp(-4f, 1f, o), GSkier + EdgeTrim, 1f, 0.05f, 0f, 0.35f);
                    }
                }
                if (sim.passBuoys > buoysPrev + 0.01f && m == SkiViewGame.Mode.Pass)
                    {
                        int bi = Mathf.Clamp(sim.roundedBalls - 1, 0, 5);
                        if (SkiFeatureFlags.W3Audio && Has(BUOY_PASS[bi])) Play(BUOY_PASS[bi], sp, -5f, GSkier, 1f, 0.01f, 0f, 0.5f);   // Wave 3: pitch climb baked per ball
                        else Play("skier_buoy_pass", sp, -5f, GSkier, (sim.nextBuoy % 2 == 1) ? 1.0f : 1.04f, 0.03f, 0f, 0.5f);
                        SkiHaptics.BuoyPass();
                        if (SkiFeatureFlags.W3Audio && Tournament && sim.roundedBalls >= 6 && !crowdSwell6Done) { crowdSwell6Done = true; Play("amb_crowd_swell_buoy6", null, -4f, GPA, 1f, 0.02f, 0f, 8f); }
                    }
                buoysPrev = sim.passBuoys;
                if (sim.gatesCleared && !gatesPrev && m == SkiViewGame.Mode.Pass) Play("ui_gate_tick", null, -10f, GUI);
                gatesPrev = sim.gatesCleared;
            }
            // pass 8: rope slap at the jump cut; jump MISSED / crash -> ui_results_sting_alt (T13 decision H)
            // Latch before Play so a WebGL audio fault does not retry the slap every frame.
            if (!float.IsNaN(game.JumpCutT) && float.IsNaN(cutPrev)) { cutPrev = game.JumpCutT; }   // SOL v4: rope slap from the JumpCut event (router RopeCut) on every tier
            else cutPrev = game.JumpCutT;
            string jr = game.JumpResult ?? "";
            if (jr != jResPrev) { if (jr == "MISSED" || jr == "OUT THE FRONT" || jr == "FELL BACK") altStingAt = Time.time + (jr == "MISSED" ? 0.3f : 1.2f); jResPrev = jr; }
            if (game.SkipCount != skipPrev)
            {   // tap-to-skip: confirm, fade one-shots, snap the engine to cruise without Doppler spike
                skipPrev = game.SkipCount; UiConfirm();
                for (int i = 0; i < pool3.Count; i++) if (pool3[i].isPlaying) pool3[i].volume *= 0.2f;
                for (int i = 0; i < poolSpray.Count; i++) if (poolSpray[i].isPlaying) poolSpray[i].volume *= 0.2f;
                rpm01 = 1f; throttleUpT = -1f; plowT = -1f; sinkPlungeAt = -1f;
                SetDoppler(0f); dopplerRestoreAt = Time.time + 0.1f;
            }
        }

        void StartAmbient(AudioClip c)
        {
            if (!started) return;
            for (int i = 0; i < ambSrcs.Length; i++) ambSrcs[i].Stop();
            if (c == null) return;
            ambA.clip = c; ambB.clip = c; ambA.loop = ambB.loop = false;
            ambBedClip = c.name.StartsWith("amb_bed_");
            float cl = ReadyLen(c); ambA.time = cl > 2f ? Random.Range(0f, cl * 0.5f) : 0f; ambA.volume = 0f; ambA.Play(); ambOnA = true;
            ambSwapAt = cl > 2f ? Time.time + (cl - ambA.time) - 1f : 0f;
        }
        void Ambient(float dt)
        {
            if (ambA.clip == null) return;
            float boatMph = game.BoatSpeed * 2.237f, side = boatMph > 20f ? -3f : boatMph < 10f ? 0f : -3f * (boatMph - 10f) / 10f;   // boat over ambient
            float target = Db((ambBedClip ? -6f : -14f) + GAmb + side);   // pass 5/8: amb_bed_* beds at Src -6 (Master only), old amb_lake_* at -14
            var on = ambOnA ? ambA : ambB; var off = ambOnA ? ambB : ambA;
            if (ambSwapAt > 0f && Time.time >= ambSwapAt) { off.time = 0f; off.volume = 0f; off.Play(); ambOnA = !ambOnA; var t = on; on = off; off = t; float ocl = ReadyLen(on.clip); ambSwapAt = ocl > 2f ? Time.time + ocl - 1f : 0f; }
            on.volume = Mathf.MoveTowards(on.volume, target, dt / 1.0f * Mathf.Max(target, 0.05f));
            if (off.isPlaying) { off.volume = Mathf.MoveTowards(off.volume, 0f, dt / 1.0f * Mathf.Max(target, 0.05f)); if (off.volume <= 0f) off.Stop(); }
        }

        // ---------- audio passes 4-8: scheduled one-shots ----------
        /// <summary>Touchdown vertical speed in m/s (positive = downward), NaN when unknown.
        /// Set by SkiViewGame.Jump at touchdown (b10.14) before jphase = Landing.</summary>
        public float TouchdownVz { get; set; } = float.NaN;
        /// <summary>Heavy landing (T13 §10): touchdown vertical speed over 7 m/s; falls back to a 30 m+ jump while the speed isn't provided.</summary>
        bool HeavyLanding => game != null && (!float.IsNaN(TouchdownVz) ? TouchdownVz > 7f : game.JumpDistance >= 30f);
        void Pending()
        {
            Vector3 sp = game.SkierPos;
            if (planingAt > 0f && Time.time >= planingAt) { planingAt = -1f; if (game.mode == SkiViewGame.Mode.DeepStart || game.SkierDepth < 0.4f) PlaySpray("skier_dws_planing", sp, 0f, GSkier, 1f, 0.03f); }
            if (slapAt > 0f && Time.time >= slapAt) { slapAt = -1f; Play("skier_rope_slap_02", sp, -2f, GSkier, 1f, 0.05f, 0f, 0.5f); }
            if (altStingAt > 0f && Time.time >= altStingAt) { altStingAt = -1f; Play("ui_results_sting_alt", null, -7.3f, GMusic, 1f, 0f, 0f, 3f); }
            if (chimeAt > 0f && Time.unscaledTime >= chimeAt) { chimeAt = -1f; Play(chimeId, null, 0f, GMusic, 1f, 0f, 0f, 0.1f); }
            if (trickSlide.volume > 0f && !trickSlide.isPlaying && trickSlide.clip != null) trickSlide.Play(); else if (trickSlide.volume <= 0f && trickSlide.isPlaying) trickSlide.Stop();
        }

        // ---------- pass 4: Clinic / Beat Wade stingers (Music), tip chime (UI) ----------
        // TODO caller: the Clinic and Beat Wade modes do not exist yet; call these from their state changes.
        public void ClinicLessonStart() => Play("ui_clinic_lesson_start", null, -5f, GMusic, 1f, 0f, 0f, 1f);
        public void ClinicPass() => Play("ui_clinic_pass", null, -5f, GMusic, 1f, 0f, 0f, 1f);
        public void ClinicFail() => Play("ui_clinic_fail", null, -5f, GMusic, 1f, 0f, 0f, 1f);
        public void ClinicTip() => Play("ui_clinic_tip_chime", null, -4f, GUI, 1f, 0.02f, 0f, 0.5f);
        // Wave 3 (Miles LEGACY-BEATWADE-CLEANUP.md): ladder stingers renamed; SkiViewBuilderAudio aliases the old source files to these ids
        public void LadderRungUnlock() => Play("ui_ladder_rung_unlock", null, -5f, GMusic, 1f, 0f, 0f, 1f);
        public void LadderNearMiss() => Play("ui_ladder_near_miss", null, -5f, GMusic, 1f, 0f, 0f, 1f);
        public void LadderWin() => Play("ui_ladder_win", null, -2f, GMusic, 1f, 0f, 0f, 2f);   // +3 dB vs the other stingers
        // fold-in: forwarding shims for any store-only caller of the pre-Wave-3 names (Sol renamed BeatWade* -> Ladder*)
        public void BeatWadeRungUnlock() => LadderRungUnlock();
        public void BeatWadeNearMiss() => LadderNearMiss();
        public void BeatWadeWin() => LadderWin();
        // ---------- pass 5: unlock / personal best (Music) ----------
        // TODO caller: unlock and personal-best detection is not in the game yet.
        public void SkiUnlock() => Play("ui_ski_unlock", null, -5f, GMusic, 1f, 0f, 0f, 1f);
        public void PersonalBest() { Play("ui_personal_best", null, -5f, GMusic, 1f, 0f, 0f, 1f); if (SkiFeatureFlags.W3Audio && Tournament) PaAt("pa_personal_best", 1.2f); }

        // ---------- pass 6: shoreline one-shots (Ambient group, Master only, 3D, random variation, pitch +-5%) ----------
        /// <summary>kind = "reed" | "bank_lap" | "dock_creak". TODO caller: per-lake shoreline emitters (reeds, banks every 3-8 s,
        /// docks every 10-30 s) should call this with a shore position.</summary>
        public AudioSource Shoreline(string kind, Vector3 at)
        {
            string id = kind == "reed" ? "amb_reed_rustle_0" : kind == "bank_lap" ? "amb_bank_lap_0" : kind == "dock_creak" ? "amb_dock_creak_0" : null;
            if (id == null) return null;
            var s = Play(id + Random.Range(1, 4), at, kind == "dock_creak" ? -8f : -6f, GAmb, 1f, 0.05f);
            if (s != null) { s.minDistance = 4f; s.maxDistance = 80f; }
            return s;
        }

        // ---------- pass 7 / b10.11 Phase A: TRICK event set ----------
        // Callers wired from SkiViewGame.Trick.cs (Phase A). Flip/toe APIs remain unused until later.
        static readonly string[] BUOY_PASS = { "skier_buoy_pass_01", "skier_buoy_pass_02", "skier_buoy_pass_03", "skier_buoy_pass_04", "skier_buoy_pass_05", "skier_buoy_pass_06" };
        static readonly string[] V_CARVE = { "skier_trick_carve_01", "skier_trick_carve_02", "skier_trick_carve_03" };
        static readonly string[] V_SPIN180 = { "skier_trick_spin_180_01", "skier_trick_spin_180_02", "skier_trick_spin_180_03" };
        static readonly string[] V_SPIN360 = { "skier_trick_spin_360_01", "skier_trick_spin_360_02", "skier_trick_spin_360_03" };
        static readonly string[] V_POP = { "skier_trick_wake_pop_01", "skier_trick_wake_pop_02", "skier_trick_wake_pop_03" };
        static readonly string[] V_WLAND = { "skier_trick_wake_land_01", "skier_trick_wake_land_02" };
        static readonly string[] V_TOE = { "skier_trick_toehold_rope_01", "skier_trick_toehold_rope_02", "skier_trick_toehold_rope_03" };
        static readonly string[] V_FLIP = { "skier_trick_flip_whoosh_01", "skier_trick_flip_whoosh_02", "skier_trick_flip_whoosh_03" };
        static readonly string[] V_FALL = { "skier_trick_fall_splash_01", "skier_trick_fall_splash_02", "skier_trick_fall_splash_03" };
        static readonly string[] PA_LINE = { null, null, "pa_line_28_off", "pa_line_32_off", "pa_line_35_off", "pa_line_38_off", "pa_line_39_5_off", "pa_line_41_off", null };   // by SkierSim.ropeIndex
        /// <summary>Zero-alloc variant pick: the _03 takes from Wave 3 join the rotation only when w3audio is on and the Bank has them.</summary>
        string PickV(string[] v) { int n = v.Length; if (n == 3 && !(SkiFeatureFlags.W3Audio && Has(v[2]))) n = 2; return v[Random.Range(0, n)]; }
        // ---------- Wave 2: Subtle diegetic feedback beats (clean buoy clearance & max edge load) ----------
        /// <summary>Subtle diegetic water-zip accent on clean buoy clearance (zero-alloc; reuses spray bank).</summary>
        public void BuoyCleanBeat(float clearanceMarginM)
        {
            float m01 = Mathf.Clamp01(clearanceMarginM / 0.85f);
            float db = Mathf.Lerp(-9f, -5.5f, m01);
            float pitch = Mathf.Lerp(1.04f, 1.12f, m01);
            PlaySpray("skier_edge_change", game != null ? game.SkierPos : Vector3.zero, db, GSkier, pitch, 0.02f, 0f, 0.35f);
        }

        /// <summary>Subtle diegetic fin-bite micro-accent + haptic lock tick at peak carving edge load.</summary>
        public void MaxEdgeBeat(float load01)
        {
            float k = Mathf.Clamp01(load01);
            PlaySpray("skier_edge_change", game != null ? game.SkierPos : Vector3.zero, Mathf.Lerp(-10f, -6.5f, k), GSkier, Mathf.Lerp(0.94f, 1.02f, k), 0.02f, 0f, 0.45f);
            SkiHaptics.EdgeLoadPeak(k);
        }

        public void TrickCarve() => PlaySpray(PickV(V_CARVE), game != null ? game.SkierPos : Vector3.zero, 3f, GSkier, 1f, 0.04f, 0f, 0.15f);
        /// <summary>Surface-turn slide loop, on while the ski is sliding (Src -2.5); call every frame or on change.</summary>
        public void TrickSlide(bool on) { if (trickSlide != null) trickSlide.volume = Mathf.MoveTowards(trickSlide.volume, on ? Db(-2.5f + GSkier) : 0f, Time.deltaTime / (on ? 0.08f : 0.15f)); }
        public void TrickSpin(int degrees) => Play(PickV(degrees >= 360 ? V_SPIN360 : V_SPIN180), game != null ? game.SkierPos : (Vector3?)null, 0f, GSkier, 1f, 0.03f);
        /// <summary>SOL v2: drain SkiViewEvents for the skier-contact cues we own. CrestOpen -> P04 crest-ready; WallTouch -> stumble touch.
        /// Miles's families (splash / fall / landing / wake-pop / rope) are routed by SkiMilesEvents (v3), not here. Spray / edge stay on their existing transition
        /// (sim.wakeCrossings, the same transition as the Sim WakePop event), so no rewire is needed for them.</summary>
        void SkiContactEvents()
        {
            if (contactCursor < 0) contactCursor = SkiViewEvents.Head;
            SkiViewEvent e;
            while (SkiViewEvents.TryRead(ref contactCursor, out e, ref contactDropped))
            {
                if (e.Kind == SkiViewEventKind.CrestOpen) TrickCrestReady();
                // SOL v4.1: CrestOpen is emitted by W3CrestStep, which IS called on the R11 base (SkiViewGame.Trick.cs:481 -> Wave3DeckEngine.cs:48-51) when W3.TrickCrestAir is on: crest-ready can play from real trick play
                else if (e.Kind == SkiViewEventKind.WallTouch) StumbleTouch();   // WallTouch still has no emitter anywhere (kind 7 RESERVED): gameplay-inert; dev builds fire StumbleTouch via DevCue
            }
        }
        // MILES-ROUTER-BEGIN (pure: no Unity, no allocation; extracted verbatim by tests/run_audio_v3.sh)
        /// <summary>SOL v3: SkiViewEvents -> Miles cue decisions. Fall, WakePop (Src Trick / Wave3), JumpCut and HandleRelease (SOL v4: Index 0 only) cue at once; a Jump Land
        /// is held to the end of the drain and dropped if a Fall arrives in the same fixed step (jump crash: the legacy code plays the crash, never the
        /// landing slap). A Land only cues if its Takeoff was seen open (Takeoff -> Land / Abort pairing; an Abort or an unpaired Land cues nothing).</summary>
        public struct SkiMilesRouter
        {
            public const int None = 0, Fall = 1, WakePop = 2, RopeCut = 3, Handle = 4;
            public int AirMask;   // bit per SkiViewEventSrc: Takeoff seen, not yet closed
            bool pendLand; float pendV; int pendStep;
            public void Begin(int openMask, bool first) { if (first) AirMask = openMask; pendLand = false; }
            public int Feed(in SkiViewEvent e)
            {
                int bit = 1 << (int)e.Src;
                switch (e.Kind)
                {
                    case SkiViewEventKind.Takeoff: AirMask |= bit; return None;
                    case SkiViewEventKind.Abort: AirMask &= ~bit; if (e.Src == SkiViewEventSrc.Jump) pendLand = false; return None;
                    case SkiViewEventKind.Land:
                        { bool open = (AirMask & bit) != 0; AirMask &= ~bit; if (open && e.Src == SkiViewEventSrc.Jump) { pendLand = true; pendV = e.Value; pendStep = e.Step; } return None; }
                    case SkiViewEventKind.Fall: if (pendLand && pendStep == e.Step) pendLand = false; return Fall;
                    case SkiViewEventKind.WakePop: return e.Src == SkiViewEventSrc.Trick || e.Src == SkiViewEventSrc.Wave3 ? WakePop : None;
                    case SkiViewEventKind.JumpCut: return RopeCut;
                    case SkiViewEventKind.HandleRelease: return e.Index == 0 ? Handle : None;   // SOL v4: Index 0 = real let-go only; 1 grip break / 2 jump crash = CueFall's slap
                    default: return None;
                }
            }
            public bool End(out float landV) { landV = pendV; bool l = pendLand; pendLand = false; return l; }
        }
        // MILES-ROUTER-END
        void SkiMilesEvents(Vector3 sp, SkierSim sim)
        {
            bool first = milesCursor < 0;
            if (first) milesCursor = SkiViewEvents.Head;
            int open = (SkiViewEvents.TakeoffOpen(SkiViewEventSrc.Jump) ? 1 << (int)SkiViewEventSrc.Jump : 0) | (SkiViewEvents.TakeoffOpen(SkiViewEventSrc.Trick) ? 1 << (int)SkiViewEventSrc.Trick : 0)
                     | (SkiViewEvents.TakeoffOpen(SkiViewEventSrc.Wave3) ? 1 << (int)SkiViewEventSrc.Wave3 : 0);
            milesRouter.Begin(open, first);
            SkiViewEvent e;
            while (SkiViewEvents.TryRead(ref milesCursor, out e, ref milesDropped))
            {
                switch (milesRouter.Feed(e))
                {
                    case SkiMilesRouter.Fall: CueFall(sp, sim); break;
                    case SkiMilesRouter.WakePop: TrickWakePop(); break;   // SOL v4.1: family key inside TrickWakePop (shared with the direct DeckEngine call)
                    case SkiMilesRouter.RopeCut: if (Cool(CoolRope, RopeCoolS)) Play("skier_rope_slap_01", sp, -2f, GSkier, 1f, 0.05f, 0f, 0.5f); break;
                    case SkiMilesRouter.Handle: if (slapAt <= 0f) slapAt = Time.time + HandleSlapDelayS; break;   // SOL v4: legacy let-go (HandleRelease Index 0) only, +0.5 s; no slap on drop / 207 turnaround state
                }
            }
            float v; if (milesRouter.End(out v)) CueLand(sp, v);
        }
        /// <summary>SOL v3: the legacy Fallen-entry splash (same big-crash test, same calls) plus the loose-handle slap 0.5 s later (Miles APP-C row 4;
        /// the fall slap stays at +0.5 s (Q8, ANSWERS 21311c03); the O2 0.2 s gripBreakT timing is not taken.</summary>
        void CueFall(Vector3 sp, SkierSim sim)
        {
            if (!Cool(CoolFall, FallCoolS)) return;
            bool big = modePrev == SkiViewGame.Mode.Jump || game.SkierSpeed > 12f || (sim != null && sim.message != null && (sim.message.Contains("edge") || sim.message.Contains("Hit buoy")));
            if (big) Play("skier_big_crash", sp, 0f, GSkier + 4f, 1f, 0.03f, modePrev == SkiViewGame.Mode.Jump ? 0.2f : 0f, 1f);
            else if (Cool(SplashFallBase, 1f)) PlaySpray(pickSplashFall.Next(), sp, -0.6f, GSkier, 1f, 0.04f, 0f, 0f);   // SOL v4.1: Pick {base, _02}; 1 s key on the base id
            slapAt = Time.time + HandleSlapDelayS;
        }
        /// <summary>SOL v3: the legacy jump landing (same calls), scaled by the Land event's touchdown speed (= TouchdownVz, Jump.cs:744).</summary>
        void CueLand(Vector3 sp, float vz)
        {
            if (!Cool(CoolLand, LandCoolS)) return;
            float landInt = Mathf.InverseLerp(2.5f, 11f, vz); bool heavy = vz > 7f;
            if (Cool(LandBase, 0.15f)) Play(pickLand.Next(), sp, Mathf.Lerp(-4f, 2f, landInt), GSkier + 4f, Mathf.Lerp(0.95f, 1.06f, landInt), 0.03f, 0f, 0f);   // SOL v4.1: Pick {base, _02}; 0.15 s key on the base id
            if (heavy) Play("skier_jump_landing_heavy", sp, Mathf.Lerp(-2f, 2f, landInt), GSkier + 4f, Mathf.Lerp(0.96f, 1.03f, landInt), 0.03f, 0f, 0.15f);
            SkiHaptics.LandingSlap(landInt, heavy);
        }
        /// <summary>Decoded length in seconds (samples / frequency), the measure the 0.1936 s cap is defined on.</summary>
        static float DecodedS(AudioClip c) => c != null && c.frequency > 0 ? (float)c.samples / c.frequency : 0f;
        /// <summary>P04 crest-ready (Miles SPEC-TRICK-CREST-READY.md:27-35, 45; P04 proposal f4b75bbf section 8). One cue per crest window for the whole
        /// family (0.236 s family cooldown before the variant pick), PlaySpray -2 dB, jitter +/-0.06. A variant longer than 0.1936 s decoded is not played.</summary>
        public void TrickCrestReady()
        {
            if (!started || bank == null) return;   // SOL v4: every tier
            if (!Cool(CoolCrest, CrestCoolS)) return;
            string id = PickV(V_CREST); var en = bank.Get(id);
            if (en == null || en.clip == null || DecodedS(en.clip) > CrestCapS) return;   // strict cap, Karthik 5:03 PM CT
            PlaySpray(id, game != null ? game.SkierPos : Vector3.zero, -2f, GSkier, 1f, 0.06f, 0f, 0f);
        }
        /// <summary>Stumble touch (Miles APP-C row 6, TIMING-NOTES): wall_01 while the #125 wall is open (WallW125 > 0), else _01/_02. One shared
        /// family key "stumble" at 1.0 s. -3 dB gain still untuned. Reached from a WallTouch event, which still has no emitter anywhere, and from DevCue (dev builds).</summary>
        public void StumbleTouch()
        {
            if (!started || bank == null) return;   // SOL v4: every tier
            if (!Cool(CoolStumble, StumbleCoolS)) return;
            var sp125 = game != null ? game.Spray125 : null;
            string id = sp125 != null && sp125.WallW125 > 0f ? "skier_stumble_touch_wall_01" : V_STUMBLE[Random.Range(0, V_STUMBLE.Length)];
            PlaySpray(id, game != null ? game.SkierPos : Vector3.zero, -3f, GSkier, 1f, 0.05f, 0f, 0f);
        }
        /// <summary>SOL v4.1 (Miles E2 review M1): the 0.25 s wake_pop family key lives here, so the direct game call
        /// (SkiViewGame.Wave3DeckEngine.cs:176, inside BeginSpin) and the WakePop event (router) share it: whichever comes first plays, the other
        /// drops. Before v4.1 the key sat only on the router, so a deck-engine wake trick played two pops about a frame apart.</summary>
        public void TrickWakePop()
        {
            if (!Cool(CoolPop, PopCoolS)) return;
            Play(PickV(V_POP), game != null ? game.SkierPos : (Vector3?)null, 0f, GSkier, 1f, 0.03f);
        }
        public void TrickWakeLand(float intensity = 1f)
        {
            float k = Mathf.Clamp01(intensity);
            Play(PickV(V_WLAND), game != null ? game.SkierPos : (Vector3?)null, Mathf.Lerp(-4f, 1f, k), GSkier, Mathf.Lerp(0.96f, 1.05f, k), 0.03f);
            SkiHaptics.LandingSlap(k, false);
        }
        public void TrickToeStrapOn() => Play("skier_trick_toestrap_on", game != null ? game.SkierPos : (Vector3?)null, 4f, GSkier, 1f, 0.03f, 0f, 0.5f);
        public void TrickToeHold() => Play(PickV(V_TOE), game != null ? game.SkierPos : (Vector3?)null, 4f, GSkier, 1f, 0.03f, 0f, 0.3f);
        public void TrickFlipWhoosh() => Play(PickV(V_FLIP), game != null ? game.SkierPos : (Vector3?)null, 0f, GSkier, 1f, 0.03f);
        public void TrickFlipLand() => Play("skier_trick_flip_land_splash", game != null ? game.SkierPos : (Vector3?)null, 0f, GSkier + 4f, 1f, 0.03f);
        public void TrickFall() { TrickSlide(false); PlaySpray(PickV(V_FALL), game != null ? game.SkierPos : Vector3.zero, 0f, GSkier, 1f, 0.03f, 0f, 1f); }
        /// <summary>A trick was credited: tally tick now, score chime ~80 ms later (big chime at 300+ points or any flip).</summary>
        public void TrickCredited(int points, bool flip)
        {
            Play("ui_trick_tally_tick", null, -2f, GUI, 1f, 0.02f);
            chimeId = points >= 300 || flip ? "ui_trick_score_chime_big" : "ui_trick_score_chime"; chimeAt = Time.unscaledTime + 0.08f;
        }
        /// <summary>Call every frame during a trick pass with the seconds left: beeps at 5, 4, 3, 2, 1 s and the final tone at 0.</summary>
        public void TrickTimer(float remaining)
        {
            int c = Mathf.CeilToInt(remaining);
            if (remaining > 5f) { beepPrev = 99; return; }
            if (c < beepPrev) { beepPrev = c; if (c >= 1) Play("ui_trick_timer_beep", null, 0f, GUI); else Play("ui_trick_timer_final", null, 0f, GUI, 1f, 0f, 0f, 1f); }
        }
        // ---------- pass 10: tournament jump-event ambience (no speech) ----------
        bool tourneyBed;
        /// <summary>Swap the lake bed for amb_bed_tournament_jump_loop (Ambient group, Master only, Src -6 via the amb_bed_ rule) while on;
        /// off restores the lake's own SkiViewGame.ambientClip. TODO caller: the tournament jump event start / end (not in the game yet).</summary>
        public void TournamentJumpAmbience(bool on)
        {
            if (on == tourneyBed || game == null) return; tourneyBed = on;
            var e = on ? bank.Get("amb_bed_tournament_jump_loop") : null;
            StartAmbient(on && e != null ? e.clip : game.ambientClip);
        }
        /// <summary>Distant shoreline spectators react to a big jump (2D, Ambient group, Src -6, random of 2).
        /// TODO caller: tournament jump landing when the distance is a big one (Karthik picks the threshold).</summary>
        public void SpectatorReaction() => Play(Random.value < 0.5f ? "amb_crowd_react_big_01" : "amb_crowd_react_big_02", null, -6f, GAmb, 1f, 0.03f, 0f, 4f);
        public void TrickRunResult() { TrickSlide(false); Play("ui_trick_result_sting", null, 1f, GMusic, 1f, 0f, 0f, 3f); }

        // ---------- SOL v4: Pick setup and the Pick-driven sites (zero allocation after PickSetup) ----------
        void PickSetup()
        {   // once, from Setup(): string parsing and array allocation happen here only
            ulong seed = PickSeedDefault; string a = SkiViewArgs.Get("seed"); long v;
            if (a != null && long.TryParse(a, out v)) seed ^= unchecked((ulong)v * 0x9E3779B97F4A7C15ul);   // ?seed= / -seed: reproducible captures
            System.Predicate<string> has = Has;
            pickCarve = new SkiAudioPick(CarveBase, V_CARVE_SPRAY, seed ^ 0x11ul, has);
            pickThumpLight = new SkiAudioPick(ThumpLightBase, V_THUMP_LIGHT, seed ^ 0x22ul, has);
            pickThumpHeavy = new SkiAudioPick(ThumpHeavyBase, V_THUMP_HEAVY, seed ^ 0x33ul, has);
            pickRopeLoop = new SkiAudioPick(RopeLoopBase, V_ROPE_LOOP, seed ^ 0x44ul, has);
            ropeLoopBaseClip = ropeTensionLoop != null ? ropeTensionLoop.clip : null;
            ropeLoopClips = new AudioClip[V_ROPE_LOOP.Length];
            for (int i = 0; i < V_ROPE_LOOP.Length; i++) { var e = bank != null ? bank.Get(V_ROPE_LOOP[i]) : null; ropeLoopClips[i] = e != null ? e.clip : null; }
            pickEdge = new SkiAudioPick(EdgeBase, V_EDGE_CHANGE, seed ^ 0x55ul, has);
            pickLand = new SkiAudioPick(LandBase, V_SKI_LANDING, seed ^ 0x66ul, has);
            pickSplashFall = new SkiAudioPick(SplashFallBase, V_SPLASH_FALL, seed ^ 0x77ul, has);
            wallRelHas = new bool[WALL_REL_BY_ROPE.Length];
            for (int i = 0; i < WALL_REL_BY_ROPE.Length; i++) wallRelHas[i] = Has(WALL_REL_BY_ROPE[i]);
        }
        /// <summary>Before DriveLoop starts the rope bed: swap in the next rope_tension_loop variant (base clip if none are in the Bank).</summary>
        void RopeLoopPick(float vol)
        {
            if (ropeTensionLoop == null || pickRopeLoop == null || vol <= 0.001f || ropeTensionLoop.isPlaying) return;
            int i = pickRopeLoop.NextIndex(); var c = i >= 0 ? ropeLoopClips[i] : ropeLoopBaseClip;
            if (c != null) ropeTensionLoop.clip = c;
        }
        /// <summary>Wall End: play this rope's baked release and hand the swell voice to the 12 ms de-click. No baked clip, or the swell is
        /// already gone = nothing here (the v3 SwellStep fade runs, or there is nothing to release).</summary>
        void WallReleaseBake125()
        {
            if (game == null || wallRelHas == null || wallSwell125 == null || wallSwell125.clip != wallSwellClip125 || !wallSwell125.isPlaying) return;
            int r = game.sim != null ? game.sim.ropeIndex : 0; r = r < 0 ? 0 : (r >= WALL_REL_BY_ROPE.Length ? WALL_REL_BY_ROPE.Length - 1 : r);
            if (!wallRelHas[r]) return;
            float v0 = wallSwell125.volume;
            if (Play(WALL_REL_BY_ROPE[r], game.SkierPos, -12f + WallGainDb125, GSkier, 1f, 0f, 0f, 0f) == null) return;
            wallBaked125 = true; swellRelV0125 = v0;
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // ---------- SOL v4 DEV HOOK "DevCue" (DEVELOPMENT_BUILD / Editor only: compiled out of release) ----------
        // Fires the real StumbleTouch() / TrickCrestReady() (same family cooldowns, 0.1936 s crest cap, wall variant) for the listening pass.
        //   CLI / URL : -devcue stumble|crest|both  [-devcue_repeat <s>]   (?devcue=both&devcue_repeat=3 on WebGL); first fire 2 s after audio starts
        //   keys      : F6 = StumbleTouch, F7 = TrickCrestReady   (F3 / F8 / F9 are already taken by other dev keys)
        //   touch     : 3-finger tap (all fingers up) = both
        // W1CUT dev force (Android listening pass): 4-finger hold 2 s toggles PlayerPrefs "skiview.dev.w1cut" 0/1; it applies at the NEXT launch
        // (DevW1CutBoot, before the r12 resolver). Precedence: URL/CLI w1cut > explicit env SKIVIEW_W1CUT > dev pref > r12 table.
        public const string DevW1CutPref = "skiview.dev.w1cut";
        const float DevCueFirstS = 2f, DevHoldS = 2f;
        int devCueMode = -1, devTouchPrev, devTouchMax; float devCueNext = -1f, devCueRepeat, devHoldT;
        /// <summary>true when DevW1CutBoot wrote SKIVIEW_W1CUT=1 this launch.</summary>
        public static bool DevW1CutForced { get; private set; }
        void DevCueHook()
        {
            if (devCueMode < 0) DevCueInit();   // once: arg parse + log (the only allocation in the hook)
            if (devCueNext > 0f && Time.time >= devCueNext) { DevFire(devCueMode); devCueNext = devCueRepeat > 0f ? Time.time + Mathf.Max(0.25f, devCueRepeat) : -1f; }
            if (Input.GetKeyDown(KeyCode.F6)) DevFire(1);
            if (Input.GetKeyDown(KeyCode.F7)) DevFire(2);
            int tc = Input.touchCount;
            if (tc > devTouchMax) devTouchMax = tc;
            if (tc == 0 && devTouchPrev > 0) { if (devTouchMax == 3) DevFire(3); devTouchMax = 0; }
            if (tc >= 4) { float pt = devHoldT; devHoldT += Time.unscaledDeltaTime; if (pt < DevHoldS && devHoldT >= DevHoldS) DevToggleW1Cut(); } else devHoldT = 0f;
            devTouchPrev = tc;
        }
        void DevCueInit()
        {
            string a = SkiViewArgs.Get("devcue");
            devCueMode = a == "stumble" ? 1 : a == "crest" ? 2 : a == "both" ? 3 : 0;
            devCueRepeat = SkiViewArgs.F("devcue_repeat", 0f);
            if (devCueMode > 0) devCueNext = Time.time + DevCueFirstS;
            Debug.Log("[SkiView] audio DevCue hook on (dev build): devcue=" + (a ?? "none") + " repeat=" + devCueRepeat + " keys F6 stumble / F7 crest, 3-finger tap both; w1cut dev force " + (!DevW1CutForced ? "off" : SkiWallRelease125.Enabled ? "w1cut=1 forced-dev (effective)" : "armed but overridden by URL/CLI w1cut (effective w1cut=0)"));
        }
        /// <summary>DevCue: 1 = StumbleTouch, 2 = TrickCrestReady, 3 = both. Public for a debug button.</summary>
        public void DevFire(int which)
        {
            if ((which & 1) != 0) StumbleTouch();
            if ((which & 2) != 0) TrickCrestReady();
            Debug.Log(which == 1 ? "[SkiView] DevCue fire StumbleTouch" : which == 2 ? "[SkiView] DevCue fire TrickCrestReady" : "[SkiView] DevCue fire StumbleTouch + TrickCrestReady");
        }
        void DevToggleW1Cut()
        {
            int on = PlayerPrefs.GetInt(DevW1CutPref, 0) != 0 ? 0 : 1; PlayerPrefs.SetInt(DevW1CutPref, on); PlayerPrefs.Save();
            Debug.Log(on != 0 ? "[SkiView] dev w1cut force ARMED (skiview.dev.w1cut=1): w1cut=1 forced-dev from the next launch" : "[SkiView] dev w1cut force CLEARED (skiview.dev.w1cut=0) from the next launch");
        }
        /// <summary>Before the r12 resolver (SkiFeatureFlags.R12Boot runs at BeforeSceneLoad): with the dev pref set and no explicit env
        /// SKIVIEW_W1CUT, write SKIVIEW_W1CUT=1 into the process env. URL / CLI w1cut still wins (resolver: args beat env); SkiViewArgs is not read
        /// or touched here. Master off (SKIVIEW_R12DEFAULTS=0): the legacy reader reads this env "1" too.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void DevW1CutBoot()
        {
            if (PlayerPrefs.GetInt(DevW1CutPref, 0) == 0) return;
            string e = System.Environment.GetEnvironmentVariable("SKIVIEW_W1CUT");
            if (!string.IsNullOrEmpty(e)) { Debug.Log("[SkiView] dev w1cut force skipped: explicit env SKIVIEW_W1CUT=" + e + " wins"); return; }
            try { System.Environment.SetEnvironmentVariable("SKIVIEW_W1CUT", "1"); } catch (System.Exception) { }
            DevW1CutForced = System.Environment.GetEnvironmentVariable("SKIVIEW_W1CUT") == "1";
            Debug.Log(DevW1CutForced ? "[SkiView] r12 dev w1cut=1 forced-dev (PlayerPrefs skiview.dev.w1cut=1 wrote env SKIVIEW_W1CUT=1; a URL/CLI w1cut still wins at resolve, see the DevCue line)"
                                     : "[SkiView] dev w1cut force FAILED: process env not writable on this platform (w1cut not forced)");
        }
#endif

        // ---------- SOL WALLAUDIO (build 205): turn-wall spray audio on Ray's #125 TURNWALL events (ray/turnwall-20261110/SPRAY-WALL-SPEC.md §4) ----------
        // Start  -> swell: skier_plow_rush, started at an offset so its crest (3.72 s into the clip) lands on the wall peak.
        // Peak   -> splash: skier_dws_splash (transient 0.12 s into the clip). Fired when WallTimeToPeak125 <= that lead, with the clip offset
        //           trimmed by the remainder, so the transient lands on the peak (+0.17..+0.27 s after the ball by rope) to within one frame.
        //           The Peak event itself is only the fallback (e.g. a long frame jumped past the lead window).
        // End    -> release: the swell fades over WallRelease125; the continuous layer follows WallW125 down.
        //           SOL v4 (Karthik 11:58 PM CT): if the Bank has the baked skier_wall_release_0N for this rope (WALL_REL_BY_ROPE), End REPLACES
        //           the swell fade: the release one-shot plays at the swell's level (-12 dB + wall gain, pitch 1 so the baked length holds) and
        //           the swell voice is de-clicked to 0 over WallDeclickS125 (12 ms) and stopped. Every tier, W1CUT on or off. No baked clip
        //           for the rope = the v3 SwellStep fade below (the only W1CUT-timed path left, with the continuous layer's LayerReleaseS).
        //           SOL 1A-AUDIO-RELEASE (Dec 4 2026): with SkiWallRelease125.Enabled the release is the wall's own per-rope release
        //           (SkiSpray.WallStop125[rope] - WallPeak125[rope], read live by sim.ropeIndex) and the swell falls 1 - SmoothStep like the
        //           wall envelope, only when SKIVIEW_W1CUT is on (same read as r1). Flag unset/0 = the fixed 0.35 s linear fader below, bit for bit.
        // WallW125 -> continuous spray layer: the existing TrickSlide source (skier_trick_slide_loop; trick mode never overlaps a pass wall).
        // Gain: amp x H / 3.1 m (spec §4; H already carries amp, so a flat ski is quieter twice), clamped -9..+1 dB; taller walls pitch lower.
        // One sound per event per ball: every Start opens a new wall (wallSeq); Peak / End act only on the open wall. No allocations per frame:
        // the handlers are cached delegates, hooked once per SkiSpray instance. No SkiSpray (Spray125 null): everything here is a no-op.
        // Carve whoosh (skier_carve_spray, still keyed on SprayEdge): a rising edge while the wall is open (Start..End) is deferred, not
        // dropped, and plays once on the first frame after End (>= 0.18 s after the splash peak on every rope). No post-End mute.
        const float SplashLead125 = 0.12f, RushCrest125 = 3.72f, WallRelease125 = SkiWallRelease125.FixedS, WallLayerDb125 = -8f;
        bool carveDeferred125; float carveDb125, carvePitch125;
        SkiSpray wallSpray125; System.Action<int, float, float> onWallStart125, onWallPeak125, onWallEnd125;
        bool wallOpen125, wallSplashDone125, wallLayerOn125; int wallBall125 = -1; float wallAmp125, wallH125;
        AudioSource wallSwell125; AudioClip wallSwellClip125;
        float wallRel125 = SkiWallRelease125.FixedS, swellRelAge125 = -1f, swellRelV0125;   // SOL 1A-AUDIO-RELEASE: rope release, swell release clock
        const float WallDeclickS125 = 0.012f; bool wallBaked125;   // SOL v4: baked release replaces the fade; 12 ms de-click on the swell voice
        bool WallGate125 => wallOpen125;
        float WallGainDb125 => 20f * Mathf.Log10(Mathf.Clamp(wallAmp125 * wallH125 / 3.1f, 0.355f, 1.12f));
        float WallPitch125 => Mathf.Lerp(1.05f, 0.94f, Mathf.InverseLerp(2.0f, 3.5f, wallH125));
        void WallHook125(SkiSpray s)
        {
            if (s == wallSpray125) return;
            WallUnhook125();
            if (s == null) return;
            if (onWallStart125 == null) { onWallStart125 = OnWallStart125; onWallPeak125 = OnWallPeak125; onWallEnd125 = OnWallEnd125; }
            s.WallStart125Evt += onWallStart125; s.WallPeak125Evt += onWallPeak125; s.WallEnd125Evt += onWallEnd125; wallSpray125 = s;
        }
        void WallUnhook125()
        {
            if (wallSpray125 != null) { wallSpray125.WallStart125Evt -= onWallStart125; wallSpray125.WallPeak125Evt -= onWallPeak125; wallSpray125.WallEnd125Evt -= onWallEnd125; }
            wallSpray125 = null; wallOpen125 = false; wallSplashDone125 = false; carveDeferred125 = false;
        }
        void OnWallStart125(int ball, float amp, float H)
        {
            if (game == null || !started) return;
            wallOpen125 = true; wallSplashDone125 = false; wallBall125 = ball; wallAmp125 = amp; wallH125 = H;
            float ttp = wallSpray125 != null ? wallSpray125.WallTimeToPeak125 : float.NaN; if (float.IsNaN(ttp)) ttp = 0.3f;
            wallSwell125 = Play("skier_plow_rush", game.SkierPos, -12f + WallGainDb125, GSkier, WallPitch125, 0.02f, Mathf.Max(0f, RushCrest125 - ttp));
            wallSwellClip125 = wallSwell125 != null ? wallSwell125.clip : null;
            swellRelAge125 = -1f; wallBaked125 = false;
        }
        void OnWallPeak125(int ball, float amp, float H)
        {
            if (!wallOpen125 || ball != wallBall125) return;
            wallAmp125 = amp; wallH125 = H;
            if (!wallSplashDone125) WallSplash125(SplashLead125);   // fallback: the lead window was skipped, play the transient now
        }
        void OnWallEnd125(int ball, float amp, float H)
        {
            if (!wallOpen125 || ball != wallBall125) return;
            wallOpen125 = false;
            wallRel125 = SkiWallRelease125.ReleaseS(game != null && game.sim != null ? game.sim.ropeIndex : 0);
            WallReleaseBake125();   // SOL v4: baked release replaces the swell fade when the rope's clip is in the Bank
        }
        void WallSplash125(float offset)
        {
            wallSplashDone125 = true;
            if (game != null) Play("skier_dws_splash", game.SkierPos, -2f + WallGainDb125, GSkier, WallPitch125, 0.03f, Mathf.Clamp(offset, 0f, SplashLead125));
        }
        void Wall125(float dt, Vector3 sp)
        {
            WallHook125(game != null ? game.Spray125 : null);
            var s = wallSpray125;
            if (s == null) { wallOpen125 = false; }
            if (carveDeferred125 && !wallOpen125)
            {   // the deferred carve whoosh, once, only if the skier is still up and spraying
                carveDeferred125 = false;
                if (game.mode == SkiViewGame.Mode.Pass && !game.JumpGearOn && game.SkierDepth < 0.4f)
                {   // SOL v4: same 0.6 s key as v3, then a carve_spray variant
                    if (Cool(CarveBase, 0.6f)) Play(pickCarve.Next(), sp, carveDb125, GSkier, carvePitch125, 0.05f, 0f, 0f);
                }
            }
            // splash pre-roll: start the clip SplashLead125 before the peak (or that much into the clip if the frame landed late)
            if (s != null && wallOpen125 && !wallSplashDone125)
            {
                float ttp = s.WallTimeToPeak125;
                if (!float.IsNaN(ttp) && ttp <= SplashLead125) WallSplash125(SplashLead125 - ttp);
            }
            // swell: follow the skier; release after End
            if (wallSwell125 != null)
            {
                if (wallSwell125.clip != wallSwellClip125 || !wallSwell125.isPlaying) { wallSwell125 = null; swellRelAge125 = -1f; }   // voice ended or was reused
                else
                {
                    wallSwell125.transform.position = sp;
                    if (!wallOpen125) { wallSwell125.volume = wallBaked125 ? Mathf.MoveTowards(wallSwell125.volume, 0f, dt * swellRelV0125 / WallDeclickS125) : SkiWallRelease125.SwellStep(wallSwell125.volume, ref swellRelAge125, ref swellRelV0125, wallRel125, dt); if (wallSwell125.volume <= 0f) { wallSwell125.Stop(); wallSwell125 = null; swellRelAge125 = -1f; } }
                }
            }
            // continuous layer on WallW125 (Pending() starts / stops the source on its volume)
            float w = s != null && game.mode == SkiViewGame.Mode.Pass && !game.trickMode ? Mathf.Clamp01(s.WallW125) : 0f;
            if (trickSlide != null && (w > 0f || wallLayerOn125))
            {
                trickSlide.volume = Mathf.MoveTowards(trickSlide.volume, Db(WallLayerDb125 + GSkier) * w, dt / (w > 0f ? 0.06f : SkiWallRelease125.LayerReleaseS(wallRel125)));
                wallLayerOn125 = w > 0f || trickSlide.volume > 0f;
            }
        }

        // ---------- Wave 3: script-fader snapshots (Miles AUDIOMIXER-SNAPSHOT-SPEC §2-§3), PA callouts, crowd swells ----------
        void Snapshots(float dt)
        {
            if (!SkiFeatureFlags.W3Snapshots) { if (snapsOn) { snapsOn = false; snaps.Reset(); } return; }
            snapsOn = true;
            var m = game.mode;
            SkiAudioSnapshots.Snap want = SkiAudioSnapshots.Snap.Normal;
            if (m == SkiViewGame.Mode.Fallen) want = SkiAudioSnapshots.Snap.CrashDuck;                       // out 0.85 s once DeepStart begins
            else if (game.jphase == SkiViewGame.JPhase.Flight) want = SkiAudioSnapshots.Snap.JumpAir;          // lip pop .. touch-down
            else if (m == SkiViewGame.Mode.Sink || game.JumpResultsOpen) want = SkiAudioSnapshots.Snap.Results;
            snaps.TransitionTo(want);
            snaps.Tick(dt, Time.time);
        }
        public SkiAudioSnapshots.Snap CurrentSnapshot => snaps.Current;
        public float SnapshotBoatLpfHz => snaps.BoatLpfHz;   // for the AudioMixer asset / AudioLowPassFilter path (not WebGL)

        void PlayPA(string id)
        {
            if (!SkiFeatureFlags.W3Audio || id == null) return;
            var s = PlayFromPool(poolPA, id, null, -3f, GPA, 1f, 0f, 0f, 1.5f);
            if (s != null && s.clip != null) snaps.PaDuck(s.clip.length, Time.time);   // §2 PA-Duck: Boat -3.5, Ambient -3.0
        }
        void PaAt(string id, float delay)
        {
            for (int i = 0; i < PA_Q; i++) if (paQAt[i] <= 0f) { paQId[i] = id; paQAt[i] = Time.time + delay; return; }
        }
        void PaQueue()
        {
            for (int i = 0; i < PA_Q; i++)
            {
                if (paQAt[i] <= 0f || Time.time < paQAt[i]) continue;
                paQAt[i] = 0f; string id = paQId[i]; paQId[i] = null;
                if (id == null)
                {   // next-line callout: only when the rope actually shortened after the clean pass
                    var sim = game != null ? game.sim : null; int r = sim != null ? sim.ropeIndex : -1;
                    if (r != passRope && r >= 0 && r < PA_LINE.Length) id = PA_LINE[r];
                }
                PlayPA(id);
            }
        }
        void JumpTierPA(float distM)
        {
            if (distM >= PaJumpMonsterM) { Play("amb_crowd_swell_jump_monster", null, -3f, GPA, 1f, 0.02f, 0f, 8f); PaAt("pa_jump_tier_monster", 0.9f); }
            else if (distM >= PaJumpBigM) PaAt("pa_jump_tier_big", 0.9f);
            else if (distM >= PaJumpGoodM) PaAt("pa_jump_tier_good", 0.9f);
        }
        void CrowdSwell(float dt)
        {
            if (crowdSwellLoop == null || crowdSwellLoop.clip == null) return;
            bool on = SkiFeatureFlags.W3Audio && Tournament && game.mode == SkiViewGame.Mode.Pass && game.sim != null;
            float target = on ? Db(-14f + 8f * Mathf.Clamp01(game.sim.passBuoys / 6f) + GPA) : 0f;   // swells with the ball count
            crowdSwellLoop.volume = Mathf.MoveTowards(crowdSwellLoop.volume, target, dt / (on ? 1.5f : 0.6f));
            if (crowdSwellLoop.volume > 0f && !crowdSwellLoop.isPlaying) crowdSwellLoop.Play();
            else if (crowdSwellLoop.volume <= 0f && crowdSwellLoop.isPlaying) crowdSwellLoop.Stop();
        }
    }

    // SKIAUDIO-PICK-BEGIN (pure C#: no UnityEngine, no allocation after construction; extracted verbatim by tests/run_v4_tests.sh)
    /// <summary>SOL v4 variety pick: a fixed set of variant ids, resolved once against the Bank (missing variants dropped), picked with its own
    /// SplitMix64 stream (deterministic per seed, independent of UnityEngine.Random and of the sim), never the same variant twice in a row when
    /// two or more are available, and the base id when none are.</summary>
    public sealed class SkiAudioPick
    {
        readonly string baseId; readonly string[] ids; readonly int[] avail; readonly int availN; int lastPos = -1; ulong state;
        public SkiAudioPick(string baseId, string[] variants, ulong seed, System.Predicate<string> has)
        {
            this.baseId = baseId; ids = variants ?? new string[0]; avail = new int[ids.Length]; int n = 0;
            for (int i = 0; i < ids.Length; i++) if (ids[i] != null && (has == null || has(ids[i]))) avail[n++] = i;
            availN = n; state = seed;
        }
        public int Available => availN;
        public string BaseId => baseId;
        ulong NextU()
        {
            unchecked
            {
                ulong z = (state += 0x9E3779B97F4A7C15ul);
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ul; z = (z ^ (z >> 27)) * 0x94D049BB133111EBul;
                return z ^ (z >> 31);
            }
        }
        /// <summary>Index into the variant array, or -1 = the base id (no variant in the Bank).</summary>
        public int NextIndex()
        {
            if (availN == 0) return -1;
            if (availN == 1) { lastPos = 0; return avail[0]; }
            int span = lastPos < 0 ? availN : availN - 1;
            int k = (int)(NextU() % (ulong)span);
            if (lastPos >= 0 && k >= lastPos) k++;
            lastPos = k; return avail[k];
        }
        public string Next() { int i = NextIndex(); return i < 0 ? baseId : ids[i]; }
        public string Id(int i) => i < 0 ? baseId : ids[i];
    }
    // SKIAUDIO-PICK-END

    /// <summary>SOL 1A-AUDIO-RELEASE: turn-wall audio release on the #125 wall clock. Reads SkiSpray.WallPeak125 / WallStop125 live by
    /// sim.ropeIndex with the same clamp and 0.02 s floors as SkiSpray.DriveTurnWall125 (SkiSpray.cs L710 / L741) and r1 W1CutWallClock.
    /// Gate: the SAME switch as the 1A look side (r1 WaterLookWave1Cut): env SKIVIEW_W1CUT, read once by WaterLookWave1Cut.Parse(),
    /// plus r1's W1CutWallClock.Enabled. Flag unset / 0 / off: fixed 0.35 s, linear MoveTowards, exactly the pre-patch SkiAudio.
    /// Requires the 1A r1 file (nextver-1a-timing) in the same assembly. No allocation.</summary>
    public static class SkiWallRelease125
    {
        public static bool Enabled { get { WaterLookWave1Cut.Parse(); return WaterLookWave1Cut.Enabled && W1CutWallClock.Enabled; } }
        public const float FixedS = 0.35f;   // pre-patch SkiAudio.WallRelease125
        const float MinGapS = 0.02f;
        static float At(float[] a, int rope)
        {
            if (a == null || a.Length == 0) return float.NaN;
            int i = rope < 0 ? 0 : (rope >= a.Length ? a.Length - 1 : rope);
            return a[i];
        }
        /// <summary>Wall release (s) = t1 - tp for the rope, else FixedS if the arrays are missing or Enabled is false.</summary>
        public static float ReleaseS(int rope)
        {
            if (!Enabled) return FixedS;
            float t0 = At(SkiSpray.WallStart125, rope), p = At(SkiSpray.WallPeak125, rope), e = At(SkiSpray.WallStop125, rope);
            if (float.IsNaN(t0) || float.IsNaN(p) || float.IsNaN(e)) return FixedS;
            float tp = Mathf.Max(t0 + MinGapS, p), t1 = Mathf.Max(tp + MinGapS, e);
            return t1 - tp;
        }
        /// <summary>Continuous layer fall rate denominator once the wall envelope is 0 (linear tracker; only the length follows the rope).</summary>
        public static float LayerReleaseS(float rel) { return Enabled ? rel : FixedS; }
        /// <summary>One frame of the swell release. Enabled: v0 * (1 - SmoothStep(age / rel)), the wall's falling shape (SkiSpray.cs L742).
        /// Disabled: MoveTowards(vol, 0, dt / 0.35), the pre-patch line.</summary>
        public static float SwellStep(float vol, ref float age, ref float v0, float rel, float dt)
        {
            if (!Enabled) return Mathf.MoveTowards(vol, 0f, dt / FixedS);
            if (age < 0f) { age = 0f; v0 = vol; return vol; }
            age += dt;
            float x = rel > 1e-4f ? age / rel : 1f;
            return x >= 1f ? 0f : v0 * (1f - Mathf.SmoothStep(0f, 1f, x));
        }
    }
}
