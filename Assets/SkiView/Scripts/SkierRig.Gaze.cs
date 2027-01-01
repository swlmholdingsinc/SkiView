using UnityEngine;

namespace SkiView
{
    /// GAZE-R12 (Diego, dev17, Dec 11 2026, CT): natural head/neck gaze tracking on the slalom pass.
    /// The skier looks down-course and into the turn instead of staying locked on the rope line. Look target:
    ///   * the hips' travel heading, led by its own turn rate (GZ_LEAD_S ahead, at most GZ_LEAD_MAX deg), so the eyes go into the turn before the body;
    ///   * blended GZ_BOAT toward the boat (down-course).
    /// Only YAW about world up is added. Rotating about world up leaves head pitch and roll versus the horizon unchanged, so the
    /// full-pass head tilt bands and LevelHead's no-above-horizon pitch clamp keep their values. Split: Neck GZ_NECK, Head the rest
    /// (the head is the neck's child, so it ends at the full yaw). Clamps: head yaw vs chest <= GZ_CHEST_MAX, added yaw <= GZ_ADD_MAX, and
    /// dev17b: final face direction vs hips travel <= GZ_TRAVEL_MAX (or the carried value if that is already larger). This keeps Ray's
    /// B?12 "eyes / face direction <= 45 deg of travel at the ball". dev17a led +-35 plus a 25% boat pull and read 55-75 deg (fail).
    /// Damped with a critically damped spring (omega GZ_OMEGA), ramped in/out at GZ_FADE per second: no snap at pass start/end or on falls.
    /// Runs after FullPassLate and before WristCapLast211. Neck/Head are leaves for the arm chain, so hands, handle and IK are untouched.
    /// It is visual only and writes no sim state. Kill switch in all builds: -gaze 0 or SKIVIEW_GAZE=0 (method returns at once; rel16 head pose).
    /// dev18 (Justin Gate 4: "head/neck still reads stiffly locked back with the torso lean on Ball 1"): two more uncoupled channels on the same 35/65 split.
    ///  * COUNTER-ROLL: the frontal head tilt (PoseLogR12 head_tilt_world) is brought toward eye-level, down to GZ_ROLL_TGT_M/F (dev19), never below it
    ///    (Ray's ball band is M 20-45 / F 18-37, so 24 keeps B?11), at most GZ_ROLL_MAX; it is only ever applied in the reducing direction.
    ///  * PITCH: the chin comes level/down to GZ_PITCH_TARGET (face slightly below the horizon, toward the course), at most GZ_PITCH_MAX, never up.
    ///  Both are critically damped springs (omega GZ_OMEGA) and are faded with gzW; -gaze 0 still skips the whole method (rel16 head).
    public partial class SkierRig
    {
        public static bool gazeR12 = true;   // default ON (dev17)
        public const float GZ_NECK = 0.35f, GZ_LEAD_S = 0.45f, GZ_LEAD_MAX = 35f, GZ_BOAT = 0.25f, GZ_CHEST_MAX = 70f, GZ_ADD_MAX = 45f, GZ_OMEGA = 6f, GZ_FADE = 2f, GZ_TRAVEL_MAX = 20f,
            GZ_ROLL_TGT_M = 22.5f, GZ_ROLL_TGT_F = 20.5f, GZ_ROLL_MAX = 22f, GZ_PITCH_TARGET = -14f, GZ_PITCH_MAX = 25f, GZ_PR_TAU = 0.06f;   // dev20d: face-vs-travel cone 25 -> 20 (the roll/tuck on a yawed head adds ~2-5 deg of heading; dev20c BE12 41 read 46.6). dev20b: targets 22.5/20.5 (dev20a 21/19 put BE11 at 17.8-19.8, under Ray's 18/20 floor); pitch eased in with gzW^2 (dev20a G06 gate head 15.30 > 15). dev20 Gate 4: fast roll/pitch filter (dev19 omega-6 spring lagged the 0.25 s Ball-1 peak), deeper roll + chin tuck
        int gzDbgN; float gzYaw, gzYawV, gzW, gzTravYaw, gzRate, gzRoll, gzRollV, gzPitch, gzPitchV; Vector3 gzHipsPrev; bool gzInit;
        public float GazeYawDeg => gzYaw * gzW; public float GazeRollDeg => gzRoll * gzW; public float GazePitchDeg => gzPitch * gzW;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void GazeBoot()
        {
            gazeR12 = R12Switch("-gaze", "SKIVIEW_GAZE");
            Debug.Log("[SkiView] gaze-r12 " + (gazeR12 ? "ON (default)" : "OFF (kill switch -gaze 0 / SKIVIEW_GAZE=0)") + " neck " + GZ_NECK.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + "/head " + (1f - GZ_NECK).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " yaw<=" + GZ_CHEST_MAX + " vs chest, add<=" + GZ_ADD_MAX + ", lead " + GZ_LEAD_S + " s (<=" + GZ_LEAD_MAX + "), boat " + GZ_BOAT + ", omega " + GZ_OMEGA + ", face-vs-travel<=" + GZ_TRAVEL_MAX + ", roll tgt M" + GZ_ROLL_TGT_M + "/F" + GZ_ROLL_TGT_F + " max " + GZ_ROLL_MAX + ", pitch target " + GZ_PITCH_TARGET + " max " + GZ_PITCH_MAX + ", GAZE-R12 dev20d (roll/pitch tau " + GZ_PR_TAU + " s)");
        }

