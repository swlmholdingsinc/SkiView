// SkiReplayCamera: Pro Tour-style broadcast replay runtime (Sol, next-wave Deliverable #1, Dec 11 2026).
// Compiled only with SKIVIEW_REPLAY; runtime switch "replay" (PlayerPrefs skiview.replay < env SKIVIEW_REPLAY < ?replay=0|1), default 1 when compiled.
// Records the rendered skier / boat / handle / rope / humanoid bones into a preallocated ring (LateUpdate, order 31000: after the game, the rig
// helpers and the look components, before the Dev-only dumpers at 32000). At a safe window (boat turnaround) it plays the best highlight:
// Time.timeScale = 0 freezes the live sim (Advance(0) runs no fixed steps, so no sim, scoring or RNG state moves), the recorded pose is written over
// the frozen one each LateUpdate, and on end / skip / menu / destroy every transform, the rope, the camera pose / FOV / near plane and timeScale are
// restored to the exact values saved at Begin. Steady state: zero managed allocation (log lines only at bind / begin / end).
// No network, no file I/O, no PlayerPrefs writes.
#if SKIVIEW_REPLAY
using UnityEngine;
using UnityEngine.UIElements;

namespace SkiView.Replay
{
    [DefaultExecutionOrder(31000)]
    public sealed class SkiReplayCamera : MonoBehaviour
    {
        public const int Capacity = 720, RootN = 5, RopeMax = 24, BoneMax = 55;   // 12 s at 60 Hz; roots: skier, boat, body, ski, handle
        public static bool Enabled { get; private set; }

        ReplayRing ring; ReplayDetector det; ReplayDirector dir; ReplayTuning tune;
        SkiViewGame game; Camera cam; LineRenderer rope;
        readonly Transform[] roots = new Transform[RootN];
        readonly Transform[] bones = new Transform[BoneMax]; int boneN;
        Transform hips;
        // restore snapshot (taken at Begin)
        readonly Vector3[] rsRootPos = new Vector3[RootN]; readonly Quaternion[] rsRootRot = new Quaternion[RootN];
        readonly Quaternion[] rsBone = new Quaternion[BoneMax]; Vector3 rsHips;
        readonly Vector3[] rsRope = new Vector3[RopeMax]; int rsRopeN;
        readonly Vector3[] ropeTmp = new Vector3[RopeMax];
        Vector3 rsCamPos; Quaternion rsCamRot; float rsCamFov, rsCamNear, rsTimeScale = 1f;
        // replay camera state
        V3 camPos, camVel, lookPos, lookVel; bool camSnap;
        V3 apex, apexFwd, lip, lipFwd; float outside, takeoffT, landT;
        float lastT = float.NegativeInfinity; int evCursor, bindWait;
        Label badge; string badgeText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Enabled = ReadFlag();
            Debug.Log("[SkiView] replay flag=" + (Enabled ? 1 : 0) + " (compiled SKIVIEW_REPLAY; PlayerPrefs skiview.replay < env SKIVIEW_REPLAY < ?replay=)");
            if (!Enabled) return;
            var go = new GameObject("SkiReplay");
            DontDestroyOnLoad(go);
            go.AddComponent<SkiReplayCamera>();
        }

        static bool ReadFlag()
        {
            bool v = true;
            if (PlayerPrefs.HasKey("skiview.replay")) v = PlayerPrefs.GetInt("skiview.replay", 1) != 0;
            string ev = System.Environment.GetEnvironmentVariable("SKIVIEW_REPLAY");
            if (!string.IsNullOrEmpty(ev)) v = !(ev == "0" || ev == "off" || ev == "false");
            if (SkiViewArgs.Has("replay")) { string a = SkiViewArgs.Get("replay"); v = !(a == "0" || a == "off" || a == "false"); }
            return v;
        }

