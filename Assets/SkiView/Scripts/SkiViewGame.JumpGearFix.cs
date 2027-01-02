using UnityEngine;

namespace SkiView
{
    /// <summary>#125: the authored JumpSki_V1 pair comes in from Blender with its length on local +Y and the binding
    /// rotated 90 deg, so PoseJumpSkis stood each ski on end and the feet aimed into the water. This puts every ski on the
    /// convention the jump code expects (origin at the tail on the base, +Z to the tip, +Y up off the deck), adds a level
    /// "Boot" heel attach on the deck at the binding, and seats the helmet on the Head bone from the head's own top.</summary>
    public partial class SkiViewGame
    {
        bool jumpGearNormalized;

        void NormalizeJumpGear()
        {
            if (jumpGearNormalized) return;
            jumpGearNormalized = true;
            float ankleZ = -1f;
            foreach (var ski in new[] { jumpSkiL, jumpSkiR })
            {
                if (ski == null) continue;
                float z = NormalizeJumpSki(ski);
                if (z > 0f) ankleZ = z;
            }
            if (ankleZ > 0f) jumpSkiAnkleZ = ankleZ;
            jumpStanceHalf = JUMP_STANCE_HALF;
            if (!Helmet125Ready) SeatHelmet();   // Holly's skinned helmet must not be reparented/rescaled
        }

        static Bounds LocalBounds(Transform root, System.Func<Transform, bool> pick)
        {
            bool any = false; var b = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !pick(mf.transform)) continue;
                if (mf.name.Contains("LOD1") || mf.name.Contains("LOD2")) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(mf.transform.TransformPoint(c));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return any ? b : new Bounds(Vector3.zero, Vector3.zero);
        }

