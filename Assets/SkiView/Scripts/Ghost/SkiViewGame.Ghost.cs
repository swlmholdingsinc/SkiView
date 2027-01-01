// SKI VIEW Ghost Runs - SkiViewGame.Ghost.cs. New partial + driver + boot. NO edit to any existing file:
// the driver attaches itself after scene load and only READS SkiViewGame state (GhostReadLive). SkierSim / SkierRig untouched.
// Flags: scripting define SKIVIEW_GHOST (OFF by default: this file compiles to nothing). Runtime, when compiled in:
//   ?ghost= / -ghost  0 = off | 1 = PB ghost, else leaderboard ghost | pb = PB only | lb = leaderboard only   (wins over env)
//   env SKIVIEW_GHOST 0 = off | 1 = on (same as ghost=1).   Off at runtime = no component, no object, no file access.
// Driver state machine (LateUpdate, order 10020, after the game's Update and rig):
//   Idle --run starts (Pass / Jump / trick Active)--> Running: record + play ghost from t = 0
//   Running --same run continues--> Running
//   Running --run ends--> Idle: Finished (slalom pass counted / jump landed / trick results) -> save PB if better, unless assisted
//                               Aborted (restart, skip, jump crash, trick cancel) -> nothing saved; ghost hidden either way
// Course frame: run start dir = sign(dot(skier forward, CourseFwd(+1))), so a ghost recorded northbound plays on a southbound pass.
#if SKIVIEW_GHOST
using UnityEngine;
using UnityEngine.SceneManagement;
using SkiView.Ghost;

namespace SkiView
{
    internal struct GhostLive
    {
        public SkiViewGame.Mode mode;
        public bool trickRunning, trickResults, jumpFlight, assisted, valid;
        public int passes, rounded, trickScore;
        public float slalomScore, jumpDist, trickAirY;
        public Vector3 pos, fwd, courseFwd1;
        public float leanDeg, boatMs, ropeM;
        public int ropeIndex;
        public byte hands;
    }

    public partial class SkiViewGame
    {
        /// <summary>Ghost Runs: read-only snapshot of this frame. Writes nothing on the game, sim or rig. No allocation.</summary>
        internal void GhostReadLive(ref GhostLive g)
        {
            g.valid = skier != null && sim != null;
            if (!g.valid) return;
            g.mode = mode; g.passes = passes;
            g.trickRunning = trickMode && (tphase == TPhase.Active || tphase == TPhase.PassDone);
            g.trickResults = tphase == TPhase.Results;
            g.jumpFlight = mode == Mode.Jump && jphase == JPhase.Flight;
            g.rounded = sim.roundedBalls;
            g.slalomScore = sim.last.buoys + sim.last.rope * 6;
            g.jumpDist = JumpDistance; g.trickScore = TrickScore; g.trickAirY = TrickAirY;
            g.assisted = autopilot || ChallengeActive || SkiViewClinic.Active
                || IsRunAssisted(mode == Mode.Jump ? RunEvent.Jump : g.trickRunning ? RunEvent.Trick : RunEvent.Slalom);
            g.pos = skier.position; g.fwd = skier.forward; g.leanDeg = leanRightDeg;
            g.courseFwd1 = path != null ? path.CourseFwd(1) : Vector3.forward;
            g.boatMs = sim.boatSpeedMs; g.ropeM = sim.ropeM; g.ropeIndex = sim.ropeIndex;
            g.hands = (byte)((HandleDistL125 < 0.12f ? 1 : 0) | (HandleDistR125 < 0.12f ? 2 : 0));
        }
    }

    public enum GhostSource : byte { Off, Auto, PbOnly, LbOnly }

    [DefaultExecutionOrder(10020)]
    public sealed class SkiGhostDriver : MonoBehaviour
    {
        public static GhostSource Source = GhostSource.Off;
        public static bool Parsed;
        /// <summary>Leaderboard ghost source. Default = hand-imported files in ghosts/import/. Inject another read-only provider here.</summary>
        public static IGhostBlobProvider LeaderboardProvider;
        public const float BaseAlpha = 0.38f;

        enum RunKind : byte { None, Slalom, Jump, Trick }

