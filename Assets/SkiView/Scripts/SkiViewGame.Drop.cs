using UnityEngine;

namespace SkiView
{
    /// <summary>207 (Scott Nov 10 6:09 PM): after a completed pass the skier pulls out wide toward the trees, settles in the water
    /// HOLDING THE HANDLE, the rope shortens (SHORTEN is the default; SAME stays on the choice card), deep-water start, and the boat
    /// tows him round its baked turn loop (round the island where there is one) into the next pass. The boat never leaves its baked
    /// deep-water path and nothing teleports. The b9.1a let-go / boat-circles-alone loop below (phases 3/4) is retired.
    /// Older notes: C (Scott Nov 10) turnaround after a COMPLETED (clean) pass, all lakes: 1) towed on past the exit gate, the skier starts
    /// a side pull-out at the end pre-gate (the normal drop point), always to the side the boat's turn loop bends toward,
    /// 2) lets go at dropPullOutM off the line (or dropPullOutMaxS, or before dry ground) and floats while SAME LENGTH / SHORTEN,
    /// 3) the boat never stops or jumps: it drives its own baked loop (round the turn island where there is one) and comes back
    /// down the inbound leg past him, 4) slack out, deep-water start, next pass the other way. Jump and tricks keep their own turn;
    /// a missed / failed pass keeps the normal fall and restart. (Replaces b10.7/b10.25: mouth wait, boatS rewind / advance
    /// teleports up to 120-150 m, boat frozen at the mouth, idle circle.)</summary>
    public partial class SkiViewGame
    {
        [Header("b9.1a drop turnaround")] public bool dropTurnaround = true;
        public float dropIdleSpeed = 4.5f, dropPullOutM = 12f, dropPullOutMaxS = 3f, dropStartProgM = 200f, dropSlackS = 1.6f, dropChoiceAtS = 3f;
        public float dropBackAheadM = 30f, dropMaxFloatS = 150f, dropIslandClearM = 26f, dropChoiceAutoS = 6f;   // 207: a human who never picks gets the default (SHORTEN) 6 s after the card opens
        bool dropNextQueued;   // 207: NEXT PASS tapped on the results plate before the choice opened -> take the default as soon as it can   // boat eases to idle in the last 30 m before it is abeam of him
        int dropPh;                  // 0 none, 1 towed on / pulling out, 2 floating while the boat drives its loop, 3 boat back on the inbound leg, 4 slack coming out
        float dropR, dropSlackT, dropV; bool dropWait;   // dropR = metres off the line at let-go (diagnostics)
        int dropDir;
        Vector3 dwsResid; float floatYaw; bool floatYawSet;
        public float dwsResidS = 2.6f, slackMps = 2.0f, slackMaxS = 6f;
        float dropT, dropSide = 1f, dwsBlendT = -1f;
        Vector3 dropC, floatPos, floatVel;   // dropC = where he let go (diagnostics)
        int dropPrevRope, dropShortRope; bool dropChosen, dropShorten = true, dropChoiceEscaped;
        public int DropPhase => dropPh;
        /// <summary>The SAME LENGTH / SHORTEN choice is open (touch buttons or keys).</summary>
        public bool RopeChoiceOpen => dropPh >= 2 && !dropChosen && !dropChoiceEscaped && mode == Mode.Sink && actionT > dropChoiceAtS;
        /// <summary>b10.27 T24 Gap B: Esc cancelled the choice UI back to the results plate (still need ChooseRope to continue).</summary>
        public bool RopeChoiceEscaped => dropChoiceEscaped;
        /// <summary>Drop is past let-go and the rope length is not settled yet (open or Esc-cancelled).</summary>
        public bool RopeChoicePending => dropPh >= 2 && !dropChosen && mode == Mode.Sink;
        public bool ShortenHighlighted => dropShorten;
        public bool CanShorten => dropShortRope != dropPrevRope;
        public string SameLabel => SkierSim.ROPE_LABEL[dropPrevRope];
        public string ShortLabel => SkierSim.ROPE_LABEL[dropShortRope];
        public void HighlightRope(bool shorten) { if (RopeChoiceOpen) dropShorten = shorten && CanShorten; }
        /// <summary>b10.27 T24 Gap B: Esc / Back leaves the choice UI → results plate (never soft-lock).</summary>
        public void CancelRopeChoice()
        {
            if (dropPh < 2 || dropChosen || mode != Mode.Sink) return;
            dropChoiceEscaped = true;
            banner = "CHOOSE NEXT · SAME OR SHORTEN FROM RESULTS"; bannerT = 2.5f;
        }
        public void ChooseRope(bool shorten)
        {
            if (dropPh < 2 || dropChosen) return;
            dropChosen = true; dropChoiceEscaped = false; dropShorten = shorten && CanShorten;
            sim.ropeIndex = dropShorten ? dropShortRope : dropPrevRope; ropeTarget = SkierSim.ROPE_M[sim.ropeIndex];
            banner = (dropShorten ? "SHORTEN · " : "SAME LENGTH · ") + SkierSim.ROPE_LABEL[sim.ropeIndex] + " · " + MphTag; bannerT = 2.5f;
            Debug.Log($"[SkiView] drop: rope {(dropShorten ? "SHORTEN" : "SAME")} -> {SkierSim.ROPE_LABEL[sim.ropeIndex]} ({ropeTarget:0.00} m, was {SkierSim.ROPE_LABEL[dropPrevRope]})");
            // 207: no x3 fast-forward any more; he is towed round the island at normal speed (the skip pill still jumps ahead)
        }
        /// <summary>207 root-cause fix: the results plate NEXT PASS button used to call ChooseRope(false) = SAME LENGTH, so a player
        /// who tapped NEXT PASS after a full pass never got a shorter rope. It now takes the highlighted default (SHORTEN when there is
        /// a shorter rope). Tapped before the choice can open, it is queued and applied the moment it can.</summary>
        public void NextPassFromResults()
        {
            if (dropPh >= 2 && !dropChosen && mode == Mode.Sink) ChooseRope(dropShorten);
            else if (dropPh == 1 && !dropChosen) dropNextQueued = true;
        }

