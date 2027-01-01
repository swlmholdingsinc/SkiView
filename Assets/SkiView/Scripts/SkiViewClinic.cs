using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>b10.18 Clinic: CLV2 + tip bank, unlock ladder, lessons 1–7 playable (T16b). Shell over slalom Pass / DeepStart.</summary>
    public static class SkiViewClinic
    {
        public const string PrefPrefix = "sv.clinic.";
        public static readonly string[] Ladder = { "stance", "wide_pull", "gate_first_ball", "preturn", "wake_crossing", "rope_progression" };
        public const float SoftWidthTargetM = 8f; // T16b [DA] until tuning

        [Serializable] public class PendText { public string text; public string status; }
        [Serializable] public class Setup { public string lake; public int ropeIndex; public string ropeLabel; public int boatSpeedMph; }
        [Serializable] public class Criteria { public bool noFall; public float minFractionHandleLow; public float minBuoys; public bool gatesMade; public bool deepWaterStartSuccess; public int maxSlackEvents; public PendText description; }
        [Serializable] public class FocusCue { public string id; public PendText text; }
        [Serializable] public class Feedback { public string cue; public string when; public PendText text; }
        [Serializable] public class Lesson
        {
            public string id; public int order; public bool optional;
            public PendText title, goal; public Setup setup; public Criteria pass_criteria;
            public FocusCue[] focus_cues; public Feedback[] feedback; public string status;
        }
        [Serializable] public class PlanStep { public PendText title, prompt; }
        [Serializable] public class File { public string status; public PlanStep plan_step; public Lesson[] lessons; }

        [Serializable] public class TipLesson { public string id; public string status; public PendText plan_tip, success_note, fail_note; }
        [Serializable] public class TipFile { public string status; public TipLesson[] lessons; }

        static File _data; static TipFile _tips;
        public static File Data { get { Ensure(); return _data; } }
        public static string ActiveLessonId, ActiveCueId;
        public static bool Active, ResultsOpen, LastFell, LastGates, LastComplete;
        public static float LastBuoys, LastHandleLow = -1f;
        public static string WantLake;
        public static bool SkipLakeLoad; // capture / editor smoke: stay on current lake

        // ------------------------------------------------------------------------------------------------------------------
        // W3-02 (Ray): run telemetry for the five Clinic readout rows. PASSIVE: reads SkierSim / rig state, never writes it.
        // Value-type statics only; the hooks (SkiViewGame.cs) run once per fixed step / render frame with no allocation. Strings
        // are built only in DataReadout (panel open). A row with no valid sample reads Dash, never NaN / Infinity / a stale value.
        // ------------------------------------------------------------------------------------------------------------------
        public const string Dash = "\u2014";
        /// <summary>Handle counts as LOW while handle centre minus hip centre (world up, m) is at or below this. Ray full-pass targets HANDLE-BALL ceiling (-0.10..+0.12 m); same quantity as PoseLogR12 handle_h_vs_hip_m. [CALIBRATE]</summary>
        public const float HandleLowMaxM = 0.12f;
        public const float HandleMinValidS = 1.0f;     // fewer valid seconds than this = no fraction
        public const int HandleStaleSteps = 6;         // a rendered handle sample older than this many fixed steps is ignored
        public const float WidthMinPeakM = 3.0f;       // a swing counts as a wide swing only if |x| peaks at or above this (ignores centre jitter)
        public const float GateLeadIdealS = 0.885f;    // pro turn-in lead before the entry gate: footage 0.80-0.97 s (Ray SPEC-02-PRO-GATE-AND-TURNAROUND, overlay-211), band centre
        public const float GateLeadMaxS = 6.0f;        // an earlier cut than this is not the gate turn-in
        public const float GateCutMinX = 3.0f;         // m, the turn-in cut is judged only once the skier is this wide
        public const float GateCutMinLean = 0.5f;      // |lean| for the inbound cut / the outbound pull that cancels it (SkierSim lean is -1..1)

        /// <summary>Slalom lesson running (jump / trick / DWS lessons are not sampled).</summary>
        public static bool Track => Active && !_isDws;
        /// <summary>Deep-water-start lesson running and its results not open yet.</summary>
        public static bool TrackDws => Active && _isDws && !ResultsOpen;

        // Last finished pass (what DataReadout shows). Not recorded = LastHandleLow < 0, LastWidthN == 0, LastSlack < 0, NaN, LastStanceS < 0.
        public static float LastWidthM = float.NaN, LastGateTurnS = float.NaN, LastBallTurnS = float.NaN, LastStanceS = -1f;
        public static int LastWidthN, LastBallTurnN, LastSlack = -1;

        static bool _isDws, _pArmed, _pScored, _gateDone, _cutSeen, _hHave;
        static int _prevRb, _swSign, _swN, _tvN, _hStamp;
        static float _tPass, _cutT, _gateOffS, _hDy, _hvT, _hLowT, _swCur, _swSum, _tvSum, _swPeakT, _swBallT;
        static float _dwsLastT, _dwsUpT;

        static void ClearLast()
        {
            LastHandleLow = -1f; LastWidthM = float.NaN; LastWidthN = 0; LastSlack = -1;
            LastGateTurnS = float.NaN; LastBallTurnS = float.NaN; LastBallTurnN = 0; LastStanceS = -1f;
        }

        static void ClearPass()
        {
            _pArmed = false; _pScored = false; _gateDone = false; _cutSeen = false; _hHave = false;
            _prevRb = 0; _swSign = 0; _swN = 0; _tvN = 0; _hStamp = int.MinValue;
            _tPass = 0f; _cutT = 0f; _gateOffS = float.NaN; _hDy = 0f; _hvT = 0f; _hLowT = 0f; _swCur = 0f; _swSum = 0f; _tvSum = 0f;
            _swPeakT = 0f; _swBallT = float.NaN;
        }

        static void ResetTelemetry(string lessonId)
        {
            _isDws = lessonId == "deep_water_start";
            ClearLast(); ClearPass();
            _dwsLastT = 0f; _dwsUpT = -1f;
        }

        /// <summary>SkiViewGame.FixedStep, right after sim.BeginPass(). Arms the per-pass samplers.</summary>
        public static void BeginPassSamples() { ClearPass(); _pArmed = true; }

        /// <summary>SkiViewGame.ApplyVisuals, right after handle.position is written (render frame; passive read of rig bones).</summary>
        public static void NoteHandle(SkierRig rig, Vector3 handlePos)
        {
            if (!_pArmed || rig == null || rig.animator == null) return;
            var an = rig.animator;
            Transform lu = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg), ru = an.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            float hipY;
            if (lu != null && ru != null) hipY = (lu.position.y + ru.position.y) * 0.5f;
            else { Transform h = an.GetBoneTransform(HumanBodyBones.Hips); if (h == null) return; hipY = h.position.y; }
            _hDy = handlePos.y - hipY; _hStamp = SkiViewEvents.StepIndex; _hHave = true;
        }

        static int Sgn(float v) { return v > 0f ? 1 : (v < 0f ? -1 : 0); }

        // A swing = one run of one sign of x. Width = its peak |x|. Turn timing = peak time minus the time its ball was credited (+ = apex after the ball line).
        // full = the swing ran to its end (a swing cut short by a fall has no real apex, so it counts for width only).
        static void CloseSwing(bool full)
        {
            if (_swSign != 0 && _swCur >= WidthMinPeakM)
            {
                _swSum += _swCur; _swN++;
                if (full && !float.IsNaN(_swBallT)) { _tvSum += _swPeakT - _swBallT; _tvN++; }
            }
            _swCur = 0f; _swBallT = float.NaN;
        }

        /// <summary>SkiViewGame.FixedStep, once per fixed step in a slalom pass, right after sim.CheckCourse. Read-only on sim.</summary>
        public static void SamplePass(SkierSim sim, float dt)
        {
            if (!_pArmed || sim == null) return;
            _tPass += dt;

            // gate turn-in: onset of the LAST inbound cut (lean opposes theta, SkierSim cuttingIn test) while wide on the run-in, judged when the
            // entry gate is judged (made or missed). Lean back outbound while still wide (the pull-out) cancels an earlier cut.
            if (!_gateDone)
            {
                if (Mathf.Abs(sim.theta) > 0.22f && Mathf.Abs(sim.lean) >= GateCutMinLean)
                {
                    int ls = Sgn(sim.lean), ts = Sgn(sim.theta);
                    if (ls != ts) { if (!_cutSeen && sim.z > SkierSim.GATE_Z && sim.z < 1000f && Mathf.Abs(sim.x) > GateCutMinX) { _cutSeen = true; _cutT = _tPass; } }
                    else _cutSeen = false;
                }
                if (sim.gatesCleared || sim.entryMissed)
                {
                    _gateDone = true;
                    if (_cutSeen) { float lead = _tPass - _cutT; if (lead <= GateLeadMaxS) _gateOffS = GateLeadIdealS - lead; }   // + = late, - = early
                }
            }
            if (!sim.gatesCleared || sim.entryMissed) return;
            _pScored = true;

            // handle low fraction: seconds with the handle at or below hip + HandleLowMaxM, over seconds with a fresh rig sample
            if (_hHave && SkiViewEvents.StepIndex - _hStamp <= HandleStaleSteps) { _hvT += dt; if (_hDy <= HandleLowMaxM) _hLowT += dt; }

            // width + turn timing: per swing (see CloseSwing)
            int sg = Sgn(sim.x);
            if (sg != 0)
            {
                if (sg != _swSign) { CloseSwing(true); _swSign = sg; }
                float ax = Mathf.Abs(sim.x); if (ax > _swCur) { _swCur = ax; _swPeakT = _tPass; }
            }
            if (sim.roundedBalls > _prevRb) { _prevRb = sim.roundedBalls; if (float.IsNaN(_swBallT)) _swBallT = _tPass; }
        }

        /// <summary>SkiViewGame DeepStart step (after actionT += dt): the stance is "up" once the in-water depth is at or below 0.05.</summary>
        public static void NoteDws(float actionT, float depth01)
        {
            _dwsLastT = actionT;
            if (_dwsUpT < 0f && depth01 <= 0.05f) _dwsUpT = actionT;
        }

        static void FinalizePass(SkiViewGame game, bool fell)
        {
            ClearLast();   // every row is rewritten by this pass or reads Dash; nothing carries over from the previous pass
            if (!_pArmed) return;
            _pArmed = false;
            CloseSwing(!fell);
            LastGateTurnS = _gateOffS;
            if (!_pScored) return;   // gate missed / never scored: the other rows stay not recorded
            LastHandleLow = _hvT >= HandleMinValidS ? Mathf.Clamp01(_hLowT / _hvT) : -1f;
            if (_swN > 0) { LastWidthM = _swSum / _swN; LastWidthN = _swN; }
            if (_tvN > 0) { LastBallTurnS = _tvSum / _tvN; LastBallTurnN = _tvN; }
            var sim = game != null ? game.sim : null;
            if (sim != null)
            {
                int legacy = fell && sim.message != null && sim.message.StartsWith("Caught an edge (slack line)", StringComparison.Ordinal) ? 1 : 0;
                LastSlack = sim.w2Episodes + legacy;   // w2Episodes stays 0 unless SKIVIEW_W2_SLACK is on
            }
        }

        static string FmtOffset(float s)
        {
            if (float.IsNaN(s) || float.IsInfinity(s)) return Dash;
            string tag = s > 0.05f ? " (late)" : (s < -0.05f ? " (early)" : " (on time)");
            return $"{s:+0.00;-0.00;0.00} s{tag}";
        }

        public static void Ensure()
        {
            if (_data != null) return;
            var ta = Resources.Load<TextAsset>("Clinic/clinic_lessons_v2");
            if (ta == null) { Debug.LogError("[SkiView] Clinic CLV2 missing"); _data = new File { lessons = Array.Empty<Lesson>() }; }
            else { _data = JsonUtility.FromJson<File>(ta.text); if (_data.lessons == null) _data.lessons = Array.Empty<Lesson>(); }
            var tb = Resources.Load<TextAsset>("Clinic/clinic_tips_v1");
            if (tb != null) { _tips = JsonUtility.FromJson<TipFile>(tb.text); if (_tips.lessons == null) _tips.lessons = Array.Empty<TipLesson>(); }
            else _tips = new TipFile { lessons = Array.Empty<TipLesson>() };
            Debug.Log($"[SkiView] Clinic CLV2 lessons={_data.lessons.Length} tips={_tips.lessons.Length}");
        }

        public static string ModeName() => SkiViewBranding.ClinicModeName;
        public static Lesson Get(string id) { Ensure(); foreach (var L in _data.lessons) if (L.id == id) return L; return null; }
        public static TipLesson GetTip(string id) { Ensure(); foreach (var t in _tips.lessons) if (t.id == id) return t; return null; }
        public static string PlanTip(string id) { var t = GetTip(id); return t?.plan_tip?.text; }

        public static bool IsComplete(string id) => PlayerPrefs.GetInt(PrefPrefix + id + ".done", 0) == 1;
        public static float BestBuoys(string id) => PlayerPrefs.GetFloat(PrefPrefix + id + ".bestBuoys", 0f);
        public static int RopeProgMax() => Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "rope_progression.maxUnlockedIndex", 1), 1, 8);

        public static void MarkComplete(string id, float buoys)
        {
            PlayerPrefs.SetInt(PrefPrefix + id + ".done", 1);
            if (buoys > BestBuoys(id)) PlayerPrefs.SetFloat(PrefPrefix + id + ".bestBuoys", buoys);
            PlayerPrefs.Save();
        }

        public static bool IsUnlocked(string id)
        {
            Ensure();
            if (Get(id) == null) return false;
#if SKIVIEW_W3_CLINICS_COACH
            if (SkiViewClinicJT.Owns(id)) return SkiViewClinicJT.IsUnlocked(id);   // W3-13 own ladders
#endif
            if (id == "stance" || id == "deep_water_start") return true; // optional parallel never gates
            int idx = Array.IndexOf(Ladder, id);
            if (idx <= 0) return id == "stance";
            return IsComplete(Ladder[idx - 1]);
        }

        public static bool IsPlayable(string id) => IsUnlocked(id); // b10.18: all unlocked lessons playable

        public static int RemapMph(int clv2Mph) => clv2Mph <= 28 ? 34 : (clv2Mph >= 36 ? 36 : 34);

        public static void BeginLesson(SkiViewGame game, string lessonId, string cueId)
        {
            Ensure();
            var L = Get(lessonId);
#if SKIVIEW_W3_CLINICS_COACH
            if (SkiViewClinicJT.BeginOrClear(game, lessonId, cueId)) return;   // W3-13 jump / trick lessons
#endif
            if (L == null || game == null) return;
            Active = true; ResultsOpen = false; ActiveLessonId = lessonId; ActiveCueId = cueId;
            LastFell = false; LastBuoys = 0f; LastHandleLow = -1f; LastGates = false; LastComplete = false;
            ResetTelemetry(lessonId);
            if (game.jumpMode) game.ToggleJumpMode();
            if (game.trickMode) game.ToggleTrickMode();
            int mph = RemapMph(L.setup != null ? L.setup.boatSpeedMph : 34);
            int rope = L.setup != null ? Mathf.Clamp(L.setup.ropeIndex, 0, SkierSim.ROPE_M.Length - 1) : 0;
            if (lessonId == "rope_progression")
            {
                rope = RopeProgMax(); // persist unlock; first = 1 (22 OFF)
                mph = 36;
            }
            SkiViewGame.SaveSetup(SkiViewGame.SetupSki, SkiViewGame.SetupBinding, rope, mph);
            game.ApplySetup();
            WantLake = L.setup != null ? L.setup.lake : "saltwhite";
            if (!SkipLakeLoad && !string.IsNullOrEmpty(WantLake) && game.lakeId != WantLake)
            {
                PlayerPrefs.SetString(PrefPrefix + "pending.lesson", lessonId);
                PlayerPrefs.SetString(PrefPrefix + "pending.cue", cueId);
                PlayerPrefs.Save();
                string key = SkiViewBoot.SceneKey(WantLake);
                Debug.Log($"[SkiView] Clinic load lake={WantLake} key={key}");
                if (!SkiViewBoot.Load(key))
                    Debug.LogWarning($"[SkiView] Clinic lake load busy — stay on {game.lakeId}");
                else return; // resume after load via TryResumePending
            }
            StartOnLake(game, L, cueId, rope, mph);
        }

        static void StartOnLake(SkiViewGame game, Lesson L, string cueId, int rope, int mph)
        {
            string cueTxt = "";
            if (L.focus_cues != null)
                foreach (var c in L.focus_cues) if (c.id == cueId && c.text != null) { cueTxt = c.text.text; break; }
            game.banner = $"{ModeName().ToUpperInvariant()} · {L.title?.text ?? L.id} · {SkierSim.ROPE_LABEL[rope]} · {mph} MPH";
            if (mph == 34 && L.setup != null && L.setup.boatSpeedMph == 28) game.banner += " · (28→34)";
            if (!string.IsNullOrEmpty(WantLake) && game.lakeId != WantLake) game.banner += " · want " + WantLake;
            game.bannerT = 3.5f;
            SkiAudio.Instance?.ClinicLessonStart();
            if (!string.IsNullOrEmpty(cueTxt)) { game.SetCoach(cueTxt, 6f); SkiAudio.Instance?.ClinicTip(); }
            if (L.id == "deep_water_start") game.BeginClinicDeepStart();
            Debug.Log($"[SkiView] Clinic begin lesson={L.id} cue={cueId} mph={mph} rope={rope} lake={game.lakeId}");
        }

        public static void TryResumePending(SkiViewGame game)
        {
            if (game == null) return;
            string lid = PlayerPrefs.GetString(PrefPrefix + "pending.lesson", "");
            string cue = PlayerPrefs.GetString(PrefPrefix + "pending.cue", "");
            if (string.IsNullOrEmpty(lid)) return;
            PlayerPrefs.DeleteKey(PrefPrefix + "pending.lesson");
            PlayerPrefs.DeleteKey(PrefPrefix + "pending.cue");
            PlayerPrefs.Save();
            Ensure();
            var L = Get(lid);
            if (L == null) return;
            Active = true; ActiveLessonId = lid; ActiveCueId = cue; ResultsOpen = false;
            ResetTelemetry(lid);
            int mph = RemapMph(L.setup != null ? L.setup.boatSpeedMph : 34);
            int rope = lid == "rope_progression" ? RopeProgMax() : (L.setup != null ? L.setup.ropeIndex : 0);
            if (lid == "rope_progression") mph = 36;
            SkiViewGame.SaveSetup(SkiViewGame.SetupSki, SkiViewGame.SetupBinding, rope, mph);
            game.ApplySetup();
            WantLake = L.setup != null ? L.setup.lake : "";
            StartOnLake(game, L, cue, rope, mph);
        }

        public static void NotifyDeepStartOutcome(SkiViewGame game, bool success)
        {
            if (!Active || ActiveLessonId != "deep_water_start" || ResultsOpen) return;
            LastFell = !success; LastBuoys = 0f; LastGates = false;
            LastComplete = success;
            LastStanceS = _dwsUpT >= 0f ? Mathf.Max(0f, _dwsLastT - _dwsUpT) : -1f;   // W3-02: s upright (depth <= 0.05) before the outcome
            if (success) MarkComplete("deep_water_start", 0f);
            if (success) SkiAudio.Instance?.ClinicPass(); else SkiAudio.Instance?.ClinicFail();
            ResultsOpen = true;
            Debug.Log($"[SkiView] Clinic DWS success={success}");
        }

        public static void EndPass(SkiViewGame game, bool fell, float buoys, bool gatesCleared = false)
        {
            if (!Active) return;
            if (ActiveLessonId == "deep_water_start") return; // handled by NotifyDeepStartOutcome
#if SKIVIEW_W3_CLINICS_COACH
            if (SkiViewClinicJT.Owns(ActiveLessonId)) return;   // W3-13: results come from SkiViewClinicJT
#endif
            LastFell = fell; LastBuoys = buoys;
            LastGates = gatesCleared && (game == null || game.sim == null || !game.sim.entryMissed);
            FinalizePass(game, fell);   // W3-02
            bool ok = EvaluateComplete(ActiveLessonId, fell, buoys, LastGates, game);
            LastComplete = ok;
            if (ok)
            {
                MarkComplete(ActiveLessonId, buoys);
                if (ActiveLessonId == "rope_progression" && buoys >= 5.99f)
                {
                    int cur = game != null && game.sim != null ? game.sim.ropeIndex : RopeProgMax();
                    int next = Mathf.Min(cur + 1, 8);
                    if (next > RopeProgMax()) { PlayerPrefs.SetInt(PrefPrefix + "rope_progression.maxUnlockedIndex", next); PlayerPrefs.Save(); }
                }
                SkiAudio.Instance?.ClinicPass();
            }
            else SkiAudio.Instance?.ClinicFail();
            ResultsOpen = true;
            Debug.Log($"[SkiView] Clinic end lesson={ActiveLessonId} fell={fell} buoys={buoys:0.#} gates={LastGates} complete={ok}");
        }

        /// <summary>T16b [DA] hard criteria by lesson id. Soft/unrecorded never fails.</summary>
        public static bool EvaluateComplete(string id, bool fell, float buoys, bool gates, SkiViewGame game)
        {
            if (fell) return false;
            switch (id)
            {
                case "stance": return true; // noFall hard (already !fell)
                case "wide_pull": return buoys >= 4f;
                case "gate_first_ball": return gates && buoys >= 1f;
                case "preturn": return buoys >= 5f; // turn timing soft/unrecorded
                case "wake_crossing": return true; // noFall; slack soft/unrecorded
                case "rope_progression": return buoys >= 5.99f; // full 6
                case "deep_water_start": return false; // via NotifyDeepStartOutcome
                default: return !fell;
            }
        }

        public static string DataReadout(SkiViewGame game)
        {
            string hl = LastHandleLow < 0f ? Dash : $"{LastHandleLow * 100f:0}%";
#if SKIVIEW_W3_CLINICS_COACH
            if (SkiViewClinicJT.Owns(ActiveLessonId)) return SkiViewClinicJT.Readout();   // W3-13
#endif
            string lake = game != null ? game.lakeName : "?";
            string want = !string.IsNullOrEmpty(WantLake) ? WantLake : "—";
            string width = LastWidthN > 0 && !float.IsNaN(LastWidthM) ? $"{LastWidthM:0.0} m avg peak ({LastWidthN} swings)" : Dash;
            string slack = LastSlack >= 0 ? $"{LastSlack}" : Dash;
            string turnIn = FmtOffset(LastGateTurnS);
            string turn = LastBallTurnN > 0 ? $"{FmtOffset(LastBallTurnS)} ({LastBallTurnN} balls)" : Dash;
            string stance = LastStanceS >= 0f ? $"{LastStanceS:0.0} s" : Dash;
            string rope = game?.sim != null ? SkierSim.ROPE_LABEL[game.sim.ropeIndex] : "—";
            switch (ActiveLessonId)
            {
                case "stance":
                    return $"Fell: {(LastFell ? "yes" : "no")}\nBuoys: {LastBuoys:0.#}\nHandle low: {hl}\nLake: {lake} (want {want})";
                case "wide_pull":
                    return $"Fell: {(LastFell ? "yes" : "no")}\nBuoys: {LastBuoys:0.#}\nWidth: {width}\nLake: {lake}";
                case "gate_first_ball":
                    return $"Gates: {(LastGates ? "made" : "missed")}\nBuoy 1: {(LastBuoys >= 1f ? "cleared" : "no")}\nBuoys: {LastBuoys:0.#}\nFell: {(LastFell ? "yes" : "no")}\nTurn-in offset: {turnIn}";
                case "preturn":
                    return $"Buoys: {LastBuoys:0.#}\nFell: {(LastFell ? "yes" : "no")}\nTurn timing: {turn}\nSlack: {slack}";
                case "wake_crossing":
                    return $"Fell: {(LastFell ? "yes" : "no")}\nBuoys: {LastBuoys:0.#}\nSlack: {slack}";
                case "rope_progression":
                    return $"Buoys: {LastBuoys:0.#}\nFell: {(LastFell ? "yes" : "no")}\nRope: {rope}\nNext unlocked: {SkierSim.ROPE_LABEL[Mathf.Clamp(RopeProgMax(), 0, SkierSim.ROPE_LABEL.Length - 1)]}\nWidth: {width}";
                case "deep_water_start":
                    return $"Deep-water start: {(LastComplete ? "success" : (LastFell ? "fall" : "not recorded yet"))}\nStable stance: {stance}\nLake: {lake}";
                default:
                    return $"Fell: {(LastFell ? "yes" : "no")}\nBuoys: {LastBuoys:0.#}";
            }
        }

        public static List<string> FeedbackLines()
        {
            var lines = new List<string>();
            var tip = GetTip(ActiveLessonId);
            if (LastComplete && tip?.success_note != null && !string.IsNullOrEmpty(tip.success_note.text))
                lines.Add(tip.success_note.text);
            if (!LastComplete && tip?.fail_note != null && !string.IsNullOrEmpty(tip.fail_note.text))
                lines.Add(tip.fail_note.text);

            var L = Get(ActiveLessonId);
            if (L?.feedback != null)
            {
                foreach (var f in L.feedback)
                {
                    if (f?.text == null) continue;
                    string w = f.when ?? "";
#if SKIVIEW_W3_CLINICS_COACH
                    if (SkiViewClinicJT.TryMatch(w, out bool jm)) { if (jm && !lines.Contains(f.text.text)) lines.Add(f.text.text); continue; }   // W3-13 jt_ keys
#endif
                    bool match = false;
                    if (w.Contains("fell==true")) match = LastFell;
                    else if (w.Contains("fell==false")) match = !LastFell;
                    else if (w.Contains("handle_low_fraction>=")) match = LastHandleLow < 0f || LastHandleLow >= 0.7f;
                    else if (w.Contains("handle_low_fraction<")) match = LastHandleLow >= 0f && LastHandleLow < 0.7f;
                    else if (w.Contains("buoys_cleared>="))
                    {
                        float need = 6f;
                        int ge = w.IndexOf(">="); if (ge >= 0) float.TryParse(w.Substring(ge + 2).Trim().TrimEnd(')'), out need);
                        match = LastBuoys + 1e-3f >= need;
                    }
                    else if (w.Contains("buoys_cleared<"))
                    {
                        float need = 6f;
                        int lt = w.IndexOf('<'); if (lt >= 0) float.TryParse(w.Substring(lt + 1).Trim().TrimEnd(')'), out need);
                        match = LastBuoys < need;
                    }
                    else if (w.Contains("gates_made==true")) match = LastGates;
                    else if (w.Contains("gates_made==false")) match = !LastGates;
                    else if (w.Contains("buoy1_cleared==true")) match = LastBuoys >= 1f;
                    else if (w.Contains("deep_water_start_success==true")) match = LastComplete;
                    else if (w.Contains("deep_water_start_success==false")) match = !LastComplete;
                    else if (w.Contains("avg_max_lateral") || w.Contains("avg_turn_offset") || w.Contains("slack_events") || w.Contains("lean_"))
                        continue; // soft unrecorded — skip inventing
                    else match = f.cue == ActiveCueId || f.cue == "*";

                    if (f.cue != "*" && f.cue != ActiveCueId && !(w.Contains("fell") || w.Contains("buoys") || w.Contains("gates") || w.Contains("deep_water")))
                        continue;
                    if (match && !lines.Contains(f.text.text)) lines.Add(f.text.text);
                }
            }
            if (lines.Count == 0)
                lines.Add("Pass complete. Keep the same focus next run.");
            return lines;
        }

        public static void ClearActive() { Active = false; ResultsOpen = false; ActiveLessonId = null; ActiveCueId = null; WantLake = null; }
        public static void CloseResults() { ResultsOpen = false; }
    }
}
