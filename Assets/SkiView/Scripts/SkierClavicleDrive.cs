// #125 stage 1b clavicle rhythm (Diego, scratch, not in repo).
// Rule from Nora: INTERNAL_ONLY_p_pose3.py:221-228 and stage1b_self_grade.md:25. Nora final (Oct 29): applies to EVERY arm, incl. reach/free arm.
// Stage 1d: rule unchanged (stage1d CLAVICLE-DRIVER-NOTES.md:2-7, code p_pose3.py:224-243 clav_follow()).
// ApplyFollow() is the spec-exact form: reset clavicles to bind -> resolve arms -> theta = angle(d0, d) with
// d0 = bind upper-arm dir carried by posed Spine2 (= clavicle parent), d = posed Arm->ForeArm dir; axis = d0 x d;
// clavicle rotates min(0.45*theta, 35) about that world axis at its head; re-resolve; 4 iterations (p_pose3.py:232).
// Mirrored poses: NO per-side sign code. The axis is Vector3.Cross in Unity space, so L/R mirroring and the
// Blender->Unity reflection are both handled by the math (see HANDOFF-RUNTIME.md "Axis mapping"; 1d notes:9 fix
// only corrected Nora's 1c TABLE, not the rule).
// The Shoulder bone takes shr = 0.45 of the arm swing (rest arm dir -> posed arm dir), capped at 35 deg.
using UnityEngine;

namespace SkiView
{
    /// <summary>Rotates each clavicle (mixamorig:LeftShoulder/RightShoulder) by a fraction of its upper arm's swing.
    /// Not self-updating: SkierRig.Drive() calls Apply() (or ApplyToward() before the arm IK). Set selfUpdate for tests only.</summary>
    [DisallowMultipleComponent]
    public class SkierClavicleDrive : MonoBehaviour
    {
        public Animator animator;
        [Tooltip("Fraction of the upper-arm swing given to the clavicle. Nora p_pose3.py:221 (shr default 0.45), self_grade.md:25.")]
        [Range(0f, 1f)] public float swingFraction = 0.45f;
        [Tooltip("Max clavicle rotation in degrees. Nora p_pose3.py:227 (SHCAP default 35), self_grade.md:25.")]
        [Range(0f, 90f)] public float maxDeg = 35f;
        [Tooltip("Swings below this (deg) are ignored. STARTING VALUE (not from Nora).")]
        public float deadZoneDeg = 0.5f;
        [Tooltip("Tests only: run Apply() in LateUpdate. Leave OFF in game; SkierRig.Drive() calls it.")]
        public bool selfUpdate = false;

        struct Side
        {
            public Transform clav, upper, lower;
            public Quaternion clavRestLocal, upperRestLocal;
            public Vector3 upperAxisInUpper;      // rest bone axis (upper -> lower) in the upper arm's local space
            public bool ok;
        }
        Side L, R;
        bool inited, warned;

        /// <summary>Last applied clavicle angles (deg), read by SkierCorrectiveShapes.</summary>
        public float LastDegL { get; private set; }
        public float LastDegR { get; private set; }
        /// <summary>Last swing theta (deg) and rotation axis in clavicle-parent (Spine2) local space, for debug vs Nora's table.</summary>
        public float LastThetaL { get; private set; }
        public float LastThetaR { get; private set; }
        public Vector3 LastAxisL { get; private set; }
        public Vector3 LastAxisR { get; private set; }
        [Tooltip("Fixed-point iterations for ApplyFollow. Nora p_pose3.py:232 uses 4.")]
        public int followIterations = 4;

        void Awake() { if (animator == null) animator = GetComponentInChildren<Animator>(); Init(); }

        public void Init()
        {
            inited = true;
            L = Make(HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, "Left");
            R = Make(HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, "Right");
            if ((!L.ok || !R.ok) && !warned) { warned = true; Debug.LogWarning($"[SkierClavicleDrive] missing bones (L ok={L.ok}, R ok={R.ok}); that side is skipped"); }
        }

        Side Make(HumanBodyBones c, HumanBodyBones u, HumanBodyBones lo, string s)
        {
            var d = new Side();
            d.clav = Bone(c, "mixamorig:" + s + "Shoulder");
            d.upper = Bone(u, "mixamorig:" + s + "Arm");
            d.lower = Bone(lo, "mixamorig:" + s + "ForeArm");
            d.ok = d.clav != null && d.upper != null && d.lower != null && d.upper.parent == d.clav;
            if (!d.ok) return d;
            // must be called in the bind/rest pose (Init right after spawn, before the first Drive)
            d.clavRestLocal = d.clav.localRotation;
            d.upperRestLocal = d.upper.localRotation;
            d.upperAxisInUpper = d.upper.InverseTransformDirection(d.lower.position - d.upper.position).normalized;
            return d;
        }