        SkiViewGame game;
        GhostStore store;
        SkiGhostVisual visual;
        readonly GhostRecorder rec = new GhostRecorder();
        readonly GhostTrack play = new GhostTrack(), lbScratch = new GhostTrack();
        byte[] lbBuf;
        GhostLive live;
        RunKind run = RunKind.None;
        bool playing;
        int passes0, rounded0, cursor;
        float t;
        Vector3 fwd, right; float yawFrame;
        ulong lakeA, lakeB; bool lakeOk;
        // cached PB per mode for this lake (so a run start never reads disk twice)
        readonly GhostTrack[] pb = { new GhostTrack(), new GhostTrack(), new GhostTrack() };
        readonly bool[] pbLoaded = new bool[3];

        /// <summary>Live vs ghost for a HUD (deliverable #4 may show it). valid = false when no ghost plays.</summary>
        public GhostDelta Delta;
        public bool GhostPlaying => playing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Parse();
            if (Source == GhostSource.Off) return;
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            Attach();
        }
        static void OnScene(Scene s, LoadSceneMode m) => Attach();

        public static void Parse()
        {
            if (Parsed) return; Parsed = true;
            string env = System.Environment.GetEnvironmentVariable("SKIVIEW_GHOST");
            string arg = SkiViewArgs.Get("ghost");
            string v = arg ?? env;
            Source = FromString(v);
        }

        public static GhostSource FromString(string v)
        {
            if (v == null) return GhostSource.Auto;   // compiled in + nothing set = on
            v = v.Trim().ToLowerInvariant();
            if (v == "0" || v == "off" || v == "false") return GhostSource.Off;
            if (v == "pb") return GhostSource.PbOnly;
            if (v == "lb") return GhostSource.LbOnly;
            return GhostSource.Auto;
        }