        static float Yaw(Vector3 v) { return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; }

        void GazeLate(bool on, Vector3 toBoat, Vector3 skierFwdH)
        {
            if (head == null || neck == null || hips == null) return;
            bool adv = driveDt > 0f && !holdAll;
            Vector3 hp = hips.position;
            if (!gzInit || snapAll) { gzHipsPrev = hp; gzTravYaw = Yaw(head.forward); gzRate = 0f; gzYaw = 0f; gzYawV = 0f; gzRoll = gzRollV = gzPitch = gzPitchV = 0f; gzInit = true; }
            if (adv)
            {
                Vector3 vel = (hp - gzHipsPrev) / driveDt; vel.y = 0f; gzHipsPrev = hp;
                if (vel.sqrMagnitude > 1f)
                {
                    float ty = Yaw(vel), a = 1f - Mathf.Exp(-driveDt / 0.10f);
                    float r = Mathf.DeltaAngle(gzTravYaw, ty) / driveDt;   // deg/s
                    gzRate = Mathf.Lerp(gzRate, Mathf.Clamp(r, -360f, 360f), 1f - Mathf.Exp(-driveDt / 0.15f));
                    gzTravYaw = gzTravYaw + Mathf.DeltaAngle(gzTravYaw, ty) * a;
                }
                gzW = Mathf.MoveTowards(gzW, on ? 1f : 0f, GZ_FADE * driveDt);
            }
            else if (snapAll) gzW = on ? 1f : 0f;
            if (gzW <= 1e-4f && !on) { gzYaw = 0f; gzYawV = 0f; gzRoll = gzRollV = gzPitch = gzPitchV = 0f; return; }

            Vector3 hf = head.forward; hf.y = 0f; if (hf.sqrMagnitude < 1e-6f) return;
            float headYaw = Yaw(hf);
            float look = gzTravYaw + Mathf.Clamp(gzRate * GZ_LEAD_S, -GZ_LEAD_MAX, GZ_LEAD_MAX);
            Vector3 tb = toBoat; tb.y = 0f;
            if (tb.sqrMagnitude > 1e-4f) look += Mathf.DeltaAngle(look, Yaw(tb)) * GZ_BOAT;
            float want = Mathf.Clamp(Mathf.DeltaAngle(headYaw, look), -GZ_ADD_MAX, GZ_ADD_MAX);
            if (chest != null)
            {
                Vector3 cf = chest.forward; cf.y = 0f;
                if (cf.sqrMagnitude > 1e-6f) { float rel = Mathf.DeltaAngle(Yaw(cf), headYaw); want = Mathf.Clamp(rel + want, -GZ_CHEST_MAX, GZ_CHEST_MAX) - rel; }
            }
            float travYaw = gzTravYaw;   // dev17c: same travel reference as FullPassHead / PoseLogR12 v4 (fpTravel, tau 0.08 s) when full-pass is on
            if (fullPassR12 && a2b3R12 && fpHipsInit && fpTravel.sqrMagnitude > 1e-4f) { Vector3 ft = fpTravel; ft.y = 0f; if (ft.sqrMagnitude > 1e-6f) travYaw = Yaw(ft); }
            float relT = Mathf.DeltaAngle(travYaw, headYaw), limT = Mathf.Max(GZ_TRAVEL_MAX, Mathf.Abs(relT));
            want = Mathf.Clamp(relT + want, -limT, limT) - relT;
            if (!on) want = 0f;
            if (snapAll) { gzYaw = want; gzYawV = 0f; }
            else if (adv)
            {   // critically damped spring (exact for a fixed dt step, semi-implicit Euler is fine at 60-240 Hz)
                float w = GZ_OMEGA, acc = w * w * (want - gzYaw) - 2f * w * gzYawV;
                gzYawV += acc * driveDt; gzYaw += gzYawV * driveDt;
            }
            float y = gzYaw * gzW; y = Mathf.Clamp(relT + y, -limT, limT) - relT;   // hard bound on the applied yaw too (spring lag cannot overshoot the travel cone)
            Quaternion head0 = head.rotation, qy = Quaternion.AngleAxis(y, Vector3.up), h1 = qy * head0;
            // PITCH (chin level/down): only lowers the face; axis = horizontal right of the yawed head
            Vector3 f1 = h1 * Vector3.forward, fH = new Vector3(f1.x, 0f, f1.z);
            if (fH.sqrMagnitude < 1e-6f) return;
            fH.Normalize(); Vector3 rH = Vector3.Cross(Vector3.up, fH).normalized;
            float p1 = Mathf.Asin(Mathf.Clamp(f1.y, -1f, 1f)) * Mathf.Rad2Deg;
            float wantP = on ? Mathf.Clamp(p1 - GZ_PITCH_TARGET, 0f, GZ_PITCH_MAX) : 0f;
            float sP = (Quaternion.AngleAxis(1f, rH) * f1).y < f1.y ? 1f : -1f;   // sign that pitches the face down
            Quaternion qp0 = Quaternion.AngleAxis(sP * wantP, rH);
            // COUNTER-ROLL (eyes toward level): frontal tilt of head.up vs vertical in the (rH, up) plane, after the pitch
            // dev18b: frontal plane = the SKI's (PoseLogR12 head_tilt_world uses ski forward), not the yawed head's; dev18a measured in the head frame and moved BO11 < 1 deg
            // dev19b root cause: 'ski' = frontBoot.parent, whose forward axis is not the ski direction, so dev18b/19a rolled about the wrong axis; fH125 is the skier forward FullPassLate uses
            Vector3 sF = skierFwdH; sF.y = 0f; sF = sF.sqrMagnitude > 1e-6f ? sF.normalized : fH; Vector3 sR = Vector3.Cross(Vector3.up, sF).normalized;
            Vector3 u2 = qp0 * h1 * Vector3.up; float hs = Mathf.Atan2(Vector3.Dot(u2, sR), u2.y) * Mathf.Rad2Deg, tilt = Mathf.Abs(hs);
            // dev19: bring the tilt down to the lower-middle of Ray's B?11 band (M 22 in 20-45, F 20 in 18-37), at most GZ_ROLL_MAX; never below the target
            Vector3 u1 = h1 * Vector3.up; float tilt0 = Mathf.Abs(Mathf.Atan2(Vector3.Dot(u1, sR), u1.y) * Mathf.Rad2Deg);   // dev20c: frontal tilt before the chin tuck
            // dev20c: the chin tuck on a yawed head leaks into the ski-frame frontal tilt (dev20b G06 gate head 15.28 > 15), so the roll also cancels any tilt the pitch added
            float reduce = on ? Mathf.Clamp(Mathf.Max(tilt - (fpFemale ? GZ_ROLL_TGT_F : GZ_ROLL_TGT_M), tilt - tilt0), 0f, GZ_ROLL_MAX) : 0f;
            Vector3 u2t = Quaternion.AngleAxis(1f, sF) * u2; float hsT = Mathf.Atan2(Vector3.Dot(u2t, sR), u2t.y) * Mathf.Rad2Deg;
            float dirR = Mathf.Abs(hsT) < tilt ? 1f : -1f;   // rotation sign about fH that reduces |tilt|
            float wantR = reduce;   // dev19: the spring runs on the magnitude; the side (dirR) is applied at the end, so a sign flip no longer zeroes it
            if (snapAll) { gzPitch = wantP; gzPitchV = 0f; gzRoll = wantR; gzRollV = 0f; }
            else if (adv)
            {
                float ka = 1f - Mathf.Exp(-driveDt / GZ_PR_TAU);   // dev20: fast exponential filter (tau 0.06 s) instead of the omega-6 spring
                gzPitch += (wantP - gzPitch) * ka; gzRoll += (wantR - gzRoll) * ka; gzPitchV = gzRollV = 0f;
            }
            float pa = Mathf.Clamp(gzPitch * gzW * gzW, 0f, wantP > 0f ? Mathf.Max(wantP, 0f) + 2f : 2f);   // never pitch up; little lag overshoot only
            pa = Mathf.Min(pa, GZ_PITCH_MAX);
            float ra = Mathf.Clamp(gzRoll * gzW, 0f, reduce) * dirR;   // dev19: always in the reducing direction, never past the target (dev18 zeroed it whenever the spring sign lagged dirR)
            if (Mathf.Abs(y) < 1e-4f && pa < 1e-4f && Mathf.Abs(ra) < 1e-4f) return;
            Quaternion q = Quaternion.AngleAxis(ra, sF) * Quaternion.AngleAxis(sP * pa, rH) * qy;
            neck.rotation = Quaternion.Slerp(Quaternion.identity, q, GZ_NECK) * neck.rotation;
            head.rotation = q * head0;   // full correction in world; the head's own share is (1 - GZ_NECK)
            if (on && adv && gzDbgN < 400 && tilt > 20f && (Time.frameCount % 4) == 0)
            {   // dev20 [GazeDbg]: proof the roll/pitch fire (ski-frame tilt before/after, applied roll/pitch, pitch before/after); capped at 400 lines per run
                Vector3 hu = head.up, hfw = head.forward; float tA = Mathf.Abs(Mathf.Atan2(Vector3.Dot(hu, sR), hu.y) * Mathf.Rad2Deg), pA = Mathf.Asin(Mathf.Clamp(hfw.y, -1f, 1f)) * Mathf.Rad2Deg;
                gzDbgN++; Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[GazeDbg] f{0} fem={1} tilt_before={2:0.0} reduce={3:0.0} ra={4:0.0} tilt_after={5:0.0} pitch_before={6:0.0} pa={7:0.0} pitch_after={8:0.0} yaw={9:0.0} w={10:0.00}",
                    Time.frameCount, fpFemale ? 1 : 0, tilt, reduce, ra, tA, p1, pa, pA, y, gzW));
            }
        }
    }
}
