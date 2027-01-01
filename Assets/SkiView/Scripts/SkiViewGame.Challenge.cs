#if SKIVIEW_PRIZE
using System.Security.Cryptography;
#endif
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// OFFICIAL CHALLENGE MODE: "BEAT 3 BUOYS @ 43 OFF"
    ///   - Strictly tournament slalom (NO free-roam mode):
    ///     * Boat speed locked to 36 MPH (58 km/h)
    ///     * Autopilot / assists disabled (pure manual timing &amp; edge control)
    ///     * Uses real-world calibrated shortline physics (15 OFF .. 43 OFF; world-record wall at ~2.5-3.0 @ 43 OFF)
    ///     * Entry options:
    ///       1) Official Tournament Ladder (starts at 28 OFF / 14.25 m, auto-shortens 28 -> 32 -> 35 -> 38 -> 39.5 -> 41 -> 43 OFF)
    ///       2) Direct 43 OFF Qualifier (drops straight onto the 36 MPH run-in at 43 OFF / 9.75 m)
    ///     * The Challenge goal: 3.5, 4, 4.5, 5, 5.5, or 6 buoys @ 43 OFF (the game's own test is buoys > 3.01).
    ///     * Any contest code is compiled out unless the contest define is set (Dec 10 legal ruling); the Play build never sets it.
    /// </summary>
    public partial class SkiViewGame
    {
        public const string CHAL_BEST_PREF = "sv.challenge.best";
        public const string CHAL_ATT_PREF  = "sv.challenge.attempts";
#if SKIVIEW_PRIZE
        public const string CHAL_WON_PREF  = "sv.challenge.won";
        // Dec 10: the old "sv.challenge.code" (device-hash claim code) is retired. The Entry Reference lives under its own key so an old
        // value left in PlayerPrefs by an earlier build is never shown as an Entry Reference.
        public const string CHAL_ENTRYREF_PREF = "sv.challenge.entryref";
#endif
        // CHALLENGE-LADDER-SCORE (Nov 10): the best pass is also kept as rope + buoys. The packed float alone cannot tell
        // 0 @ 28 OFF (12.0) from 6 @ 22 OFF (12.0), so a 0 at the ladder start was shown as "6 @ 22 OFF".
        public const string CHAL_BEST_ROPE_PREF = "sv.challenge.best.rope";
        public const string CHAL_BEST_BUOYS_PREF = "sv.challenge.best.buoys";

        [System.NonSerialized] bool challengeActive;
        [System.NonSerialized] bool challengeDirect43;
        [System.NonSerialized] bool challengeAssisted;
        [System.NonSerialized] bool challengeJustWon;

        public bool ChallengeActive => challengeActive;
        public bool ChallengeDirect43 => challengeDirect43;
        public bool ChallengeJustWon => challengeJustWon;

        public static float ChallengeBestScore => PlayerPrefs.GetFloat(CHAL_BEST_PREF, -1f);
        public static int ChallengeAttempts => PlayerPrefs.GetInt(CHAL_ATT_PREF, 0);
#if SKIVIEW_PRIZE
        public static bool ChallengeWonFreeSki => PlayerPrefs.GetInt(CHAL_WON_PREF, 0) == 1;
        /// <summary>Non-binding lookup label (Griffin v4.2 "Entry Reference"). NOT a winner code, voucher or proof of a win. Random: it is not
        /// derived from the device, an install id, the score or the attempt number.</summary>
        public static string ChallengeEntryReference => PlayerPrefs.GetString(CHAL_ENTRYREF_PREF, "");
#endif

        public static string FormatChallengeScore(float sc)
        {
            if (sc < 0f) return "No attempts yet";
            int ropeIdx; float b;
            int sr = PlayerPrefs.GetInt(CHAL_BEST_ROPE_PREF, -1);
            if (sr >= 0 && Mathf.Abs(SkiView.Logic.SlalomBest.Pack(sr, PlayerPrefs.GetFloat(CHAL_BEST_BUOYS_PREF, 0f)) - sc) < 0.001f)
            { ropeIdx = sr; b = PlayerPrefs.GetFloat(CHAL_BEST_BUOYS_PREF, 0f); }   // CHALLENGE-LADDER-SCORE: the pass that was skied
            else
            {
                // older saves (packed only): the ladder never skis 15 or 22 OFF, so a packed 12.0 is 0 @ 28 OFF, not 6 @ 22 OFF
                ropeIdx = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(0f, sc - 0.01f) / 6f), 0, SkierSim.ROPE_LABEL.Length - 1);
                b = sc - ropeIdx * 6f;
                if (b <= 0.01f && sc > 0.01f) b = 6f;
                if (ropeIdx < CHAL_LADDER_START) { ropeIdx = CHAL_LADDER_START; b = Mathf.Max(0f, sc - CHAL_LADDER_START * 6f); }
            }
            return $"{SkierSim.Fmt(Mathf.Clamp(b, 0f, 6f))} @ {SkierSim.ROPE_LABEL[ropeIdx]} · 36 MPH";
        }
        /// <summary>CHALLENGE-LADDER-SCORE: first ladder rope (28 OFF). Direct entry is rope 8 (43 OFF).</summary>
        public const int CHAL_LADDER_START = 2;

        /// <summary>CHALLENGE-LADDER-SCORE (Scott, Nov 10: "go around 1 ball it still says you only got half a buoy"): a pass that
        /// ends in the slack-line fall (SkierSim.CheckCourse) went down AT the ball it had just rounded, before the wake, so it scores
        /// the half for that ball (IWWF 8.09). The results line now says so and gives the reason: how fast the skier was still
        /// swinging out (late) or already diving in (early) at the ball against the rope's limit. Text only; no score or rule change.
        /// Empty for every other result.</summary>
        public static string SlackFallDetail(SkierSim s, SkierSim.PassResult r)
        {
            if (s == null || r.clean || string.IsNullOrEmpty(r.why) || !r.why.StartsWith("Caught an edge (slack line)")) return "";
            int ball = Mathf.Clamp(r.rounded, 1, 6);
            float tol = SkierSim.RW_TOL[Mathf.Clamp(r.rope, 0, SkierSim.RW_TOL.Length - 1)];
            float side = s.pendingHalf != 0f ? s.pendingHalf : (ball % 2 == 1 ? 1f : -1f);
            float vOut = s.LateralVel * side;   // + = still swinging out past the ball, - = already diving back in
            string how = Mathf.Abs(vOut) >= tol
                ? (vOut > 0f ? $"still swinging out {vOut:0.00} m/s at the ball (limit {tol:0.00}): turn earlier" : $"already diving in {-vOut:0.00} m/s at the ball (limit {tol:0.00}): turn later")
                : $"slack built up over the pass ({Mathf.Abs(vOut):0.00} m/s at this ball, limit {tol:0.00})";
            return $"Went down at buoy {ball} before the wake: half a buoy · {how}";
        }

        public void ChallengeCancel()
        {
            challengeActive = false;
            challengeJustWon = false;
        }

        public void BeginChallengeMode(bool direct43)
        {
            if (!inited) Init();
            SkiViewClinic.ClearActive();
            if (trickMode) { trickMode = false; SetTrickGear(false); tphase = TPhase.Off; }
            if (jumpMode && !jumpOnly) { jumpMode = false; SetJumpGear(false); jphase = JPhase.None; }

            challengeActive = true;
            challengeDirect43 = direct43;
            challengeAssisted = false;
            challengeJustWon = false;
            autopilot = false;
            runMph = 36;
            passes = 0;
            cleanPasses = 0;

            int startRope = direct43 ? 8 : CHAL_LADDER_START;   // 8 = 43 OFF (9.75 m), 2 = 28 OFF (14.25 m) Tournament Ladder
            ApplySki(SetupSki);
            LaunchChallengePass(StartDir, startRope);
        }

        void LaunchChallengePass(int dir, int ropeIdx)
        {
            if (path == null || path.Count == 0) return;
            DropReset();
            passDir = dir == 0 ? StartDir : dir;
            autopilot = false;
            runMph = 36;
            challengeJustWon = false;

            ropeIdx = Mathf.Clamp(ropeIdx, 0, SkierSim.ROPE_M.Length - 1);
            sim.Recover();
            sim.ropeIndex = ropeIdx;
            sim.ropeM = SkierSim.ROPE_M[ropeIdx];
            ropeTarget = sim.ropeM;
            sim.theta = 0.05f;
            sim.omega = 0f;

            mode = Mode.Turn;
            actionT = 0f; throttle = 1f;
            skipTurn = false; turnaround = false; spinSink = false; spinCall = false;

            float startProg = Mathf.Max(-210f, -(passWindowLate + 20f));
            boatS = path.FindS(passDir, startProg);
            boatPos = path.Position(boatS);
            boatFwd = path.Tangent(boatS);
            prevHeading = Heading(boatFwd);
            PlaceSkier();
            float spd = path.Speed(boatS) * SpeedMul;
            skierPrev = skierPos - boatFwd * (spd * FIXED);
            skierVel = boatFwd * spd;
            headPrev = float.NaN; headRate = 0f; wakeN = 0; skiN = 0; lastRopeT = -1f;
            snapCamNext = true;
            if (rig != null) rig.ResetSmoothing();

            int att = ChallengeAttempts + 1;
            PlayerPrefs.SetInt(CHAL_ATT_PREF, att);
            PlayerPrefs.Save();

            banner = ropeIdx == 8
#if SKIVIEW_PRIZE
                ? (SkiView.Accounts.SvAccountsConfig.PrizeEnabled
                    ? "WIN A FREE SKI · BEAT 3 BUOYS @ 43 OFF · 36 MPH"
                    : "CHALLENGE · BEAT 3 BUOYS @ 43 OFF · 36 MPH")
#else
                ? "CHALLENGE · BEAT 3 BUOYS @ 43 OFF · 36 MPH"
#endif
                : $"CHALLENGE LADDER · {SkierSim.ROPE_LABEL[ropeIdx]} · 36 MPH (TARGET: >3 @ 43 OFF)";
            bannerT = 3.6f;
        }

        /// <summary>Continues to the next shortened Challenge rope on a clean pass, or retries the current Challenge pass immediately.</summary>
        public void ChallengeNextOrRetry(bool advanceIfClean)
        {
            if (!challengeActive) { RetryPass(); return; }
            int nextRope = challengeDirect43 ? 8 : sim.ropeIndex;
            int nextDir = advanceIfClean ? -passDir : passDir;
            LaunchChallengePass(nextDir, nextRope);
        }

        void RecordChallengePassResult(SkierSim.PassResult res)
        {
            if (!challengeActive) return;
            challengeJustWon = false;
            if (autopilot || jumpAssist || SlalomPassAssisted) challengeAssisted = true;   // jump-control v2/v3/v3b: autopilot flag; deep links do not change Challenge
            if (challengeAssisted) return;

            float sc = res.rope * 6f + res.buoys;
            if (sc > ChallengeBestScore + 0.001f)
            {
                PlayerPrefs.SetFloat(CHAL_BEST_PREF, sc);
                PlayerPrefs.SetInt(CHAL_BEST_ROPE_PREF, res.rope);      // CHALLENGE-LADDER-SCORE
                PlayerPrefs.SetFloat(CHAL_BEST_BUOYS_PREF, res.buoys);
            }

            // Winning condition: legitimate manual 36 MPH pass at 43 OFF (ropeIndex == 8) beating 3.0 buoys (> 3.01f => 3.5+ buoys).
#if SKIVIEW_PRIZE
            // r6b22: the prize stays off (PrizeEnabled false) until counsel clears it; no local code is issued.
#endif
            if (res.rope == 8 && res.buoys > 3.01f && runMph == 36)
            {
                challengeJustWon = true;
#if SKIVIEW_PRIZE
                if (SkiView.Accounts.SvAccountsConfig.PrizeEnabled)
                {
                    PlayerPrefs.SetInt(CHAL_WON_PREF, 1);
                    if (string.IsNullOrEmpty(ChallengeEntryReference))
                        PlayerPrefs.SetString(CHAL_ENTRYREF_PREF, NewEntryReference());
                }
#endif
            }
            PlayerPrefs.Save();
        }

#if SKIVIEW_PRIZE
        // Crockford base32 (no I L O U): reads cleanly over the phone / in an e-mail.
        const string ENTRY_REF_ALPHABET = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

        /// <summary>"ER-XXXX-XXXX": 40 random bits from the OS CSPRNG. Deliberately NOT a function of SystemInfo.deviceUniqueIdentifier, any install id,
        /// the score, the attempt count or the time. It is a label the sponsor can look a submitted run up by; it proves nothing.</summary>
        static string NewEntryReference()
        {
            var b = new byte[5];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            var c = new char[8];
            ulong v = ((ulong)b[0] << 32) | ((ulong)b[1] << 24) | ((ulong)b[2] << 16) | ((ulong)b[3] << 8) | b[4];
            for (int i = 0; i < 8; i++) c[i] = ENTRY_REF_ALPHABET[(int)((v >> (35 - 5 * i)) & 31)];
            return "ER-" + new string(c, 0, 4) + "-" + new string(c, 4, 4);
        }
#endif
    }
}
