// STAGED, NOT APPLIED. r12 PC-Low iGPU look: the PURE decision half (no UnityEngine, no allocation). Sol Park, Fri Dec 4 2026 (Karthik 8:49 PM CT).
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

        // Render scale. Justin 9:25 PM CT (r2): "'Floor' means the lowest value. PC-L STARTS at 0.85 as in r11. Dynamic scaling may fall to 0.75, never below. With the r6 fix it never steps back up above 0.85."
        // Original ruling l.19 ("PC-L floor 0.75. Going to 0.70 needs a separate grade") is the FLOOR, not the start. 0.70 still needs its own grade.
        public const float PcLowStartScale = 0.85f;   // = r11 Low (SkiViewResolution.cs l.39)
        public const float PcLowFloorScale = 0.75f;   // lowest value the fallback may apply
        // r6 table values for the other presets (SkiViewResolution.cs r11 lines 38-39): Med 0.92, Low 0.85, High 1.0. Unchanged.
        public const float HighScale = 1.0f, MedScale = 0.92f, LowScale = 0.85f;
        // MSAA. Ruling l.6: "MSAA 4 -> 2: default for PC-L". MSAA off is NOT shipped (l.7: only with FXAA/SMAA Low in the same change; not in Variant A or B).
        public const int PcLowMsaa = 2, DesktopMsaa = 4;
        // PC-L fallback table. FLAG: r11 STEPS_DESKTOP (SkiViewResolution.cs l.16) is {1.0, 0.92, 0.85} — no step below 0.85, so a desktop Low run can never reach 0.75.
        // The only existing 0.75 in the same file is STEPS_MOBILE l.17 last entry {1.0, 0.85, 0.75}. No new intermediate is invented.
        // Minimal proposal, shipped: {0.85, 0.75} = the start and that existing lower step (equivalently, the r6-aligned subset of desktop-plus-0.75, or of STEPS_MOBILE).
        // Path: boot 0.85, then after warmup 12 s + sustain 4 s at < 28 fps (r11 l.14 / l.75-79) one step to 0.75, then stuck. Never < 0.75, never > 0.85 after start.
        public static readonly float[] StepsPcLow = { PcLowStartScale, PcLowFloorScale };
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

        public static string LevelName(bool pcLow) { return pcLow ? LevelPcLow : LevelPc; }

        /// <summary>Boot render scale for a preset (r6 mapping), with the PC-L override. The phone table has the same three values.</summary>
        public static float PresetScale(int preset, bool pcLow)
        {
            if (preset == Med) return MedScale;
            if (preset == Low) return pcLow ? PcLowStartScale : LowScale;
            return HighScale;
        }

        public static int Msaa(bool mobile, bool pcLow) { return mobile ? 2 : (pcLow ? PcLowMsaa : DesktopMsaa); }

        /// <summary>The first step whose scale is not above where the run started, so the fallback can only go DOWN. If none, the last step.</summary>
        public static int AlignedStep(float[] steps, float start)
        {
            for (int i = 0; i < steps.Length; i++) if (steps[i] <= start + 0.0001f) return i;
            return steps.Length - 1;
        }

        /// <summary>The starting index into the fallback table: aligned for PC-L (and for every tier only when AlignFallbackAllTiers), else 0 = the r11 behaviour.</summary>
        public static int StartStep(float[] steps, float start, bool pcLow)
        {
            return (pcLow || AlignFallbackAllTiers) ? AlignedStep(steps, start) : 0;
        }
    }
}
