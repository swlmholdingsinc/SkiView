using System.Collections;
using UnityEngine;

namespace SkiView
{
    /// <summary>Pass 19: SkiViewArgs (URL / command-line) applied to a run - camera, mode, rope, autopilot, sim speed, detail tier,
    /// HUD off and "at=" fast-forward to a moment of the run, for James's audio captures and Julia's UI reviews.</summary>
    public partial class SkiViewGame
    {
        /// <summary>Call-plate text for the kit HUD (tutorial-script.md wording): turnaround calls, jump prompts, fall messages.</summary>
        public string HudCall
        {
            get
            {
                if (mode == Mode.Jump)
                {
                    if (jphase == JPhase.Approach && !cutOn) return runT > -4.6f ? "CUT NOW" : "WAIT WIDE";
                    if (jphase == JPhase.Ramp && !popped) return "POP";
                    return "";
                }
                if (spinCall && turnaround)
                {   // pass 19 spin turn: SPIN TURN while the boat pivots, then SET UP · <next rope> OFF
                    if (mode == Mode.Sink) return spinSeen && !path.InSpin(boatS) ? HudSetUpCall() : "SPIN TURN";
                    return mode == Mode.Turn && passes > 0 && sim.ropeM <= ropeTarget + 0.01f ? HudSetUpCall() : mode == Mode.DeepStart ? "DEEP-WATER START" : "SPIN TURN";
                }
                if (mode == Mode.Turn && turnaround && passes > 0 && path.spins != null && path.SpinAhead(boatS, 220f)) return "SPIN TURN";
                if (DropPullingOut) return "PULL OUT WIDE";
                if (dropPh >= 2 && mode == Mode.Sink) return RopeChoiceOpen ? (CanShorten ? "SAME LENGTH OR SHORTEN?" : "SAME LENGTH") : dropChosen ? (sim.ropeM > ropeTarget + 0.01f ? "SHORTENING ROPE" : "GET READY") : "SETTLING IN";   // 207
                if (mode == Mode.Sink) return "SETTLING IN";
                if (mode == Mode.DeepStart) return "DEEP-WATER START";
                if (mode == Mode.Fallen)
                {
                    if (string.IsNullOrEmpty(sim.message)) return "FALL";
                    if (hudFallMsg != sim.message) { hudFallMsg = sim.message; hudFallUpper = sim.message.ToUpperInvariant(); }
                    return hudFallUpper;
                }
                if (mode == Mode.Turn && passes > 0) return sim.ropeM > ropeTarget + 0.01f || !turnaroundSetUp ? "AROUND THE ISLAND" : HudSetUpCall();
                return "";
            }
        }
        string hudFallMsg, hudFallUpper, hudSetUpJump = "SET UP · JUMP";
        string[] hudSetUpRope;
        string HudSetUpCall()
        {
            if (jumpMode) return hudSetUpJump;
            if (sim == null) return "SET UP · JUMP";
            int i = Mathf.Clamp(sim.ropeIndex, 0, SkierSim.ROPE_LABEL.Length - 1);
            if (hudSetUpRope == null || hudSetUpRope.Length != SkierSim.ROPE_LABEL.Length) hudSetUpRope = new string[SkierSim.ROPE_LABEL.Length];
            return hudSetUpRope[i] ?? (hudSetUpRope[i] = "SET UP · " + SkierSim.ROPE_LABEL[i]);
        }
        bool turnaroundSetUp => !turnaround || (path.Progress(boatS) > -250f && path.Progress(boatS) < 0f);   // b9.1: towed turn -> SET UP on the run-in
        public bool InTurnaround => turnaround && (mode == Mode.Sink || mode == Mode.DeepStart || mode == Mode.Turn);
        public bool CutOn => cutOn; public bool Popped => popped;
        static int hudHiddenCached = -1;
        public static bool HudHidden { get { if (hudHiddenCached < 0) hudHiddenCached = SkiViewArgs.Get("hud") == "0" ? 1 : 0; return hudHiddenCached == 1; } }
        bool argsApplied;
        void ApplyArgs()
        {
            if (argsApplied || !Application.isPlaying) return; argsApplied = true;
            string c = SkiViewArgs.Get("cam");
            if (c != null) { var m = c == "boat" ? CamMode.Broadcast : c == "close" || c == "fp" || c == "first" || c == "1st" ? CamMode.CloseChase : c == "face" ? CamMode.FaceCloseUp : c == "high" ? CamMode.SkierChase : CamMode.CloseChase; SetCamera(m); camModeLast = m;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                napeCamSide = c == "nape" || c == "naper" ? 1 : c == "napel" ? -1 : 0;   // dev5: -cam nape (rear right 3/4) / napel (rear left 3/4): CloseChase + NapeCam override
#endif
                SkiView.UI.SkiViewUI.Instance?.ShowCamToast(m); }   // Phase 2 fix: the run-start toast ran before args, so the pill kept the old view name
            ApplyAthleteArg();
            { string ts = SkiViewArgs.Get("trickski"); if (ts != null && int.TryParse(ts, out int ti)) SaveTrickSkiSetup(ti, SetupTrickBind); }
            { string js = SkiViewArgs.Get("jumpski"); if (js != null && int.TryParse(js, out int ji)) SaveJumpSki(ji); }
            string md = SkiViewArgs.Get("mode");
            if (SkiViewArgs.On("auto") && md != "challenge") autopilot = true;   // r6b21: before BeginJumpRound, so jump pass 1 takes the scripted (autopilot) approach instead of an idle player approach
            if (md == "jump" && jumpRamp != null) BeginJumpRound();
            else if (md == "trick" || md == "tricks") BeginTrickRound();
            else if (md == "challenge") BeginChallengeMode(SkiViewArgs.Get("ladder") != "1");
            int r = SkiViewArgs.I("rope", -1);
            // r6: ?at= deep-links ALWAYS start a clean Pass 1 (ignore IndexedDB/PlayerPrefs rope ladder)
            string at = SkiViewArgs.Get("at");
            if (!string.IsNullOrEmpty(at) && !jumpMode && !trickMode && !ChallengeActive)
            {
                int want = r >= 0 ? r : 0;   // default 15 OFF unless ?rope=
                sim.ropeIndex = Mathf.Clamp(want, 0, SkierSim.ROPE_M.Length - 1);
                sim.ropeM = SkierSim.ROPE_M[sim.ropeIndex]; ropeTarget = sim.ropeM;
                passes = 0; cleanPasses = 0; DropReset();
            }
            else if (r >= 0 && !jumpMode && !trickMode && !ChallengeActive) { sim.ropeIndex = Mathf.Clamp(r, 0, SkierSim.ROPE_M.Length - 1); sim.ropeM = SkierSim.ROPE_M[sim.ropeIndex]; ropeTarget = sim.ropeM; }
            if (SkiViewArgs.On("auto") && !ChallengeActive) autopilot = true;
            if (SkiViewArgs.On("gates")) BuildGateDebug();
            float sp = SkiViewArgs.F("speed", 1f); if (!float.IsNaN(sp) && !float.IsInfinity(sp) && sp != 1f) timeScale = Mathf.Clamp(sp, 0.25f, 4f);
            int tier = SkiViewArgs.I("tier", -1);
            if (tier >= 0) { var det = FindFirstObjectByType<LakeDetail>(); if (det != null) { det.forceTier = tier; det.Apply(tier); } }
            if (SkiViewArgs.Has("seed")) Random.InitState(SkiViewArgs.I("seed", 0));
            if (SkiViewArgs.Has("vol")) AudioListener.volume = Mathf.Clamp01(SkiViewArgs.F("vol", 1f));
            if (!string.IsNullOrEmpty(at)) { argsFfwd211 = true; StartCoroutine(FastForward(at)); }   // QAFIX-210m5c: Dev frame dump waits for this
        }

