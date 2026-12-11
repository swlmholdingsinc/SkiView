// STAGED, NOT APPLIED. r12 tier / platform defaults (Sol, Fri Dec 4 2026; Karthik 7:58 PM CT, "to unload Diego").
// Source of truth: justin/huge-update/r12/JUSTIN-R12-DEFAULT-ON-TABLE.md (md5 52788ff6d5c0d265c43566fbce15d664, section B),
// plus the newer JUSTIN-MOTION2-R12.md (md5 2e81ffce26079c57b66b1ebb104e95d9, 7:58 PM: SKIVIEW_MOTION2 ON on every tier).
// Pure C# (no UnityEngine) so the box tests run it on .NET. The Unity glue (platform, preset, URL / CLI args) is in SkiFeatureFlags.R12Boot().
//
// Resolution, once per process (cached; no per-frame work, no allocation after the first read):
//   1. Master switch SKIVIEW_R12DEFAULTS (env) or ?r12defaults= (URL / CLI): "0" / "off" / "false" = LEGACY. Resolve() then returns -1 and
//      every reader runs its own pre-r12 code (bit-exact legacy, by construction). Nothing is injected.
//   2. Otherwise: r12 table cell for this platform x preset  <  explicit env SKIVIEW_<KEY>  <  URL / CLI ?<key>=.
//      Boolean flags (everything except TIERLOOK): "0" / "off" / "false" (any case) forces OFF; any other explicit value forces ON.
//      TIERLOOK is an enum, not a boolean (Karthik 8:28 PM CT ruling (d)): "1" / "on" / "full" = FULL (1), "2" / "lean" = LEAN (2),
//      "0" / "off" / "false" (any case) or any other value ("yes", "true", "3", "ON", ...) = legacy/off (0), same as W1CutTierLook.Parse.
//   3. Platform or preset unknown (pure .NET tests, an unlisted platform, or a read before Boot): every table cell counts as 0 (legacy default).
// Readers that only read the env ("1" / "on") and are not ours (Colin O15.1 backlit, Diego Gear125 G125WET, Mamta's What's New default gate)
// follow the same values because Boot() writes the resolved value into the process env before the first scene loads ("1" / "2" / "0"),
// only where the env does not already say the same thing. Every injected-only flag is 0 on phone and WebGL in this table, so injection is
// only exercised on Standalone.
using System;

namespace SkiView
{
    public static class SkiR12Defaults
    {
        public const int W1CUT = 0, W1CUT_BACKLIT = 1, TIERLOOK = 2, WET4E = 3, G125WET = 4, MOTION2 = 5, Count = 6;
        public const int Android = 0, IOS = 1, PC = 2, WebGL = 3, Unknown = -1;   // PC = Standalone (and the Editor)
        public const int Low = 0, Med = 1, High = 2;                              // = (int)SkiViewQuality.Preset
        public const string MasterEnv = "SKIVIEW_R12DEFAULTS", MasterArg = "r12defaults";
        public static readonly string[] Env = { "SKIVIEW_W1CUT", "SKIVIEW_W1CUT_BACKLIT", "SKIVIEW_TIERLOOK", "SKIVIEW_WET4E", "SKIVIEW_G125WET", "SKIVIEW_MOTION2" };
        public static readonly string[] Arg = { "w1cut", "w1cut_backlit", "tierlook", "wet4e", "g125wet", "motion2" };

        // r12 defaults. ONE LINE PER FLAG; to turn a flag off on one tier, set that cell to 0 (one-line change).
        // 0 = off (legacy), 1 = on (TIERLOOK: 1 = FULL, 2 = LEAN). Phone-H/M/L = Android and iOS at preset High/Med/Low. WebGL: one column in the table, all presets.
        static readonly byte[] Table =
        {
        //  Android   iOS       PC        WebGL
        //  L  M  H   L  M  H   L  M  H   L  M  H
            0, 0, 0,  0, 0, 0,  1, 1, 1,  0, 0, 0,   // W1CUT          table row SKIVIEW_W1CUT=1 (SkiAudio v3 rides it). Ph-H/M "ON+" (only if Mateo's p95 in budget) -> 0, conservative
            0, 0, 0,  0, 0, 0,  0, 1, 1,  0, 0, 0,   // W1CUT_BACKLIT  table row SKIVIEW_W1CUT_BACKLIT=1 (O15.1, Justin 7:44 PM). PC-L "L++" = Justin's default L
            0, 0, 0,  0, 0, 0,  0, 0, 0,  0, 0, 0,   // TIERLOOK       no row and no FULL/LEAN choice in the table ("TIERLOOK if applied") -> 0, conservative
            0, 0, 0,  0, 0, 0,  1, 1, 1,  0, 0, 0,   // WET4E          table row "SKIVIEW_WET4E + G125WET (LOD0 only)"; phones "-" -> 0
            0, 0, 0,  0, 0, 0,  1, 1, 1,  0, 0, 0,   // G125WET        same table row as WET4E
            1, 1, 1,  1, 1, 1,  1, 1, 1,  1, 1, 1,   // MOTION2        JUSTIN-MOTION2-R12.md (7:58 PM, newer than the table): ON on every tier
        };

        static bool resolved, master = true, bootedLate;
        static int plat = Unknown, tier = -1, injectedMask;
        static readonly int[] val = new int[Count];
        static Func<string, string> args;

