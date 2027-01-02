using UnityEngine;
using System.Collections.Generic;

namespace SkiView
{
    /// <summary>6d2n7 ARM/SHOULDER (Diego, Justin 6d2n6 verdict c1b60443: f7 deep lean + f7 right forearm 0.77). Offline evidence: 6d2n6-work/rig sim7.py/run8.py (LBS on Nora body ef9fc417,
    ///   6d2n6-as-built skinning = ARMTWIST mids + ARMDELT full slerp K .5; frames f7 y110, f54 y106, f1 f1face, mo1 f47/f82/f86/f118). Runs AFTER SkierArmFix6n6 (called at the end of its After()).
    /// ELBTIGHT (SKIVIEW_SKIN6N7_ELBTIGHT, default 1; _T1 default 0.15): Nora's elbow ramp leaves upper-arm-chain weight far down the forearm (Arm 0.36 @ t .1, 0.15 @ t .3,
    ///   0.07 @ t .5 of ForeArm->Hand), so at 99 deg elbow flex those verts are dragged toward the upper arm (forearm ring 0.47-0.77). Forearm side only (t > 0): Arm-chain
    ///   weight (Arm, DeltoidHelper, ua0/ua1) x (1 - smoothstep(0, T1, t)), row renormalised so the removed mass follows the vertex's own ForeArm/twist-mid split.
    ///   Sim: f7 R pinch 0.77 -> 1.00, f1 R 0.67 -> 1.01; other frames -0.01..-0.02 (min 0.89); f54 R armpit pen 31 (unchanged).
    /// CLAVLIFT (SKIVIEW_SKIN6N7_CLAVLIFT, default 1; _AMP m default 0.025, _LO/_HI deg default 95/130): runtime corrective blendshape per side on Body_LOD* (bind-space
    ///   push along the bind normal on the clavicle/trap band: clamp01((wShoulder-0.2)/0.4) * clamp01(1 - wArmChain/0.35)), weight = smoothstep(LO, HI, angle(upper arm, torso-down)).
    ///   Fires only with the arm raised (f7 L 133 deg, f1 L 150 deg; all other dumps <= 43 deg -> 0). Sim: f7 L clavicle sink p5 -1.9 -> -0.1 cm, f1 L -1.3 -> -0.1; neck gap stays >= bind.
    /// UASPLIT (SKIVIEW_SKIN6N7_UASPLIT, default 0 = A/B only): two upper-arm helpers ua0/ua1 (children of Shoulder, Arm bind) = swing x twist^0.15 / ^0.55; Arm weight re-split by hats
    ///   over t (Arm->ForeArm) knots .10/.45/.85; also DeltoidHelper swing-only (DELTSW). Sim: f54 R armpit pen 31 -> 11, f7 shoulder max 4.41/4.27 -> 3.74/3.97, BUT the overhead
    ///   L shoulder top folds (f7 L pen 5 -> 15, f1 L 0 -> 22) -> OFF by default; Colin A/B plate.
    /// ARMDELT tripwire: ARMDELT must stay 1 / K 0.5 (6d2n6). Offline f54 R armpit pen must stay <= 32 (now 31; Justin target <= 20 after Nora's armhole notch). Logged at init; a WARNING if tripped.
    /// No renderer, material or draw is added (per-renderer mesh copies of Body/Gloves only; blendshapes on the body copy). Each switch logs its state.</summary>
    public static class SkierArmFix6n7
    {
        static int sw = -1; static bool elbOn, clavOn, uaOn, deltSw, clavLog; static float elbT1 = 0.15f, clavAmp = 0.025f, clavLo = 95f, clavHi = 130f, deltKCached = 0.5f;
        static readonly float[] UaKn = { 0.10f, 0.45f, 0.85f }; const float UA_T0 = 0.15f, UA_T1 = 0.55f;
        static string E(string k) { return System.Environment.GetEnvironmentVariable(k); }
        static float EnvF(string k, float d, float lo, float hi) { float v; return float.TryParse(E(k) ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? Mathf.Clamp(v, lo, hi) : d; }

        static void Switches()
        {
            if (sw >= 0) return; sw = 1;
            elbOn = E("SKIVIEW_SKIN6N7_ELBTIGHT") != "0"; clavOn = E("SKIVIEW_SKIN6N7_CLAVLIFT") != "0"; clavLog = E("SKIVIEW_SKIN6N7_CLAVLOG") == "1"; uaOn = E("SKIVIEW_SKIN6N7_UASPLIT") == "1";
            deltSw = E("SKIVIEW_SKIN6N7_DELTSW") != null ? E("SKIVIEW_SKIN6N7_DELTSW") == "1" : uaOn;
            elbT1 = EnvF("SKIVIEW_SKIN6N7_ELBTIGHT_T1", 0.15f, 0.05f, 0.40f);
            clavAmp = EnvF("SKIVIEW_SKIN6N7_CLAVLIFT_AMP", 0.025f, 0f, 0.05f); clavLo = EnvF("SKIVIEW_SKIN6N7_CLAVLIFT_LO", 95f, 45f, 175f); clavHi = Mathf.Max(clavLo + 1f, EnvF("SKIVIEW_SKIN6N7_CLAVLIFT_HI", 130f, 46f, 180f));
            Debug.Log($"[SkiView] 6d2n7 arm switches ELBTIGHT={(elbOn ? 1 : 0)} T1={elbT1:0.00} CLAVLIFT={(clavOn ? 1 : 0)} amp={clavAmp:0.000}m raise={clavLo:0}..{clavHi:0}deg UASPLIT={(uaOn ? 1 : 0)} (knots .10/.45/.85 twist .15/.55) DELTSW={(deltSw ? 1 : 0)} (SKIVIEW_SKIN6N7_ELBTIGHT/_T1/_CLAVLIFT/_AMP/_LO/_HI/_UASPLIT=1/_DELTSW; =0 turns each off)");
            string ad = E("SKIVIEW_SKIN6N6_ARMDELT"); float k = EnvF("SKIVIEW_SKIN6N6_ARMDELT_K", 0.5f, 0f, 1f); deltKCached = k;
            bool trip = ad == "0" || Mathf.Abs(k - 0.5f) > 1e-3f;
            string msg = $"[SkiView] 6d2n7 armdelt tripwire ARMDELT={(ad == "0" ? 0 : 1)} K={k:0.00} -> {(trip ? "TRIPPED (must be ARMDELT=1 K=0.50; offline f54 R armpit pen limit <= 32)" : "OK")} (offline f54 R armpit pen 31 <= 32 with ELBTIGHT/CLAVLIFT; 11 with UASPLIT; Justin target <= 20 after Nora's armhole notch; Colin's f54 plate is the runtime check)";
            if (trip) Debug.LogWarning(msg); else Debug.Log(msg);
        }

        class Side { public Transform arm, sh, fore, hand, delt, ua0, ua1; public Quaternion armBindLocal; public Vector3 armAx; public int bsIdx = -1; public float lastW = -1f; public float smoothW = -1f; }
        class Rig { public Side L, R; public Transform neck, spine2; public readonly List<SkinnedMeshRenderer> bodies = new List<SkinnedMeshRenderer>(); public readonly List<int[]> bs = new List<int[]>(); }
        static readonly Dictionary<SkierForearmTwist, Rig> rigs = new Dictionary<SkierForearmTwist, Rig>();
        static readonly HashSet<Mesh> done = new HashSet<Mesh>();

        public static void After(SkierForearmTwist ft)
        {
            if (ft == null) return; Switches(); if (!elbOn && !clavOn && !uaOn && !deltSw) return;
            Rig r; if (!rigs.TryGetValue(ft, out r)) { r = Init(ft); rigs[ft] = r; }
            if (r == null) return;
            Drive(r, r.L, 0); Drive(r, r.R, 1);
        }

        static void Drive(Rig r, Side s, int side)
        {
            if (s == null || s.arm == null) return;
            Quaternion d = Quaternion.Inverse(s.armBindLocal) * s.arm.localRotation, swing, twist; SwingTwist(d, s.armAx, out swing, out twist);
            if (uaOn && s.ua0 != null)
            {
                s.ua0.localPosition = s.arm.localPosition; s.ua0.localRotation = s.armBindLocal * swing * Frac(twist, UA_T0);
                s.ua1.localPosition = s.arm.localPosition; s.ua1.localRotation = s.armBindLocal * swing * Frac(twist, UA_T1);
            }
            if (deltSw && s.delt != null)   // overrides 6n6's full slerp (ARMDELT stays ON, K unchanged): swing-only
            {
                float k = deltKCached;
                s.delt.localPosition = s.arm.localPosition; s.delt.localRotation = s.armBindLocal * Quaternion.Slerp(Quaternion.identity, swing, k);
            }
            if (clavOn && r.neck != null && r.spine2 != null && s.fore != null)
            {
                Vector3 u = s.fore.position - s.arm.position, dn = r.spine2.position - r.neck.position;
                float ang = Vector3.Angle(u, dn), rawW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(clavLo, clavHi, ang));
                float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
                if (s.smoothW < 0f) s.smoothW = rawW;
                else if (Mathf.Abs(rawW - s.smoothW) > 0.04f) s.smoothW = Mathf.MoveTowards(s.smoothW, rawW, 6f * dt);
                float w = s.smoothW;
                for (int i = 0; i < r.bodies.Count; i++) { var b = r.bodies[i]; int bi = r.bs[i][side]; if (b != null && bi >= 0) b.SetBlendShapeWeight(bi, 100f * w); }
                if (clavLog && (Mathf.Abs(w - s.lastW) > 0.25f || (w == 0f) != (s.lastW == 0f))) { s.lastW = w; Debug.Log($"[SkiView] 6d2n7 clavlift {(side == 0 ? "L" : "R")} raise={ang:0}deg w={w:0.00}"); }
            }
        }