        Transform Bone(HumanBodyBones hb, string name)
        {
            Transform t = null;
            if (animator != null && animator.isHuman) t = animator.GetBoneTransform(hb);
            if (t == null) t = FindDeep(animator != null ? animator.transform : transform, name);
            return t;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), n); if (r != null) return r; }
            return null;
        }

        void LateUpdate() { if (selfUpdate) Apply(); }

        /// <summary>Spec-exact stage 1d follow (p_pose3.py:228-243). resolveArms must re-run the arm IK (TwoBone L/R) from the
        /// current clavicle pose. Cache the delegate; do not allocate a lambda per frame.</summary>
        public void ApplyFollow(System.Action resolveArms)
        {
            if (!inited) Init();
            int n = Mathf.Max(1, followIterations);
            for (int it = 0; it < n; it++)
            {
                if (L.ok) L.clav.localRotation = L.clavRestLocal;
                if (R.ok) R.clav.localRotation = R.clavRestLocal;
                resolveArms?.Invoke();
                // measure both sides first (Nora measures each side after the same repose), then rotate
                Vector3 dL = L.ok ? (L.lower.position - L.upper.position) : Vector3.zero;
                Vector3 dR = R.ok ? (R.lower.position - R.upper.position) : Vector3.zero;
                float tL, tR; Vector3 aL, aR;
                LastDegL = FollowSide(ref L, dL, out tL, out aL);
                LastDegR = FollowSide(ref R, dR, out tR, out aR);
                LastThetaL = tL; LastThetaR = tR; LastAxisL = aL; LastAxisR = aR;
                resolveArms?.Invoke();
            }
        }

        /// <summary>One follow step for a side with the clavicle at bind: d (world) = posed upper-arm direction.</summary>
        float FollowSide(ref Side d, Vector3 dWorld, out float theta, out Vector3 axisP)
        {
            theta = 0f; axisP = Vector3.zero;
            if (!d.ok || d.clav.parent == null || dWorld.sqrMagnitude < 1e-12f) return 0f;
            Transform P = d.clav.parent;                              // mixamorig:Spine2
            Vector3 a0 = (d.clavRestLocal * d.upperRestLocal) * d.upperAxisInUpper;   // bind arm dir in Spine2 space (_D0L)
            Vector3 a1 = P.InverseTransformDirection(dWorld).normalized;               // handles Spine2 scale like Nora's normalized()
            theta = Vector3.Angle(a0, a1);
            Vector3 ax = Vector3.Cross(a0, a1);
            ax = ax.sqrMagnitude > 1e-16f ? ax.normalized : Vector3.right;            // p_pose3.py:240 fallback (1,0,0)
            axisP = ax;
            float phi = Mathf.Min(theta * swingFraction, maxDeg);
            d.clav.localRotation = Quaternion.AngleAxis(phi, ax) * d.clavRestLocal;   // world rotw about head == parent-space premultiply
            return phi;
        }

        /// <summary>Post-pose mode: reads the upper arm's current swing (relative to rest, in the clavicle's parent space,
        /// twist about the arm axis removed) and gives the clavicle swingFraction of it. The arm's world direction is kept,
        /// so the hand moves with the shoulder: call before the arm IK when hands must stay on the handle (see ApplyToward).</summary>
        public void Apply()
        {
            if (!inited) Init();
            LastDegL = DoSide(ref L, false, Vector3.zero);
            LastDegR = DoSide(ref R, false, Vector3.zero);
        }

        /// <summary>Pre-IK mode, Nora's exact rule (p_pose3.py:224-228): swing = rest arm dir -> (target - shoulder joint).
        /// Call before TwoBone, then let the IK place the arm.</summary>
        public void ApplyToward(Vector3 targetL, Vector3 targetR)
        {
            if (!inited) Init();
            LastDegL = DoSide(ref L, true, targetL);
            LastDegR = DoSide(ref R, true, targetR);
        }

        float DoSide(ref Side d, bool toward, Vector3 target)
        {
            if (!d.ok || d.clav.parent == null) return 0f;
            Transform P = d.clav.parent;
            // rest arm direction expressed in clavicle-parent space (clavicle at rest, upper arm at rest)
            Quaternion restUpperInP = d.clavRestLocal * d.upperRestLocal;
            Vector3 a0 = restUpperInP * d.upperAxisInUpper;
            Vector3 a1;
            if (toward)
            {
                a1 = P.InverseTransformDirection(target - d.upper.position);
                if (a1.sqrMagnitude < 1e-8f) return 0f;
                a1.Normalize();
            }
            else
            {
                // current upper-arm rotation in parent space; swing-twist about the rest axis drops arm twist
                Quaternion cur = d.clav.localRotation * d.upper.localRotation;
                Quaternion delta = cur * Quaternion.Inverse(restUpperInP);
                Quaternion swing = SwingOf(delta, a0);
                a1 = swing * a0;
            }
            Quaternion full = Quaternion.FromToRotation(a0, a1);
            full.ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 180f) ang -= 360f;
            ang = Mathf.Abs(ang);
            if (ang < deadZoneDeg || float.IsNaN(axis.x)) { d.clav.localRotation = d.clavRestLocal; return 0f; }
            float cl = Mathf.Min(ang * swingFraction, maxDeg);
            // world-space delta about the swing axis (Nora rotw) -> parent space: axis is already in P space
            Quaternion keepUpperWorld = d.upper.rotation;
            d.clav.localRotation = Quaternion.AngleAxis(cl, axis) * d.clavRestLocal;
            if (!toward) d.upper.rotation = keepUpperWorld;   // arm keeps its world orientation; only the joint moves
            return cl;
        }

        /// <summary>Swing part of q relative to axis (unit): q = swing * twist, twist about axis.</summary>
        public static Quaternion SwingOf(Quaternion q, Vector3 axis)
        {
            Vector3 r = new Vector3(q.x, q.y, q.z);
            Vector3 p = Vector3.Dot(r, axis) * axis;
            Quaternion twist = new Quaternion(p.x, p.y, p.z, q.w);
            float m = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (m < 1e-6f) return q;   // 180-deg swing: twist undefined
            twist = new Quaternion(twist.x / m, twist.y / m, twist.z / m, twist.w / m);
            return q * Quaternion.Inverse(twist);
        }
    }
}
