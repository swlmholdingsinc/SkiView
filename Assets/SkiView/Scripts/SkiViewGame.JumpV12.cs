using UnityEngine;

namespace SkiView
{
    /// <summary>JUMP-V12 (Diego, Dec 10 2026): Raymond JUMP_POSE_TARGETS v1.2 K-1 take-off knee curve, POSE ONLY.
    /// Gate: Dev-settable flag -jumpV12 1 (or SKIVIEW_JUMPV12=1), default OFF; compiled to a constant false in Release players.
    /// OFF: no new code runs (every hook is `if (JumpV12On)`), so OFF is byte-identical to r12.
    /// ON writes only jumpCrouch (a render input, Jump.cs:1014 -> SkierRig.jumpCrouch). It reads rampS/rampV/jT; it writes no sim,
    /// timing, phase, scoring or RNG state. Independent of w3_jump_pose (that switch also moves the Landing->RideOut time, Jump.cs:797).
    ///   knee(jT_lip) = Kc (jT_lip &lt; t_s); Kc + (171 - Kc) * SS((jT_lip - t_s) / D); 171 until t_s + D; then the r12 flight knee (170).
    ///   Kc per athlete 92-136 (table, all rows = 136 parity pin); t_s -0.20..+0.06 (default 0); D >= 1.5 (171 - Kc) / 940, 0.08-0.15, t_s + D &lt;= 0.18.
    ///   Ramp entry: blend approach knee (140) -> Kc at &lt;= 3.125 deg per sim step (187.5 deg/s); clamp logs one WARN per run.
    ///   Take-off continuity: every commanded step &lt;= 15.67 deg (940 deg/s); clamp logs WARN.
    /// jT_lip on the Ramp is exact: the remaining ramp steps are counted by re-running the Ramp kinematics on local copies.</summary>
    public partial class SkiViewGame
    {
        public const float V12_KE = 171f, V12_KC_MIN = 92f, V12_KC_MAX = 136f, V12_TS_MIN = -0.20f, V12_TS_MAX = 0.06f;
        public const float V12_D_DEF = 0.12f, V12_D_MIN = 0.08f, V12_D_MAX = 0.15f, V12_END_MAX = 0.18f;
        public const float V12_CAP_BLEND = 187.5f / 60f, V12_CAP_TAKEOFF = 940f / 60f;   // 3.125, 15.667 deg per sim step
        /// <summary>Per-athlete Kc (deg). One row per roster slot; every row = 136 (Blake parity pin) until a per-skier ruling.</summary>
        public static readonly float[] V12_KC_BY_ATHLETE = { 136f, 136f, 136f, 136f, 136f, 136f, 136f, 136f };

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        static int v12Read = -1;
        public static bool JumpV12On { get { if (v12Read < 0) { v12Read = (SkiViewArgs.On("jumpv12") || System.Environment.GetEnvironmentVariable("SKIVIEW_JUMPV12") == "1") ? 1 : 0; Debug.Log("[SkiView] jumpV12 " + (v12Read == 1 ? "ON" : "OFF") + " (Dev flag, pose-only K-1 v1.2)"); } return v12Read == 1; } }
#else
        public const bool JumpV12On = false;
#endif
        float v12Knee = 140f, v12Kc = 136f, v12Ts = 0f, v12D = V12_D_DEF, v12JtLip;
        bool v12Blending; int v12Warns;

        void V12Params()
        {
            int a = AthleteIdx;
            float kc = a >= 0 && a < V12_KC_BY_ATHLETE.Length ? V12_KC_BY_ATHLETE[a] : 136f;
            kc = SkiViewArgs.F("jumpv12_kc", kc);
            float ts = SkiViewArgs.F("jumpv12_ts", 0f), d = SkiViewArgs.F("jumpv12_d", V12_D_DEF);
            v12Kc = Mathf.Clamp(kc, V12_KC_MIN, V12_KC_MAX);
            float dMin = Mathf.Max(V12_D_MIN, 1.5f * (V12_KE - v12Kc) / 940f);
            v12D = Mathf.Clamp(d, dMin, V12_D_MAX);
            v12Ts = Mathf.Clamp(ts, V12_TS_MIN, V12_TS_MAX);
            if (v12Ts + v12D > V12_END_MAX) v12Ts = V12_END_MAX - v12D;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[SkiView] jumpV12 params athlete={0} Kc={1:0.00} t_s={2:0.000} D={3:0.000} (Dmin {4:0.000}; asked kc={5} ts={6} d={7})", a, v12Kc, v12Ts, v12D, dMin, kc, ts, d));
        }

