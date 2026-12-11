// QAFIX-210m4b (Ray / Justin): pass-start diagnostics + OPT-IN pass-start gate. Game code only; SkierSim is untouched (9c3c24ef).
//  * LOG (always, all builds, a few lines per pass): at pass start sim.theta, skier lateral, boat position / heading / heading dot,
//    boat distance to the course line, gate mode and reason; the boat's distance to the course line when it crosses the entry gate;
//    the skier lateral at every ball line (B1 = the "B1 crossing lateral") and each ball-to-ball interval in sim time (fixed 60 Hz).
//  * GATE (SKIVIEW_PASSGATE211=1, default OFF): the existing start condition (Turn, on line |lat| < 6 m + dot > 0.97, run-in window)
//    must also hold |lat| <= 0.5 m and heading dot > 0.999 for 0.5 s. Fallback so the pass cannot stall: start anyway after 3 s, or on
//    the last fixed step of the existing run-in window (prog < -passWindowLate), whichever comes first (QAFIX-210m5c: unconditional, see below). Nothing else on the
//    human-control path changes; with the env var unset this file only logs.
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        public const float PASSGATE211_LAT_M = 0.5f, PASSGATE211_DOT = 0.999f, PASSGATE211_HOLD_S = 0.5f, PASSGATE211_TIMEOUT_S = 3f;
        [System.NonSerialized] bool passGateInit211, passGateOn211; [System.NonSerialized] float passGateHold211, passGateWait211;
        [System.NonSerialized] bool passTrk211, passBoatGateDone211; [System.NonSerialized] int passTrkBall211; [System.NonSerialized] float passTrkPrevZ211 = float.NaN, passTrkPrevX211, passTrkPrevT211, passTrkLastBallT211 = float.NaN, passTrkPrevBoatA211 = float.NaN, passTrkPrevBoatLat211;
        [System.NonSerialized] string passTrkIntervals211 = "";

        public bool PassGate211On { get { if (!passGateInit211) { passGateInit211 = true; passGateOn211 = System.Environment.GetEnvironmentVariable("SKIVIEW_PASSGATE211") == "1"; Debug.Log($"[SkiView] passgate211 {(passGateOn211 ? "ON (SKIVIEW_PASSGATE211=1)" : "OFF (default; log only)")}"); } return passGateOn211; } }

        /// <summary>Called with the EXISTING pass-start condition (baseCond). Returns whether to start the pass this fixed step.
        /// QAFIX-210m5c: the fallback is UNCONDITIONAL. 210m4b predicted the window end with prog + v*dt, but BoatPath.Progress is
        /// sampled per 1 m loop index, so prog jumps ~1 m while v*dt is ~0.27 m: the predicted step was skipped, baseCond went false,
        /// the gate reset and the boat looped round (Booster 210m4 dump: 'at=pass reached=False after 180 s', no reason line).
        /// Now (a) the end is predicted from the path itself (progNext = Progress(boatS + v*dt), the same 1 m sampling the next step
        /// will see), and (b) if the gate was armed and the window is left for ANY reason while a pass could start (canStart), the pass
        /// starts on that step, exactly as the gate-off path would have started on the arming step. Gate-on therefore always starts a
        /// pass on every window visit where gate-off would. Reasons: gate / timeout / window-end (predicted) / window-left (safety net).</summary>
        [System.NonSerialized] bool passGateArmed211;
        bool PassStartGate211(bool baseCond, bool canStart, float lat, float dot, float prog, float progNext, float dt, out string reason)
        {
            reason = "base";
            if (!PassGate211On) { passGateArmed211 = false; if (!baseCond) { passGateHold211 = 0f; passGateWait211 = 0f; } return baseCond; }
            if (!baseCond)
            {
                bool fire = passGateArmed211 && canStart;
                passGateArmed211 = false; passGateHold211 = 0f;
                if (fire) { reason = "window-left"; return true; }   // safety net: never lose the pass the gate-off path would have started
                passGateWait211 = 0f; return false;
            }
            passGateArmed211 = true;
            passGateWait211 += dt;
            bool strict = Mathf.Abs(lat) <= PASSGATE211_LAT_M && dot > PASSGATE211_DOT;
            passGateHold211 = strict ? passGateHold211 + dt : 0f;
            if (passGateHold211 >= PASSGATE211_HOLD_S - 1e-4f) { reason = "gate"; passGateArmed211 = false; return true; }
            if (passGateWait211 >= PASSGATE211_TIMEOUT_S - 1e-4f) { reason = "timeout"; passGateArmed211 = false; return true; }
            if (progNext >= -passWindowLate || progNext <= -214f || progNext < prog - 20f) { reason = "window-end"; passGateArmed211 = false; return true; }   // the next step leaves the run-in window
            return false;
        }

        void PassStartLog211(string reason, float lat, float dot, float prog)
        {
            Vector3 cf = path.CourseFwd(passDir); Vector3 rt = Vector3.Cross(Vector3.up, cf);
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[SkiView] passstart211 pass {0} rope {1} gate {2} reason {3} wait {4:0.000}s hold {5:0.000}s | sim.theta {6:0.0000} rad skierLat {7:+0.00;-0.00} m (rig {8:+0.00;-0.00}) | boat pos ({9:0.00},{10:0.00},{11:0.00}) heading {12:0.00} deg dot {13:0.00000} lat {14:+0.000;-0.000} m prog {15:0.0} m | t {16:0.000}",
                passes + 1, SkierSim.ROPE_LABEL[Mathf.Clamp(sim.ropeIndex, 0, SkierSim.ROPE_LABEL.Length - 1)], PassGate211On ? "ON" : "OFF", reason, passGateWait211, passGateHold211,
                sim.theta, sim.Lateral, Vector3.Dot(skierPos, rt), boatPos.x, boatPos.y, boatPos.z, Heading(boatFwd) * Mathf.Rad2Deg, dot, lat, prog, simTime));
            passTrk211 = true; passTrkBall211 = 0; passTrkPrevZ211 = float.NaN; passTrkLastBallT211 = float.NaN; passTrkPrevBoatA211 = float.NaN; passBoatGateDone211 = false; passTrkIntervals211 = "";
            passGateHold211 = 0f; passGateWait211 = 0f;
        }

        /// <summary>Per fixed step in a pass: sx/sz are the same course coordinates CheckCourse gets (z = 0 entry gate, B(i) at -(27 + 41 i)).</summary>
        void PassTrack211(float sx, float sz)
        {
            if (!passTrk211) return;
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            Vector3 cf = path.CourseFwd(passDir); Vector3 rt = Vector3.Cross(Vector3.up, cf);
            float ba = Vector3.Dot(boatPos, cf), bl = Vector3.Dot(boatPos, rt), gateA = -SkierSim.COURSE_LENGTH * 0.5f;
            if (!passBoatGateDone211 && !float.IsNaN(passTrkPrevBoatA211) && passTrkPrevBoatA211 < gateA && ba >= gateA)
            {
                float u = (gateA - passTrkPrevBoatA211) / Mathf.Max(1e-6f, ba - passTrkPrevBoatA211); float lg = Mathf.Lerp(passTrkPrevBoatLat211, bl, u);
                passBoatGateDone211 = true;
                Debug.Log(string.Format(ic, "[SkiView] passstart211 boat at entry gate: lat {0:+0.000;-0.000} m heading dot {1:0.00000} skierLat {2:+0.00;-0.00} m t {3:0.000}", lg, Vector3.Dot(boatFwd, cf), sx, simTime));
            }
            passTrkPrevBoatA211 = ba; passTrkPrevBoatLat211 = bl;
            if (!float.IsNaN(passTrkPrevZ211) && passTrkBall211 < 6)
            {
                float bz = SkierSim.BuoyZ(passTrkBall211);
                if (passTrkPrevZ211 >= bz && sz < bz)
                {
                    float u = (passTrkPrevZ211 - bz) / Mathf.Max(1e-6f, passTrkPrevZ211 - sz);
                    float tB = Mathf.Lerp(passTrkPrevT211, simTime, u), xB = Mathf.Lerp(passTrkPrevX211, sx, u);
                    string iv = float.IsNaN(passTrkLastBallT211) ? "" : string.Format(ic, " B{0}->B{1} {2:0.000} s", passTrkBall211, passTrkBall211 + 1, tB - passTrkLastBallT211);
                    if (iv.Length > 0) passTrkIntervals211 += iv;
                    Debug.Log(string.Format(ic, "[SkiView] passtrack211 B{0} crossing lateral {1:+0.00;-0.00} m (|{2:0.00}|) t {3:0.000}{4}", passTrkBall211 + 1, xB, Mathf.Abs(xB), tB, iv));
                    passTrkLastBallT211 = tB; passTrkBall211++;
                    if (passTrkBall211 >= 6) { Debug.Log("[SkiView] passtrack211 summary rope " + SkierSim.ROPE_LABEL[Mathf.Clamp(sim.ropeIndex, 0, SkierSim.ROPE_LABEL.Length - 1)] + " gate " + (PassGate211On ? "ON" : "OFF") + ":" + passTrkIntervals211); passTrk211 = false; }
                }
            }
            passTrkPrevZ211 = sz; passTrkPrevX211 = sx; passTrkPrevT211 = simTime;
        }

        void PassTrackEnd211() { if (passTrk211 && passTrkBall211 > 0) Debug.Log("[SkiView] passtrack211 summary (pass ended after B" + passTrkBall211 + "):" + passTrkIntervals211); passTrk211 = false; }
    }
}
