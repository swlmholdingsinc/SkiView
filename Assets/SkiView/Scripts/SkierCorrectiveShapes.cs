// #125 stage 1d corrective shape-key drivers (Diego, scratch, not in repo).
// 1:1 port of nora/125/build/body/stage1d/INTERNAL_ONLY_125_Body_stage1d_SHAPEKEY-DRIVER-SPEC.md:20-60
// (source of truth scripts/INTERNAL_ONLY_drv2.py:11-43). FBX md5 92f128a79a341ec0d6748ac9b63266a1. 8 keys.
// Ranges are the SPEC's (40/70, 10/45, 40/70, 15/35, 35/65; spec:44-55 and :84), not drv2.py's CFG defaults
// (35/95, xe 30), which do not reproduce the spec table (see HANDOFF-RUNTIME.md).
// All driver maths is dot/angle based with no cross products, so it is invariant under the Blender->Unity
// FBX axis conversion (a reflection); no sign flips needed. Order: pose bones + clavicle follow -> Apply().
using UnityEngine;

namespace SkiView
{
    [DisallowMultipleComponent]
    public class SkierCorrectiveShapes : MonoBehaviour
    {
        [System.Serializable]
        public class Range2 { public float lo, hi; public Range2(float a, float b) { lo = a; hi = b; } }

        public Animator animator;
        [Tooltip("Body SMRs (all LODs). Empty = every SkinnedMeshRenderer under the animator whose name contains bodyNameFilter.")]
        public SkinnedMeshRenderer[] bodies;
        public string bodyNameFilter = "Body";
        [Tooltip("Tests only: run Apply() in LateUpdate. In game SkierRig.Drive() calls Apply() after the clavicle follow.")]
        public bool selfUpdate = false;
        [Tooltip("Character root whose forward/up at bind define fwdLocal/upLocal (spec:24-26). Empty = animator.transform.")]
        public Transform characterRoot;

        [Header("Ranges (deg), spec:44-55. Nora-tuned (spec:84); change only with Nora.")]
        public Range2 flexFwd = new Range2(40f, 70f);      // x
        public Range2 flexCross = new Range2(10f, 45f);    // cross
        public Range2 crossBetaGate = new Range2(40f, 70f);// beta gate on the cross key
        public Range2 scapula = new Range2(15f, 35f);      // clavicle phi
        public Range2 knee = new Range2(35f, 65f);         // knee flexion
        [Tooltip("ON: d = upper-arm bind axis carried by the Arm bone (== Blender Arm tail - head, drv2.py:27). OFF: d = ForeArm.pos - Arm.pos (spec:38).\n"+
                 "Identical while the ForeArm sits at the Arm tip (always, unless ForeArm.localPosition is animated). Only ON reproduces the spec table for\n"+
                 "reach_B2/apex_B2, whose Blender mirror detached the ForeArm by 4-17 mm. Starting value ON; see HANDOFF.")]
        public bool armDirFromBoneAxis = true;
        [Range(0f, 100f)] public float maxWeight = 100f;   // SetBlendShapeWeight scale (spec:57)

        // order: L then R for each key family
        public static readonly string[] KeyNames = {
            "SK_shoulder_flexFwd_L", "SK_shoulder_flexCross_L", "SK_scapula_protract_L", "SK_knee_flex100_L",
            "SK_shoulder_flexFwd_R", "SK_shoulder_flexCross_R", "SK_scapula_protract_R", "SK_knee_flex100_R" };
        /// <summary>Last weights 0..1 in KeyNames order (for tests/debug).</summary>
        public readonly float[] Last = new float[8];
        /// <summary>Last raw inputs per side [0=L,1=R]: beta, abd, l, cross, x, phi, knee.</summary>
        public readonly float[,] Raw = new float[2, 7];

        Transform spine2, lUA, rUA, lLA, rLA, lCl, rCl, lUL, rUL, lLL, rLL, lFt, rFt;
        Vector3 fwdLocal, upLocal, lArmAx, rArmAx; Quaternion lClBind, rClBind;
        int[,] idx;   // [renderer, key] -1 = missing
        bool inited, warned;
        // 6e-C (Karthik 11:04/11:30, redesign changelog 6e-C): body corrective write DISABLED. The 8 SK_* keys are zero-delta on d3r3w/d3r4/d3r5 and the bound
        // bodies are the disabled legacy Rider_SV_Skier_V3 Body_LOD0-2 (visible body = SkierV5 LOD0, never in bodies[]). Drivers still run so Last[] (Gear125) is unchanged.
        public static bool BodyWriteDisabled6e = true;
        bool zeroed6e;
        bool rank3CorrLogged;
        // Rank #3 rule: correctives ON on PC, OFF on phone and WebGL.
        // Does NOT re-enable body SK_* writes. BodyWriteDisabled6e stays true (6e-C).
        public static bool Rank3CorrectivesPc => !Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer;

