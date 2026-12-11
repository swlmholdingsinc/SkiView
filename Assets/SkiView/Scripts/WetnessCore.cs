// SOL wet-4e (Justin ranked list 4e, "wetness that persists after falls"): PURE envelope + caps, no UnityEngine, deterministic.
// STAGED, NOT APPLIED. Observe-only: it is fed SkiViewEvents (API v2, events-v2) and returns numbers; it never touches the sim.
// Sources: H = Holly huge-update-r4/spec/WET-EVENT-INTERFACE.md (91d6aac4) — supersedes the wave2 numbers for idle/peak/hair.
//          Hw = wave2-faces-roster/01-FACIAL-PERFORMANCE-AND-WETAGE-SPEC.md 2.2 (47e165e5) — fade-window TIMES only (6 s / 10 s), remapped.
//          N = Nora gear-wet v1.3 (f9e6d302) + capture plan 8c4bede6. J = Justin paper ruling 7:10 PM CT + JUSTIN-RULINGS-HU-1.md §3.
//          K = Karthik 7:09 / Widen 7:10 PM CT. PROPOSED = no sourced number; named so it can be replaced.
using System;

namespace SkiView
{
    /// <summary>Hard caps from Justin's 7:10 PM CT paper ruling (confirmed). Mapping functions clamp to these.</summary>
    public static class WetCaps
    {
        public const float SkinGlossMax = 0.93f;        // J confirmed: skin gloss <= 0.93, may only be lowered
        public const float HairCutoff = 0.35f;          // J / H 9ab9fb7f: hair card cutoff (never driven by this file)
        public const float ShortsDarkenMin = 0.50f;     // J confirmed: shorts darken x0.5-0.6
        public const float ShortsDarkenMax = 0.60f;
        public const float ShortsSmoothMax = 0.35f;     // J confirmed: wet smooth 0.25, max 0.35
        public const float VestSmoothMax = 0.60f;       // J confirmed: vest cap 0.60, NEVER 0.92-0.96
        public const float GloveSmoothMax = 0.50f;      // J confirmed: palm wet cap 0.50 (driver does not write glove smooth; see WetnessDriver)
        public const float SkinWetnessMax = 1.0f;
        public static float Clamp(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }
        public static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }
        public static float Lerp(float a, float b, float u) { return a + (b - a) * u; }
        public static float Saturate(float v) { return Clamp01(v); }
    }

    /// <summary>Envelope state machine: Attack -> Hold -> Dry-out. Skin, hair and gear have separate dry-out curves. Hair does not follow the skin curve (Holly 91d6aac4 §2).</summary>
    public sealed class WetnessCore
    {
        // ---- envelope timing -------------------------------------------------------------------------------------------------------------
        /// <summary>PROPOSED (H sets the film at the hit, t0). Linear ramp to peak over 0.35 s, about the water impact after the Fall event, so the film does not pop in the air.</summary>
        public const float AttackS = 0.35f;
        /// <summary>PROPOSED: peak held while the skier is in the water after a fall, = SkiViewGame.fallDuration 3.4 s less the attack.</summary>
        public const float HoldS = 3.05f;
        /// <summary>Fade-window TIMES from Hw §2.2 (1.0 at 0 s, 0.30 at 6 s, 0 at 10 s), measured from the end of the hold. VALUES are remapped: envelope 1 -> peak, envelope 0 -> exactly idle (never to a written 0). H 91d6aac4 does not give new OSPREY _Wetness decay knots (the shader fades the body via _WetAge; w decays to idle after the fade window).</summary>
        public static readonly float[] SkinT = { 0f, 6f, 10f };
        public static readonly float[] SkinV = { 1f, 0.30f, 0f };
        /// <summary>NAMED knots, PROPOSED until Nora's capture plan 8c4bede6 (0 s / 30 s / 2 min / 5 min) replaces the curve. Nora and Justin both OK to stage.</summary>
        public const float GearDryHalfS = 30f;
        public const float GearDryOutS = 120f;
        public static readonly float[] GearT = { 0f, GearDryHalfS, GearDryOutS };
        public static readonly float[] GearV = { 1f, 0.5f, 0f };
        /// <summary>H 91d6aac4 §2: hair _Wetness = idle + (w - idle) * lerp(1, 0.25, saturate(age / 20 s)). Age starts at the hit.</summary>
        public const float HairFadeS = 20f;
        public const float HairWetTail = 0.25f;
        /// <summary>PROPOSED: after the 20 s hair window, w decays to idle over this tail so hair returns to exactly idle with no pop. H says "then back to exactly idle" but does not give the tail length.</summary>
        public const float HairDryTailS = 10f;

        // ---- event levels (which events start a wet pulse) -------------------------------------------------------------------------------
        /// <summary>K + J: Fall = full pulse.</summary>
        public static float LevelFall = 1f;
        /// <summary>Karthik Widen 7:10 PM CT, Justin approved HandleRelease=1. Single named constant: flip to 0 to narrow, to 1 to widen. Land and WakePop stay 0.</summary>
        public static float LevelHandleRelease = 1f;
        /// <summary>OFF (0). A jump Land would re-wet on every landing. K + J: stay 0.</summary>
        public static float LevelLand = 0f;
        /// <summary>OFF (0). Would keep the skier at peak all run. K + J: stay 0. Trick WakePop never wets (driver requires Src == Sim even if this is raised).</summary>
        public static float LevelWakePop = 0f;

        // ---- value mapping (idle / peak) ------------------------------------------------------------------------------------------------
        /// <summary>H 91d6aac4 §1: OSPREY skin idle = today's Skin6nWetBase 0.60. Peak 1.00. Never below idle, never written to 0. The live legacy value is the idle floor.</summary>
        public const float SkinIdle = 0.60f;
        public const float SkinPeak = 1.00f;
        /// <summary>H 91d6aac4 §1: Hair125 / OSPREY hair cards and cap idle 0.42, peak 1.00.</summary>
        public const float HairIdle = 0.42f;
        public const float HairPeak = 1.00f;
        public const float ShortsDarken = 0.55f;        // J confirmed 7:10 PM CT
        public const float ShortsSmooth = 0.25f;        // J confirmed
        public const float VestSmooth = 0.50f;          // J confirmed: start 0.50, hard cap 0.60
        public const float VestDarken = 1.0f;           // identity: vest is not porous (N mode 0, _G125WetPorous 0); never a wetsuit read
        public const float GloveSmooth = 0.40f;         // J confirmed palm value; the driver does not write it (H3 mode 1 does not gate smoothness by G)
        public const float GloveDarken = 1.0f;          // N: glove back never darkens (porous selector); identity here too

        // ---- state ---------------------------------------------------------------------------------------------------------------------
        public const int Idle = 0, Attack = 1, Hold = 2, Dry = 3;
        public int Phase;
        public float Skin01, Hair01, Gear01;   // current envelopes, 0..1
        public float DryAge;                   // seconds since the end of the hold (0 while attack/hold)
        public float EventAge;                 // seconds since the accepted pulse (0 at the hit; H: age += dt)
        float t0Skin, t0Hair, t0Gear, pkSkin, pkHair, pkGear, pt;
        public int Hits;

        public void Reset()
        {
            Phase = Idle; Skin01 = Hair01 = Gear01 = 0f; DryAge = 0f; EventAge = 0f;
            t0Skin = t0Hair = t0Gear = pkSkin = pkHair = pkGear = pt = 0f; Hits = 0;
        }

        public static float Curve(float[] t, float[] v, float a)
        {
            if (a <= t[0]) return v[0];
            for (int i = 1; i < t.Length; i++)
                if (a <= t[i]) { float u = (a - t[i - 1]) / (t[i] - t[i - 1]); return v[i - 1] + (v[i] - v[i - 1]) * u; }
            return v[v.Length - 1];
        }

        /// <summary>A wet pulse of the given level (0..1). A pulse that cannot raise any envelope is ignored. Restarts Attack from the current envelope. EventAge returns to 0 (H: age = 0 at the hit).</summary>
        public bool Pulse(float level)
        {
            level = WetCaps.Clamp01(level);
            if (level <= 0f) return false;
            if (level <= Skin01 && level <= Hair01 && level <= Gear01) return false;
            t0Skin = Skin01; t0Hair = Hair01; t0Gear = Gear01;
            pkSkin = Skin01 > level ? Skin01 : level; pkHair = Hair01 > level ? Hair01 : level; pkGear = Gear01 > level ? Gear01 : level;
            Phase = Attack; pt = 0f; DryAge = 0f; EventAge = 0f; Hits++;
            return true;
        }

        /// <summary>Advance by dt seconds (caller clamps dt). Deterministic: same dt sequence, same result.</summary>
        public void Step(float dt)
        {
            if (dt <= 0f || Phase == Idle) return;
            EventAge += dt;
            float rem = dt;
            while (rem > 0f && Phase != Idle)
            {
                if (Phase == Attack)
                {
                    float need = AttackS - pt;
                    if (rem < need) { pt += rem; rem = 0f; }
                    else { rem -= need; pt = 0f; Phase = Hold; }
                    float u = Phase == Attack ? pt / AttackS : 1f;
                    Skin01 = t0Skin + (pkSkin - t0Skin) * u; Hair01 = t0Hair + (pkHair - t0Hair) * u; Gear01 = t0Gear + (pkGear - t0Gear) * u;
                }
                else if (Phase == Hold)
                {
                    Skin01 = pkSkin; Hair01 = pkHair; Gear01 = pkGear;
                    float need = HoldS - pt;
                    if (rem < need) { pt += rem; rem = 0f; }
                    else { rem -= need; pt = 0f; Phase = Dry; DryAge = 0f; }
                }
                else
                {
                    DryAge += rem; rem = 0f;
                    Skin01 = pkSkin * Curve(SkinT, SkinV, DryAge);
                    Gear01 = pkGear * Curve(GearT, GearV, DryAge);
                    if (EventAge <= HairFadeS) Hair01 = pkHair;
                    else Hair01 = pkHair * WetCaps.Clamp01(1f - (EventAge - HairFadeS) / HairDryTailS);
                    if (DryAge >= GearT[GearT.Length - 1] && DryAge >= SkinT[SkinT.Length - 1] && EventAge >= HairFadeS + HairDryTailS)
                    { Phase = Idle; Skin01 = Hair01 = Gear01 = 0f; }
                }
            }
            Skin01 = WetCaps.Clamp01(Skin01); Hair01 = WetCaps.Clamp01(Hair01); Gear01 = WetCaps.Clamp01(Gear01);
        }

        // ---- pure value mapping (every output passes through the caps; never below the live idle) ---------------------------------------
        /// <summary>Idle + (peak - idle) * envelope. Floor is the live legacy (today's look). Never below idle, never forced to 0.</summary>
        public static float SkinWetness(float legacy, float e)
        {
            float idle = legacy;
            float lift = SkinPeak > idle ? SkinPeak - idle : 0f;
            float w = idle + lift * WetCaps.Clamp01(e);
            if (w < idle) w = idle;   // never below idle (the live look)
            if (w > WetCaps.SkinWetnessMax && idle <= WetCaps.SkinWetnessMax) w = WetCaps.SkinWetnessMax;
            return w;
        }
        /// <summary>H §2: idle + (w - idle) * lerp(1, 0.25, saturate(age / 20 s)), with w = idle + (peak - idle) * hair envelope. Returns exactly idle when the envelope is 0.</summary>
        public static float HairWetness(float legacy, float e, float age)
        {
            float idle = legacy;
            float lift = HairPeak > idle ? HairPeak - idle : 0f;
            float w = idle + lift * WetCaps.Clamp01(e);
            float fade = WetCaps.Lerp(1f, HairWetTail, WetCaps.Saturate(age / HairFadeS));
            float v = idle + (w - idle) * fade;
            if (v < idle) v = idle;
            if (v > WetCaps.SkinWetnessMax && idle <= WetCaps.SkinWetnessMax) v = WetCaps.SkinWetnessMax;
            return v;
        }
        // ---- hair clump (r12 tier applier, Justin 8:52 PM CT: "clump follows the wetness value, 0 when dry") ---------------------------------------------------------
        /// <summary>The ARMED clump strength for this tier, 0..1. 0 (default, and whenever no tier applier ran) = the driver writes no _HairClump at all = legacy.
        /// SkiTierLookApplier sets it to 1 only on PC High / Med (the r12 default-on table); it is the CAP the driver scales by the hair ramp.</summary>
        public static float HairClumpCap = 0f;
        /// <summary>Shader range of _HairClump is (0,1) (AnisoHair r5 clump reference, line 19).</summary>
        public const float HairClumpMax = 1f;
        /// <summary>0 when dry, 1 at the hit, then the SAME 20 s hair curve as HairWetness: e * lerp(1, 0.25, saturate(age / 20 s)). Equal to (HairWetness - idle) / (peak - idle), so it is exactly 0 whenever the hair envelope is 0 (idle) and can never be non-zero while the hair is dry.</summary>
        public static float HairClumpRamp(float e, float age)
        {
            return WetCaps.Clamp01(e) * WetCaps.Lerp(1f, HairWetTail, WetCaps.Saturate(age / HairFadeS));
        }
        /// <summary>The value written to _HairClump while wet: cap (clamped 0..1, NaN = 0) x ramp. 0 whenever cap is 0 or the hair is dry.</summary>
        public static float HairClumpValue(float cap, float e, float age)
        {
            if (!(cap > 0f)) return 0f;
            return WetCaps.Clamp(cap, 0f, HairClumpMax) * HairClumpRamp(e, age);
        }
        public static float SkinGlossCap(float cap0) { return cap0 > WetCaps.SkinGlossMax ? WetCaps.SkinGlossMax : cap0; }
        public static float ShortsDarkenValue(float v) { return WetCaps.Clamp(v, WetCaps.ShortsDarkenMin, WetCaps.ShortsDarkenMax); }
        public static float ShortsSmoothValue(float v) { return WetCaps.Clamp(v, 0f, WetCaps.ShortsSmoothMax); }
        public static float VestSmoothValue(float v) { return WetCaps.Clamp(v, 0f, WetCaps.VestSmoothMax); }
        public static float GloveSmoothValue(float v) { return WetCaps.Clamp(v, 0f, WetCaps.GloveSmoothMax); }
        public static float GearAmount(float e) { return WetCaps.Clamp01(e); }
        /// <summary>H: _WetAge = 0 at the hit, then EventAge. During the last skin knot (DryAge 6..10 s) it blends back to the legacy age so the MPB clear is pop-free.</summary>
        public static float WetAgeValue(float eventAge, float dryAge, float legacyAge, bool active)
        {
            if (!active) return legacyAge;
            if (dryAge <= SkinT[1]) return eventAge;
            float u = WetCaps.Clamp01((dryAge - SkinT[1]) / (SkinT[2] - SkinT[1]));
            return eventAge + (legacyAge - eventAge) * u;
        }
    }
}