        void Awake()
        {
            tune = ReplayTuning.Default;
            ring = new ReplayRing(Capacity, RootN, BoneMax, RopeMax);
            det = new ReplayDetector(tune); dir = new ReplayDirector(tune);
            badgeText = "REPLAY \u2022 " + tune.SlowClamped.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + "\u00D7   \u00B7   tap or press any key to skip";
        }

        void Bind()
        {
            if (++bindWait < 30) return;
            bindWait = 0;
            game = FindFirstObjectByType<SkiViewGame>();
            if (game == null || game.ReplayCam == null) { game = null; return; }
            cam = game.ReplayCam; rope = game.ReplayRope;
            roots[0] = game.ReplaySkier; roots[1] = game.ReplayBoat; roots[2] = game.ReplaySkierBody; roots[3] = game.ReplaySki; roots[4] = game.ReplayHandle;
            boneN = 0; hips = null;
            Animator an = game.ReplayAnimator;
            if (an != null && an.isHuman)
                for (int b = 0; b < (int)HumanBodyBones.LastBone && boneN < BoneMax; b++)
                {
                    Transform t = an.GetBoneTransform((HumanBodyBones)b);
                    if (t != null) bones[boneN++] = t;
                }
            if (an != null && an.isHuman) hips = an.GetBoneTransform(HumanBodyBones.Hips);
            ring.Clear(); det.Reset(); lastT = float.NegativeInfinity; evCursor = SkiViewEvents.Head;
            BindBadge();
            Debug.Log("[SkiView] replay bound: bones=" + boneN + " roots=" + RootN + " rope=" + (rope != null ? rope.positionCount : 0) + " cap=" + Capacity + " (" + (ring.Bytes / 1024) + " KB preallocated)");
        }

        void BindBadge()
        {
            badge = null;
            var ui = SkiView.UI.SkiViewUI.Instance;
            UIDocument doc = ui != null ? ui.GetComponent<UIDocument>() : null;
            if (doc == null || doc.rootVisualElement == null) return;
            badge = new Label(badgeText) { name = "sv-replay-badge", pickingMode = PickingMode.Ignore };
            var s = badge.style;
            s.position = Position.Absolute; s.top = 18; s.left = 0; s.right = 0; s.unityTextAlign = TextAnchor.MiddleCenter;
            s.fontSize = 18; s.color = new Color(1f, 1f, 1f, 0.92f); s.unityFontStyleAndWeight = FontStyle.Bold; s.display = DisplayStyle.None;
            doc.rootVisualElement.Add(badge);
        }

        void LateUpdate()
        {
            if (game == null) { if (dir.Playing) EndReplay(true, "lost"); Bind(); return; }
            bool menu = SkiView.UI.SkiViewUI.Instance != null && SkiView.UI.SkiViewUI.Instance.MenuOpen;
            if (!dir.Playing)
            {
                Record();
                if (Input.GetKeyDown(KeyCode.I) && !menu && ring.Count > 0) det.Instant(ring.NewestT);
            }
            bool safe = game.ReplaySafeWindow && Time.timeScale == 1f || dir.Playing;
            bool input = Input.anyKeyDown || TouchBegan();
            ReplayAction act = dir.Tick(Time.unscaledDeltaTime, input, safe, menu, SkiViewGame.ReplayReducedMotion, det, ring.OldestT, ring.NewestT);
            switch (act)
            {
                case ReplayAction.Begin: BeginReplay(); break;
                case ReplayAction.Play: Present(dir.Clock); break;
                case ReplayAction.EndDone: EndReplay(true, "done"); break;
                case ReplayAction.EndSkip: EndReplay(true, "skip"); break;
                case ReplayAction.EndMenu: EndReplay(false, "menu"); break;   // the pause menu owns timeScale now (it restores 1 on close)
            }
        }

        static bool TouchBegan()
        {
            for (int i = 0; i < Input.touchCount; i++) if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
            return false;
        }

