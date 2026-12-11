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
    /// <summary>6d2n7 TRK-CAP-01 capture (Blake RULING-foldin-w123-probes 6bd56c7a). READ-ONLY instrumentation, test assembly only: no gameplay
    /// code, no player build-profile change. Runs only with -testCategory TrkCap01 (Session6d2n7.ps1 after the player builds).
    /// - SkiViewLake loaded BY PATH (EditorSceneManager.LoadSceneAsyncInPlayMode): it is not in the store build profile.
    /// - Trick entry via the store's own path (W3Drive "setup:trick" -> ToggleTrickMode/BeginTrickRound, the Title QuickStart call chain): asserted
    ///   within the first 120 frames, else FAIL.
    /// - K3/K4 ramp trunk (world, from vertical) + ramp sign, current code. w3_jump_pose ON ONLY inside this run (probe override "w3:jump_pose");
    ///   the shipped default stays OFF. Band 41 -> 49 deg world (JUMP_K1_K9_WAVE3_SPEC.md:35, 69-70). Blake predicts ~11 deg.
    /// - The 14 switch-OFF jump-pose baselines ("w3:none"): per-frame CSV for perfect pop (0.87) and no pop (-1), + a SkierPoses export.
    /// Output: env SKIVIEW_TRKCAP_OUT (session: FoldInResults\TRK-CAP-01), else Application.persistentDataPath/TRK-CAP-01.</summary>
    [Category("TrkCap01")]
    public class TrkCap01Capture
    {
        const float MaxSimSeconds = 90f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        IW3PoseProbe probe; MonoBehaviour game; string outDir;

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
            Debug.Log("[W3PROBE] TRK-CAP-01 scene=" + SceneManager.GetActiveScene().name + " out=" + outDir);
        }

        // ---- reflection reads (private SkiViewGame state; read only) ----
        object F(string n) { var t = game.GetType(); var f = t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (f != null) return f.GetValue(game); var p = t.GetProperty(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); return p != null ? p.GetValue(game) : null; }
        float Ff(string n) { var o = F(n); return o is float v ? v : float.NaN; }
        float RampDeg() { float s = Ff("RampSinA"); return float.IsNaN(s) ? float.NaN : Mathf.Asin(Mathf.Clamp01(s)) * Mathf.Rad2Deg; }
        Transform Bone(Animator a, HumanBodyBones hb, string name)
        {
            if (a == null) return null; if (a.isHuman) { var b = a.GetBoneTransform(hb); if (b != null) return b; }
            foreach (var t in a.GetComponentsInChildren<Transform>(true)) if (t.name.EndsWith(name)) return t; return null;
        }
        /// <summary>Trunk angle in world space from vertical, + = forward (toward travel), from the rendered hips -> neck bones.</summary>
        float TrunkWorldDeg(out string how)
        {
            how = "none"; var rig = F("rig") as Component; if (rig == null) return float.NaN;
            var a = rig.GetType().GetField("animator")?.GetValue(rig) as Animator;
            var hips = Bone(a, HumanBodyBones.Hips, "Hips"); var neck = Bone(a, HumanBodyBones.Neck, "Neck");
            if (hips == null || neck == null) return float.NaN;
            var skier = F("skier") as Transform; Vector3 fwd = skier != null ? skier.forward : game.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 v = neck.position - hips.position; float ang = Vector3.Angle(v, Vector3.up);
            how = hips.name + "->" + neck.name; return Vector3.Dot(v, fwd) >= 0f ? ang : -ang;
        }

        static string N(float v) => float.IsNaN(v) ? "nan" : v.ToString("0.###", Inv);

        IEnumerator Jump(string switches, float popTau, string tag, List<string[]> rows)
        {
            Assert.IsTrue(probe.W3Drive(switches), switches);
            Assert.IsTrue(probe.W3Drive("setup:jump"), "setup:jump (lake has no ramp?)");
            probe.W3Drive("jump:pop=" + popTau.ToString(Inv));
            float t = 0f; bool seen = false; int fr = 0;
            while (t < MaxSimSeconds)
            {
                ProbeUnpause.Run("TRK-CAP-01 " + tag);
                var s = probe.W3Sample(); var rig = F("rig") as Component;
                float rigPitch = rig != null && rig.GetType().GetField("jumpPitchDeg")?.GetValue(rig) is float rp ? rp : float.NaN;
                float trunk = TrunkWorldDeg(out string how), tgt = Ff("jumpTorsoTarget"), ramp = RampDeg();
                if (s.jphase != 0)
                {
                    seen = true;
                    rows.Add(new[] { tag, switches, popTau.ToString(Inv), (fr++).ToString(), N(t), s.jphase.ToString(), N(s.jT), N(s.rampTau), N(s.jumpCrouch), N(s.jumpPitch),
                        N(tgt), N(rigPitch), N(ramp), N(trunk), N(s.skiPitchFly), N(s.absorb), s.jumpResult ?? "", how });
                }
                else if (seen) yield break;
                if ((Time.frameCount % 60) == 0) Debug.Log($"[W3PROBE] TRK-CAP-01 prog {tag} t_sim={t:0.00} real={Time.realtimeSinceStartup:0.0} timeScale={Time.timeScale:0.###} dt={Time.deltaTime:0.####} udt={Time.unscaledDeltaTime:0.####} mode={s.mode} jphase={s.jphase}");   // 6d2n7b: progress (UTF 180 s default timeout hit in 6d2n7b PlayMode)
                t += Time.deltaTime; yield return null;
            }
            Assert.Fail(tag + ": jump run did not finish in " + MaxSimSeconds + " s");
        }

        static readonly string[] Head = { "run", "switches", "pop_tau", "frame", "t_s", "jphase", "jT", "ramp_tau", "jumpCrouch", "jumpPitch_local", "jumpTorsoTarget", "rig_jumpPitchDeg", "ramp_deg", "trunk_world_deg_bones", "skiPitchFly", "absorb", "result", "bones" };
        void Csv(string file, List<string[]> rows)
        {
            var sb = new StringBuilder(string.Join(",", Head)).Append('\n'); foreach (var r in rows) sb.Append(string.Join(",", r)).Append('\n');
            File.WriteAllText(Path.Combine(outDir, file), sb.ToString()); Debug.Log("[W3PROBE] TRK-CAP-01 wrote " + file + " rows=" + rows.Count);
        }
        static float P(string s) => float.TryParse(s, NumberStyles.Float, Inv, out var v) ? v : float.NaN;

        [UnityTest, Order(1)]
        public IEnumerator TRKCAP01_trick_entry_store_path()
        {
            Assert.IsTrue(probe.W3Drive("w3:none"));
            Assert.IsTrue(probe.W3Drive("setup:trick"), "store trick entry (ToggleTrickMode) refused");
            int f = 0; while (f < 120 && probe.W3Sample().mode != 6) { ProbeUnpause.Run("TRK-CAP-01 trick_entry"); f++; yield return null; }   // Mode.Trick = 6
            var s = probe.W3Sample(); bool tm = F("trickMode") is bool b && b;
            Debug.Log($"[W3PROBE] TRK-CAP-01 trick_entry mode={s.mode} trickMode={tm} frames={f} pass={s.trickPass} clock={s.trickClock:0.0} {(s.mode == 6 && tm ? "PASS" : "FAIL")}");
            Assert.AreEqual(6, s.mode, "trick mode not entered within 120 frames (store path setup:trick)");
            Assert.IsTrue(tm, "trickMode flag false after entry");
        }

        [UnityTest, Order(2), Timeout(900000)]
        public IEnumerator TRKCAP01_K3_K4_ramp_trunk_jump_pose_ON_scoped()
        {
            var rows = new List<string[]>();
            yield return Jump("w3:jump_pose", 0.87f, "k3k4_pose_on", rows);
            probe.W3Drive("w3:none");   // scoped: back to OFF for the rest of this test run
            Csv("trkcap01-k3k4-pose-on.csv", rows);
            var ramp = rows.FindAll(r => r[5] == "2"); Assert.IsNotEmpty(ramp, "no JPhase.Ramp frames captured");
            string[] K(float tau) { string[] best = null; float bd = 9f; foreach (var r in ramp) { float d = Mathf.Abs(P(r[7]) - tau); if (d < bd) { bd = d; best = r; } } return best; }
            foreach (var (name, tau, lo, hi) in new[] { ("K3", 0.67f, 41f, 41f), ("K4", 1.00f, 41f, 49f) })
            {
                var r = K(tau); float pitch = P(r[9]), tgt = P(r[10]), rd = P(r[12]), bones = P(r[13]);
                int sign = Mathf.Abs(pitch - (tgt + rd)) <= Mathf.Abs(pitch - (tgt - rd)) ? +1 : -1;   // +1: local = world + ramp (store Jump.cs:644), -1: local = world - ramp (spec 3.1)
                bool okT = !float.IsNaN(tgt) && tgt >= lo - 2f && tgt <= hi + 2f, okB = !float.IsNaN(bones) && bones >= lo - 2f && bones <= hi + 2f;
                Debug.Log($"[W3PROBE] TRK-CAP-01 {name} tau={r[7]} ramp_deg={N(rd)} ramp_sign={(sign > 0 ? "+1(store: local=world+ramp)" : "-1(spec3.1: local=world-ramp)")} jumpPitch_local={N(pitch)} torso_target_world={N(tgt)} trunk_world_bones={N(bones)} band={lo:0}-{hi:0}(+-2) target={(okT ? "PASS" : "FAIL")} bones={(okB ? "PASS" : "FAIL")} (w3_jump_pose ON scoped to this run)");
            }
        }

        [UnityTest, Order(3), Timeout(1200000)]
        public IEnumerator TRKCAP01_switch_off_jump_pose_baselines()
        {
            var rows = new List<string[]>();
            yield return Jump("w3:none", 0.87f, "off_perfect_pop", rows);
            yield return Jump("w3:none", -1f, "off_no_pop", rows);
            Csv("trkcap01-off-baselines.csv", rows);
            // the 14 PoseTbl-driven OFF baselines (LiveMirror / W3JumpGateTests Inconclusive set), read from the perfect-pop OFF run
            var pp = rows.FindAll(r => r[0] == "off_perfect_pop"); var sb = new StringBuilder("case,quantity,value,source\n");
            List<string[]> ph(string j) => pp.FindAll(r => r[5] == j);
            var ramp = ph("2"); var fl = ph("3"); var land = ph("4");
            string at(List<string[]> L, int col, float frac) => L.Count == 0 ? "nan" : L[Mathf.Clamp(Mathf.RoundToInt(frac * (L.Count - 1)), 0, L.Count - 1)][col];
            sb.Append($"PMJMP01_ramp_1,ramp crouch @tau0.40,{at(ramp, 8, 0.40f)},CrouchForKnee(Lerp(takeoffKneeIn,Out)) Jump.cs:641/644\n");
            sb.Append($"PMJMP01_ramp_2,ramp crouch @lip,{at(ramp, 8, 1f)},Jump.cs:641/644\n");
            for (int i = 1; i <= 9; i++) sb.Append($"flight_upright_{i},flight crouch|pitch @{i / 10f:0.0},{at(fl, 8, i / 10f)}|{at(fl, 9, i / 10f)},FlightPose Jump.cs:716-719\n");
            float minC = float.MaxValue; string tMin = "nan"; foreach (var r in land) { float c = P(r[8]); if (c < minC) { minC = c; tMin = r[6]; } }
            sb.Append($"legacy_landing_dip,landing crouch min @jT,{(land.Count > 0 ? N(minC) : "nan")}@{tMin},Jump.cs:773/776\n");
            float sumP = 0f; foreach (var r in fl) sumP += P(r[9]);
            sb.Append($"Gate3_flight_pitch,flight jumpPitch mean,{(fl.Count > 0 ? N(sumP / fl.Count) : "nan")},Jump.cs:716-719\n");
            sb.Append($"CJ2_parity,landing absorb peak jT|crouch min,{tMin}|{(land.Count > 0 ? N(minC) : "nan")},Jump.cs:771-776 (store PoseTbl, landRecoverSec)\n");
            File.WriteAllText(Path.Combine(outDir, "trkcap01-off-14-baselines.csv"), sb.ToString());
            Debug.Log("[W3PROBE] TRK-CAP-01 off baselines ramp=" + ramp.Count + " flight=" + fl.Count + " landing=" + land.Count + " -> trkcap01-off-14-baselines.csv");
            Assert.IsNotEmpty(ramp, "OFF run: no ramp frames"); Assert.IsNotEmpty(fl, "OFF run: no flight frames"); Assert.IsNotEmpty(land, "OFF run: no landing frames");
        }

        [Test, Order(4)]
        public void TRKCAP01_skierposes_export()
        {
            System.Type sp = null;
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies()) { foreach (var t in SafeTypes(asm)) if (t.Name == "SkierPoses") { sp = t; break; } if (sp != null) break; }
            Assert.IsNotNull(sp, "SkierPoses type not found in the loaded assemblies");
            var sb = new StringBuilder("member,kind,value\n");
            foreach (var f in sp.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)) sb.Append(f.Name).Append(",static_field,").Append(Fmt(f.GetValue(null))).Append('\n');
            object inst = null; try { if (!sp.IsAbstract && sp.GetConstructor(System.Type.EmptyTypes) != null && !typeof(Object).IsAssignableFrom(sp)) inst = System.Activator.CreateInstance(sp); } catch { }
            if (inst != null) foreach (var f in sp.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) sb.Append(f.Name).Append(",default_instance_field,").Append(Fmt(f.GetValue(inst))).Append('\n');
            var ck = sp.GetMethod("CrouchForKnee", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(float) }, null);
            if (ck != null) for (int k = 60; k <= 180; k += 5) sb.Append("CrouchForKnee(").Append(k).Append("),method,").Append(Fmt(ck.Invoke(null, new object[] { (float)k }))).Append('\n');
            File.WriteAllText(Path.Combine(outDir, "trkcap01-skierposes-values.csv"), sb.ToString());
            Debug.Log("[W3PROBE] TRK-CAP-01 SkierPoses export type=" + sp.FullName + " -> trkcap01-skierposes-values.csv");
        }
        static IEnumerable<System.Type> SafeTypes(Assembly a) { try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return System.Array.FindAll(e.Types, t => t != null); } }
        static string Fmt(object o)
        {
            if (o == null) return "null"; if (o is float fv) return fv.ToString("R", Inv);
            if (o is System.Collections.IEnumerable en && !(o is string)) { var l = new List<string>(); foreach (var x in en) l.Add(Fmt(x)); return "\"[" + string.Join(";", l) + "]\""; }
            var t = o.GetType(); if (!t.IsPrimitive && !t.IsEnum && t != typeof(string) && !t.IsSubclassOf(typeof(Object)))
            { var l = new List<string>(); foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public)) l.Add(f.Name + "=" + Fmt(f.GetValue(o))); if (l.Count > 0) return "\"{" + string.Join(";", l) + "}\""; }
            return "\"" + System.Convert.ToString(o, Inv).Replace("\"", "'") + "\"";
        }
    }
}
