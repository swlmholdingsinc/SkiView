using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using SkiView;

/// <summary>b9 scoring regression + b10.21 short-line ladder.
/// Autopilot must clear every rope, 15–43 OFF (AP-RETUNE v2: 38+ is required, no longer INFO). Run: unity_run.sh SkiViewScoringTest.Run</summary>
public static class SkiViewScoringTest
{
    enum Force { None, MissBall3, MissEntry, MissExit, MissExitLeft, CutAt }

    struct Out { public float buoys; public bool done; public string why; public float[] ballX; public float maxReach; public float entryX, exitX; public bool entryMissed; public float cleanBuoys; }

    static Out RunPass(int rope, Force f, float v = 15.2f, float cutZ = 0f, int side = -1)
    {
        var s = new SkierSim { ropeIndex = rope, ropeM = SkierSim.ROPE_M[rope], theta = 0.05f };
        const float dt = 1f / 120f;
        float boatZ = 70f; var bx = new List<float>(); float maxR = 0f;
        s.BeginPass();
        if (f == Force.MissExit) s.testExitX = 6f;
        if (f == Force.MissExitLeft) s.testExitX = -6f;
        for (int k = 0; k < 120 * 40 && !s.fallen && !s.passDone; k++)
        {
            s.apBoatV = v;   // AP-RETUNE v2: as SkiViewGame drives it
            float steer = s.AutoSteer(true);
            float zs = boatZ + s.Behind;
            if (f == Force.MissEntry && zs > -2f) steer = Mathf.Clamp(-0.5f * (4f - s.Lateral), -1f, 1f);
            // 209: a touch player's gate shot - hold wide on 'side', then a full binary cut across at z = cutZ (m before the gate line)
            if (f == Force.CutAt && !s.gatesCleared && !s.entryMissed) { float tgt = zs > cutZ ? side * 8f : -side * 12f; float err = tgt - s.Lateral; steer = Mathf.Abs(err) < 0.8f ? 0f : (err > 0 ? -1f : 1f); }
            if (f == Force.MissBall3 && s.nextBuoy == 2) steer = Mathf.Clamp(-0.5f * (0f - s.Lateral), -1f, 1f);
            s.Step(dt, steer, 1f);
            boatZ -= v * dt;
            int nb = s.nextBuoy; float pz = s.z;
            s.CheckCourse(s.Lateral, boatZ + s.Behind);
            if (nb < 6 && pz >= SkierSim.BuoyZ(nb) && s.z < SkierSim.BuoyZ(nb) && s.gatesCleared) bx.Add(s.x * Mathf.Sign(SkierSim.BuoyX(nb)));
            maxR = Mathf.Max(maxR, Mathf.Abs(s.Lateral));
            if (boatZ + s.Behind < SkierSim.EXIT_Z - 20f) break;
        }
        var fin = s.Finish(s.passDone);   // the one PassResult the banner, results screen, leaderboard and rope ladder read
        return new Out { buoys = s.passBuoys, done = s.passDone, why = s.message, ballX = bx.ToArray(), maxReach = maxR, entryX = s.entryX, exitX = s.exitX, entryMissed = s.entryMissed, cleanBuoys = fin.clean ? fin.buoys : -fin.buoys };
    }