        bool DropSupported => dropTurnaround && !jumpMode && !trickMode;

        /// <summary>Called at a completed pass instead of the plain towed turn. Returns false when this mode keeps the old turn.</summary>
        bool BeginDrop(bool clean)
        {
            if (!clean || !DropSupported) return false;
            dropPrevRope = sim.last.rope; dropShortRope = sim.ropeIndex;   // EndPass already advanced it on a clean pass: undo until he chooses
            sim.ropeIndex = dropPrevRope; ropeTarget = SkierSim.ROPE_M[dropPrevRope];
            dropSide = DropTurnSide(); dropDir = passDir;
            dropStartNow = DropEndSetting(passDir, 2, dropStartProgM); dropOffNow = DropEndSetting(passDir, 4, dropPullOutM);
            dropPh = 1; dropT = 0f; dropWait = true; dropV = 0f; dropChosen = false; dropChoiceEscaped = false; dropShorten = CanShorten; turnaround = true; dropNextQueued = false;
            Debug.Log($"[SkiView] drop: pull out to the {(dropSide > 0 ? "right" : "left")} ({(DropSideOverride(passDir) != 0f ? "lake setting" : "opposite to where the boat leaves the line")}) after the pre-gate, boat {boatPos}");
            return true;
        }
        /// <summary>Pull-out side, decided once per drop from the baked loop ahead: the side OPPOSITE to where the boat first leaves
        /// the course line (he swings to the outside while the boat peels away, and the loop brings the boat back down that side to
        /// pick him up). Flipped if that would leave him floating within dropIslandClearM of a turn-island centre. +1 = right.</summary>
        /// <summary>Per-lake pull-out sides [end reached travelling +1, end reached travelling -1], +1 = right of the pass direction,
        /// from Resources/SkiViewDropSides.json ("lakeId": [a, b, (startA, startB, offsetA, offsetB)]). Chosen offline per end for the most room to docks, banks and
        /// islands (SALTLAKE.md); an explicit, reviewable parameter edit. A lake without an entry falls back to the loop rule below.</summary>
        [System.NonSerialized] public float[] dropSides;
        [System.NonSerialized] float dropStartNow = 200f, dropOffNow = 12f;
        /// <summary>Optional per-end values after the two sides: [2,3] pull-out start (skier along, m), [4,5] pull-out offset (m); 0 or absent = default.</summary>
        float DropEndSetting(int dir, int at, float dflt)
        {
            DropSideOverride(dir);
            int i = at + (dir > 0 ? 0 : 1);
            return dropSides != null && dropSides.Length > i && dropSides[i] > 0f ? dropSides[i] : dflt;
        }
        float DropSideOverride(int dir)
        {
            if (dropSides == null)
            {
                var ta = Resources.Load<TextAsset>("SkiViewDropSides");
                dropSides = ta != null ? (ParseIslandCentresJson(ta.text, string.IsNullOrEmpty(lakeId) ? "skiview" : lakeId) ?? new float[0]) : new float[0];
            }
            if (dropSides.Length < 2) return 0f;
            float v = dropSides[dir > 0 ? 0 : 1];
            return v > 0f ? 1f : v < 0f ? -1f : 0f;
        }
        float DropTurnSide()
        {
            float fixedSide = DropSideOverride(passDir);
            float side;
            if (fixedSide != 0f) side = fixedSide;
            else
            {
                Vector3 right = Vector3.Cross(Vector3.up, path.CourseFwd(passDir)); float dep = 0f;
                for (int k = 1; k <= 60 && Mathf.Abs(dep) < 2f; k++) dep = Vector3.Dot(path.Position(boatS + k * 5f), right);
                side = dep > 0f ? -1f : 1f;
                if (islandCentres != null)
                {
                    Vector3 cf = path.CourseFwd(passDir);
                    Vector3 fl = cf * (dropStartProgM + 25f) + right * side * dropPullOutM;   // roughly where he will float
                    for (int i = 0; i + 1 < islandCentres.Length; i += 2)
                    {
                        Vector3 d = new Vector3(islandCentres[i], 0f, islandCentres[i + 1]) - fl; d.y = 0f;
                        if (d.magnitude < dropIslandClearM) { side = -side; break; }
                    }
                }
            }
            // Scott: after a completed slalom pass, drop to the tree bank, never the house bank, on every lake.
            // Jump and tricks do not use this path (DropSupported is false). JSON sides were already the
            // not-house side in the drop band (venue houses/buildings, along 160-280 m); this guard also
            // covers a missing JSON entry whose loop/island fallback would pick the house bank.
            float tree = TreeBankSide(passDir);
            if (tree != 0f) side = tree;
            return side;
        }
        // +1 = right of the pass direction. Values match SkiViewDropSides.json (store-210). Checked against
        // each lake venue.json in the drop band; see README-211-wake-drop.md. 0 = lake not listed, no override.
        static readonly string[] TreeBankLakes = { "skiview", "cedarbend", "gulfwind", "harrowpond", "heronmarsh", "marrowind", "saguaro", "saltwhite", "tallpine", "villaserena" };
        static readonly float[] TreeBankSides = { 1f, -1f, 1f, -1f, 1f, -1f, 1f, -1f, -1f, -1f, -1f, -1f, 1f, -1f, 1f, 1f, -1f, 1f, 1f, -1f };
        float TreeBankSide(int dir)
        {
            string id = string.IsNullOrEmpty(lakeId) ? "skiview" : lakeId;
            for (int i = 0; i < TreeBankLakes.Length; i++)
                if (TreeBankLakes[i] == id) return TreeBankSides[i * 2 + (dir > 0 ? 0 : 1)];
            return 0f;
        }
        Vector3 DropRight => Vector3.Cross(Vector3.up, path.CourseFwd(dropDir));
        float SkierCourseLat => Vector3.Dot(skierPos, DropRight);   // + = right of the course line, travelling dropDir

