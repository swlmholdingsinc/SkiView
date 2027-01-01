// POSELOG-R12-DEV v3 (Diego, Dec 10 2026; v3 adds the Ray / Raymond columns and the jump end rule): Development-build / Editor-only per-presented-frame pose log for Blake's
// grade_r12_motion2.py (R12-POSE-LOG-COLUMN-SPEC v2). The WHOLE file is compiled out of Release players.
// Off unless the command line has "-poselog <csv path>". Read-only: reads transforms and public fields/properties only, never writes
// game, sim, rig or camera state. Columns and formulas: diego/r12/poselog/README.md.
#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SkiView
{
    [DefaultExecutionOrder(32001)]
    public sealed class PoseLogR12 : MonoBehaviour
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        const string COLS = "tReal,clkValid,dt_s,sim_step,rope_off,pass_id,balls_passed,score,sim_lateral,sim_omega,mode,jphase,jT,handle_hand,handle_elbow_incl_deg,hip_incl_deg,knee_incl_L_deg,knee_incl_R_deg,knee_front_incl_deg,knee_incl_deg,hips_y_m,knee_y_L_m,knee_y_R_m,free_palm_to_hip_m,lean_body_deg,lean_body_cam_deg,trunk_hips_neck_pitch_deg,ski_roll_deg,rig_carve,rig_reach,cam_sway,absorb,dip,approach_blend_on,approach_knee_incl_deg,sim_message,fallPresent,frame,interp_alpha,cam,athlete,lat_body_lean_deg,handle_h_vs_hip_m,free_hand_rise_m,release_side,torso_cap_hit,chest_vs_boat_deg,tau,jumpCrouch,jumpPitch,jumpHandleIn,torso_len_m,handle_up_m,handle_fwd_m,release_L,release_R,torso_world_deg,torso_render_deg,head_tilt_world_deg,head_vs_trunk_deg,gaze_vs_travel_deg,shoulder_tilt_vs_body_deg,edge_onset_flag,front_foot,fullpass_on,fp_trel_centre,fp_sex,fp_lean_off,fp_lean_w,fp_lean_lo,fp_lean_hi,fp_lean_side,fp_knee_off,fp_ball_tau,fp_twist_l,fp_foot_err_m,fp_reach_shift_m";   // v5 (dev12): 8 telemetry columns appended   // v4 (FULLPASS-R12 draft): 9 columns appended
        string path; float maxSec = 240f, tailSec = 2f;
        StreamWriter w; readonly StringBuilder pending = new StringBuilder(1 << 16);
        volatile string treeMd5; string asmMd5 = "?", exeDir;
        SkiViewGame g; long rows; float wall0 = -1f, endAt = -1f; bool sawPass, sawLanding, done, headerOut; float rideT0 = -1f;
        // v4: travel from the rendered ski position delta; edge-change onset after each ball (first frame |ski roll| is 3 deg below its post-ball peak)
        Vector3 v4PrevSki; float v4PrevT = float.NaN; Vector3 v4Travel; int v4Balls = -1; float v4RollPeak; bool v4OnsetArmed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string p = null; var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-poselog") p = a[i + 1];
            if (string.IsNullOrEmpty(p)) return;
            var go = new GameObject("PoseLogR12"); DontDestroyOnLoad(go);
            var d = go.AddComponent<PoseLogR12>(); d.path = p;
            d.exeDir = Path.GetDirectoryName(Path.GetFullPath(Application.dataPath));
            try { string loc = typeof(PoseLogR12).Assembly.Location; if (!string.IsNullOrEmpty(loc) && File.Exists(loc)) d.asmMd5 = Md5File(loc); } catch (System.Exception) { }
            var th = new System.Threading.Thread(d.TreeHash) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal }; th.Start();
            Debug.Log("[SkiView] poselogR12 DEV on -> " + p);
        }

        static string Md5File(string f)
        {
            using (var md = System.Security.Cryptography.MD5.Create()) using (var fs = File.OpenRead(f))
            { var h = md.ComputeHash(fs); var sb = new StringBuilder(32); foreach (var b in h) sb.Append(b.ToString("X2")); return sb.ToString(); }
        }

        void TreeHash()
        {
            try
            {
                var files = Directory.GetFiles(exeDir, "*", SearchOption.AllDirectories);
                System.Array.Sort(files, System.StringComparer.OrdinalIgnoreCase);
                var lines = new System.Collections.Generic.List<string>(files.Length);
                foreach (var f in files)
                {
                    if (string.Equals(Path.GetFileName(f), "SkiView-NewLook.bat", System.StringComparison.OrdinalIgnoreCase)) continue;
                    lines.Add(Md5File(f) + "  " + f.Substring(exeDir.Length).TrimStart('\\', '/'));
                }
                using (var md = System.Security.Cryptography.MD5.Create())
                { var h = md.ComputeHash(new UTF8Encoding(false).GetBytes(string.Join("\n", lines))); var sb = new StringBuilder(32); foreach (var b in h) sb.Append(b.ToString("X2")); treeMd5 = sb.ToString() + " files=" + lines.Count; }
            }
            catch (System.Exception ex) { treeMd5 = "ERROR " + ex.GetType().Name; }
        }

        static string F(float v, string fmt) => float.IsNaN(v) || float.IsInfinity(v) ? "" : v.ToString(fmt, IC);
        static float Incl(Transform a, Transform b, Transform c) => (a && b && c) ? Vector3.Angle(a.position - b.position, c.position - b.position) : float.NaN;

        void Header()
        {
            int r12 = SkiR12Defaults.Resolve(SkiR12Defaults.MOTION2);
            string steer = g.autopilot ? "autopilot(SkierSim.AutoSteer) md5=n/a" : "manual";
            var sb = new StringBuilder();
            sb.Append("# poselog=PoseLogR12 v4 (Diego, dev-only; v4 = v3 + head/gaze/shoulder/onset/front_foot/fullpass columns)\n");
            sb.Append("# tree_md5=").Append(treeMd5).Append('\n');
            sb.Append("# assembly_md5=").Append(asmMd5).Append('\n');
            sb.Append("# r12defaults=").Append(SkiR12Defaults.Master ? 1 : 0).Append('\n');
            sb.Append("# motion2=").Append(Motion2.On ? 1 : 0).Append('\n');
            sb.Append("# w1cut=").Append(W1CutWallClock.Enabled ? 1 : 0).Append('\n');
            sb.Append("# rope_off=").Append(RopeOff()).Append('\n');
            sb.Append("# steer_tape=").Append(steer).Append('\n');
            sb.Append("# p07v2_applied=0\n");
            sb.Append("# fps_target=").Append(QualitySettings.vSyncCount > 0 ? "vsync" + QualitySettings.vSyncCount + "@" + Screen.currentResolution.refreshRateRatio.value.ToString("0.##", IC) : Application.targetFrameRate.ToString(IC)).Append(" sim=60\n");
            sb.Append("# build_tag=r12poselogdev3 ").Append(Application.version).Append(" unity=").Append(Application.unityVersion).Append('\n');
            sb.Append("# r12_describe=").Append(SkiR12Defaults.Describe().Replace('\n', ' ')).Append('\n');
            sb.Append("# athlete=").Append(g.AthleteIdx.ToString(IC)).Append(" args=").Append(SkiViewArgs.Summary()).Append('\n');
            sb.Append(COLS).Append('\n');
            w.Write(sb); w.Write(pending); pending.Length = 0; headerOut = true;
        }

        string RopeOff() { var s = g.sim; if (s == null) return ""; int i = Mathf.Clamp(s.ropeIndex, 0, SkierSim.ROPE_LABEL.Length - 1); return SkierSim.ROPE_LABEL[i].Replace(" OFF", ""); }

        void LateUpdate()
        {
            if (done) return;
            if (g == null) { g = FindFirstObjectByType<SkiViewGame>(); if (g == null) return; }
            if (g.rig == null || g.rig.animator == null || g.sim == null) return;
            if (w == null) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))); w = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 20); wall0 = Time.unscaledTime; }
            if (!headerOut && treeMd5 != null) Header();
            if (Time.unscaledTime - wall0 > maxSec) { Close("maxSec"); return; }
            var an = g.rig.animator; var sim = g.sim; var cam = g.cam != null ? g.cam : Camera.main;
            Transform hips = an.GetBoneTransform(HumanBodyBones.Hips), neck = an.GetBoneTransform(HumanBodyBones.Neck),
                lUL = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg), rUL = an.GetBoneTransform(HumanBodyBones.RightUpperLeg),
                lLL = an.GetBoneTransform(HumanBodyBones.LeftLowerLeg), rLL = an.GetBoneTransform(HumanBodyBones.RightLowerLeg),
                lF = an.GetBoneTransform(HumanBodyBones.LeftFoot), rF = an.GetBoneTransform(HumanBodyBones.RightFoot),
                lUA = an.GetBoneTransform(HumanBodyBones.LeftUpperArm), rUA = an.GetBoneTransform(HumanBodyBones.RightUpperArm),
                lLA = an.GetBoneTransform(HumanBodyBones.LeftLowerArm), rLA = an.GetBoneTransform(HumanBodyBones.RightLowerArm),
                lH = an.GetBoneTransform(HumanBodyBones.LeftHand), rH = an.GetBoneTransform(HumanBodyBones.RightHand);
            if (neck == null) neck = an.GetBoneTransform(HumanBodyBones.UpperChest) ?? an.GetBoneTransform(HumanBodyBones.Chest);
            var mode = g.mode;
            if (mode == SkiViewGame.Mode.Pass) sawPass = true;
            else if (sawPass && endAt < 0f) endAt = Time.unscaledTime + tailSec;
            {   // v3: jump pass ends 2 s after the skier leaves Landing/RideOut (or 4 s into RideOut, or a fall after take-off)
                var jp0 = g.jphase;
                if (mode == SkiViewGame.Mode.Jump && jp0 == SkiViewGame.JPhase.Landing) sawLanding = true;
                if (mode == SkiViewGame.Mode.Jump && jp0 == SkiViewGame.JPhase.RideOut) { if (rideT0 < 0f) rideT0 = Time.unscaledTime; sawLanding = true; }
                if (sawLanding && endAt < 0f && (mode != SkiViewGame.Mode.Jump || jp0 == SkiViewGame.JPhase.None || (rideT0 > 0f && Time.unscaledTime - rideT0 > 4f))) endAt = Time.unscaledTime + tailSec;
            }

            float kL = Incl(lUL, lLL, lF), kR = Incl(rUL, rLL, rF);
            // front leg = the foot further along the ski's forward axis (rendered)
            bool leftFront = true; Transform skiT = g.ski;
            if (skiT && lF && rF) leftFront = Vector3.Dot(lF.position - rF.position, skiT.forward) >= 0f;
            float kFront = leftFront ? kL : kR;
            float hipIncl = Incl(neck, leftFront ? lUL : rUL, leftFront ? lLL : rLL);
            // handle hand from the rig's public release weights (the released hand is the free one)
            float relL = g.rig.ReleaseL, relR = g.rig.ReleaseR; string hand = relR > relL + 0.01f ? "LEFT" : relL > relR + 0.01f ? "RIGHT" : "BOTH";
            float elbow = hand == "LEFT" ? Incl(lUA, lLA, lH) : hand == "RIGHT" ? Incl(rUA, rLA, rH) : Mathf.Max(Incl(lUA, lLA, lH), Incl(rUA, rLA, rH));
            float palm = float.NaN; Vector3 cf = cam ? cam.transform.forward : Vector3.forward;
            if (hand != "BOTH")
            {
                Transform fh = hand == "LEFT" ? rH : lH, hp = hand == "LEFT" ? rUL : lUL;
                if (fh && hp) { Vector3 v = fh.position - hp.position; palm = (v - Vector3.Dot(v, cf) * cf).magnitude; }
            }
            float lean3 = float.NaN, leanCam = float.NaN, pitch = float.NaN;
            if (lUA && rUA && lF && rF)
            {
                Vector3 v = (lUA.position + rUA.position) * 0.5f - (lF.position + rF.position) * 0.5f;
                if (v.sqrMagnitude > 1e-6f)
                {
                    lean3 = Vector3.Angle(v, Vector3.up);
                    if (cam) { float sx = Vector3.Dot(v, cam.transform.right), sy = Vector3.Dot(v, cam.transform.up); leanCam = Mathf.Abs(Mathf.Atan2(sx, sy) * Mathf.Rad2Deg); }
                }
            }
            if (hips && neck && skiT) { Vector3 t = neck.position - hips.position, fw = skiT.forward; fw.y = 0f; if (fw.sqrMagnitude > 1e-6f) { fw.Normalize(); pitch = Mathf.Atan2(Vector3.Dot(t, fw), t.y) * Mathf.Rad2Deg; } }
            float roll = skiT ? Mathf.Asin(Mathf.Clamp(skiT.right.y, -1f, 1f)) * Mathf.Rad2Deg : float.NaN;
            var jp = g.jphase; bool land = jp == SkiViewGame.JPhase.Landing || jp == SkiViewGame.JPhase.RideOut;
            float dip = land && g.rig.jumpCrouch >= 0f ? g.rig.jumpCrouch : float.NaN;
            float a = g.InterpAlpha, tReal = SkiViewGame.RenderInterp ? g.simTime - (1f - a) / 60f : g.simTime;
            string msg = sim.message ?? ""; if (msg.IndexOf(',') >= 0 || msg.IndexOf('"') >= 0) msg = "\"" + msg.Replace("\"", "\"\"") + "\"";
            // ---- v3 columns (public state only) ----
            Vector3 fwdH = Vector3.forward;   // skier forward, flattened: ski forward (slalom) / mean of the two skis (jump)
            if (mode == SkiViewGame.Mode.Jump && g.jumpSkiL && g.jumpSkiR) fwdH = g.jumpSkiL.forward + g.jumpSkiR.forward; else if (skiT) fwdH = skiT.forward; else fwdH = an.transform.forward;
            fwdH.y = 0f; fwdH = fwdH.sqrMagnitude > 1e-6f ? fwdH.normalized : Vector3.forward;
            Vector3 rightH = Vector3.Cross(Vector3.up, fwdH).normalized;   // skier right (Unity: up x forward = right)
            float latLean = float.NaN, torsoLen = float.NaN, torsoRend = float.NaN, hH = float.NaN, rise = float.NaN, hUp = float.NaN, hFwd = float.NaN, chestBoat = float.NaN;
            if (lUA && rUA && lF && rF)
            {
                Vector3 v = (lUA.position + rUA.position) * 0.5f - (lF.position + rF.position) * 0.5f;
                if (v.sqrMagnitude > 1e-6f) latLean = Mathf.Atan2(Vector3.Dot(v, rightH), v.y) * Mathf.Rad2Deg;   // signed: + = leaning to the skier's right
            }
            if (hips && neck) { Vector3 t = neck.position - hips.position; torsoLen = t.magnitude; if (t.sqrMagnitude > 1e-6f) torsoRend = Vector3.Angle(t, Vector3.up); }
            Vector3 hipMid = (lUL && rUL) ? (lUL.position + rUL.position) * 0.5f : (hips ? hips.position : Vector3.zero);
            if (g.handle && (lUL || hips))
            {
                Vector3 hv = g.handle.position - hipMid; hH = hv.y; hUp = hv.y; hFwd = Vector3.Dot(hv, fwdH);
            }
            if (hand != "BOTH") { Transform fh2 = hand == "LEFT" ? rH : lH, hp2 = hand == "LEFT" ? rUL : lUL; if (fh2 && hp2) rise = fh2.position.y - hp2.position.y; }
            string relSide = relR > relL + 0.01f ? "R" : relL > relR + 0.01f ? "L" : "none";   // hand OFF the handle (opposite of handle_hand)
            float tw = g.rig.TorsoWorldDeg; int capHit = tw >= g.rig.maxTorsoWorldDeg - 0.5f ? 1 : 0;
            { Transform tow = g.boatTow ? g.boatTow : g.boat; Transform chest = an.GetBoneTransform(HumanBodyBones.UpperChest) ?? an.GetBoneTransform(HumanBodyBones.Chest);
              if (tow && chest && lUA && rUA) { Vector3 cf2 = Vector3.Cross(rUA.position - lUA.position, Vector3.up); cf2.y = 0f; Vector3 tb = tow.position - chest.position; tb.y = 0f;
                if (cf2.sqrMagnitude > 1e-8f && tb.sqrMagnitude > 1e-8f) chestBoat = Vector3.SignedAngle(cf2.normalized, tb.normalized, Vector3.up); } }
            // absorb: the W3 landing curve evaluated on the public jT (pure function), jphase Landing/RideOut only; legacy curve when w3_jump_pose is off
            float absorbV = float.NaN;
            if (mode == SkiViewGame.Mode.Jump && jp == SkiViewGame.JPhase.Landing) absorbV = SkiViewGame.W3.JumpPose ? SkiView.Wave3.W3Jump.Absorb(g.JumpT) : SkiView.Wave3.W3Jump.AbsorbLegacy(g.JumpT);
            bool jm = mode == SkiViewGame.Mode.Jump;
            // ---- v4 columns (public state only; read-only) ----
            float headTilt = float.NaN, headVsTrunk = float.NaN, gaze = float.NaN, shTilt = float.NaN; int onset = 0;
            Transform headT = an.GetBoneTransform(HumanBodyBones.Head);
            if (headT) { Vector3 hu = headT.up; float hs = Mathf.Atan2(Vector3.Dot(hu, rightH), hu.y) * Mathf.Rad2Deg; headTilt = Mathf.Abs(hs); if (!float.IsNaN(latLean)) headVsTrunk = latLean - hs; }   // frontal-plane tilt from world vertical; + head_vs_trunk = head more upright than the trunk line
            if (skiT)
            {
                if (!float.IsNaN(v4PrevT) && tReal > v4PrevT + 1e-4f) { Vector3 dv = (skiT.position - v4PrevSki) / (tReal - v4PrevT); dv.y = 0f; if (dv.sqrMagnitude > 1f) v4Travel = dv.normalized; }
                v4PrevSki = skiT.position; v4PrevT = tReal;
                if (headT && v4Travel.sqrMagnitude > 0.5f) { Vector3 hf = headT.forward; hf.y = 0f; if (hf.sqrMagnitude > 1e-6f) gaze = Vector3.SignedAngle(v4Travel, hf.normalized, Vector3.up); }
            }
            if (lUA && rUA && !float.IsNaN(latLean)) { Vector3 sl = rUA.position - lUA.position; float s = Mathf.Atan2(Vector3.Dot(sl, Vector3.up), Vector3.Dot(sl, rightH)) * Mathf.Rad2Deg; shTilt = s + latLean; }   // 0 = shoulder line perpendicular to the body line (frontal plane)
            if (mode == SkiViewGame.Mode.Pass && !float.IsNaN(roll))
            {
                int b = sim.roundedBalls;
                if (b != v4Balls) { if (v4Balls >= 0 && b > v4Balls) { v4OnsetArmed = true; v4RollPeak = Mathf.Abs(roll); } v4Balls = b; }
                if (v4OnsetArmed) { float ar = Mathf.Abs(roll); if (ar > v4RollPeak) v4RollPeak = ar; else if (ar < v4RollPeak - 3f) { onset = 1; v4OnsetArmed = false; } }
            }
            string frontFoot = (skiT && lF && rF) ? (leftFront ? "L" : "R") : "";
            float fpTc = g.rig.FullPassTRelCentre;
            var sb = new StringBuilder(400);
            sb.Append(F(tReal, "0.000000")).Append(',').Append(Time.timeScale > 0f ? 1 : 0).Append(',').Append(F(Time.deltaTime, "0.000000")).Append(',')
              .Append(SkiViewEvents.StepIndex.ToString(IC)).Append(',').Append(RopeOff()).Append(',').Append(g.passes.ToString(IC)).Append(',')
              .Append(mode == SkiViewGame.Mode.Pass ? sim.roundedBalls.ToString(IC) : "").Append(',')   /* v2: blank outside Pass so the post-pass tail (pass_id already +1, roundedBalls still 6) is not read as a new pass */.Append(F(sim.passBuoys, "0.0")).Append(',').Append(F(sim.Lateral, "0.000000")).Append(',').Append(F(sim.omega, "0.000000")).Append(',')
              .Append(mode.ToString()).Append(',').Append(jp.ToString()).Append(',').Append(F(g.JumpT, "0.0000")).Append(',')
              .Append(hand).Append(',').Append(F(elbow, "0.00")).Append(',').Append(F(hipIncl, "0.00")).Append(',').Append(F(kL, "0.00")).Append(',').Append(F(kR, "0.00")).Append(',')
              .Append(F(kFront, "0.00")).Append(',').Append(F(kFront, "0.00")).Append(',')
              .Append(hips ? F(hips.position.y, "0.0000") : "").Append(',').Append(lLL ? F(lLL.position.y, "0.0000") : "").Append(',').Append(rLL ? F(rLL.position.y, "0.0000") : "").Append(',')
              .Append(F(palm, "0.0000")).Append(',').Append(F(lean3, "0.00")).Append(',').Append(F(leanCam, "0.00")).Append(',').Append(F(pitch, "0.00")).Append(',').Append(F(roll, "0.00")).Append(',')
              .Append(F(Mathf.Abs(sim.omega) / 2.45f, "0.00000")).Append(",,,").Append(F(absorbV, "0.0000")).Append(',')   // rig_carve, rig_reach (n/a), cam_sway (n/a), absorb (W3 curve on jT)
              .Append(F(dip, "0.0000")).Append(",,,") // dip, approach_blend_on (n/a), approach_knee_incl_deg (n/a)
              .Append(msg).Append(',').Append(g.rig.fallPresentMode.ToString(IC)).Append(',')
              .Append(Time.frameCount.ToString(IC)).Append(',').Append(F(a, "0.0000")).Append(',').Append(g.CamLabel.Replace("CAM: ", "").Replace(',', ' ')).Append(',').Append(g.AthleteIdx.ToString(IC)).Append(',')
              .Append(F(latLean, "0.00")).Append(',').Append(F(hH, "0.0000")).Append(',').Append(F(rise, "0.0000")).Append(',').Append(relSide).Append(',').Append(capHit.ToString(IC)).Append(',').Append(F(chestBoat, "0.00")).Append(',')
              .Append(jm ? F(g.JumpRampTau, "0.0000") : "").Append(',').Append(jm ? F(g.rig.jumpCrouch, "0.0000") : "").Append(',').Append(jm ? F(g.rig.jumpPitchDeg, "0.00") : "").Append(',').Append(jm ? F(g.rig.jumpHandleIn, "0.0000") : "").Append(',')
              .Append(F(torsoLen, "0.0000")).Append(',').Append(F(hUp, "0.0000")).Append(',').Append(F(hFwd, "0.0000")).Append(',').Append(F(relL, "0.0000")).Append(',').Append(F(relR, "0.0000")).Append(',').Append(F(tw, "0.00")).Append(',').Append(F(torsoRend, "0.00")).Append(',')
              .Append(F(headTilt, "0.00")).Append(',').Append(F(headVsTrunk, "0.00")).Append(',').Append(F(gaze, "0.00")).Append(',').Append(F(shTilt, "0.00")).Append(',')
              .Append(onset.ToString(IC)).Append(',').Append(frontFoot).Append(',').Append(SkierRig.fullPassR12 && SkierRig.a2b3R12 ? 1 : 0).Append(',').Append(F(fpTc, "0.000")).Append(',').Append(SkierRig.fullPassR12 && SkierRig.a2b3R12 ? (g.rig.FullPassFemale ? "F" : "M") : (g.AthleteIdx >= 0 && g.AthleteIdx < SkiViewGame.Athletes.Length && SkiViewGame.Athletes[g.AthleteIdx].female ? "F" : "M")).Append(',')
              .Append(F(g.rig.FullPassLeanOff, "0.00")).Append(',').Append(F(g.rig.FullPassLeanW, "0.000")).Append(',').Append(F(g.rig.FullPassLeanLo, "0.0")).Append(',').Append(F(g.rig.FullPassLeanHi, "0.0")).Append(',').Append(F(g.rig.FullPassLeanSide, "0")).Append(',')
              .Append(F(g.rig.FullPassKneeOff, "0.0000")).Append(',').Append(F(g.rig.FullPassBallTau, "0.000")).Append(',').Append(F(g.rig.FullPassTwistL, "0.0")).Append(',').Append(F(Mathf.Max(g.rig.FootErrF, g.rig.FootErrR), "0.0000")).Append(',').Append(F(g.rig.FullPassReachShift, "0.0000")).Append('\n');
            if (headerOut) w.Write(sb); else pending.Append(sb);
            rows++;
            if (endAt > 0f && Time.unscaledTime >= endAt) Close("pass-end");
        }

        void Close(string why)
        {
            if (w == null || done) return;
            done = true;
            if (!headerOut) { for (int i = 0; i < 200 && treeMd5 == null; i++) System.Threading.Thread.Sleep(50); if (treeMd5 == null) treeMd5 = "PENDING"; Header(); }
            w.Write("# end=" + why + " rows=" + rows.ToString(IC) + " final_score=" + (g != null && g.sim != null ? g.sim.passBuoys.ToString("0.0", IC) : "?") + " step=" + SkiViewEvents.StepIndex.ToString(IC) + "\n");
            w.Flush(); w.Dispose(); w = null;
            Debug.Log("[SkiView] poselogR12 closed (" + why + ") rows=" + rows + " -> " + path);
        }

        void OnApplicationQuit() { Close("quit"); }
        void OnDestroy() { Close("destroy"); }
    }
}
#endif
