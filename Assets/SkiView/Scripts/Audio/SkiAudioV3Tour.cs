// SkiAudioV3Tour: SKI VIEW Wave 3 Tournament Atmosphere, Broadcast Stingers & W3-06 Deep-Water Start audio
// (Miles Brooks, Sound Designer, 11 Dec 2026).
// OFF by default. Everything below compiles only with the scripting define SKIVIEW_AUDIO_V3_TOUR. Without it this file is two small
// enums plus one empty static class whose methods are all [Conditional("SKIVIEW_AUDIO_V3_TOUR")], so every call site compiles away
// and nothing runs, loads or allocates.
//
// When ON, it is an additive layer beside SkiAudio v4.1 and SkiAudioV2. It never calls, reads or changes SkiAudio, SkiAudioBank,
// SkiAudioPick or SkiAudioV2, and it never writes to SkiViewGame, SkierSim or SkiViewEvents (no physics or scoring effect).
// Passive inputs (read-only, public in r12 e2apply): SkiViewGame.mode, dwsDuration, JumpDistance, BoatPos, SkierPos, sim.ropeIndex,
// and its own cursor on the SkiViewEvents ring (BallPass, Land). Explicit 1-line triggers: Crowd(), Stinger(), DwsBeat(),
// Dws_InGear(), Dws_RopeTaut(), Dws_HitIt() (Raymond W3-06 hook names, = DwsBeat(1/2/3)), DwsSequence(), TournamentAtmosphere(). Clips: Resources/SkiViewAudioV3Tour/<id> (13 Vorbis clips, loaded once in Setup).
// Zero per-frame heap allocation: every source, clip, picker, cooldown and smoothing value is created in Setup(); Update and the
// public trigger methods only do float math, AudioSource property writes, Play/Stop on pre-made voices and a ring read.
// Integration: NOT TESTED on device.