        /// <summary>Pull-out steering toward the loop side.</summary>
        public bool DropPullingOut => dropPh == 1 && !dropWait;
        float DropSteer() => Mathf.Clamp(-0.5f * (dropSide * dropOffNow - sim.Lateral), -1f, 1f);   // off the boat's own track (rope frame), as b9.1a

        void DropTick(float dt)
        {
            if (dropPh != 1) return;
            Vector3 cf = path.CourseFwd(dropDir);
            if (dropWait)
            {
                // towed straight on through the exit gate and the end pre-gate; the pull-out starts as he passes the pre-gate
                if (Vector3.Dot(skierPos, cf) < dropStartNow) return;
                dropWait = false; dropT = 0f;
                Debug.Log($"[SkiView] drop: pull-out starts at skier along {Vector3.Dot(skierPos, cf):0.0} boat along {Vector3.Dot(boatPos, cf):0.0}");
            }
            dropT += dt;
            Vector3 glide = skierPos + new Vector3(skierVel.x, 0f, skierVel.z) / 2.5f;   // where he would come to rest if he let go now
            bool shore = GroundY(glide) > -WATER_MIN || GroundY(skierPos + DropRight * dropSide * 4f) > -WATER_MIN;
            if (dropSide * sim.Lateral >= dropOffNow - 0.5f || dropT > dropPullOutMaxS || shore)
            {
                // 207: he sits down out to the side, handle in hand; the boat comes off the throttle on its own baked line
                dropPh = 2; mode = Mode.Sink; actionT = 0f; spinSink = false; floatYawSet = false;
                if (!dropTurnaround) SkiViewEvents.Emit(SkiViewEventKind.HandleRelease, SkiViewEventSrc.Game, 0, 0, sim.ropeIndex, 0, 0f);   // SkiViewEvents (observe-only): Index 0 = legacy b9.1a let-go only; 207 keeps the handle (DropRopeHidden false), no event
                floatPos = skierPos; floatVel = skierVel; floatVel.y = 0f; dropC = floatPos; dropR = dropSide * sim.Lateral;
                dropV = path.Speed(boatS) * SpeedMul * throttle;
                sim.omega = 0f; sim.lean = 0f;
                banner = "SETTLE · " + (CanShorten ? "SHORTEN TO " + SkierSim.ROPE_LABEL[dropShortRope] + "?" : "SAME LENGTH"); bannerT = 2.5f;
                Debug.Log($"[SkiView] drop: settle (handle in hand) {dropR:0.0} m {(dropSide > 0 ? "right" : "left")} of the boat track ({SkierCourseLat:0.0} m course lat) after {dropT:0.00} s at skier along {Vector3.Dot(skierPos, cf):0.0}{(shore ? " (shore ahead)" : "")}");
            }
        }

