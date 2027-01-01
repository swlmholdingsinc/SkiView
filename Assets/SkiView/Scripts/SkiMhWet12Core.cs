// r2 PROPOSAL (Colin Reid, Sat Dec 5 2026), STAGED AS A FILE ONLY. PURE logic (no UnityEngine) for the head + body wet-parity pair.
// Justin 12:10 AM CT: "_N6 is allowed only with a real wetness mask driven by WET4E, with the V5 roster bodies opted in on the same path together."
// Karthik: every roster V5 body, behind R12DEFAULTS, 0 = legacy for head AND body.
// The pair is ONE switch: the MetaHuman head and the V5 body either both stay on the legacy path, or both take the _N6 wet terms with the SAME mask
// channel (R = wet film, painted) driven by the SAME WET4E driver (WetnessDriver.Classify KHead / KBody, which only touches a material whose _N6Wet > 0.5).
// Nothing here reads smoothness. Fail-closed: any missing piece (master off, WET4E off, SKIN6N off, no wet mask texture) = legacy for both.
namespace SkiView
{
    public static class SkiMhWet12Core
    {
        public const int ScopeShownHeadOnly = 0, ScopeAllRosterBodies = 1;
        /// <summary>Karthik 12:10 AM: "opt EVERY roster V5 body". ScopeShownHeadOnly would opt a body in only while a MetaHuman head is on it (no Face125 + _N6 body seam);
        /// flip this one constant to get that. Flagged for Karthik in the r2 notes.</summary>
        public const int BodyScope = ScopeAllRosterBodies;

        /// <summary>Body skin mask with the painted wet-film R channel (Holly 6d2n v4e: R = wet film, G = thickness, B = cavity x AO, A = smoothness). First hit wins.
        /// The roster-specific one is what Holly should ship (same G/B/A as the body's current MaskMS, only R added); the OSPREY6d2n body map is the only R-wet body mask on the box today.</summary>
        public static readonly string[] BodyWetMaskRes = { "MHHeads12/Body/T_V5_Body_MaskMS_WET12_2k", "OSPREY211/T_SkiView_V3skier_Skin_MaskMS_OSPREY6d2n_2k" };

        /// <summary>True when the bound mask is in the _N6 layout (R = wet film, G = thickness, B = cavity x AO, A = smoothness).
        /// WET12 (Holly's __n6layout_ALT) and the OSPREY6d2n fallback both are. The live V5 cavAO pack (R = cavity, B ~ 0) is not.</summary>
        public static bool MaskNameIsN6Layout(string name)
        {
            return name != null && (name.IndexOf("WET12", System.StringComparison.Ordinal) >= 0 || name.IndexOf("OSPREY6d2n", System.StringComparison.Ordinal) >= 0);
        }

        public const string BodyRendererPrefix = "INTERNAL_ONLY_125_Body_LOD";     // WetnessDriver.BodyR is exactly ..._LOD0; every LOD is opted in so a LOD switch never changes the look
        public const string BodyMatToken = "mat_skierBase_Skin_v5";                // WetnessDriver.BodyM: INTERNAL_ONLY_mat_skierBase_Skin_v5_{2k,1k,F_2k,F_1k}
        public const string HumanSkinShader = "SkiView/HumanSkin";

        public const byte Off = 0, On = 1, WhyMasterOff = 2, WhyWet4eOff = 3, WhySkin6nOff = 4, WhyNoMask = 5;
        public static readonly string[] WhyName = { "off", "on", "master off (R12DEFAULTS=0): legacy head + body", "WET4E off: legacy head + body", "SKIVIEW_SKIN6N=0: legacy head + body", "no wet mask texture: legacy head + body (fail closed)" };

        /// <summary>The single pair decision. Everything must be true; otherwise legacy for both head and body.</summary>
        public static byte Decide(bool master, bool wet4eOn, bool skin6nOn, bool maskPresent)
        {
            if (!master) return WhyMasterOff;
            if (!wet4eOn) return WhyWet4eOff;
            if (!skin6nOn) return WhySkin6nOff;
            if (!maskPresent) return WhyNoMask;
            return On;
        }
        public static bool PairOn(bool master, bool wet4eOn, bool skin6nOn, bool maskPresent) { return Decide(master, wet4eOn, skin6nOn, maskPresent) == On; }

        /// <summary>Does this body take the _N6 wet terms? OSPREY has its own path (Body6n) and is never touched here.</summary>
        public static bool BodyShouldOptIn(bool pairOn, int scope, bool mhHeadShown, bool ospreyBody)
        {
            if (!pairOn || ospreyBody) return false;
            return scope == ScopeAllRosterBodies || mhHeadShown;
        }
        public static bool IsBodyRenderer(string name) { return name != null && name.StartsWith(BodyRendererPrefix, System.StringComparison.Ordinal); }
        public static bool IsBodyMaterial(string name, string shader) { return name != null && shader == HumanSkinShader && name.IndexOf(BodyMatToken, System.StringComparison.Ordinal) >= 0; }

        /// <summary>The head's _N6 wet float: 1 only inside the pair, else 0 (legacy). Holly's manifest ships _N6Wet=1, which is the rejected A-channel path; the glue overrides it.</summary>
        public static float HeadN6Wet(bool pairOn) { return pairOn ? 1f : 0f; }
        public static string StateLine(byte why, int scope) { return "r12 wetpair " + (why == On ? "ON" : "OFF") + " (" + WhyName[why] + ") bodyScope=" + (scope == ScopeAllRosterBodies ? "allRosterBodies" : "shownHeadOnly") + " mask=R-wet-film driver=WET4E"; }
    }
}
