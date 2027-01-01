// PULLCALM-w2dev3 (Diego, Dec 12 2026): buoy-to-buoy pull-phase calm. Pose layer only; SkierSim/physics/scoring untouched.
//  1) Pelvis + spine/chest output stabiliser between the buoys: hips pose (heading frame, relative to the skier root) and spine/chest
//     local rotations pass through a 2-pole low-pass + rate limit BEFORE the leg IK, so the stacked 1-frame-late hip/knee loops
//     (pullFold6c, frontKneeFix211, wakeAbsFix, wakeHipFix, b1Slide, kneeDrop, edgeKnee211) can no longer ring at ~3 Hz or pop in one frame.
//     Weight = 1 - turn (the turns are untouched: weight 0 while ph.turn >= 0.67, eased 0.25 s).
//  2) Elbow pole continuity in SolveArmsCached: the bend direction is carried from the previous frame (chest space) and rate-limited,
//     and a weak pole (near the shoulder-hand axis) trusts the previous bend, so the elbows cannot flip.
//  Kill switch: SKIVIEW_PULLCALM=0 (exact pre-w2dev3 behaviour). Head/neck (SkierRig.Gaze.cs) is not touched.
using UnityEngine;

namespace SkiView
{
    public partial class SkierRig
    {
        static int pullCalmEnv = -1;
        public static bool PullCalmOn { get { if (pullCalmEnv < 0) { pullCalmEnv = System.Environment.GetEnvironmentVariable("SKIVIEW_PULLCALM") == "0" ? 0 : 1; Debug.Log("[SkiView] pullcalm " + (pullCalmEnv == 1 ? "ON (pelvis/spine 2-pole low-pass tau " + PC_TAU.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " s between buoys + elbow pole continuity + lean-side hysteresis)" : "OFF") + " (SKIVIEW_PULLCALM), w2dev5"); } return pullCalmEnv == 1; } }
        const float PC_TAU = 0.075f, PC_MAX_POS_MPS = 1.6f, PC_MAX_ROT_DPS = 260f, PC_W_EASE_S = 0.25f;
        const float PC_ELBOW_PULL_DPS = 140f, PC_ELBOW_TURN_DPS = 720f, PC_ELBOW_POLE_FULL_M = 0.10f;
        // W2M5 (Diego, Dec 12 2026, w2dev5): the w2dev4 hard 0.75 m/s hips-height clamp is REMOVED by default. Holding the pelvis above where the leg
        //  solve wants it pushed the height error into the knees (FullPassReachClamp + the feet-in-bindings loop flip the leg near full reach:
        //  knee L 5.4 -> 30.9 deg/frame). Default = w2dev3 pre-IK pelvis/spine 2-pole low-pass only + the w2dev4 240 deg/s final arm limit.
        //  QA A/B: SKIVIEW_PCHIPSY=exp (1-pole exponential, tau 0.06 s) | rise (exponential on rises only, drops follow at once) | clamp (w2dev4 0.75 m/s).
        static int pcHyEnv = -1;
        static int PcHyMode { get { if (pcHyEnv < 0) { string e = System.Environment.GetEnvironmentVariable("SKIVIEW_PCHIPSY"); pcHyEnv = e == "exp" ? 1 : e == "rise" ? 2 : e == "clamp" ? 3 : 0; Debug.Log("[SkiView] pullcalm hipsY mode=" + (pcHyEnv == 1 ? "exp" : pcHyEnv == 2 ? "rise" : pcHyEnv == 3 ? "clamp" : "none") + " (SKIVIEW_PCHIPSY), w2dev5"); } return pcHyEnv; } }
        const float PC_HY_TAU = 0.06f;
        // W2M4 Fix 1b (Diego, Dec 12 2026): hips-height rate limit (now opt-in, SKIVIEW_PCHIPSY=clamp) (all slalom frames incl. turn exit; the 12.8 cm one-frame turn-exit drop came from
        //  the stacked late hip passes while pcW ~ 0) + final arm rate limit after the late arm passes (Arm6eP4/PullHandle211/EdgeHandle6n/Motion6eLate/
        //  A2B3Late/FullPassLate each re-solve the arm; their switching made the 18-43 deg one-frame handle-elbow steps). Same kill switch SKIVIEW_PULLCALM=0.
        const float PC_HIPS_Y_MPS = 0.75f, PC_ARM_DPS = 240f;
        bool pcHyInit; float pcHy; bool pcArmInit; Quaternion pcLUA, pcLLA, pcRUA, pcRLA;
        bool pcInit; float pcW, pcTurnW, pcDt; Vector3 pcP1, pcP2; Quaternion pcQ1, pcQ2, pcS1, pcS2, pcC1, pcC2;
        public float PullCalmW => pcW;
        readonly Vector3[] pcBendPrevL = new Vector3[2], pcBendCurL = new Vector3[2]; readonly bool[] pcBendInit = new bool[2], pcBendCurOk = new bool[2];

