using System;

namespace SkiView
{
    /// <summary>C# port of the slalom pendulum + scoring from cutline-app/src/game/sim.ts and course.ts (v1.2.0).
    /// Frame (same as the TS sim, "TS frame"): boat travels -Z, entrance gate at Z=0, buoys at Z=-(27+41i),
    /// exit gate at Z=-259, +X = skier's right. theta = rope angle from straight behind (+ = skier left).</summary>
    [Serializable]
    public class SkierSim
    {
        public const float BUOY_OFFSET = 11.5f, BUOY_SPACING = 41f, FIRST_BUOY = 27f, COURSE_LENGTH = 259f;
        public const float GATE_Z = 0f, EXIT_Z = -COURSE_LENGTH;
        public const float PYLON_Y = 1.285f /* SkiBoat.fbx TowPoint: tow ball above the waterline */, HANDLE_Y = 0.92f, ARM_REACH = 0.9f, REACH = 1.85f;
        public static readonly float[] ROPE_M = { 18.25f, 16.0f, 14.25f, 13.0f, 12.0f, 11.25f, 10.75f, 10.25f, 9.75f };
        public static readonly string[] ROPE_LABEL = { "15 OFF", "22 OFF", "28 OFF", "32 OFF", "35 OFF", "38 OFF", "39.5 OFF", "41 OFF", "43 OFF" };

        // Difficulty (cutline "amateur" tuning, run at 34 mph for N1)
        public float leanPower = 23f, maxOmega = 2.45f, gateHalf = 2.5f, buoySlack = 1.9f;
        public bool missGatesEnds = true;
        // skier stats from TOP-TIER-PLAN §10.3
        public float cut = 1.06f, hold = 1.06f, edge = 1.08f, reach = 1.04f;
        // b10.21 short-line difficulty (Scott Oct 23 + polish/slalom-pass-rates.md).
        // Goal: a little easier from 22 off (not much); short line still gets hard; stepped curve with 38 cliff.
        // Evidence: BoS M1 scrape ~1/9 @35, ~1/20 @38; recreational estimates in that brief. Tables not wild guesses.
        // Indices match ROPE_LABEL: 15, 22, 28, 32, 35, 38, 39.5, 41, 43.
        static readonly float[] ROPE_PHYS_MUL = {
            1.00f,  // 15  — baseline (tutorial)
            1.07f,  // 22  — b10.6 was 1.05; +2% more ease (Scott: little easier from 22)
            1.04f,  // 28  — step down from 22 (was 1.06 flat mid-band)
            0.94f,  // 32  — 32-off turn-window fix (was 1.01; pairs with RW_RESTORE=0; RW_TOL 0.6 -> 0 in the ball-1 fix)
            0.98f,  // 35  — rare (~11% M1); slight physics tax (was 1.02 ease)
            0.94f,  // 38  — cliff: rope < buoy offset; first hard filter (~5% M1)
            0.92f,  // 39.5
            0.90f,  // 41
            0.88f,  // 43  — WR territory
        };
        static readonly float[] ROPE_GATE_EXTRA_M = {
            0.22f,  // 15 welcoming
            0.20f,  // 22 (was 0.18 for 22–32 flat)
            0.12f,  // 28
            0.08f,  // 32
            0.04f,  // 35
            0f, 0f, 0f, 0f  // 38+ tournament-strict
        };
        static readonly float[] ROPE_BUOY_GRACE_M = {
            0.22f,  // 15 wide
            0.18f,  // 22 (was 0.15 for 22–32)
            0.12f,  // 28
            0.08f,  // 32
            0.04f,  // 35
            0f, 0f, 0f, 0f  // 38+ full 11.5 m — must stretch
        };

        /// <summary>b10.21: physics mul by rope (torque / maxOmega help). &gt;1 easier, &lt;1 short-line tax.</summary>
        public float RopePhysicsMul()
        {
            int i = ropeIndex < 0 ? 0 : (ropeIndex >= ROPE_PHYS_MUL.Length ? ROPE_PHYS_MUL.Length - 1 : ropeIndex);
            return ROPE_PHYS_MUL[i];
        }
        public float GateExtraM()
        {
            int i = ropeIndex < 0 ? 0 : (ropeIndex >= ROPE_GATE_EXTRA_M.Length ? ROPE_GATE_EXTRA_M.Length - 1 : ropeIndex);
            return ROPE_GATE_EXTRA_M[i];
        }
        /// <summary>|x| on the ball side that still counts as rounded. 38+ = full BUOY_OFFSET (no grace).</summary>
        public float BuoyClearNeed()
        {
            int i = ropeIndex < 0 ? 0 : (ropeIndex >= ROPE_BUOY_GRACE_M.Length ? ROPE_BUOY_GRACE_M.Length - 1 : ropeIndex);
            return BUOY_OFFSET - ROPE_BUOY_GRACE_M[i];
        }

        // ---- b10.48 real-world line-length calibration (Scott, Nov 6: "do every line length by real world statistics",
        // "a very small chance people beat 3 at 43 off"). Physical, policy-proof: past RW_THETA0 the ski has spent its outward
        // speed, so the lean can no longer drive the skier wider (no parking on the theta = 1.62 rail) and the moving boat's line
        // tension pulls the skier back in (pendulum restoring pull RW_RESTORE). The outbound apex is therefore a true curved arc
        // whose width falls off quadratically with turn-timing error; no steering policy can flatten it, only centre it on the
        // ball. RW_STRETCH_M sets the per-rope reach margin. Every term is gated on ropeIndex > 0: 15 OFF is bit-exact b10.21.
        // Fitted on Booster with policy re-optimization; see skiview-qa/karthik/line-stats/staged_realworld/REALWORLD_LINE_LENGTH_REPORT.md.
        /// <summary>Line-tension restoring pull past RW_THETA0 (rad/s^2 per rad), per rope (index = ROPE_LABEL).</summary>
        public static readonly float[] RW_RESTORE = { 0.0000f, 0.0000f, 0.0000f, 0.0000f, 15.0000f, 15.0000f, 15.0000f, 15.0000f, 15.0000f };
        /// <summary>Angle (rad) past which the lean stops driving the skier wider and the restoring pull starts.</summary>
        public static readonly float[] RW_THETA0 = { 1.6200f, 1.6200f, 1.6200f, 1.3200f, 1.3000f, 1.3000f, 1.4200f, 1.4200f, 1.3500f };
        /// <summary>Max apex stretch (m) per rope.</summary>
        public static readonly float[] RW_STRETCH_M = { 1.0000f, 1.0000f, 1.0000f, 1.0000f, 1.0000f, 1.0000f, 1.0000f, 1.0000f, 1.0000f };
        /// <summary>Shortline slack / turn-carry per rounded ball (rad off RW_THETA0), x up to 3 for a late / narrow turn. Accumulates over the pass.</summary>
        public static readonly float[] RW_LOAD = { 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f };
        /// <summary>Shortline apex-timing tolerance (m/s): at each rounded ball the skier's lateral speed (still swinging out = late,
        /// already diving in = early) costs (|vx| / RW_TOL)^2 of slack load. 0 = off (15-32). At 35 a single ball with e^2 >= 1 goes down;
        /// at 38-43 the load still accumulates over the pass and goes down past 1.0.</summary>
        /// 210 ball-1 fix (Scott Nov 11, 8:01 AM CT: "falling at 1 ball ... caught an edge"): 32 OFF 0.60 -> 0. With RW_RESTORE[3] = 0 nothing
        /// shapes the 32 OFF apex, so a clean ball 1 straight off the gate cut was judged at 0.6 m/s (half of 35 OFF) and went down.
        public static readonly float[] RW_TOL = { 0.0000f, 0.0000f, 0.0000f, 0.0000f, 1.2500f, 0.6000f, 0.2000f, 0.1850f, 0.0950f };
        /// <summary>Shortline autopilot: aim width (m) and gain, same commitment a real skier (and the tuned controller) gives the ball.</summary>
        public static readonly float[] RW_AP_W = { 13.5000f, 11.8000f, 12.0000f, 11.8000f, 11.8000f, 12.5000f, 16.0000f, 14.5000f, 13.5000f };
        /// <summary>Shortline autopilot gain and pre-turn lead (m before the ball where it already aims at the next ball), per rope.</summary>
        public static readonly float[] RW_AP_K = { 1.5000f, 1.5000f, 0.6000f, 1.0000f, 1.0000f, 3.0000f, 0.3000f, 0.6000f, 1.5000f };
        public static readonly float[] RW_AP_LEAD = { 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 5.0000f, 0.0000f, 0.0000f, 0.0000f };
        /// <summary>C3: metres past the ball the autopilot still aims at it. 0 on 38-43 keeps those ropes unchanged. C4 look-ahead is 15 OFF only.</summary>
        public static readonly float[] AP_APEX_LAG_M = { 4.5f, 5.0f, 6.0f, 4.0f, 3.0f, 0f, 0f, 0f, 0f };
        public const float AP_LOOK0_S = 0.45f;
        /// <summary>AP-RETUNE (Nov 10): 1 = predictive apex-timing autopilot on this rope. Autopilot only: RW_TOL, the slack rule and the
        /// human path are untouched. Each step it rolls a private copy of the sim forward to the next ball for a set of lean levels and
        /// keeps the level whose predicted (|vx| / RW_TOL)^2 at the ball (and on the frames either side) is smallest with the ball cleared.</summary>
        public static readonly float[] RW_AP_PRED = { 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f, 1f };
        /// <summary>Predictive autopilot: rope angle (rad) on the ball side past which it always leans fully out (reach / stretch at the ball).</summary>
        public static readonly float[] RW_AP_FULL_TH = { 1.15f, 1.15f, 1.15f, 1.15f, 1.15f, 1.35f, 1.00f, 0.93f, 1.12f };
        /// <summary>Predictive autopilot: weight of the worst (|vx| / RW_TOL)^2 within AP_ROBUST_N frames of the ball (timing robustness).</summary>
        public static readonly float[] RW_AP_ROBUST_W = { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 2.8f, 1.2f, 2.3f, 0.7f };
        /// <summary>Predictive autopilot: frames either side of the ball that the robustness term looks at (max 15).</summary>
        public static readonly float[] RW_AP_ROBUST_N = { 3f, 3f, 3f, 3f, 3f, 1f, 1f, 2f, 1f };
        /// <summary>Predictive autopilot: each lean level is also rolled with the rope angle nudged +/- this much (rad; the boat's
        /// small heading wobble) and scored by the worst of the three, so a plan that only works to the last 0.001 rad is not chosen.</summary>
        public static readonly float[] RW_AP_PERT = { 0f, 0f, 0f, 0f, 0f, 0.0038f, 0.0033f, 0.0019f, 0.0013f };
        /// <summary>Predictive autopilot: clearance (m) it keeps outside the ball judge line.</summary>
        public static readonly float[] RW_AP_CLEAR_M = { 0.02f, 0.02f, 0.02f, 0.02f, 0.02f, 0.04f, 0.03f, 0.07f, 0.04f };
        /// <summary>Accumulated slack / line load this pass (rad). Reset by BeginPass and Recover.</summary>
        public float rwLoad, rwSlack;
        float RwTh0 => Math.Max(0.9f, RwTheta0 - rwLoad);
        // ---- SKIVIEW_W2_LADDER41 (Karthik, Nov 28; NEXT build): harder-only fix for the baseline 39.5 < 41 inversion. Changes ONLY the 41 OFF
        // entries of RW_THETA0 / RW_TOL, read through RwTheta0 / RwTol exactly as if the table entry were edited (physics, judging, autopilot
        // plan and fall log). Default OFF: every other rope, and 41 with the switch OFF, read the frozen aa74963d tables bit for bit.
        /// <summary>SKIVIEW_W2_LADDER41=1: 41 OFF uses W2_L41_THETA0 / W2_L41_TOL. Independent of the other W2 switches (SKIVIEW_W2=1 does NOT turn it on).</summary>
        public static bool W2Ladder41 = W2EnvOwn("SKIVIEW_W2_LADDER41");
        /// <summary>41 OFF RW_THETA0 under SKIVIEW_W2_LADDER41 (rad). Lower = restoring pull and no-outward-drive start earlier = narrower apex = harder. aa74963d: 1.42.</summary>
        public static float W2_L41_THETA0 = 1.42f;
        /// <summary>41 OFF RW_TOL under SKIVIEW_W2_LADDER41 (m/s). Lower = (|vx|/TOL)^2 slack load per ball grows = harder. aa74963d: 0.185; chosen 0.150 (mildest value with 41 &lt; 39.5 at p &lt; 0.05 at both speeds, results/l41b). RW_THETA0 stays 1.42 (only 1.38 works: ~14 pp cliff 1.39-&gt;1.38).</summary>
        public static float W2_L41_TOL = 0.150f;
        const int L41 = 7;
        float RwTheta0 => W2Ladder41 && RwI == L41 ? W2_L41_THETA0 : RW_THETA0[RwI];
        float RwTol => W2Ladder41 && RwI == L41 ? W2_L41_TOL : RW_TOL[RwI];
        static bool W2EnvOwn(string n) { try { return Environment.GetEnvironmentVariable(n) == "1"; } catch { return false; } }
        int RwI => ropeIndex < 0 ? 0 : (ropeIndex >= RW_RESTORE.Length ? RW_RESTORE.Length - 1 : ropeIndex);