        static void Attach()
        {
            if (!Application.isPlaying || Source == GhostSource.Off) return;
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null || g.GetComponent<SkiGhostDriver>() != null) return;
            g.gameObject.AddComponent<SkiGhostDriver>();
        }

        void Awake()
        {
            game = GetComponent<SkiViewGame>();
            string dir = System.IO.Path.Combine(Application.persistentDataPath, "ghosts");
            var fs = new SystemGhostFs();
            store = new GhostStore(fs, dir);
            if (LeaderboardProvider == null) LeaderboardProvider = new FileGhostBlobProvider(fs, dir);
            lbBuf = new byte[GhostCore.MaxBlob + 1];
            visual = SkiGhostVisual.Create();
            lakeOk = game != null && GhostCore.PackLakeId(game.lakeId, out lakeA, out lakeB);
            Debug.Log("[SkiView] ghost: on source=" + Source + " lake=" + (game != null ? game.lakeId : "-") + " lakeOk=" + lakeOk + " dir=" + dir);
        }

        void OnDestroy() { if (visual != null) Destroy(visual.gameObject); }

        RunKind Classify()
        {
            if (!live.valid) return RunKind.None;
            if (live.mode == SkiViewGame.Mode.Pass) return RunKind.Slalom;
            if (live.mode == SkiViewGame.Mode.Jump) return RunKind.Jump;
            if (live.trickRunning) return RunKind.Trick;
            return RunKind.None;
        }

        void LateUpdate()
        {
            if (game == null || !lakeOk) return;
            game.GhostReadLive(ref live);
            RunKind k = Classify();
            if (run != RunKind.None && k != run) EndRun();
            if (run == RunKind.None && k != RunKind.None) BeginRun(k);
            if (run == RunKind.None) return;
            float dt = Time.deltaTime;
            t += dt;
            LivePose(out GhostPose lp);
            rec.Push(dt, lp);
            if (!playing) return;
            GhostCore.Sample(play, t, out GhostPose gp);
            Vector3 w = right * gp.x + Vector3.up * gp.y + fwd * gp.z;
            float alpha = GhostCore.ProximityAlpha(Vector3.Distance(w, live.pos), BaseAlpha);
            if (t > play.Duration + 0.5f || (gp.flags & GhostCore.FlagFallen) != 0) alpha = 0f;   // ghost done / ghost fell
            visual.Apply(w, gp.yaw + yawFrame, gp.lean, gp.pitch, gp.hands, alpha);
            GhostCore.Compare(play, t, lp.z, live.rounded - rounded0, ref cursor, out Delta);
        }

        void LivePose(out GhostPose p)
        {
            Vector3 q = live.pos;
            p.x = Vector3.Dot(q, right); p.y = q.y; p.z = Vector3.Dot(q, fwd);
            Vector3 f = live.fwd;
            p.yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg - yawFrame;
            p.lean = live.leanDeg;
            p.pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
            p.hands = live.hands;
            byte fl = 0;
            if (live.jumpFlight || live.trickAirY > 0.05f) fl |= GhostCore.FlagAirborne;
            if (live.mode == SkiViewGame.Mode.Fallen) fl |= GhostCore.FlagFallen;
            if (live.rounded > rounded0 + roundedSeen) { fl |= GhostCore.FlagBuoy; roundedSeen = live.rounded - rounded0; }
            if (run == RunKind.Slalom && Mathf.Abs(live.leanDeg) > 12f && (fl & GhostCore.FlagAirborne) == 0) fl |= GhostCore.FlagSpray;
            p.flags = fl;
        }
        int roundedSeen;

        static GhostMode ModeOf(RunKind k) => k == RunKind.Jump ? GhostMode.Jump : k == RunKind.Trick ? GhostMode.Trick : GhostMode.Slalom;

        void BeginRun(RunKind k)
        {
            run = k; t = 0f; cursor = 0; passes0 = live.passes; rounded0 = live.rounded; roundedSeen = 0; Delta = default;
            float d = Vector3.Dot(live.fwd, live.courseFwd1) >= 0f ? 1f : -1f;
            fwd = live.courseFwd1 * d; fwd.y = 0f; fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
            right = Vector3.Cross(Vector3.up, fwd);
            yawFrame = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            LivePose(out GhostPose first);
            GhostMode m = ModeOf(k);
            rec.Begin(m, GhostCore.DefaultHz, lakeA, lakeB, (ushort)Mathf.Clamp(Mathf.RoundToInt(live.boatMs * 360f), 0, 65535),
                (ushort)Mathf.Clamp(Mathf.RoundToInt(live.ropeM * 100f), 0, 65535), (byte)Mathf.Clamp(live.ropeIndex, 0, 255), (sbyte)d, first);
            playing = PickGhost(m);
            if (playing) visual.Begin(); else visual.Hide();
        }

        bool PickGhost(GhostMode m)
        {
            int i = (int)m;
            if (Source != GhostSource.LbOnly)
            {
                if (!pbLoaded[i]) { pbLoaded[i] = true; if (store.TryLoadPb(m, lakeA, lakeB, pb[i]) != GhostLoad.Ok) pb[i].count = 0; }
                if (pb[i].count >= 2) { play.CopyFrom(pb[i]); return true; }
                if (Source == GhostSource.PbOnly) return false;
            }
            return GhostLeaderboard.TryLoad(LeaderboardProvider, m, lakeA, lakeB, lbBuf, lbScratch, play, out _);
        }

        void EndRun()
        {
            RunKind k = run; run = RunKind.None; playing = false; visual.Hide(); Delta = default;
            int score = -1;
            if (k == RunKind.Slalom && live.passes > passes0) score = GhostCore.ScoreMilli(live.slalomScore);
            else if (k == RunKind.Jump && live.mode != SkiViewGame.Mode.Fallen && live.jumpDist > 0f) score = GhostCore.ScoreMilli(live.jumpDist);
            else if (k == RunKind.Trick && live.trickResults) score = GhostCore.ScoreMilli(live.trickScore);
            if (score < 0 || live.assisted) { rec.Abort(); return; }
            if (!rec.Finish(score)) return;
            var r = store.SavePbIfBetter(rec.track);
            int i = (int)rec.track.mode;
            if (r == GhostSave.Saved) { pb[i].CopyFrom(rec.track); pbLoaded[i] = true; }
            Debug.Log("[SkiView] ghost: run end mode=" + rec.track.mode + " score=" + (score / 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " samples=" + rec.track.count + " save=" + r);
        }
    }
}
#endif