        /// <summary>Raymond PR8-JUMP-GRADE #1: lock the boots into the bindings for the whole jump. After the rig has posed the
        /// body, each foot is turned flat onto its ski (toe along the ski, sole on the deck) and the ski is moved so its Boot
        /// attach sits exactly under that ankle. Ski pitch / V / roll from PoseJumpSkis are kept.</summary>
        void LockJumpBoots(float dt = 0f)
        {
            TrimJumpTorso(dt);
            if (!JumpGearOn || rig == null || rig.animator == null) return;
            LockOneJumpBoot(jumpSkiL, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            LockOneJumpBoot(jumpSkiR, HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
        }

        void LockOneJumpBoot(Transform ski, HumanBodyBones fb, HumanBodyBones tb)
        {
            if (ski == null || !ski.gameObject.activeInHierarchy || rig == null) return;
            var foot = RigBone(fb); var toe = RigBone(tb);
            var boot = JumpBoot(ski); if (foot == null || boot == null) return;
            if (toe != null)
            {
                Vector3 cur = toe.position - foot.position;
                Vector3 want = ski.forward * cur.magnitude * 0.9f - ski.up * Mathf.Max(0f, rig.ankleAboveSole - 0.02f);
                foot.rotation = Quaternion.FromToRotation(cur, want) * foot.rotation;
            }
            Vector3 ankle = boot.position + boot.rotation * new Vector3(0f, 0.012f + rig.ankleAboveSole, 0.068f);   // unscaled offset (boot may be scaled)
            ski.position += foot.position - ankle;
        }

        Transform jumpBootL, jumpBootR; Transform jumpBootOwnerL, jumpBootOwnerR;
        Transform JumpBoot(Transform ski)
        {
            if (ski == jumpSkiL)
            {
                if (jumpBootOwnerL != ski) { jumpBootOwnerL = ski; jumpBootL = ski != null ? ski.Find("Boot") : null; }
                return jumpBootL;
            }
            if (ski == jumpSkiR)
            {
                if (jumpBootOwnerR != ski) { jumpBootOwnerR = ski; jumpBootR = ski != null ? ski.Find("Boot") : null; }
                return jumpBootR;
            }
            return ski != null ? ski.Find("Boot") : null;
        }

        /// <summary>#125: the keyframe torso angles are WORLD, from vertical. The rig's hinge (jumpPitchDeg) does not map 1:1 to the
        /// final torso (clip + arm IK pull it back), so a slow trim closes the loop on the measured hips->neck line.</summary>
        float jumpTorsoTarget = float.NaN, torsoTrim;
        public float TorsoWorldDeg { get; private set; }
        void TrimJumpTorso(float dt)
        {
            if (rig == null || rig.animator == null || skier == null) return;
            var hp = RigBone(HumanBodyBones.Hips); var nk = RigBone(HumanBodyBones.Neck);
            if (hp == null || nk == null) return;
            Vector3 d = nk.position - hp.position; Vector3 f = skier.forward; f.y = 0f; if (f.sqrMagnitude < 1e-6f) return; f.Normalize();
            TorsoWorldDeg = Mathf.Atan2(Vector3.Dot(d, f), d.y) * Mathf.Rad2Deg;
            if (mode != Mode.Jump || float.IsNaN(jumpTorsoTarget)) { torsoTrim = Mathf.MoveTowards(torsoTrim, 0f, 90f * dt); return; }
            if (dt <= 0f) return;
            torsoTrim = Mathf.Clamp(torsoTrim + (jumpTorsoTarget - TorsoWorldDeg) * Mathf.Min(1f, 10f * dt), -45f, 60f);
        }

        public const float FRONT_ANKLE_MINUS_HEEL = 0.065f;
        /// <summary>Single source until Raymond's reference: half the jump stance (0.30 m) and the jump ski length read from the asset.</summary>
        public const float JUMP_STANCE_HALF = 0.15f;   // placeholder (Raymond)
        public const float JUMP_SKI_LEN = 2.235f, JUMP_HEEL_FROM_TAIL = 0.737f;   // Diego OEM: heel 0.330 L, ankle 0.802
        public static float JumpSkiLenM = JUMP_SKI_LEN;

        /// <summary>Highest point toward topDir among mesh vertices in the outer 15% of one end (sign along L).</summary>
        static float TopAt(Transform ski, Vector3 L, Vector3 topDir, Vector3 c, float sign)
        {
            float best = float.MinValue, maxAlong = 0f;
            var mfs = ski.GetComponentsInChildren<MeshFilter>(true);
            foreach (var mf in mfs) { if (mf.sharedMesh == null) continue; foreach (var v in MeshPts125(mf.sharedMesh)) maxAlong = Mathf.Max(maxAlong, Vector3.Dot(ski.InverseTransformPoint(mf.transform.TransformPoint(v)) - c, L) * sign); }
            foreach (var mf in mfs)
            {
                if (mf.sharedMesh == null || mf.name.Contains("Binding") || mf.name.Contains("Boot") || mf.name.Contains("Fin")) continue;
                foreach (var v in MeshPts125(mf.sharedMesh))
                {
                    Vector3 p = ski.InverseTransformPoint(mf.transform.TransformPoint(v)) - c;
                    if (Vector3.Dot(p, L) * sign > maxAlong * 0.85f) best = Mathf.Max(best, Vector3.Dot(p, topDir));
                }
            }
            return best;
        }

        static Transform Deep(Transform t, System.Func<Transform, bool> f)
        {
            if (f(t)) return t;
            for (int i = 0; i < t.childCount; i++) { var r = Deep(t.GetChild(i), f); if (r != null) return r; }
            return null;
        }

        /// <returns>ankle distance from the tail along +Z, or -1 when the ski was already on the convention</returns>
        static float NormalizeJumpSki(Transform ski)
        {
            if (ski.Find("AxisFix") != null || ski.Find("LenFix") != null) return -1f;
            var all = LocalBounds(ski, t => true);
            Vector3 s = all.size;
            if (s.z >= s.y && s.z >= s.x) return -1f;   // procedural ski: already +Z
            int longA = s.y >= s.x ? 1 : 0;
            Vector3 L = longA == 1 ? Vector3.up : Vector3.right;
            // thickness: the axis the fin hangs off along (not the smaller box side, the binding is tall)
            var finB = LocalBounds(ski, t => t.name.Contains("Fin"));
            var bindB = LocalBounds(ski, t => t.name.Contains("Binding"));
            Vector3 A = longA == 1 ? Vector3.right : Vector3.up, B = Vector3.forward;
            Vector3 fd = finB.center - all.center;
            Vector3 T = Mathf.Abs(Vector3.Dot(fd, A)) > Mathf.Abs(Vector3.Dot(fd, B)) ? A : B;
            float finSide = finB.size.sqrMagnitude > 0f ? Mathf.Sign(Vector3.Dot(fd, T)) : -1f;
            Vector3 topDir = -T * finSide;
            // Diego JUMP-BOOT-ATTACH-CHECK #1: the square tail carries the Spray/Trail emitters (f875251 rule); the upturned, tapered
            // end is the tip. The binding offset is only the last fallback.
            float tailSide = 0f; string tailBy = "none";
            var tailMark = Deep(ski, t => t.name.StartsWith("SprayEmitter") || t.name.StartsWith("TrailEmitter"));
            if (tailMark != null) { tailSide = Vector3.Dot(ski.InverseTransformPoint(tailMark.position) - all.center, L); tailBy = tailMark.name; }
            if (Mathf.Abs(tailSide) < 0.05f)
            {
                // upturn: the tip end's bounds rise further off the base (along topDir) than the tail's
                float hiPos = TopAt(ski, L, topDir, all.center, +1f), hiNeg = TopAt(ski, L, topDir, all.center, -1f);
                if (Mathf.Abs(hiPos - hiNeg) > 0.01f) { tailSide = hiPos > hiNeg ? -1f : 1f; tailBy = "upturn"; }
            }
            if (Mathf.Abs(tailSide) < 0.05f && tailBy != "upturn")
            {
                float bindOff = bindB.size.sqrMagnitude > 0f ? Vector3.Dot(bindB.center - all.center, L) : 0f;
                tailSide = bindOff; tailBy = "binding (fallback)";   // binding just behind the middle = toward the tail
            }
            Vector3 tipDir = tailSide > 0f ? -L : L;
            int thinA = T == Vector3.right ? 0 : T == Vector3.up ? 1 : 2;
            var fix = new GameObject("AxisFix").transform;
            fix.SetParent(ski, false);
            var kids = new System.Collections.Generic.List<Transform>();
            for (int i = 0; i < ski.childCount; i++) if (ski.GetChild(i) != fix) kids.Add(ski.GetChild(i));
            foreach (var k in kids) k.SetParent(fix, true);
            fix.localRotation = Quaternion.Inverse(Quaternion.LookRotation(tipDir, topDir));
            var body = LocalBounds(ski, t => !t.name.Contains("Fin"));
            fix.localPosition = new Vector3(-body.center.x, -body.min.y, -body.min.z);
            body = LocalBounds(ski, t => !t.name.Contains("Fin"));
            // Raymond JUMP-BOOT-POSITION-AND-SKI-LENGTH: one length, 2.24 m (88", elite adult). Scale the asset to it.
            if (body.size.z > 0.5f)
            {
                float k = JUMP_SKI_LEN / body.size.z;   // length only: width and thickness stay as authored
                var len = new GameObject("LenFix").transform; len.SetParent(ski, false);
                fix.SetParent(len, true); len.localScale = new Vector3(1f, 1f, k);
                body = LocalBounds(ski, t => !t.name.Contains("Fin"));
            }
            var old = Deep(fix, t => t.name == "Boot" || t.name.StartsWith("FrontBoot"));
            if (old != null) old.name = "BootMesh";
            var bind = LocalBounds(ski, t => t.name.Contains("Binding"));
            float heelZ, deckY;
            deckY = bind.size.sqrMagnitude > 0f ? bind.min.y : body.max.y - 0.02f;
            // Raymond: heel 0.76 m from the tail (ankle ~0.82, ~0.375 L). The asset binding sits at ~0.51 L, so slide it (and the boot mesh) back.
            heelZ = JUMP_HEEL_FROM_TAIL;
            if (bind.size.sqrMagnitude > 0f)
            {
                float dz = heelZ - (bind.min.z + 0.03f);
                foreach (var t in fix.GetComponentsInChildren<Transform>(true))
                    if ((t.name.Contains("Binding") || t.name == "BootMesh") && (t.parent == null || !(t.parent.name.Contains("Binding") || t.parent.name == "BootMesh")))
                        t.position += ski.TransformVector(new Vector3(0f, 0f, dz));
            }
            var boot = new GameObject("Boot").transform;
            boot.SetParent(ski, false);
            boot.localPosition = new Vector3(0f, Mathf.Max(0.02f, deckY), heelZ);
            boot.localRotation = Quaternion.identity;
            float ankle = heelZ + FRONT_ANKLE_MINUS_HEEL;   // Diego: FRONT_ANKLE - FRONT_HEEL
            JumpSkiLenM = body.size.z;
            Debug.Log($"[SkiView] #125 jump ski {ski.name}: long {(longA == 1 ? "Y" : "X")} thin {thinA} tail by {tailBy} ({tailSide:0.00}) finSide {finSide} -> len {body.size.z:0.00} m, deck {deckY:0.000} m, heel {heelZ:0.00} m, bind {bind.min} {bind.max}");
            return ankle;
        }

        void SeatHelmet()
        {
            if (helmet == null || rig == null || rig.animator == null) return;
            var head = rig.animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;
            var top = Deep(head, t => t != head && t.name.Contains("HeadTop"));
            Vector3 upW = top != null ? (top.position - head.position) : head.up;
            float hl = upW.magnitude; if (hl < 0.05f) hl = 0.2f;
            upW.Normalize();
            Vector3 fw = rig.animator.transform.forward; fw -= Vector3.Dot(fw, upW) * upW;
            if (fw.sqrMagnitude < 1e-4f) fw = head.forward;
            fw.Normalize();
            var t0 = helmet.transform;
            t0.SetParent(head, true);
            t0.SetPositionAndRotation(head.position + upW * (hl * 0.60f) - fw * 0.012f, Quaternion.LookRotation(fw, upW));
            Vector3 want = new Vector3(0.215f, 0.205f, 0.245f), ls = head.lossyScale;
            t0.localScale = new Vector3(want.x / ls.x, want.y / ls.y, want.z / ls.z);
            Debug.Log($"[SkiView] #125 helmet seated on {head.name}: headTop={(top != null ? top.name : "none")} skull {hl:0.000} m");
        }
        static Vector3[] MeshPts125(Mesh m)
        {
            if (m.isReadable) return m.vertices;
            var b = m.bounds; var pts = new Vector3[8];   // r6b6b: non-readable mesh -> bounds corners
            for (int k = 0; k < 8; k++) pts[k] = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
            return pts;
        }
    }
}