    public static void Run()
    {
        int fails = 0;
        void Check(bool ok, string what) { Debug.Log($"[ScoreTest] {(ok ? "PASS" : "FAIL")} {what}"); if (!ok) fails++; }
        var sb = new StringBuilder();
        sb.AppendLine("# b10.21 short-line ladder (autopilot @ 34 mph)");
        sb.AppendLine("| Rope | PhysMul | GateExtra | BuoyGrace | Need | Autopilot | Buoys | MaxReach |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (int rope in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 })
        {
            var probe = new SkierSim { ropeIndex = rope };
            float mul = probe.RopePhysicsMul(), gate = probe.GateExtraM(), need = probe.BuoyClearNeed();
            float grace = SkierSim.BUOY_OFFSET - need;
            var o = RunPass(rope, Force.None);
            int rounded = 0; foreach (var x in o.ballX) { if (x >= need) rounded++; else break; }
            // AP-RETUNE v2 (Nov 10): every rope must run a full autopilot pass, 38-43 OFF included (was: 38+ INFO only, "cliff OK if fail")
            Check(o.done, $"{SkierSim.ROPE_LABEL[rope]} autopilot full pass (required 15-43 OFF): buoys={o.buoys:0.0} · {o.why}");
            Check(Mathf.Floor(o.buoys) <= rounded + 1e-3f || !o.done,
                $"{SkierSim.ROPE_LABEL[rope]} judge: {o.buoys:0.0} buoys, full={o.done}, ball x [{string.Join(", ", System.Array.ConvertAll(o.ballX, x => x.ToString("0.00")))}], max |x| {o.maxReach:0.00} · {o.why}");
            sb.AppendLine($"| {SkierSim.ROPE_LABEL[rope]} | {mul:0.00} | {gate:0.00} | {grace:0.00} | {need:0.00} | {(o.done ? "FULL" : "fail")} | {o.buoys:0.0} | {o.maxReach:0.00} |");
        }
        foreach (int rope in new[] { 6, 7 })
        {
            var m = RunPass(rope, Force.MissBall3); Check(!m.done && m.buoys <= 2.0f + 1e-3f, $"{SkierSim.ROPE_LABEL[rope]} forced miss of ball 3: {m.buoys:0.0} (want <= 2.0, no full pass) · {m.why}");
            var g = RunPass(rope, Force.MissEntry); Check(!g.done && g.buoys == 0f, $"{SkierSim.ROPE_LABEL[rope]} entry gate missed (4 m wide): {g.buoys:0.0} (want 0) · {g.why}");
            var e = RunPass(rope, Force.MissExit); Check(!e.done, $"{SkierSim.ROPE_LABEL[rope]} exit gate missed (6 m wide): {e.buoys:0.0}, full={e.done} (want no full pass) · {e.why}");
        }
        // 209 gate judging (IWWF 8.08(b) / 8.09(d), AWSA 10.08B / 10.01A): judged on the gate line, ±1.25 m (centre of the gate buoy).
        foreach (float v in new[] { 15.2f, 16.1f })   // 34 and 36 mph
        foreach (int rope in new[] { 0, 2, 5 })   // 15, 28, 38 OFF
        {
            string lab = $"{SkierSim.ROPE_LABEL[rope]} {v * 2.23694f:0} mph";
            var cl = RunPass(rope, Force.None, v); Check(cl.done && cl.buoys >= 5.99f && Mathf.Abs(cl.entryX) <= 1.25f && Mathf.Abs(cl.exitX) <= 1.25f && cl.cleanBuoys >= 5.99f,
                $"{lab} clean autopilot pass: {cl.buoys:0.0} full={cl.done} entry x {cl.entryX:0.00} exit x {cl.exitX:0.00} (want 6, full, both inside ±1.25) · {cl.why}");
            var g = RunPass(rope, Force.MissEntry, v); Check(!g.done && g.buoys == 0f && g.entryMissed && g.why.StartsWith("Missed entry gate"), $"{lab} entry gate missed right: {g.buoys:0.0} x {g.entryX:0.00} (want 0, pass over) · {g.why}");
            var xr = RunPass(rope, Force.MissExit, v); Check(!xr.done && Mathf.Abs(xr.buoys - 6f) < 0.01f && xr.exitX > 1.25f && xr.cleanBuoys < 0f && xr.why.StartsWith("Missed exit gate (right)"),
                $"{lab} exit missed right: {xr.buoys:0.0} x {xr.exitX:0.00} full={xr.done} (want 6, not a full pass, no rope shortening) · {xr.why}");
            var xl = RunPass(rope, Force.MissExitLeft, v); Check(!xl.done && Mathf.Abs(xl.buoys - 5.5f) < 0.01f && xl.exitX < -1.25f && xl.why.StartsWith("Missed exit gate (left)"),
                $"{lab} exit missed left: {xl.buoys:0.0} x {xl.exitX:0.00} full={xl.done} (want 5.5, not a full pass) · {xl.why}");
            int made = 0, missed = 0, wrong = 0;
            foreach (int side in new[] { -1, 1 }) for (float cz = -6f; cz <= 30f; cz += 1.5f)
            {
                var h = RunPass(rope, Force.CutAt, v, cz, side); if (float.IsNaN(h.entryX)) continue;
                bool inside = Mathf.Abs(h.entryX) <= 1.25f; if (inside == h.entryMissed) wrong++;
                if (h.entryMissed) { missed++; if (h.buoys != 0f || h.done) wrong++; } else made++;
            }
            Check(wrong == 0 && made > 0 && missed > 0, $"{lab} binary gate shots (both sides, cut -6..30 m): made {made}, missed {missed}, judged against the line wrongly {wrong} (want 0)");
        }
        var c = RunPass(2, Force.None); Check(c.done && c.buoys >= 5.99f, $"28 OFF autopilot runs a full pass: {c.buoys:0.0} full={c.done}");
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Screens/polish"));
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, "b10.21_shortline_ladder.md"), sb.ToString());
        Debug.Log($"[ScoreTest] wrote Screens/polish/b10.21_shortline_ladder.md · {fails} failure(s)");
        if (Application.isBatchMode) EditorApplicationExit(fails);
    }
    static void EditorApplicationExit(int fails) => UnityEditor.EditorApplication.Exit(fails == 0 ? 0 : 3);
}
