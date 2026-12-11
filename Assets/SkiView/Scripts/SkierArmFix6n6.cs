using UnityEngine;
using System.Collections.Generic;

namespace SkiView
{
    /// <summary>6d2n6 ARM (Diego, Justin 6d2n5 verdict A1 + Scott "forearm to the glove"). Offline evidence: 6d2n6-work/rig (lbs.py / sim6.py on body de6dcdda + gear e8703693).
    /// Root cause A1: TWISTSYNC6N puts the whole hand-vs-ForeArm roll (140-175 deg at f7/f54/mo1) on forearm_twist, and body AND glove cuff skin ramp straight
    ///   ForeArm(0) -> forearm_twist(R) over t 0.35..0.95, so mid-ramp rings collapse to cos(R/2): sim ring radius 0.16-0.37 of bind (candy wrap).
    /// ARMTWIST (SKIVIEW_SKIN6N6_ARMTWIST, default 1): two runtime mid-twist bones per side (children of ForeArm, same bind frame as forearm_twist) at 1/3 and 2/3
    ///   of the twist bone's roll; the ForeArm+twist weight mass of body and glove verts is re-split by hat functions over t (ForeArm->Hand bind) with knots
    ///   .20/.42/.64/.88 -> steps of R/3. Sim: pinch 0.89-0.98 on every dump (R f7 0.71 is elbow flexion at t=0, not twist). forearm_twist itself is untouched
    ///   (TWISTSYNC6N unchanged), hands/fingers/grip untouched; only skinning of Body_LOD* and Gear_Gloves_LOD* changes (per-renderer mesh copies).
    /// ARMCUFF (SKIVIEW_SKIN6N6_ARMCUFF, default 1; _R = radius m, default 0.045): body forearm verts under the glove gauntlet (bind t >= 0.62, ramp from 0.58)
    ///   are pulled radially to <= R. The glove cuff spans t 0.59..1.0 at r 5.5-7 cm; the 6d2n body forearm bulges to 7.6 cm at t .75/.85 and pokes through.
    /// ARMDELT (SKIVIEW_SKIN6N6_ARMDELT, default 1 since Nora 6d2n6 ef9fc417; _K default 0.5): drives the existing DeltoidHelper_L/R (bind == Arm bind: 0 mm / 0 deg) at slerp(bind, Arm, K) and
    ///   appends it to the body SMR bones (bindpose = Arm's) if optimizeBones stripped it. The 6d2n body has 0 DeltoidHelper weights, so ON is a no-op until
    ///   Nora paints the vertex group (sim: runtime re-weighting onto the helper made shoulder stretch WORSE, 4.67 -> 7.5-9.6, so none is done here).
    /// Requires Read/Write on the body + gear FBX (Diego6d2nImport 6d2n6 sets it; isReadable was 0 -> ShoulderWeightFix/ElbowWeightFix "patched 0 verts").
    /// Hook: SkierForearmTwist.Apply() and .ResyncLate6n() call After(this) as their last statement (after the last hand write).</summary>
    public static class SkierArmFix6n6
    {
        static int sw = -1; static bool twistOn, cuffOn, deltOn; static float cuffR = 0.045f, deltK = 0.5f;
        static readonly float[] Knots = { 0.20f, 0.42f, 0.64f, 0.88f };
        const float CUFF_T0 = 0.58f, CUFF_T1 = 0.62f;

