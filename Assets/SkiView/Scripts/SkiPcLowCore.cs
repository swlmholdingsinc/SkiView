// r12 PC-Low iGPU look + v3 Low/Phone-L GPU fix pack: the PURE decision half (no UnityEngine, no allocation). Sol Park, Fri Dec 4 2026 (Karthik 8:49 PM CT); v3 Fri Dec 11 2026 (Karthik, relaying Scott).
// v3: PC-L and Phone-L (Android + preset Low) get a lower render scale, MSAA OFF + camera SMAA Low, Variant B shadows (assets), PC-L opaque texture off. High / Med / iOS / WebGL are untouched (every decision below returns the r11 value for them).
// Source of every number: justin/huge-update/r12/JUSTIN-PCLOW-IGPU-LOOK-RULING.md (md5 7f75055a), lines cited per constant; PCLOW.md section 3 has the table.
//
// "PC-L" = a desktop (not phone, not WebGL) run whose SkiViewQuality preset is Low. PC-H / PC-M, phones and WebGL never become PC-L.
// Flag: SKIVIEW_PCLOW (env) / ?pclow= / -pclow : 0|off|false = legacy r11 exactly, any other value = on. Default = on for PC-L only.
// Master: SkiR12Defaults.Master == false (SKIVIEW_R12DEFAULTS=0) -> legacy exactly.
using System;

namespace SkiView
{
    public static class SkiPcLowCore
    {
        public const int PC = 2;                         // = SkiR12Defaults platform id for Standalone / Editor
        public const int Low = 0, Med = 1, High = 2;     // = (int)SkiViewQuality.Preset
        public const string LevelPc = "PC", LevelPcLow = "PCLow";   // QualitySettings level names (PCLow is the new level, PCLOW.md section 2)
        public const int Android = 0;                    // = SkiR12Defaults platform id for Android (SkiMhHeadCore.PlatformName { Android, iOS, PC, WebGL }). iOS (1) and WebGL (3) never become Phone-L.
        public const string LevelMobile = "Mobile", LevelMobileLow = "MobileLow";   // MobileLow = the new Android-only level (v3), cloned from Mobile with MSAA 0 and Mobile_Low_RPAsset

        // Render scale. Justin 9:25 PM CT (r2): "'Floor' means the lowest value. PC-L STARTS at 0.85 as in r11. Dynamic scaling may fall to 0.75, never below. With the r6 fix it never steps back up above 0.85."
        // Original ruling l.19 ("PC-L floor 0.75. Going to 0.70 needs a separate grade") is the FLOOR, not the start. 0.70 still needs its own grade.
        // v3 (Karthik/Scott 12:32 PM CT, FAMILYLAPTOP-LOW.md section 6 #1, MEASURED -10.2 ms close / -8.7 wide at 0.85 -> 0.70): PC-L starts AND floors at 0.70, so it never moves. Justin's ruling l.19 says 0.70 needs its own look grade: OPEN, Justin must grade it.
        // To go back to the graded 0.75 floor / 0.85 start: set PcLowStartScale = 0.85f and PcLowFloorScale = 0.75f (the table below then is {0.85, 0.75}, the r2 behaviour). A QA run can try any value with -rs <x> (0.5..1, disables the fallback).
        public const float PcLowStartScale = 0.70f;
        public const float PcLowFloorScale = 0.70f;   // lowest value the fallback may apply
        // r6 table values for the other presets (SkiViewResolution.cs r11 lines 38-39): Med 0.92, Low 0.85, High 1.0. Unchanged.
        public const float HighScale = 1.0f, MedScale = 0.92f, LowScale = 0.85f;
        // MSAA. Ruling l.6: "MSAA 4 -> 2: default for PC-L"; l.7: "MSAA 4 -> off: allowed only if ... FXAA or SMAA Low ... same change". v3 ships off (1 = off in URP) together with camera SMAA Low (SkiViewResolution.TryAa) in the SAME change.
        public const int PcLowMsaa = 1, DesktopMsaa = 4, PhoneMsaa = 2, PhoneLowMsaa = 1;
        // PC-L fallback table. FLAG: r11 STEPS_DESKTOP (SkiViewResolution.cs l.16) is {1.0, 0.92, 0.85} — no step below 0.85, so a desktop Low run can never reach 0.75.
        // The only existing 0.75 in the same file is STEPS_MOBILE l.17 last entry {1.0, 0.85, 0.75}. No new intermediate is invented.
        // Minimal proposal, shipped: {0.85, 0.75} = the start and that existing lower step (equivalently, the r6-aligned subset of desktop-plus-0.75, or of STEPS_MOBILE).
        // Path: boot 0.85, then after warmup 12 s + sustain 4 s at < 28 fps (r11 l.14 / l.75-79) one step to 0.75, then stuck. Never < 0.75, never > 0.85 after start.
        // v3: start == floor, so the table has ONE entry (the fallback never moves). Table values are read as constants above, so the 0.85 / 0.75 revert is one edit.
        public static readonly float[] StepsPcLow = PcLowStartScale > PcLowFloorScale ? new[] { PcLowStartScale, PcLowFloorScale } : new[] { PcLowStartScale };
        // Phone-L (Android + Low). No on-device scale experiment exists yet (R12-PHONE-RUN.md: 6.5-7.4 fps at 0.85 x 2400x1080, 2x MSAA, GPU-bound). First cut = about half the pixels of 0.85: 0.60 start (2400x1080 -> 1440x648 = 0.93 MP vs 1.87 MP), one fallback step to 0.50 (= the existing ?rs clamp floor). Mateo sweeps -rs 0.50 / 0.60 / 0.70.
        public const float PhoneLowStartScale = 0.60f, PhoneLowFloorScale = 0.50f;
        public static readonly float[] StepsPhoneLow = { PhoneLowStartScale, PhoneLowFloorScale };
        // r6 fix scope. Karthik 9:24 PM CT: PC-L only, AlignFallbackAllTiers stays false (as staged). Every other tier keeps the r11 step table byte for byte.
        public static bool AlignFallbackAllTiers = false;

