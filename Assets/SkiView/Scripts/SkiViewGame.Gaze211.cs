// QAFIX-210m4 (Blake QA-210m3 D-04): FaceCloseUp eyes held a fixed stare. SV_Head heads (SkiView_Face_Male_V1 / _Female_V1) have NO blend
// shapes and NO eyelid bones: Eye_L/R_* and Lids_L/R_* are skinned 100% to mixamorig:Head (the LeftEye/RightEye bones carry no weights),
// so the eye bones cannot move the eyes and nothing can close a lid. This file:
//  * GAZE (all builds): swaps the Head slot of each eye renderer's bone array for a pivot (child of Head) that rotates about the eyeball
//    centre and equals Head at rest (mesh and bindposes untouched; the FBX is not readable), then aims the pivots:
//    toward the inside of the turn around the ball (-0.35..+0.30 s on Diego's real-time
//    ball clock), toward the boat on the pull and outside the course, with small random saccades (0.35-1.4 s apart, +-3 deg yaw, +-1.5 pitch).
//  * BLINK: drives a blend shape whose name contains "blink" / "eyesclosed" if the head has one (Holly's redesign heads), 3-6 s apart, 150 ms
//    close-open. On SV_Head none exists, so there is no blink and the log says so once. No fake lid geometry.
// SKIVIEW_GAZE211=0 turns it all off. Cost: two Transform rotations per frame plus one SetBlendShapeWeight when a blink shape exists.
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        public const float GAZE211_YAW_MAX = 28f, GAZE211_PITCH_UP = 10f, GAZE211_PITCH_DN = 15f, GAZE211_SMOOTH_S = 0.12f, GAZE211_SACC_S = 0.03f;
        public const float GAZE211_IN0 = -0.35f, GAZE211_IN1 = 0.30f, BLINK211_MIN_S = 3f, BLINK211_MAX_S = 6f, BLINK211_DUR_S = 0.15f;
        [System.NonSerialized] bool gazeInit211, gazeOff211, gazeLogged211;
        [System.NonSerialized] GameObject gazeFor211;
        [System.NonSerialized] Transform[] gazeEyePiv211 = new Transform[0];
        [System.NonSerialized] Transform[] gazePivots211 = new Transform[0]; [System.NonSerialized] Vector3[] gazeCtr211 = new Vector3[0];
        [System.NonSerialized] SkinnedMeshRenderer[] blinkSmr211 = new SkinnedMeshRenderer[0]; [System.NonSerialized] int[] blinkIdx211 = new int[0];
        [System.NonSerialized] Vector2 gazeYP211, gazeYPVel211, saccOff211, saccCur211, saccVel211; [System.NonSerialized] float saccT211, blinkT211 = 4f, blinkPh211 = -1f, gazeInW211, gazeInWVel211;

        /// <summary>World-space course centre of the active lake from the baked BoatPath straight (xs/zs/along, |along| &lt; 130, read only):
        /// mean(p - CourseFwd(1) * along). Falls back to the scoring frame (origin) when the path has no course samples. offErr = |centre|.</summary>
        Vector3 CourseCentre211(out int n, out float offErr)
        {
            n = 0; offErr = 0f; Vector3 acc = Vector3.zero;
            if (path != null && path.xs != null && path.zs != null && path.along != null)
            {
                Vector3 cf1 = path.CourseFwd(1); cf1.y = 0f; if (cf1.sqrMagnitude > 1e-6f) cf1.Normalize();
                int m = Mathf.Min(path.xs.Length, Mathf.Min(path.zs.Length, path.along.Length));
                for (int i = 0; i < m; i++) { float a = path.along[i]; if (Mathf.Abs(a) >= 130f) continue; acc += new Vector3(path.xs[i], 0f, path.zs[i]) - cf1 * a; n++; }
            }
            Vector3 c = n > 0 ? acc / n : Vector3.zero; offErr = c.magnitude; return c;
        }

        GameObject ActiveFace211() => SkierV5Active211() != null ? SkierV5Active211() : faceMale125 != null && faceMale125.activeInHierarchy ? faceMale125 : faceFemale125 != null && faceFemale125.activeInHierarchy ? faceFemale125 : null;

        void InitGaze211(GameObject face, Transform hb)
        {
            if (face != idleBlinkFace211) InitIdleBlink211(face); bool blinkOwned = IdleBlinkOwns211(face);   // BLINK-210m6b: the Athletes idle blink owns Blink_L/Blink_R on this head
            gazeFor211 = face; var piv = new System.Collections.Generic.List<Transform>(); var ctr = new System.Collections.Generic.List<Vector3>(); var bs = new System.Collections.Generic.List<SkinnedMeshRenderer>(); var bi = new System.Collections.Generic.List<int>();
            foreach (var sm in face.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = sm.sharedMesh; if (mesh == null) continue; string n = sm.name.ToLowerInvariant();
                if (!blinkOwned) for (int k = 0; k < mesh.blendShapeCount; k++) { string bn = mesh.GetBlendShapeName(k).ToLowerInvariant(); if (bn.Contains("blink") || bn.Contains("eyesclosed") || bn.Contains("eyes_closed")) { bs.Add(sm); bi.Add(k); } }
                if (!n.StartsWith("eye_") || n.Contains("lid")) continue;
                var bones = sm.bones; int hi = -1; for (int k = 0; k < bones.Length; k++) if (bones[k] == hb) { hi = k; break; }
                if (hi < 0) { Debug.LogWarning($"[SkiView] gaze211: {sm.name} is not bound to the head bone; eye left static"); continue; }
                // SV_Head FBX: Eye_* verts are 100% mixamorig:Head (checked offline, README-QAFIX-210m4.md). The mesh is not readable, so the mesh
                // and its bindposes are left alone: the Head slot of this renderer's bone array is swapped for a pivot whose world matrix is
                // Head * T(c) * R * T(-c) (c = eyeball centre, head-local), i.e. localPosition = c - R c, localRotation = R. R = identity = rest.
                Vector3 c = hb.InverseTransformPoint(sm.bounds.center);
                var p = new GameObject("EyePivot211_" + sm.name).transform; p.SetParent(hb, false); p.localPosition = Vector3.zero; p.localRotation = Quaternion.identity; p.localScale = Vector3.one;
                var nb = (Transform[])bones.Clone(); nb[hi] = p; sm.bones = nb; piv.Add(p); ctr.Add(c);
            }
            gazePivots211 = piv.ToArray(); gazeCtr211 = ctr.ToArray(); blinkSmr211 = bs.ToArray(); blinkIdx211 = bi.ToArray();
            if (!gazeLogged211) { gazeLogged211 = true; Debug.Log($"[SkiView] gaze211: {face.name}: {gazePivots211.Length} eye pivots; blink {(blinkOwned ? "via idleblink211 (Blink_L/Blink_R)" : blinkSmr211.Length > 0 ? blinkSmr211.Length + " blend shape(s)" : "NONE (no blink blend shape and no eyelid bones on this head)")}"); }
        }

        void UpdateGaze211()
        {
            if (!gazeInit211) { gazeInit211 = true; gazeOff211 = System.Environment.GetEnvironmentVariable("SKIVIEW_GAZE211") == "0"; }
            if (gazeOff211 || !Application.isPlaying) return;
            var hb = HeadBone(); var face = ActiveFace211(); if (hb == null || face == null) return;
            if (face != gazeFor211) InitGaze211(face, hb);
            float dt = Mathf.Max(0f, Time.deltaTime); if (dt <= 0f) return;
            // target: inside of the turn around the ball, the boat otherwise
            Vector3 eye = hb.position + hb.up * 0.08f, boat = (boatTow != null ? boatTow.position : boatPos + Vector3.up);
            float t = rig != null ? rig.PoseFixClock211 : float.NaN;
            float wIn = (!float.IsNaN(t) && t > GAZE211_IN0 && t < GAZE211_IN1) ? 1f : 0f;
            gazeInW211 = Mathf.SmoothDamp(gazeInW211, wIn, ref gazeInWVel211, 0.10f, Mathf.Infinity, dt);
            Vector3 tgt = boat;
            if (gazeInW211 > 1e-3f && path != null)
            {
                Vector3 c = CourseCentre211(out _, out _), cf = path.CourseFwd(passDir); cf.y = 0f; cf = cf.sqrMagnitude > 1e-6f ? cf.normalized : Vector3.forward;
                Vector3 inside = c + cf * (Vector3.Dot(skierPos - c, cf) + 8f); inside.y = eye.y - 0.6f;   // the centreline ~8 m ahead, a little down
                tgt = Vector3.Lerp(boat, inside, gazeInW211);
            }
            Vector3 ld = hb.InverseTransformDirection(tgt - eye); if (ld.sqrMagnitude < 1e-6f) ld = Vector3.forward;
            float yaw = Mathf.Atan2(ld.x, ld.z) * Mathf.Rad2Deg, pitch = Mathf.Atan2(ld.y, new Vector2(ld.x, ld.z).magnitude) * Mathf.Rad2Deg;
            Vector2 want = new Vector2(Mathf.Clamp(yaw, -GAZE211_YAW_MAX, GAZE211_YAW_MAX), Mathf.Clamp(pitch, -GAZE211_PITCH_DN, GAZE211_PITCH_UP));
            gazeYP211 = Vector2.SmoothDamp(gazeYP211, want, ref gazeYPVel211, GAZE211_SMOOTH_S, Mathf.Infinity, dt);
            saccT211 -= dt; if (saccT211 <= 0f) { saccT211 = Random.Range(0.35f, 1.4f); saccOff211 = new Vector2(Random.Range(-3f, 3f), Random.Range(-1.5f, 1.5f)); }
            saccCur211 = Vector2.SmoothDamp(saccCur211, saccOff211, ref saccVel211, GAZE211_SACC_S, Mathf.Infinity, dt);
            Vector2 g = gazeYP211 + saccCur211; Quaternion q = Quaternion.Euler(-g.y, g.x, 0f);
            for (int i = 0; i < gazePivots211.Length; i++) if (gazePivots211[i] != null) { gazePivots211[i].localRotation = q; gazePivots211[i].localPosition = gazeCtr211[i] - q * gazeCtr211[i]; }
            if (blinkSmr211.Length == 0) return;
            if (blinkPh211 < 0f) { blinkT211 -= dt; if (blinkT211 <= 0f) { blinkPh211 = 0f; blinkT211 = Random.Range(BLINK211_MIN_S, BLINK211_MAX_S); } }
            float bw = 0f; if (blinkPh211 >= 0f) { blinkPh211 += dt; float u = blinkPh211 / BLINK211_DUR_S; bw = u < 0.4f ? u / 0.4f : u < 0.6f ? 1f : Mathf.Max(0f, (1f - u) / 0.4f); if (u >= 1f) { blinkPh211 = -1f; bw = 0f; } }
            for (int i = 0; i < blinkSmr211.Length; i++) if (blinkSmr211[i] != null) blinkSmr211[i].SetBlendShapeWeight(blinkIdx211[i], bw * 100f);
        }
    }
}