        static Quaternion PcRot(Quaternion cur, Quaternion want, float a, float maxDeg) => Quaternion.RotateTowards(cur, Quaternion.Slerp(cur, want, a), maxDeg);

        void PullCalmBegin(float dt, float turn) { pcDt = dt; pcTurnW = Mathf.Clamp01(turn); if (snapAll) { pcBendInit[0] = pcBendInit[1] = false; } pcBendCurOk[0] = pcBendCurOk[1] = false; }

        void PullCalmPelvis(Transform root, Vector3 fwd, float dt, bool on, float turn)
        {
            if (!PullCalmOn || hips == null || root == null) return;
            Vector3 fH = new Vector3(fwd.x, 0f, fwd.z); if (fH.sqrMagnitude < 1e-6f) fH = Vector3.forward; fH.Normalize();
            Quaternion F = Quaternion.LookRotation(fH, Vector3.up), Fi = Quaternion.Inverse(F);
            Vector3 rawP = Fi * (hips.position - root.position); Quaternion rawQ = Fi * hips.rotation;
            bool hasC = chest != null && chest != spine;
            int hyM = PcHyMode;
            if (on && hyM != 0)
            {
                if (snapAll || !pcHyInit) { pcHy = rawP.y; pcHyInit = true; }
                else if (!holdAll && dt > 0f)
                {
                    if (hyM == 3) pcHy = Mathf.MoveTowards(pcHy, rawP.y, PC_HIPS_Y_MPS * dt);
                    else if (hyM == 2 && rawP.y <= pcHy) pcHy = rawP.y;
                    else pcHy += (rawP.y - pcHy) * (1f - Mathf.Exp(-dt / PC_HY_TAU));
                }
                if (Mathf.Abs(pcHy - rawP.y) > 1e-5f) { rawP.y = pcHy; hips.position = root.position + F * rawP; }
            }
            else pcHyInit = false;
            Quaternion rawS = spine != null ? spine.localRotation : Quaternion.identity, rawC = hasC ? chest.localRotation : Quaternion.identity;
            float wWant = on ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(turn * 1.5f)) : 0f;
            if (snapAll || !pcInit) { pcP1 = pcP2 = rawP; pcQ1 = pcQ2 = rawQ; pcS1 = pcS2 = rawS; pcC1 = pcC2 = rawC; pcW = wWant; pcInit = true; return; }
            if (!holdAll && dt > 0f)
            {
                float a = 1f - Mathf.Exp(-dt / PC_TAU), mp = PC_MAX_POS_MPS * dt, mr = PC_MAX_ROT_DPS * dt;
                pcP1 = Vector3.MoveTowards(pcP1, Vector3.Lerp(pcP1, rawP, a), mp); pcP2 = Vector3.Lerp(pcP2, pcP1, a);
                pcQ1 = PcRot(pcQ1, rawQ, a, mr); pcQ2 = Quaternion.Slerp(pcQ2, pcQ1, a);
                pcS1 = PcRot(pcS1, rawS, a, mr); pcS2 = Quaternion.Slerp(pcS2, pcS1, a);
                pcC1 = PcRot(pcC1, rawC, a, mr); pcC2 = Quaternion.Slerp(pcC2, pcC1, a);
                pcW = Mathf.MoveTowards(pcW, wWant, dt / PC_W_EASE_S);
            }
            if (pcW <= 1e-3f) return;
            hips.SetPositionAndRotation(root.position + F * Vector3.Lerp(rawP, pcP2, pcW), F * Quaternion.Slerp(rawQ, pcQ2, pcW));
            if (spine != null) spine.localRotation = Quaternion.Slerp(rawS, pcS2, pcW);
            if (hasC) chest.localRotation = Quaternion.Slerp(rawC, pcC2, pcW);
        }

