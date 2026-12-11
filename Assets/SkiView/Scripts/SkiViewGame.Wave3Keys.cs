using SkiView.Wave3;
using UnityEngine;

namespace SkiView
{
    /// <summary>w3_trick_keys: legacy-Input (no Input System) key / swipe / pad input for the 13 IWWF 9.22 tricks. Decoder and chain
    /// state machine are pure (SkiView.Wave3.W3TrickKeys); this partial only reads Input.* and drives the live BeginSpin /
    /// CompleteSpin / FailTrick pipeline. Reachable only through guarded hooks in SkiViewGame.Trick.cs, and only when
    /// W3.TrickKeys (= w3_trick_keys AND w3_trick_rules) is true.
    ///   Spin taps  : Q = CCW, E = CW (live); right-stick X flick (new legacy axis "W3TrickX"); swipe left / right (live classifier)
    ///   Chain      : same-direction taps within 0.30 s extend the running spin, 180 -> 360 -> 540 -> 720 [LIVE chain window]
    ///   Chord      : held at the FIRST tap - T toe, X ski line, G back flip (Karthik: B stays CycleCurrentModeSki), F front flip (gamepad X / Y / B / LB)
    ///   Pop arm    : Space (live) / gamepad A.  Slide Z / C (live). Reverse R: live for the starters; v2 adds the keyed codes
    ///                the 2026 IWWF chart gives a reverse value (SkiViewGame.Wave3KeysV2.cs, W3KeysRev).
    ///   Camera     : v2 (Karthik 27 Nov 2026): in Trick mode C is the side slide only and the camera cycle is V; other modes keep C.
    /// V is never a TRICK binding. Existing bindings (Q E Z C Space R P S A D arrows 1 2 L Return Esc Tab F3, pad RB) untouched.</summary>
    public partial class SkiViewGame
    {
        W3Chain w3Chain; bool w3KeyActive; float w3StickPrev; bool w3StickMissing;

        void W3KeysReset() { w3Chain.Reset(); w3KeyActive = false; w3KeyRev = false; }

        TrickPoseMode W3KeysPose() => W3.TrickKeys && w3KeyActive ? W3TrickKeys.PoseFor(w3Chain.mods) : TrickPoseMode.None;

        // Store port (10c-store): the store reads keys per Update frame (LatchTrickKeys) and steps tricks in TrickStep. Downs are latched here
        // (W3KeysLatch, Update) and consumed by W3KeysRead inside TrickStep, after the air step - the main frame order the v3.4 gates assume.
        bool w3LatCCW, w3LatCW, w3LatRev, w3LatPop, w3RevDown; int w3LatStick, w3LatSwipeDir; W3SwipeKind w3LatSwipe; W3KeyMods w3LatMods;

        /// <summary>Store LatchTrickKeys hook (every Update frame, w3_trick_keys): latch downs, the chord held at the first tap, stick and swipe.</summary>
        void W3KeysLatch()
        {
            // Bindings live in W3TrickKeys.Bindings (Karthik may still rule on the assignment).
            W3KeyMods held = W3TrickKeys.ModsFrom(
                W3KeyHeld(W3KeyRole.Toe), W3KeyHeld(W3KeyRole.SkiLine),
                W3KeyHeld(W3KeyRole.BackFlip), W3KeyHeld(W3KeyRole.FrontFlip));
            bool ccw = W3KeyDown(W3KeyRole.SpinCCW), cw = W3KeyDown(W3KeyRole.SpinCW);
            int stick = W3StickTap();
            if (!w3LatCCW && !w3LatCW && w3LatStick == 0) w3LatMods = held;   // the chord held at the frame of the first tap
            w3LatCCW |= ccw; w3LatCW |= cw; if (w3LatStick == 0) w3LatStick = stick;
            w3LatRev |= W3KeyDown(W3KeyRole.Reverse);
            w3LatPop |= W3KeyDown(W3KeyRole.PopPad);

            // touch: the live single-finger swipe pattern (Trick.cs:372); chain count replaces the live credit-timed double swipe
            if (Input.touchCount == 1)
            {
                var t = Input.GetTouch(0);
                if (t.phase == TouchPhase.Began) { trickSwipe0 = t.position; trickSwipeT = Time.time; }
                else if (t.phase == TouchPhase.Ended && w3LatSwipe == W3SwipeKind.None)
                {
                    Vector2 d = t.position - trickSwipe0;
                    w3LatSwipe = W3TrickKeys.ClassifySwipe(d.x, d.y, Time.time - trickSwipeT, out w3LatSwipeDir);
                }
            }
        }

