using UnityEngine;

namespace SkiView
{
    /// <summary>A2B3-R12 (Ray Mercer MOTION-TARGETS-v1 md5 7f32d043 A2/B3, Karthik order Dec 10 2026 approved by Scott, Blake QA r12-motion2 n05).
    /// POSE/VISUAL ONLY: SkierSim, physics, scoring and SimTrace are never read or written here. One flag, a2b3R12, default OFF.
    /// The flag is only settable in Development builds (command line "-a2b3 1" or env SKIVIEW_A2B3=1); a Release player has no setter, so it is always OFF.
    /// With the flag OFF every hook in SkierRig.cs is skipped (each is "a2b3R12 ? new : existing"), so the OFF pose is the r12 pose.
    ///  A2  apex lean: lift window centred on ball +0.17 s (asymmetric ramps, so the lift weight is already high at the ball), extra lift degrees,
    ///      faster world-lean rate and a higher torso cap, all scaled by the lift weight (not an 85-90 deg command).
    ///  B3  free hand: late override (after J3 / 6e-P4r) that carries the free palm out from its own hip (0.30-0.80 m) over ball -0.45..+0.12 s.
    ///      Handle elbow: in the reach window the holding hand(s) are pulled in to the shell that gives elbow ~160 (relaxes the >=166 / straight-arm floor).
    ///  n05 pull: closed loop on the included front hip (Neck-frontUpperLeg-frontLowerLeg) toward ~157 (loop target 168: the spine pivot sits above the hip joint, so ~0.6 of the commanded turn reaches the hip angle) inside the pull floor, plus extra lean away from the boat.</summary>
    public partial class SkierRig
    {
        public static bool a2b3R12 = true;   // rel16 (Karthik, Dec 11 2026): DEFAULT ON. Kill switch in every build: -a2b3 0 or SKIVIEW_A2B3=0 (bit-exact pre-A2B3 path).

        public const float A2B3_APEX_T_S = 0.17f, A2B3_APEX_HOLD_S = 0.08f, A2B3_APEX_RAMP_PRE_S = 0.30f, A2B3_APEX_RAMP_POST_S = 0.22f, A2B3_APEX_W_RATE = 10f;
        public const float A2B3_LEAN_ADD_DEG = 1.0f, A2B3_LEAN_RATE_DPS = 200f, A2B3_TORSO_CAP_DEG = 80f;
        public const float A2B3_FREE_OUT_M = 0.30f, A2B3_FREE_FWD_M = 0.12f, A2B3_FREE_UP_M = 0.45f, A2B3_FREE_T0 = -0.45f, A2B3_FREE_T1 = 0.04f, A2B3_FREE_FADE = 0.06f, A2B3_FREE_RATE_MPS = 3.0f;
        public const float A2B3_ELB_DEG = 179.4f, A2B3_ELB_T0 = -0.40f, A2B3_ELB_T1 = 0.10f, A2B3_ELB_FADE = 0.08f, A2B3_ELB_RATE_MPS = 1.5f;
        public const float A2B3_HIP_TGT_DEG = 168f, A2B3_HIP_GAIN = 3f /* x30 deg/s rate */, A2B3_HIP_MAX_DEG = 40f, A2B3_HIP_OUT_DPS = 60f, A2B3_PULL_LEAN_DEG = 12f, A2B3_PULL_LEAN_HIPS_DEG = 0f, A2B3_UNFOLD_SIGN = 1f;

        static float a2b3ApexT = A2B3_APEX_T_S, a2b3Hold = A2B3_APEX_HOLD_S, a2b3Pre = A2B3_APEX_RAMP_PRE_S, a2b3Post = A2B3_APEX_RAMP_POST_S, a2b3WRate = A2B3_APEX_W_RATE;
        static float a2b3LeanAdd = A2B3_LEAN_ADD_DEG, a2b3LeanRate = A2B3_LEAN_RATE_DPS, a2b3TorsoCap = A2B3_TORSO_CAP_DEG;
        static float a2b3FreeOut = A2B3_FREE_OUT_M, a2b3FreeFwd = A2B3_FREE_FWD_M, a2b3FreeUp = A2B3_FREE_UP_M, a2b3FreeT0 = A2B3_FREE_T0, a2b3FreeT1 = A2B3_FREE_T1, a2b3FreeFade = A2B3_FREE_FADE, a2b3FreeRate = A2B3_FREE_RATE_MPS;
        static float a2b3ElbDeg = A2B3_ELB_DEG, a2b3ElbT0 = A2B3_ELB_T0, a2b3ElbT1 = A2B3_ELB_T1;
        static float a2b3HipTgt = A2B3_HIP_TGT_DEG, a2b3HipGain = A2B3_HIP_GAIN, a2b3HipMax = A2B3_HIP_MAX_DEG, a2b3PullLean = A2B3_PULL_LEAN_DEG, a2b3PullLeanHips = A2B3_PULL_LEAN_HIPS_DEG, a2b3UnfoldSign = A2B3_UNFOLD_SIGN;