        /// <summary>-1 = not given, 0 = off ("0", "off", "false"), 1 = on (any other value, or a bare ?pclow). arg beats env.</summary>
        public static int ParseExplicit(string env, string arg)
        {
            string v = arg != null ? (arg.Length == 0 ? "1" : arg) : env;
            if (v == null) return -1;
            if (v.Length == 0) return -1;
            if (string.Equals(v, "0", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)) return 0;
            return 1;
        }

        /// <summary>The ONE decision. platform = PC only for a desktop standalone/editor run (pass -1 for phone, WebGL, unknown).</summary>
        public static bool IsPcLow(bool master, int platform, int preset, int explicitFlag)
        {
            return master && platform == PC && preset == Low && explicitFlag != 0;
        }

        /// <summary>Phone-L = Android (not iOS, not WebGL) + preset Low + master on + SKIVIEW_PHONELOW / ?phonelow != 0 (0 = r11 phone path exactly).</summary>
        public static bool IsPhoneLow(bool master, int platform, int preset, int explicitFlag)
        {
            return master && platform == Android && preset == Low && explicitFlag != 0;
        }

        /// <summary>true = camera SMAA Low on PC-L / Phone-L (default). "fxaa" / "scene" / "0" / "off" / "false" = leave the scene camera's own FXAA (A/B switch for QA). arg beats env.</summary>
        public static bool ParseSmaa(string env, string arg)
        {
            string v = arg != null ? arg : env;
            if (v == null || v.Length == 0) return true;
            return !(string.Equals(v, "fxaa", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "scene", StringComparison.OrdinalIgnoreCase) || v == "0" || string.Equals(v, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Camera SMAA Low is wanted only where MSAA is off: PC-L and Phone-L, and only while the QA switch has it on.</summary>
        public static bool WantSmaa(bool pcLow, bool phoneLow, bool smaaFlag) { return (pcLow || phoneLow) && smaaFlag; }

        public static string LevelName(bool pcLow) { return pcLow ? LevelPcLow : LevelPc; }
        public static string LevelNameMobile(bool phoneLow) { return phoneLow ? LevelMobileLow : LevelMobile; }

        /// <summary>Boot render scale for a preset (r6 mapping), with the PC-L override. The phone table has the same three values.</summary>
        public static float PresetScale(int preset, bool pcLow, bool phoneLow = false)
        {
            if (preset == Med) return MedScale;
            if (preset == Low) return pcLow ? PcLowStartScale : (phoneLow ? PhoneLowStartScale : LowScale);
            return HighScale;
        }

        public static int Msaa(bool mobile, bool pcLow, bool phoneLow = false) { return mobile ? (phoneLow ? PhoneLowMsaa : PhoneMsaa) : (pcLow ? PcLowMsaa : DesktopMsaa); }

        /// <summary>The first step whose scale is not above where the run started, so the fallback can only go DOWN. If none, the last step.</summary>
        public static int AlignedStep(float[] steps, float start)
        {
            for (int i = 0; i < steps.Length; i++) if (steps[i] <= start + 0.0001f) return i;
            return steps.Length - 1;
        }

        /// <summary>The starting index into the fallback table: aligned for PC-L and Phone-L (lowGpu; every tier only when AlignFallbackAllTiers), else 0 = the r11 behaviour.</summary>
        public static int StartStep(float[] steps, float start, bool lowGpu)
        {
            return (lowGpu || AlignFallbackAllTiers) ? AlignedStep(steps, start) : 0;
        }
    }
}