        /// <summary>QAFIX-210m5c: true while the -at fast-forward runs (frames there are 600 sim steps apart; the Dev frame dump must not capture them).</summary>
        [System.NonSerialized] bool argsFfwd211;

        /// <summary>Run the sim (autopilot on, no rendering cost beyond a frame per 10 sim seconds) until the named moment.</summary>
        IEnumerator FastForward(string at)
        {
            yield return null;
            bool auto0 = autopilot; autopilot = true;
            if ((at == "ramp" || at == "flight") && jumpRamp != null && !jumpMode) ToggleJumpMode();
            if (at == "trickflip" || at == "tricktoe") { if (!trickMode) BeginTrickRound(); }
            bool toeQueued = false;
            float gateCoastHold = 0f;
            // r6: stop CLEANLY inside the requested phase — never overshoot into the end-of-pass shorten modal
            System.Func<bool> done = at switch
            {
                "pass" => () => mode == Mode.Pass,
                "buoyturn" => () => mode == Mode.Pass && sim.passBuoys >= 1f && Mathf.Abs(sim.Lateral) > 10.4f && Mathf.Abs(sim.omega) < 1.15f,
                "gate" => () => mode == Mode.Pass && passes == 0 && sim.PreGateGlide,
                "b2" => () => mode == Mode.Pass && passes == 0 && sim.passBuoys >= 1.5f && sim.passBuoys < 2.5f,
                "wake" => () => mode == Mode.Pass && passes == 0 && sim.passBuoys >= 0.5f && Mathf.Abs(sim.Lateral) < 2.5f,
                "b1" => () => mode == Mode.Pass && passes == 0 && sim.passBuoys >= 0.5f && sim.passBuoys < 1.8f,
                // upright pre-gate glide (Pass 1). Accept PreGateGlide once lean is nearly upright OR after 0.35s held in glide.
                "gatecoast" => () => mode == Mode.Pass && passes == 0 && sim.PreGateGlide && (Mathf.Abs(LeanDeg) < 12f || gateCoastHold > 0.35f),
                // mid-turn reach at Buoy 3
                "b3" => () => mode == Mode.Pass && passes == 0 && sim.passBuoys >= 2.5f && sim.passBuoys < 3.5f && Mathf.Abs(sim.Lateral) > 9.5f,
                "trickflip" => () => mode == Mode.Trick && tphase == TPhase.Active && TrickAirY > 0.85f,
                "tricktoe" => () => mode == Mode.Trick && tphase == TPhase.Active && TrickToe,
                "sink" => () => mode == Mode.Sink,
                "dws" => () => mode == Mode.DeepStart && passes > 0,
                "turn" => () => mode == Mode.Turn && passes > 0,
                "setup" => () => mode == Mode.Sink,
                "choice" => () => RopeChoiceOpen,
                "ramp" => () => jphase == JPhase.Ramp,
                "flight" => () => jphase == JPhase.Flight && (jPos.y - WaterY(jPos)) > 2.2f,
                _ => () => true
            };
            float simCap = (at == "gatecoast" || at == "gate" || at == "b2" || at == "wake" || at == "b1" || at == "b3" || at == "buoyturn" || at == "pass") ? 180f : 400f;
            float simmed = 0f;
            while (!done() && simmed < simCap)
            {
                // Abort if we left Pass 1 into the shorten modal / next pass — capture should never land there for ?at=gatecoast|b3
                if ((at == "gatecoast" || at == "b3" || at == "buoyturn") && (RopeChoiceOpen || passes > 0 || mode == Mode.Sink))
                {
                    Debug.LogWarning($"[SkiView] args: at={at} aborted before overshoot (passes={passes} mode={mode} choice={RopeChoiceOpen}) after {simmed:0}s");
                    break;
                }
                if (at == "tricktoe" && !toeQueued && mode == Mode.Trick && tphase == TPhase.Active && !trickAnimating)
                {
                    TriggerTrickAction("toe360");
                    toeQueued = true;
                }
                for (int i = 0; i < 600 && !done(); i++)
                {
                    if (at == "gatecoast" && mode == Mode.Pass && sim.PreGateGlide) gateCoastHold += FIXED;
                    else if (at == "gatecoast") gateCoastHold = 0f;
                    if ((at == "gatecoast" || at == "b3" || at == "buoyturn") && (RopeChoiceOpen || passes > 0 || mode == Mode.Sink)) break;
                    if (at == "tricktoe" && !toeQueued && mode == Mode.Trick && tphase == TPhase.Active && !trickAnimating)
                    { TriggerTrickAction("toe360"); toeQueued = true; }
                    FixedStep(FIXED); simmed += FIXED;
                }
                ApplyVisuals(true); yield return null;
            }
            if (at == "setup" && mode == Mode.Sink) SkipToSetup();
            // Ensure we never leave the shorten modal open for capture deep-links that missed their phase
            if ((at == "gatecoast" || at == "b3") && RopeChoiceOpen) { dropChoiceEscaped = true; }
            autopilot = auto0 || SkiViewArgs.On("auto");
            Debug.Log($"[SkiView] args: at={at} reached={done()} after {simmed:0} s sim rope={sim.ropeIndex} passes={passes} ({SkiViewArgs.Summary()})");
            argsFfwd211 = false;
        }
    }
}