        // ---- Wave 2 (Ray, Nov 27; SPEC-01 wave2-slalom-physics): short-line inextensible tow line (XPBD, alpha = 0), slack-snap,
        // 38-43 snap falls and IWWF 8.09c / AWSA 10.12C tight-line credit. EVERYTHING is behind SKIVIEW_W2_* switches that default
        // OFF; with all of them OFF no W2 state is ever set and Step / CheckCourse / Lateral / Behind are the aa74963d code path.
        // Harder-only: every W2 fall is an added (OR) path, nothing in RW_*, ROPE_PHYS_MUL, grace or gate tables is touched.
        /// <summary>SKIVIEW_W2_SLACK=1: unilateral XPBD line (slack branch). SKIVIEW_W2=1 turns every W2 switch on (a switch set to 0 still wins).</summary>
        public static bool W2Slack = W2Env("SKIVIEW_W2_SLACK");
        /// <summary>SKIVIEW_W2_SNAPPOP=1: lean pop toward the boat when the line re-tensions (38-43).</summary>
        public static bool W2SnapPop = W2Env("SKIVIEW_W2_SNAPPOP");
        /// <summary>SKIVIEW_W2_SNAPFALL=1: knocked off when the re-tension closing speed exceeds W2_SNAP_FALL_MS (38-43; additive fall path).</summary>
        public static bool W2SnapFall = W2Env("SKIVIEW_W2_SNAPFALL");
        /// <summary>SKIVIEW_W2_TIGHTLINE=1: slack line at the boat-guide crossing of balls 1-5 ends scoring there (Karthik ruling, Nov 27). Exit gate may be slack.</summary>
        public static bool W2TightLine = W2Env("SKIVIEW_W2_TIGHTLINE");
        /// <summary>SKIVIEW_W2_LADDER=1: harder-only rope-order levers (Karthik, Nov 27): per-rope snap thresholds W2_SNAP_FALL_LADDER_MS and slack-probe
        /// angle offsets W2_ONSET_DTH_LADDER replace the plain W2 ones. Only ever makes the easier rope of an inverted pair harder.</summary>
        public static bool W2Ladder = W2Env("SKIVIEW_W2_LADDER");
        static bool W2Env(string n)
        {
            try
            {
                string v = Environment.GetEnvironmentVariable(n);
                if (v == "1") return true; if (v == "0") return false;
                return Environment.GetEnvironmentVariable("SKIVIEW_W2") == "1";
            }
            catch { return false; }
        }
        /// <summary>XPBD substeps per Step (dt_sub = FIXED / 8 = 1/480 s). Compile-time constant: never derived from render dt, rope or speed.</summary>
        public const int W2_NSUB = 8;
        /// <summary>Test hook only (N_sub 8 vs 16 convergence check). 0 = use W2_NSUB. Never set by the game.</summary>
        [NonSerialized] public static int W2NSubTest = 0;
        /// <summary>Slack onset depth (m): an episode counts as slack (scoring, snap) once L_eff - |x_s - p| exceeds this. [PROPOSED / CALIBRATE-ON-FOOTAGE]</summary>
        public const float W2_SLACK_ON_M = 0.05f;
        /// <summary>SKIVIEW_W2_LADDER slack onset depth by rope (m), each &lt;= W2_SLACK_ON_M: a shallower episode already counts as a slack line
        /// (tight-line rule, snap pop / fall) = harder only.</summary>
        public static readonly float[] W2_SLACK_ON_LADDER_M = { 0.05f, 0.05f, 0.05f, 0.05f, 0.05f, 0.05f, 0.02f, 0.02f, 0.05f };   // 39.5 / 41 = 0.02 m
        float W2SlackOn => W2Ladder ? W2_SLACK_ON_LADDER_M[RwI] : W2_SLACK_ON_M;
        /// <summary>Slack depth (m) that reads as a fully slack line in the visual sag (Slack01). Display only.</summary>
        public const float W2_SLACK_VIS_M = 0.5f;
        /// <summary>Lean pop per m/s of closing speed, toward the boat, clamp 0.5 (38-43 only). [PROPOSED] Never lower (lower = easier).</summary>
        public const float W2_SNAP_LEAN_GAIN = 0.25f, W2_SNAP_LEAN_MAX = 0.5f;
        /// <summary>Inward hydrodynamic side force per unit mass from an inward lean (m/s^2 per unit lean). Sets slack onset (tension proxy) and the
        /// inward drift while slack. [APPROVED-PROVISIONAL (Karthik, Nov 27); Blake footage sign-off pending: FOOTAGE-BASIS-PROVISIONAL.md]</summary>
        public static float W2AinGain = W2_AIN_GAIN;
        /// <summary>Ski / body water drag per unit mass while slack (m/s^2): with no line pull the skier falls back from the boat, which is
        /// what re-tensions the line. Same term enters the tension proxy as a_boat·cos(theta). [APPROVED-PROVISIONAL (Karthik, Nov 27); Blake footage
        /// sign-off pending: FOOTAGE-BASIS-PROVISIONAL.md] (~0.25 g)</summary>
        public const float W2_DRAG_MS2 = 2.5f;
        /// <summary>Harness sensitivity hook only (= W2_DRAG_MS2). Never set by the game.</summary>
        [NonSerialized] public static float W2DragMs2 = W2_DRAG_MS2;
        public const float W2_AIN_GAIN = 6.0f;   // screened 2 / 4 / 6 / 8 / 10 on the box harness (results/calib); 6 = no new ladder inversion, no significant ease
        /// <summary>Slack branch on this rope (index = ROPE_LABEL). 15-35 = 0: those ropes stay byte-identical to aa74963d (SPEC-01 §5.3).</summary>
        public static readonly float[] W2_SLACK_ROPE = { 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f, 1f };
        /// <summary>Snap-fall closing speed (m/s) by rope; 0 = disabled. 38 / 39.5 / 41 = 1.20 / 1.05 / 0.90 [PROPOSED / CALIBRATE-ON-FOOTAGE];
        /// 43 = W2_SNAP43 (Karthik retune Nov 27, replaces 0.75: see RESULTS.md / FOOTAGE-BASIS-PROVISIONAL.md).</summary>
        public static readonly float[] W2_SNAP_FALL_MS = { 0f, 0f, 0f, 0f, 0f, 1.20f, 1.05f, 0.90f, W2_SNAP43 };
        public const float W2_SNAP43 = 1.60f;   // Karthik retune Nov 27: was 0.75 (measured 43 OFF median re-tension 1.57 m/s: 0.75 knocked off almost every apex snap)
        /// <summary>SKIVIEW_W2_LADDER snap thresholds (m/s). Each entry is &lt;= W2_SNAP_FALL_MS (harder or equal).</summary>
        public static readonly float[] W2_SNAP_FALL_LADDER_MS = { 0f, 0f, 0f, 0f, 0f, 1.20f, 0.50f, 0.50f, W2_SNAP43 };   // 39.5 / 41 = 0.50 (screen results/retune U_u02_05)
        /// <summary>Slack probe region |theta| &gt; RwTh0 - dth (rad). Plain W2 = 0.10 on every rope; SKIVIEW_W2_LADDER per rope (&gt;= 0.10 = more slack = harder).</summary>
        public const float W2_ONSET_DTH = 0.10f;
        public static readonly float[] W2_ONSET_DTH_LADDER = { 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f };
        /// <summary>SKIVIEW_W2_LADDER slack-onset tension margin (m/s^2): the probe opens slack when T &lt;= margin. Plain W2 = 0; ladder &gt;= 0
        /// (a line already near zero load goes slack = harder only). Screened on the box harness (results/retune).</summary>
        public static readonly float[] W2_ONSET_TM_LADDER = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        float W2OnsetTm => W2Ladder ? W2_ONSET_TM_LADDER[RwI] : 0f;
        float W2SnapMs => W2Ladder ? W2_SNAP_FALL_LADDER_MS[RwI] : W2_SNAP_FALL_MS[RwI];
        float W2OnsetDth => W2Ladder ? W2_ONSET_DTH_LADDER[RwI] : W2_ONSET_DTH;
        /// <summary>W2 slack state (value types only, so MemberwiseClone look-ahead copies stay deterministic). w2R = |x_s - p| while slack,
        /// w2Vr = radial velocity (+ = away from the pylon), w2Depth = deepest slack this episode.</summary>
        [NonSerialized] public bool w2Slack; [NonSerialized] public float w2R, w2Vr, w2Depth, w2Depth0;
        /// <summary>Steps since the last rounded ball (slack may only start in the ball +0.0 .. +W2_ONSET_WIN_S window, SPEC-01 §2 timing).</summary>
        [NonSerialized] public int w2SinceBall = 1 << 20;
        /// <summary>Slack onset window after the ball line (s). Blake 27 Nov: CORRECTION widen 0.40 -&gt; 0.60 (clear slack onset after +0.40
        /// on 3 of 6 Charlie 41 balls). Karthik ADOPTED 0.60 (Nov 28). Step reads the hook W2OnsetWinS (= this constant; harness-only override).</summary>
        public const float W2_ONSET_WIN_S = 0.60f;   // Karthik Nov 28: ADOPTED 0.60 (Blake footage correction; was 0.40)
        /// <summary>Harness / live hook (= W2_ONSET_WIN_S). Never set by the game except via W2_SWEEP.</summary>
        [NonSerialized] public static float W2OnsetWinS = W2_ONSET_WIN_S;
        /// <summary>[HARNESS DIAGNOSTIC HOOK, legacy default, never set by the game] Earliest slack onset after the ball (s). 0 = legacy. Screened and rejected (FOOTAGE-BASIS §Blake).</summary>
        public const float W2_ONSET_MIN_S = 0f;
        [NonSerialized] public static float W2OnsetMinS = W2_ONSET_MIN_S;
        /// <summary>Uniform |theta| gate for the slack probe (rad). 0 = legacy (gate = RwTh0 − dth, which ties 38 to RW_THETA0=1.30).
        /// &gt;0 replaces RW_THETA0 so the probe no longer opens earlier at 38 than at 41.</summary>
        public const float W2_ONSET_TH = 0f;
        [NonSerialized] public static float W2OnsetTh = W2_ONSET_TH;
        /// <summary>Apex gate: slack may start only when omega*theta ≤ this (rad^2/s). 99 = disabled (legacy). 0 = at or past the
        /// outbound apex (footage slack is at the apex, ~ball +0.33 s).</summary>
        public const float W2_ONSET_APEX = 99f;
        [NonSerialized] public static float W2OnsetApex = W2_ONSET_APEX;
        /// <summary>Added to the slack-probe tension proxy (m/s^2), per rope. Positive = harder to go slack. 0 = no change.
        /// Harness hook for the rope-length term (Blake/Karthik: slack frequency must rise as the rope shortens).</summary>
        public static readonly float[] W2_PROXY_ADD = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        /// <summary>Weight on the Radius·ω² term in the proxy. 1 = legacy; 0 = virtual-apex (centripetal dropped).</summary>
        [NonSerialized] public static float W2RadiusTerm = 1f;
        /// <summary>Onset-window anchor: 0 = ball line (legacy), 1 = the skier's outbound apex (omega·theta turns from &gt;0 to ≤0 past
        /// |theta| 1.0), where line load is at its minimum (MOTION-REF; Bray-Miners ch. 5).</summary>
        [NonSerialized] public static float W2OnsetAnchor = 0f;
        [NonSerialized] public int w2SinceApex = 1 << 20; [NonSerialized] float w2PrevOT;
        /// <summary>Onset time of the last slack episode after the ball (s), and its duration (s). Telemetry only.</summary>
        [NonSerialized] public float w2LastOnsetS, w2LastDurS, w2LastDepth, w2LastOnsetApexS;
        /// <summary>W2 telemetry (harness / HUD): last re-tension closing speed (m/s), per-pass counts and maxima. Never read by the physics.</summary>
        [NonSerialized] public float w2LastClose, w2MaxClose, w2MaxDepth; [NonSerialized] public int w2Episodes, w2Snaps, w2EpSteps, w2MaxEpSteps;   // [NonSerialized]: no scene / inspector change
        /// <summary>SKIVIEW_W2_LADDER slack-branch ropes (screen only for the 15-35 inversions; default = W2_SLACK_ROPE, so 15-35 stay byte-identical).</summary>
        public static readonly float[] W2_SLACK_ROPE_LADDER = { 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f, 1f };
        bool W2On => W2Slack && (W2Ladder ? W2_SLACK_ROPE_LADDER[RwI] : W2_SLACK_ROPE[RwI]) > 0f;
        /// <summary>True while the line is slack deeper than W2_SLACK_ON_M (the tight-line rule reads this). Always false with W2 OFF.</summary>
        public bool W2SlackLine => w2Slack && w2Depth0 > W2SlackOn;
        /// <summary>0..1 slack depth for the visual sag (display only; scoring never reads ropeSag).</summary>
        public float Slack01 => w2Slack ? Clamp(w2Depth0 / W2_SLACK_VIS_M, 0f, 1f) : 0f;
        float W2Ain() => Sign(lean) != 0 && Sign(lean) != Sign(theta) ? W2AinGain * Math.Abs(lean) : 0f;
        void W2Reset() { w2Slack = false; w2R = 0f; w2Vr = 0f; w2Depth = 0f; w2Depth0 = 0f; w2SinceBall = 1 << 20; w2SinceApex = 1 << 20; w2PrevOT = 0f; w2LastOnsetS = 0f; w2LastDurS = 0f; w2LastDepth = 0f; }