        float a2b3Unfold; Vector3 a2b3FreeOffL, a2b3FreeOffR, a2b3ElbOff;
        public float A2B3Unfold => a2b3Unfold;

        /// <summary>rel16 r12 switch reader (dev AND release): default ON; "-flag 0|off|false" or env "0|off|false" = OFF, "-flag 1" / env "1" = ON; env wins over the CLI.</summary>
        internal static bool R12Switch(string flag, string env)
        {
            bool on = true; string[] a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++) if (a[i] == flag) { string v = a[i + 1].Trim().ToLowerInvariant(); on = !(v == "0" || v == "off" || v == "false"); }
            string e = System.Environment.GetEnvironmentVariable(env);
            if (e != null) { e = e.Trim().ToLowerInvariant(); if (e == "0" || e == "off" || e == "false") on = false; else if (e == "1" || e == "on" || e == "true") on = true; }
            return on;
        }
#if !(DEVELOPMENT_BUILD || UNITY_EDITOR)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void R12SwitchBoot()   // release: same switches as the dev boots (no tune strings)
        {
            a2b3R12 = R12Switch("-a2b3", "SKIVIEW_A2B3"); fullPassR12 = R12Switch("-fullpass", "SKIVIEW_FULLPASS");
            Debug.Log("[SkiView] rel16 a2b3R12 " + (a2b3R12 ? "ON (default)" : "OFF (kill switch)") + ", fullPassR12 " + (fullPassR12 ? "ON (default)" : "OFF (kill switch)") + " (-a2b3 0 / -fullpass 0 = OFF), R12-REL16");
        }
#endif
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void A2B3Boot()
        {
            bool on = R12Switch("-a2b3", "SKIVIEW_A2B3");
            a2b3R12 = on;
            string tune = on ? System.Environment.GetEnvironmentVariable("SKIVIEW_A2B3_TUNE") : null;
            if (!string.IsNullOrEmpty(tune))
                foreach (string kv in tune.Split(';'))
                {
                    int e = kv.IndexOf('='); if (e <= 0) continue;
                    if (!float.TryParse(kv.Substring(e + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) continue;
                    switch (kv.Substring(0, e).Trim())
                    {
                        case "apexT": a2b3ApexT = v; break; case "hold": a2b3Hold = v; break; case "pre": a2b3Pre = v; break; case "post": a2b3Post = v; break; case "wrate": a2b3WRate = v; break;
                        case "leanAdd": a2b3LeanAdd = v; break; case "leanRate": a2b3LeanRate = v; break; case "torsoCap": a2b3TorsoCap = v; break;
                        case "freeOut": a2b3FreeOut = v; break; case "freeFwd": a2b3FreeFwd = v; break; case "freeUp": a2b3FreeUp = v; break; case "freeT0": a2b3FreeT0 = v; break; case "freeT1": a2b3FreeT1 = v; break; case "freeFade": a2b3FreeFade = v; break; case "freeRate": a2b3FreeRate = v; break;
                        case "elbDeg": a2b3ElbDeg = v; break; case "elbT0": a2b3ElbT0 = v; break; case "elbT1": a2b3ElbT1 = v; break;
                        case "hipTgt": a2b3HipTgt = v; break; case "hipGain": a2b3HipGain = v; break; case "hipMax": a2b3HipMax = v; break; case "pullLean": a2b3PullLean = v; break; case "pullLeanHips": a2b3PullLeanHips = v; break; case "unfoldSign": a2b3UnfoldSign = v; break;
                    }
                }
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Debug.Log("[SkiView] a2b3R12 " + (on ? "ON (default)" : "OFF (kill switch -a2b3 0)") + (on ? string.Format(ci, " apexT {0} hold {1} pre {2} post {3} wrate {4} leanAdd {5} leanRate {6} torsoCap {7} free out {8} fwd {9} up {10} t {11}..{12} fade {13} rate {14} elb {15} t {16}..{17} hip {18} gain {19} max {20} pullLean {21} unfoldSign {22} pullLeanHips {23}",
                a2b3ApexT, a2b3Hold, a2b3Pre, a2b3Post, a2b3WRate, a2b3LeanAdd, a2b3LeanRate, a2b3TorsoCap, a2b3FreeOut, a2b3FreeFwd, a2b3FreeUp, a2b3FreeT0, a2b3FreeT1, a2b3FreeFade, a2b3FreeRate, a2b3ElbDeg, a2b3ElbT0, a2b3ElbT1, a2b3HipTgt, a2b3HipGain, a2b3HipMax, a2b3PullLean, a2b3UnfoldSign, a2b3PullLeanHips) : "") + " (-a2b3 1, dev only), A2B3-R12");
        }
#endif

        // A2: asymmetric lift window (s after the ball, real-time clock).
        static float A2B3ApexWant(float t)
        {
            float d = t - a2b3ApexT, ramp = d < 0f ? a2b3Pre : a2b3Post;
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - (Mathf.Abs(d) - a2b3Hold) / Mathf.Max(0.01f, ramp)));
        }
        static float A2B3WRate => a2b3WRate;
        static float A2B3LeanRate => a2b3LeanRate;
        float A2B3LeanAdd(float w) => a2b3LeanAdd * w;
        float A2B3TorsoCap(float w) => Mathf.Lerp(maxTorsoWorldDeg, Mathf.Max(maxTorsoWorldDeg, a2b3TorsoCap), Mathf.Clamp01(w));