#if SKIVIEW_AUDIO_V3_TOUR
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>Shoreline crowd reaction tier. Pass = clean 6-buoy pass / solid trick combo; ShortLine = 38 or 39.5 OFF clear,
    /// 55 m+ jump, big trick combo; Hero = 41 OFF clear, 60 m+ jump, record-breaking run.</summary>
    public enum V3TourCrowdTier { Pass = 1, ShortLine = 2, Hero = 3 }
    /// <summary>Mamta Wave 4 spec 03 / 05 banners. Rank order (low to high): Top8Final, PersonalBest, CourseRecord, SeasonChampion.</summary>
    public enum V3TourStinger { PersonalBest = 0, CourseRecord = 1, Top8Final = 2, SeasonChampion = 3 }

    public sealed class SkiAudioV3Tour : MonoBehaviour
    {
        public static SkiAudioV3Tour Instance { get; private set; }

        // ---------------- clip ids (Resources/SkiViewAudioV3Tour/<id>) ----------------
        const string Dir = "SkiViewAudioV3Tour/";
        const string ID_BED = "v3_crowd_shore_bed_loop", ID_HERO = "v3_crowd_swell_hero";
        static readonly string[] ID_PASS = { "v3_crowd_swell_pass_01", "v3_crowd_swell_pass_02" };
        static readonly string[] ID_SHORT = { "v3_crowd_swell_shortline_01", "v3_crowd_swell_shortline_02" };
        // index = (int)V3TourStinger
        static readonly string[] ID_STING = { "v3_stinger_personal_best", "v3_stinger_course_record", "v3_stinger_top8_final", "v3_stinger_season_champion" };
        static readonly int[] STING_RANK = { 1, 2, 0, 3 };
        static readonly string[] ID_DWS = { "v3_dws_beat1_ingear", "v3_dws_beat2_rope_taut", "v3_dws_beat3_hit_it_surge" };

        // ---------------- mix constants ----------------
        public const float MasterDb = -2f;
        // The bed is mastered at RMS -26 dBFS to pass QC; -14 dB playback puts it near -42 dBFS RMS, well under the game.
        const float BED_DB = -14f, SWELL_DB = -6f, STING_DB = -4f, DWS_DB = -3f;
        static readonly float[] TIER_DB = { -3f, -1.5f, 0f };                       // Pass, ShortLine, Hero on top of SWELL_DB
#if SKIVIEW_AUDIO_V2
        const float DWS3_DB = -4f;   // SkiAudioV2 plays its own deep-start surge on DeepStart entry: sit beat 3 under it
#else
        const float DWS3_DB = 0f;
#endif
        const float StingDuckDb = -7f, DuckAttS = 0.06f, DuckRelS = 0.6f, BedFadeS = 1.5f, CrowdCoolS = 2.5f, JumpCrowdDelayS = 0.6f;
        // W3-06: Float Ready 0.6 s, In Gear 0.6 s, Hit It 1.0 s (2.2 s). Beat offsets as fractions of DeepStart length so the passive
        // sequencer follows r12 (dwsDuration 3.2 s -> 0.00 / 0.87 / 1.75 s) and Diego's 2.2 s rework (-> 0.00 / 0.60 / 1.20 s) alike.
        static readonly float[] DWS_FRAC = { 0f, 0.6f / 2.2f, 1.2f / 2.2f };
        static readonly float[] DWS_BEAT_DB = { 0f, 3f, DWS3_DB };   // beat 2 file is ~3.4 LU lower (peak-capped by the taut snap): +3 dB evens the three beats

        SkiViewGame game;
        AudioSource bed, sting; AudioSource[] swell; AudioSource[] dws;
        AudioClip hero; AudioClip[] passClips, shortClips, stingClips, dwsClips;
        V3Pick pickPass, pickShort;
        int swellVoice, dwsVoice, cursor, dropped, stingPlaying = -1;
        float swellGain0, swellGain1, bedVol, duck, stingEnd, crowdNext, crowdTierPlaying, crowdEnd;
        float dwsT = -1f, dwsLen; int dwsNext = 3; bool dwsExplicit;
        float jumpCheckAt = -1f;
        bool bedWanted = true, bedForced, passive = true, muteCrowd, muteBed, muteSting, muteDws;
        SkiViewGame.Mode modePrev;

        /// <summary>SplitMix64 no-repeat picker (value type, no allocation).</summary>
        struct V3Pick
        {
            ulong s; int last;
            public V3Pick(ulong seed) { s = seed; last = -1; }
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
            var g = Object.FindFirstObjectByType<SkiViewGame>();   // scene load only, never per frame
            if (g != null) Ensure(g);
        }
        /// <summary>Optional explicit hook (next to SkiAudio.Ensure). Idempotent.</summary>
        public static void Ensure(SkiViewGame g)
        {
            if (Instance == null)
            {
                var go = new GameObject("SkiAudioV3Tour"); DontDestroyOnLoad(go);
                Instance = go.AddComponent<SkiAudioV3Tour>(); Instance.Setup();
            }
            Instance.Attach(g);
        }

        static AudioClip Clip(string id)
        {
            var c = Resources.Load<AudioClip>(Dir + id);
            if (c == null) Debug.LogWarning("[SkiView] audio v3 tour: missing clip " + id);   // Setup only
            return c;
        }
        AudioSource Src(string label, bool is3D, int pri, AudioClip clip, bool loop)
        {
            var go = new GameObject(label); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = is3D ? 0.85f : 0f; s.minDistance = 8f; s.maxDistance = 250f;
            s.rolloffMode = AudioRolloffMode.Logarithmic; s.dopplerLevel = 0f; s.priority = pri; s.clip = clip; s.loop = loop; s.volume = 0f;
            s.ignoreListenerPause = !is3D;   // results / pause screens may pause the listener: 2D crowd and stingers still speak
            return s;
        }
        void Setup()
        {
            bool all = SkiViewArgs.Listed("v3mute", "all");
            muteCrowd = all || SkiViewArgs.Listed("v3mute", "crowd"); muteBed = all || SkiViewArgs.Listed("v3mute", "bed");
            muteSting = all || SkiViewArgs.Listed("v3mute", "stinger"); muteDws = all || SkiViewArgs.Listed("v3mute", "dws");
            passive = !SkiViewArgs.Listed("v3tour", "nopassive");
            bed = Src("V3CrowdBed", false, 210, Clip(ID_BED), true);
            swell = new AudioSource[2]; for (int i = 0; i < 2; i++) swell[i] = Src("V3CrowdSwell", false, 140, null, false);
            sting = Src("V3Stinger", false, 24, null, false);
            dws = new AudioSource[2]; for (int i = 0; i < 2; i++) dws[i] = Src("V3DwsBeat", true, 70, null, false);
            hero = Clip(ID_HERO);
            passClips = new AudioClip[ID_PASS.Length]; for (int i = 0; i < passClips.Length; i++) passClips[i] = Clip(ID_PASS[i]);
            shortClips = new AudioClip[ID_SHORT.Length]; for (int i = 0; i < shortClips.Length; i++) shortClips[i] = Clip(ID_SHORT[i]);
            stingClips = new AudioClip[ID_STING.Length]; for (int i = 0; i < stingClips.Length; i++) stingClips[i] = Clip(ID_STING[i]);
            dwsClips = new AudioClip[ID_DWS.Length]; for (int i = 0; i < dwsClips.Length; i++) dwsClips[i] = Clip(ID_DWS[i]);
            pickPass = new V3Pick(0x5EED0003A0D10001ul); pickShort = new V3Pick(0x5EED0003A0D10002ul);
        }
        void Attach(SkiViewGame g)
        {
            game = g; modePrev = g.mode; cursor = SkiViewEvents.Head; dropped = 0; jumpCheckAt = -1f;
            if (passive && !dwsExplicit && g.mode == SkiViewGame.Mode.DeepStart) StartSequence(g.dwsDuration);
        }
        void Awake() { if (Instance == null) Instance = this; }
        void OnDestroy() { if (Instance == this) { Instance = null; SceneManager.sceneLoaded -= OnSceneLoaded; } }

        static float Db(float v) { return v <= -79f ? 0f : Mathf.Pow(10f, v / 20f); }

        // ================= public 1-line trigger API (all no-ops when the define is off) =================
        /// <summary>Shoreline crowd reaction. A higher tier interrupts a lower one; same or lower tier inside the 2.5 s cooldown is dropped.</summary>
        public static void Crowd(V3TourCrowdTier tier) { if (Instance != null) Instance.PlayCrowd((int)tier); }
        /// <summary>Score-card banner stinger. Fire on the frame the banner starts its slide-in (first transient is at t = 0 in every clip).
        /// A higher-rank stinger replaces a playing lower one; a lower-rank one while a higher one plays is dropped
        /// (so COURSE RECORD always wins over NEW PERSONAL BEST on the same card). Callers must already apply LeaderboardEligible.</summary>
        public static void Stinger(V3TourStinger which) { if (Instance != null) Instance.PlayStinger((int)which); }
        /// <summary>W3-06 explicit beat (1 = Float Ready / in-gear clunk, 2 = In Gear / rope taut, 3 = Hit It! surge). The first explicit
        /// call turns the passive sequencer off for the session, so Diego's DeepStart 3-beat state owns the timing.</summary>
        public static void DwsBeat(int beat) { if (Instance != null) { Instance.dwsExplicit = true; Instance.dwsT = -1f; Instance.PlayDws(beat - 1); } }
        // Raymond W3-06 spec v1.0 (raymond/wave3-dws-falls/W3_06_START_DOCK_DWS_SPEC_v1.0.md) hook names, one per beat.
        // Dws_InGear = beat 1 (in-gear clunk), Dws_RopeTaut = beat 2 (rope taut), Dws_HitIt = beat 3 (V8 pull surge).
        // Each is [Conditional]: with the define off the call site is removed; with it on the attribute has no effect.
        /// <summary>Raymond W3-06: Dws_InGear = DwsBeat(1). In Raymond's timeline the in-gear clunk is at actionT 0.60 s.</summary>
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Dws_InGear() { DwsBeat(1); }
        /// <summary>Raymond W3-06: Dws_RopeTaut = DwsBeat(2). Clip's taut snap is 0.42 s in, so call it about 0.42 s before the snap
        /// (Raymond: rope reaches taut at actionT 1.00 s, so call at about 0.58 s), or call at 1.00 s to play the creak before a later snap.</summary>
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Dws_RopeTaut() { DwsBeat(2); }
        /// <summary>Raymond W3-06: Dws_HitIt = DwsBeat(3). Throttle crack 0.03 s into the clip; Raymond's "Hit it!" is at actionT 1.20 s.</summary>
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Dws_HitIt() { DwsBeat(3); }
        /// <summary>Run the built-in 3-beat sequencer now over totalSeconds (W3-06 target 2.2 s).</summary>
        public static void DwsSequence(float totalSeconds) { if (Instance != null) Instance.StartSequence(totalSeconds); }
        /// <summary>Tournament shoreline bed on/off (default: on while a run is active). Calling it once hands control to the caller.</summary>
        public static void TournamentAtmosphere(bool on) { if (Instance != null) { Instance.bedForced = true; Instance.bedWanted = on; } }

        // ================= voices =================
        void PlayCrowd(int tier)
        {
            if (muteCrowd || tier < 1 || tier > 3) return;
            float now = Time.unscaledTime;
            bool busy = now < crowdEnd;
            if (now < crowdNext && !(busy && tier > crowdTierPlaying)) return;
            AudioClip c = tier == 3 ? hero : tier == 2 ? shortClips[pickShort.Next(shortClips.Length)] : passClips[pickPass.Next(passClips.Length)];
            if (c == null) return;
            if (busy) swell[swellVoice].Stop();
            swellVoice = 1 - swellVoice; var s = swell[swellVoice];
            float g = Db(SWELL_DB + TIER_DB[tier - 1] + MasterDb);
            if (swellVoice == 0) swellGain0 = g; else swellGain1 = g;
            s.Stop(); s.clip = c; s.time = 0f; s.volume = g * (1f - duck * (1f - Db(StingDuckDb))); s.Play();
            crowdTierPlaying = tier; crowdEnd = now + c.length; crowdNext = now + CrowdCoolS;
        }
        void PlayStinger(int idx)
        {
            if (muteSting || idx < 0 || idx >= stingClips.Length || stingClips[idx] == null) return;
            float now = Time.unscaledTime;
            if (now < stingEnd && stingPlaying >= 0 && STING_RANK[stingPlaying] >= STING_RANK[idx]) return;
            var c = stingClips[idx];
            sting.Stop(); sting.clip = c; sting.time = 0f; sting.volume = Db(STING_DB + MasterDb); sting.Play();
            stingPlaying = idx; stingEnd = now + c.length;
        }
        void PlayDws(int i)
        {
            if (muteDws || i < 0 || i > 2 || dwsClips[i] == null || game == null) return;
            dwsVoice = 1 - dwsVoice; var s = dws[dwsVoice];     // two voices: each beat's tail overlaps the next beat cleanly
            s.Stop(); s.clip = dwsClips[i]; s.time = 0f; s.volume = Db(DWS_DB + DWS_BEAT_DB[i] + MasterDb);
            s.transform.position = i == 1 ? Vector3.Lerp(game.BoatPos, game.SkierPos, 0.5f) : game.BoatPos;   // rope beat sits mid-line
            s.Play();
        }
        void StartSequence(float total)
        {
            if (muteDws) return;
            dwsLen = Mathf.Max(0.5f, total); dwsT = 0f; dwsNext = 0;
        }

        // ================= per frame =================
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool live = game != null && game.isActiveAndEnabled;
            if (live)
            {
                if (cursor > SkiViewEvents.Head) cursor = SkiViewEvents.Head;   // SkiViewEvents.Reset (scene reload / tests)
                var mode = game.mode;
                if (passive && !dwsExplicit && mode == SkiViewGame.Mode.DeepStart && modePrev != SkiViewGame.Mode.DeepStart) StartSequence(game.dwsDuration);
                if (mode != SkiViewGame.Mode.DeepStart && !dwsExplicit && dwsT >= 0f && dwsNext < 3 && modePrev == SkiViewGame.Mode.DeepStart) dwsT = -1f;   // DWS aborted
                modePrev = mode;
                Events();
                JumpCrowd();
            }
            Sequencer(dt);
            Mix(dt, live);
        }
        void Sequencer(float dt)
        {
            if (dwsT < 0f) return;
            dwsT += dt;
            while (dwsNext < 3 && dwsT >= DWS_FRAC[dwsNext] * dwsLen) { PlayDws(dwsNext); dwsNext++; }
            if (dwsNext >= 3) dwsT = -1f;
        }
        void Events()
        {
            SkiViewEvent e;
            while (SkiViewEvents.TryRead(ref cursor, out e, ref dropped))
            {
                if (!passive) continue;
                if (e.Kind == SkiViewEventKind.BallPass && e.Src == SkiViewEventSrc.Sim && e.Index == 5)
                {   // 6th ball credited = full pass. Tier by rope: 41 / 43 OFF hero, 38 / 39.5 OFF short line, else polite pass applause
                    int rope = game.sim != null ? game.sim.ropeIndex : 0;
                    PlayCrowd(rope >= 7 ? 3 : rope >= 5 ? 2 : 1);
                }
                else if (e.Kind == SkiViewEventKind.Land && e.Src == SkiViewEventSrc.Jump)
                    jumpCheckAt = Time.unscaledTime + JumpCrowdDelayS;     // Land fires before the land / crash decision: wait, then judge
            }
        }
        void JumpCrowd()
        {
            if (jumpCheckAt < 0f || Time.unscaledTime < jumpCheckAt) return;
            jumpCheckAt = -1f;
            if (game.mode == SkiViewGame.Mode.Fallen) return;         // crashed landing: no applause
            float d = game.JumpDistance;
            if (d >= 60f) PlayCrowd(3); else if (d >= 55f) PlayCrowd(2); else if (d >= 45f) PlayCrowd(1);
        }
        void Mix(float dt, bool live)
        {
            float now = Time.unscaledTime;
            bool stingOn = now < stingEnd && sting.isPlaying;
            float target = stingOn ? 1f : 0f;
            duck += (target - duck) * (1f - Mathf.Exp(-dt / (target > duck ? DuckAttS : DuckRelS)));
            float dk = 1f - duck * (1f - Db(StingDuckDb));
            if (swell[0].isPlaying) swell[0].volume = swellGain0 * dk;
            if (swell[1].isPlaying) swell[1].volume = swellGain1 * dk;
            bool want = !muteBed && (bedForced ? bedWanted : live);
            bedVol = Mathf.MoveTowards(bedVol, want ? 1f : 0f, dt / BedFadeS);
            if (bed.clip == null) return;
            bed.volume = Mathf.Sin(bedVol * 1.5707964f) * Db(BED_DB + MasterDb) * dk;
            if (bedVol > 0.0005f) { if (!bed.isPlaying) { if (bed.time > 0f) bed.UnPause(); else bed.Play(); } }
            else if (bed.isPlaying) bed.Pause();
        }
    }
}
#else
namespace SkiView
{
    public enum V3TourCrowdTier { Pass = 1, ShortLine = 2, Hero = 3 }
    public enum V3TourStinger { PersonalBest = 0, CourseRecord = 1, Top8Final = 2, SeasonChampion = 3 }

    /// <summary>SKIVIEW_AUDIO_V3_TOUR is not defined: empty stub. Every call is removed by the compiler ([Conditional]).</summary>
    public static class SkiAudioV3Tour
    {
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Ensure(SkiViewGame g) { }
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Crowd(V3TourCrowdTier tier) { }
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Stinger(V3TourStinger which) { }
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void DwsBeat(int beat) { }
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void DwsSequence(float totalSeconds) { }
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Dws_InGear() { }
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Dws_RopeTaut() { }
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void Dws_HitIt() { }
        [System.Diagnostics.Conditional("SKIVIEW_AUDIO_V3_TOUR")] public static void TournamentAtmosphere(bool on) { }
    }
}
#endif