        /// <summary>After let-go the boat drives its own baked loop at the loop speeds, eases to idle on the inbound leg as it comes
        /// back abeam of him, holds there until the rope length is chosen, then idles on to take up the slack. True while it owns the boat.</summary>
        bool DropBoatStep(float dt)
        {
            if (dropTurnaround) return false;   // 207: the boat stays on its baked path (idle throttle while he settles), never drives off it
            if (dropPh < 2 || mode != Mode.Sink) return false;
            float want = path.Speed(boatS) * SpeedMul;
            Vector3 to = floatPos - boatPos; to.y = 0f; float ahead = Vector3.Dot(to, boatFwd);
            bool inbound = path.Dir(boatS) == -dropDir && Vector3.Dot(boatFwd, path.CourseFwd(-dropDir)) > 0.7f;
            if (dropPh == 2 && ((inbound && ahead < dropBackAheadM + 20f) || actionT > dropMaxFloatS)) { dropPh = 3; Debug.Log($"[SkiView] drop: boat back on the inbound leg, {ahead:0.0} m short of him, {to.magnitude:0.0} m away"); }
            if (dropPh == 3)
            {
                want = Mathf.Lerp(dropIdleSpeed, want, Mathf.Clamp01((ahead - 4f) / dropBackAheadM));
                if (ahead <= 1f) want = dropChosen ? slackMps : 0f;   // abeam: holds until SAME / SHORTEN is chosen
            }
            if (dropPh == 4) want = dropSlackT > 0.3f ? slackMps : 0f;   // idles on at ~2.5 mph to take up the slack
            dropV = Mathf.MoveTowards(dropV, want, (want < dropV ? 2.5f : 1.5f) * dt);
            boatS = path.Wrap(boatS + dropV * dt); boatPos = path.Position(boatS); boatFwd = path.Tangent(boatS);
            return true;
        }