        void Awake() { Init(); }

        /// <summary>Call once with the character in its bind pose (spec:23-28).</summary>
        public void Init()
        {
            inited = true;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            spine2 = B(HumanBodyBones.UpperChest, "Spine2", true);
            lUA = B(HumanBodyBones.LeftUpperArm, "LeftArm"); rUA = B(HumanBodyBones.RightUpperArm, "RightArm");
            lLA = B(HumanBodyBones.LeftLowerArm, "LeftForeArm"); rLA = B(HumanBodyBones.RightLowerArm, "RightForeArm");
            lCl = B(HumanBodyBones.LeftShoulder, "LeftShoulder"); rCl = B(HumanBodyBones.RightShoulder, "RightShoulder");
            lUL = B(HumanBodyBones.LeftUpperLeg, "LeftUpLeg"); rUL = B(HumanBodyBones.RightUpperLeg, "RightUpLeg");
            lLL = B(HumanBodyBones.LeftLowerLeg, "LeftLeg"); rLL = B(HumanBodyBones.RightLowerLeg, "RightLeg");
            lFt = B(HumanBodyBones.LeftFoot, "LeftFoot"); rFt = B(HumanBodyBones.RightFoot, "RightFoot");
            Transform root = characterRoot != null ? characterRoot : (animator != null ? animator.transform : transform);
            if (spine2 != null)
            {
                fwdLocal = spine2.InverseTransformDirection(root.forward);   // Unity +Z == Blender armature -Y (bind fwd)
                upLocal = spine2.InverseTransformDirection(root.up);         // Unity +Y == Blender +Z
            }
            if (lUA != null && lLA != null) lArmAx = lUA.InverseTransformDirection(lLA.position - lUA.position).normalized;
            if (rUA != null && rLA != null) rArmAx = rUA.InverseTransformDirection(rLA.position - rUA.position).normalized;
            if (lCl != null) lClBind = lCl.localRotation;
            if (rCl != null) rClBind = rCl.localRotation;

            if (bodies == null || bodies.Length == 0)
            {
                var all = (animator != null ? animator.transform : transform).GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var list = new System.Collections.Generic.List<SkinnedMeshRenderer>();
                foreach (var r in all) if (r.sharedMesh != null && r.name.Contains(bodyNameFilter)) list.Add(r);
                bodies = list.ToArray();
            }
            idx = new int[bodies.Length, 8];
            int missing = 0; var miss = new System.Text.StringBuilder();
            for (int b = 0; b < bodies.Length; b++)
            {
                var sm = bodies[b] != null ? bodies[b].sharedMesh : null;
                // #125 1h: LOD1/LOD2 carry no shape keys by design (Nora 1h report), so a renderer with zero SK_* keys is
                // skipped silently; only a renderer that has SOME but not all 8 keys counts as a mapping fault.
                int found = 0;
                for (int k = 0; k < 8; k++) { int i = sm != null ? sm.GetBlendShapeIndex(KeyNames[k]) : -1; idx[b, k] = i; if (i >= 0) found++; }
                if (found > 0 && found < 8) { missing += 8 - found; miss.Append(bodies[b].name).Append(':').Append(8 - found).Append(' '); }
            }
            if (!warned && (spine2 == null || lUA == null || rUA == null || lLA == null || rLA == null || lUL == null || rUL == null
                || lLL == null || rLL == null || lFt == null || rFt == null || lCl == null || rCl == null || missing > 0))
            { warned = true; Debug.LogWarning($"[SkierCorrectiveShapes] missing bones or {missing} missing blendshape slots ({miss}); those keys stay 0"); }
        }

        Transform B(HumanBodyBones hb, string n, bool nameFirst = false)
        {
            Transform root = animator != null ? animator.transform : transform;
            Transform t = nameFirst ? Find(root, "mixamorig:" + n) : null;
            if (t == null && animator != null && animator.isHuman) t = animator.GetBoneTransform(hb);
            if (t == null) t = Find(root, "mixamorig:" + n);
            return t;
        }
        static Transform Find(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = Find(t.GetChild(i), n); if (r != null) return r; }
            return null;
        }

        void LateUpdate() { if (selfUpdate) Apply(); }

