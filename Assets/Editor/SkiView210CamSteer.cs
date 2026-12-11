using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>210 close-chase steering-feel verify. Records an autopilot input tape, then replays it
/// in high chase and close chase. Editor-only. Never -nographics.
/// Run: -executeMethod SkiView210CamSteer.Verify</summary>
public static class SkiView210CamSteer
{
    public const string OutDir = @"C:\Users\BHeus\SWLM-Archives-inbox\r6b23\build210final";
    const float Fixed = 1f / 60f;

    public static void Verify()
    {
        Directory.CreateDirectory(OutDir);
        int prevSki = SkiView.SkiViewGame.SetupSki, prevBind = SkiView.SkiViewGame.SetupBinding;
        int prevRope = SkiView.SkiViewGame.SetupRope, prevMph = SkiView.SkiViewGame.SetupMph;
        var lakes = new List<string> { "skiview" };
        foreach (var id in SkiViewBuilder.LAKES)
            if (File.Exists(id == "skiview" ? SkiViewBuilder.SCENE : SkiViewBuilder.LakeScenePath(id)))
                lakes.Add(id);
        var report = new StringBuilder();
        int runs = 0, fail = 0, falls = 0;
        try
        {
            foreach (var id in lakes)
            {
                string sp = id == "skiview" ? SkiViewBuilder.SCENE : SkiViewBuilder.LakeScenePath(id);
                if (!File.Exists(sp)) { report.AppendLine("SKIP lake " + id + " (no scene)"); continue; }
                foreach (int mph in new[] { 34, 36 })
                {
                    runs++;
                    if (!RunCase(id, sp, mph, report, ref falls)) fail++;
                }
            }
        }
        finally
        {
            SkiView.SkiViewGame.SaveSetup(prevSki, prevBind, prevRope, prevMph);
        }
        string path = Path.Combine(OutDir, "camsteer-210-verify.txt");
        string head = $"camsteer-210 verify runs={runs} mismatches={fail} close-falls={falls}\n";
        File.WriteAllText(path, head + report);
        Debug.Log("[SkiView] 210 cam-steer " + head + " wrote " + path + "\n" + report);
        if (Application.isBatchMode) EditorApplication.Exit(fail == 0 && falls == 0 ? 0 : 3);
    }

    static bool RunCase(string id, string scenePath, int mph, StringBuilder report, ref int falls)
    {
        var tape = new List<float>(64 * 1024);
        var rec = Play(null, tape, SkiView.SkiViewGame.CamMode.SkierChase, id, scenePath, mph, true);
        var high = Play(tape, null, SkiView.SkiViewGame.CamMode.SkierChase, id, scenePath, mph, false);
        var close = Play(tape, null, SkiView.SkiViewGame.CamMode.CloseChase, id, scenePath, mph, false);
        bool evOk = rec.events.SequenceEqual(high.events) && rec.events.SequenceEqual(close.events);
        bool passOk = rec.passes == high.passes && rec.passes == close.passes;
        bool fallOk = !close.fallen && close.fallen == high.fallen && close.fallen == rec.fallen;
        if (close.fallen && !high.fallen) falls++;
        bool ok = evOk && passOk && fallOk && rec.ropeN >= 9 && high.ropeN >= 9 && close.ropeN >= 9;
        report.AppendLine($"--- {id} {mph} mph tape={tape.Count} steps sim={rec.simT:0.00}s ropes={rec.ropeN}/{high.ropeN}/{close.ropeN} ---");
        report.AppendLine("record passes: " + rec.passes);
        report.AppendLine("high    passes: " + high.passes);
        report.AppendLine("close   passes: " + close.passes);
        report.AppendLine("events record/high/close: " + rec.events.Count + "/" + high.events.Count + "/" + close.events.Count + " match=" + evOk);
        if (!evOk)
        {
            if (!rec.events.SequenceEqual(high.events)) report.AppendLine("DIFF record vs high:\n" + Diff(rec.events, high.events));
            if (!rec.events.SequenceEqual(close.events)) report.AppendLine("DIFF record vs close:\n" + Diff(rec.events, close.events));
        }
        report.AppendLine($"yaw-err-at-edge-change deg: old-rope-vs-high  max={rec.yawOldMax:0.00} mean={rec.yawOldMean:0.00}  new-close-vs-high  max={close.yawNewMax:0.00} mean={close.yawNewMean:0.00}");
        report.AppendLine(ok ? "OK identical edge-change timing and pass outcomes, zero close-chase falls" : "FAIL");
        Debug.Log($"[SkiView] 210 cam-steer case {id} {mph} ok={ok} ropes={close.ropeN} ev={evOk} falls={close.fallen}");
        return ok;
    }

    struct Result
    {
        public List<string> events;
        public string passes;
        public bool fallen;
        public int ropeN;
        public float simT, yawOldMax, yawOldMean, yawNewMax, yawNewMean;
    }