        void DropFloatStep(float dt)
        {
            if (dropTurnaround) { DropSettleStep(dt); return; }
            actionT += dt;
            floatVel *= Mathf.Exp(-2.5f * dt);
            Vector3 nxt = floatPos + floatVel * dt; nxt.y = 0f;
            if (GroundY(nxt) > -WATER_MIN) floatVel = Vector3.zero; else floatPos = nxt;   // never drifts onto dry ground
            skierPrev = skierPos; skierPos = floatPos; skierVel = (skierPos - skierPrev) / dt;
            if (autopilot && !dropChosen && actionT > dropChoiceAtS + 1f) ChooseRope(dropShorten);   // headless / demo: the default
            if (dropPh == 3 && dropChosen && dropV <= slackMps + 0.05f)
            {
                Vector3 to = floatPos - boatPos; to.y = 0f;
                if (Vector3.Dot(to, boatFwd) <= 1f) { dropPh = 4; dropSlackT = 0f; banner = "HANDLE IN · SLACK OUT"; bannerT = 1.5f; }
            }
            if (dropPh == 4) dropSlackT += dt;
            bool taut = false; float behindAng = 9f;
            if (dropPh == 4)
            {
                // James P5: the line comes tight, then he is towed slowly (tractrix: the taut line drags him in behind the boat)
                Vector3 pyl = Pylon(); pyl.y = 0f; Vector3 d = floatPos - pyl; d.y = 0f; float R = RopeHorizFor(ropeTarget) + SkierSim.ARM_REACH;
                if (d.magnitude >= R - 0.4f) { taut = true; if (d.magnitude > R) { floatPos = pyl + d.normalized * R; skierPos = floatPos; } }
                behindAng = Vector3.Angle(d, -boatFwd) * Mathf.Deg2Rad;
            }
            if (dropPh == 4 && dropSlackT >= dropSlackS && ((taut && behindAng < 0.9f) || dropSlackT >= slackMaxS))
            {
                // James P5: the boat has idled straight on along its line until the slack is out; hit it from there
                sim.Recover(); sim.ropeM = ropeTarget;
                Vector3 vec = floatPos - Pylon(); vec.y = 0f; Vector3 right = Vector3.Cross(Vector3.up, boatFwd);
                sim.theta = Mathf.Clamp(Mathf.Atan2(-Vector3.Dot(vec, right), Vector3.Dot(vec, -boatFwd)), -1.0f, 1.0f); sim.omega = 0f;
                dropPh = 0; dwsBlendT = 0f; skipTurn = false;
                mode = Mode.DeepStart; dwsFrom = 0.1f; throttle = 0.1f; actionT = 0f; dwsPatchDone = false; banner = "DEEP-WATER START"; bannerT = 2f;
                Debug.Log($"[SkiView] drop: deep-water start at boat along {Vector3.Dot(boatPos, path.CourseFwd(-dropDir)):0.0} (next pass dir {-dropDir})");
            }
        }

        /// <summary>207: settled out to the side holding the handle while the boat idles on its own line. The line can only pull: when it
        /// comes tight it drags him (tractrix), so he stays wide and swings in slowly. Rope choice (default SHORTEN), the rope reels in
        /// (FixedStep reel-in, 1.5 s per step), then a deep-water start from where he sits and the boat tows him round the turn.</summary>
        void DropSettleStep(float dt)
        {
            actionT += dt; sim.omega = 0f; sim.lean = 0f;
            floatVel *= Mathf.Exp(-2.5f * dt);
            Vector3 nxt = floatPos + floatVel * dt; nxt.y = 0f;
            if (GroundY(nxt) > -WATER_MIN) floatVel = Vector3.zero; else floatPos = nxt;   // never drifts onto dry ground
            Vector3 pyl = Pylon(); pyl.y = 0f; Vector3 d = floatPos - pyl; d.y = 0f; float R = sim.Radius;
            if (d.magnitude > R) { Vector3 to = pyl + d.normalized * R; if (GroundY(to) <= -WATER_MIN) floatPos = to; }
            skierPrev = skierPos; skierPos = floatPos; skierVel = (skierPos - skierPrev) / dt;
            if (!dropChosen && (dropNextQueued || (autopilot && actionT > dropChoiceAtS + 1f) || actionT > dropChoiceAtS + dropChoiceAutoS)) ChooseRope(dropShorten);
            if (dropChosen && Mathf.Abs(sim.ropeM - ropeTarget) < 0.01f && actionT >= sinkDuration)
            {
                sim.Recover(); sim.ropeM = ropeTarget;
                Vector3 vec = floatPos - Pylon(); vec.y = 0f; Vector3 right = Vector3.Cross(Vector3.up, boatFwd);
                sim.theta = Mathf.Clamp(Mathf.Atan2(-Vector3.Dot(vec, right), Vector3.Dot(vec, -boatFwd)), -1.0f, 1.0f); sim.omega = 0f;
                dropPh = 0; dwsBlendT = 0f; skipTurn = false; dropNextQueued = false;
                mode = Mode.DeepStart; dwsFrom = Mathf.Max(0.1f, throttle); actionT = 0f; dwsPatchDone = false; banner = "DEEP-WATER START · " + SkierSim.ROPE_LABEL[sim.ropeIndex]; bannerT = 2f;
                Debug.Log($"[SkiView] drop: deep-water start, towed round the turn next (rope {SkierSim.ROPE_LABEL[sim.ropeIndex]} {sim.ropeM:0.00} m, {Vector3.Dot(vec, right):0.0} m wide, boat along {Vector3.Dot(boatPos, path.CourseFwd(dropDir)):0.0})");
            }
        }

