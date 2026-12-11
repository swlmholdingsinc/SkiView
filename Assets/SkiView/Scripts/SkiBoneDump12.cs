// BONEDUMP12-DEV (Diego, Dec 5 2026): Development-build / Editor-only per-frame skier bone dump for Nora's F gear
// zero-skin work (s5 / DeepStart / crouch / turn). The WHOLE file is compiled out of Release players.
// Off unless SKIVIEW_BONEDUMP12=<csv path>. Read-only: reads transforms and sim/game fields, never writes any.
// Optional SKIVIEW_BONEDUMP12_SEC (default 90) caps the dump length in seconds from the first bound frame.
// Columns: frame,t,mode,athlete,nextBuoy,roundedBalls,lean,bone,lx,ly,lz,qx,qy,qz,qw,wx,wy,wz,ls
//  l* = position in animator-root local space (Transform.InverseTransformPoint, includes the rig height scale),
//  q* = rotation relative to the animator root (inverse(root.rotation) * bone.rotation), w* = world position, ls = lossyScale.x.
#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SkiView
{
    [DefaultExecutionOrder(32000)]
    public sealed class SkiBoneDump12 : MonoBehaviour
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        string path; float maxSec = 90f;
        StreamWriter w; SkiViewGame g; Transform root; Transform[] bones;
        long rows; int frames; float t0 = -1f; bool done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string p = System.Environment.GetEnvironmentVariable("SKIVIEW_BONEDUMP12");
            if (string.IsNullOrEmpty(p)) return;
            var go = new GameObject("SkiBoneDump12"); DontDestroyOnLoad(go);
            var d = go.AddComponent<SkiBoneDump12>(); d.path = p;
            float s; if (float.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_BONEDUMP12_SEC"), NumberStyles.Float, IC, out s) && s > 0f) d.maxSec = s;
            Debug.Log("[SkiView] bonedump12 DEV on -> " + p + " maxSec=" + d.maxSec.ToString(IC));
        }

        void LateUpdate()
        {
            if (done) return;
            if (g == null) { g = FindFirstObjectByType<SkiViewGame>(); if (g == null) return; }
            if (g.rig == null || g.rig.animator == null) return;
            var r = g.rig.animator.transform;
            if (r != root) Bind(r);
            if (w == null) return;
            if (t0 < 0f) t0 = Time.time;
            float t = Time.time - t0;
            if (t > maxSec) { Close("maxSec"); return; }
            var sim = g.sim;
            string head = Time.frameCount.ToString(IC) + "," + t.ToString("0.0000", IC) + "," + g.mode + "," + g.AthleteIdx.ToString(IC) + ","
                + (sim != null ? sim.nextBuoy : -1).ToString(IC) + "," + (sim != null ? sim.roundedBalls : -1).ToString(IC) + ","
                + (sim != null ? sim.lean : 0f).ToString("0.00000", IC) + ",";
            Quaternion ri = Quaternion.Inverse(root.rotation);
            var sb = new StringBuilder(bones.Length * 140);
            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i]; if (b == null) continue;
                Vector3 lp = root.InverseTransformPoint(b.position); Quaternion lq = ri * b.rotation; Vector3 wp = b.position;
                sb.Append(head).Append(b.name).Append(',')
                  .Append(lp.x.ToString("0.000000", IC)).Append(',').Append(lp.y.ToString("0.000000", IC)).Append(',').Append(lp.z.ToString("0.000000", IC)).Append(',')
                  .Append(lq.x.ToString("0.000000", IC)).Append(',').Append(lq.y.ToString("0.000000", IC)).Append(',').Append(lq.z.ToString("0.000000", IC)).Append(',').Append(lq.w.ToString("0.000000", IC)).Append(',')
                  .Append(wp.x.ToString("0.000000", IC)).Append(',').Append(wp.y.ToString("0.000000", IC)).Append(',').Append(wp.z.ToString("0.000000", IC)).Append(',')
                  .Append(b.lossyScale.x.ToString("0.000000", IC)).Append('\n');
                rows++;
            }
            w.Write(sb); frames++;
        }

        void Bind(Transform r)
        {
            root = r;
            var all = r.GetComponentsInChildren<Transform>(true); var keep = new System.Collections.Generic.List<Transform>(all.Length);
            foreach (var t in all) if (t.GetComponent<Renderer>() == null) keep.Add(t);   // skeleton + helpers; mesh holders skipped
            bones = keep.ToArray();
            string an = g.AthleteIdx >= 0 && g.AthleteIdx < SkiViewGame.Athletes.Length ? SkiViewGame.Athletes[g.AthleteIdx].name : "?";
            var body = new StringBuilder();
            foreach (var smr in r.GetComponentsInChildren<SkinnedMeshRenderer>(false)) if (smr.sharedMesh != null) body.Append(smr.name).Append('=').Append(smr.sharedMesh.name).Append(" bones=").Append(smr.bones.Length).Append("; ");
            if (w == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                w = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 20);
                w.Write("frame,t,mode,athlete,nextBuoy,roundedBalls,lean,bone,lx,ly,lz,qx,qy,qz,qw,wx,wy,wz,ls\n");
            }
            w.Write("# bind f" + Time.frameCount.ToString(IC) + " athlete=" + g.AthleteIdx.ToString(IC) + " name=" + an + " root=" + r.name + " transforms=" + bones.Length.ToString(IC) + " smr: " + body + "\n");
            Debug.Log("[SkiView] bonedump12 bind athlete=" + an + " transforms=" + bones.Length + " " + body);
        }

        void Close(string why)
        {
            if (w == null || done) return;
            done = true; w.Flush(); w.Dispose(); w = null;
            Debug.Log("[SkiView] bonedump12 closed (" + why + ") frames=" + frames + " rows=" + rows + " -> " + path);
        }

        void OnApplicationQuit() { Close("quit"); }
        void OnDestroy() { Close("destroy"); }
    }
}
#endif