        // n05: applied to hips.rotation right after the existing pull-fold line (before the torso limiter and the leg IK).
        void A2B3PullPose(Vector3 right, Vector3 leanUp, Vector3 away)
        {
            float w = pullFloorA211; if (w <= 0.01f || hips == null) return;
            Vector3 ax = Vector3.Cross(leanUp, away);
            if (a2b3PullLeanHips != 0f && ax.sqrMagnitude > 1e-6f) hips.rotation = Quaternion.AngleAxis(a2b3PullLeanHips * w, ax.normalized) * hips.rotation;
        }

        static float A2B3Dist(float a, float b, float deg) => Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * Mathf.Cos(deg * Mathf.Deg2Rad)));

        // B3 + n05 integrator: last arm pass before WristCapLast211.
        void A2B3Late(bool on, Vector3 fH, Vector3 rightH)
        {
            if (!lUA || !rUA || !lLA || !rLA || !lH || !rH || !lUL || !rUL || !lLL || !neck) return;
            bool adv = driveDt > 0f && !holdAll;
            float t = (pfClkValid211 && pfPost211 && !float.IsNaN(pfT211)) ? pfT211 : -ballTau;
            // n05: open the front hip (Neck - frontUpperLeg - frontLowerLeg) toward a2b3HipTgt inside the pull floor by turning the SPINE away from the thigh
            // (rotating the hips would pitch the thighs with it and the leg IK would put the angle back). Proportional on the pre-rotation angle, rate-limited.
            float wP = on ? pullFloorA211 : 0f; Transform sp = spine ? spine : chest;
            Vector3 thigh = lLL.position - lUL.position, trunk = neck.position - lUL.position;
            float incl0 = Vector3.Angle(trunk, thigh);
            float wantU = (wP > 0.01f) ? Mathf.Clamp(a2b3HipTgt - incl0, 0f, a2b3HipMax) * wP : 0f;
            if (snapAll) a2b3Unfold = wantU; else if (adv) a2b3Unfold = Mathf.MoveTowards(a2b3Unfold, wantU, a2b3HipGain * 30f * driveDt);
            bool spun = false;
            if (sp && a2b3Unfold > 0.01f) { Vector3 n = Vector3.Cross(thigh, trunk); if (n.sqrMagnitude > 1e-8f) { sp.rotation = Quaternion.AngleAxis(a2b3UnfoldSign * a2b3Unfold, n.normalized) * sp.rotation; spun = true; } }
            // n05 lean: the torso (spine) tilts further to its current lateral side by a2b3PullLean x pull weight (legs untouched, so the knees keep their angles)
            if (sp && wP > 0.01f && a2b3PullLean != 0f) { Vector3 tr = neck.position - (lUL.position + rUL.position) * 0.5f; float sd = Vector3.Dot(tr, rightH) >= 0f ? 1f : -1f; Vector3 ax = Vector3.Cross(Vector3.up, rightH * sd); if (ax.sqrMagnitude > 1e-8f) { sp.rotation = Quaternion.AngleAxis(a2b3PullLean * wP, ax.normalized) * sp.rotation; spun = true; } }
            bool tOk = on && !float.IsNaN(t);
            // handle elbow ~160 in the reach window: pull the holding hand(s) in to the elbow shell (common delta, like 6e-P3)
            bool holdL = ReleaseL < P3_REL_HOLD, holdR = ReleaseR < P3_REL_HOLD;
            float wE = tOk && (holdL || holdR) ? P3Win(t, a2b3ElbT0, a2b3ElbT1, A2B3_ELB_FADE) : 0f;
            Vector3 wantE = Vector3.zero;
            if (wE > 0f)
            {
                float dL = A2B3Dist(Vector3.Distance(lUA.position, lLA.position), Vector3.Distance(lLA.position, lH.position), a2b3ElbDeg);
                float dR = A2B3Dist(Vector3.Distance(rUA.position, rLA.position), Vector3.Distance(rLA.position, rH.position), a2b3ElbDeg);
                Vector3 D = Vector3.zero;
                for (int it = 0; it < 4; it++)
                {
                    if (holdL) { Vector3 v = lH.position + D - lUA.position; float m = v.magnitude; if (m > dL && m > 1e-4f) D -= v / m * (m - dL); }
                    if (holdR) { Vector3 v = rH.position + D - rUA.position; float m = v.magnitude; if (m > dR && m > 1e-4f) D -= v / m * (m - dR); }
                }
                if (D.magnitude > 0.30f) D = D.normalized * 0.30f;
                wantE = D * wE;
            }
            if (snapAll) a2b3ElbOff = wantE; else if (adv) a2b3ElbOff = Vector3.MoveTowards(a2b3ElbOff, wantE, A2B3_ELB_RATE_MPS * driveDt);
            // free palm out from its own hip
            float relF = Mathf.Max(ReleaseL, ReleaseR); bool freeR = ReleaseR > ReleaseL;
            float wF = tOk && relF > 0.05f ? P3Win(t, a2b3FreeT0, a2b3FreeT1, a2b3FreeFade) * Mathf.SmoothStep(0f, 1f, relF) : 0f;
            Vector3 wantL = Vector3.zero, wantR = Vector3.zero;
            if (wF > 0f)
            {
                Transform ua = freeR ? rUA : lUA, h = freeR ? rH : lH, ul = freeR ? rUL : lUL;
                Vector3 outH = freeR ? rightH : -rightH;
                Vector3 tgt = ul.position + outH * a2b3FreeOut + fH * a2b3FreeFwd + Vector3.up * a2b3FreeUp;
                float reach = (Vector3.Distance(ua.position, freeR ? rLA.position : lLA.position) + Vector3.Distance(freeR ? rLA.position : lLA.position, h.position)) * 0.97f;
                Vector3 u = tgt - ua.position; if (u.magnitude > reach) tgt = ua.position + u.normalized * reach;
                Vector3 d = (tgt - h.position) * wF; if (d.magnitude > 0.7f) d = d.normalized * 0.7f;
                if (freeR) wantR = d; else wantL = d;
            }
            if (snapAll) { a2b3FreeOffL = wantL; a2b3FreeOffR = wantR; }
            else if (adv) { a2b3FreeOffL = Vector3.MoveTowards(a2b3FreeOffL, wantL, a2b3FreeRate * driveDt); a2b3FreeOffR = Vector3.MoveTowards(a2b3FreeOffR, wantR, a2b3FreeRate * driveDt); }
            Vector3 offL = a2b3FreeOffL + (holdL ? a2b3ElbOff : Vector3.zero), offR = a2b3FreeOffR + (holdR ? a2b3ElbOff : Vector3.zero);
            if (offL.sqrMagnitude < 1e-8f && offR.sqrMagnitude < 1e-8f) { if (spun) HandsFromBones(); return; }
            Quaternion qL0 = lH.rotation, qR0 = rH.rotation;
            armTL = lH.position + offL; armTR = rH.position + offR;
            SolveArmsCached(); lH.rotation = qL0; rH.rotation = qR0; HandsFromBones();
        }
    }
}
