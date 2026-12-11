using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SkiView.Wave3.Probes
{
    /// <summary>6d2n7b TRK-CAP-01 torso diagnostic (Karthik/Raymond ask 3:45 AM CT 28 Nov 2026). DIAGNOSTIC ONLY, test assembly only: no gameplay code,
    /// no default changes. Normal jump (setup:jump, perfect pop 0.87), one CSV row per rendered frame from Ramp through Lip/Flight/Landing/RideOut,
    /// once with all W3 switches OFF ("w3:none") and once with w3_jump_pose ON scoped to that run ("w3:jump_pose"), then back to OFF.
    /// Fixed 60 fps via Time.captureFramerate. Sampled after yield null (WaitForEndOfFrame never resumes under -batchmode), i.e. the bones are the pose rendered in the previous frame (after its Update/LateUpdate/animation) and jumpPitchDeg/torsoTrim/TorsoWorldDeg are the values
    /// SkiViewGame holds at the end of the same frame. Runs only with -testCategory TrkCap01Diag.</summary>
    [Category("TrkCap01Diag")]
    public class TrkCap01TorsoDiag
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        IW3PoseProbe probe; MonoBehaviour game; string outDir;
        static readonly string[] PhaseName = { "None", "Approach", "Ramp", "Flight", "Landing", "RideOut" };

        [UnitySetUp]
        public IEnumerator Boot()
        {
            Time.fixedDeltaTime = 1f / 60f; Random.InitState(1234);
            outDir = System.Environment.GetEnvironmentVariable("SKIVIEW_TRKCAP_OUT");
            if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Application.persistentDataPath, "TRK-CAP-01");
            Directory.CreateDirectory(outDir);
#if UNITY_EDITOR
            if (!File.Exists(W3PoseProbes.ProbeScenePath)) Assert.Fail("probe scene missing: " + W3PoseProbes.ProbeScenePath);
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(W3PoseProbes.ProbeScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("SkiViewLake", LoadSceneMode.Single);
#endif
            yield return null;
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)) if (mb is IW3PoseProbe p) { probe = p; game = mb; break; }
            if (probe == null) Assert.Fail("no IW3PoseProbe (SkiViewGame) in SkiViewLake");
            Debug.Log("[W3PROBE] TRK-CAP-01 DIAG scene=" + SceneManager.GetActiveScene().name + " out=" + outDir);
        }

        object F(string n) { var t = game.GetType(); var f = t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (f != null) return f.GetValue(game); var p = t.GetProperty(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); return p != null ? p.GetValue(game) : null; }
        float Ff(string n) { var o = F(n); return o is float v ? v : float.NaN; }
        static Transform Bone(Animator a, HumanBodyBones hb, string name)
        {
            if (a == null) return null; if (a.isHuman) { var b = a.GetBoneTransform(hb); if (b != null) return b; }
            foreach (var t in a.GetComponentsInChildren<Transform>(true)) if (t.name.EndsWith(name)) return t; return null;
        }
        // Signed world pitch of a segment, same convention as SkiViewGame.TorsoWorldDeg: atan2(dot(v, fwdH), v.y) in degrees.
        static float Pitch(Vector3 v, Vector3 fwdH) => Mathf.Atan2(Vector3.Dot(v, fwdH), v.y) * Mathf.Rad2Deg;
        static string N(float v) => float.IsNaN(v) ? "nan" : v.ToString("0.###", Inv);

        StringBuilder land = new StringBuilder("run,switches,landing_frames,absorb_peak_s(jT at max absorb),absorb_peak,min_crouch(dip),min_crouch_jT,upright_s(first jT after peak with absorb<=1e-4, else last landing jT),C-J2 band peak 0.12-0.20 / upright 0.44+-0.08 / dip<=0.60\n");

        static readonly string TreeTag = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("SKIVIEW_TREE_TAG")) ? "v3 17c017bd; retune NOT applied" : System.Environment.GetEnvironmentVariable("SKIVIEW_TREE_TAG");
        float RigProp(Component rig, string n) { if (rig == null) return float.NaN; var pr = rig.GetType().GetProperty(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); if (pr != null && pr.GetValue(rig) is float v) return v; var fi = rig.GetType().GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); return fi != null && fi.GetValue(rig) is float w ? w : float.NaN; }

        IEnumerator Run(string switches, string tag, StringBuilder sb)
        {
            int cf0 = Time.captureFramerate; Time.captureFramerate = 60;   // Blake final spec: fixed 60 fps (deltaTime = 1/60 every frame), restored after the run
            Assert.IsTrue(probe.W3Drive(switches), switches);
            Assert.IsTrue(probe.W3Drive("setup:jump"), "setup:jump refused");
            probe.W3Drive("jump:pop=0.87");
            float t = 0f; bool seen = false; int fr = 0, rows = 0, lf = 0, pre = 0;
            var preQ = new Queue<string>();
            float peakT = -1f, peakAbs = -1f, uprightT = -1f, lastLandJT = -1f, landMin = 9f, landMinJT = -1f;
            while (t < 90f)
            {
                ProbeUnpause.Run("DIAG " + tag);
                yield return null;
                var s = probe.W3Sample(); var rig = F("rig") as Component;
                var a = rig != null ? rig.GetType().GetField("animator")?.GetValue(rig) as Animator : null;
                var hips = Bone(a, HumanBodyBones.Hips, "Hips"); var spine = Bone(a, HumanBodyBones.Spine, "Spine");
                var chest = Bone(a, HumanBodyBones.UpperChest, "Spine2") ?? Bone(a, HumanBodyBones.Chest, "Spine1"); var neck = Bone(a, HumanBodyBones.Neck, "Neck");
                var skier = F("skier") as Transform; Vector3 f = skier != null ? skier.forward : game.transform.forward; f.y = 0f; f.Normalize();
                float chestP = chest != null && neck != null ? Pitch(neck.position - chest.position, f) : float.NaN;
                float trunkP = hips != null && neck != null ? Pitch(neck.position - hips.position, f) : float.NaN;
                float hipsSeg = hips != null && spine != null ? Pitch(spine.position - hips.position, f) : float.NaN;
                float hipsAx = hips != null ? Pitch(hips.up, f) : float.NaN;
                float upP = skier != null ? Pitch(skier.up, f) : float.NaN;
                float rigPitch = rig != null && rig.GetType().GetField("jumpPitchDeg")?.GetValue(rig) is float rp ? rp : float.NaN;
                float rigTorso = RigProp(rig, "TorsoWorldDeg");   // SkierRig.cs:1162 Vector3.Angle -> UNSIGNED; property (auto-property), so GetField gave NaN
                float rampDeg = Ff("RampSinA"); rampDeg = float.IsNaN(rampDeg) ? float.NaN : Mathf.Asin(Mathf.Clamp01(rampDeg)) * Mathf.Rad2Deg;
                float rH = Ff("rampHeight"), rL = Ff("rampLenOut"), rV = Ff("rampV"), lipV = Ff("JumpLipSpeed");
                float alphaM = !float.IsNaN(rH) && !float.IsNaN(rL) && rL > 0f ? Mathf.Asin(Mathf.Clamp01(rH / rL)) * Mathf.Rad2Deg : float.NaN;
                string k = s.jphase == 2 && Mathf.Abs(s.rampTau - 0.67f) < 0.02f ? "K3" : s.jphase == 2 && s.rampTau >= 0.98f ? "K4" : "";
                var rb = new StringBuilder();
                rb.Append(tag).Append(',').Append(switches).Append(',').Append(s.jphase >= 2 ? (fr++).ToString() : "pre").Append(',').Append(Time.frameCount).Append(',').Append(N(Time.realtimeSinceStartup)).Append(',').Append(N(t)).Append(',')
                  .Append(s.jphase).Append(',').Append(s.jphase >= 0 && s.jphase < PhaseName.Length ? PhaseName[s.jphase] : "?").Append(',').Append(k).Append(',')
                  .Append(N(s.rampTau)).Append(',').Append(N(s.jT)).Append(',').Append(N(Ff("jPost"))).Append(',').Append(s.jphase == 3 && s.jT <= 0.12f ? "lip..0.12" : "").Append(',').Append(N(rampDeg)).Append(',').Append(N(alphaM)).Append(',')
                  .Append(N(s.jumpCrouch)).Append(',').Append(N(s.jumpPitch)).Append(',').Append(N(Ff("jumpVisualTip"))).Append(',').Append(N(Ff("jumpTorsoTarget"))).Append(',')
                  .Append(N(Ff("torsoTrim"))).Append(',').Append(N(Ff("TorsoWorldDeg"))).Append(',').Append(N(rigTorso)).Append(',').Append(N(rigPitch)).Append(',')
                  .Append(N(upP)).Append(',').Append(N(hipsSeg)).Append(',').Append(N(hipsAx)).Append(',').Append(N(chestP)).Append(',').Append(N(trunkP)).Append(',')
                  .Append(N(s.absorb)).Append(',').Append(N(s.toeAnchorGap6d2n)).Append(',').Append(s.jumpResult ?? "").Append(',')
                  .Append(chest != null ? chest.name : "none").Append('>').Append(neck != null ? neck.name : "none").Append(',')
                  .Append(W3Jump.RampLocalFromWorldSign).Append(',').Append(TreeTag.Replace(',', ';')).Append(',').Append(N(rH)).Append(',').Append(N(rL)).Append(',').Append(N(rV)).Append(',').Append(N(lipV)).Append(',').Append(N(Time.deltaTime)).Append('\n');
                if (s.jphase >= 2)
                {
                    if (!seen) { pre = preQ.Count; while (preQ.Count > 0) sb.Append(preQ.Dequeue()); }   // the 5 frames before ramp entry
                    seen = true; rows++; sb.Append(rb);
                    if (s.jphase == 4)
                    {
                        lf++; lastLandJT = s.jT; if (s.jumpCrouch < landMin) { landMin = s.jumpCrouch; landMinJT = s.jT; }
                        if (s.absorb > peakAbs) { peakAbs = s.absorb; peakT = s.jT; }
                        if (peakT >= 0f && uprightT < 0f && s.jT > peakT && s.absorb <= 1e-4f) uprightT = s.jT;
                    }
                    else if (lastLandJT >= 0f && uprightT < 0f && peakT >= 0f) uprightT = lastLandJT;
                }
                else if (seen) break;
                else { preQ.Enqueue(rb.ToString()); while (preQ.Count > 5) preQ.Dequeue(); }
                if ((Time.frameCount % 60) == 0) Debug.Log($"[W3PROBE] DIAG prog {tag} t_sim={t:0.00} real={Time.realtimeSinceStartup:0.0} timeScale={Time.timeScale:0.###} dt={Time.deltaTime:0.####} udt={Time.unscaledDeltaTime:0.####} mode={s.mode} jphase={s.jphase} rampTau={s.rampTau:0.###}");
                t += Time.deltaTime;
            }
            probe.W3Drive("w3:none"); Time.captureFramerate = cf0;
            land.Append($"{tag},{switches},{lf},{N(peakT)},{N(peakAbs)},{N(landMin)},{N(landMinJT)},{N(uprightT)},\n");
            Debug.Log($"[W3PROBE] TRK-CAP-01 DIAG {tag} switches={switches} tree={TreeTag} rows={rows} pre_entry_rows={pre} fps=60(captureFramerate) landing: peak_s={N(peakT)} min_crouch={N(landMin)}@jT={N(landMinJT)} upright_s={N(uprightT)}");
            Assert.IsTrue(seen, tag + ": no Ramp/Flight/Landing frames in 90 s");
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator TRKCAP01_DIAG_torso_per_frame_pose_off_and_on()
        {
            var sb = new StringBuilder();
            sb.Append("# TRK-CAP-01 torso/landing diagnostic (6d2n7b, test assembly only, gameplay defaults unchanged). Normal jump, pop 0.87. Fixed 60 fps (Time.captureFramerate=60; dt column = 1/60). One row per rendered frame (sampled after yield null = pose rendered in the previous frame; t_real = Time.realtimeSinceStartup); the 5 frames before ramp entry are logged with frame_in_run=pre; then every frame from Ramp (jphase 2; K3 = rampTau 0.67+-0.02, K4 = rampTau>=0.98) through Flight (3; starts at the lip, 'lip..0.12' marks jT<=0.12 s) to Landing (4) and RideOut (5).\n");
            sb.Append("# Pitch convention (all *_pitch_deg columns AND SkiViewGame.TorsoWorldDeg): world degrees from world vertical, measured about the skier's horizontal RIGHT axis (cross(world up, fwdH)); fwdH = skier.forward with y zeroed, normalized.\n");
            sb.Append("#   value = atan2(dot(v, fwdH), v.y): + = segment top pitched FORWARD (toward the direction of travel / the boat), - = pitched BACK, 0 = vertical.\n");
            sb.Append("# pelvis_seg_pitch_deg = Hips->Spine; pelvis_boneY_pitch_deg = Hips bone local +Y; chest_pitch_deg = UpperChest/Chest (Spine2/Spine1) -> Neck; trunk_hips_neck_pitch_deg = Hips->Neck (the segment TorsoWorldDeg measures).\n");
            sb.Append("# rig_jumpPitchDeg = SkierRig.jumpPitchDeg (rig hinge, local). jPost, jumpVisualTip, jumpTorsoTarget, torsoTrim, TorsoWorldDeg = SkiViewGame fields/properties read by reflection on the same frame (torsoTrim/TorsoWorldDeg/jumpTorsoTarget: store-only JumpGearFix.cs). toe_anchor_gap_6d2n_m = W3ProbeSample.toeAnchorGap6d2n (handle vs ToeLoopAnchorWorld).\n");
            sb.Append("# game_TorsoWorldDeg_signed = SkiViewGame.TorsoWorldDeg (JumpGearFix.cs:81, SIGNED, convention above). rig_TorsoWorldDeg_UNSIGNED = SkierRig.TorsoWorldDeg (SkierRig.cs:1162 Vector3.Angle(neck-hips, up): UNSIGNED 0..180; only written when slalom125 = !J && !trickOn125, so during a jump it holds its last slalom value). Read by property: SkierRig lives in Assembly-CSharp, which the PlayMode test asmdef cannot reference, and GetField on the auto-property returned NaN.\n");
            sb.Append("# skier_up_pitch_deg = signed world pitch of skier.up (convention above). ramp_sign_const = SkiView.Wave3.W3Jump.RampLocalFromWorldSign (compile-time const, direct reference). alpha_m_deg = asin(rampHeight/rampLenOut). tree_tag = SKIVIEW_TREE_TAG env (default v3 17c017bd; retune NOT applied). rampV = SkiViewGame.rampV (ramp along-speed), JumpLipSpeed = SkiViewGame.JumpLipSpeed.\n");
            sb.Append("run,switches,frame_in_run,unity_frame,t_real,t_sim,jphase,phase,K,tau(rampTau),jT,jPost,lip_window,ramp_deg,alpha_m_deg,jumpCrouch,jumpPitch,jumpVisualTip,jumpTorsoTarget,torsoTrim,game_TorsoWorldDeg_signed,rig_TorsoWorldDeg_UNSIGNED,rig_jumpPitchDeg,skier_up_pitch_deg,pelvis_seg_pitch_deg,pelvis_boneY_pitch_deg,chest_pitch_deg,trunk_hips_neck_pitch_deg,absorb,toe_anchor_gap_6d2n_m,result,chest_bone,ramp_sign_const,tree_tag,rampHeight,rampLenOut,rampV,JumpLipSpeed,dt\n");
            yield return Run("w3:none", "pose_off", sb);
            yield return Run("w3:jump_pose", "pose_on", sb);
            File.WriteAllText(Path.Combine(outDir, "trkcap01-torso-diag.csv"), sb.ToString());
            File.WriteAllText(Path.Combine(outDir, "trkcap01-torso-diag-landing.csv"), land.ToString());
            Debug.Log("[W3PROBE] TRK-CAP-01 DIAG wrote trkcap01-torso-diag.csv + trkcap01-torso-diag-landing.csv");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TRKCAP01_DIAG_twlf_toe_anchor_per_frame()
        {
            // same driver as PM-TRK-01 (w3:all probe override scoped to this test, setup:trick, trick:TWLF 2 s), every frame logged; back to w3:none after
            Assert.IsTrue(probe.W3Drive("w3:all")); Assert.IsTrue(probe.W3Drive("setup:trick"));
            int f0 = 0; while (f0 < 600 && probe.W3Sample().mode != 6) { ProbeUnpause.Run("DIAG twlf"); f0++; yield return null; }
            Debug.Log($"[W3PROBE] TRK-CAP-01 DIAG twlf trick_entry mode={probe.W3Sample().mode} frames={f0}");
            Assert.AreEqual(6, probe.W3Sample().mode, "never reached Mode.Trick");
            Assert.IsTrue(probe.W3Drive("trick:TWLF"));
            var sb = new StringBuilder("frame,unity_frame,t_real,u_s,in_window(u>=0.5),mode,trickAirborne,toe_anchor_gap_6d2n_m,toe_anchor_gap_m,elbowL,elbowR,elbowPlaneDeltaL,elbowPlaneDeltaR\n");
            float u = 0f, max = 0f; int fr = 0, n = 0;
            while (u < 2f)
            {
                ProbeUnpause.Run("DIAG twlf"); yield return null; var s = probe.W3Sample(); bool w = u >= 0.5f;
                if (w) { max = Mathf.Max(max, s.toeAnchorGap6d2n); n++; }
                sb.Append(fr++).Append(',').Append(Time.frameCount).Append(',').Append(N(Time.realtimeSinceStartup)).Append(',').Append(N(u)).Append(',').Append(w ? 1 : 0).Append(',').Append(s.mode).Append(',').Append(s.trickAirborne ? 1 : 0).Append(',')
                  .Append(N(s.toeAnchorGap6d2n)).Append(',').Append(N(s.toeAnchorGap)).Append(',').Append(N(s.elbowL)).Append(',').Append(N(s.elbowR)).Append(',').Append(N(s.elbowPlaneDeltaL)).Append(',').Append(N(s.elbowPlaneDeltaR)).Append('\n');
                u += Time.deltaTime;
            }
            probe.W3Drive("trick:none"); probe.W3Drive("w3:none");
            sb.Append($"# max toe_anchor_gap_6d2n_m over window (u>=0.5 s, n={n}) = {N(max)} limit 0.03 -> {(n > 0 && max <= 0.03f ? "PASS" : "FAIL")}\n");
            File.WriteAllText(Path.Combine(outDir, "trkcap01-twlf-toe-anchor.csv"), sb.ToString());
            Debug.Log($"[W3PROBE] TRK-CAP-01 DIAG twlf toe_anchor_gap_6d2n max={N(max)} n={n} limit=0.03 {(n > 0 && max <= 0.03f ? "PASS" : "FAIL")}");
        }
    }

    /// <summary>6d2n7b (test-only): the probe scene starts with a SkiViewUI menu open (SkiViewUI.Open sets Time.timeScale = 0), so every probe sat at
    /// t_sim = 0 until the UTF 180 s timeout. Close it through the UI's own CloseMenus() (what a player's Play/Back does); only if the time scale is still 0
    /// after that is it set to 1, and that is logged as forced. No gameplay code or default is changed.</summary>
    public static class ProbeUnpause
    {
        public static int Calls;
        public static void Run(string who)
        {
            if (Time.timeScale > 0f) return;
            for (int k = 0; k < 2 && Time.timeScale <= 0f; k++)
                foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                    if (mb.GetType().Name == "SkiViewUI") mb.GetType().GetMethod("CloseMenus", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(mb, null);
            bool forced = false; if (Time.timeScale <= 0f) { Time.timeScale = 1f; forced = true; }
            if (Calls++ < 20) Debug.Log($"[W3PROBE] UNPAUSE {who} via SkiViewUI.CloseMenus -> timeScale={Time.timeScale:0.###}{(forced ? " (FORCED: menu close left it at 0)" : "")}");
        }
    }
}
