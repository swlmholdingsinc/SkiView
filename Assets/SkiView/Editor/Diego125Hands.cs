// Diego scratch only (not in any patch): same sim loop as KarthikOverlay125.Run, per-frame hand metrics + hand close-ups.
using System; using System.Linq; using System.Reflection; using System.IO; using System.Text; using System.Collections.Generic; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
using UnityEngine.Rendering; using UnityEngine.Rendering.Universal; using SkiView;
public static class Diego125Hands
{
    static readonly string Dir = Environment.GetEnvironmentVariable("D125_OUT") ?? "/workspace/skiview-qa/diego/125/v4out";
    static readonly int[] Shots = { 199, 200, 207, 230, 264, 270, 272, 277, 287, 288, 300, 303, 313 , 240, 250, 241, 273, 247, 268, 289, 295, 245, 197, 196, 311, 175};
    static HumanBodyBones[] Fing(bool l) => l ? new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal, HumanBodyBones.LeftThumbProximal }
        : new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal, HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal, HumanBodyBones.RightThumbProximal };
    public static Dictionary<string,int> Worst = new Dictionary<string,int>();
    static int DomB(BoneWeight w) { int i = w.boneIndex0; float m = w.weight0; if (w.weight1 > m) { m = w.weight1; i = w.boneIndex1; } if (w.weight2 > m) { m = w.weight2; i = w.boneIndex2; } if (w.weight3 > m) { i = w.boneIndex3; } return i; }
    static string Stretch(Animator an, bool left, out int c2, out float mx, string part = "Hand")
    {
        c2 = 0; mx = 0; SkinnedMeshRenderer smr = null; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) smr = r;
        if (smr == null) return "n/a";
        var m = smr.sharedMesh; var bones = smr.bones; var hand = new bool[bones.Length];
        for (int b = 0; b < bones.Length; b++) { var n = bones[b] ? bones[b].name : ""; hand[b] = n.Contains(left ? "Left" + part : "Right" + part); }
        var bw = m.boneWeights; var sel = new bool[bw.Length];
        for (int v = 0; v < bw.Length; v++) { var w = bw[v]; float h = (hand[w.boneIndex0] ? w.weight0 : 0) + (hand[w.boneIndex1] ? w.weight1 : 0) + (hand[w.boneIndex2] ? w.weight2 : 0) + (hand[w.boneIndex3] ? w.weight3 : 0); sel[v] = h > 0.2f; }
        var baked = new Mesh(); smr.BakeMesh(baked, true); var pv = baked.vertices; var rv = m.vertices; var t = m.triangles;
        int c15 = 0, n0 = 0; var seen = new HashSet<long>();
        for (int k = 0; k < t.Length; k += 3) for (int e = 0; e < 3; e++) { int a = t[k + e], b2 = t[k + (e + 1) % 3]; if (!sel[a] || !sel[b2]) continue; long key = a < b2 ? ((long)a << 32) | (uint)b2 : ((long)b2 << 32) | (uint)a; if (!seen.Add(key)) continue;
            float r0 = (rv[a] - rv[b2]).magnitude; if (r0 < 1e-5f) continue; float q = (pv[a] - pv[b2]).magnitude / r0; n0++; if (q > 1.5f) c15++; if (q > 2f) c2++; if (q > 2f && part == "ForeArm") { float ta = Fa(an, left, rv, a, smr); string na = bones[DomB(bw[a])] ? bones[DomB(bw[a])].name.Replace("mixamorig:","") : "?", nb = bones[DomB(bw[b2])] ? bones[DomB(bw[b2])].name.Replace("mixamorig:","") : "?"; string key2 = "FA:" + na + "-" + nb + "@t" + (Mathf.Round(ta * 10f) / 10f).ToString("0.0") + " r0mm" + Mathf.Round(r0*1000f) + " w" + bw[a].weight0.ToString("0.00"); Worst[key2] = Worst.TryGetValue(key2, out int cc0) ? cc0 + 1 : 1; FaLog.Append($"{CurF},{(left?"L":"R")},{a},{b2},{q:0.00},{ta:0.00},{na},{nb},{r0*1000f:0.0}\n"); }
            if (q > 1.8f && part == "Arm") UaLog.Append($"{CurF},{(left?"L":"R")},{a},{b2},{q:0.00},{(bones[DomB(bw[a])]?bones[DomB(bw[a])].name.Replace("mixamorig:",""):"?")},{(bones[DomB(bw[b2])]?bones[DomB(bw[b2])].name.Replace("mixamorig:",""):"?")},{r0*1000f:0.0},{rv[a].x:0.0000},{rv[a].y:0.0000},{rv[a].z:0.0000},{rv[b2].x:0.0000},{rv[b2].y:0.0000},{rv[b2].z:0.0000}\n");
            if (q > 2f && part == "Hand") { string na = bones[DomB(bw[a])] ? bones[DomB(bw[a])].name.Replace("mixamorig:","") : "?", nb = bones[DomB(bw[b2])] ? bones[DomB(bw[b2])].name.Replace("mixamorig:","") : "?"; string key2 = na + "-" + nb; Worst[key2] = Worst.TryGetValue(key2, out int cc) ? cc + 1 : 1; } if (q > mx) mx = q; }
        UnityEngine.Object.DestroyImmediate(baked);
        return $"edges={n0} >1.5={c15}";
    }
    public static StringBuilder UaLog = new StringBuilder("f,side,va,vb,q,boneA,boneB,restLenMm,ax,ay,az,bx,by,bz\n"), ShLog = new StringBuilder("f,side,regMax,regOver2,regMin,regAreaRatio,armElevDeg,armFwdDeg,clavDeltaDeg,armRelClavDeg,spine2Deg,kFlexFwd,kFlexCross,kScap,clavDriveDeg,neckSepMm,headSepMm,armSepMidMm,clavSepMidMm\n"); public static int CurF; public static StringBuilder FaLog = new StringBuilder("f,side,va,vb,q,tAlong,boneA,boneB,restLenMm\n");
    // fraction along elbow->wrist of a rest vertex (bind pose, via bindposes)
    static float Fa(Animator an, bool l, Vector3[] rv, int a, SkinnedMeshRenderer smr)
    {
        var bn = smr.bones; var bp = smr.sharedMesh.bindposes; int ie = -1, iw = -1;
        for (int b = 0; b < bn.Length; b++) { if (!bn[b]) continue; if (bn[b].name.EndsWith((l ? "Left" : "Right") + "ForeArm")) ie = b; if (bn[b].name.EndsWith((l ? "Left" : "Right") + "Hand")) iw = b; }
        if (ie < 0 || iw < 0) return -1; Vector3 e = bp[ie].inverse.MultiplyPoint(Vector3.zero), w = bp[iw].inverse.MultiplyPoint(Vector3.zero), d = w - e;
        return Vector3.Dot(rv[a] - e, d) / d.sqrMagnitude;
    }
    static float Tw(SkierRig rig, bool l) { var hg = rig.HandleGrip; if (!hg) return 0f; var pr = typeof(SkierHandleGrip).GetProperty(l ? "LastTwistL" : "LastTwistR"); return pr != null ? (float)pr.GetValue(hg) : 0f; }
    // wrap: angle about the hand's bar axis from the palm side (bar centre -> palm) to the fingertip; 180 = straight across the bar from the palm
    static float Wrap(Animator an, bool l, int finger)
    {
        var hg = an.GetComponentInChildren<SkierHandleGrip>(); if (!hg) hg = an.GetComponent<SkierHandleGrip>(); if (!hg) return -1;
        Vector3 c = l ? hg.BarCentreL : hg.BarCentreR, ax = hg.BarAxis(l); Vector3 nn; BarC(an, l, out nn);
        var hb = finger == 4 ? (l ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal) : (l ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal);
        var d = an.GetBoneTransform(hb); Vector3 tip = d.childCount > 0 ? d.GetChild(0).position : d.position;
        Vector3 a = Vector3.ProjectOnPlane(-nn, ax), b = Vector3.ProjectOnPlane(tip - c, ax); return Vector3.Angle(a, b);
    }
    static bool[] regL, regR;
    public static StringBuilder RgLog = new StringBuilder("f,side,va,vb,q,ax,ay,az\n");
    // fixed shoulder region (independent of weights): rest verts within 0.16 m of the Arm joint (bind), Head/Neck-dominant above +0.12 m excluded
    static string Region(Animator an, bool l)
    {
        SkinnedMeshRenderer smr = null; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) smr = r; if (!smr) return ",,,";
        var m = smr.sharedMesh; var rv = m.vertices; var bones = smr.bones; int ai = -1; for (int b = 0; b < bones.Length; b++) if (bones[b] && bones[b].name.EndsWith((l ? "Left" : "Right") + "Arm")) ai = b;
        ref bool[] reg = ref (l ? ref regL : ref regR);
        if (reg == null) { reg = new bool[rv.Length]; Vector3 A = m.bindposes[ai].inverse.MultiplyPoint(Vector3.zero); for (int i = 0; i < rv.Length; i++) reg[i] = (rv[i] - A).magnitude < 0.16f; }
        var baked = new Mesh(); smr.BakeMesh(baked, true); var pv = baked.vertices; var t = m.triangles; float mx = 0, mn = 9; int c2 = 0; double a0 = 0, a1 = 0; var seen = new HashSet<long>();
        for (int k = 0; k < t.Length; k += 3)
        {
            int i0 = t[k], i1 = t[k + 1], i2 = t[k + 2]; if (!reg[i0] || !reg[i1] || !reg[i2]) continue;
            a0 += Vector3.Cross(rv[i1] - rv[i0], rv[i2] - rv[i0]).magnitude; a1 += Vector3.Cross(pv[i1] - pv[i0], pv[i2] - pv[i0]).magnitude;
            for (int e = 0; e < 3; e++) { int a = t[k + e], b2 = t[k + (e + 1) % 3]; long key = a < b2 ? ((long)a << 32) | (uint)b2 : ((long)b2 << 32) | (uint)a; if (!seen.Add(key)) continue; float r0 = (rv[a] - rv[b2]).magnitude; if (r0 < 1e-5f) continue; float q = (pv[a] - pv[b2]).magnitude / r0; if (q > mx) mx = q; if (q < mn) mn = q; if (q > 2f) { c2++; RgLog.Append($"{CurF},{(l?"L":"R")},{a},{b2},{q:0.00},{rv[a].x:0.0000},{rv[a].y:0.0000},{rv[a].z:0.0000}\n"); } }
        }
        UnityEngine.Object.DestroyImmediate(baked);
        return $"{mx:0.00},{c2},{mn:0.00},{a1 / a0:0.000}";
    }
    public static StringBuilder ElbLog = new StringBuilder("f,side,tau,relL,relR,gap_cm,elbowFlex_deg,foreVsHandleSigned_deg,foreVsHandleAcute_deg,ex,ey,ez,wx,wy,wz,qux,quy,quz,quw,qlx,qly,qlz,qlw,qhx,qhy,qhz,qhw,preBend,palmUpDot,ikMiss_mm,ctrMiss_mm,corr_mm,ctrMissAlong_mm,uaElev_deg,elbowAboveHip_cm,elbowFwd_cm,gapArmV,gapTorsoV,armGap_cm,armGapArmV,armGapTorsoV,pitGap,pitIn,latGap,latIn,elbGap,elbIn,foreGap,foreIn,othGap,othIn\n");
    static float IM(SkiView.SkierRig rig, Animator an, bool l) { var fi = typeof(SkiView.SkierRig).GetField(l ? "armTL" : "armTR", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); if (fi == null) return -1f; var t = (Vector3)fi.GetValue(rig); return 1000f * Vector3.Distance(t, an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand).position); }
    static float CM(SkiView.SkierRig rig, bool l, int k) { return -1f; }
    static float PB(SkiView.SkierRig rig, bool l) { var hg = rig.HandleGrip; if (!hg) return -1f; var pr = typeof(SkierHandleGrip).GetProperty(l ? "PreClampBendL" : "PreClampBendR"); return pr != null ? (float)pr.GetValue(hg) : -1f; }
    static float PU(Animator an, bool l) { var h = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); var i1 = an.GetBoneTransform(l ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal).position; var p1 = an.GetBoneTransform(l ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal).position; var n = Vector3.Cross(i1 - h.position, p1 - h.position).normalized; if (!l) n = -n; return Vector3.Dot(n, Vector3.up); }
    static int[] torsoV, armVL, armVR; static Mesh bakeM;
    static void Elb(SkiView.SkierRig rig, Transform handle, bool l, int f)
    {
        var an = rig.animator; SkinnedMeshRenderer smr = null; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) smr = r; if (!smr) return;
        var bb = smr.bones; var bw = smr.sharedMesh.boneWeights;
        if (torsoV == null) {
            var T = new List<int>(); var AL = new List<int>(); var AR = new List<int>();
            Func<Transform,string,bool> isb = (t, k) => t && t.name.EndsWith(k);
            for (int v = 0; v < bw.Length; v++) { var w = bw[v]; float ts = 0, al = 0, ar = 0; int[] bi = { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 }; float[] ww = { w.weight0, w.weight1, w.weight2, w.weight3 };
                for (int k = 0; k < 4; k++) { var t = bb[bi[k]]; if (!t) continue; string nm = t.name; if (nm.EndsWith("Hips") || nm.EndsWith("Spine") || nm.EndsWith("Spine1") || nm.EndsWith("Spine2") || nm.EndsWith("Chest")) ts += ww[k]; if (nm.EndsWith("LeftArm") || nm.EndsWith("LeftForeArm")) al += ww[k]; if (nm.EndsWith("RightArm") || nm.EndsWith("RightForeArm")) ar += ww[k]; }
                if (ts > 0.6f) T.Add(v); if (al > 0.6f) AL.Add(v); if (ar > 0.6f) AR.Add(v); }
            torsoV = T.ToArray(); armVL = AL.ToArray(); armVR = AR.ToArray();
            // DET: frozen vertex sets. If D125_VERTS names an existing file, load the sets from it (ignore the live weights); else write them there.
            var vf = Environment.GetEnvironmentVariable("D125_VERTS");
            if (!string.IsNullOrEmpty(vf)) {
                if (File.Exists(vf)) { var ln = File.ReadAllLines(vf); Func<string,int[]> P = q => Array.ConvertAll(q.Substring(q.IndexOf(':') + 1).Split(new[]{','}, StringSplitOptions.RemoveEmptyEntries), int.Parse);
                    int[] lt = null, ll = null, lr = null; foreach (var q in ln) { if (q.StartsWith("torso:")) lt = P(q); if (q.StartsWith("armL:")) ll = P(q); if (q.StartsWith("armR:")) lr = P(q); }
                    if (lt == null || ll == null || lr == null) throw new Exception("[D125E] bad D125_VERTS file " + vf);
                    int dT = lt.Length - torsoV.Length, dL = ll.Length - armVL.Length, dR = lr.Length - armVR.Length; Debug.Log($"[D125E] live sets torso {torsoV.Length} armL {armVL.Length} armR {armVR.Length}; loaded {lt.Length}/{ll.Length}/{lr.Length} from {vf}");
                    torsoV = lt; armVL = ll; armVR = lr; }
                else { File.WriteAllLines(vf, new[] { "# D125 frozen vertex sets (Body_LOD0 indices), weight>0.6", "torso:" + string.Join(",", torsoV), "armL:" + string.Join(",", armVL), "armR:" + string.Join(",", armVR) }); Debug.Log("[D125E] wrote " + vf); } }
            bakeM = new Mesh(); Debug.Log($"[D125E] torso {torsoV.Length} armL {armVL.Length} armR {armVR.Length}"); }
        if (l) smr.BakeMesh(bakeM, true); var vs = bakeM.vertices; var M = smr.transform.localToWorldMatrix;
        var ua = an.GetBoneTransform(l ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); var h = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Vector3 e = la.position; float gap = float.MaxValue; var tw = new Vector3[torsoV.Length]; for (int k = 0; k < torsoV.Length; k++) tw[k] = M.MultiplyPoint3x4(vs[torsoV[k]]);
        int gA = -1, gT = -1, aA = -1, aT = -1; float agap = float.MaxValue; foreach (int v in (l ? armVL : armVR)) { var p = M.MultiplyPoint3x4(vs[v]); bool nearE = (p - e).sqrMagnitude <= 0.08f * 0.08f; for (int k = 0; k < tw.Length; k++) { float d = (p - tw[k]).sqrMagnitude; if (nearE && d < gap) { gap = d; gA = v; gT = torsoV[k]; } if (d < agap) { agap = d; aA = v; aT = torsoV[k]; } } }
        var ns = bakeM.normals; float[] rg = { 9f, 9f, 9f, 9f, 9f }; int[] ri = new int[5]; var fa = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        foreach (int v in (l ? armVL : armVR)) { var p = M.MultiplyPoint3x4(vs[v]); float bd = float.MaxValue; int bk = -1; for (int k = 0; k < tw.Length; k++) { float d = (p - tw[k]).sqrMagnitude; if (d < bd) { bd = d; bk = k; } } if (bk < 0) continue;
            float dS = (p - ua.position).magnitude, dE = (p - e).magnitude; float tAl = Vector3.Dot(p - e, (h.position - e).normalized);
            int reg = dE < 0.06f ? 2 : dS < 0.10f ? 0 : tAl > 0f ? 3 : Vector3.Dot(p - ua.position, (e - ua.position).normalized) > 0f ? 1 : 4;   // 0 armpit 1 lat (upper arm vs side) 2 elbow 3 forearm 4 other
            Vector3 nq = M.MultiplyVector(ns[torsoV[bk]]).normalized; float dc = Mathf.Sqrt(bd) * 100f; bool inside = dc < 1.5f && Vector3.Dot(p - tw[bk], nq) < 0f; if (dc < rg[reg]) rg[reg] = dc; if (inside) ri[reg]++; }
        string regS = $"{rg[0]:0.00},{ri[0]},{rg[1]:0.00},{ri[1]},{rg[2]:0.00},{ri[2]},{rg[3]:0.00},{ri[3]},{rg[4]:0.00},{ri[4]}";
        agap = agap == float.MaxValue ? -1f : Mathf.Sqrt(agap) * 100f; float elev = 180f - Vector3.Angle(e - ua.position, Vector3.up); var hipT = an.GetBoneTransform(l ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg); float eh = (e.y - hipT.position.y) * 100f; float fwdE = Vector3.Dot(e - ua.position, rig.transform.forward) * 100f;
        gap = gap == float.MaxValue ? -1f : Mathf.Sqrt(gap) * 100f;
        Vector3 fd = (h.position - e).normalized, hax = handle.up.normalized; float sg = Vector3.Angle(fd, hax), ac = Mathf.Min(sg, 180f - sg);
        float flex = 180f - Vector3.Angle(ua.position - e, h.position - e);
        var chT = an.GetBoneTransform(HumanBodyBones.Chest); var ci = Quaternion.Inverse(chT.rotation); Quaternion qu = ci * ua.rotation, ql = ci * la.rotation, qh = ci * h.rotation; var w0 = chT.InverseTransformPoint(h.position); var eW = e; e = chT.InverseTransformPoint(eW);
        ElbLog.Append($"{f},{(l ? "L" : "R")},{rig.ballTau:0.000},{rig.ReleaseL:0.00},{rig.ReleaseR:0.00},{gap:0.00},{flex:0.0},{sg:0.0},{ac:0.0},{e.x:0.00000},{e.y:0.00000},{e.z:0.00000},{w0.x:0.00000},{w0.y:0.00000},{w0.z:0.00000},{qu.x:0.00000},{qu.y:0.00000},{qu.z:0.00000},{qu.w:0.00000},{ql.x:0.00000},{ql.y:0.00000},{ql.z:0.00000},{ql.w:0.00000},{qh.x:0.00000},{qh.y:0.00000},{qh.z:0.00000},{qh.w:0.00000},{PB(rig, l):0.0},{PU(an, l):0.000},{IM(rig, an, l):0.0},{CM(rig, l, 0):0.0},{CM(rig, l, 1):0.0},{CM(rig, l, 2):0.0},{elev:0.0},{eh:0.0},{fwdE:0.0},{gA},{gT},{agap:0.00},{aA},{aT},{regS}\n");
        { var uw = ua.position; var uc = chT.InverseTransformPoint(uw); var cp = chT.position; var cq = chT.rotation; ShTrue.Append($"{f},{(l ? "L" : "R")},{uw.x:0.000000},{uw.y:0.000000},{uw.z:0.000000},{uc.x:0.000000},{uc.y:0.000000},{uc.z:0.000000},{cp.x:0.000000},{cp.y:0.000000},{cp.z:0.000000},{cq.x:0.000000},{cq.y:0.000000},{cq.z:0.000000},{cq.w:0.000000}\n"); }   // p4N3 LOG ONLY: true shoulder joint (UpperArm) + Chest frame
    }
    public static StringBuilder ShTrue = new StringBuilder("f,side,swx,swy,swz,scx,scy,scz,chx,chy,chz,chqx,chqy,chqz,chqw\n");
    public static StringBuilder PenLog = new StringBuilder("f,side,seated,thumbIn,thumbMinR_mm,handIn,handMinR_mm,thumbInVis,thumbMinRVis_mm,thumbIPgap_K_mm,thumbMinR_vert,gripBarToHandleAxis_mm,gripBarVsHandleDeg,alongHandle_mm,visThumbBare_mm,visThumbLt3,visPalmBare_mm,visPalmLt3,visFingerBare_mm,visFingerLt3,axisLvsR_deg,foreVsHandle_deg\n");
    // vertex-level penetration: skinned LOD0 verts (thumb weight >0.2 / any hand weight >0.2) radial distance to the grip bar axis and to the visible handle cylinder
    static void Pen(SkiView.SkierRig rig, Transform handle, bool l)
    {
        var hg = rig.HandleGrip; var an = rig.animator; SkinnedMeshRenderer smr = null; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) smr = r; if (!smr || hg == null) return;
        var m = smr.sharedMesh; var bw = m.boneWeights; var bones = smr.bones; var th = new bool[bones.Length]; var hd = new bool[bones.Length]; string S = l ? "Left" : "Right";
        for (int b = 0; b < bones.Length; b++) { var n = bones[b] ? bones[b].name : ""; th[b] = n.Contains(S + "HandThumb"); hd[b] = n.Contains(S + "Hand"); }
        var baked = new Mesh(); smr.BakeMesh(baked, true); var pv = baked.vertices; var w2 = smr.transform.localToWorldMatrix; var sc = smr.transform.lossyScale;
        Vector3 c = l ? hg.BarCentreL : hg.BarCentreR, ax = hg.BarAxis(l).normalized; Vector3 hc = handle.position, hax = handle.up.normalized;
        var vmin = new float[] { 99f, 99f, 99f }; var vlo = new int[3]; int tin = 0, hin = 0, tinV = 0, tminV = -1; float tmin = 9, hmin = 9, tminVis = 9; float rb = hg.barRadius;
        for (int i = 0; i < pv.Length; i++)
        {
            var w = bw[i]; float tw = (th[w.boneIndex0] ? w.weight0 : 0) + (th[w.boneIndex1] ? w.weight1 : 0) + (th[w.boneIndex2] ? w.weight2 : 0) + (th[w.boneIndex3] ? w.weight3 : 0);
            float hw = (hd[w.boneIndex0] ? w.weight0 : 0) + (hd[w.boneIndex1] ? w.weight1 : 0) + (hd[w.boneIndex2] ? w.weight2 : 0) + (hd[w.boneIndex3] ? w.weight3 : 0);
            if (hw < 0.2f) continue; Vector3 p = w2.MultiplyPoint3x4(new Vector3(pv[i].x / sc.x, pv[i].y / sc.y, pv[i].z / sc.z));
            Vector3 d = p - c; float al = Vector3.Dot(d, ax); float r = (d - ax * al).magnitude; Vector3 dv = p - hc; float alv = Vector3.Dot(dv, hax), rv = (dv - hax * alv).magnitude;
            bool onBar = Mathf.Abs(al) < 0.165f, onVis = Mathf.Abs(alv) < 0.165f;
            if (onBar) { if (r < hmin) hmin = r; if (r < rb) hin++; }
            if (onVis && hw >= 0.2f) { int dom = w.boneIndex0; float bare = (rv - rb) * 1000f; int cls = th[dom] ? 0 : (bones[dom] && bones[dom].name.EndsWith(S + "Hand")) ? 1 : 2; if (tw > 0.2f) cls = 0; if (bare < vmin[cls]) vmin[cls] = bare; if (bare < 3f) vlo[cls]++; }
            if (tw > 0.2f) { if (onBar) { if (r < tmin) { tmin = r; } if (r < rb) tin++; } if (onVis) { if (rv < tminVis) { tminVis = rv; tminV = i; } if (rv < rb) tinV++; } }
        }
        UnityEngine.Object.DestroyImmediate(baked);
        var td = an.GetBoneTransform(l ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal); float kg = (Vector3.ProjectOnPlane(td.position - c, ax).magnitude - (hg.barRadius + hg.glovePad + hg.fingerRadius)) * 1000f;
        PenLog.Append($"{CurF},{(l?"L":"R")},{hg.Seated},{tin},{tmin*1000f:0.0},{hin},{hmin*1000f:0.0},{tinV},{tminVis*1000f:0.0},{kg:0.0},{tminV},{(Vector3.ProjectOnPlane(c - hc, hax).magnitude*1000f):0.0},{(Vector3.Angle(ax, hax) > 90f ? 180f - Vector3.Angle(ax, hax) : Vector3.Angle(ax, hax)):0.0},{Vector3.Dot(c - hc, hax)*1000f:0.0},{vmin[0]:0.0},{vlo[0]},{vmin[1]:0.0},{vlo[1]},{vmin[2]:0.0},{vlo[2]},{Vector3.Angle(hg.BarAxis(true), hg.BarAxis(false)):0.0},{Vector3.Angle((an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand).position - an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm).position), hax):0.0}\n");
        if (CurF == 0 && l) { var mf = handle.GetComponentInChildren<MeshFilter>(); foreach (var mf2 in handle.GetComponentsInChildren<MeshFilter>(true)) Debug.Log($"[D125] handle MF {mf2.name} self={mf2.transform == handle} parent={(mf2.transform.parent ? mf2.transform.parent.name : "-")} angleUpToHandleUp={Vector3.Angle(mf2.transform.up, handle.up):0.0} mesh={mf2.sharedMesh.name} rend={(mf2.GetComponent<Renderer>() ? mf2.GetComponent<Renderer>().enabled : false)}"); Debug.Log($"[D125] handle name={handle.name} parent={(handle.parent ? handle.parent.name : "-")} children={handle.childCount}"); Debug.Log($"[D125] handle mesh={(mf ? mf.sharedMesh.name : "none")} bounds={(mf ? mf.sharedMesh.bounds.ToString("F3") : "")} mfLocalRot={(mf ? mf.transform.localRotation.eulerAngles.ToString("F1") : "")} handleScale={handle.localScale.ToString("F3")} lossy={handle.lossyScale.ToString("F3")}"); }
    }
    static bool dumped;
    static void Dump(Animator an) { if (dumped) return; dumped = true; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { if (!r.name.Contains("Body_LOD")) continue; var m = r.sharedMesh; var bw = m.boneWeights; var v = m.vertices; var b = r.bones; var sb = new StringBuilder("i,x,y,z,b0,w0,b1,w1,b2,w2,b3,w3\n"); string N(int k) => b[k] ? b[k].name.Replace("mixamorig:", "") : "?"; for (int i = 0; i < v.Length; i++) sb.Append($"{i},{v[i].x:0.00000},{v[i].y:0.00000},{v[i].z:0.00000},{N(bw[i].boneIndex0)},{bw[i].weight0:0.000},{N(bw[i].boneIndex1)},{bw[i].weight1:0.000},{N(bw[i].boneIndex2)},{bw[i].weight2:0.000},{N(bw[i].boneIndex3)},{bw[i].weight3:0.000}\n"); File.WriteAllText(Dir + "/mesh_" + r.name.Substring(r.name.Length - 4) + ".csv", sb.ToString()); } }
    static float UA(Animator an, bool l) { Dump(an); Stretch(an, l, out int c, out float m, "Arm"); Pose(an, l); return m; }
    static Quaternion BindRot(SkinnedMeshRenderer smr, Transform b) { int i = System.Array.IndexOf(smr.bones, b); if (i < 0) return b.rotation; return (smr.transform.localToWorldMatrix * smr.sharedMesh.bindposes[i].inverse).rotation; }
    static void Pose(Animator an, bool l)
    {
        SkinnedMeshRenderer smr = null; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) smr = r; if (!smr) return;
        var sh = an.GetBoneTransform(l ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder); var ua = an.GetBoneTransform(l ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); var ch = an.GetBoneTransform(HumanBodyBones.UpperChest) ?? an.GetBoneTransform(HumanBodyBones.Chest);
        var hips = an.GetBoneTransform(HumanBodyBones.Hips);
        Vector3 d = (la.position - ua.position).normalized, up = ch.up, fwd = an.transform.forward;
        float elev = 180f - Vector3.Angle(d, up);   // 0 = arm hanging along torso
        float fw = Vector3.Angle(Vector3.ProjectOnPlane(d, up), fwd);
        Quaternion relNow = Quaternion.Inverse(ch.rotation) * sh.rotation, relBind = Quaternion.Inverse(BindRot(smr, ch)) * BindRot(smr, sh);
        Quaternion aNow = Quaternion.Inverse(sh.rotation) * ua.rotation, aBind = Quaternion.Inverse(BindRot(smr, sh)) * BindRot(smr, ua);
        Quaternion cNow = Quaternion.Inverse(hips.rotation) * ch.rotation, cBind = Quaternion.Inverse(BindRot(smr, hips)) * BindRot(smr, ch);
        var nk = an.GetBoneTransform(HumanBodyBones.Neck); var hd = an.GetBoneTransform(HumanBodyBones.Head); Matrix4x4 BW(Transform b) { int i = System.Array.IndexOf(smr.bones, b); return smr.sharedMesh.bindposes[i].inverse; }
        // skin-space delta of Neck relative to chest: how far a point at the neck base moves if fully Neck- vs fully chest-weighted
        Matrix4x4 sk(Transform b) { int i = System.Array.IndexOf(smr.bones, b); return b.localToWorldMatrix * smr.sharedMesh.bindposes[i]; }
        Vector3 pn = BW(nk).MultiplyPoint(Vector3.zero) + (BW(hd).MultiplyPoint(Vector3.zero) - BW(nk).MultiplyPoint(Vector3.zero)) * 0f; float neckSep = (sk(nk).MultiplyPoint(pn) - sk(ch).MultiplyPoint(pn)).magnitude * 1000f, headSep = (sk(hd).MultiplyPoint(pn) - sk(ch).MultiplyPoint(pn)).magnitude * 1000f;
        Vector3 ps = BW(ua).MultiplyPoint(Vector3.zero) + (BW(nk).MultiplyPoint(Vector3.zero) - BW(ua).MultiplyPoint(Vector3.zero)) * 0.5f; float armSep = (sk(ua).MultiplyPoint(ps) - sk(ch).MultiplyPoint(ps)).magnitude * 1000f, clavSep = (sk(sh).MultiplyPoint(ps) - sk(ch).MultiplyPoint(ps)).magnitude * 1000f;
        var cs = an.GetComponent<SkierCorrectiveShapes>(); var cd = an.GetComponent<SkierClavicleDrive>(); int o = l ? 0 : 4; string cw = cs ? $"{cs.Last[o]:0.00},{cs.Last[o+1]:0.00},{cs.Last[o+2]:0.00}" : ",,"; ShLog.Append($"{CurF},{(l?"L":"R")},{Region(an, l)},{elev:0.0},{fw:0.0},{Quaternion.Angle(relNow, relBind):0.0},{Quaternion.Angle(aNow, aBind):0.0},{Quaternion.Angle(cNow, cBind):0.0},{cw},{(cd ? (l ? cd.LastDegL : cd.LastDegR) : 0f):0.0},{neckSep:0.0},{headSep:0.0},{armSep:0.0},{clavSep:0.0}\n");
    }
    static void HoldDump(Animator an)
    {
        var hg = an.GetComponentInChildren<SkierHandleGrip>(); if (hg == null) hg = an.GetComponent<SkierHandleGrip>(); if (hg == null) return;
        var F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var csv = new StringBuilder("side,bone,angleFromBind_deg,localEulerDelta_x,y,z\n");
        foreach (bool l in new[] { true, false })
        {
            var t = (Transform[])typeof(SkierHandleGrip).GetField(l ? "tl" : "tr", F).GetValue(hg); var bq = (Quaternion[])typeof(SkierHandleGrip).GetField(l ? "bl" : "br", F).GetValue(hg);
            for (int k = 0; k < 15; k++) { if (!t[k]) continue; var dq = Quaternion.Inverse(bq[k]) * t[k].localRotation; var e = dq.eulerAngles; Func<float,float> w = x => x > 180 ? x - 360 : x; csv.Append($"{(l?"L":"R")},{t[k].name.Replace("mixamorig:","")},{Quaternion.Angle(bq[k], t[k].localRotation):0.0},{w(e.x):0.0},{w(e.y):0.0},{w(e.z):0.0}\n"); }
            // posed hand OBJ (LOD0 body, verts with hand weight > 0.2), hand-bone local space, metres
            SkinnedMeshRenderer smr = null; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) smr = r;
            var m = smr.sharedMesh; var bones = smr.bones; var bw = m.boneWeights; var hb = new bool[bones.Length]; for (int b = 0; b < bones.Length; b++) hb[b] = bones[b] && bones[b].name.Contains(l ? "LeftHand" : "RightHand");
            var baked = new Mesh(); smr.BakeMesh(baked, true); var pv = baked.vertices; var tri = m.triangles; var ht = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var map = new Dictionary<int,int>(); var ob = new StringBuilder($"# v3m Body_LOD0 hand at f264 v4 hold pose, {(l?"left":"right")} hand bone local space (m); scratch export\n"); var fs = new StringBuilder();
            Func<int,bool> sel = v => { var x = bw[v]; return ((hb[x.boneIndex0]?x.weight0:0)+(hb[x.boneIndex1]?x.weight1:0)+(hb[x.boneIndex2]?x.weight2:0)+(hb[x.boneIndex3]?x.weight3:0)) > 0.2f; };
            for (int k = 0; k < tri.Length; k += 3) { if (!sel(tri[k]) || !sel(tri[k+1]) || !sel(tri[k+2])) continue; fs.Append("f"); for (int e2 = 0; e2 < 3; e2++) { int v = tri[k+e2]; if (!map.TryGetValue(v, out int id)) { id = map.Count + 1; map[v] = id; var lp = Quaternion.Inverse(ht.rotation) * (smr.transform.position + smr.transform.rotation * pv[v] - ht.position); ob.Append($"v {lp.x:0.000000} {lp.y:0.000000} {lp.z:0.000000}\n"); } fs.Append(" " + id); } fs.Append("\n"); }
            File.WriteAllText($"{Dir}/hold_f264_{(l?"L":"R")}.obj", ob.ToString() + fs.ToString()); UnityEngine.Object.DestroyImmediate(baked);
        }
        File.WriteAllText(Dir + "/hold_angles_f264.csv", csv.ToString());
    }
    static float Thumb(Animator an, bool l, Vector3 hc, Vector3 hax, out float flex)
    {
        var a = an.GetBoneTransform(l ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal); var b = an.GetBoneTransform(l ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate); var c = an.GetBoneTransform(l ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal);
        Vector3 tip = c.childCount > 0 ? c.GetChild(0).position : c.position + (c.position - b.position); flex = Vector3.Angle(b.position - a.position, c.position - b.position) + Vector3.Angle(c.position - b.position, tip - c.position);
        Vector3 v = tip - hc, v2 = c.position - hc; float d1 = (v - hax * Vector3.Dot(v, hax)).magnitude, d2 = (v2 - hax * Vector3.Dot(v2, hax)).magnitude; return (Mathf.Min(d1, d2) - 0.0163f) * 1000f;
    }
    // barfit.py bar centre: knuckle mean + palm normal * (skin + 13.5 + 2.8 mm)
    static Vector3 BarC(Animator an, bool l, out Vector3 nrm)
    {
        var f = Fing(l); var wr = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand).position;
        Vector3 i1 = an.GetBoneTransform(f[0]).position, p1 = an.GetBoneTransform(f[9]).position, th = an.GetBoneTransform(f[12]).position;
        nrm = Vector3.Cross(i1 - wr, p1 - wr).normalized; if (Vector3.Dot(nrm, th - wr) < 0) nrm = -nrm;
        Vector3 km = (i1 + an.GetBoneTransform(f[3]).position + an.GetBoneTransform(f[6]).position + p1) * 0.25f;
        return km + nrm * ((l ? 0.0140f : 0.0158f) + 0.0135f + 0.0028f);
    }
    // curl: per finger sum of joint flex angles (metacarpal->prox->inter->dist->tip), mean over index..pinky, deg
    // curl: per finger SIGNED flex sum (MCP+PIP+DIP, + = toward the palm, about Cross(metacarpal dir, palm normal)), mean index..pinky, deg;
    // tip: mean fingertip distance to the rendered handle line minus bar+glove radius (mm)
    static float Curl(Animator an, bool l, Vector3 hc, Vector3 hax, out float tipmm)
    {
        var f = Fing(l); var wr = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand).position; float s = 0, ts = 0; int n = 0; Vector3 nn; BarC(an, l, out nn);
        for (int k = 0; k < 4; k++)
        {
            var a = an.GetBoneTransform(f[k * 3]); var b = an.GetBoneTransform(f[k * 3 + 1]); var c = an.GetBoneTransform(f[k * 3 + 2]); if (!a || !b || !c) continue;
            Vector3 tip = c.childCount > 0 ? c.GetChild(0).position : c.position + (c.position - b.position);
            Vector3 m = (a.position - wr).normalized, ax = Vector3.Cross(m, nn).normalized;
            s += Vector3.SignedAngle(m, b.position - a.position, ax) + Vector3.SignedAngle(b.position - a.position, c.position - b.position, ax) + Vector3.SignedAngle(c.position - b.position, tip - c.position, ax); n++;
            Vector3 v = tip - hc; ts += ((v - hax * Vector3.Dot(v, hax)).magnitude - 0.0163f) * 1000f;
        }
        tipmm = n > 0 ? ts / n : -1; return n > 0 ? s / n : -1;
    }
    static readonly int N125 = int.TryParse(Environment.GetEnvironmentVariable("D125_N"), out var nn125) ? nn125 : 316;   // krun10r: capture length (default 316 = original); whole/cuff flush stays at i==315
    public static void Run()
    {
        Directory.CreateDirectory(Dir + "/hands");
        EditorSceneManager.OpenScene(SkiViewBuilder.SCENE);
        { var gl = Environment.GetEnvironmentVariable("D125_GEAR_LIST"); var gsb = new StringBuilder("asset,importBlendShapes,mesh,blendshape\n");
          if (!string.IsNullOrEmpty(gl)) foreach (var gp in gl.Split(';')) { var mi = AssetImporter.GetAtPath(gp) as ModelImporter; string ib = mi == null ? "NOIMPORTER" : mi.importBlendShapes.ToString();
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(gp).OfType<Mesh>()) { if (m.blendShapeCount == 0) gsb.Append(gp + "," + ib + "," + m.name + ",<none>\n"); for (int bi = 0; bi < m.blendShapeCount; bi++) gsb.Append(gp + "," + ib + "," + m.name + "," + m.GetBlendShapeName(bi) + "\n"); } }
          File.WriteAllText(Dir + "/gear_blendshapes.csv", gsb.ToString()); Debug.Log("D125GEAR logged"); }
        { int roots=0, miss=0; foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) { roots++; foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (mb==null) miss++; Debug.Log("[D125] root "+go.name+" active="+go.activeSelf+" comps="+string.Join(",", Array.ConvertAll(go.GetComponents<Component>(), x => x==null?"NULL":x.GetType().FullName))); } Debug.Log($"[D125] roots={roots} missing={miss} all={UnityEngine.Object.FindObjectsByType<SkiViewGame>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}"); }
        var g = UnityEngine.Object.FindFirstObjectByType<SkiViewGame>(); g.autopilot = true; g.bcExtraRise += 0.15f; int oldMph = PlayerPrefs.GetInt(SkiViewGame.MPH_PREF, 34), oldRope = PlayerPrefs.GetInt(SkiViewGame.ROPE_PREF, 0); PlayerPrefs.SetInt(SkiViewGame.MPH_PREF, 36); PlayerPrefs.SetInt(SkiViewGame.ROPE_PREF, SkiViewGame.SETUP_ROPES - 1);
        int q = Array.FindIndex(QualitySettings.names, nm => nm.Contains("PC")); if (q >= 0) QualitySettings.SetQualityLevel(q, true);
        float dt = 1f / 29.97f; int W = 480, H = 360;
        for (float t = 0; t < 400f && !(g.mode == SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt) g.SimulateFor(dt);
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); rt.Create(); var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        var sb = new StringBuilder("f,buoy,relL,relR,side,bend,maxStretch,edgesOver2,palmToBar_mm,curlSigned_deg,tipToBar_mm,distHandleWrist,foreArmMaxStretch,foreArmOver2,elbowDeg,thumbToBar_mm,thumbFlex_deg,twistDeg,upperArmMax,thumbWrapDeg,indexWrapDeg\n");
        int n = N125;
        for (int i = 0; i < n; i++)
        {
            if (i > 0 && i % 100 == 0) { Resources.UnloadUnusedAssets(); GC.Collect(); }
            var rig = g.rig; var cam = g.cam;
            if (rig != null) { var hgo = rig.GetComponentInChildren<SkierHandleGrip>(); if (hgo != null) { var e1 = Environment.GetEnvironmentVariable("D125_SHARE"); if (e1 != null) hgo.forearmTwistShare = float.Parse(e1); var e2 = Environment.GetEnvironmentVariable("D125_BEND"); if (e2 != null) { var fi = typeof(SkierHandleGrip).GetField("maxWristBendDeg"); if (fi != null) fi.SetValue(hgo, float.Parse(e2)); } var e3 = Environment.GetEnvironmentVariable("D125_TWCAP"); if (e3 != null) { var ft = typeof(SkierHandleGrip).GetField("maxForearmTwistDeg"); if (ft != null) ft.SetValue(hgo, float.Parse(e3)); } var cs0 = rig.GetComponent<SkierCorrectiveShapes>() ?? rig.animator.GetComponent<SkierCorrectiveShapes>(); if (cs0 && Environment.GetEnvironmentVariable("D125_NOCORR") != null) cs0.maxWeight = 0f; var cd0 = rig.animator.GetComponent<SkierClavicleDrive>(); if (cd0 && Environment.GetEnvironmentVariable("D125_NOCLAV") != null) cd0.maxDeg = 0f; var ecm = Environment.GetEnvironmentVariable("D125_CLAVMAX"); if (cd0 && ecm != null) cd0.maxDeg = float.Parse(ecm); var ecf = Environment.GetEnvironmentVariable("D125_CLAVFRAC"); if (cd0 && ecf != null) cd0.swingFraction = float.Parse(ecf); var ep = Environment.GetEnvironmentVariable("D125_RPOLE"); if (ep != null) { var fp = typeof(SkierRig).GetField("rElbowPole"); var sp = ep.Split(','); if (fp != null) fp.SetValue(rig, new Vector3(float.Parse(sp[0]), float.Parse(sp[1]), float.Parse(sp[2]))); } var et = Environment.GetEnvironmentVariable("D125_RTUCK"); if (et != null) { var ft2 = typeof(SkierRig).GetField("rElbowTuck"); if (ft2 != null) ft2.SetValue(rig, float.Parse(et)); } var eset = Environment.GetEnvironmentVariable("D125_SET"); if (eset != null) foreach (var kv in eset.Split(';')) { if (kv.Length == 0) continue; var pr2 = kv.Split('='); var tgt = pr2[0].StartsWith("hg.") ? (object)hgo : rig; var nm = pr2[0].Replace("hg.", ""); var fi2 = tgt.GetType().GetField(nm); if (fi2 == null) { Debug.LogWarning("[D125] no field " + nm); continue; } var vv2 = pr2[1].Split(','); if (fi2.FieldType == typeof(Vector3)) fi2.SetValue(tgt, new Vector3(float.Parse(vv2[0]), float.Parse(vv2[1]), float.Parse(vv2[2]))); else if (fi2.FieldType == typeof(int)) fi2.SetValue(tgt, int.Parse(vv2[0])); else fi2.SetValue(tgt, float.Parse(vv2[0])); } var e4 = Environment.GetEnvironmentVariable("D125_MINREACH"); if (e4 != null) { var fr = typeof(SkierRig).GetField("freeMinReach"); if (fr != null) fr.SetValue(rig, float.Parse(e4)); } } }
            foreach (var smr in g.skier.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.forceMatrixRecalculationPerRender = true;
            if (rig != null && Environment.GetEnvironmentVariable("D125_TWIST_OFF") == "1") { var twc = rig.GetComponentInChildren<SkierForearmTwist>(); if (twc != null) twc.driverOn = false; }   // [v1c3] test-only driver off, harness side
            CurF = i;
            // [twist] c35e642-only vertex-index debug (v6555..) removed: ship_j LOD0 has fewer verts
            if (rig != null && rig.animator != null && i >= 0)
            {
                var an = rig.animator; Vector3 hc = g.handle.position, hax = g.handle.up; if (Environment.GetEnvironmentVariable("D125_SKIN") != null) SkinDump(an, i); TwistQA(rig, g.handle, i); HHQA(g, rig, i); WholeQA(rig, i); LegFieldQA(rig, i); KneeQA(rig, g.BoatFwd, i); LegQA(rig, i);
                foreach (bool l in new[] { true, false })
                {
                    var ht = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); var la = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); var mp = an.GetBoneTransform(l ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                    float wb = Vector3.Angle(ht.position - la.position, mp.position - ht.position);
                    Stretch(an, l, out int c2, out float mx); Stretch(an, l, out int fc2, out float fmx, "ForeArm"); Vector3 nn; var bc = BarC(an, l, out nn); var v = bc - hc; float pb = (v - hax * Vector3.Dot(v, hax)).magnitude * 1000f;
                    sb.Append($"{i},{g.sim.nextBuoy},{rig.ReleaseL:0.00},{rig.ReleaseR:0.00},{(l ? "L" : "R")},{wb:0.0},{mx:0.00},{c2},{pb:0.0},{Curl(an, l, hc, hax, out float tipmm):0.0},{tipmm:0.0},{Vector3.Distance(ht.position, hc):0.00},{fmx:0.00},{fc2},{Vector3.Angle(an.GetBoneTransform(l ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm).position - la.position, ht.position - la.position):0.0},{Thumb(an, l, hc, hax, out float thf):0.0},{thf:0.0},{Tw(rig, l):0.0},{UA(an, l):0.00},{Wrap(an, l, 4):0.0},{Wrap(an, l, 0):0.0}\n");
                    Pen(rig, g.handle, l);
                    Elb(rig, g.handle, l, i);
                }
                if (i == 277) { foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { if (!r.name.EndsWith("Body_LOD0")) continue; var bs = new HashSet<Transform>(r.bones); foreach (var hb in new[]{HumanBodyBones.RightHand, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightMiddleDistal}) { var tt = an.GetBoneTransform(hb); Debug.Log($"[D125] {hb} {tt.name} inSMR={bs.Contains(tt)} loc={tt.localEulerAngles}"); } Debug.Log("[D125] smr bones with RightHandIndex: " + string.Join(",", Array.ConvertAll(Array.FindAll(r.bones, b => b && b.name.Contains("RightHandIndex")), b => b.name + "@" + b.parent.name + " " + b.GetInstanceID()))); Debug.Log("[D125] animator RightIndexProximal id " + an.GetBoneTransform(HumanBodyBones.RightIndexProximal).GetInstanceID()); }
                  var hR = an.GetBoneTransform(HumanBodyBones.RightHand); Debug.Log($"[D125] R hand up={hR.up} fwd={hR.forward} right={hR.right}"); }
                if (i == 264) HoldDump(an);
                if (Array.IndexOf(Shots, i) >= 0 || RB1Shot(g.rig, i) || Array.IndexOf(GateF, i) >= 0)
                {
                    Vector3 bfh = g.BoatFwd; bfh.y = 0; bfh.Normalize(); var cp = cam.transform.position; var cr = cam.transform.rotation; float cf = cam.fieldOfView;
                    foreach (bool l in new[] { true, false })
                    {
                        Vector3 nn; var bc = BarC(an, l, out nn);
                        foreach (var vw in new[] { "wide", "boat", "palm", "elbow", "shfront", "shback", "thumb", "palmX", "elbowX", "pitX" })
                        {
                            cam.transform.position = vw == "wide" ? bc + bfh * 2.5f + Vector3.up * 0.8f : vw == "boat" ? bc + bfh * 0.35f + Vector3.up * 0.10f : bc + nn * 0.30f + Vector3.up * 0.05f; cam.transform.LookAt(bc); cam.fieldOfView = 35f; cam.nearClipPlane = 0.02f;  if (vw == "boat" && l) Debug.Log($"[D125] f{i} smr=" + string.Join(";", Array.ConvertAll(g.skier.GetComponentsInChildren<SkinnedMeshRenderer>(true), x => x.name + ":" + x.enabled + ":" + x.gameObject.activeInHierarchy + ":" + x.bounds.center)) + $" bc={bc} hand={an.GetBoneTransform(HumanBodyBones.LeftHand).position} cam={cam.transform.position} skier={g.SkierPos}");
                            if (vw == "shfront" || vw == "shback") { var ua = an.GetBoneTransform(l ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm).position; var ch = an.GetBoneTransform(HumanBodyBones.Chest).position; var tgt = Vector3.Lerp(ua, ch, 0.35f); cam.transform.position = tgt + (vw == "shfront" ? bfh : -bfh) * 0.55f + Vector3.up * 0.20f; cam.transform.LookAt(tgt); cam.fieldOfView = 40f; cam.nearClipPlane = 0.02f; }
                            if (vw == "thumb") { var td = an.GetBoneTransform(l ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal).position; var ti = an.GetBoneTransform(l ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate).position; var tg = (td + ti) * 0.5f; var off = Vector3.ProjectOnPlane(tg - bc, nn); if (off.sqrMagnitude < 1e-6f) off = Vector3.up; cam.transform.position = tg + off.normalized * 0.06f + nn * 0.16f + Vector3.up * 0.04f; cam.transform.LookAt(tg); cam.fieldOfView = 28f; cam.nearClipPlane = 0.01f; }
                            if (vw == "elbow") { var el = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm).position; cam.transform.position = el + bfh * 0.45f + Vector3.up * 0.15f; cam.transform.LookAt(el); cam.fieldOfView = 35f; cam.nearClipPlane = 0.02f; }
                            if (vw == "palmX" || vw == "elbowX" || vw == "pitX") {   // v1f QA: camera from OUTSIDE the body (away from the chest), so the hand / elbow / armpit is not hidden behind skin
                                var chP = an.GetBoneTransform(HumanBodyBones.Chest).position; var uaP = an.GetBoneTransform(l ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm).position; var elP = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm).position;
                                Vector3 tg = vw == "palmX" ? bc : vw == "elbowX" ? elP : Vector3.Lerp(uaP, elP, 0.25f); Vector3 dO = tg - chP; dO.y = 0; dO = dO.sqrMagnitude > 1e-6f ? dO.normalized : bfh;
                                Vector3 dir = vw == "palmX" ? (dO * 0.45f + bfh * 0.85f + Vector3.up * 0.15f) : vw == "elbowX" ? (dO * 0.8f + bfh * 0.45f + Vector3.up * 0.05f) : (dO * 0.7f + bfh * 0.5f - Vector3.up * 0.5f);
                                cam.transform.position = tg + dir.normalized * (vw == "palmX" ? 0.45f : vw == "elbowX" ? 0.65f : 0.60f); cam.transform.LookAt(tg); cam.fieldOfView = vw == "palmX" ? 32f : 40f; cam.nearClipPlane = 0.02f; }
                            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                            var pv = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = pv;
                            File.WriteAllBytes($"{Dir}/hands/f{i:00000}_{(l ? "L" : "R")}_{vw}.png", tex.EncodeToPNG());
                        }
                    }
                    cam.transform.position = cp; cam.transform.rotation = cr; cam.fieldOfView = cf;
                }
            }
            CuffQA(g, g.rig, g.cam, rt, tex, W, H, i); g.SimulateFor(dt);
        }
        TwistFlush();         File.WriteAllText(Dir + "/metrics.csv", sb.ToString()); var ws = new StringBuilder(); foreach (var kv in Worst) ws.Append($"{kv.Key},{kv.Value}\n"); File.WriteAllText(Dir + "/over2_bones.csv", ws.ToString()); File.WriteAllText(Dir + "/forearm_over2.csv", FaLog.ToString()); File.WriteAllText(Dir + "/upperarm_over18.csv", UaLog.ToString()); File.WriteAllText(Dir + "/shoulder_pose.csv", ShLog.ToString()); File.WriteAllText(Dir + "/region_over2.csv", RgLog.ToString()); File.WriteAllText(Dir + "/thumb_pen.csv", PenLog.ToString()); File.WriteAllText(Dir + "/elbow.csv", ElbLog.ToString()); File.WriteAllText(Dir + "/p4N3_shoulder_true.csv", ShTrue.ToString());
        PlayerPrefs.SetInt(SkiViewGame.MPH_PREF, oldMph); PlayerPrefs.SetInt(SkiViewGame.ROPE_PREF, oldRope); PlayerPrefs.Save();
        Debug.Log("[D125] done");
        if (Environment.GetEnvironmentVariable("D125_K60") == "1") KneeLoop(59.94f, "k60");
        if (Environment.GetEnvironmentVariable("D125_K30") == "1") KneeLoop(29.97f, "k30");
        if (Environment.GetEnvironmentVariable("K125_OUT") != null) KarthikOverlay125.Run();
    }
    // [knee] light loop at a given pacing: rig knee state per frame (no render, no bake), for loop/pacing independence
    static void KneeLoop(float fps, string tag)
    {
        EditorSceneManager.OpenScene(SkiViewBuilder.SCENE);
        var g = UnityEngine.Object.FindFirstObjectByType<SkiViewGame>(); g.autopilot = true; g.bcExtraRise += 0.15f; int oldMph = PlayerPrefs.GetInt(SkiViewGame.MPH_PREF, 34), oldRope = PlayerPrefs.GetInt(SkiViewGame.ROPE_PREF, 0); PlayerPrefs.SetInt(SkiViewGame.MPH_PREF, 36); PlayerPrefs.SetInt(SkiViewGame.ROPE_PREF, SkiViewGame.SETUP_ROPES - 1);
        int q = Array.FindIndex(QualitySettings.names, nm => nm.Contains("PC")); if (q >= 0) QualitySettings.SetQualityLevel(q, true);
        float dt = 1f / fps;
        for (float t = 0; t < 400f && !(g.mode == SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt) g.SimulateFor(dt);
        var BF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance; var sb = new StringBuilder("f,t,buoy,knee,kneeR,kneeTrim,kneeDrop,kneeS,kneeBal,b1Slide,relB1,pivotW,hipsX,hipsY,hipsZ\n");
        int n = Mathf.RoundToInt(N125 * fps / 29.97f);
        for (int i = 0; i < n; i++)
        {
            var rig = g.rig; Func<string, float> F = nm => { var f = typeof(SkierRig).GetField(nm, BF); return f != null && f.FieldType == typeof(float) ? (float)f.GetValue(rig) : float.NaN; };
            var hp = rig.animator.GetBoneTransform(HumanBodyBones.Hips).position;
            sb.Append($"{i},{i * dt:0.0000},{g.sim.nextBuoy},{rig.KneeDeg:0.000},{rig.KneeRDeg:0.000},{F("kneeTrim"):0.000},{F("kneeDrop"):0.0000},{F("kneeS"):0.000},{F("kneeBal"):0.0000},{rig.B1Slide:0.0000},{rig.RelB1:0.000},{rig.PivotW:0.000},{hp.x:0.0000},{hp.y:0.0000},{hp.z:0.0000}\n");
            g.SimulateFor(dt);
        }
        File.WriteAllText(Dir + "/knee_" + tag + ".csv", sb.ToString());
        PlayerPrefs.SetInt(SkiViewGame.MPH_PREF, oldMph); PlayerPrefs.SetInt(SkiViewGame.ROPE_PREF, oldRope); PlayerPrefs.Save();
        Debug.Log("[D125] kneeloop " + tag + " frames=" + n);
    }

    static Dictionary<string, BinaryWriter> skw = new Dictionary<string, BinaryWriter>();
    static void SkinDump(Animator an, int f)
    {
        foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!r.name.Contains("Body_LOD")) continue; string lod = r.name.Substring(r.name.Length - 4); var m = r.sharedMesh; var bn = r.bones;
            if (!skw.TryGetValue(lod, out var w))
            {
                using (var h = new BinaryWriter(File.Create($"{Dir}/skin_{lod}_static.bin")))
                {
                    var v = m.vertices; var bw = m.boneWeights; var t = m.triangles; h.Write(v.Length); h.Write(bn.Length); h.Write(t.Length);
                    foreach (var x in v) { h.Write(x.x); h.Write(x.y); h.Write(x.z); }
                    foreach (var b in bw) { h.Write(b.boneIndex0); h.Write(b.boneIndex1); h.Write(b.boneIndex2); h.Write(b.boneIndex3); h.Write(b.weight0); h.Write(b.weight1); h.Write(b.weight2); h.Write(b.weight3); }
                    foreach (var x in t) h.Write(x);
                    foreach (var M in m.bindposes) for (int k = 0; k < 16; k++) h.Write(M[k]);
                }
                File.WriteAllLines($"{Dir}/skin_{lod}_bones.txt", Array.ConvertAll(bn, b => b ? b.name : "?"));
                w = new BinaryWriter(File.Create($"{Dir}/skin_{lod}_frames.bin")); skw[lod] = w;
            }
            var baked = new Mesh(); r.BakeMesh(baked, true); var pv = baked.vertices; w.Write(f);
            var W2L = r.transform.worldToLocalMatrix; var bp = m.bindposes;
            for (int j = 0; j < bn.Length; j++) { var S = W2L * bn[j].localToWorldMatrix * bp[j]; for (int k = 0; k < 16; k++) w.Write(S[k]); }
            foreach (var x in pv) { w.Write(x.x); w.Write(x.y); w.Write(x.z); }
            w.Flush(); UnityEngine.Object.DestroyImmediate(baked);
        }
    }

    // ===================== [twist] FOREARM-TWIST v1b QA (Diego, #125) =====================
    static StringBuilder TwLog = new StringBuilder("f,side,variant,gripShare,share,handRoll,foreDeg,twistDeg,step,faMinTriRatio,faMinTri,faMaxEdge,faMaxEdgeV,step_gt10\n");
    static BinaryWriter IdW; static List<string> IdNames;
    static int[] faTriL, faTriR; static float[] faAreaRest; static int[] faEdgeA, faEdgeB; static float[] faEdgeRest; static bool[] faEdgeL; static Mesh twBake;
    static readonly int[] GateF = Array.ConvertAll((Environment.GetEnvironmentVariable("D125_GATE_FRAMES") ?? "275,277,283,304,305").Split(','), int.Parse);   // v1c pinch gate frames (off run: R 275 min tri, 277 max roll, 283 wrap; L 304/305)
    static float rb1Best = -1f; static int rb1Frame = -1, rb1Count = 0; static bool rb1Open = false, rb1Done = false;
    static readonly FieldInfo[] RigTgt = { typeof(SkierRig).GetField("armTL", BindingFlags.NonPublic|BindingFlags.Instance), typeof(SkierRig).GetField("armTR", BindingFlags.NonPublic|BindingFlags.Instance), typeof(SkierRig).GetField("armTgtL", BindingFlags.NonPublic|BindingFlags.Instance), typeof(SkierRig).GetField("armTgtR", BindingFlags.NonPublic|BindingFlags.Instance) };
    // reach_B1 = first contiguous segment with ReleaseR >= 0.9 (R hand free-reaching); close-ups for every frame of it (cap 24); reported frame = max ReleaseR (first max)
    static bool RB1Shot(SkierRig rig, int i) {
        if (rig == null || rb1Done) return false; float r = rig.ReleaseR;
        if (r >= 0.9f) { rb1Open = true; if (r > rb1Best) { rb1Best = r; rb1Frame = i; } rb1Count++; if (rb1Count > 24) return false; return true; }
        if (rb1Open) { rb1Done = true; Debug.Log($"[D125T] reachB1 frame={rb1Frame} releaseR={rb1Best:0.000} segFrames={rb1Count}"); }
        return false; }
    static void FaInit(SkinnedMeshRenderer smr, StringBuilder imp) {
        var m = smr.sharedMesh; var bw = m.boneWeights; var bb = smr.bones; var tri = m.triangles; int nv = m.vertexCount;
        var fl = new float[nv]; var fr = new float[nv];
        for (int v = 0; v < nv; v++) { var w = bw[v]; int[] bi = { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 }; float[] ww = { w.weight0, w.weight1, w.weight2, w.weight3 };
            for (int k = 0; k < 4; k++) { var t = bb[bi[k]]; if (!t || ww[k] <= 0f) continue; string nm = t.name; if (nm.EndsWith("LeftForeArm") || nm == "forearm_twist_L") fl[v] += ww[k]; if (nm.EndsWith("RightForeArm") || nm == "forearm_twist_R") fr[v] += ww[k]; } }
        var L = new List<int>(); var R = new List<int>(); var vs = m.vertices; var ar = new List<float>();
        var ea = new List<int>(); var eb = new List<int>(); var el = new List<bool>(); var seen = new HashSet<long>();
        for (int t = 0; t < tri.Length; t += 3) { int a = tri[t], b = tri[t+1], c = tri[t+2];
            bool isL = fl[a] > 0.5f && fl[b] > 0.5f && fl[c] > 0.5f, isR = fr[a] > 0.5f && fr[b] > 0.5f && fr[c] > 0.5f; if (!isL && !isR) continue;
            (isL ? L : R).Add(t);
            foreach (var e in new[]{ (a,b),(b,c),(c,a) }) { int x = Math.Min(e.Item1,e.Item2), y = Math.Max(e.Item1,e.Item2); long key = (long)x * 1000003L + y; if (seen.Add(key)) { ea.Add(x); eb.Add(y); el.Add(isL); } } }
        faTriL = L.ToArray(); faTriR = R.ToArray(); faEdgeA = ea.ToArray(); faEdgeB = eb.ToArray(); faEdgeL = el.ToArray();
        twBake = new Mesh(); smr.BakeMesh(twBake, true);   // rest = frame-0 BakeMesh is posed, so use the bind-space mesh instead:
        faAreaRest = new float[tri.Length / 3]; foreach (int t in faTriL.Concat(faTriR)) faAreaRest[t / 3] = Vector3.Cross(vs[tri[t+1]] - vs[tri[t]], vs[tri[t+2]] - vs[tri[t]]).magnitude * 0.5f;
        faEdgeRest = new float[faEdgeA.Length]; for (int k = 0; k < faEdgeA.Length; k++) faEdgeRest[k] = (vs[faEdgeA[k]] - vs[faEdgeB[k]]).magnitude;
        imp.Append($"forearm_tris_L,{faTriL.Length}\nforearm_tris_R,{faTriR.Length}\nforearm_edges,{faEdgeA.Length}\nforearm_tri_rule,all 3 verts weight(ForeArm+forearm_twist)>0.5; rest=sharedMesh (bind space) area; posed=BakeMesh(useScale) area\n"); }
    static void TwistQA(SkierRig rig, Transform handle, int i) {
        if (rig == null || rig.animator == null) return; var an = rig.animator; var tw = an.GetComponent<SkierForearmTwist>();
        SkinnedMeshRenderer smr = null; foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) smr = r;
        if (i == 0) { var imp = new StringBuilder("key,value\n");
            imp.Append($"twist_component,{(tw ? "yes" : "no")}\n"); if (tw) imp.Append($"variant,{tw.Variant}\ndriverOn,{tw.driverOn}\nshare,{tw.share}\ngripShare,{tw.GripShare}\ngripShareDefault,{tw.GripShareDefault}\nready,{tw.Ready}\n");
            var path = AssetDatabase.GetAssetPath(an.avatar); imp.Append($"avatar_asset,{path}\navatar_isHuman,{an.avatar && an.avatar.isHuman}\navatar_isValid,{an.avatar && an.avatar.isValid}\n");
            var mi = AssetImporter.GetAtPath(path) as ModelImporter; if (mi != null) { var hb = mi.humanDescription.human; imp.Append($"human_map_count,{hb.Length}\nhuman_map_has_twist,{hb.Any(h => h.boneName.Contains("twist"))}\n"); }
            foreach (HumanBodyBones hbb in Enum.GetValues(typeof(HumanBodyBones))) { if (hbb == HumanBodyBones.LastBone) continue; var t = an.GetBoneTransform(hbb); if (t && t.name.Contains("twist")) imp.Append($"MAPPED_TWIST,{hbb}={t.name}\n"); }
            foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { var bp = r.sharedMesh.bindposes; imp.Append($"smr,{r.name},bones={r.bones.Length},bindposes={bp.Length},verts={r.sharedMesh.vertexCount},twistInBones={r.bones.Count(b => b && b.name.Contains("twist"))}\n");
                var bs = new StringBuilder("bone,m00,m01,m02,m03,m10,m11,m12,m13,m20,m21,m22,m23\n"); for (int k = 0; k < bp.Length; k++) { var M = bp[k]; bs.Append((r.bones[k] ? r.bones[k].name : "null")); for (int rr = 0; rr < 3; rr++) for (int cc = 0; cc < 4; cc++) bs.Append("," + M[rr, cc].ToString("R")); bs.Append("\n"); }
                File.WriteAllText($"{Dir}/bindposes_{r.name}.csv", bs.ToString()); }
            if (smr) FaInit(smr, imp); File.WriteAllText(Dir + "/import_checks.csv", imp.ToString()); Debug.Log("[D125T] import checks written");
            IdNames = new List<string>(); IdW = new BinaryWriter(File.Open(Dir + "/identity.bin", FileMode.Create)); }
        // identity dump: world pos+rot of both hands and every transform under them (fingers, thumbs), handle, bar centres, reach targets
        var vals = new List<float>(); var names = i == 0 ? IdNames : null;
        foreach (bool l in new[] { true, false }) { var h = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            foreach (var t in h.GetComponentsInChildren<Transform>(true)) { var p = t.position; var q = t.rotation; if (q.w < 0) { q.x = -q.x; q.y = -q.y; q.z = -q.z; q.w = -q.w; } vals.AddRange(new[]{ p.x, p.y, p.z, q.x, q.y, q.z, q.w }); if (names != null) names.Add("T:" + t.name); } }
        { var p = handle.position; var q = handle.rotation; vals.AddRange(new[]{ p.x, p.y, p.z, q.x, q.y, q.z, q.w }); if (names != null) names.Add("handle"); }
        var hg = rig.GetComponentInChildren<SkierHandleGrip>(); if (hg) foreach (bool l in new[] { true, false }) { var c = l ? hg.BarCentreL : hg.BarCentreR; Vector3 nn; var bc = BarC(an, l, out nn); var hc = handle.position; var hax = handle.up; var v = bc - hc; float pb = (v - hax * Vector3.Dot(v, hax)).magnitude;
            vals.AddRange(new[]{ c.x, c.y, c.z, bc.x, bc.y, bc.z, pb, 0f, 0f, 0f, 0f, 0f, 0f, 0f }); if (names != null) { names.Add("barCentre" + (l ? "L" : "R") + "+BarC+palmToBar(m)"); names.Add("pad"); } }
        foreach (var fi in RigTgt) { if (fi == null) continue; var v = (Vector3)fi.GetValue(rig); vals.AddRange(new[]{ v.x, v.y, v.z, 0f, 0f, 0f, 0f }); if (names != null) names.Add("rig." + fi.Name); }
        IdW.Write(i); IdW.Write(vals.Count); foreach (var x in vals) IdW.Write(x);
        // forearm triangle area ratio + edge stretch on Body_LOD0
        if (smr && faTriL != null) { smr.BakeMesh(twBake, true); var vs = twBake.vertices; var tri = smr.sharedMesh.triangles;
            foreach (bool l in new[] { true, false }) { float mn = float.MaxValue; int mt = -1; foreach (int t in (l ? faTriL : faTriR)) { float a0 = faAreaRest[t / 3]; if (a0 < 1e-12f) continue; float a = Vector3.Cross(vs[tri[t+1]] - vs[tri[t]], vs[tri[t+2]] - vs[tri[t]]).magnitude * 0.5f; float r = a / a0; if (r < mn) { mn = r; mt = t / 3; } }
                float mx = 0f; int mv = -1; for (int k = 0; k < faEdgeA.Length; k++) { if (faEdgeL[k] != l || faEdgeRest[k] < 1e-9f) continue; float r = (vs[faEdgeA[k]] - vs[faEdgeB[k]]).magnitude / faEdgeRest[k]; if (r > mx) { mx = r; mv = faEdgeA[k]; } }
                float hr = tw ? (l ? tw.HandRollL : tw.HandRollR) : float.NaN, td = tw ? (l ? tw.TwistL : tw.TwistR) : float.NaN, st = tw ? (l ? tw.StepL : tw.StepR) : float.NaN;
                TwLog.Append($"{i},{(l ? "L" : "R")},{(tw ? tw.Variant : "-")},{(hg ? hg.forearmTwistShare : -1f):0.000},{(tw ? tw.share : -1f):0.000},{hr:0.000},{(tw ? (l ? tw.ForeL : tw.ForeR) : float.NaN):0.000},{td:0.000},{st:0.000},{mn:0.00000},{mt},{mx:0.00000},{mv},{(Mathf.Abs(st) > 10f ? 1 : 0)}\n"); } } }
    // [HANDLE-HEIGHT harness] per-frame camera / sim / handle / torso geometry (QA only)
    static StringBuilder HHLog = new StringBuilder("f,camPx,camPy,camPz,camQx,camQy,camQz,camQw,camFov,skPx,skPy,skPz,lat,latVel,stretch,radius,hPx,hPy,hPz,ropeN,rope0x,rope0y,rope0z,ropeLx,ropeLy,ropeLz,ropeMx,ropeMy,ropeMz,leanDeg,backLeanDeg,hBelowSh_m,hFwdAxis_m,hLatMid_m,headTopY,waterY,headH,lineDeg,hipToShM\n");
    static void HHQA(SkiViewGame g, SkierRig rig, int i)
    {
        var an = rig.animator; Func<HumanBodyBones, Vector3> P = b => { var t = an.GetBoneTransform(b); return t ? t.position : Vector3.zero; };
        var c = g.cam != null ? g.cam.transform : null; Vector3 cp = c ? c.position : Vector3.zero; Quaternion cq = c ? c.rotation : Quaternion.identity; float fov = g.cam ? g.cam.fieldOfView : 0f;
        Vector3 sk = g.SkierPos, hp = g.handle ? g.handle.position : Vector3.zero;
        int rn = g.rope ? g.rope.positionCount : 0; Vector3 r0 = rn > 0 ? g.rope.GetPosition(0) : Vector3.zero, rl = rn > 0 ? g.rope.GetPosition(rn - 1) : Vector3.zero, rm = rn > 0 ? g.rope.GetPosition(rn / 2) : Vector3.zero;
        Vector3 shM = (P(HumanBodyBones.LeftUpperArm) + P(HumanBodyBones.RightUpperArm)) * 0.5f, hipM = (P(HumanBodyBones.LeftUpperLeg) + P(HumanBodyBones.RightUpperLeg)) * 0.5f;
        Vector3 ax = (shM - hipM); float axL = ax.magnitude; ax = axL > 1e-5f ? ax / axL : Vector3.up;
        float lean = Vector3.Angle(ax, Vector3.up);
        Vector3 toBoat = g.BoatFwd; Vector3 fwdH = Vector3.ProjectOnPlane(rig.transform.forward, Vector3.up).normalized;
        // back-lean: torso axis tilt away from the boat (toward the skier's back) in the vertical plane through the rope direction (handle -> pylon horizontal)
        Vector3 rd = rn > 0 ? (rl - hp) : toBoat; rd.y = 0f; if (rd.sqrMagnitude < 1e-6f) rd = fwdH; rd.Normalize(); if (Vector3.Dot(rd, (r0 - hp)) < 0f && rn > 0) { rd = r0 - hp; rd.y = 0; rd.Normalize(); }
        float back = Mathf.Atan2(-Vector3.Dot(ax, rd), ax.y) * Mathf.Rad2Deg;
        Vector3 hs = hp - shM; float below = -Vector3.Dot(hs, ax); Vector3 perp = hs + ax * below; Vector3 bar = (P(HumanBodyBones.RightUpperArm) - P(HumanBodyBones.LeftUpperArm)); bar = Vector3.ProjectOnPlane(bar, ax).normalized;
        float latM = Vector3.Dot(perp, bar); float fwdA = (perp - bar * latM).magnitude;
        var hd = an.GetBoneTransform(HumanBodyBones.Head); Vector3 htop = hd ? hd.position + hd.up * 0.12f : Vector3.zero; float wy = 0f;
        Vector3 ank = (P(HumanBodyBones.LeftFoot) + P(HumanBodyBones.RightFoot)) * 0.5f; Vector3 sa = shM - ank; float line = Mathf.Atan2(sa.y, new Vector2(sa.x, sa.z).magnitude) * Mathf.Rad2Deg;
        HHLog.Append(string.Join(",", new[] { i.ToString(), F(cp.x), F(cp.y), F(cp.z), F(cq.x), F(cq.y), F(cq.z), F(cq.w), F(fov), F(sk.x), F(sk.y), F(sk.z), F(g.sim.Lateral), F(g.sim.LateralVel), F(g.sim.Stretch), F(g.sim.Radius), F(hp.x), F(hp.y), F(hp.z), rn.ToString(), F(r0.x), F(r0.y), F(r0.z), F(rl.x), F(rl.y), F(rl.z), F(rm.x), F(rm.y), F(rm.z), F(lean), F(back), F(below), F(fwdA), F(latM), F(htop.y), F(wy), F((htop.y - wy) / 1.80f), F(line), F(axL) }) + "\n");
        File.WriteAllText(Dir + "/hh_frames.csv", HHLog.ToString());
    }
    static string F(float v) => v.ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture);
    static void TwistFlush() { CuffFlush(); File.WriteAllText(Dir + "/knee_metrics.csv", KnLog.ToString()); File.WriteAllText(Dir + "/twist_metrics.csv", TwLog.ToString()); if (IdW != null) { IdW.Close(); File.WriteAllLines(Dir + "/identity_names.txt", IdNames); }
        if (!rb1Done && rb1Open) Debug.Log($"[D125T] reachB1 frame={rb1Frame} releaseR={rb1Best:0.000} segFrames={rb1Count} (open at end)"); File.WriteAllText(Dir + "/reach_b1.txt", $"frame={rb1Frame}\nreleaseR={rb1Best:0.000}\nsegFrames={rb1Count}\n"); }

    // [knee] W12 baseline: knee flexion (180 - angle hip->knee->ankle) per leg, rear/front by position along boat fwd, per-frame step
    static StringBuilder KnLog = new StringBuilder("f,kneeL,kneeR,rear,kneeRear,kneeFront,stepRear,stepFront\n"); static float kPrevR = float.NaN, kPrevF = float.NaN;
    static void KneeQA(SkierRig rig, Vector3 fwd, int i) {
        if (rig == null || rig.animator == null) return; var an = rig.animator;
        Func<bool, float> K = l => { var u = an.GetBoneTransform(l ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg).position; var k = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg).position; var a = an.GetBoneTransform(l ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot).position; return Vector3.Angle(k - u, a - k); };
        float kl = K(true), kr = K(false); bool lRear = Vector3.Dot(an.GetBoneTransform(HumanBodyBones.LeftFoot).position - an.GetBoneTransform(HumanBodyBones.RightFoot).position, fwd) < 0;
        float kR = lRear ? kl : kr, kF = lRear ? kr : kl; float sR = float.IsNaN(kPrevR) ? 0 : kR - kPrevR, sF = float.IsNaN(kPrevF) ? 0 : kF - kPrevF; kPrevR = kR; kPrevF = kF;
        KnLog.Append($"{i},{kl:0.000},{kr:0.000},{(lRear ? "L" : "R")},{kR:0.000},{kF:0.000},{sR:0.000},{sF:0.000}\n");
        if (i == N125 - 1) File.WriteAllText(Dir + "/knee_metrics.csv", KnLog.ToString()); }

    // [legs] byte-level leg dump: world pos+rot (raw float32) of Hips + both leg chains incl. toes, every frame -> legs.bin
    static BinaryWriter LegW;
    static void LegQA(SkierRig rig, int i) {
        if (rig == null || rig.animator == null) return; var an = rig.animator;
        if (LegW == null) LegW = new BinaryWriter(File.Open(Dir + "/legs.bin", FileMode.Create));
        LegW.Write(i);
        foreach (var hb in new[] { HumanBodyBones.Hips, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes }) {
            var t = an.GetBoneTransform(hb); Vector3 p = t ? t.position : Vector3.zero; Quaternion q = t ? t.rotation : Quaternion.identity;
            LegW.Write(p.x); LegW.Write(p.y); LegW.Write(p.z); LegW.Write(q.x); LegW.Write(q.y); LegW.Write(q.z); LegW.Write(q.w); }
        if (i == N125 - 1) { LegW.Close(); LegW = null; } }
    // [v1h] whole-mesh QA, Body_LOD0-2: per-edge stretch (posed/rest) max over frames, per-vertex min incident tri area ratio over frames; per-frame maxima
    static Dictionary<string, float[]> WEdge = new Dictionary<string, float[]>(), WVert = new Dictionary<string, float[]>(), WEdgeRest = new Dictionary<string, float[]>(), WTriRest = new Dictionary<string, float[]>(); static Dictionary<string, int[]> WEdgeIdx = new Dictionary<string, int[]>(), WEArg = new Dictionary<string, int[]>(), WVArg = new Dictionary<string, int[]>(); /* p4k LOG ONLY: argmax frames */ static StringBuilder WLog = new StringBuilder("f,lod,maxEdge,maxEdgeV,minTri,minTriV\n"); static Mesh wBake;
    static void WholeQA(SkierRig rig, int i) {
        if (rig == null || rig.animator == null) return; if (wBake == null) wBake = new Mesh();
        foreach (var r in rig.animator.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { if (!r.name.Contains("Body_LOD")) continue; string k = r.name.Substring(r.name.Length - 4); var m = r.sharedMesh; var tri = m.triangles;
            if (!WEdge.ContainsKey(k)) { var rv = m.vertices; var es = new HashSet<long>(); var el = new List<int>(); for (int t = 0; t < tri.Length; t += 3) for (int e = 0; e < 3; e++) { int a = tri[t + e], b = tri[t + (e + 1) % 3]; if (a > b) { int x = a; a = b; b = x; } if (es.Add(((long)a << 32) | (uint)b)) { el.Add(a); el.Add(b); } }
                var ei = el.ToArray(); var er = new float[ei.Length / 2]; for (int e = 0; e < er.Length; e++) er[e] = (rv[ei[2 * e]] - rv[ei[2 * e + 1]]).magnitude; var tr = new float[tri.Length / 3]; for (int t = 0; t < tri.Length; t += 3) tr[t / 3] = Vector3.Cross(rv[tri[t + 1]] - rv[tri[t]], rv[tri[t + 2]] - rv[tri[t]]).magnitude;
                WEdgeIdx[k] = ei; WEdgeRest[k] = er; WTriRest[k] = tr; WEdge[k] = new float[er.Length]; var vv = new float[rv.Length]; for (int v = 0; v < vv.Length; v++) vv[v] = float.MaxValue; WVert[k] = vv; WEArg[k] = new int[er.Length]; WVArg[k] = new int[rv.Length]; }
            r.BakeMesh(wBake, false); var vs = wBake.vertices; var idx = WEdgeIdx[k]; var rest = WEdgeRest[k]; var emx = WEdge[k]; var eag = WEArg[k]; var vag = WVArg[k]; float fm = 0f; int fv = -1;
            for (int e = 0; e < rest.Length; e++) { if (rest[e] < 1e-9f) continue; float q = (vs[idx[2 * e]] - vs[idx[2 * e + 1]]).magnitude / rest[e]; if (q > emx[e]) { emx[e] = q; eag[e] = i; } if (q > fm) { fm = q; fv = idx[2 * e]; } }
            var trr = WTriRest[k]; var vmn = WVert[k]; float tm = float.MaxValue; int tv = -1;
            for (int t = 0; t < tri.Length; t += 3) { float a0 = trr[t / 3]; if (a0 < 1e-12f) continue; float q = Vector3.Cross(vs[tri[t + 1]] - vs[tri[t]], vs[tri[t + 2]] - vs[tri[t]]).magnitude / a0; for (int e = 0; e < 3; e++) if (q < vmn[tri[t + e]]) { vmn[tri[t + e]] = q; vag[tri[t + e]] = i; } if (q < tm) { tm = q; tv = tri[t]; } }
            WLog.Append(FormattableString.Invariant($"{i},{k},{fm:R},{fv},{tm:R},{tv}\n")); }
        if (i == 315) { File.WriteAllText(Dir + "/whole_frames.csv", WLog.ToString()); foreach (var k in WEArg.Keys) { using (var w = new BinaryWriter(File.Open(Dir + "/whole_argmax_" + k + ".bin", FileMode.Create))) { var ea = WEArg[k]; var va = WVArg[k]; w.Write(ea.Length); foreach (var x in ea) w.Write(x); w.Write(va.Length); foreach (var x in va) w.Write(x); } } foreach (var k in WEdge.Keys) { using (var w = new BinaryWriter(File.Open(Dir + "/whole_" + k + ".bin", FileMode.Create))) { var ei = WEdgeIdx[k]; var em = WEdge[k]; var vm = WVert[k]; w.Write(em.Length); for (int e = 0; e < em.Length; e++) { w.Write(ei[2 * e]); w.Write(ei[2 * e + 1]); w.Write(em[e]); } w.Write(vm.Length); foreach (var x in vm) w.Write(x); } } } }
    // [v1h] leg-state fields by reflection (raw float32) -> legfields.bin
    static BinaryWriter LfW; static readonly string[] LfN = { "kneeTrim", "kneeDrop", "relB1S", "releaseWLeg", "hipTrim", "kneeS", "hipS", "stanceW", "kneeBal", "kMF", "kMR", "b1Slide" };
    static void LegFieldQA(SkierRig rig, int i) {
        if (rig == null) return; if (LfW == null) { LfW = new BinaryWriter(File.Open(Dir + "/legfields.bin", FileMode.Create)); File.WriteAllText(Dir + "/legfields_names.txt", string.Join(",", LfN) + ",KneeDeg,KneeRDeg,RelB1\n"); }
        var BF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance; LfW.Write(i);
        foreach (var n in LfN) { var f = typeof(SkierRig).GetField(n, BF); LfW.Write(f != null && f.FieldType == typeof(float) ? (float)f.GetValue(rig) : float.NaN); }
        foreach (var n in new[] { "KneeDeg", "KneeRDeg", "RelB1" }) { var p = typeof(SkierRig).GetProperty(n, BF); var f = typeof(SkierRig).GetField(n, BF); object v = p != null ? p.GetValue(rig) : f != null ? f.GetValue(rig) : null; LfW.Write(v is float fv ? fv : float.NaN); }
        if (i == N125 - 1) { LfW.Close(); LfW = null; } }

    // ===================== [cuff] ship_m + gear k11v glove cuff check (Diego #125) =====================
    // Gear FBX (D125_GEAR_ASSET, imported in scratch only) is instantiated and its SMRs re-bound by bone name to the rig. Shape keys left at 0 (no gear drivers in 03c1c07).
    static List<SkinnedMeshRenderer> GearSmr; static SkinnedMeshRenderer Glove, BodyS; static Mesh gB, bB; static int[] armBV; static Dictionary<int, int[]> cuffV = new Dictionary<int, int[]>();
    static int[] cuffGV_L, cuffGV_R, coverBV_L, coverBV_R; static StringBuilder CuffLog = new StringBuilder("f,side,cuffInside_n,cuffInside_maxmm,glovePen_n,glovePen_maxmm,ring_n,ring_maxmm\n");
    static float penMax = 0f; static int penF = -1; static string penS = "";
    static int rb2Count = 0; static bool rb2Open = false, rb2Done = false;
    static void GearInit(SkierRig rig) {
        GearSmr = new List<SkinnedMeshRenderer>(); var path = Environment.GetEnvironmentVariable("D125_GEAR_ASSET"); if (string.IsNullOrEmpty(path)) return;
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path); if (!go) { Debug.Log("[D125C] gear asset not found " + path); return; }
        var inst = (GameObject)UnityEngine.Object.Instantiate(go); var map = new Dictionary<string, Transform>(); foreach (var t in rig.animator.GetComponentsInChildren<Transform>(true)) if (!map.ContainsKey(t.name)) map[t.name] = t;
        int miss = 0; foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { var nb = new Transform[r.bones.Length]; for (int k = 0; k < nb.Length; k++) { var b = r.bones[k]; if (b && map.TryGetValue(b.name, out var t)) nb[k] = t; else { nb[k] = rig.animator.transform; miss++; } }
            var rn = r.rootBone ? r.rootBone.name : null; r.bones = nb; if (rn != null && map.TryGetValue(rn, out var rt)) r.rootBone = rt; r.updateWhenOffscreen = true; r.forceMatrixRecalculationPerRender = true; GearSmr.Add(r); if (r.name.Contains("Gloves_LOD0")) Glove = r; }
        foreach (var r in rig.animator.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.EndsWith("Body_LOD0")) BodyS = r;
        Debug.Log($"[D125C] gear {path} smr={GearSmr.Count} glove={(Glove ? Glove.name : "none")} bonesMissing={miss} gloveBones={(Glove ? Glove.bones.Length : 0)}");
        gB = new Mesh(); bB = new Mesh();
        // body verts weighted (ForeArm+twist+Hand+fingers) > 0.3 per side
        var bw = BodyS.sharedMesh.boneWeights; var bb = BodyS.bones; var L = new List<int>(); var R = new List<int>();
        for (int v = 0; v < bw.Length; v++) { var w = bw[v]; int[] bi = { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 }; float[] ww = { w.weight0, w.weight1, w.weight2, w.weight3 }; float l = 0, rr = 0;
            for (int k = 0; k < 4; k++) { var t = bb[bi[k]]; if (!t) continue; string n = t.name; bool isL = n.Contains("LeftForeArm") || n == "forearm_twist_L" || n.Contains("LeftHand"), isR = n.Contains("RightForeArm") || n == "forearm_twist_R" || n.Contains("RightHand"); if (isL) l += ww[k]; if (isR) rr += ww[k]; }
            if (l > 0.3f) L.Add(v); if (rr > 0.3f) R.Add(v); }
        cuffV[0] = L.ToArray(); cuffV[1] = R.ToArray(); }
    static float AxT(Animator an, bool l, Vector3 p) { var h = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand).position; var e = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm).position; return Vector3.Dot(p - h, (e - h).normalized); }
    static void CuffQA(SkiViewGame g, SkierRig rig, Camera cam, RenderTexture rt, Texture2D tex, int W, int H, int i) {
        if (rig == null || rig.animator == null) return; if (GearSmr == null) GearInit(rig); if (!Glove || !BodyS) return; var an = rig.animator;
        Glove.BakeMesh(gB, true); BodyS.BakeMesh(bB, true); var gm = Glove.transform.localToWorldMatrix; var bm = BodyS.transform.localToWorldMatrix;
        var gv = gB.vertices; var gn = gB.normals; var bv = bB.vertices; var bn = bB.normals;
        if (i == 0) { // glove verts per side (nearest hand), cuff = glove verts > 4 cm from the hand bone toward the elbow; covered body verts = arm verts with 0 < t < glove max t
            var gl = new List<int>(); var gr = new List<int>(); var cl = new List<int>(); var cr = new List<int>(); float mxL = 0, mxR = 0;
            var hl = an.GetBoneTransform(HumanBodyBones.LeftHand).position; var hr = an.GetBoneTransform(HumanBodyBones.RightHand).position;
            for (int v = 0; v < gv.Length; v++) { var p = gm.MultiplyPoint3x4(gv[v]); bool l = (p - hl).sqrMagnitude < (p - hr).sqrMagnitude; float t = AxT(an, l, p); (l ? gl : gr).Add(v); if (l) mxL = Mathf.Max(mxL, t); else mxR = Mathf.Max(mxR, t); if (t > 0.04f) (l ? cl : cr).Add(v); }
            cuffGV_L = cl.ToArray(); cuffGV_R = cr.ToArray(); gloveL = gl.ToArray(); gloveR = gr.ToArray();
            var vl = new List<int>(); var vr = new List<int>(); foreach (int v in cuffV[0]) { float t = AxT(an, true, bm.MultiplyPoint3x4(bv[v])); if (t > 0f && t < mxL) vl.Add(v); } foreach (int v in cuffV[1]) { float t = AxT(an, false, bm.MultiplyPoint3x4(bv[v])); if (t > 0f && t < mxR) vr.Add(v); }
            coverBV_L = vl.ToArray(); coverBV_R = vr.ToArray();
            Debug.Log($"[D125C] glove verts L {gl.Count} R {gr.Count}; cuff L {cl.Count} R {cr.Count}; glove reach t L {mxL:0.000} R {mxR:0.000}; covered body verts L {vl.Count} R {vr.Count}"); }
        foreach (bool l in new[] { true, false }) {
            var arm = l ? cuffV[0] : cuffV[1]; var bp = new Vector3[arm.Length]; var bnn = new Vector3[arm.Length]; for (int k = 0; k < arm.Length; k++) { bp[k] = bm.MultiplyPoint3x4(bv[arm[k]]); bnn[k] = bm.MultiplyVector(bn[arm[k]]).normalized; }
            int cIn = 0; float cMx = 0; int pIn = 0; float pMx = 0;
            var cuffSet = new HashSet<int>(l ? cuffGV_L : cuffGV_R);
            foreach (int v in (l ? gloveL : gloveR)) { var p = gm.MultiplyPoint3x4(gv[v]); float bd = float.MaxValue; int bk = -1; for (int k = 0; k < bp.Length; k++) { float d = (p - bp[k]).sqrMagnitude; if (d < bd) { bd = d; bk = k; } } if (bk < 0) continue;
                float sd = Vector3.Dot(p - bp[bk], bnn[bk]); if (sd < 0f) { pIn++; pMx = Mathf.Max(pMx, -sd); if (cuffSet.Contains(v)) { cIn++; cMx = Mathf.Max(cMx, -sd); } } }
            // ring: covered body verts outside the glove (nearest glove vert, along its normal)
            var gl2 = l ? gloveL : gloveR; var gp = new Vector3[gl2.Length]; var gnn = new Vector3[gl2.Length]; for (int k = 0; k < gl2.Length; k++) { gp[k] = gm.MultiplyPoint3x4(gv[gl2[k]]); gnn[k] = gm.MultiplyVector(gn[gl2[k]]).normalized; }
            int rN = 0; float rMx = 0; foreach (int v in (l ? coverBV_L : coverBV_R)) { var p = bm.MultiplyPoint3x4(bv[v]); float bd = float.MaxValue; int bk = -1; for (int k = 0; k < gp.Length; k++) { float d = (p - gp[k]).sqrMagnitude; if (d < bd) { bd = d; bk = k; } } if (bk < 0) continue; float sd = Vector3.Dot(p - gp[bk], gnn[bk]); if (sd > 0f) { rN++; rMx = Mathf.Max(rMx, sd); } }
            CuffLog.Append($"{i},{(l ? "L" : "R")},{cIn},{cMx * 1000f:0.00},{pIn},{pMx * 1000f:0.00},{rN},{rMx * 1000f:0.00}\n"); if (pMx > penMax) { penMax = pMx; penF = i; penS = l ? "L" : "R"; } }
        // close-ups: listed frames + reach_B2 (first segment at nextBuoy==2 with max(ReleaseL,ReleaseR) >= 0.9, cap 12)
        var cf = Array.ConvertAll((Environment.GetEnvironmentVariable("D125_CUFF_FRAMES") ?? "R275,R277,R280,R281,R282,R283,R286,L304,L305").Split(','), x => x);
        var sides = new List<bool>(); foreach (var x in cf) if (int.Parse(x.Substring(1)) == i) sides.Add(x[0] == 'L');
        bool rb2 = false; if (!rb2Done) { float rel = Mathf.Max(rig.ReleaseL, rig.ReleaseR); if (g.sim.nextBuoy == 2 && rel >= 0.9f) { rb2Open = true; rb2Count++; if (rb2Count <= 12) { rb2 = true; sides.Add(rig.ReleaseL >= rig.ReleaseR); } } else if (rb2Open) { rb2Done = true; Debug.Log($"[D125C] reachB2 segment ended f{i}, frames {rb2Count}"); } }
        if (sides.Count == 0) return;
        var cp = cam.transform.position; var cr2 = cam.transform.rotation; float cfv = cam.fieldOfView; var chP = an.GetBoneTransform(HumanBodyBones.Chest).position;
        foreach (bool l in sides) { var h = an.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand).position; var e = an.GetBoneTransform(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm).position;
            Vector3 ax = (e - h).normalized, tg = h + ax * 0.05f; Vector3 outD = Vector3.ProjectOnPlane(tg - chP, ax); outD = outD.sqrMagnitude > 1e-6f ? outD.normalized : Vector3.Cross(ax, Vector3.up).normalized;
            foreach (var vw in new[] { "cuffOuter", "wristInner" }) {
                Vector3 dir = vw == "cuffOuter" ? (outD + Vector3.up * 0.25f).normalized : (-outD * 0.6f + Vector3.Cross(ax, outD) * (l ? -0.8f : 0.8f) + Vector3.up * 0.1f).normalized;
                cam.transform.position = tg + dir * 0.32f; cam.transform.LookAt(tg); cam.fieldOfView = 30f; cam.nearClipPlane = 0.02f;
                var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                var pv = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = pv;
                Directory.CreateDirectory(Dir + "/cuff"); File.WriteAllBytes($"{Dir}/cuff/f{i:00000}_{(l ? "L" : "R")}_{vw}{(rb2 ? "_reachB2" : "")}.png", tex.EncodeToPNG()); } }
        cam.transform.position = cp; cam.transform.rotation = cr2; cam.fieldOfView = cfv;
        if (i == 315) { File.WriteAllText(Dir + "/cuff_metrics.csv", CuffLog.ToString()); File.WriteAllText(Dir + "/cuff_summary.txt", $"glovePenMax_mm={penMax * 1000f:0.00} frame={penF} side={penS}\n"); } }
    static int[] gloveL, gloveR;
    static void CuffFlush() { File.WriteAllText(Dir + "/cuff_metrics.csv", CuffLog.ToString()); File.WriteAllText(Dir + "/cuff_summary.txt", $"glovePenMax_mm={penMax * 1000f:0.00} frame={penF} side={penS}\nreachB2_frames={rb2Count}\n"); }
}