        void Record()
        {
            float t = game.ReplaySimTime;
            if (t < lastT - 0.5f) { ring.Clear(); det.Reset(); lastT = float.NegativeInfinity; }   // run reset: sim time went back
            if (t < lastT + 1f / tune.SampleHz - 1e-4f) return;
            int s = ring.Begin(t);
            if (s < 0) return;
            lastT = t;
            int o3 = s * RootN * 3, o4 = s * RootN * 4;
            for (int i = 0; i < RootN; i++)
            {
                Transform r = roots[i];
                Vector3 p = r != null ? r.position : Vector3.zero; Quaternion q = r != null ? r.rotation : Quaternion.identity;
                ring.RootPos[o3 + i * 3] = p.x; ring.RootPos[o3 + i * 3 + 1] = p.y; ring.RootPos[o3 + i * 3 + 2] = p.z;
                ring.RootRot[o4 + i * 4] = q.x; ring.RootRot[o4 + i * 4 + 1] = q.y; ring.RootRot[o4 + i * 4 + 2] = q.z; ring.RootRot[o4 + i * 4 + 3] = q.w;
            }
            int b4 = s * BoneMax * 4;
            for (int i = 0; i < boneN; i++)
            {
                Quaternion q = bones[i].localRotation;
                ring.BoneRot[b4 + i * 4] = q.x; ring.BoneRot[b4 + i * 4 + 1] = q.y; ring.BoneRot[b4 + i * 4 + 2] = q.z; ring.BoneRot[b4 + i * 4 + 3] = q.w;
            }
            int rn = rope != null ? Mathf.Min(rope.positionCount, RopeMax) : 0;
            if (rn > 0) rope.GetPositions(ropeTmp);   // fills min(count, RopeMax); no allocation
            int r3 = s * RopeMax * 3;
            for (int i = 0; i < rn; i++) { ring.Rope[r3 + i * 3] = ropeTmp[i].x; ring.Rope[r3 + i * 3 + 1] = ropeTmp[i].y; ring.Rope[r3 + i * 3 + 2] = ropeTmp[i].z; }
            ring.RopeN[s] = (byte)rn;
            Vector3 sk = roots[0] != null ? roots[0].position : Vector3.zero;
            ring.Meta[s] = new ReplayMeta { Lean01 = game.ReplayLean01, Spray01 = game.ReplaySpray01, Speed = game.ReplaySpeed, JumpH = sk.y, Buoy = (sbyte)game.ReplayNextBuoy, Mode = game.ReplayModeKind, Rope = (byte)game.ReplayRopeIndex };
            det.OnSample(t, ring.Meta[s].Lean01, ring.Meta[s].Spray01, sk.y);
            while (SkiViewEvents.TryRead(ref evCursor, out SkiViewEvent e))
            {
                if (e.Kind == SkiViewEventKind.BallPass) det.OnBuoy(e.T, e.Index, e.Rope);
                else if (e.Src != SkiViewEventSrc.Jump) continue;
                else if (e.Kind == SkiViewEventKind.Takeoff) det.OnTakeoff(e.T, sk.y);
                else if (e.Kind == SkiViewEventKind.Land) det.OnLand(e.T);
                else if (e.Kind == SkiViewEventKind.Abort) det.OnAbort();
            }
        }

        V3 RootAt(int slot, int root) { int o = slot * RootN * 3 + root * 3; return new V3(ring.RootPos[o], ring.RootPos[o + 1], ring.RootPos[o + 2]); }
        V3 RootLerp(float t, int root) { ring.Span(t, out int a, out int b, out float u); return V3.Lerp(RootAt(a, root), RootAt(b, root), u); }
        V3 BoatFwdAt(float t)
        {
            ring.Span(t, out int a, out _, out _);
            int o = a * RootN * 4 + 1 * 4; Quaternion q = new Quaternion(ring.RootRot[o], ring.RootRot[o + 1], ring.RootRot[o + 2], ring.RootRot[o + 3]);
            Vector3 f = q * Vector3.forward; return new V3(f.x, f.y, f.z);
        }

