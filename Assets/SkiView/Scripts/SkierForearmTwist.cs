using UnityEngine;

namespace SkiView
{
// 6d2n6 (Diego): + SkierArmFix6n6.After(this) hooks at the end of Apply() and ResyncLate6n() (ARMTWIST mid bones / ARMDELT). No other change.
// #125 FOREARM-TWIST-v1c (Diego). Prototype on ship_j (forearm_twist_L/R = ForeArm children, siblings of the hand).
// v1b problems fixed here:
//  1. B/C lowered SkierHandleGrip.forearmTwistShare. The grip restores hand.rotation after rolling the ForeArm, but the
//     finger wrap (SkierHandleGrip.Hand) then runs on a hand whose world rotation was re-derived through a different
//     parent (1e-7..4e-5 rounding), and the contact solve amplified it to ~1 deg on RightHandIndex3/4 (identity FAIL).
//     v1c never touches the grip: it runs at its default, the fingers are solved exactly as driver-off, and the ForeArm
//     roll is re-shared AFTER the grip with the hand's world rotation cached and written back (no solver runs after it).
//  2. Pops: the grip takes the hand roll from a shortest-arc quaternion (SkierHandleGrip.Twist: tw.w<0 flip), so its
//     ForeArm roll jumps by share*360 when the total roll crosses +-180 (ship_j R f281-283, roll -170..-203 deg), and
//     v1b measured the residual AFTER that jump. v1c measures the TOTAL roll against the pre-grip ForeArm, unwraps it
//     against the previous frame, derives ForeArm and twist angles analytically, and rate-limits both (maxStepDeg).
// v1c3: variant B hard-coded: k (ForeArm share of the total roll while seated) 0.5, twist bone = 1.0 * (rest).
// No environment lookups; test-only driver-off is set from the QA harness (driverOn field), never here.
    public class SkierForearmTwist : MonoBehaviour
    {
        public Animator animator;
        [Range(0f, 1f)] public float share = 1f;
        [Range(0f, 1f)] public float foreK = 0.5f;
        public float maxStepDeg = 10f;   // authored per call at 60 fps; P1a applies it per second via StepDt (= maxStepDeg * dt * 60, 600 deg/s)
        [System.NonSerialized] public float stepDt = 1f / 60f;   // P1a: set by SkierRig each Drive
        float StepLim => maxStepDeg * Mathf.Clamp(stepDt * 60f, 0.25f, 4f);
        public bool driverOn = true;
        public string nameL = "forearm_twist_L", nameR = "forearm_twist_R";

        class Side { public Transform fore, hand, twist; public Quaternion relBind, twistBind, preFore, relTrue; public Vector3 axFore, axTwist; public float total, foreA, twA, lateRoll; public bool has, pre, hasLate, bindTried, hasTrue; }   // 6d2n: + relTrue/lateRoll/hasLate/bindTried/hasTrue
        readonly Side L = new Side(), R = new Side();
        bool inited; SkierHandleGrip grip;

        public float HandRollL => L.total; public float HandRollR => R.total;
        public float TwistL { get; private set; } public float TwistR { get; private set; }
        public float StepL { get; private set; } public float StepR { get; private set; }
        public float ForeL => L.foreA; public float ForeR => R.foreA;
        public string Variant => "B"; public float GripShare { get; private set; } = -1f; public float GripShareDefault { get; private set; } = -1f;
        public bool Ready => inited && (L.twist || R.twist);

        public void Init()
        {
            if (!animator) animator = GetComponent<Animator>();
            grip = animator ? animator.GetComponent<SkierHandleGrip>() : null;
            GripShareDefault = GripShare = grip ? grip.forearmTwistShare : -1f;   // never written
            share = 1f; foreK = 0.5f;   // v1c3: variant B hard-coded (no env lookups in shipping code)
            Debug.Log($"[FOREARM-TWIST] v1c3 B (hard-coded) foreK 0.5 share 1 maxStep {maxStepDeg} driverOn {driverOn} gripShare {GripShare} (unchanged)");
            Setup(L, nameL, HumanBodyBones.LeftHand); Setup(R, nameR, HumanBodyBones.RightHand);
            inited = true;
            if (!L.twist || !R.twist) Debug.LogWarning($"[FOREARM-TWIST-v1c] twist bone missing: L={(L.twist ? L.twist.name : "none")} R={(R.twist ? R.twist.name : "none")}");
        }