        /// <summary>During the DWS the skier eases from where he floated onto the towed line (no snap).</summary>
        void DwsBlend(float dt)
        {
            if (dwsBlendT < 0f) return;
            // the gap between where he floats and the towed line decays (the rope swings him in behind the boat while he plows);
            // the towed motion itself is never blended, so there is no sideways slide against the pull
            if (dwsBlendT == 0f) { dwsResid = floatPos - skierPos; dwsResid.y = 0f; }
            dwsBlendT += dt;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(dwsBlendT / dwsResidS));
            skierPos += dwsResid * (1f - k); skierPos.y = 0f;
            if (k >= 1f) dwsBlendT = -1f;
        }

        /// <summary>James P2/P3: extra depth while floating after a drop: dunk to head-under at ~1 s, one 15 cm vest overshoot,
        /// settled by ~3 s, then a +-3 cm bob at 0.4 Hz. Metres, + = deeper.</summary>
        float FloatBobM(float t)
        {
            float dunk = 0.30f * Mathf.Exp(-Mathf.Pow((t - 1.0f) / 0.35f, 2f));
            float over = -0.15f * Mathf.Exp(-Mathf.Pow((t - 1.9f) / 0.45f, 2f));
            float amb = 0.03f * Mathf.Sin(2f * Mathf.PI * 0.4f * t) * Mathf.Clamp01((t - 2.2f) / 1f);
            return dunk + over + amb;
        }
        /// <summary>Facing while floating: turns slowly (40 deg/s) toward the boat, with a +-10 deg drift over 8 s.</summary>
        Vector3 FloatFacing(Vector3 want, float t, float dt)
        {
            float w = Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg + 10f * Mathf.Sin(2f * Mathf.PI * t / 8f);
            if (!floatYawSet) { floatYaw = w; floatYawSet = true; }
            floatYaw = Mathf.MoveTowardsAngle(floatYaw, w, 40f * dt);
            return Quaternion.Euler(0f, floatYaw, 0f) * Vector3.forward;
        }
        public bool InDropFloat => !dropTurnaround && dropPh >= 2 && mode == Mode.Sink;   // 207: holding the handle, so the normal settle pose (no head-under float)

        /// <summary>Pause → RESTART PASS. Tricks restart that pass. Jump and slalom stay on RetryPass.</summary>
        public void RestartFromPause()
        {
            if (SkiView.Logic.PassRestart.Choose(jumpMode, trickMode) == SkiView.Logic.PauseRestart.TrickPass)
            {
                RestartTrickPass();
                return;
            }
            RetryPass();
        }

        /// <summary>RETRY PASS / RESTART: always the plain set-up, even mid-turnaround.</summary>
        public void RetryPass() { DropReset(); SkipToSetup(); }
        void DropReset() { dropPh = 0; dwsBlendT = -1f; floatYawSet = false; dropNextQueued = false; }
        /// <summary>Skip pill during a drop (any phase, including the pull-out): settle the rope first (his pick or the default,
        /// SHORTEN when there is a shorter rope), then the plain set-up. The old code returned false before let-go, so the set-up
        /// ran on the un-advanced rope with no choice (Saguaro: phase 1 lasted ~18 s). Returns false when not in a drop.</summary>
        bool DropSkip()
        {
            if (dropPh < 1) return false;
            if (!dropChosen) { dropChosen = true; dropShorten = dropShorten && CanShorten; sim.ropeIndex = dropShorten ? dropShortRope : dropPrevRope; ropeTarget = SkierSim.ROPE_M[sim.ropeIndex]; }
            DropReset();
            return false;   // SkipToSetup carries on with the plain set-up at the settled rope
        }
        bool DropRopeHidden => !dropTurnaround && dropPh >= 2 && dropPh < 4;   // 207: he keeps the handle, the line stays drawn   // he let go: no line between the boat and his hands while it circles


        void DropKeys()
        {
            if (!RopeChoiceOpen) return;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.L)) HighlightRope(false);
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.Alpha2)) HighlightRope(true);
            if (Input.GetKeyDown(KeyCode.S)) ChooseRope(true);
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)) ChooseRope(dropShorten);
        }
    }
}
