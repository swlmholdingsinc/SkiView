using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Fold-in W3 jump/trick (Diego, step 11, on top of Raymond's staged patch 3f67383d / sha256 9eff7e2f and the 10b trick-keys add-on):
    /// shipped switch config, C-J2 absorb peak, and the 6d2n toe-hold default.
    ///   w3_all                   default from the Booster test gate (Resources/FoldIn/w3_tests_gate.txt). ON when that file
    ///                            says w3_all_default=1 (EditMode core 92, plus 5 JumpBand when present, all pass; PlayMode 9
    ///                            run / 0 failed). An uncleared Inconclusive turns OFF only its mapped sub-switch, not w3_all.
    ///                            Missing, failed or stale gate = OFF. Overrides: -w3_all / ?w3_all / SKIVIEW_W3_ALL.
    ///   w3_jump_release_corners  OFF, not in w3_all.
    ///   w3_trick_keys            step 10b, default OFF, not in w3_all. ON only if W3TrickKeysTests pass AND the sign-off file
    ///                            has clear=w3_trick_keys (gate w3_trick_keys=1). Otherwise stays OFF and never blocks the update.
    ///   w3_toe_spec_anchor       default OFF: toe-hold handle IK snaps to 6d2n ToeLoopAnchorWorld125. =1 / SKIVIEW_W3_TOE_SPEC=1
    ///                            uses Raymond's spec foot (rF). Blake's PM-TRK-01 gate is always vs the 6d2n anchor (≤0.03 m),
    ///                            elbow 120–175°, swivel ≤20°/frame. Bands are never loosened; the fix is the W3 target offset.
    ///   w3_cj2_absorb_peak_s     C-J2 RULED (blake/wave23-pose-qa/RULING-C-J2-landing-absorb.md, md5 a2d2654ba368be94e7f3fcaca3853167).
    ///                            Closed band 0.12–0.20 s; Raymond's 0.16 s is the default. Override clamped to the band.
    ///                            Gate: peak 0.12–0.20 s, upright by 0.44±0.08 s, dip ≤0.60, hips above knees.
    /// One log line "[SkiView] foldin w3 ..." and one machine line "[W3SWITCHES] ..." on first use.
    /// </summary>
    public partial class SkiViewGame
    {
        public const string W3_GATE_RES = "FoldIn/w3_tests_gate";
        public const string W3_CJ2_RULING = "blake/wave23-pose-qa/RULING-C-J2-landing-absorb.md";
        public const string W3_CJ2_RULING_MD5 = "a2d2654ba368be94e7f3fcaca3853167";
        static string w3GateNote = "", w3AllSrc = "", w3OffNote = "";
        static bool w3GateAll, w3GateKeys, w3GateLoaded;
        static readonly HashSet<string> w3GateOff = new HashSet<string>();

        static string W3Opt(string key, string env)
        {
            string v = SkiViewArgs.Get(key);
            if (string.IsNullOrEmpty(v)) v = System.Environment.GetEnvironmentVariable(env);
            return string.IsNullOrEmpty(v) ? null : v.Trim().ToLowerInvariant();
        }

        static bool W3OptOn(string v) => v == "1" || v == "true" || v == "on" || v == "yes";

        static void W3LoadGate()
        {
            if (w3GateLoaded) return;
            w3GateLoaded = true;
            w3GateAll = false; w3GateKeys = false; w3GateOff.Clear(); w3GateNote = ""; w3OffNote = "";
            var ta = Resources.Load<TextAsset>(W3_GATE_RES);
            if (ta == null) { w3AllSrc = "gate missing -> OFF (tests not recorded on Booster)"; return; }
            string result = "";
            foreach (var raw in ta.text.Split('\n'))
            {
                string l = raw.Trim();
                if (l.StartsWith("w3_all_default=")) w3GateAll = l == "w3_all_default=1";
                else if (l.StartsWith("summary=")) w3GateNote = l.Substring(8);
                else if (l.StartsWith("result=")) result = l.Substring(7);
                else if (l.StartsWith("w3_trick_keys=")) w3GateKeys = l == "w3_trick_keys=1";
                else if (l.StartsWith("off="))
                {
                    foreach (var p in l.Substring(4).Split(','))
                    {
                        var t = p.Trim();
                        if (t.Length > 0) w3GateOff.Add(t);
                    }
                }
            }
            if (result == "FAIL" || result == "STALE") w3GateAll = false;
            w3OffNote = w3GateOff.Count > 0 ? "off=" + string.Join(",", w3GateOff) : "";
            w3AllSrc = "gate " + (w3GateAll ? "PASS -> ON" : "FAIL -> OFF") + " (" + w3GateNote + (w3OffNote.Length > 0 ? "; " + w3OffNote : "") + ")";
        }

        /// <summary>w3_all for the shipped config: explicit override, else the Booster test gate, else OFF.
        /// Uncleared inconclusives do not force this off; they force only the mapped sub-switch (W3ForcedOff).</summary>
        static bool W3AllShipped()
        {
            string o = W3Opt("w3_all", "SKIVIEW_W3_ALL");
            if (o != null)
            {
                bool on = W3OptOn(o);
                w3AllSrc = "forced " + (on ? "ON" : "OFF") + " (w3_all=" + o + ")";
                return on;
            }
            W3LoadGate();
            return w3GateAll;
        }

        /// <summary>True when the gate turned this sub-switch OFF because of an uncleared inconclusive (or a stale/failed rewrite).</summary>
        static bool W3ForcedOff(string key)
        {
            W3LoadGate();
            return w3GateOff.Contains(key);
        }

        /// <summary>One w3_* sub-switch: explicit args win, else ForcedOff wins, else follow w3_all.</summary>
        static bool W3Sub(bool all, string key)
        {
            if (SkiViewArgs.On(key)) return true;
            if (W3ForcedOff(key)) return false;
            return all;
        }

        /// <summary>w3_trick_keys (not in w3_all): explicit override, else gate w3_trick_keys=1 (tests passed AND clear=w3_trick_keys).</summary>
        static bool W3KeysShipped()
        {
            string o = W3Opt("w3_trick_keys", "SKIVIEW_W3_TRICK_KEYS");
            if (o != null) return W3OptOn(o);
            W3LoadGate();
            return w3GateKeys;
        }

        /// <summary>C-J2 landing absorb peak: named, logged, RULED. Returns the effective value, clamped to 0.12–0.20 s.</summary>
        static float W3ApplyCJ2()
        {
            float want = SkiView.Wave3.W3Jump.AbsorbPeakDefaultS;
            string o = W3Opt("w3_cj2_absorb_peak_s", "SKIVIEW_W3_CJ2_ABSORB_PEAK_S");
            if (o != null && float.TryParse(o, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) want = f;
            return SkiView.Wave3.W3Jump.SetAbsorbPeakS(want);
        }

        static string B(bool v) => v ? "1" : "0";

        /// <summary>Machine-readable line of every w3_* switch. Also used by the Booster results-package summary.</summary>
        public static string W3SwitchesLine()
        {
            var f = W3;
            float cj2 = SkiView.Wave3.W3Jump.AbsorbPeakS;
            W3LoadGate();
            return "[W3SWITCHES] w3_all=" + B(w3GateAll && (W3Opt("w3_all", "SKIVIEW_W3_ALL") == null) || W3OptOn(W3Opt("w3_all", "SKIVIEW_W3_ALL") ?? ""))
                + " (" + w3AllSrc + ")"
                + (w3OffNote.Length > 0 ? " " + w3OffNote : "")
                + " w3_jump_pose=" + B(f.JumpPose)
                + " w3_jump_release=" + B(f.JumpRelease)
                + " w3_jump_release_corners=" + B(f.JumpReleaseCorners)
                + " w3_jump_shock=" + B(f.JumpShock)
                + " w3_trick_crest_air=" + B(f.TrickCrestAir)
                + " w3_trick_poses=" + B(f.TrickPoses)
                + " w3_trick_rules=" + B(f.TrickRules)
                + " w3_trick_keys=" + B(f.TrickKeys)
                + " w3_toe_spec_anchor=" + B(SkiFoldInSwitches.W3ToeSpecAnchor)
                + " w3_cj2_absorb_peak_s=" + cj2.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " w3audio=" + B(SkiFeatureFlags.W3Audio)
                + " w3snap=" + B(SkiFeatureFlags.W3Snapshots);
        }

        static void W3FoldInLog(W3Flags f)
        {
            float cj2 = W3ApplyCJ2();
            Debug.Log("[SkiView] foldin w3 w3_all " + w3AllSrc
                + (w3OffNote.Length > 0 ? " " + w3OffNote : "")
                + " | jump_pose=" + B(f.JumpPose) + " jump_release=" + B(f.JumpRelease) + " jump_release_corners=" + B(f.JumpReleaseCorners)
                + " jump_shock=" + B(f.JumpShock) + " trick_crest_air=" + B(f.TrickCrestAir) + " trick_poses=" + B(f.TrickPoses)
                + " trick_rules=" + B(f.TrickRules) + " trick_keys=" + B(f.TrickKeys)
                + " toe_spec_anchor=" + B(SkiFoldInSwitches.W3ToeSpecAnchor) + " " + W3DeckNote
                + " | C-J2 absorbPeakS=" + cj2.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + (Mathf.Approximately(cj2, SkiView.Wave3.W3Jump.AbsorbPeakDefaultS) ? " (Raymond default 0.16)" : " (override)")
                + " RULED " + W3_CJ2_RULING + " md5 " + W3_CJ2_RULING_MD5
                + " closed band " + SkiView.Wave3.W3Jump.AbsorbPeakMinS.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + "-" + SkiView.Wave3.W3Jump.AbsorbPeakMaxS.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + " s; upright 0.44±0.08 s; dip <=0.60; hips above knees");
            Debug.Log(W3SwitchesLine());
        }

        /// <summary>Short state for the fold-in boot line (SkiFoldInSwitches).</summary>
        public static string W3Summary()
        {
            var f = W3;
            return "w3all=" + B(f.JumpPose && f.JumpRelease && f.JumpShock && f.TrickCrestAir && f.TrickPoses && f.TrickRules)
                 + " w3corners=" + B(f.JumpReleaseCorners) + " w3keys=" + B(f.TrickKeys)
                 + " w3toespec=" + B(SkiFoldInSwitches.W3ToeSpecAnchor) + " w3" + W3DeckNote
                 + " w3cj2=" + SkiView.Wave3.W3Jump.AbsorbPeakS.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                 + (w3OffNote.Length > 0 ? " " + w3OffNote : "");
        }
    }
}