        static Transform FindT(Transform t, string nm)
        {
            if (t.name == nm || t.name.EndsWith(":" + nm)) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindT(t.GetChild(i), nm); if (r) return r; }
            return null;
        }
        static int Idx(List<Transform> b, Transform t) { return t == null ? -1 : b.IndexOf(t); }
        static Vector3 BP(Matrix4x4 m) { return m.inverse.MultiplyPoint3x4(Vector3.zero); }

        static Rig Init(SkierForearmTwist ft)
        {
            var root = ft.animator ? ft.animator.transform : ft.transform; var r = new Rig();
            r.neck = FindT(root, "Neck"); r.spine2 = FindT(root, "Spine2");
            r.L = MakeSide(root, "Left", "L"); r.R = MakeSide(root, "Right", "R");
            int nE = 0, nC = 0, nU = 0;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.sharedMesh == null) continue;
                bool body = smr.name.Contains("Body_LOD"), glove = smr.name.Contains("Gloves_LOD");
                if (!body && !glove) continue;
                if (!smr.sharedMesh.isReadable) { Debug.LogWarning("[SkiView] 6d2n7 arm: " + smr.name + " mesh not readable -> skipped"); continue; }
                int e, c, u; var bsi = Patch(smr, r, body, out e, out c, out u); nE += e; nC += c; nU += u;
                if (body && bsi != null) { r.bodies.Add(smr); r.bs.Add(bsi); }
                Debug.Log($"[SkiView] 6d2n7 arm {smr.name} mesh={smr.sharedMesh.name}: elbTight={e} clavVerts={c} uaSplit={u} blendshapes L={(bsi != null ? bsi[0] : -1)} R={(bsi != null ? bsi[1] : -1)}");
            }
            Debug.Log($"[SkiView] 6d2n7 arm init elbTight={nE} clavVerts={nC} uaSplit={nU} bodies={r.bodies.Count} neck={(r.neck ? 1 : 0)} spine2={(r.spine2 ? 1 : 0)} ua L={(r.L != null && r.L.ua0 ? 1 : 0)} R={(r.R != null && r.R.ua0 ? 1 : 0)}");
            return r;
        }

        static Side MakeSide(Transform root, string S, string s)
        {
            var d = new Side(); d.arm = FindT(root, S + "Arm"); if (d.arm == null) return null;
            d.sh = d.arm.parent; d.fore = FindT(root, S + "ForeArm"); d.hand = FindT(root, S + "Hand"); d.delt = FindT(root, "DeltoidHelper_" + s);
            return d;
        }

        static int[] Patch(SkinnedMeshRenderer smr, Rig r, bool body, out int nE, out int nC, out int nU)
        {
            nE = 0; nC = 0; nU = 0;
            var src = smr.sharedMesh; if (done.Contains(src)) return null;
            var bones = new List<Transform>(smr.bones); var bp = new List<Matrix4x4>(src.bindposes);
            if (bones.Count != bp.Count) { Debug.LogWarning("[SkiView] 6d2n7 arm " + smr.name + ": bones/bindposes mismatch -> skipped"); return null; }
            var bw = src.boneWeights; var v = src.vertices; var nrm = src.normals; bool wChanged = false, bAdded = false;
            var bw0 = (BoneWeight[])bw.Clone();   // CLAVLIFT mask uses the pre-6n7 weights
            var deltaL = (clavOn && body) ? new Vector3[v.Length] : null; var deltaR = deltaL != null ? new Vector3[v.Length] : null;
            int sideI = 0;
            foreach (var d in new[] { r.L, r.R })
            {
                int si = sideI++; if (d == null) continue;
                int iA = Idx(bones, d.arm), iS = Idx(bones, d.sh), iF = Idx(bones, d.fore), iH = Idx(bones, d.hand), iD = Idx(bones, d.delt);
                if (iA < 0 || iF < 0) continue;
                d.armBindLocal = iS >= 0 ? (bp[iS] * bp[iA].inverse).rotation : d.arm.localRotation;
                Vector3 PA = BP(bp[iA]), PF = BP(bp[iF]), PH = iH >= 0 ? BP(bp[iH]) : PF + (PF - PA) * 0.8f;
                if (d.fore.parent == d.arm) d.armAx = d.fore.localPosition.normalized; else d.armAx = (Quaternion.Inverse(bp[iA].inverse.rotation) * (PF - PA)).normalized;
                int i0 = -1, i1 = -1;
                if (uaOn && iS >= 0)
                {
                    if (d.ua0 == null) { d.ua0 = Helper(d.sh, d.arm.name + "_ua0_6n7", d.arm.localPosition, d.armBindLocal); d.ua1 = Helper(d.sh, d.arm.name + "_ua1_6n7", d.arm.localPosition, d.armBindLocal); }
                    i0 = bones.Count; bones.Add(d.ua0); bp.Add(bp[iA]); i1 = bones.Count; bones.Add(d.ua1); bp.Add(bp[iA]); bAdded = true;
                    Vector3 ax = PF - PA; float l2 = ax.sqrMagnitude;
                    for (int k = 0; k < bw.Length && l2 > 1e-8f; k++)
                    {
                        float t = Vector3.Dot(v[k] - PA, ax) / l2; if (t <= -0.6f || t >= 1.2f) continue;
                        var acc = Acc(bw[k]); float m; if (!acc.TryGetValue(iA, out m) || m < 1e-5f) continue;
                        acc.Remove(iA); int[] ch = { i0, i1, iA };
                        for (int c = 0; c < 3; c++) { float h = Hat3(t, c); if (h <= 0f) continue; float x; acc.TryGetValue(ch[c], out x); acc[ch[c]] = x + m * h; }
                        bw[k] = Top4(acc); nU++; wChanged = true;
                    }
                }
                if (elbOn)
                {
                    Vector3 ax = PH - PF; float l2 = ax.sqrMagnitude;
                    for (int k = 0; k < bw.Length && l2 > 1e-8f; k++)
                    {
                        float t = Vector3.Dot(v[k] - PF, ax) / l2; if (t <= 0f || t > 1.2f) continue;
                        var acc = Acc(bw[k]); float keep = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / elbT1)); bool hit = false;
                        foreach (int b in new[] { iA, iD, i0, i1 }) { float x; if (b >= 0 && acc.TryGetValue(b, out x) && x > 0f) { acc[b] = x * keep; hit = true; } }
                        if (!hit) continue;
                        float s = 0f; foreach (var kv in acc) s += kv.Value; if (s < 1e-6f) { acc.Clear(); acc[iF] = 1f; }
                        bw[k] = Top4(acc); nE++; wChanged = true;
                    }
                }
                if (deltaL != null && iS >= 0 && nrm != null && nrm.Length == v.Length)
                {
                    var dl = si == 0 ? deltaL : deltaR;
                    for (int k = 0; k < v.Length; k++)
                    {
                        var a0 = Acc(bw0[k]); float ws, wa = 0f, x; a0.TryGetValue(iS, out ws); if (ws < 0.2f) continue;
                        if (a0.TryGetValue(iA, out x)) wa += x; if (iD >= 0 && a0.TryGetValue(iD, out x)) wa += x;
                        float m = Mathf.Clamp01((ws - 0.2f) / 0.4f) * Mathf.Clamp01(1f - wa / 0.35f); if (m <= 0f) continue;
                        dl[k] = nrm[k] * (clavAmp * m); nC++;
                    }
                }
            }
            if (!wChanged && !bAdded && nC == 0) return null;
            // per-renderer copy: reuse 6n6's per-renderer instance in place, else instantiate (imported asset untouched)
            var saved = new float[src.blendShapeCount]; for (int i = 0; i < saved.Length; i++) saved[i] = smr.GetBlendShapeWeight(i);
            Mesh mesh = src.name.EndsWith("_arm6n6") ? src : Object.Instantiate(src); if (mesh != src) mesh.name = src.name + "_arm6n7";
            mesh.bindposes = bp.ToArray(); if (wChanged) mesh.boneWeights = bw;
            int[] bsi = null;
            if (nC > 0)
            {
                bsi = new[] { -1, -1 };
                if (mesh.GetBlendShapeIndex("clavlift6n7_L") < 0) mesh.AddBlendShapeFrame("clavlift6n7_L", 100f, deltaL, null, null);
                if (mesh.GetBlendShapeIndex("clavlift6n7_R") < 0) mesh.AddBlendShapeFrame("clavlift6n7_R", 100f, deltaR, null, null);
                bsi[0] = mesh.GetBlendShapeIndex("clavlift6n7_L"); bsi[1] = mesh.GetBlendShapeIndex("clavlift6n7_R");
            }
            smr.sharedMesh = null; smr.sharedMesh = mesh; smr.bones = bones.ToArray();
            for (int i = 0; i < saved.Length; i++) smr.SetBlendShapeWeight(i, saved[i]);   // restore e.g. armpitR211's weight after the reassign
            done.Add(mesh);
            return bsi;
        }

        static Transform Helper(Transform parent, string nm, Vector3 lp, Quaternion lr)
        {
            var ex = parent.Find(nm); if (ex) return ex;
            var g = new GameObject(nm).transform; g.SetParent(parent, false); g.localPosition = lp; g.localRotation = lr; g.localScale = Vector3.one; return g;
        }
        static float Hat3(float t, int c)
        {
            if (c == 0) return t <= UaKn[0] ? 1f : (t >= UaKn[1] ? 0f : (UaKn[1] - t) / (UaKn[1] - UaKn[0]));
            if (c == 2) return t >= UaKn[2] ? 1f : (t <= UaKn[1] ? 0f : (t - UaKn[1]) / (UaKn[2] - UaKn[1]));
            if (t <= UaKn[0] || t >= UaKn[2]) return 0f; return t <= UaKn[1] ? (t - UaKn[0]) / (UaKn[1] - UaKn[0]) : (UaKn[2] - t) / (UaKn[2] - UaKn[1]);
        }
        static void SwingTwist(Quaternion q, Vector3 axis, out Quaternion swing, out Quaternion twist)
        {
            Vector3 p = Vector3.Project(new Vector3(q.x, q.y, q.z), axis); twist = new Quaternion(p.x, p.y, p.z, q.w);
            float n = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (n < 1e-6f) twist = Quaternion.identity; else twist = new Quaternion(twist.x / n, twist.y / n, twist.z / n, twist.w / n);
            swing = q * Quaternion.Inverse(twist);
        }
        static Quaternion Frac(Quaternion q, float k) { float a; Vector3 ax; q.ToAngleAxis(out a, out ax); if (a > 180f) a -= 360f; return float.IsNaN(ax.x) ? Quaternion.identity : Quaternion.AngleAxis(a * k, ax); }
        static Dictionary<int, float> Acc(BoneWeight w)
        {
            var a = new Dictionary<int, float>(4); float x;
            if (w.weight0 > 0f) { a.TryGetValue(w.boneIndex0, out x); a[w.boneIndex0] = x + w.weight0; }
            if (w.weight1 > 0f) { a.TryGetValue(w.boneIndex1, out x); a[w.boneIndex1] = x + w.weight1; }
            if (w.weight2 > 0f) { a.TryGetValue(w.boneIndex2, out x); a[w.boneIndex2] = x + w.weight2; }
            if (w.weight3 > 0f) { a.TryGetValue(w.boneIndex3, out x); a[w.boneIndex3] = x + w.weight3; }
            return a;
        }
        static BoneWeight Top4(Dictionary<int, float> acc)
        {
            var bi = new int[4]; var ww = new float[4];
            foreach (var kv in acc) { float x = kv.Value; if (x <= ww[3]) continue; int j = 3; while (j > 0 && x > ww[j - 1]) { ww[j] = ww[j - 1]; bi[j] = bi[j - 1]; j--; } ww[j] = x; bi[j] = kv.Key; }
            float s = ww[0] + ww[1] + ww[2] + ww[3]; if (s < 1e-6f) s = 1f;
            return new BoneWeight { boneIndex0 = bi[0], weight0 = ww[0] / s, boneIndex1 = bi[1], weight1 = ww[1] / s, boneIndex2 = bi[2], weight2 = ww[2] / s, boneIndex3 = bi[3], weight3 = ww[3] / s };
        }
    }
}