        void W3KeysLatchClear() { w3LatCCW = w3LatCW = w3LatRev = w3LatPop = w3RevDown = false; w3LatStick = 0; w3LatSwipe = W3SwipeKind.None; w3LatSwipeDir = 0; w3LatMods = W3KeyMods.None; }

        /// <summary>ReadTrickInput hook (phase Armed / Active, TrickStep after the air step): consume the latched taps, chord, stick, swipe, pad pop arm.</summary>
        void W3KeysRead(float dt)
        {
            bool ccw = w3LatCCW, cw = w3LatCW, pop = w3LatPop, rev = w3LatRev; int stick = w3LatStick, sdir = w3LatSwipeDir; W3SwipeKind swipe = w3LatSwipe; W3KeyMods mods = w3LatMods;
            W3KeysLatchClear(); w3RevDown = rev;
            bool busy = TrickSpinning || trickSlideT > 0f;
            if (!busy && W3KeyReverseTry()) return;   // v2: R = reverse of the last keyed basic (2026 chart reverse codes only)
            w3RevDown = false;   // w3RevDown is read only by W3KeyReverseTry (line above) and re-set from the latch on every read
            int dir = W3TrickKeys.QeDir(ccw, cw);
            if (dir == 0) dir = stick;
            if (dir != 0) W3KeyTap(dir, mods, busy);
            if (!busy && pop) trickPopArmed = true;   // = live Space pop arm
            switch (swipe)
            {
                case W3SwipeKind.Slide: if (!busy) BeginSideSlide(sdir > 0 ? 1 : -1); break;
                case W3SwipeKind.Spin: W3KeyTap(sdir, W3KeyMods.None, busy); break;
            }
        }

        static KeyCode W3ParseKey(string n)
            => string.IsNullOrEmpty(n) ? KeyCode.None : (System.Enum.TryParse(n, out KeyCode k) ? k : KeyCode.None);
        static bool W3KeyHeld(W3KeyRole r)
        {
            KeyCode k = W3ParseKey(W3TrickKeys.BindKey(r)), p = W3ParseKey(W3TrickKeys.BindPad(r));
            return (k != KeyCode.None && Input.GetKey(k)) || (p != KeyCode.None && Input.GetKey(p));
        }
        static bool W3KeyDown(W3KeyRole r)
        {
            KeyCode k = W3ParseKey(W3TrickKeys.BindKey(r)), p = W3ParseKey(W3TrickKeys.BindPad(r));
            return (k != KeyCode.None && Input.GetKeyDown(k)) || (p != KeyCode.None && Input.GetKeyDown(p));
        }

        int W3StickTap()
        {
            if (w3StickMissing) return 0;
            float x;
            try { x = Input.GetAxisRaw(W3TrickKeys.StickAxis); }
            catch (System.ArgumentException) { w3StickMissing = true; Debug.LogWarning("[SkiView] w3_trick_keys: InputManager axis '" + W3TrickKeys.StickAxis + "' missing; pad stick disabled"); return 0; }
            int tap = W3TrickKeys.StickTap(w3StickPrev, x); w3StickPrev = x; return tap;
        }

        void W3KeyTap(int dir, W3KeyMods mods, bool busy)
        {
            if (W3.TrickCrestAir && W3AirOrTouchdown && w3KeyActive && w3Chain.WouldExtend(Time.time, dir) && W3AirTapRejected(dir)) return;   // v3.1: late tap, rejected before it touches the chain
            if (W3.TrickCrestAir && W3AirOrTouchdown && w3Chain.WouldBegin(Time.time, dir, mods, busy) && W3AirStartRejected(180f)) return;   // v3.2: late fresh spin start, rejected before BeginSpin
            switch (w3Chain.Tap(Time.time, dir, mods, trickFacingBack, busy))
            {
                case W3TapResult.Begin: W3KeyBegin(dir); break;
                case W3TapResult.Extend: W3KeyExtend(dir); break;
            }
        }