        void BeginReplay()
        {
            rsTimeScale = Time.timeScale; Time.timeScale = 0f;
            for (int i = 0; i < RootN; i++) if (roots[i] != null) { rsRootPos[i] = roots[i].position; rsRootRot[i] = roots[i].rotation; }
            for (int i = 0; i < boneN; i++) rsBone[i] = bones[i].localRotation;
            if (hips != null) rsHips = hips.localPosition;
            rsRopeN = rope != null ? Mathf.Min(rope.positionCount, RopeMax) : 0;
            if (rsRopeN > 0) rope.GetPositions(rsRope);
            rsCamPos = cam.transform.position; rsCamRot = cam.transform.rotation; rsCamFov = cam.fieldOfView; rsCamNear = cam.nearClipPlane;
            ReplayClip c = dir.Clip;
            // preset anchors from the recording itself
            apex = RootLerp(c.Focus, 0); apexFwd = BoatFwdAt(c.Focus);
            V3 bAt = RootLerp(c.Focus, 1), rgt = V3.Right(V3.Flat(apexFwd, new V3(0f, 0f, 1f))), off = apex - bAt;
            outside = off.x * rgt.x + off.z * rgt.z >= 0f ? 1f : -1f;   // the skier's side of the boat = outside of the turn
            takeoffT = c.Kind == ReplayKind.Jump ? c.T0 + tune.PreRoll : c.Focus; landT = c.Kind == ReplayKind.Jump ? c.T1 - tune.PostRoll : c.Focus;
            lip = RootLerp(takeoffT, 0); lipFwd = V3.Flat(RootLerp(takeoffT + 0.1f, 0) - RootLerp(takeoffT - 0.1f, 0), apexFwd);
            camSnap = true;
            if (badge != null) badge.style.display = DisplayStyle.Flex;
            Debug.Log("[SkiView] replay begin kind=" + c.Kind + " index=" + c.Index + " preset=" + dir.Preset + " slow=" + tune.SlowClamped.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                      + " clip=" + c.T0.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ".." + c.T1.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                      + " score=" + c.Score.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " reducedMotion=" + (SkiViewGame.ReplayReducedMotion ? 1 : 0));
            Present(dir.Clock);
        }

        void Present(float t)
        {
            if (!ring.Span(t, out int a, out int b, out float u)) return;
            for (int i = 0; i < RootN; i++)
            {
                Transform r = roots[i]; if (r == null) continue;
                int pa = a * RootN * 3 + i * 3, pb = b * RootN * 3 + i * 3, qa = a * RootN * 4 + i * 4, qb = b * RootN * 4 + i * 4;
                Vector3 p = Vector3.LerpUnclamped(new Vector3(ring.RootPos[pa], ring.RootPos[pa + 1], ring.RootPos[pa + 2]), new Vector3(ring.RootPos[pb], ring.RootPos[pb + 1], ring.RootPos[pb + 2]), u);
                Quaternion q = Quaternion.Slerp(new Quaternion(ring.RootRot[qa], ring.RootRot[qa + 1], ring.RootRot[qa + 2], ring.RootRot[qa + 3]), new Quaternion(ring.RootRot[qb], ring.RootRot[qb + 1], ring.RootRot[qb + 2], ring.RootRot[qb + 3]), u);
                r.SetPositionAndRotation(p, q);
            }
            for (int i = 0; i < boneN; i++)
            {
                int qa = a * BoneMax * 4 + i * 4, qb = b * BoneMax * 4 + i * 4;
                bones[i].localRotation = Quaternion.Slerp(new Quaternion(ring.BoneRot[qa], ring.BoneRot[qa + 1], ring.BoneRot[qa + 2], ring.BoneRot[qa + 3]), new Quaternion(ring.BoneRot[qb], ring.BoneRot[qb + 1], ring.BoneRot[qb + 2], ring.BoneRot[qb + 3]), u);
            }
            int rn = Mathf.Min(ring.RopeN[a], ring.RopeN[b]);
            if (rope != null && rn > 0 && rn == rope.positionCount)
            {
                for (int i = 0; i < rn; i++)
                {
                    int ia = a * RopeMax * 3 + i * 3, ib = b * RopeMax * 3 + i * 3;
                    ropeTmp[i] = Vector3.LerpUnclamped(new Vector3(ring.Rope[ia], ring.Rope[ia + 1], ring.Rope[ia + 2]), new Vector3(ring.Rope[ib], ring.Rope[ib + 1], ring.Rope[ib + 2]), u);
                }
                rope.SetPositions(ropeTmp);
            }
            Shoot(t);
        }