        void Setup(Side s, string nm, HumanBodyBones hb)
        {
            s.twist = Find(animator ? animator.transform : transform, nm); if (!s.twist) return;
            s.fore = s.twist.parent; s.hand = animator && animator.isHuman ? animator.GetBoneTransform(hb) : null;
            if (!s.hand || s.hand.parent != s.fore) { s.twist = null; return; }
            s.relBind = Quaternion.Inverse(s.fore.rotation) * s.hand.rotation;   // same moment/reference as SkierHandleGrip.Init (relBL/relBR)
            s.twistBind = s.twist.localRotation;
            s.axFore = s.hand.localPosition.sqrMagnitude > 1e-10f ? s.hand.localPosition.normalized : Vector3.up;   // roll about the ForeArm->hand line: hand position invariant
            s.axTwist = Quaternion.Inverse(s.twistBind) * s.axFore;
            s.has = false;
        }

        static Transform Find(Transform t, string nm)
        {
            if (t.name == nm || t.name.EndsWith(":" + nm)) return t;
            for (int i = 0; i < t.childCount; i++) { var r = Find(t.GetChild(i), nm); if (r) return r; }
            return null;
        }

        public static float TwistDeg(Quaternion q, Vector3 a)
        {
            float d = q.x * a.x + q.y * a.y + q.z * a.z; return Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(d, q.w) * Mathf.Rad2Deg);
        }

        /// <summary>SkierRig: right before handleGrip.Apply (after the arm IK). Caches the IK ForeArm.</summary>
        public void PreGrip()
        {
            if (!inited) Init();
            if (L.twist) { L.preFore = L.fore.localRotation; L.pre = true; }
            if (R.twist) { R.preFore = R.fore.localRotation; R.pre = true; }
        }

        /// <summary>SkierRig: right after handleGrip.Apply. Re-shares the ForeArm roll from the unwrapped total roll; hand world kept.</summary>
        public void Redistribute(float wL, float wR) { if (!inited) Init(); Re(L, wL); Re(R, wR); }

        static float Lim(float prev, float want, float m) => m > 0f ? prev + Mathf.Clamp(want - prev, -m, m) : want;

        void Re(Side s, float w)
        {
            if (!s.twist || !s.pre) return; s.pre = false;
            Quaternion foreGrip = s.fore.localRotation;
            Quaternion preW = s.fore.parent.rotation * s.preFore;
            float raw = TwistDeg(Quaternion.Inverse(preW) * s.hand.rotation * Quaternion.Inverse(s.relBind), s.axFore);
            float tot = s.has ? s.total + Mathf.DeltaAngle(s.total, raw) : raw;   // continuous: never jumps 360
            if (!driverOn) { s.total = tot; s.has = true; return; }   // off: measure only, grip's ForeArm untouched
            float ws = Mathf.Clamp01(w) * (grip ? grip.seatWeight : 1f); bool seated = grip == null || grip.Seated;
            float wantFore = seated ? foreK * ws * tot : 0f;
            if (!seated || ws <= 0.001f) wantFore = 0f;
            float fa = s.has ? (hold ? s.foreA : Lim(s.foreA, wantFore, StepLim)) : wantFore;   // #125 DT0-HOLD-v1
            Quaternion keep = s.hand.rotation;
            // replace the grip's (wrapped) ForeArm roll with fa about the same axis, from the pre-grip IK ForeArm
            s.fore.localRotation = s.preFore * Quaternion.AngleAxis(fa, s.axFore);
            s.hand.rotation = keep;   // hand world back; fingers are local children -> world unchanged up to float rounding, no solver after this
            s.total = tot; s.foreA = fa; s.has = true;
        }

        [System.NonSerialized] public bool hold;   // #125 DT0-HOLD-v1: set by SkierRig on dt<=0 re-evaluations
        float Do(Side s)
        {
            if (!s.twist) return 0f;
            if (!driverOn) { s.twist.localRotation = s.twistBind; return 0f; }
            float want = share * (s.total - s.foreA);   // roll left between the (re-shared) ForeArm and the hand
            float prev = s.twA; float a = s.has ? (hold ? prev : Lim(prev, want, StepLim)) : want;
            s.twA = a; s.twist.localRotation = s.twistBind * Quaternion.AngleAxis(a, s.axTwist);
            return Mathf.Abs(a - prev);
        }