        /// <summary>Slack branch: the skier is a free particle (boat-relative, horizontal plane) under the ski force, the line an alpha = 0
        /// unilateral distance constraint |x_s - p| &lt;= L_eff (pylon inverse mass 0), N_sub substeps, velocity then position (same
        /// symplectic order as omega then theta). Tangential ski force = the pendulum's own omega update (same leanPower·cut·ease, so
        /// ROPE_PHYS_MUL keeps its meaning); radial = W2Ain inward. Returns the outward radial speed removed by the projection (0 = no contact).</summary>
        float W2SlackSubsteps(float dt, float omega0)
        {
            int n = W2NSubTest > 0 ? W2NSubTest : W2_NSUB; float h = dt / n, L = Radius;
            // Slack depth is the state (w2R is kept = L_eff - depth): the stretch term of L_eff is body / ski reach, not rope, so a change in
            // Stretch moves the skier with it and never shows up as a rope closing speed.
            float r = Math.Max(0.5f, L - w2Depth0), th = theta, st = (float)Math.Sin(th), ct = (float)Math.Cos(th);
            float px = -r * st, pz = r * ct;                                     // (lateral, behind) from the pylon
            float vx = w2Vr * -st + omega0 * r * -ct, vz = w2Vr * ct + omega0 * r * -st;
            float at = (omega - omega0) / Math.Max(1e-6f, dt), ain = W2Ain(), vclose = 0f; bool touched = false;
            for (int k = 0; k < n; k++)
            {
                float rr = (float)Math.Sqrt(px * px + pz * pz), nx = px / rr, nz = pz / rr, tx = -nz, tz = nx;   // t = d/dtheta direction
                float ax = at * rr * tx - ain * nx, az = at * rr * tz - ain * nz + W2DragMs2;   // + drag: falls back from the boat (+behind)
                vx += ax * h; vz += az * h;
                float qx = px, qz = pz; px += vx * h; pz += vz * h;
                float d = (float)Math.Sqrt(px * px + pz * pz);
                if (d > L)
                {   // C = d - L > 0: dlambda = -C / w_s, x += w_s dlambda n (alpha_tilde = 0)
                    float ux = px / d, uz = pz / d, vr0 = vx * ux + vz * uz;
                    px = ux * L; pz = uz * L;
                    vx = (px - qx) / h; vz = (pz - qz) / h;
                    // v_close = outward radial speed arriving at the constraint (alpha = 0: all of it is removed over the contact, no cap)
                    if (vr0 > vclose) vclose = vr0; touched = true;
                }
            }
            r = (float)Math.Sqrt(px * px + pz * pz);
            theta = (float)Math.Atan2(-px, pz);
            { float nx = px / r, nz = pz / r, tx = -nz, tz = nx; w2Vr = vx * nx + vz * nz; omega = (vx * tx + vz * tz) / r; }
            w2R = r; w2Depth = Math.Max(w2Depth, L - r); w2MaxDepth = Math.Max(w2MaxDepth, L - r);
            w2Depth0 = Math.Max(0f, L - r);
            if (touched && w2Depth0 < 1e-3f) { w2Slack = false; w2Vr = 0f; w2Depth0 = 0f; }   // re-tensioned (pull-only line, projected onto L_eff): taut path next step
            return touched ? Math.Max(vclose, 1e-6f) : 0f;
        }