    static Result Play(List<float> tapeIn, List<float> tapeOut, SkiView.SkiViewGame.CamMode cam, string id, string scenePath, int mph, bool record)
    {
        EditorSceneManager.OpenScene(scenePath);
        SkiView.SkiViewGame.SaveSetup(SkiView.SkiViewGame.SetupSki, 0, mph);
        var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
        g.autopilot = record;
        g.Init();
        g.SetCamera(cam);
        g.cameraFollow = true;
        g.autopilot = record;
        var ev = new List<string>();
        var passLog = new StringBuilder();
        int prevPass = g.passes, skippedAt = -1, ropeN = 0;
        float prevLean = g.sim.lean, prevTh = g.sim.theta;
        int i = 0, cap = 60 * 60 * 8;
        float yawOldSum = 0, yawNewSum = 0, yawOldMax = 0, yawNewMax = 0; int yawN = 0;
        bool fallen = false;
        while (i < cap)
        {
            if (g.RopeChoiceOpen) g.ChooseRope(true);
            if ((g.mode == SkiView.SkiViewGame.Mode.Turn || g.mode == SkiView.SkiViewGame.Mode.Sink) && g.passes > 0 && !g.RopeChoicePending && skippedAt != g.passes)
            {
                g.SkipToSetup();
                skippedAt = g.passes;
            }
            if (g.mode == SkiView.SkiViewGame.Mode.Fallen)
            {
                ev.Add(Evt(g, "fall"));
                passLog.Append("FALL " + g.sim.message + " rope=" + g.sim.ropeIndex + " buoys=" + g.sim.passBuoys.ToString("0.#") + "; ");
                fallen = true;
                break;
            }
            if (!record)
            {
                if (tapeIn == null || i >= tapeIn.Count) break;
                g.FeedSteer(tapeIn[i]);
            }
            bool vis = (i % 15) == 0;
            g.SimulateFor(Fixed, vis);
            if (record) tapeOut.Add(g.LastSteer);

            if (g.mode == SkiView.SkiViewGame.Mode.Pass)
            {
                if (Mathf.Sign(g.sim.lean) != Mathf.Sign(prevLean) && Mathf.Abs(g.sim.lean) > 0.08f && Mathf.Abs(prevLean) > 0.08f)
                    ev.Add(Evt(g, "lean_flip"));
                if (Mathf.Sign(g.sim.theta) != Mathf.Sign(prevTh) && prevTh != 0f)
                    ev.Add(Evt(g, "theta_flip"));
                if (vis) SampleYaw(g, ref yawOldSum, ref yawNewSum, ref yawOldMax, ref yawNewMax, ref yawN);
            }
            if (g.passes > prevPass)
            {
                var r = g.sim.last;
                ropeN++;
                passLog.Append(SkiView.SkierSim.ROPE_LABEL[r.rope] + " " + (r.clean ? "clean " : "") + SkiView.SkierSim.Fmt(r.buoys) + " why=" + (r.why ?? "") + "; ");
                ev.Add($"pass_end t={g.simTime:0.000} rope={r.rope} buoys={r.buoys:0.00} clean={(r.clean ? 1 : 0)} why={r.why}");
                if (r.rope >= 8) { prevLean = g.sim.lean; prevTh = g.sim.theta; prevPass = g.passes; break; }
            }
            prevLean = g.sim.lean; prevTh = g.sim.theta; prevPass = g.passes;
            i++;
        }
        return new Result
        {
            events = ev, passes = passLog.ToString(), fallen = fallen, ropeN = ropeN, simT = g.simTime,
            yawOldMax = yawOldMax, yawOldMean = yawN > 0 ? yawOldSum / yawN : 0,
            yawNewMax = yawNewMax, yawNewMean = yawN > 0 ? yawNewSum / yawN : 0
        };
    }

    static void SampleYaw(SkiView.SkiViewGame g, ref float oldSum, ref float newSum, ref float oldMax, ref float newMax, ref int n)
    {
        Vector3 boat = g.BoatFwd; boat.y = 0f;
        if (boat.sqrMagnitude < 1e-6f) return;
        boat.Normalize();
        Vector3 tow = g.boatTow != null ? g.boatTow.position : g.BoatPos;
        Vector3 rope = tow - g.SkierPos; rope.y = 0f;
        if (rope.sqrMagnitude < 1e-6f) return;
        rope.Normalize();
        float oldErr = Mathf.Abs(Vector3.SignedAngle(boat, rope, Vector3.up));
        Vector3 look = g.cam != null ? g.cam.transform.forward : boat; look.y = 0f;
        if (look.sqrMagnitude < 1e-6f) look = boat; else look.Normalize();
        float newErr = Mathf.Abs(Vector3.SignedAngle(boat, look, Vector3.up));
        oldSum += oldErr; newSum += newErr; n++;
        if (oldErr > oldMax) oldMax = oldErr;
        if (newErr > newMax) newMax = newErr;
    }

    static string Evt(SkiView.SkiViewGame g, string kind)
        => $"{kind} t={g.simTime:0.000} rope={g.sim.ropeIndex} buoy={g.sim.nextBuoy} lean={g.sim.lean:0.000} theta={g.sim.theta:0.000} lat={g.sim.Lateral:0.000}";

    static string Diff(List<string> a, List<string> b)
    {
        int n = Mathf.Max(a.Count, b.Count);
        var sb = new StringBuilder();
        int shown = 0;
        for (int i = 0; i < n && shown < 12; i++)
        {
            string x = i < a.Count ? a[i] : "<missing>";
            string y = i < b.Count ? b[i] : "<missing>";
            if (x != y) { sb.AppendLine("  A " + x); sb.AppendLine("  B " + y); shown++; }
        }
        return sb.ToString();
    }
}
