// STAGED, NOT APPLIED. r12 tier look applier, PURE half (no UnityEngine): flags, tier table, values, caps, write lists.
// Sol Park, Fri Dec 4 2026 (Karthik ruling 8:28 PM CT "(b) write the runtime tier applier for R4 SSS, 4c, 5b eyes (Face125-only) and hair-clump").
// Every number below carries its source in the comment on its line (file:line in TIERAPPLIER.md section 3). A value that was missing or in conflict is
// written as legacy / off, never invented (TIERAPPLIER.md section 6).
//
// Flags (PROPOSED names; one per feature, same resolution rules as SkiR12Defaults, which this reads but does not edit):
//   master SKIVIEW_R12DEFAULTS=0 (SkiR12Defaults.Master == false)  -> everything legacy
//   else per key: table cell < env SKIVIEW_<KEY> < URL / CLI ?<key>=   ("0" / "off" / "false" = OFF, any other value = ON; boolean flags only)
//   platform unknown (SkiR12Defaults.Platform == -1) -> every cell 0 (legacy)
// Explicit values are read ONCE (boot / ResetForTests); Compute() is then a pure function of (platform, preset, master, explicit[]).
// r3 (Justin 9:13 PM CT paper review + Holly 9:14 PM CT, see TIERAPPLIER.md section 0): (1) hair-wet statics are FULLY LEGACY on every tier
//   (HairStaticsPcHM is false; dry idle hair is bit-exact legacy; option C is deferred past r12; Holly agrees and does not OK option C);
//   (2) SKIN HOLD stays: all of R4 plus 4c default OFF on every tier until the head/body fix passes Justin's grade (SkinHold below, one line);
//   (3) _HairClump is NOT written to the material: the applier only ARMS it (WetnessCore.HairClumpCap) and the wet driver writes cap x hair ramp while wet
//   (0 when dry), LOD0-only and WET4E-driven; (4) _N6ScatterTint is written RAW with SetVector (not SetColor). STAGE-ONLY: r12 is held for the skier heads.
// Depends on SkiR12Defaults only for: Master, Platform, Default(int,int,int), WET4E (the hair statics and the clump arm follow the resolved WET4E).
using System;

namespace SkiView
{
    public static class SkiTierLookTable
    {
        public const int R4SSS = 0, TRANS4C = 1, EYES5B = 2, HAIRCLUMP = 3, Count = 4;
        public const int ExplicitWet4e = 4, ExplicitCount = 5;                                  // slot 4 = the explicit SKIVIEW_WET4E / ?wet4e (hair statics follow WET4E)
        public const int Android = 0, IOS = 1, PC = 2, WebGL = 3, Unknown = -1;                 // = SkiR12Defaults (PC = Standalone and the Editor)
        public const int Low = 0, Med = 1, High = 2;                                            // = (int)SkiViewQuality.Preset
        public static readonly string[] Env = { "SKIVIEW_R4SSS", "SKIVIEW_TRANS4C", "SKIVIEW_EYES5B", "SKIVIEW_HAIRCLUMP" };
        public static readonly string[] Arg = { "r4sss", "trans4c", "eyes5b", "hairclump" };

        // ---- default-on table, ONE LINE PER FEATURE (12 cells: Android L M H | iOS L M H | PC(Standalone) L M H | WebGL L M H) -----------------------------
        // Source of all four rows: justin/huge-update/r12/JUSTIN-R12-DEFAULT-ON-TABLE.md section B (md5 52788ff6d5c0d265c43566fbce15d664):
        //   R4 SSS cap l.31 | 4c translucency OSPREY + V3 l.32 | 4c Face125 l.33 (L everywhere) | 5b eyes _R5Eye=1 l.34 : PC-H ON, PC-M ON, every other tier L.
        //   hair clump: JUSTIN-HOLLY-HAIR-WET-CLUMP-RULING.md l.3 (md5 6c70e13f, 8:00 PM): "ON in r12 on PC High/Med; legacy on every other tier".
        /// <summary>SKIN HOLD (Justin 8:52 PM CT, confirmed 9:13 PM CT: ALL of R4 plus 4c stays held on every tier until the head/body fix passes his grade).
        /// true = R4SSS and TRANS4C resolve to 0 (legacy) on EVERY tier by default; an explicit SKIVIEW_R4SSS=1 / ?r4sss / SKIVIEW_TRANS4C=1 / ?trans4c still turns them on for QA grading.
        /// ONE-LINE SWITCH to release the hold: change this to false (the two rows then read Justin's JustinTable cells, PC-High / PC-Med ON).</summary>
        public const bool SkinHold = true;
        /// <summary>The two held rows, as a set (R4SSS, TRANS4C). 5b eyes, hair clump and hair statics are NOT skin-colour changes and are not held.</summary>
        public static bool IsHeld(int key) { return SkinHold && (key == R4SSS || key == TRANS4C); }