        // ---- r5 pre-gate glide constants (see r5-protour/PROTOUR_SLALOM_STUDY_R5.md)
        public const float GLIDE_MIN_X = 6.5f, GLIDE_INPUT = 0.18f, GLIDE_DRIFT_MS = 0.45f, GLIDE_FEATHER_K = 3.0f, GLIDE_LEAN_K = 9f;
        /// <summary>True while the skier is coasting upright wide on the run-in (read by the rig, spray and HUD).</summary>
        public bool PreGateGlide;
        /// <summary>Autopilot gate phase: -1 ride behind the boat, 0 pull out, 1 coast / glide, 2 turn in for the gates.</summary>
        public int apGatePhase;
        /// <summary>Pull-out width (m) by rope (index = ROPE_LABEL): shorter line = a little narrower.</summary>
        public static readonly float[] AP_PULLOUT_W = { 11.0f, 10.8f, 10.6f, 10.4f, 10.2f, 10.0f, 9.9f, 9.8f, 9.8f };
        /// <summary>Turn-in point (m before the entry gate) by rope at 34 mph; scaled by boat speed.</summary>
        public static readonly float[] AP_TURNIN_M = { 12f, 12f, 12f, 12f, 12f, 12f, 12f, 12f, 12f };
        /// <summary>209 autopilot gate shot: turn in when the predicted gate-line crossing is this far (m) toward ball 1 (gate ball at 1.25 m).</summary>
        public const float AP_GATE_X = 0.85f, AP_GATE_LOOK_M = 45f;
        /// <summary>209: HUD CUT NOW call from the gate look-ahead (text only). Headless pass-rate harnesses switch it off for speed.</summary>
        public static bool GateCue = true;
        [NonSerialized] int cueTick; [NonSerialized] bool cueCut;
        /// <summary>209 autopilot exit: gain and look-ahead (s) of the damped aim at the middle of the exit gate.</summary>
        public const float AP_EXIT_K = 0.4f, AP_EXIT_LOOK_S = 0.4f;
        /// <summary>209: x where the skier would cross the entry gate line if he cut now toward 'dir' (+1 = right): law = the autopilot
        /// turn-in (dir &gt; 0 aims 9.45 m right) or, with binary true, a full binary cut (what a touch player does). Private copy, no side effects.
        /// NaN if the line is not reached within 6 s.</summary>
        public float PredictGateX(int dir, bool binary = false)
        {
            if (apShadow) return float.NaN;
            var c = (SkierSim)MemberwiseClone(); c.apShadow = true; c.scoring = false; c.PreGateGlide = false;
            float dt = apDt > 0f ? apDt : 1f / 60f, vb = apBoatV > 0f ? apBoatV : boatSpeedMs;
            float zb = z - Behind, xo = Math.Abs(x - Lateral) < 2f ? x - Lateral : 0f, tgt = 13.5f * 0.7f * dir;
            float pz = z, px = x; int n = (int)(6f / dt);
            for (int k = 0; k < n; k++)
            {
                float st = binary ? -dir : Clamp(-0.3f * (tgt - (c.Lateral + c.LateralVel * 0.3f)), -1f, 1f);
                c.Step(dt, st, 1f); if (c.fallen) return float.NaN;
                zb -= vb * dt; float zc = zb + c.Behind, xc = c.Lateral + xo;
                if (zc <= GATE_Z) { float t = (pz - GATE_Z) / Math.Max(1e-6f, pz - zc); return px + (xc - px) * t; }
                pz = zc; px = xc;
            }
            return float.NaN;
        }
        /// <summary>Seconds of pull-out + upright glide before the turn-in (pull-out ~1.4 s, glide ~2.5 s).</summary>
        public const float AP_SETUP_S = 3.9f;
        public float boatSpeedMs = 15.2f;
        public float TurnInM => AP_TURNIN_M[RwI] * (boatSpeedMs / 15.2f);

        public float theta = 0.3f, omega = 0f, lean = 0f, prevTheta;
        public float ropeM = 18.25f;
        public int ropeIndex = 0;

        // pass state
        public bool scoring;
        public bool gatesCleared, entryMissed, awaitingExit, fallen, passDone;
        public int nextBuoy;
        public float passBuoys, pendingHalf;
        public int roundedBalls;   // balls rounded this pass (each worth 0.5 on the round + 0.5 on the cross / exit gate for ball 6)
        /// <summary>The one pass result: written once by Finish() when a pass ends, read by the banner, the results screen and progression.</summary>
        public struct PassResult { public float buoys; public int rope, rounded, id; public bool clean, exitGate; public string why; }
        public PassResult last;
        public PassResult Finish(bool clean)
        {
            float buoys = entryMissed ? 0f : Math.Min(6f, passBuoys);
            last = new PassResult { buoys = buoys, rope = ropeIndex, rounded = entryMissed ? 0 : roundedBalls,
                clean = !entryMissed && clean && buoys >= 5.99f,
                exitGate = !entryMissed && clean, why = message, id = last.id + 1 };
            return last;
        }
        public static string Fmt(float b) { int w = (int)Math.Floor(b + 1e-3f); return (b - w >= 0.49f ? $"{w}.5" : w.ToString()); }
        public string Breakdown(PassResult r) => r.clean ? "6 buoys + exit gate" : $"{Fmt(r.buoys)} buoys · {r.why}";
        public string message = "";
        public float x, z, prevZ; // skier position in TS frame (only meaningful while scoring)

        public static float BuoyX(int i) => i % 2 == 0 ? BUOY_OFFSET : -BUOY_OFFSET;
        public static float BuoyZ(int i) => -(FIRST_BUOY + i * BUOY_SPACING);

        static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
        static int Sign(float v) => v > 0 ? 1 : (v < 0 ? -1 : 0);