        public static float Smooth(float v, float lo, float hi)
        {
            float t = Mathf.Clamp01((v - lo) / (hi - lo));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Compute the 8 drivers from the current pose and write the blendshape weights (spec:30-58).</summary>
        public void Apply()
        {
            if (!inited) Init();
            if (spine2 == null) return;
            Vector3 F = spine2.TransformDirection(fwdLocal).normalized;
            Vector3 U = spine2.TransformDirection(upLocal).normalized;
            Vector3 X = Vector3.zero;
            if (lUA != null && rUA != null)
            {
                X = lUA.position - rUA.position;
                X = (X - U * Vector3.Dot(X, U) - F * Vector3.Dot(X, F)).normalized;
            }
            Side(0, +1f, X, F, U, lUA, lLA, lArmAx, lCl, lClBind, lUL, lLL, lFt);
            Side(1, -1f, X, F, U, rUA, rLA, rArmAx, rCl, rClBind, rUL, rLL, rFt);
            if (!Rank3CorrectivesPc)
            {
                for (int i = 0; i < Last.Length; i++) Last[i] = 0f;
                if (!rank3CorrLogged)
                {
                    rank3CorrLogged = true;
                    Debug.Log($"[SkierCorrectiveShapes] rank3 correctives OFF on '{name}' (phone/WebGL). Last[] zeroed so Gear125 SK_* copies stay 0. BodyWriteDisabled6e still {BodyWriteDisabled6e}.");
                }
            }
            if (BodyWriteDisabled6e)
            {
                if (zeroed6e) return;
                zeroed6e = true; int n = 0;
                for (int b = 0; b < bodies.Length; b++) { var r = bodies[b]; if (r == null) continue; for (int k = 0; k < 8; k++) if (idx[b, k] >= 0) { r.SetBlendShapeWeight(idx[b, k], 0f); n++; } }
                Debug.Log($"[SkierCorrectiveShapes] 6e-C body correctives DISABLED on '{name}': {bodies.Length} bodies, {n} SK_* weights zeroed once (Last[] still computed for Gear125)");
                return;
            }
            for (int b = 0; b < bodies.Length; b++)
            {
                var r = bodies[b]; if (r == null) continue;
                for (int k = 0; k < 8; k++) if (idx[b, k] >= 0) r.SetBlendShapeWeight(idx[b, k], Last[k] * maxWeight);
            }
        }

        void Side(int s, float sg, Vector3 X, Vector3 F, Vector3 U, Transform arm, Transform fore, Vector3 armAx, Transform clav, Quaternion clavBind,
                  Transform upLeg, Transform leg, Transform foot)
        {
            int o = s * 4;
            if (arm != null && fore != null && X != Vector3.zero)
            {
                Vector3 S = X * sg;
                Vector3 d = armDirFromBoneAxis ? arm.TransformDirection(armAx).normalized : (fore.position - arm.position).normalized;
                float f = Vector3.Dot(d, F), u = Vector3.Dot(d, U), l = Vector3.Dot(d, S);
                float beta = Mathf.Atan2(f, -u) * Mathf.Rad2Deg;
                float abd = Mathf.Asin(Mathf.Clamp(Mathf.Abs(l), 0f, 1f)) * Mathf.Rad2Deg;
                float w = Mathf.Clamp01(Mathf.Cos(abd * Mathf.Deg2Rad));
                float x = Mathf.Max(beta, 0f) * w;
                float cross = Mathf.Asin(Mathf.Clamp(-l, 0f, 1f)) * Mathf.Rad2Deg;
                Last[o + 0] = Smooth(x, flexFwd.lo, flexFwd.hi);
                Last[o + 1] = Smooth(cross, flexCross.lo, flexCross.hi) * Smooth(beta, crossBetaGate.lo, crossBetaGate.hi);
                Raw[s, 0] = beta; Raw[s, 1] = abd; Raw[s, 2] = l; Raw[s, 3] = cross; Raw[s, 4] = x;
            }
            else { Last[o + 0] = 0f; Last[o + 1] = 0f; }
            if (clav != null)
            {
                float phi = Quaternion.Angle(clavBind, clav.localRotation);
                Last[o + 2] = Smooth(phi, scapula.lo, scapula.hi); Raw[s, 5] = phi;
            }
            else Last[o + 2] = 0f;
            if (upLeg != null && leg != null && foot != null)
            {
                Vector3 a = (leg.position - upLeg.position).normalized, b = (foot.position - leg.position).normalized;
                float kn = Mathf.Acos(Mathf.Clamp(Vector3.Dot(a, b), -1f, 1f)) * Mathf.Rad2Deg;
                Last[o + 3] = Smooth(kn, knee.lo, knee.hi); Raw[s, 6] = kn;
            }
            else Last[o + 3] = 0f;
        }
    }
}