        /// <summary>SkierRig: after correctives (main and fall path). Writes only the twist bones.</summary>
        public void Apply()
        {
            if (!inited) Init();
            if (!L.pre && !R.pre) { }   // fall path: no grip this frame; Re() did not run, totals hold
            StepL = Do(L); StepR = Do(R); TwistL = driverOn ? L.twA : 0f; TwistR = driverOn ? R.twA : 0f;
            SkierArmFix6n6.After(this);   // 6d2n6 ARM: mid-twist bones follow the twist bone just written (fall path too)
        }

        public void ResetUnwrap() { L.has = false; R.has = false; L.hasLate = false; R.hasLate = false; }

        // 6d2n TWISTSYNC6N (Justin 6d2m macro brief #4: glove wrist clipping in m-face). Apply() writes the twist bones right after the grip, but
        //   SkierRig then re-solves the arms (Arm6eP3/P4, PULLHANDLE211, EDGEHANDLE6N, WristCapLast211) and restores the hand's WORLD rotation,
        //   so the ForeArm (and the twist bone with it) moves while the hand does not. In Colin's 6d2m dumps the hand-vs-forearm_twist roll spans
        //   ~74 deg across frames L and R (it must be constant if the bone tracked the hand), up to ~100 deg (verify/twist_desync_check.py). The lean3e glove cuff and lean3d wrist skin are
        //   weighted forearm_twist + Hand (Blender read of the shipped FBXs), so that band candy-wraps into the jagged cuff shards.
        //   ResyncLate6n runs after the LAST hand write: re-measures the hand roll vs the CURRENT ForeArm (true bind from the bindposes) and puts
        //   share x it on the twist bone (unwrapped, no lag). Writes only the twist bones. Off: SKIVIEW_TWISTSYNC6N=0 (6d2m Apply-time value kept).
        static int twistSync6n = -1;
        public float LateRollL6n => L.lateRoll; public float LateRollR6n => R.lateRoll;
        public void ResyncLate6n()
        {
            if (twistSync6n < 0) { twistSync6n = System.Environment.GetEnvironmentVariable("SKIVIEW_TWISTSYNC6N") == "0" ? 0 : 1; Debug.Log("[FOREARM-TWIST] 6d2n twistsync6n " + (twistSync6n == 1 ? "ON" : "OFF") + " (SKIVIEW_TWISTSYNC6N)"); }
            if (twistSync6n != 1 || !inited || !driverOn) { SkierArmFix6n6.After(this); return; }   // 6d2n6 ARM: still refresh the mids (twist from Apply)
            Late(L); Late(R);
            SkierArmFix6n6.After(this);   // 6d2n6 ARM: after the LAST twist write
        }
        void Late(Side s)
        {
            if (!s.twist || !s.fore || !s.hand) return;
            if (!s.bindTried) { s.bindTried = true; s.relTrue = BindRel(s.fore, s.hand, out s.hasTrue); if (!s.hasTrue) s.relTrue = s.relBind; }
            float roll = TwistDeg(Quaternion.Inverse(s.fore.rotation) * s.hand.rotation * Quaternion.Inverse(s.relTrue), s.axFore);
            float r = s.hasLate ? s.lateRoll + Mathf.DeltaAngle(s.lateRoll, roll) : roll;
            float a = hold ? s.twA : share * r;
            s.twist.localRotation = s.twistBind * Quaternion.AngleAxis(a, s.axTwist); s.twA = a; s.lateRoll = r; s.hasLate = true;
            if (s == L) TwistL = a; else TwistR = a;
        }
        Quaternion BindRel(Transform fore, Transform hand, out bool ok)
        {
            ok = false; var root = animator ? animator.transform : transform;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.sharedMesh == null) continue; var bs = smr.bones; var bp = smr.sharedMesh.bindposes; if (bs == null || bp == null || bp.Length != bs.Length) continue;
                int iF = System.Array.IndexOf(bs, fore), iH = System.Array.IndexOf(bs, hand); if (iF < 0 || iH < 0) continue;
                Matrix4x4 a = bp[iF].inverse, b = bp[iH].inverse;
                ok = true; return Quaternion.Inverse(Quaternion.LookRotation(a.GetColumn(2), a.GetColumn(1))) * Quaternion.LookRotation(b.GetColumn(2), b.GetColumn(1));
            }
            return Quaternion.identity;
        }
    }
}