        public float RopeHoriz => (float)Math.Sqrt(Math.Max(4f, ropeM * ropeM - (PYLON_Y - HANDLE_Y) * (PYLON_Y - HANDLE_Y)));
        public float Radius => RopeHoriz + ARM_REACH + Stretch;
        /// <summary>b9 (Scott Oct 23): the body / ski stretch at the ball. Leaning out with the outside hand released, the skier gets
        /// long and low and the ski carves out past the handle by up to STRETCH_M. It moves the skier's real path (skierPos), so the
        /// buoy judge sees it; there is no scoring tolerance. The rig reads Stretch01 for the reach pose.</summary>
        public const float STRETCH_M = 1.0f;
        public float Stretch => (ropeIndex > 0 ? RW_STRETCH_M[RwI] : STRETCH_M) * Stretch01;
        public float Stretch01 => stretchS;
        /// <summary>reach v2: the stretch eases in / out at STRETCH_RATE per second (it used to snap off in ~3 frames when the lean
        /// flipped for the cut, a 1 m radius step = a ~60 deg heading jump at 41 off).</summary>
        public const float STRETCH_RATE = 2f; public float stretchS;
        float StretchTarget => Math.Abs(theta) > 0.6f && Sign(lean) == Sign(theta) ? Clamp((Math.Abs(theta) - 0.6f) / 0.6f, 0f, 1f) * Clamp(Math.Abs(lean), 0f, 1f) : 0f;
        /// <summary>Skier lateral offset in the boat frame (+ = right).</summary>
        public float Lateral => -(w2Slack ? Radius - w2Depth0 : Radius) * (float)Math.Sin(theta);   // W2: inside the circle while slack (w2Slack is never set with W2 OFF)
        public float LateralVel => w2Slack ? -w2Vr * (float)Math.Sin(theta) - (Radius - w2Depth0) * omega * (float)Math.Cos(theta) : -Radius * omega * (float)Math.Cos(theta);
        public float Behind => (w2Slack ? Radius - w2Depth0 : Radius) * (float)Math.Cos(theta);
        /// <summary>Pass 18 audio: wake crossings so far and abs(omega)/maxOmega at the last one.</summary>
        public int wakeCrossings; public float crossOmega01;

        public void BeginPass()
        {
            scoring = true; gatesCleared = false; entryMissed = false; awaitingExit = false; passDone = false; rwLoad = 0f; rwSlack = 0f;
            W2Reset(); w2LastClose = w2MaxClose = w2MaxDepth = 0f; w2Episodes = w2Snaps = w2EpSteps = w2MaxEpSteps = 0;   // W2 (all zero already with W2 OFF)
            nextBuoy = 0; passBuoys = 0; pendingHalf = 0; roundedBalls = 0; apGatePhase = -1; PreGateGlide = false; z = prevZ = 1e4f; message = "THROUGH THE GATES"; entryX = exitX = float.NaN;
        }

        /// <summary>One fixed step of the pendulum (sim.ts fixed()). steer: +1 = left. power scales lean torque.</summary>
        /// <param name="dpsiRate">W2 only: boat heading rate (rad/s) for the slack tension proxy. Ignored with W2 OFF.</param>
        public void Step(float dt, float steer, float power = 1f, float dpsiRate = 0f)
        {
            if (fallen) return;
            float w2Om0 = omega;   // W2: omega before this step's update (slack branch tangential ski force); unused with W2 OFF
            apDt = dt;   // AP-RETUNE: remembered for the autopilot's look-ahead only (no effect on the step)
            prevTheta = theta;
            float leanEv0 = lean;   // SkiViewEvents (observe-only): lean before this step, for the Cut edge-change event
            // r5 pre-gate glide (Scott Nov 6: "they just coast until they have to pull for the gates"). Wide on the run-in with the
            // lean released, a pro stands tall on a flat, slightly feathered ski: hydrodynamic side force balances the small inward
            // rope component, so the skier holds width with only a slow inward drift instead of having to keep leaning.
            PreGateGlide = scoring && !gatesCleared && z > GATE_Z && Math.Abs(Lateral) >= GLIDE_MIN_X && Math.Abs(steer) < GLIDE_INPUT;
            float k = PreGateGlide ? GLIDE_LEAN_K : (steer == 0 ? 4.2f : 22f);
            lean += (steer - lean) * (1f - (float)Math.Exp(-k * dt));
            // r5 Pro Tour: post-2nd-wake edge change into outbound glide (Nate Smith / Neilly Ross / Charlie Ross)
            const float EDGE_CHANGE_X = 1.25f, OUTBOUND_LEAN_CAP = 0.55f, EDGE_CHANGE_K = 14f;
            bool pastWakes = Math.Abs(Lateral) > EDGE_CHANGE_X && Sign(omega) == Sign(theta);
            if (scoring && gatesCleared && pastWakes && Sign(lean) != Sign(theta))
                lean += (Clamp(steer, -OUTBOUND_LEAN_CAP, OUTBOUND_LEAN_CAP) - lean) * (1f - (float)Math.Exp(-EDGE_CHANGE_K * dt));
            if (!apShadow && Sign(leanEv0) != 0 && Sign(lean) == -Sign(leanEv0))   // SkiViewEvents: edge change = lean sign flip (observe-only)
                SkiViewEvents.Emit(SkiViewEventKind.Cut, SkiViewEventSrc.Sim, SkiViewEvents.SideFromSimLean(lean), Sign(lean) != Sign(theta) ? 1 : -1, ropeIndex, -1, Math.Abs(lean));
            float L = ropeM;
            float ease = RopePhysicsMul();   // b10.21: table — ease mid-line, tax 35+
            float torque = lean * leanPower * cut * power * ease / Math.Max(8f, L);
            bool cuttingIn = Math.Abs(theta) > 0.22f && Sign(lean) != 0 && Sign(lean) != Sign(theta);
            bool goingOut = Math.Abs(theta) > 0.15f && Sign(lean) == Sign(theta) && lean != 0;
            if (cuttingIn) torque *= 1.55f;
            if (goingOut) torque *= 1.22f;
            if (Math.Abs(theta) < 0.18f && Math.Abs(omega) > 0.6f) torque *= 1.12f;
            if (ropeIndex > 0 && Math.Abs(theta) > RwTh0 && Sign(torque) == Sign(theta)) torque = 0f;   // b10.48 no outward drive past theta0
            float drag = 1.02f + Math.Abs(lean) * 0.22f;
            omega += (torque - drag * omega) * dt;
            float maxO = maxOmega * hold * (1f + (ease - 1f) * 0.5f);
            omega = Clamp(omega, -maxO, maxO);
            if (ropeIndex > 0) { float ex = Math.Abs(theta) - RwTh0; if (ex > 0f) omega -= Sign(theta) * RW_RESTORE[RwI] * ex * dt; }   // b10.48 line-tension restoring pull
            if (PreGateGlide)
            {
                float c = Math.Max(0.2f, (float)Math.Cos(theta));
                float glideOmega = -Sign(theta) * GLIDE_DRIFT_MS / (Radius * c);   // slow inward drift (|x| shrinks by GLIDE_DRIFT_MS)
                omega += (glideOmega - omega) * (1f - (float)Math.Exp(-GLIDE_FEATHER_K * dt));
            }
            float w2Close = 0f;
            if (w2Slack) w2Close = W2SlackSubsteps(dt, w2Om0);   // W2 slack branch (never entered with W2 OFF)
            else theta += omega * dt;
            if (Math.Abs(theta) > 1.62f && omega * theta > 0f) omega = 0f;   // reach v2: pinned at full width the swing stops (outward omega kept running = no reach at the ball, late cut)
            theta = Clamp(theta, -1.62f, 1.62f);
            { float st = StretchTarget, d = STRETCH_RATE * dt; stretchS += Clamp(st - stretchS, -d, d); }
            if (prevTheta * theta < 0) { omega *= 1.06f; wakeCrossings++; crossOmega01 = Math.Abs(omega) / Math.Max(0.01f, maxOmega); } // wake crossing pop (pass 18: counted for the EdgeChange sound)
            if (!apShadow && prevTheta * theta < 0) SkiViewEvents.Emit(SkiViewEventKind.WakePop, SkiViewEventSrc.Sim, SkiViewEvents.SideFromSimLean(lean), 0, ropeIndex, -1, crossOmega01);   // SkiViewEvents (observe-only)
            if (scoring && ropeIndex >= 5)   // 38-43 only: long-line (15-35) must not "catch an edge" on a normal turn
            {
                bool blow = Math.Abs(omega) > maxO * (0.96f + edge * 0.04f) && Math.Abs(lean) > 0.92f && Math.Abs(theta) > 1.48f;
                if (blow) Fall("Caught an edge");
            }
            if (W2On && !fallen) W2Post(dt, dpsiRate, w2Close);
        }