        /// <summary>Justin's ruled cells (JUSTIN-R12-DEFAULT-ON-TABLE.md section B), unchanged. The effective default is Default(), which applies the hold.</summary>
        static readonly byte[] JustinTable =
        {
        //  Android   iOS       PC        WebGL
        //  L  M  H   L  M  H   L  M  H   L  M  H
            0, 0, 0,  0, 0, 0,  0, 1, 1,  0, 0, 0,   // R4SSS      (held by SkinHold)
            0, 0, 0,  0, 0, 0,  0, 1, 1,  0, 0, 0,   // TRANS4C    (held by SkinHold)
            0, 0, 0,  0, 0, 0,  0, 1, 1,  0, 0, 0,   // EYES5B
            0, 0, 0,  0, 0, 0,  0, 1, 1,  0, 0, 0,   // HAIRCLUMP  (arms the wet driver's _HairClump; r2: not a material write)
        };
        /// <summary>Justin's ruled cell, ignoring the hold (tests / docs).</summary>
        public static int JustinCell(int key, int platform, int preset)
        {
            if (key < 0 || key >= Count || platform < Android || platform > WebGL || preset < Low || preset > High) return 0;
            return JustinTable[key * 12 + platform * 3 + preset];
        }
        /// <summary>The effective default-on cell: Justin's cell, except held keys = 0 on every tier.</summary>
        public static int Default(int key, int platform, int preset)
        {
            if (IsHeld(key)) return 0;
            return JustinCell(key, platform, preset);
        }

        // ---- property / keyword names. ONLY names that exist in the live or staged shaders (TIERAPPLIER.md section 3 has file:line for each). -----------------
        public const int P_R4SSS = 0, P_R4MIX = 1, P_R4TINT = 2, P_N6TINT = 3, P_N6GAIN = 4, P_R5EYE = 5, P_HAIRDARKEN = 6, P_HAIRGAIN = 7, P_N6SSS = 8, PropCount = 9;
        public static readonly string[] PropNames =
        {
            "_R4SSS", "_R4SSSMix", "_R4SSSShadowTint",          // HumanSkin (Holly R4, staged SkiViewHumanSkin.REVISE.shader a965e214 l.43-44,48)
            "_N6ScatterTint", "_N6ScatterGain",                 // HumanSkin (live cdfcd7f1 and a965e214 l.31-32)
            "_R5Eye",                                           // EyeCornea (Holly 5b, staged applied reference 0b5af7c9 l.15)
            "_HairWetDarken", "_HairWetSpecExpGain",            // AnisoHair (H2 2e124b5d; r5 clump 8295761a l.16-17). r2: _HairClump is NOT here: the wet driver writes it (see NeverWritten)
            "_N6SSS",                                           // HumanSkin: READ ONLY (the N6-path gate for the 4c values, a965e214 l.28)
        };
        public const int K_R5EYE_ON = 0;
        public static readonly string[] KeywordNames = { "_R5EYE_ON" };   // declared only by the KEYWORD variant d2292dc0 (01254ac7 l.15,36); the branch variant cd0306a6 declares none
        // Properties this applier must NEVER write (the wet-4e driver owns them, or they are shader constants). The test scans PropNames against this list.
        public static readonly string[] NeverWritten =
        {
            "_Wetness", "_WetAge", "_N6Wet", "_N6SmoothCap", "_Cutoff", "_G125WetAmount", "_G125WetPorousDarken", "_G125WetSmoothTarget", "_G125WetMaskMode", "_G125WetPorous",
            "_N6ThickFloor", "_N6ThickSel", "_BaseColor", "_BaseMap",
            "_HairClump",                                       // r2: owned by the wet driver (MPB, cap x hair ramp, 0 when dry); the shared material keeps its legacy 0
        };