        /// <summary>Tap 1: start the live 180 now (clock start, wake flag, SFX). Flips launch first (strongest flip impulse inside the crest window).</summary>
        void W3KeyBegin(int dir)
        {
            W3KeyMods m = w3Chain.mods;
            bool flip = (m & (W3KeyMods.BackFlip | W3KeyMods.FrontFlip)) != 0;
            if (flip)
            {
                w3FlipDir = (m & W3KeyMods.FrontFlip) != 0 ? 1f : -1f;   // FFL.. frontflip +360, BFL.. backflip -360 (spec 3.2)
                if (W3.TrickCrestAir) W3WakeLaunch(true);                  // BeginSpin's own W3WakeLaunch(false) then sees w3Airborne
            }
            BeginSpin(180f, dir, false);   // classifies B / F / WB / WF: the live proxy for every chain until the final tap count is known
            if (trickSpinCode == null) { W3KeysReset(); return; }          // BeginSpin refused (phase): nothing started
            w3KeyActive = true;
            if (flip && w3Airborne) SkiAudio.Instance?.TrickFlipWhoosh();
        }

        /// <summary>Tap 2..4 inside the chain window: lengthen the running spin by 180 (live 360 reclassification for plain 2 taps).</summary>
        void W3KeyExtend(int dir)
        {
            if (!w3KeyActive || trickSpinCode == null) return;
            float add = 180f * Mathf.Sign(dir);
            trickSpinTarget += add; trickSpinRemain += add;
            if (w3Chain.mods == W3KeyMods.None && w3Chain.n == 2) trickSpinCode = w3Chain.startBack ? TrickCode.BB : TrickCode.O;   // [LIVE] BeginSpin 360 classification
            SkiAudio.Instance?.TrickSpin(w3Chain.n * 180);
        }

        /// <summary>CompleteSpin hook: true = handled here (new code or uncharted combo); false = the live starter path continues.</summary>
        bool W3KeysComplete()
        {
            if (!w3KeyActive) return false;
            W3KeyDecode d = W3TrickKeys.Decode(w3Chain.mods, w3Chain.n, w3Chain.startBack);
            if (d.kind == W3KeyKind.Legacy || d.kind == W3KeyKind.Invalid) { W3KeysReset(); return false; }   // plain 1-2 taps: live classification + live credit
            bool rev = w3KeyRev; int cdir = w3Chain.dir;
            bool wake = trickSpinWake;
            float want = d.endsBack ? 180f : 0f;
            float err = Mathf.Abs(Mathf.DeltaAngle(trickYaw, want));
            if (err > 45f) { FailTrick("Fell"); return true; }      // FailTrick -> W3KeysFailLog logs the keyed label and resets the chain
            W3KeysReset();
            trickFacingBack = d.endsBack; trickYaw = want;
            if (wake && !d.flip) SkiAudio.Instance?.TrickWakeLand();   // [LIVE] Trick.cs:480 (flips: TrickFlipLand fires on touchdown in W3AirStep)
            bool ok = err <= 25f;
            if (d.kind == W3KeyKind.Charted) { W3CreditCore(d.row, d.code, d.name, rev, wake, ok); if (!rev) W3RevNote(d.code, cdir); }
            else W3LogDenied(d.name, "Not in chart", false, W3TrickRules.ReasonText(TrickReason.UnknownCode));
            trickSpinCode = null; trickSpinTarget = 0f; trickSpinRemain = 0f;
            return true;
        }

        /// <summary>FailTrick / horn hook: log a keyed trick under its own code (not the 180 proxy). false = log the live proxy.</summary>
        bool W3KeysFailLog(string reason)
        {
            if (!w3KeyActive) return false;
            W3KeyDecode d = W3TrickKeys.Decode(w3Chain.mods, w3Chain.n, w3Chain.startBack);
            bool rev = w3KeyRev;
            W3KeysReset();
            if (d.kind != W3KeyKind.Charted && d.kind != W3KeyKind.Uncharted) return false;
            W3LogDenied(d.kind == W3KeyKind.Charted ? d.code : d.name, d.kind == W3KeyKind.Charted ? d.name : "Not in chart", rev, reason);
            return true;
        }
    }
}