        /// <summary>W2 end of Step: snap response on re-tension, then the slack probe on the taut path.</summary>
        void W2Post(float dt, float dpsiRate, float vclose)
        {
            if (w2SinceBall < (1 << 20)) w2SinceBall++;
            if (w2SinceApex < (1 << 20)) w2SinceApex++;
            { float ot = omega * theta; if (w2PrevOT > 0f && ot <= 0f && Math.Abs(theta) > 1.0f) w2SinceApex = 0; w2PrevOT = ot; }
            if (w2Slack || vclose > 0f) { w2EpSteps++; if (w2EpSteps > w2MaxEpSteps) w2MaxEpSteps = w2EpSteps; }
            if (vclose > 0f)
            {
                bool real = w2Depth > W2SlackOn; w2LastDepth = w2Depth; w2Depth = 0f;
                if (real)
                {
                    w2LastClose = vclose; w2MaxClose = Math.Max(w2MaxClose, vclose); w2LastDurS = w2EpSteps * dt; w2Snaps++;
                    if (W2SnapPop) lean += -Sign(theta) * Math.Min(W2_SNAP_LEAN_MAX, W2_SNAP_LEAN_GAIN * vclose);   // toward the boat: harder only
                    if (W2SnapFall && scoring && W2SnapMs > 0f && vclose > W2SnapMs) { Fall("Slack line · knocked off"); return; }
                }
            }
            // ProbeSlack (taut path): tension proxy T = L_eff (omega - dpsi/dt)^2 + a_boat cos(theta) - a_in(lean) <= 0 in the apex region.
            // a_boat = the drag-equivalent W2_DRAG_MS2 (constant boat speed on the course). Window: ball + W2OnsetMinS .. + W2OnsetWinS.
            // Angle gate: uniform W2OnsetTh if set, otherwise the legacy RwTh0 − dth (the 38 RW_THETA0=1.30 path Blake flagged).
            if (!w2Slack && vclose == 0f && scoring && gatesCleared)
            {
                float tBall = (W2OnsetAnchor > 0.5f ? w2SinceApex : w2SinceBall) * dt;
                if (tBall >= W2OnsetMinS && tBall <= W2OnsetWinS && omega * theta <= W2OnsetApex)
                {
                    float thGate = W2OnsetTh > 0f ? W2OnsetTh - (W2OnsetDth - W2_ONSET_DTH) : RwTh0 - W2OnsetDth;
                    if (Math.Abs(theta) > thGate)
                    {
                        float rel = omega - dpsiRate, T = W2RadiusTerm * Radius * rel * rel + W2DragMs2 * (float)Math.Cos(theta) - W2Ain() + W2_PROXY_ADD[RwI];
                        if (T <= W2OnsetTm) { w2Slack = true; w2R = Radius; w2Vr = 0f; w2Depth = 0f; w2Depth0 = 0f; w2Episodes++; w2EpSteps = 0; w2LastOnsetS = w2SinceBall * dt; w2LastOnsetApexS = w2SinceApex * dt; w2LastDurS = 0f; }
                    }
                }
            }
        }

        float Width() => Math.Abs(x) + Math.Abs(lean) * REACH * reach;

        /// <summary>sim.ts checkCourse(). Call after Step with the skier's TS-frame position.</summary>
        public void CheckCourse(float sx, float sz)
        {
            float px = x; prevZ = z; x = sx; z = sz;
            if (!scoring || fallen || passDone) return;
            // entry gates: a timing cue on the run-in, then judged where the path crosses the gate line (interpolated between steps)
            if (!gatesCleared)
            {
                // 209: the CUT NOW call is timed by a look-ahead of a full binary cut from where the skier is (judged on the gate line),
                // shown once cutting now would cross the line inside the gate ball (≤ 1.0 m toward the far side). Wide on one side only.
                // HUD text only (never scoring); refreshed every 3rd step. Headless harnesses may switch it off with GateCue = false.
                bool cutNow = false;
                if (GateCue && z > GATE_Z && z <= GATE_Z + AP_GATE_LOOK_M && Math.Abs(x) > 2f && !apShadow)
                {
                    if (cueTick++ % 3 == 0) { int cd = x > 0f ? -1 : 1; float gx = PredictGateX(cd, true) * cd; cueCut = !float.IsNaN(gx) && gx <= 1.0f; }
                    cutNow = cueCut;
                }
                else cueCut = false;
                if (z > GATE_Z) message = cutNow || (Math.Abs(x) <= 2f && z <= GATE_CUE_M) ? "CUT NOW ▸ THROUGH THE GATES"
                    : z <= GATE_Z + TurnInM + 4f ? $"TURN IN FOR THE GATES · {z:0} m"
                    : PreGateGlide ? $"COAST · GLIDE TALL · GATES IN {z:0} m"
                    : Math.Abs(x) < GLIDE_MIN_X ? $"PULL OUT · THEN LET OFF · GATES IN {z:0} m"
                    : $"LET OFF AND COAST · GATES IN {z:0} m";
                // 209 (Scott Nov 11: "you can still miss the gates on entry and exit and it still lets you continue and score 6").
                // IWWF 8.08(b) / AWSA 10.08B: a miss when the ski centreline passes outside the centre of the gate buoy. Judged AT the
                // gate line (G1-G2, the buoys ±1.25 m off the centreline), where the skier's path crosses it this step. The old ±4 m
                // window credited any path that touched the centreline within 4 m of the line, i.e. up to ~5.5 m wide on an angled shot.
                if (prevZ > GATE_Z && z <= GATE_Z && prevZ < 1e3f)
                {
                    entryX = XAtLine(px, prevZ, x, z, GATE_Z);
                    bool ok = SkiView.Logic.EntryGateRules.Made(Math.Abs(entryX));
                    GateLog?.Invoke($"entry gate: skier x {entryX:0.00} m at the gate line (gate buoys ±{GATE_BALL:0.00}) -> {(ok ? "THROUGH" : "MISSED")}");
                    if (ok) { gatesCleared = true; entryMissed = false; message = "BUOY 1 · RIGHT"; }
                    else
                    {
                        // IWWF 8.10 / AWSA 10.01A + 10.13A1: missing the entry gate ends the pass with no score.
                        entryMissed = true; gatesCleared = false;
                        passBuoys = 0f; pendingHalf = 0f; roundedBalls = 0;
                        message = entryX >= 0f ? "Missed entry gate (right)" : "Missed entry gate (left)";
                        scoring = false;
                        if (missGatesEnds) { Fall(message); return; }
                        passDone = true;
                        return;
                    }
                }
            }
            if (gatesCleared && nextBuoy < 6)
            {
                int i = nextBuoy; float bz = BuoyZ(i), bx = BuoyX(i);
                float dist = (float)Math.Sqrt((x - bx) * (x - bx) + (z - bz) * (z - bz));
                int side = Sign(bx);
                float need = BuoyClearNeed();   // b10.21: stepped grace; 38+ full 11.5 m
                bool outsideNow = x * side >= need;
                if (dist < 0.28f && !outsideNow) { Fall($"Hit buoy {i + 1}"); return; }
                if (prevZ >= bz && z < bz)
                {
                    // b9 / b10.21: credit when path is outside the ball. Grace from ROPE_BUOY_GRACE_M; 38+ cliff = full offset.
                    bool outside = x * side >= need;
                    lastBallX = x * side;
                    GateLog?.Invoke($"buoy {i + 1}: ball x {bx:0.0} z {bz:0}, skier x {x:0.00} -> {(outside ? "ROUNDED" : "MISSED")}, balls {passBuoys + (outside ? 0.5f : 0f):0.0}");
                    if (outside)
                    {
                        passBuoys += 0.5f; pendingHalf = side; nextBuoy = i + 1; roundedBalls++;
                        if (!apShadow) SkiViewEvents.Emit(SkiViewEventKind.BallPass, SkiViewEventSrc.Sim, side, 0, ropeIndex, i, lastBallX);   // SkiViewEvents (observe-only); Side = ball side
                        w2SinceBall = 0;   // W2 slack-onset window clock (read only by the W2 probe)
                        if (ropeIndex > 0) rwLoad += RW_LOAD[RwI] * (1f + 2f * Clamp((need + 1f - x * side) / 1f, 0f, 1f));   // b10.48 slack / turn-carry
                        // Slack / "caught an edge (slack line)":
                        // 15-28: RW_TOL is 0, so this never fires (missed buoys remain the fail).
                        // 32: RW_TOL is 0 too (ball-1 fix: a clean ball 1 off the gate cut went down at 0.6 m/s).
                        // 35: a single clearly mistimed ball only ((|vx|/TOL)^2 >= 1). No accumulation of normal turns.
                        // 38-43: aggressive accumulate-over-the-pass rule, unchanged (Scott: explicit shortline filter).
                        if (ropeIndex > 0 && RwTol > 0f) {
                            float e = LateralVel / RwTol; float add = e * e;
                            if (ropeIndex >= 5) { rwSlack += add; if (rwSlack > 1f) { Fall("Caught an edge (slack line)"); return; } }
                            else if (add >= 1f) { rwSlack += add; Fall("Caught an edge (slack line)"); return; }
                        }
                        if (nextBuoy >= 6) { awaitingExit = true; message = "EXIT GATES"; }
                        else message = nextBuoy % 2 == 0 ? $"BUOY {nextBuoy + 1} · RIGHT" : $"BUOY {nextBuoy + 1} · LEFT";
                    }
                    else { Fall($"Missed buoy {i + 1}"); return; }
                }
            }
            if (pendingHalf != 0 && x * pendingHalf < 0)   // IWWF 8.09: the second half of a buoy is earned on the cut back across the course (for ball 6, before the exit gate)
            {
                // W2 tight line (IWWF 8.09c / AWSA 10.12C; Karthik ruling Nov 27): balls 1-5 need a tight line under the power of the boat at
                // this crossing. Slack = no half and scoring ends here. Ball 6 (nextBuoy == 6) is exempt: slack is allowed at the exit gate (8.09d).
                if (W2TightLine && nextBuoy <= 5 && W2SlackLine) { pendingHalf = 0; Fall($"Slack line · scoring ends at ball {nextBuoy}"); return; }
                passBuoys += 0.5f; pendingHalf = 0;
            }
            // exit gate: judged at the exit gate line like the entry (IWWF 8.08(b)). Through = ball 6 full point and the pass is complete.
            // IWWF 8.09(d): outside the right-hand side (the skier crossed back toward ball 5's side) = 6 buoys, no continuation;
            // outside the left side (never crossed the boat guide line from ball 6) = 5.5. AWSA 10.01A: a missed gate is not a
            // complete pass, so the rope is not shortened and the run ends.
            if (awaitingExit && prevZ > EXIT_Z && z <= EXIT_Z)
            {
                exitX = XAtLine(px, prevZ, x, z, EXIT_Z);
                bool ok = SkiView.Logic.EntryGateRules.Made(Math.Abs(exitX));
                if (ok && pendingHalf != 0) { passBuoys += 0.5f; pendingHalf = 0; }
                GateLog?.Invoke($"exit gate: skier x {exitX:0.00} m at the exit line (gate buoys ±{GATE_BALL:0.00}) -> {(ok ? "THROUGH" : "MISSED")}, balls {passBuoys:0.0}");
                if (ok)
                {
                    awaitingExit = false; passDone = true; scoring = false;
                    message = "FULL PASS!";
                }
                else
                {
                    awaitingExit = false;
                    if (exitX > 0f && pendingHalf != 0) { passBuoys += 0.5f; pendingHalf = 0; }   // crossed back: 6
                    if (exitX < 0f) pendingHalf = 0;                                               // left side: 5.5
                    Fall(exitX > 0f ? "Missed exit gate (right)" : "Missed exit gate (left)");
                }
            }
        }