        // ---- material classes, matched by EXACT material name (wet-4e WET-HOOK.md table + Athletes.cs:45 / :67) ---------------------------------------------
        public const int C_None = 0, C_OspreyHead = 1, C_Body = 2, C_Face125Skin = 3, C_Face125Eye = 4, C_Hair = 5, ClassCount = 6;
        public static readonly string[] ClassName = { "none", "OSPREY head", "body v5", "Face125 skin", "Face125 eye", "hair (OSPREY cards/cap)" };
        static readonly string[] BodyNames = { "INTERNAL_ONLY_mat_skierBase_Skin_v5_2k", "INTERNAL_ONLY_mat_skierBase_Skin_v5_1k", "INTERNAL_ONLY_mat_skierBase_Skin_v5_F_2k", "INTERNAL_ONLY_mat_skierBase_Skin_v5_F_1k" };   // Lids211.cs:161
        static readonly string[] HairNames = { "M_OSPREY_HairCards_Aniso6n", "M_OSPREY_HairCap_Aniso6n", "M_OSPREY_HairCap" };   // OspreyMH211.cs:652 / :639 / :119 (same set as wet-4e HairM)
        public static int ClassOf(string n)
        {
            if (n == null) return C_None;
            if (n == "M_OSPREY_Skin") return C_OspreyHead;                              // OspreyMH211.cs:55
            for (int i = 0; i < BodyNames.Length; i++) if (n == BodyNames[i]) return C_Body;
            if (n == "M_Face125_Male" || n == "M_Face125_Female") return C_Face125Skin; // Athletes.cs:45 ("M_Face125_" + tag)
            if (n == "M_Face125_Eye") return C_Face125Eye;                              // Athletes.cs:67 (both eyes, male and female)
            for (int i = 0; i < HairNames.Length; i++) if (n == HairNames[i]) return C_Hair;
            for (int i = 0; i < roleN; i++) if (n == roleNames[i]) return roleCls[i];       // r12-mhheads role seam (exact names, registered at boot / rebuild)
            return C_None;
        }

        // ---- r12-mhheads ROLE SEAM (Sol, Dec 4 2026; Holly 9:25 PM CT item 3: role-keyed material table instead of hard-coded Face125 names) -------------
        // SkiMhHeads12 registers the EXACT material names of a swapped MetaHuman head (materials.json, role -> names) at boot / SetAthlete. They map onto
        // EXISTING write sets only: skin -> C_Face125Skin (R4 only, never 4c; held by SkinHold), eye -> C_Face125Eye (5b, HasProperty gated), hair -> C_Hair
        // (statics legacy in r3). No new class, no new value, no per-frame work. A legacy name or a forbidden class is ignored. Empty = r3 behaviour exactly.
        static string[] roleNames = new string[0]; static int[] roleCls = new int[0]; static int roleN;
        public static int RoleMaterialCount { get { return roleN; } }
        public static void SetRoleMaterials(string[] names, int[] classes, int count)
        {
            if (roleNames.Length < count) { roleNames = new string[count]; roleCls = new int[count]; }
            roleN = 0;
            for (int i = 0; i < count; i++)
            {
                string n = names[i]; int c = classes[i];
                if (string.IsNullOrEmpty(n) || (c != C_Face125Skin && c != C_Face125Eye && c != C_Hair)) continue;
                int saved = roleN; roleN = 0; int legacy = ClassOf(n); roleN = saved;
                if (legacy != C_None) continue;                                                   // never re-class a legacy (OSPREY / body / Face125 / hair) name
                roleNames[roleN] = n; roleCls[roleN] = c; roleN++;
            }
        }
        public static void ClearRoleMaterials() { roleN = 0; }