        Vector3 CalmPole(int s, Transform ua, Vector3 tgt, Vector3 pole)
        {
            if (!PullCalmOn || ua == null || chest == null) return pole;
            Vector3 sh = ua.position, dir = tgt - sh; if (dir.sqrMagnitude < 1e-8f) return pole; dir.Normalize();
            Vector3 b = Vector3.ProjectOnPlane(pole - sh, dir); float m = b.magnitude;
            Vector3 bend;
            Vector3 prevP = pcBendInit[s] ? Vector3.ProjectOnPlane(chest.rotation * pcBendPrevL[s], dir) : Vector3.zero;
            if (prevP.sqrMagnitude < 1e-6f) { if (m < 1e-5f) return pole; bend = b / m; }
            else
            {
                prevP.Normalize(); Vector3 cur = m > 1e-5f ? b / m : prevP;
                float conf = Mathf.Clamp01(m / PC_ELBOW_POLE_FULL_M); cur = Vector3.Slerp(prevP, cur, conf); if (cur.sqrMagnitude < 1e-8f) cur = prevP; cur.Normalize();
                float maxDeg = holdAll ? 0f : Mathf.Lerp(PC_ELBOW_PULL_DPS, PC_ELBOW_TURN_DPS, pcTurnW) * Mathf.Max(0f, pcDt);
                bend = Vector3.RotateTowards(prevP, cur, maxDeg * Mathf.Deg2Rad, 0f);
            }
            pcBendCurL[s] = Quaternion.Inverse(chest.rotation) * bend; pcBendCurOk[s] = true;
            return sh + bend * Mathf.Max(0.3f, m);
        }

        void PullCalmArmsLate(bool on, float dt)
        {
            if (!PullCalmOn || lUA == null || lLA == null || rUA == null || rLA == null) return;
            if (!on || snapAll || !pcArmInit) { pcLUA = lUA.localRotation; pcLLA = lLA.localRotation; pcRUA = rUA.localRotation; pcRLA = rLA.localRotation; pcArmInit = on; return; }
            if (holdAll || dt <= 0f) { lUA.localRotation = pcLUA; lLA.localRotation = pcLLA; rUA.localRotation = pcRUA; rLA.localRotation = pcRLA; HandsFromBones(); return; }
            float m = PC_ARM_DPS * dt;
            pcLUA = Quaternion.RotateTowards(pcLUA, lUA.localRotation, m); pcLLA = Quaternion.RotateTowards(pcLLA, lLA.localRotation, m);
            pcRUA = Quaternion.RotateTowards(pcRUA, rUA.localRotation, m); pcRLA = Quaternion.RotateTowards(pcRLA, rLA.localRotation, m);
            lUA.localRotation = pcLUA; lLA.localRotation = pcLLA; rUA.localRotation = pcRUA; rLA.localRotation = pcRLA; HandsFromBones();
        }

        void PullCalmEnd() { if (!PullCalmOn || holdAll) return; for (int s = 0; s < 2; s++) if (pcBendCurOk[s]) { pcBendPrevL[s] = pcBendCurL[s]; pcBendInit[s] = true; } }
    }
}