        // gate judging (209): the gate balls sit ±1.25 m off the centreline (IWWF 8.16 / 25.02 dim E 1.250 m, AWSA appendix E 1.25 m).
        // The skier must cross the gate line itself inside the centre of a gate ball. No along-course window, no angled bonus.
        public const float GATE_BALL = 1.25f, GATE_ENTRY_HALF = GATE_BALL, GATE_EXIT_HALF = GATE_BALL, GATE_CUE_M = 14f;
        public float lastBallX;
        /// <summary>Skier x where the path crossed the entry / exit gate line this pass (NaN until judged).</summary>
        public float entryX = float.NaN, exitX = float.NaN;
        /// <summary>x where the segment (x0,z0)-(x1,z1) crosses z = zl (z0 &gt; zl &gt;= z1).</summary>
        static float XAtLine(float x0, float z0, float x1, float z1, float zl) { float dz = z0 - z1; if (dz < 1e-6f) return x1; float t = (z0 - zl) / dz; return x0 + (x1 - x0) * t; }
        public static Action<string> GateLog;
        public float testExitX = float.NaN;
        public void Fall(string why)
        {
            if (fallen) return;
            fallen = true; scoring = false; message = why;
            if (!apShadow) SkiViewEvents.Emit(SkiViewEventKind.Fall, SkiViewEventSrc.Sim, SkiViewEvents.SideFromSimLean(lean), 0, ropeIndex, -1, 0f);   // SkiViewEvents (observe-only), once per fall (every Fall() caller incl. the W2 snap / tight-line paths)
#if UNITY_5_3_OR_NEWER
            if (!apShadow) UnityEngine.Debug.LogWarning($"[SkiView] fall: {why} · rope {ROPE_LABEL[RwI]} ({ropeM:0.00} m) · speed {apVb * 2.23694f:0.0} mph (path {boatSpeedMs * 2.23694f:0.0}) · next buoy {nextBuoy + 1} · balls {passBuoys:0.0} · latVel {LateralVel:0.000} m/s · rwSlack {rwSlack:0.000} (tol {RwTol:0.000}) · theta {theta:0.000} · lean {lean:0.00} · x {x:0.00} z {z:0.00}");
#endif
            if (!apShadow) FallLog?.Invoke(why);   // AP-RETUNE: the autopilot's look-ahead copies never report
        }
        /// <summary>AP-RETUNE: optional fall hook (tests / headless harness). The Unity console line above is always written.</summary>
        public static Action<string> FallLog;

        public void Recover()
        {
            fallen = false; PreGateGlide = false; theta = 0.05f; omega = 0; lean = 0; stretchS = 0f; rwLoad = 0f; rwSlack = 0f; W2Reset();
        }

        /// <summary>Autopilot tuned in Tools/ai_tune.py (clears 6 balls + exit at 15–32 off, 34 mph).
        /// Returns steer (+1 = left).</summary>
        public float AutoSteer(bool inPass)
        {
            { float zb = z - Behind; if (!float.IsNaN(apZb) && scoring && apDt > 0f) { float v = (apZb - zb) / apDt; apVb = apVbN == 0 ? v : apVb + (v - apVb) * (1f - (float)Math.Exp(-apDt / AP_VB_TAU)); apVbN++; } else apVbN = 0; apZb = scoring && z < 1e3f ? zb : float.NaN; }   // AP-RETUNE: smoothed boat speed along the course, for the look-ahead
            // b9 retune (Tools/ai_tune_b9.py) for the strict ball judge: a gate shot (swing out on the ball-2 side, cut 10 m before
            // the gate line so the skier crosses the gate centre on an angle toward ball 1), then aim 13.5 m out at each ball.
            // Clears 15 .. 41 off at 34 mph; at 41 off the skier passes ~0.18 m outside the balls (game theta limit 1.62 in the course, reach v2).
            float target = 0f;
            if (inPass && !gatesCleared && scoring)
            {
                // r5 three-phase pro gate: pull out wide, release and coast upright, then turn in and pull for the gates.
                int side = -Sign(BuoyX(0));   // pull-out side: opposite ball 1
                float w = AP_PULLOUT_W[RwI];
                // 209: the gate is judged on the gate line (IWWF 8.08(b)), so the turn-in is timed by a look-ahead of the turn-in itself:
                // turn in once the predicted crossing of the gate line is AP_GATE_X metres toward ball 1 (inside the ±1.25 m gate ball).
                // The old fixed 12 m turn-in crossed the line 1.5-7 m wide on the ball-1 side and only counted through the ±4 m window.
                if (apGatePhase < 2 && !apShadow && z <= GATE_Z + AP_GATE_LOOK_M && Lateral * side > 2f)
                { float gx = PredictGateX(-side) * -side; if (!float.IsNaN(gx) && gx <= AP_GATE_X) apGatePhase = 2; }
                if (z <= GATE_Z + 1f) apGatePhase = 2;
                else if (apGatePhase < 0 && z <= GATE_Z + TurnInM + boatSpeedMs * AP_SETUP_S) apGatePhase = 0;
                else if (apGatePhase == 0 && Lateral * side >= w - 0.6f) apGatePhase = 1;
                if (apGatePhase < 0) return Clamp(0.3f * (Lateral + LateralVel * 0.3f), -1f, 1f);   // ride straight behind the boat
                if (apGatePhase == 0) return side > 0 ? -1f : 1f;   // steer +1 = left; full pull-out toward side
                if (apGatePhase == 1) return 0f;                     // hands off: tall upright glide
                target = 13.5f * 0.7f * Sign(BuoyX(0));
                if (ropeIndex > 0 && RW_AP_PRED[RwI] > 0f && apEnabled && !apShadow) ApPredict();   // AP-RETUNE v2: warm up the ball-1 plan during the turn-in (result unused; the gate shot steers)
            }
            int apB = inPass && gatesCleared && nextBuoy > 0 && nextBuoy <= 6 && z > BuoyZ(nextBuoy - 1) - AP_APEX_LAG_M[RwI] ? nextBuoy - 1 : -1;
            if (inPass && gatesCleared && (apB >= 0 || nextBuoy < 6)) target = BuoyX(apB >= 0 ? apB : nextBuoy) / BUOY_OFFSET * 13.5f;
            if (inPass && awaitingExit && !float.IsNaN(testExitX)) target = testExitX;   // capture/test: deliberately wide exit
            // 209: after ball 6 the autopilot steers for the middle of the exit gate (judged on the line, ±1.25 m): damped aim at x = 0.
            if (inPass && awaitingExit && float.IsNaN(testExitX) && (nextBuoy >= 6) && z < BuoyZ(5) - AP_APEX_LAG_M[RwI])
                return Clamp(-AP_EXIT_K * (0f - (Lateral + LateralVel * AP_EXIT_LOOK_S)), -1f, 1f);
            float xp = Lateral + LateralVel * 0.3f;
            if (ropeIndex > 0 && RW_AP_PRED[RwI] > 0f && inPass && gatesCleared && nextBuoy < 6 && !awaitingExit && !apShadow) { if (apEnabled) return ApPredict(); apSeg = -1; return 0f; }   // AP-RETUNE (human steering: skip the look-ahead, result unused)
            if (ropeIndex > 0 && inPass && gatesCleared && (apB >= 0 || (nextBuoy < 6 && !awaitingExit))) { int nb = apB >= 0 ? apB : (nextBuoy < 5 && z < BuoyZ(nextBuoy) + RW_AP_LEAD[RwI] ? nextBuoy + 1 : nextBuoy); return Clamp(-RW_AP_K[RwI] * (BuoyX(nb) / BUOY_OFFSET * RW_AP_W[RwI] - xp), -1f, 1f); }   // b10.48 shortline autopilot
            float xp0 = ropeIndex == 0 && inPass && gatesCleared && (apB >= 0 || nextBuoy < 6) ? Lateral + LateralVel * AP_LOOK0_S : xp;
            return Clamp(-0.3f * (target - xp0), -1f, 1f);
        }