        // ---- values and caps -------------------------------------------------------------------------------------------------------------------------------
        // R4 SSS. Justin HU-1 sec 1e/1f (JUSTIN-RULINGS-HU-1.md l.39-65) and Holly APPLY.md l.26-33: PC High Mix 0.15 / ShadowTint 0.25, PC Med Mix 0.15 / ShadowTint 0.
        public const float R4MixStart = 0.15f;          // JUSTIN-RULINGS-HU-1.md l.52 + l.53 ("start Mix 0.15 / tint .25 on all skin materials")
        public const float R4TintHigh = 0.25f;          // l.62 (PC High) ; shader default _R4SSSShadowTint 0.25 (a965e214 l.48)
        public const float R4TintMed = 0f;              // l.63 (PC Med: no penumbra bleed)
        public const float R4MixLadderMax = 0.25f;      // l.53 ladder top for face + neck by eye ("hard ceiling 0.35" is not reachable from here); head 1.193 / nose-ear 1.252
        public const float R4TintMax = 0.25f;           // l.52 "ShadowTint .25" is the cap in every sweep row
        // 4c. Holly 4c-translucency/README.md l.21-22 (values), Justin justin/huge-update/JUSTIN-HOLLY-4C-5B-RULINGS.md l.7 (ACCEPT; ear 1.21 / body 1.16 on paper), l.8 (V3 opt-in, not applied: TIERAPPLIER.md section 6 #1).
        public const float TintR = 1.00f, TintG = 0.70f, TintB = 0.55f;   // OSPREY head + OSPREY6d2n body (was 1.00, 0.45, 0.32)
        public const float HeadGain = 0.25f;                              // OSPREY head ears (was 0.45). Body gain 0.45 UNCHANGED = not written.
        // Caps = the accepted values are the limit (a lower tint G/B reads rustier, a higher gain glows more): G >= 0.70, B >= 0.55, head gain <= 0.25.
        public const float TintGMin = 0.70f, TintBMin = 0.55f, HeadGainMax = 0.25f;
        // Hair. Holly WET-EVENT-INTERFACE.md l.43-44 (static per-tier table) + r5 README l.56 (clump on: 0.941) + README l.24 (rebalance D / (1 - 0.5 x 0.30)).
        public const float ClumpRebalanceDiv = 0.85f;   // 1 - 0.5 x _HairClumpGapDark 0.30 (README l.24); 0.80 / 0.85 = 0.941 (README l.56)
        // Shader ranges (clamps): _HairWetDarken Range(0.5,1), _HairWetSpecExpGain Range(0,2) (AnisoHair applied ref l.16-17), _HairClump Range(0,1) (l.19).
        public const float DarkenMin = 0.5f, DarkenMax = 1f, GainMin = 0f, GainMax = 2f;
        // r3 (Justin 9:13 PM CT option B, Holly 9:14 PM CT agrees, option C not OK and deferred past r12): hair statics are FULLY LEGACY on every tier.
        // At the idle hair _Wetness 0.42 a static darken / gain is NOT bit-identical to legacy (the shader scales them by _Wetness, which is 0.42 and not 0 when dry),
        // so they are not written at all. The value table in HairStatic() is kept for a later release. ONE-LINE SWITCH to put PC-H/M statics back: set HairStaticsPcHM to true
        // (still also requires WET4E and PC Med/High). They are written only while HairStaticsOn is true.
        public const bool HairStaticsPcHM = false;

        public static float Clamp(float v, float lo, float hi) { if (float.IsNaN(v)) return lo; return v < lo ? lo : (v > hi ? hi : v); }
        public static float ClampR4Mix(float v) { return Clamp(v, 0f, R4MixLadderMax); }
        public static float ClampR4Tint(float v) { return Clamp(v, 0f, R4TintMax); }
        public static float ClampTintG(float v) { return Clamp(v, TintGMin, 1f); }
        public static float ClampTintB(float v) { return Clamp(v, TintBMin, 1f); }
        public static float ClampHeadGain(float v) { return Clamp(v, 0f, HeadGainMax); }
        public static float ClampDarken(float v) { return Clamp(v, DarkenMin, DarkenMax); }
        public static float ClampGain(float v) { return Clamp(v, GainMin, GainMax); }