        static float EnvF(string k, float d, float lo, float hi) { float v; return float.TryParse(System.Environment.GetEnvironmentVariable(k) ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? Mathf.Clamp(v, lo, hi) : d; }
        static void Switches()
        {
            if (sw >= 0) return; sw = 1;
            twistOn = System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N6_ARMTWIST") != "0";
            cuffOn = System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N6_ARMCUFF") != "0";
            deltOn = System.Environment.GetEnvironmentVariable("SKIVIEW_SKIN6N6_ARMDELT") != "0";   // 6d2n6 Karthik GO 11:02 PM: default ON (Nora ef9fc417 paints DeltoidHelper L/R 258/264 LOD0)
            cuffR = EnvF("SKIVIEW_SKIN6N6_ARMCUFF_R", 0.045f, 0.03f, 0.07f); deltK = EnvF("SKIVIEW_SKIN6N6_ARMDELT_K", 0.5f, 0f, 1f);
            Debug.Log($"[SkiView] 6d2n6 arm switches ARMTWIST={(twistOn ? 1 : 0)} (mids 1/3,2/3 knots .20/.42/.64/.88) ARMCUFF={(cuffOn ? 1 : 0)} R={cuffR:0.000} ARMDELT={(deltOn ? 1 : 0)} K={deltK:0.00} (SKIVIEW_SKIN6N6_ARMTWIST/_ARMCUFF/_ARMCUFF_R/_ARMDELT/_ARMDELT_K; =0 turns each off)");
        }

        class Side { public Transform fore, twist, hand, m1, m2, arm, delt; public Quaternion bindLocal, armBindLocal; public Vector3 ax; public float prev; public bool has; }
        class Rig { public Side L, R; public bool logged; public int nTw, nCuff, nDeltBones; }
        static readonly Dictionary<SkierForearmTwist, Rig> rigs = new Dictionary<SkierForearmTwist, Rig>();

        public static void After(SkierForearmTwist ft)
        {
            if (ft == null) return; Switches();
            if (twistOn || cuffOn || deltOn)
            {
                Rig r; if (!rigs.TryGetValue(ft, out r)) { r = Init(ft); rigs[ft] = r; }
                if (r != null) { Drive(r.L, ft.TwistL); Drive(r.R, ft.TwistR); }
            }
            SkierArmFix6n7.After(ft);   // 6d2n7: ELBTIGHT / CLAVLIFT / UASPLIT run after 6n6 (patches the _arm6n6 per-renderer copy; overrides DELT only with DELTSW)
        }

        static void Drive(Side s, float hint)
        {
            if (s == null) return;
            if (twistOn && s.m1 != null && s.twist != null)
            {
                float a = SkierForearmTwist.TwistDeg(Quaternion.Inverse(s.bindLocal) * s.twist.localRotation, s.ax);
                float h = s.has ? s.prev : hint; a += 360f * Mathf.Round((h - a) / 360f);   // unwrap toward the driver's continuous roll / last frame
                s.prev = a; s.has = true;
                s.m1.localRotation = s.bindLocal * Quaternion.AngleAxis(a / 3f, s.ax);
                s.m2.localRotation = s.bindLocal * Quaternion.AngleAxis(a * 2f / 3f, s.ax);
            }
            if (deltOn && s.delt != null && s.arm != null)
            {
                s.delt.localPosition = s.arm.localPosition;
                s.delt.localRotation = Quaternion.Slerp(s.armBindLocal, s.arm.localRotation, deltK);
            }
        }

        static Transform FindT(Transform t, string nm)
        {
            if (t.name == nm || t.name.EndsWith(":" + nm)) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindT(t.GetChild(i), nm); if (r) return r; }
            return null;
        }
        static int Idx(Transform[] b, Transform t) { return t == null ? -1 : System.Array.IndexOf(b, t); }

