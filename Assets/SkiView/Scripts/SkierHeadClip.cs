using System.Collections.Generic;
using UnityEngine;
namespace SkiView
{
    public class SkierHeadClip : MonoBehaviour
    {
        public Transform neck, head;
        public float t = 0.32f;
        public float radius = 0.132f;
        public readonly List<Material> mats = new List<Material>();
        static readonly int ID_PLANE = Shader.PropertyToID("_HeadClipPlane");
        static readonly int ID_ORIG = Shader.PropertyToID("_HeadClipOrigin");
        void LateUpdate() => Apply();
        public void Apply()
        {
            if (neck == null || head == null) return;
            Vector3 p = Vector3.Lerp(neck.position, head.position, t);
            Vector3 n = (head.position - neck.position).normalized;
            var pl = new Vector4(n.x, n.y, n.z, -Vector3.Dot(n, p));
            var org = new Vector4(p.x, p.y, p.z, radius);
            foreach (var m in mats)
            {
                if (m == null) continue;
                m.SetVector(ID_PLANE, pl);
                m.SetVector(ID_ORIG, org);
            }
        }
    }
}