        float V12Curve(float jtLip)
        {
            if (jtLip < v12Ts) return v12Kc;
            float u = (jtLip - v12Ts) / v12D;
            if (u >= 1f) return V12_KE;
            return v12Kc + (V12_KE - v12Kc) * Mathf.SmoothStep(0f, 1f, u);
        }

        void V12Step(float want, float cap, string what)
        {
            float d = want - v12Knee;
            if (Mathf.Abs(d) > cap + 1e-4f && v12Warns < 6) { v12Warns++; Debug.LogWarning(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[SkiView] jumpV12 WARN {0} step clamped: want {1:0.000} cap {2:0.000} deg/step jT_lip {3:0.0000}", what, d, cap, v12JtLip)); }
            v12Knee = Mathf.MoveTowards(v12Knee, want, cap);
            jumpCrouch = SkierPoses.CrouchForKnee(v12Knee);
        }

        /// <summary>Ramp hook (after the r12 / W3 ramp pose lines). rampS/rampV are already this step's values. Read-only.</summary>
        void JumpV12Ramp(float g, float sinA, float cosA, float dt)
        {
            if (jT <= dt * 1.5f) { V12Params(); v12Knee = PoseTbl.approachKnee; v12Blending = true; v12Warns = 0; }
            int n = 0;
            if (rampS < rampLenOut)
            {
                float s = rampS, v = rampV;
                while (s < rampLenOut && n < 600) { v -= (g * sinA + MU * g * cosA) * dt; s += v * dt; n++; }
            }
            v12JtLip = -n * dt;
            float want = V12Curve(v12JtLip);
            if (v12Blending)
            {
                V12Step(want, V12_CAP_BLEND, "ramp-entry blend");
                if (Mathf.Abs(v12Knee - want) < 1e-4f) v12Blending = false;
            }
            else V12Step(want, V12_CAP_TAKEOFF, "take-off");
        }

        /// <summary>Flight hook (after the r12 / W3 flight pose lines). After t_s + D the r12 flight knee (FlightPose, 170) returns: the kept 171 -> 170 end step.</summary>
        void JumpV12Flight(float r12FlightKnee)
        {
            v12JtLip = jT;
            float want = jT < v12Ts + v12D ? V12Curve(jT) : r12FlightKnee;
            V12Step(want, V12_CAP_TAKEOFF, "flight");
        }

        /// <summary>Dev-only per-sim-step jump trace (-jumpsimlog file): physics/score state as raw float bits + pose scalars.</summary>
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD"), System.Diagnostics.Conditional("UNITY_EDITOR")]
        void JumpV12Trace()
        {
            string p = SkiViewArgs.Get("jumpsimlog"); if (string.IsNullOrEmpty(p)) return;
            if (v12Tw == null) { v12Tw = new System.IO.StreamWriter(p, false) { AutoFlush = true }; v12Tw.WriteLine("step,jphase,simTime,jT,runT,skierPos,skierVel,jPos,jVel,rampS,rampV,rampLat,rampLatV,jPost,popped,popDv,JumpPopT,skiPitchFly,landPitchWant,flyMaxY,JumpDistance,JumpAirTime,JumpResult,boatS,boatPos,theta,omega|POSE,jumpCrouch,knee_cmd,jT_lip,jumpPitch,jumpHandleIn,jumpVYaw"); }
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            string B(float f) => System.BitConverter.SingleToInt32Bits(f).ToString("X8");
            string V(Vector3 x) => B(x.x) + ":" + B(x.y) + ":" + B(x.z);
            v12Tw.WriteLine(string.Join(",", SkiViewEvents.StepIndex.ToString(ic), jphase.ToString(), B(simTime), B(jT), B(runT), V(skierPos), V(skierVel), V(jPos), V(jVel),
                B(rampS), B(rampV), B(rampLat), B(rampLatV), B(jPost), popped ? "1" : "0", B(popDv), B(JumpPopT), B(skiPitchFly), B(landPitchWant), B(flyMaxY),
                B(JumpDistance), B(JumpAirTime), JumpResult ?? "", B(boatS), V(boatPos), sim != null ? B(sim.theta) : "", sim != null ? B(sim.omega) : "")
                + "|POSE," + jumpCrouch.ToString("0.000000", ic) + "," + (jumpCrouch >= 0f ? (2f * Mathf.Asin(Mathf.Clamp01(jumpCrouch)) * Mathf.Rad2Deg).ToString("0.0000", ic) : "") + "," + v12JtLip.ToString("0.0000", ic)
                + "," + jumpPitch.ToString("0.0000", ic) + "," + jumpHandleIn.ToString("0.0000", ic) + "," + jumpVYaw.ToString("0.0000", ic));
            if ((++v12TwN & 63) == 0) v12Tw.Flush();
        }
        System.IO.StreamWriter v12Tw; int v12TwN;
    }
}