        static Rig Init(SkierForearmTwist ft)
        {
            var root = ft.animator ? ft.animator.transform : ft.transform; var r = new Rig();
            r.L = MakeSide(root, "Left", "L"); r.R = MakeSide(root, "Right", "R");
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.sharedMesh == null) continue;
                bool body = smr.name.Contains("Body_LOD"), glove = smr.name.Contains("Gloves_LOD");
                if (!body && !glove) continue;
                if (smr.sharedMesh.name.EndsWith("_arm6n6")) continue;
                if (!smr.sharedMesh.isReadable) { Debug.LogWarning("[SkiView] 6d2n6 arm: " + smr.name + " mesh not readable -> skipped (Diego6d2nImport 6d2n6 sets Read/Write on the body + gear FBX)"); continue; }
                int tw, cf, db; Patch(smr, r, body, out tw, out cf, out db); r.nTw += tw; r.nCuff += cf; r.nDeltBones += db;
                Debug.Log($"[SkiView] 6d2n6 arm {smr.name}: twistSplit={tw} cuffClamp={cf} deltBonesAdded={db}");
            }
            Debug.Log($"[SkiView] 6d2n6 arm init twistSplit={r.nTw} cuffClamp={r.nCuff} deltBonesAdded={r.nDeltBones} mids L={(r.L != null && r.L.m1 ? 1 : 0)} R={(r.R != null && r.R.m1 ? 1 : 0)}");
            return r;
        }

        static Side MakeSide(Transform root, string S, string s)
        {
            var d = new Side(); d.twist = FindT(root, "forearm_twist_" + s); if (d.twist == null) return null;
            d.fore = d.twist.parent; d.hand = FindT(root, S + "Hand"); d.arm = FindT(root, S + "Arm"); d.delt = FindT(root, "DeltoidHelper_" + s);
            return d;
        }

        // bind-space helpers from the renderer's own bindposes (mesh space)
        static Vector3 BP(Matrix4x4[] bp, int i) { return bp[i].inverse.MultiplyPoint3x4(Vector3.zero); }

        static void Patch(SkinnedMeshRenderer smr, Rig r, bool body, out int nTw, out int nCuff, out int nDelt)
        {
            nTw = 0; nCuff = 0; nDelt = 0;
            var src = smr.sharedMesh; var bones = new List<Transform>(smr.bones); var bp = new List<Matrix4x4>(src.bindposes);
            if (bones.Count != bp.Count) { Debug.LogWarning("[SkiView] 6d2n6 arm " + smr.name + ": bones/bindposes mismatch -> skipped"); return; }
            var bw = src.boneWeights; var v = src.vertices; bool vChanged = false, wChanged = false;
            foreach (var d in new[] { r.L, r.R })
            {
                if (d == null) continue;
                var arr = bones.ToArray(); var bpa = bp.ToArray();
                int iF = Idx(arr, d.fore), iT = Idx(arr, d.twist), iH = Idx(arr, d.hand);
                if (iF < 0 || iT < 0) continue;
                Vector3 A = BP(bpa, iF), Tw = BP(bpa, iT), H = iH >= 0 ? BP(bpa, iH) : A + 2f * (Tw - A); Vector3 ax = H - A; float l2 = ax.sqrMagnitude; if (l2 < 1e-8f) continue;
                int i1 = -1, i2 = -1;
                if (twistOn)
                {
                    if (d.m1 == null)
                    {
                        Matrix4x4 lb = bpa[iF] * bpa[iT].inverse;   // forearm_twist bind in ForeArm local
                        d.bindLocal = lb.rotation;
                        d.ax = (Quaternion.Inverse(d.bindLocal) * (d.hand != null && d.hand.parent == d.fore ? d.hand.localPosition : (Vector3)lb.GetColumn(3))).normalized;
                        d.m1 = Mid(d.fore, d.twist.name + "_mid1_6n6", lb); d.m2 = Mid(d.fore, d.twist.name + "_mid2_6n6", lb);
                    }
                    i1 = bones.Count; bones.Add(d.m1); bp.Add(bpa[iT]); i2 = bones.Count; bones.Add(d.m2); bp.Add(bpa[iT]);
                    for (int k = 0; k < bw.Length; k++)
                    {
                        var w = bw[k]; int[] bi = { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 }; float[] ww = { w.weight0, w.weight1, w.weight2, w.weight3 };
                        float m = 0f; for (int j = 0; j < 4; j++) if (bi[j] == iF || bi[j] == iT) m += ww[j];
                        if (m < 1e-5f) continue;
                        float t = Vector3.Dot(v[k] - A, ax) / l2; if (t < -0.1f) continue;
                        var acc = new Dictionary<int, float>();
                        for (int j = 0; j < 4; j++) if (ww[j] > 0f && bi[j] != iF && bi[j] != iT) { acc.TryGetValue(bi[j], out float x); acc[bi[j]] = x + ww[j]; }
                        int[] chain = { iF, i1, i2, iT };
                        for (int c = 0; c < 4; c++) { float h = Hat(t, c); if (h <= 0f) continue; acc.TryGetValue(chain[c], out float x); acc[chain[c]] = x + m * h; }
                        bw[k] = Top4(acc); nTw++; wChanged = true;
                    }
                }
                if (cuffOn && body)
                {
                    Vector3 u = ax / Mathf.Sqrt(l2);
                    for (int k = 0; k < v.Length; k++)
                    {
                        var w = bw[k]; float m = 0f;
                        bool C(int b) { return b == iF || b == iT || (i1 >= 0 && b == i1) || (i2 >= 0 && b == i2); }
                        if (C(w.boneIndex0)) m += w.weight0; if (C(w.boneIndex1)) m += w.weight1; if (C(w.boneIndex2)) m += w.weight2; if (C(w.boneIndex3)) m += w.weight3;
                        if (m < 0.5f) continue;
                        float t = Vector3.Dot(v[k] - A, ax) / l2; if (t < CUFF_T0 || t > 1.02f) continue;
                        Vector3 p = A + u * Vector3.Dot(v[k] - A, u); Vector3 rv = v[k] - p; float rr = rv.magnitude; if (rr <= cuffR || rr < 1e-6f) continue;
                        float g = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CUFF_T0, CUFF_T1, t));
                        v[k] = p + rv * Mathf.Lerp(1f, cuffR / rr, g); nCuff++; vChanged = true;
                    }
                }
                if (deltOn && body && d.delt != null && d.arm != null)
                {
                    int iA = Idx(arr, d.arm), iS = Idx(arr, d.arm.parent);
                    if (iA >= 0 && iS >= 0)
                    {
                        d.armBindLocal = (bpa[iS] * bpa[iA].inverse).rotation;
                        if (Idx(bones.ToArray(), d.delt) < 0) { bones.Add(d.delt); bp.Add(bpa[iA]); nDelt++; }   // DeltoidHelper bind == Arm bind (FBX: 0 mm / 0 deg)
                    }
                }
            }
            if (!wChanged && !vChanged && nDelt == 0) return;
            var mesh = Object.Instantiate(src); mesh.name = src.name + "_arm6n6";
            mesh.bindposes = bp.ToArray(); if (wChanged) mesh.boneWeights = bw; if (vChanged) { mesh.vertices = v; mesh.RecalculateBounds(); }
            smr.bones = bones.ToArray(); smr.sharedMesh = mesh;   // per-renderer copy; imported asset untouched
        }

        static Transform Mid(Transform fore, string nm, Matrix4x4 lb)
        {
            var ex = fore.Find(nm); if (ex) return ex;
            var g = new GameObject(nm).transform; g.SetParent(fore, false); g.localPosition = lb.GetColumn(3); g.localRotation = lb.rotation; g.localScale = Vector3.one; return g;
        }

        static float Hat(float t, int c)
        {
            if (c == 0) return t <= Knots[0] ? 1f : (t >= Knots[1] ? 0f : (Knots[1] - t) / (Knots[1] - Knots[0]));
            if (c == 3) return t >= Knots[3] ? 1f : (t <= Knots[2] ? 0f : (t - Knots[2]) / (Knots[3] - Knots[2]));
            float a = Knots[c - 1], b = Knots[c], e = Knots[c + 1];
            if (t <= a || t >= e) return 0f; return t <= b ? (t - a) / (b - a) : (e - t) / (e - b);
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