        /// <summary>Hair statics value table (kept, not written in r3). PC = Holly's PC row (0.80 / 0.5; the clump rebalance to 0.941 is applied in Compute when HairStaticsOn);
        /// phones / WebGL = legacy 1 / 0. Which tiers WRITE them is Plan.HairStaticsOn, which is false on every tier while HairStaticsPcHM is false
        /// (Justin 9:13 PM CT option B; Holly 9:14 PM CT).</summary>
        public static void HairStatic(int platform, int preset, out float darken, out float gain)
        {
            if (platform == PC) { darken = 0.80f; gain = 0.5f; return; }   // the PC row; whether it is WRITTEN is the policy gate Plan.HairStaticsOn (off in r3)
            darken = 1f; gain = 0f;   // phones, WebGL, unknown: legacy
        }

        // ---- plan -----------------------------------------------------------------------------------------------------------------------------------------
        public const byte KFloat = 1, KVector = 2, KKeyword = 3;   // KVector: a colour property written RAW with SetVector (Holly 8:52 PM CT: SetColor would linear-convert it in this Linear project)
        public struct Write { public int Prop; public byte Kind; public float X, Y, Z; public bool NeedsN6; }

        public sealed class Plan
        {
            public int Platform = Unknown, Preset = -1; public bool Master = true;
            public int R4, Trans, Eyes, Clump; public bool Wet4e;
            public float R4Mix, R4Tint, TintG, TintB, HeadGain, Darken, Gain;
            public bool Any { get { return R4 != 0 || Trans != 0 || Eyes != 0 || HairStaticsOn; } }   // Clump is not a material write; it only arms the driver
            public bool Valid;   // false = master off or unknown platform / preset
            public bool HairStaticsOn { get { return Valid && HairStaticsPcHM && Wet4e && Platform == PC && Preset >= Med && Preset <= High; } }
            /// <summary>The clump strength the wet driver may reach (WetnessCore.HairClumpCap): 1 when the HAIRCLUMP key is on, else 0. The applier writes NO _HairClump to any material.</summary>
            public float ClumpCap { get { return Valid && Clump != 0 ? 1f : 0f; } }
            public int Signature { get { return (Master ? 1 : 0) | R4 << 1 | Trans << 2 | Eyes << 3 | Clump << 4 | (Wet4e ? 1 : 0) << 5 | (Platform + 1) << 6 | (Preset + 1) << 9; } }

            /// <summary>Fill buf with the writes for one material class. Returns the count (0 = leave the material exactly as it is).</summary>
            public int Writes(int cls, Write[] buf)
            {
                int n = 0;
                switch (cls)
                {
                    case C_OspreyHead:
                    case C_Body:
                    case C_Face125Skin:
                        if (R4 != 0)
                        {
                            buf[n++] = new Write { Prop = P_R4SSS, Kind = KFloat, X = 1f };
                            buf[n++] = new Write { Prop = P_R4MIX, Kind = KFloat, X = R4Mix };
                            buf[n++] = new Write { Prop = P_R4TINT, Kind = KFloat, X = R4Tint };
                        }
                        if (Trans != 0 && cls != C_Face125Skin)   // Face125 stays legacy (Justin 4C-5B-RULINGS l.10: scalp band only reaches 1.41, no scalp G=0 mask delivered)
                        {
                            buf[n++] = new Write { Prop = P_N6TINT, Kind = KVector, X = TintR, Y = TintG, Z = TintB, NeedsN6 = true };
                            if (cls == C_OspreyHead) buf[n++] = new Write { Prop = P_N6GAIN, Kind = KFloat, X = HeadGain, NeedsN6 = true };
                        }
                        break;
                    case C_Face125Eye:
                        if (Eyes != 0)
                        {
                            buf[n++] = new Write { Prop = P_R5EYE, Kind = KFloat, X = 1f };
                            buf[n++] = new Write { Prop = K_R5EYE_ON, Kind = KKeyword, X = 1f };   // only if the shader declares it (applier checks)
                        }
                        break;
                    case C_Hair:
                        if (HairStaticsOn)
                        {
                            buf[n++] = new Write { Prop = P_HAIRDARKEN, Kind = KFloat, X = Darken };
                            buf[n++] = new Write { Prop = P_HAIRGAIN, Kind = KFloat, X = Gain };
                        }
                        // r2: NO _HairClump write here. Clump = WetnessCore.HairClumpCap (armed by the applier from ClumpCap); the wet driver writes cap x hair ramp while wet.
                        break;
                }
                return n;
            }
        }