        /// <summary>The table cell (no env, no args, no master). Unknown platform / preset = 0.</summary>
        public static int Default(int key, int platform, int preset)
        {
            if (key < 0 || key >= Count || platform < Android || platform > WebGL || preset < Low || preset > High) return 0;
            return Table[key * 12 + platform * 3 + preset];
        }

        /// <summary>Resolved value: -1 = master off (the caller runs its legacy code), 0 = off, 1 = on, 2 = TIERLOOK LEAN. Cached.</summary>
        public static int Resolve(int key) { if (!resolved) Init(); return master ? val[key] : -1; }
        public static bool Master { get { if (!resolved) Init(); return master; } }
        public static int Platform => plat;
        public static int Preset => tier;
        public static int InjectedMask => injectedMask;
        public static bool ResolvedBeforeBoot => bootedLate;

        /// <summary>Called once by SkiFeatureFlags.R12Boot() (BeforeSceneLoad). argSource returns the URL / CLI value or null.</summary>
        public static void Boot(int platform, int preset, Func<string, string> argSource)
        {
            if (resolved) { bootedLate = true; return; }   // something read before boot: keep what it saw (deterministic), the glue logs it
            plat = platform; tier = preset; args = argSource;
            Init();
            Inject();
        }

        static void Init()
        {
            resolved = true;
            string m = Pick(Environment.GetEnvironmentVariable(MasterEnv), MasterArg);
            master = m == null || !IsOff(m);
            for (int k = 0; k < Count; k++)
            {
                int v = Default(k, plat, tier);
                string e = Pick(Environment.GetEnvironmentVariable(Env[k]), Arg[k]);
                if (!string.IsNullOrEmpty(e)) v = Explicit(k, e);
                val[k] = v;
            }
        }
        static string Pick(string env, string argKey)
        {
            string a = args != null ? args(argKey) : null;   // URL / CLI beats env (same order as SkiFeatureFlags.Read)
            return a != null ? (a.Length == 0 ? "1" : a) : env;   // bare "?motion2" = on
        }

        public static bool IsBoolean(int key) { return key != TIERLOOK; }   // TIERLOOK is the only enum; the rest are on/off
        public static bool IsOff(string s)
        {
            return s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase);
        }
        /// <summary>Parse an explicit env / URL / CLI value. Boolean: 0/off/false = 0, anything else = 1.
        /// TIERLOOK (enum): 1/on/full = 1 FULL, 2/lean = 2 LEAN, 0/off/false or any other string = 0 (legacy). Case-sensitive on the on-values, matching W1CutTierLook.Parse.</summary>
        public static int Explicit(int key, string s)
        {
            if (IsOff(s)) return 0;
            if (key == TIERLOOK)
            {
                if (s == "1" || s == "on" || s == "full") return 1;
                if (s == "2" || s == "lean") return 2;
                return 0;   // invalid (yes, true, 3, ON, LEAN, FULL, ...) = legacy/off, as before
            }
            return 1;
        }

        static void Inject()
        {
            if (!master) return;
            for (int k = 0; k < Count; k++)
            {
                string e = Environment.GetEnvironmentVariable(Env[k]);
                int v = val[k];
                string want;
                if (v == 0) { if (string.IsNullOrEmpty(e) || IsOff(e)) continue; want = "0"; }
                else { want = v == 2 ? "2" : "1"; if (e == want) continue; }
                try { Environment.SetEnvironmentVariable(Env[k], want); injectedMask |= 1 << k; } catch (Exception) { }   // a platform without a writable env keeps its env
            }
        }

        /// <summary>What's New row gate (Mamta's SkiViewUI.WhatsNewGate; HOOKS.md step 4). Known r12 keys use the resolved value;
        /// master off or an unknown key = the legacy default gate (env "1" / "on", trimmed, any case). Fail closed.</summary>
        public static bool Gate(string flag)
        {
            if (string.IsNullOrEmpty(flag)) return false;
            if (Master) for (int k = 0; k < Count; k++) if (string.Equals(flag, Env[k], StringComparison.Ordinal)) return val[k] != 0;
            var v = Environment.GetEnvironmentVariable(flag);
            if (string.IsNullOrEmpty(v)) return false; v = v.Trim();
            return v == "1" || string.Equals(v, "on", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>One boot log line (allocates once, at boot only).</summary>
        public static string Describe()
        {
            if (!resolved) Init();
            var sb = new System.Text.StringBuilder("r12 defaults ");
            sb.Append(master ? "master=on" : "master=OFF (legacy)").Append(" platform=").Append(plat).Append(" preset=").Append(tier);
            for (int k = 0; k < Count; k++) sb.Append(' ').Append(Arg[k]).Append('=').Append(master ? val[k].ToString() : "legacy");
            if (injectedMask != 0) sb.Append(" injectedMask=").Append(injectedMask);
            if (bootedLate) sb.Append(" WARNING resolved-before-boot (table defaults not applied)");
            return sb.ToString();
        }

        /// <summary>Box tests only (the readers' own test-reset hooks call it): re-read env / args / master with the same platform and preset. No injection.</summary>
        public static void Reread() { if (resolved) Init(); }
        /// <summary>Box tests only.</summary>
        public static void ResetForTests() { resolved = false; master = true; bootedLate = false; plat = Unknown; tier = -1; injectedMask = 0; args = null; for (int k = 0; k < Count; k++) val[k] = 0; }
    }
}
