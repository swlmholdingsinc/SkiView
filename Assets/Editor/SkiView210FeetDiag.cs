using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SkiView210FeetDiag
{
    public static void Run()
    {
        EditorSceneManager.OpenScene(SkiViewBuilder.SCENE);
        var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
        g.autopilot = true;
        g.Init();
        if (g.AthleteIdx != 0) g.SetAthlete(0);
        float dt = 1f / 30f;
        for (float t = 0; t < 200f && !(g.mode == SkiView.SkiViewGame.Mode.Pass && g.sim.nextBuoy >= 0 && g.SkierPos != Vector3.zero); t += dt)
            g.SimulateFor(dt);
        for (int i = 0; i < 30 && g.sim.nextBuoy <= 0; i++) g.SimulateFor(dt);
        var rig = g.rig;
        var skiT = g.ski;
        var sb = new StringBuilder();
        sb.AppendLine("mode="+g.mode+" buoy="+g.sim.nextBuoy+" lean="+ (rig!=null?rig.LeanTotalDeg: -1));
        if (skiT != null)
        {
            sb.AppendLine("skiT localPos="+skiT.localPosition+" localRot="+skiT.localEulerAngles);
            foreach (Transform ch in skiT)
            {
                sb.AppendLine("CHILD "+ch.name+" active="+ch.gameObject.activeInHierarchy+" loc="+ch.localPosition+" eul="+ch.localEulerAngles+" skiPos="+skiT.InverseTransformPoint(ch.position));
                foreach (Transform c2 in ch)
                    if (c2.name.Contains("Boot") || c2.name.Contains("Bind") || c2.name.Contains("Heel") || c2.name.Contains("Toe") || c2.name.Contains("Fin") || c2.name.Contains("Spray"))
                        sb.AppendLine("  "+c2.name+" loc="+c2.localPosition+" skiPos="+skiT.InverseTransformPoint(c2.position));
            }
        }
        if (rig != null)
        {
            sb.AppendLine("kit frontBoot loc="+LP(rig.frontBoot)+" ski="+SP(skiT, rig.frontBoot)+" eul="+ (rig.frontBoot?rig.frontBoot.localEulerAngles.ToString():"-"));
            sb.AppendLine("kit rearBoot  loc="+LP(rig.rearBoot)+" ski="+SP(skiT, rig.rearBoot));
            var an = rig.animator;
            var lF = an ? an.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            var rF = an ? an.GetBoneTransform(HumanBodyBones.RightFoot) : null;
            var lT = an ? an.GetBoneTransform(HumanBodyBones.LeftToes) : null;
            var rT = an ? an.GetBoneTransform(HumanBodyBones.RightToes) : null;
            sb.AppendLine("leftFoot(front?) ski="+SP(skiT,lF)+" world="+ (lF?lF.position.ToString():"-"));
            sb.AppendLine("leftToes ski="+SP(skiT,lT));
            sb.AppendLine("rightFoot ski="+SP(skiT,rF));
            sb.AppendLine("rightToes ski="+SP(skiT,rT));
            // ankle target: heel origin + (0, 0.012+ankleAboveSole, 0.068)
            if (rig.frontBoot != null)
            {
                Vector3 aF = rig.frontBoot.TransformPoint(new Vector3(0, 0.012f + rig.ankleAboveSole, 0.068f));
                sb.AppendLine("AnkleTarget front ski="+skiT.InverseTransformPoint(aF)+" ankleAboveSole="+rig.ankleAboveSole);
            }
            if (rig.rearBoot != null)
            {
                Vector3 aR = rig.rearBoot.TransformPoint(new Vector3(0, 0.012f + rig.ankleAboveSole, 0.068f));
                sb.AppendLine("AnkleTarget rear ski="+skiT.InverseTransformPoint(aR));
            }
        }
        Transform v3 = null;
        if (skiT != null) foreach (Transform ch in skiT) if (ch.gameObject.activeInHierarchy && ch.name.StartsWith("SlalomSki_V3")) { v3 = ch; break; }
        if (v3 != null)
        {
            foreach (var r in v3.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                if (!(r.name.Contains("Bind") || r.name.Contains("Boot") || r.name.Contains("Heel") || r.name.Contains("Toe") || r.name.StartsWith("SkiV3_LOD0"))) continue;
                var b = r.bounds;
                Vector3 min = skiT.InverseTransformPoint(b.min), max = skiT.InverseTransformPoint(b.max), c = skiT.InverseTransformPoint(b.center);
                // also mesh-space extents along ski
                sb.AppendLine("REND "+r.name+" skiCenter="+c+" skiMin="+min+" skiMax="+max+" size="+b.size);
            }
        }
        string path = @"C:\Users\BHeus\SWLM-Archives-inbox\r6b23\build210final\feet-diag.txt";
        File.WriteAllText(path, sb.ToString());
        Debug.Log("[210-feet] wrote "+path+"\n"+sb);
    }
    static string LP(Transform t) => t ? t.localPosition.ToString("F4") : "-";
    static string SP(Transform ski, Transform t) => (ski && t) ? ski.InverseTransformPoint(t.position).ToString("F4") : "-";
}
