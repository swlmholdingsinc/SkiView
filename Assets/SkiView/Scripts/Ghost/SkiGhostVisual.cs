// SKI VIEW Ghost Runs - SkiGhostVisual.cs. Translucent procedural ghost skier: body capsule, head, ski, handle bar, short ski trail.
// No colliders (removed at build), no shadows cast or received, no light / reflection probes, no motion vectors. Touches nothing
// else in the scene, so boat, buoys, wake and spray physics never see it. Proximity fade comes from GhostCore.ProximityAlpha.
// Per frame: SetPositionAndRotation x2 + one material colour write when alpha moved; enable flags only change on transitions. No allocation.
#if SKIVIEW_GHOST
using UnityEngine;
using UnityEngine.Rendering;

namespace SkiView
{
    public sealed class SkiGhostVisual : MonoBehaviour
    {
        static readonly int ID_Color = Shader.PropertyToID("_Color"), ID_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly Color Tint = new Color(0.45f, 0.85f, 1f, 1f);
        Transform body, handleBar;
        Renderer[] parts;
        TrailRenderer trail;
        Material mat;
        bool shown;
        float lastAlpha = -1f;

        public static SkiGhostVisual Create()
        {
            var root = new GameObject("SkiGhost");
            var v = root.AddComponent<SkiGhostVisual>();
            v.Build();
            return v;
        }

        void Build()
        {
            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            mat = new Material(sh != null ? sh : Shader.Find("Hidden/InternalErrorShader")) { name = "SkiGhost_mat" };
            mat.renderQueue = 3000;
            body = new GameObject("body").transform; body.SetParent(transform, false);
            parts = new Renderer[5];
            parts[0] = Part(PrimitiveType.Capsule, body, new Vector3(0f, 1.0f, 0f), new Vector3(0.36f, 0.5f, 0.26f));
            parts[1] = Part(PrimitiveType.Sphere, body, new Vector3(0f, 1.68f, 0f), new Vector3(0.23f, 0.25f, 0.23f));
            parts[2] = Part(PrimitiveType.Cube, transform, new Vector3(0f, 0.02f, 0.15f), new Vector3(0.17f, 0.03f, 1.70f));
            handleBar = new GameObject("handle").transform; handleBar.SetParent(body, false); handleBar.localPosition = new Vector3(0f, 1.05f, 0.42f);
            parts[3] = Part(PrimitiveType.Cube, handleBar, Vector3.zero, new Vector3(0.32f, 0.025f, 0.025f));
            parts[4] = Part(PrimitiveType.Capsule, body, new Vector3(0f, 1.12f, 0.22f), new Vector3(0.16f, 0.22f, 0.16f));   // arms block toward the handle
            var tgo = new GameObject("trail"); tgo.transform.SetParent(transform, false); tgo.transform.localPosition = new Vector3(0f, 0.03f, -0.65f);
            trail = tgo.AddComponent<TrailRenderer>();
            trail.sharedMaterial = mat; trail.time = 1.2f; trail.minVertexDistance = 0.35f; trail.startWidth = 0.14f; trail.endWidth = 0f;
            trail.shadowCastingMode = ShadowCastingMode.Off; trail.receiveShadows = false; trail.emitting = false;
            trail.startColor = new Color(1f, 1f, 1f, 0.8f); trail.endColor = new Color(1f, 1f, 1f, 0f);
            foreach (var c in GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            Hide();
        }

        Renderer Part(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale)
        {
            var g = GameObject.CreatePrimitive(t);
            var col = g.GetComponent<Collider>(); if (col != null) DestroyImmediate(col);
            g.name = t.ToString(); g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = scale;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;
            return r;
        }

        public void Begin() { trail.Clear(); lastAlpha = -1f; }

        public void Hide()
        {
            if (parts == null) return;
            for (int i = 0; i < parts.Length; i++) parts[i].enabled = false;
            trail.emitting = false; trail.Clear(); shown = false; lastAlpha = -1f;
        }

        /// <summary>yaw/lean/pitch in degrees (lean + = toward the skier's right). hands bit0 L, bit1 R: the handle shows while either holds it.</summary>
        public void Apply(Vector3 pos, float yaw, float lean, float pitch, byte hands, float alpha)
        {
            bool vis = alpha > 0.004f;
            if (vis != shown)
            {
                shown = vis;
                for (int i = 0; i < parts.Length; i++) parts[i].enabled = vis;
                trail.emitting = vis;
            }
            if (!vis) return;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, 0f));
            body.localRotation = Quaternion.Euler(0f, 0f, -lean);
            bool held = (hands & 3) != 0;
            if (parts[3].enabled != held) parts[3].enabled = held;
            if (Mathf.Abs(alpha - lastAlpha) > 0.004f)
            {
                lastAlpha = alpha;
                Color c = Tint; c.a = alpha;
                mat.SetColor(ID_Color, c); mat.SetColor(ID_BaseColor, c);
            }
        }

        void OnDestroy() { if (mat != null) Destroy(mat); }
    }
}
#endif
