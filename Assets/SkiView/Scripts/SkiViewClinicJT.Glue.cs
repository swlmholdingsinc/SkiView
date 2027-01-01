#if SKIVIEW_W3_CLINICS_COACH
using System;

namespace SkiView
{
    /// <summary>W3-13 Unity glue: begin a Jump / Trick lesson on the Clinic shell and publish its result through the existing
    /// SkiViewClinic fields (LastFell / LastComplete / ResultsOpen / MarkComplete), so SkiViewUI.Clinic.cs shows it unchanged.</summary>
    public static partial class SkiViewClinicJT
    {
        /// <summary>Own ladder per discipline: first lesson always open, then complete the previous one (mirrors SkiViewClinic.IsUnlocked:67-75).</summary>
        public static bool IsUnlocked(string id)
        {
            string[] lad = IsJump(id) ? JumpLadder : TrickLadder;
            int i = Array.IndexOf(lad, id);
            if (i < 0) return false;
            return i == 0 || SkiViewClinic.IsComplete(lad[i - 1]);
        }

        /// <summary>SkiViewClinic.BeginLesson hook. true = a W3-13 lesson was started here (caller returns); false = slalom lesson,
        /// and W3-13 tracking is switched off so nothing stale survives.</summary>
        public static bool BeginOrClear(SkiViewGame game, string lessonId, string cueId)
        {
            if (!Owns(lessonId)) { ActiveLesson = null; return false; }
            var L = SkiViewClinic.Get(lessonId);
            if (L == null || game == null) { ActiveLesson = null; return false; }
            SkiViewClinic.Active = true; SkiViewClinic.ResultsOpen = false; SkiViewClinic.ActiveLessonId = lessonId; SkiViewClinic.ActiveCueId = cueId;
            SkiViewClinic.LastFell = false; SkiViewClinic.LastBuoys = 0f; SkiViewClinic.LastHandleLow = -1f; SkiViewClinic.LastGates = false; SkiViewClinic.LastComplete = false;
            SkiViewClinic.WantLake = null;
            ResetAttempt(); ActiveLesson = lessonId;
            SkiViewMicroCoach.BeginRun(SkiViewMicroCoach.Discipline.None);
            bool jump = IsJump(lessonId);
            if (jump) { if (game.trickMode) game.ToggleTrickMode(); if (!game.jumpMode) game.ToggleJumpMode(); }
            else { if (game.jumpMode) game.ToggleJumpMode(); if (!game.trickMode) game.ToggleTrickMode(); }
            string cueTxt = "";
            if (L.focus_cues != null)
                foreach (var c in L.focus_cues) if (c != null && c.id == cueId && c.text != null) { cueTxt = c.text.text; break; }
            game.banner = SkiViewClinic.ModeName().ToUpperInvariant() + " · " + (L.title != null ? L.title.text : L.id);
            game.bannerT = 3.5f;
            SkiAudio.Instance?.ClinicLessonStart();
            if (!string.IsNullOrEmpty(cueTxt)) { game.SetCoach(cueTxt, 6f); SkiAudio.Instance?.ClinicTip(); }
            return true;
        }

        static partial void OnResult()
        {
            if (!SkiViewClinic.Active || SkiViewClinic.ActiveLessonId != ActiveLesson || SkiViewClinic.ResultsOpen) return;
            SkiViewClinic.LastFell = ResultFell; SkiViewClinic.LastComplete = ResultPass; SkiViewClinic.LastBuoys = 0f; SkiViewClinic.LastGates = false;
            if (ResultPass) { SkiViewClinic.MarkComplete(ActiveLesson, 0f); SkiAudio.Instance?.ClinicPass(); }
            else SkiAudio.Instance?.ClinicFail();
            SkiViewClinic.ResultsOpen = true;
        }
    }
}
#endif