        public static int ParseExplicit(string env, string arg)
        {
            string v = arg != null ? (arg.Length == 0 ? "1" : arg) : env;   // URL / CLI beats env; bare "?key" = on (same order as SkiR12Defaults.Pick)
            if (string.IsNullOrEmpty(v)) return -1;
            return IsOff(v) ? 0 : 1;
        }
        public static bool IsOff(string s) { return s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase); }

        /// <summary>Read the explicit overrides once. ex[0..3] = the four keys, ex[4] = WET4E. -1 = nothing explicit.</summary>
        public static void ReadExplicit(Func<string, string> env, Func<string, string> args, int[] ex)
        {
            for (int k = 0; k < Count; k++) ex[k] = ParseExplicit(env(Env[k]), args != null ? args(Arg[k]) : null);
            ex[ExplicitWet4e] = ParseExplicit(env("SKIVIEW_WET4E"), args != null ? args("wet4e") : null);
        }

        /// <summary>Pure. master false (SKIVIEW_R12DEFAULTS=0) or an unknown platform / preset = everything legacy (all zero). Fills p in place (no allocation).</summary>
        public static void Compute(Plan p, int platform, int preset, bool master, int[] ex)
        {
            p.Platform = platform; p.Preset = preset; p.Master = master; p.Valid = false;
            p.R4 = p.Trans = p.Eyes = p.Clump = 0; p.Wet4e = false; p.R4Mix = p.R4Tint = 0f; p.TintG = TintGMin; p.TintB = TintBMin; p.HeadGain = HeadGainMax; p.Darken = 1f; p.Gain = 0f;
            if (!master || platform < Android || platform > WebGL || preset < Low || preset > High) return;
            p.Valid = true;
            for (int k = 0; k < Count; k++)
            {
                int v = Default(k, platform, preset); if (ex[k] >= 0) v = ex[k];
                if (k == R4SSS) p.R4 = v; else if (k == TRANS4C) p.Trans = v; else if (k == EYES5B) p.Eyes = v; else p.Clump = v;
            }
            int w = SkiR12Defaults.Default(SkiR12Defaults.WET4E, platform, preset); if (ex[ExplicitWet4e] >= 0) w = ex[ExplicitWet4e];
            p.Wet4e = w != 0;
            // R4: nominal start values; PC Med has no penumbra bleed. A QA-forced R4 on any other tier uses the capped start (Mix 0.15 / tint 0.25: JUSTIN-RULINGS-HU-1.md l.52).
            p.R4Mix = ClampR4Mix(R4MixStart);
            p.R4Tint = ClampR4Tint(platform == PC && preset == Med ? R4TintMed : R4TintHigh);
            p.TintG = ClampTintG(TintG); p.TintB = ClampTintB(TintB); p.HeadGain = ClampHeadGain(HeadGain);
            // r3: Darken/Gain stay legacy 1/0 unless HairStaticsOn (so the log and the plan match what is written). The value table is still computed when the switch is on.
            if (p.HairStaticsOn)
            {
                float d, g; HairStatic(platform, preset, out d, out g);
                if (p.Clump != 0) d = (float)Math.Round(d / ClumpRebalanceDiv, 3);   // 0.80 -> 0.941 (Holly r5 README l.56) when the clump is armed
                p.Darken = ClampDarken(d); p.Gain = ClampGain(g);
            }
        }
    }
}