        // ---- AP-RETUNE (Nov 10; v2 bounded planner) predictive apex-timing autopilot. Private state; never read by Step / CheckCourse.
        /// <summary>Set by the game each step: true when AutoSteer's result will actually steer (autopilot on, or outside a pass).</summary>
        [NonSerialized] public bool apEnabled = true;
        /// <summary>AP-RETUNE v2: set by the game each step, the boat's speed over the water (m/s). The look-ahead times the balls off it;
        /// 0 = not given, the look-ahead then uses its own estimate from the judged positions (lags ~1 s, ~3% slow at the gates at 36 mph).</summary>
        [NonSerialized] public float apBoatV;
        [NonSerialized] bool apShadow; [NonSerialized] float apDt = 1f / 60f, apZb = float.NaN, apVb = 15.2f, apM = 1f, apF = float.NaN, apStM, apStF; [NonSerialized] int apSeg = -1, apVbN, apProbe, apSteps;
        [NonSerialized] float[] apRing;
        const int AP_GRID = 25, AP_NF = 5;
        const float AP_HORIZON_S = 4f, AP_VB_TAU = 1.0f, AP_STM0 = 0.25f, AP_STM_MIN = 1f / 64f, AP_STF0 = 0.04f, AP_STF_MIN = 0.005f;
        /// <summary>v2 hard cap on look-ahead Step() calls per AutoSteer call. Once reached, no further candidate plans are scored
        /// this call (the current plan is always scored). Counted in steps, not time, so the result never depends on frame timing.</summary>
        public const int AP_MAX_STEPS = 6000;
        /// <summary>v2, per rope: half-width (rad) of the full-out threshold searched around RW_AP_FULL_TH (0 = fixed at RW_AP_FULL_TH).</summary>
        public static readonly float[] AP_FSPAN = { 0f, 0f, 0f, 0f, 0f, 0f, 0.05f, 0f, 0.05f };
        /// <summary>v2, per rope: points of the fixed global plan lattice (AP_GRID lean levels x AP_NF thresholds) scored per call, in a
        /// fixed rotating order, on top of the current plan and its pattern-search neighbours.</summary>
        public static readonly int[] AP_PROBES = { 0, 0, 0, 0, 0, 4, 4, 4, 48 };
        /// <summary>Lean toward the side of ball j: m (-1 ... 1) until the rope angle on that side passes f (rad), then fully out.</summary>
        float ApLaw(float m, float f, int j) { float s = Sign(BuoyX(j)); float phi = -s * theta; return -s * (phi >= f ? 1f : m); }
        /// <summary>Roll a private copy forward with plan (m, f) until it crosses ball j. Cost = (vx / RW_TOL)^2 at the ball, plus
        /// RW_AP_ROBUST_W x the worst value within AP_ROBUST_N frames either side, plus a large penalty if the ball is not cleared.
        /// Scored as the worst of the rope angle as is and nudged +/- RW_AP_PERT.</summary>
        float ApCost(float m, float f, int j) { float d = RW_AP_PERT[RwI], c = ApRoll(m, f, j, 0f); if (d > 0f) { c = Math.Max(c, ApRoll(m, f, j, d)); c = Math.Max(c, ApRoll(m, f, j, -d)); } return c; }
        float ApRoll(float m, float f, int j, float dTh)
        {
            var c = (SkierSim)MemberwiseClone(); c.apShadow = true; c.theta += dTh;
            if (apRing == null) apRing = new float[16];
            int rN = Math.Max(0, Math.Min(15, (int)RW_AP_ROBUST_N[RwI]));
            float zb = z - Behind, xo = Math.Abs(x - Lateral) < 2f ? x - Lateral : 0f, bz = BuoyZ(j), bx = BuoyX(j), side = Sign(bx), need = BuoyClearNeed(), tol = RwTol > 0f ? RwTol : 1f, cm = RW_AP_CLEAR_M[RwI];
            int n = (int)(AP_HORIZON_S / Math.Max(1e-3f, apDt)), hit = -1, rn = 0; float worst = 0f, atBall = 0f;
            float vb = apBoatV > 0f ? apBoatV : apVb;
            bool pre = !gatesCleared; float tgt = 13.5f * 0.7f * Sign(BuoyX(0));   // v2 turn-in: until the gate line the roll flies the gate shot
            for (int k = 0; k < n; k++)
            {
                apSteps++;
                if (pre && zb + c.Behind > GATE_Z) c.Step(apDt, Clamp(-0.3f * (tgt - (c.Lateral + c.LateralVel * 0.3f)), -1f, 1f), 1f);
                else c.Step(apDt, c.ApLaw(m, f, j), 1f);
                if (c.fallen) return 1e6f + k;
                zb -= vb * apDt; float zc = zb + c.Behind;
                float xc = c.Lateral + xo, e = c.LateralVel / tol, e2 = e * e;   // xo: the boat's offset from the course line, as last judged
                if (hit < 0)
                {
                    if ((xc - bx) * (xc - bx) + (zc - bz) * (zc - bz) < 0.09f && xc * side < need) return 1e5f;
                    apRing[rn++ % (rN + 1)] = e2;
                    if (zc < bz)
                    {
                        hit = k; float sh = need - xc * side;
                        atBall = e2 + (sh > -cm ? 100f + 1000f * (sh + cm) : 0f);
                        for (int q = 0; q < Math.Min(rn, rN + 1); q++) worst = Math.Max(worst, apRing[q]);
                    }
                }
                else worst = Math.Max(worst, e2);
                if (hit >= 0 && k - hit >= rN) break;
            }
            if (hit < 0) return 1e4f;
            return atBall + RW_AP_ROBUST_W[RwI] * worst;
        }
        /// <summary>v2 bounded, frame-count-driven plan search (replaces the v1 full 25-level grid every 10 frames). Each call scores the
        /// current plan, its pattern-search neighbours (lean m +/- step, threshold f +/- step) and AP_PROBES[rope] points of a fixed
        /// global lattice taken in a fixed rotating order, keeps the cheapest, and halves the steps when nothing improved. Before the gate
        /// it warms up the ball-1 plan while the gate shot steers. Work per call: at most (5 + AP_PROBES) x 3 rolls and never more than
        /// AP_MAX_STEPS look-ahead steps (plus the one roll in progress). No clocks: same inputs, same output, whatever the frame time.</summary>
        float ApPredict()
        {
            int j = gatesCleared ? nextBuoy : 0; float fth = RW_AP_FULL_TH[RwI], span = AP_FSPAN[RwI];
            int nf = span > 0f ? AP_NF : 1, ng = AP_GRID * nf;
            if (apSeg != j)
            {   // new ball: plans are side-relative, so the last ball's plan is the warm start (a new pass starts from full lean)
                if (apSeg < 0 || j == 0 || float.IsNaN(apF)) { apM = 1f; apF = fth; }
                apStM = AP_STM0; apStF = AP_STF0; apSeg = j;
            }
            apSteps = 0;
            float bm = apM, bf = apF, best = ApCost(bm, bf, j); bool moved = false;
            for (int q = 0; q < 4 && apSteps < AP_MAX_STEPS; q++)
            {
                float m = apM, f = apF;
                if (q == 0) m -= apStM; else if (q == 1) m += apStM;
                else { if (nf == 1) break; f += q == 2 ? -apStF : apStF; }
                if (m < -1f || m > 1f || f < fth - span - 1e-6f || f > fth + span + 1e-6f) continue;
                float c = ApCost(m, f, j); if (c < best) { best = c; bm = m; bf = f; moved = true; }
            }
            for (int p = 0; p < AP_PROBES[RwI] && apSteps < AP_MAX_STEPS; p++)
            {
                int idx = (int)((apProbe++ * 37L) % ng), gi = idx % AP_GRID, fi = idx / AP_GRID;
                float m = -1f + 2f * gi / (AP_GRID - 1), f = nf > 1 ? fth - span + 2f * span * fi / (nf - 1) : fth;
                float c = ApCost(m, f, j); if (c < best) { best = c; bm = m; bf = f; moved = true; }
            }
            if (!moved) { apStM = Math.Max(AP_STM_MIN, apStM * 0.5f); apStF = Math.Max(AP_STF_MIN, apStF * 0.5f); }
            apM = bm; apF = bf;
            return Clamp(ApLaw(bm, bf, j), -1f, 1f);
        }

        public string Score() => Fmt(last.buoys) + " @ " + ROPE_LABEL[last.rope];
    }
}