        void Shoot(float t)
        {
            bool rm = SkiViewGame.ReplayReducedMotion;
            V3 sk = RootLerp(t, 0);
            float wy = SkiViewGame.ReplayWaterY(new Vector3(sk.x, 0f, sk.z));
            CamPose want;
            switch (dir.Preset)
            {
                case ReplayPreset.BuoySide: want = ReplayCams.BuoySide(apex, apexFwd, outside, sk, t, dir.Clip.Focus, wy, tune.WaterClear); break;
                case ReplayPreset.JumpLaunchOrbit: want = ReplayCams.JumpLaunchOrbit(lip, lipFwd, outside, sk, t, takeoffT, landT, rm, wy, tune.WaterClear); break;
                default: want = ReplayCams.BoatPylon(RootLerp(t, 1), BoatFwdAt(t), sk, wy, tune.WaterClear); break;
            }
            float dt = Time.unscaledDeltaTime;
            if (camSnap)
            {
                camPos = want.Pos; camVel = default; lookVel = default; camSnap = false;
                // whip pan: the buoy-side lens opens on the apex and snaps onto the skier; reduced motion opens on the skier
                lookPos = dir.Preset == ReplayPreset.BuoySide && !rm ? apex + ReplayCams.Up * 0.9f : want.Look;
            }
            else
            {
                ReplayCams.CritDamp(ref camPos, ref camVel, want.Pos, ReplayCams.PosOmega(rm), dt);
                ReplayCams.CritDamp(ref lookPos, ref lookVel, want.Look, ReplayCams.LookOmega(dir.Preset, rm), dt);
            }
            camPos = ReplayCams.AboveWater(camPos, wy, tune.WaterClear);   // the damped position never dips under the surface
            Vector3 p = new Vector3(camPos.x, camPos.y, camPos.z), l = new Vector3(lookPos.x, lookPos.y, lookPos.z) - p;
            cam.transform.SetPositionAndRotation(p, l.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(l, Vector3.up) : cam.transform.rotation);
            cam.fieldOfView = want.Fov; cam.nearClipPlane = 0.1f;
        }

        void EndReplay(bool restoreTimeScale, string why)
        {
            dir.Abort();
            if (game != null)
            {
                for (int i = 0; i < RootN; i++) if (roots[i] != null) roots[i].SetPositionAndRotation(rsRootPos[i], rsRootRot[i]);
                for (int i = 0; i < boneN; i++) if (bones[i] != null) bones[i].localRotation = rsBone[i];
                if (hips != null) hips.localPosition = rsHips;
                if (rope != null && rsRopeN > 0 && rope.positionCount == rsRopeN) rope.SetPositions(rsRope);
                if (cam != null) { cam.transform.SetPositionAndRotation(rsCamPos, rsCamRot); cam.fieldOfView = rsCamFov; cam.nearClipPlane = rsCamNear; }
            }
            if (restoreTimeScale && Time.timeScale == 0f) Time.timeScale = rsTimeScale > 0f ? rsTimeScale : 1f;
            if (badge != null) badge.style.display = DisplayStyle.None;
            Debug.Log("[SkiView] replay end reason=" + why + " restored timeScale=" + Time.timeScale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " played=" + dir.Played);
        }

        void OnDisable() { if (dir != null && dir.Playing) EndReplay(true, "disable"); }
    }
}
#endif
