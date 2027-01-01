using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>
    /// 1b r1.6 PROPOSAL (Colin, Dec 5 2026; NOT applied, files only) = r1.5 + Justin's Dec 5 rulings. (1) harrowpond leaves DefaultOnLakes (far backdrop bleaches under the mist; out until replated). Sunset lakes stay as baked; an evening
    /// donor for them is a LATER version (no donor-on-sunset path in this one). (2) SPLIT: the default path (B) writes ONLY the water and look state (DefaultWaterOnly=true): no sun, sky, reflection cube, ambient, fog, Volume, haze or
    /// SV_Weather global; the lake keeps its own light, sky, shadows and fog. look=1 (PC High/Med) = the water slice only; look=0 = no writes (B = A). Explicit -weather kinds still apply the full donor mood (state C). DefaultWaterOnly=false = r1.5.
    /// --- r1.5 summary ---
    /// 1b r1.5 PROPOSAL (Colin, Dec 4 2026 ~11:50 PM CT; NOT applied, files only) = r1.4 + Diego's boot-scene fix (his live 116-shot file) + a logging-only per-scene APPLY log.
    /// (1) Fold in Diego's line exactly, immediately before the appliedScene check: if (scene == "SkiViewBoot") return;  This stops the first Apply from running in SkiViewBoot (water=0, sunAz unreadable, cubes may still load from Resources). Reconstruction of r1.4 + that one line is md5 6805f973… (reported 0c376466 did not reproduce from 8207b1f6 + the line under LF/CRLF/BOM variants tried on this box).
    /// (2) loggedOn is reset on a new lake scene (OnScene, and in LateUpdate when the scene changes). Logging only: writes/state are unchanged. The real lake APPLY (and the haze/look log set) always logs once per lake scene. A robust "no water and no sunAz" skip was considered and not added (not a clear win; Diego's line already covers the known boot scene; a retry-every-frame guard could delay Apply if a lake's water or sun was not yet in the scene).
    /// Everything else is r1.4. look=1 numbers stay as staged (UNTUNED).
    /// --- r1.4 summary ---
    /// 1b r1.4 PROPOSAL (Colin, Dec 4 2026 ~10:10 PM CT; NOT applied, files only) = r1.3 + Justin's paper review of r1.3. Two code edits only; look=1 numbers stay as staged (UNTUNED; may change from the plates).
    /// (1) Phone Low and WebGL TARGET plain glassy, STAGED OFF by PhoneLowWebGLDefaultOn=false (one flip after Mateo's load-time and frame-time numbers show no cost). PC High/Med stay glassy+look=1; PC Low and Phone High/Med stay plain glassy.
    /// (2) The default-on path applies only to lakes in DefaultOnLakes (morning/day baked: skiview, cedarbend, harrowpond, saguaro, saltwhite). heronmarsh, marrowind, tallpine, gulfwind and villaserena stay exactly as baked in the default; add a lake to the list once its plate passes gate 4. Explicit -weather / SV_WEATHER still applies to every lake.
    /// Cube guard kept. Explicit 0/off still bit-exact pre-1b. Everything else is r1.3.
    /// --- r1.3 summary ---
    /// 1b r1.3 PROPOSAL (Colin, Dec 4 2026 ~10:30 PM CT; NOT applied, files only) = r1.2 + Scott's 9:52 PM CT direction (via Karthik): 1b weather ships ON BY DEFAULT PER TIER.
    /// The code default is now a PER-TIER TABLE (TierDefaults, in this file; no env var picks the default). Unset SV_WEATHER and unset -weather resolve the table for the
    /// running tier: PC High/Med = glassy,look=1 ; PC Low and Phone High/Med = plain glassy (look=0) ; Phone Low and WebGL = off. look=1 stays PC High/Med only (GlassyLookGate, unchanged).
    /// EXPLICIT OFF IS UNCHANGED AND STILL BIT-EXACT TO PRE-1b: SV_WEATHER=0|off|none|false|"" or -weather off => no Attach, no writes, no objects, no scene hook, on every tier (M4).
    /// An explicit kind (-weather glassy|evening|overcast|rain) replaces the tier default and resets look to 0 unless the same spec says look=1 (so plain `glassy` stays Diego's WEATHER-LOCK apply-check row,
    /// fog 0.0003). DefaultOn=false (a code-level master (static readonly, so no CS0162 unreachable-code warning)) restores r1.2 behaviour exactly (everything off unless asked): that is the one-line revert if a plate FAILs. Everything else is r1.2: M2 haze,
    /// M3/M5 never-write, each lake's own sun azimuth with skybox _Rotation following, BUG: warning, APPLY log. Table values are PROPOSED; the tiers are Justin's call.
    /// --- r1.2 summary ---
    /// 1b r1.2 PROPOSAL (Colin, Dec 4 2026; NOT applied, files only) = r1.1 + Justin 7:53 PM CT paper ACCEPT with three edits for Diego's r12 cut (default still OFF):
    /// look=1 is gated to PC High/Med only (Low, phones, WebGL stay off; same pattern as O15.1: platform first, then LowTierOn=false). The vertical-sun warning
    /// says the guard firing is a BUG. Evening (and every APPLY) logs the venue.json azimuth alongside the authored one; authored wins, donor az is not applied.
    /// --- r1.1 summary ---
    /// 1b r1.1 PROPOSAL (Colin, Dec 4 2026; NOT applied, files only) = r1 + Justin's r1 ruling (JUSTIN-COLIN-O15.1-1B-R1-RULINGS.md b4ea88b0):
    /// SUN AZIMUTH IS EACH LAKE'S OWN. The donor supplies only elevation, intensity, colour and shadow settings; the sun keeps the
    /// azimuth it has in the lake scene when Apply runs (read from the sun's transform, no fixed 78 deg), the skybox _Rotation follows
    /// that azimuth (CubeRot(bg, ownAz)), and the haze _SunDir uses the same direction. If the sun's azimuth cannot be read (no sun,
    /// or it points straight up/down) the skybox _Rotation is left as authored. _Rotation is also left as authored when the new cube
    /// is not loaded (the authored cube stays, so the authored rotation is the one that matches it). DefaultOn = false in CODE (r12
    /// defaults come from code/config, not env vars): unset env and unset -weather mean off.
    /// --- r1 summary ---
    /// 1b r1 PROPOSAL (Colin, Dec 4 2026 ~8:30 PM CT; NOT applied, files only) = Diego a82e2ad4 (installed / fold-in copy) + Justin's
    /// spec markups (JUSTIN-COLIN-O15-1B-RULINGS.md 2f1d03b8): M2 haze keeps each lake's authored offset; M3 no skin/hair/gear write
    /// (static-tested); M4 off = bit-exact first gate, glassy first: the GLASSY LOOK SLICE is a second opt-in key `look=1`
    /// (SV_WEATHER=glassy,look=1 or -weather glassy,look=1), default 0, so plain `glassy` stays a82e2ad4's WEATHER-LOCK apply-check
    /// (saguaro el 22.3 / int 1.4 / fog 0.0003) byte-for-byte in behaviour; M5 no _SVW1*, cut particles, _Wake*, SkierSim, Kelvin.
    /// Glassy look (UNTUNED, scope F row "Glassy morning"): thin mist fog x3 (0.0003 -> 0.0009, haze follows by M2) and, on a RUNTIME
    /// water material instance (shared .mat never dirtied; no C# reads these, presentation only): _GlassyRipple x(0.05/0.12),
    /// _RippleStrength x0.5, Gerstner steepness (_WaveA..D .z) x0.4, _ReflDistort x0.5. Breeze coverage and a pale-warm fog tint are NOT
    /// in r1 (coverage is hard-coded in the shader; no locked tint number).
    /// --- Diego a82e2ad4 summary (unchanged) ---
    /// Colin 1b weather component (1B-WEATHER-COMPONENT-SPEC.md md5 c9a38a32). Exec 10007.
    /// Default OFF. Unset / 0 / off / missing -weather => Boot does not Attach, LateUpdate
    /// returns before any write. No Volume, skybox, fog, sun, ambient, haze, wind, water,
    /// _SVW1*, _Wake*, or SV_Weather* global is touched. Bit-exact to today.
    /// On: -weather glassy|evening|overcast|rain and/or SV_WEATHER (last wins: env then arg).
    /// Session-fixed. Identity clock (no sun ramp). Water, Kelvin, _SVWind, SV_WIND_OFF
    /// are not written this slice. Rain/chop/wind latch and log; lighting still applies
    /// (rain uses the overcast donor). RGB locked from fold-in venue.json 2026-12-03.
    /// Does not edit SkierSim / BoatPath / Kelvin. Does not replace the skybox shader.
    /// Does not dirty shared Sky.mat, Volume.asset, or BackdropHaze .mat.
    /// </summary>
    [DefaultExecutionOrder(10007)]
    public class SkiViewWeather : MonoBehaviour
    {
        public enum Kind { Off, Glassy, Evening, Overcast, Rain }

        public struct WeatherState
        {
            public Kind kind; public float chop, wind; public bool on;
            public string donorId, lakeId;
        }

        public static WeatherState Current;
        public static bool Parsed, Enabled;
        /// <summary>r1.3: code-level master (static readonly, so no CS0162 unreachable-code warning) for the per-tier default table (TierDefaults). TRUE = unset SV_WEATHER / -weather resolves the table for the running tier.
        /// FALSE = r1.2: nothing is on unless asked (revert switch, no other code path changes). An explicit 0/off always wins on every tier. Defaults live in code, never an env var.</summary>
        public static readonly bool DefaultOn = true;
        public enum TierId { PCHigh, PCMed, PCLow, PhoneHigh, PhoneMed, PhoneLow, WebGL }
        /// <summary>r1.4: Phone Low and WebGL TARGET plain glassy (same as Phone High/Med: load-time writes only, look=0). STAGED OFF.
        /// PENDING FLIP: set this true after Mateo's numbers show no load-time or frame-time cost (and Diego's WebGL compile, Q-D1). One cell, no other table edit.</summary>
        public static bool PhoneLowWebGLDefaultOn = false;   // one cell; not readonly so it can be flipped after Mateo (and so the box tests can exercise both positions)
        /// <summary>r1.4: lakes that receive the tier default (morning/day baked). Sunset-baked lakes (heronmarsh, marrowind, tallpine, gulfwind, villaserena) stay exactly as baked on the default path.
        /// Add a lake to this list once its plate passes gate 4. Explicit -weather / SV_WEATHER still applies to every lake (Diego captures tallpine and heronmarsh as state C for gate 4).</summary>
        public static readonly string[] DefaultOnLakes = { "skiview", "cedarbend", "saguaro", "saltwhite" };
        /// <summary>r1.6 (Justin ruling, Dec 5 12:10 AM CT: "glassy must change only the water, not a lake's weather mood"): the DEFAULT path (B, no explicit kind) writes ONLY the water and look state.
        /// TRUE (shipped) = B never touches the sun (direction, colour, intensity, shadows, bias), skybox / _Rotation, reflection cube, ambient, fog (colour, density, mode), the lake Volume, BackdropHaze,
        /// the SV_Weather globals, or any cube: the lake keeps its own baked light, sky, shadows and fog. With look=1 (PC High/Med) it applies the water slice only (ApplyGlassyWater: ripple, ripple strength,
        /// Gerstner steepness, reflection distortion, on runtime water-material copies); with look=0 (PC Low, phones, WebGL) it writes nothing at all (B = A, bit-identical).
        /// FALSE = r1.5 behaviour exactly (full saguaro donor mood on the default path). EXPLICIT -weather glassy / evening / overcast / rain is NOT affected: it always applies the full donor mood (state C).
        /// Not readonly so the box tests can run both positions; shipped value true. Presentation only.</summary>
        public static bool DefaultWaterOnly = true;
        public static bool LakeTakesDefault(string lake)
        {
            if (string.IsNullOrEmpty(lake)) return false;
            for (int i = 0; i < DefaultOnLakes.Length; i++)
                if (DefaultOnLakes[i] == lake) return true;
            return false;
        }
        /// <summary>r1.3/r1.4: the per-tier default TARGET table. Pure and box-testable. Row order = TierId.
        /// PC High/Med: glassy + look=1. PC Low and Phone High/Med: plain glassy, look=0. Phone Low and WebGL TARGET plain glassy; staged off by PhoneLowWebGLDefaultOn.
        /// look is also passed through GlassyLookGate, so no table edit can turn look=1 on for Low/phone/WebGL.</summary>
        /// <summary>r1.3 safety (kept in r1.4): a state that comes ONLY from the tier default (no explicit kind in SV_WEATHER / -weather) applies only if BOTH the sky cube and the reflection cube it needs are
        /// loadable. Otherwise the lake stays exactly as baked (no sun/fog/ambient/volume write, a warning is logged), because a new sun and fog under the authored sky cube is a lighting/sky mismatch.
        /// Explicit specs keep the r1.2 behaviour (apply, warn, leave _Rotation authored). Set false to ship the default even without the cubes. Presentation only.</summary>
        public static readonly bool TierDefaultNeedsCubes = true;
        /// <summary>An explicit -weather / SV_WEATHER kind is on and owns sun, sky and fog (not the water-only tier default).</summary>
        public static bool ExplicitKindActive { get { Parse(); return Enabled && explicitKind; } }
        static bool explicitKind;   // true once -weather / SV_WEATHER named a kind (then the state is not "tier default only")
        public static class TierDefaults
        {
            public static readonly (Kind kind, bool look)[] Table =
            {
                (Kind.Glassy, true),    // PCHigh
                (Kind.Glassy, true),    // PCMed
                (Kind.Glassy, false),   // PCLow
                (Kind.Glassy, false),   // PhoneHigh
                (Kind.Glassy, false),   // PhoneMed
                (Kind.Glassy, false),   // PhoneLow  — TARGET; staged off by PhoneLowWebGLDefaultOn
                (Kind.Glassy, false),   // WebGL     — TARGET; staged off by PhoneLowWebGLDefaultOn
            };
            public static TierId Of(bool mobile, bool webgl, SkiViewQuality.Preset tier)
            {
                if (webgl) return TierId.WebGL;
                if (mobile) return tier == SkiViewQuality.Preset.High ? TierId.PhoneHigh : tier == SkiViewQuality.Preset.Med ? TierId.PhoneMed : TierId.PhoneLow;
                return tier == SkiViewQuality.Preset.High ? TierId.PCHigh : tier == SkiViewQuality.Preset.Med ? TierId.PCMed : TierId.PCLow;
            }
            public static string Name(TierId t) => t == TierId.PCHigh ? "PC-High" : t == TierId.PCMed ? "PC-Med" : t == TierId.PCLow ? "PC-Low" : t == TierId.PhoneHigh ? "Phone-High" : t == TierId.PhoneMed ? "Phone-Med" : t == TierId.PhoneLow ? "Phone-Low" : "WebGL";
            public static (Kind kind, bool look) Resolve(bool mobile, bool webgl, SkiViewQuality.Preset tier)
            {
                if (!DefaultOn) return (Kind.Off, false);
                var id = Of(mobile, webgl, tier);
                if ((id == TierId.PhoneLow || id == TierId.WebGL) && !PhoneLowWebGLDefaultOn) return (Kind.Off, false);   // pending flip
                var row = Table[(int)id];
                return (row.kind, row.kind == Kind.Glassy && row.look && GlassyLookGate.Decide(true, mobile, webgl, tier));
            }
        }
        /// <summary>r1: glassy look slice opt-in (`look=1`). Default false. Only read when the state is Glassy.</summary>
        public static bool GlassyLook;
        public const float GlassyMistMul = 3f, GlassyRippleMul = 0.05f / 0.12f, GlassyRippleStrengthMul = 0.5f, GlassySteepMul = 0.4f, GlassyReflDistortMul = 0.5f;   // UNTUNED
        /// <summary>r1.2: look=1 applies only on PC High/Med. Pure, box-testable. Mirrors O15.1 (W1CutBacklitFlag + LowTierOn): phone and WebGL never; PC Low never
        /// unless Mateo flips LowTierOn. The parsed GlassyLook flag stays as requested; Apply uses Decide().</summary>
        public static class GlassyLookGate
        {
            public const bool LowTierOn = false;
            public static bool Decide(bool lookRequested, bool mobile, bool webgl, SkiViewQuality.Preset tier)
            {
                if (!lookRequested || mobile || webgl) return false;
                if (tier == SkiViewQuality.Preset.Low && !LowTierOn) return false;
                return true;
            }
            public static string WhyOff(bool lookRequested, bool mobile, bool webgl, SkiViewQuality.Preset tier)
            {
                if (!lookRequested) return "not-requested";
                if (mobile) return "phone";
                if (webgl) return "WebGL";
                if (tier == SkiViewQuality.Preset.Low && !LowTierOn) return "Low";
                return "";
            }
        }
        static readonly List<(Renderer r, Material shared, Material inst)> waterSwaps = new List<(Renderer r, Material shared, Material inst)>();
        public static float Clock01 => 0f;                 // identity clock; later evening slice may ramp
        public static float SessionSeconds { get; private set; }

        static readonly int ID_Chop = Shader.PropertyToID("SV_WeatherChop");
        static readonly int ID_Wind = Shader.PropertyToID("SV_WeatherWind");

        static string src = "default";
        static string appliedLake, appliedScene;
        static Material skyInst;
        static Volume volUsed;
        static VolumeProfile volAssetProfile;
        static bool loggedOn, sceneHooked;
        static float t0 = -1f;
        static readonly List<string> unknown = new List<string>();
        MaterialPropertyBlock mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Parse();
            if (Enabled) Attach();
        }

        static void OnScene(Scene s, LoadSceneMode m)
        {
            appliedLake = null; appliedScene = null;
            loggedOn = false;   // r1.5 logging-only: one APPLY (and haze/look) log set per lake scene
            if (Enabled) Attach();
        }

        public static void Parse()
        {
            if (Parsed) return;
            Parsed = true;
            bool mobile = Application.isMobilePlatform, webgl = Application.platform == RuntimePlatform.WebGLPlayer;
            var tierId = TierDefaults.Of(mobile, webgl, SkiViewQuality.Current);
            var td = TierDefaults.Resolve(mobile, webgl, SkiViewQuality.Current);   // r1.3: the per-tier default (Off when DefaultOn is false)
            Kind k = td.kind; GlassyLook = td.look; float chop = 0f, wind = 0f;
            src = DefaultOn ? "tier default " + TierDefaults.Name(tierId) : "default";
            explicitKind = false;
            unknown.Clear();
            ApplySpec(System.Environment.GetEnvironmentVariable("SV_WEATHER"), "env SV_WEATHER", ref k, ref chop, ref wind);
            if (SkiViewArgs.Has("weather")) ApplySpec(SkiViewArgs.Get("weather"), "arg -weather", ref k, ref chop, ref wind);
            chop = Mathf.Clamp01(chop); wind = Mathf.Clamp01(wind);
            Enabled = k != Kind.Off;
            Current = new WeatherState { kind = k, chop = chop, wind = wind, on = Enabled };
            if (k != Kind.Glassy) GlassyLook = false;   // look=1 is the glassy slice only
            bool lookOn = k == Kind.Glassy && GlassyLookGate.Decide(GlassyLook, mobile, webgl, SkiViewQuality.Current);
            string lookNote = !GlassyLook ? "" : (lookOn ? " look=1" : " look=1 requested, gated off (" + GlassyLookGate.WhyOff(GlassyLook, mobile, webgl, SkiViewQuality.Current) + ")");
            Debug.Log($"[SkiView] weather master={(Enabled ? 1 : 0)} state={StateName(k)}{lookNote} chop={chop.ToString("0.###", CultureInfo.InvariantCulture)} wind={wind.ToString("0.###", CultureInfo.InvariantCulture)} tier={TierDefaults.Name(tierId)} src={src} (explicit 0/off = bit-exact pre-1b; unset = tier default; -weather / SV_WEATHER glassy|evening|overcast|rain)");
            if (unknown.Count > 0) Debug.Log($"[SkiView] weather unknown keys ignored: {string.Join(", ", unknown)}");
            if (Enabled && (k == Kind.Rain || chop > 0f || wind > 0f))
                Debug.Log($"[SkiView] weather reserved this slice (no rain particles, no chop/wind/_SVWind/_SVWChop/Wake apply) state={StateName(k)} chop={chop.ToString("0.###", CultureInfo.InvariantCulture)} wind={wind.ToString("0.###", CultureInfo.InvariantCulture)}");
        }

        static void ApplySpec(string raw, string from, ref Kind k, ref float chop, ref float wind)
        {
            if (raw == null) return;
            src = from;
            string s = raw.Trim();
            if (s.Length == 0) { k = Kind.Off; return; }
            bool kindSet = false, lookSet = false;   // r1.3: an explicit kind without look= resets look to 0 (plain glassy stays the WEATHER-LOCK row)
            foreach (var part in s.Split(','))
            {
                var t = part.Trim();
                if (t.Length == 0) continue;
                int eq = t.IndexOf('=');
                if (eq < 0)
                {
                    var st = ParseKind(t);
                    if (st.HasValue) { k = st.Value; kindSet = true; }
                    else unknown.Add(t);
                    continue;
                }
                string key = t.Substring(0, eq).Trim().ToLowerInvariant();
                string val = t.Substring(eq + 1).Trim();
                if (key == "state" || key == "weather")
                {
                    var st = ParseKind(val);
                    if (st.HasValue) { k = st.Value; kindSet = true; }
                    else unknown.Add(t);
                }
                else if (key == "chop")
                {
                    if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) chop = f;
                    else unknown.Add(t);
                }
                else if (key == "look")
                {
                    string lv = val.ToLowerInvariant();
                    if (lv == "1" || lv == "on" || lv == "true") { GlassyLook = true; lookSet = true; }
                    else if (lv == "0" || lv == "off" || lv == "false") { GlassyLook = false; lookSet = true; }
                    else unknown.Add(t);
                }
                else if (key == "wind")
                {
                    if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) wind = f;
                    else unknown.Add(t);
                }
                else unknown.Add(key);
            }
            if (kindSet) explicitKind = true;
            if (kindSet && !lookSet) GlassyLook = false;
        }

        static Kind? ParseKind(string t)
        {
            t = (t ?? "").Trim().ToLowerInvariant();
            if (t == "0" || t == "off" || t == "false" || t == "none") return Kind.Off;
            if (t == "glassy") return Kind.Glassy;
            if (t == "evening") return Kind.Evening;
            if (t == "overcast") return Kind.Overcast;
            if (t == "rain") return Kind.Rain;
            return null;
        }

        static string StateName(Kind k) => k == Kind.Glassy ? "glassy" : k == Kind.Evening ? "evening" : k == Kind.Overcast ? "overcast" : k == Kind.Rain ? "rain" : "off";

        public static SkiViewWeather Attach()
        {
            Parse();
            if (!Enabled) return null;
            if (!sceneHooked) { sceneHooked = true; SceneManager.sceneLoaded += OnScene; }
            var w1 = Object.FindFirstObjectByType<SkiViewWeather>();
            if (w1 == null)
            {
                var go = new GameObject("SkiViewWeather") { hideFlags = HideFlags.DontSave };
                Object.DontDestroyOnLoad(go);
                w1 = go.AddComponent<SkiViewWeather>();
            }
            return w1;
        }

        void LateUpdate()
        {
            if (!Enabled) return;   // off: no systems, no globals, no writes
            if (t0 < 0f) t0 = Time.unscaledTime;
            SessionSeconds = Time.unscaledTime - t0;
            string scene = SceneManager.GetActiveScene().name;
            if (scene == "SkiViewBoot") return;   // r12 integration (Diego): never apply in the boot scene (no lake, no water, sun unreadable); apply once the lake scene is active
            if (appliedScene == scene) return;   // load only; identity clock, no ramp, no per-frame Find
            loggedOn = false;   // r1.5 logging-only: also covers a scene change that did not fire OnScene
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            string lake = g != null && !string.IsNullOrEmpty(g.lakeId) ? g.lakeId : (SkiViewArgs.Get("lake") ?? "skiview");
            Apply(lake);
            appliedScene = scene;
        }

        void Apply(string lake)
        {
            var st = Current;
            if (!st.on || st.kind == Kind.Off) return;
            string donorId = DonorId(st.kind, lake);
            if (!Moods.TryGetValue(donorId, out var m))
            {
                Debug.LogWarning($"[SkiView] weather donor '{donorId}' not in locked venue.json table; no writes");
                return;
            }
            if (!explicitKind && !LakeTakesDefault(lake))
            {
                Debug.Log($"[SkiView] weather tier default skipped on lake={lake}: not in DefaultOnLakes (sunset-baked stays as baked; add to DefaultOnLakes after a gate-4 PASS). Explicit -weather/SV_WEATHER still applies.");
                return;
            }
            if (!explicitKind && DefaultWaterOnly)
            {
                // r1.6 water-only default. No cube is needed (no sky / reflection write), so the cube guard does not apply on this path.
                bool wlook = st.kind == Kind.Glassy && GlassyLookGate.Decide(GlassyLook, Application.isMobilePlatform, Application.platform == RuntimePlatform.WebGLPlayer, SkiViewQuality.Current);
                if (wlook) { RestoreVolumeIfNeeded(); waterOnlyLog = true; ApplyGlassyWater(); waterOnlyLog = false; }
                appliedLake = lake;
                Current = new WeatherState { kind = st.kind, chop = st.chop, wind = st.wind, on = true, donorId = "none", lakeId = lake };
                if (!loggedOn)
                {
                    loggedOn = true;
                    Debug.Log($"[SkiView] weather APPLY state={StateName(st.kind)} mode=water-only lake={lake} donor=none look={(wlook ? 1 : 0)} writes={(wlook ? "water-slice-only" : "none")} (own light, sky, shadows, fog, volume, haze kept as baked){(wlook ? " UNTUNED" : "")}");
                }
                return;
            }
            if (TierDefaultNeedsCubes && !explicitKind)
            {
                string pbg, prefl; CubeFiles(m.hdri, lake, out pbg, out prefl);
                if (LoadCube(pbg) == null || LoadCube(prefl) == null)
                {
                    Debug.LogWarning($"[SkiView] weather tier default NOT applied on lake={lake}: cube '{pbg}' or '{prefl}' not loaded (bake missing from Resources/SkiViewWeather); lake left exactly as baked. Explicit -weather/SV_WEATHER still applies.");
                    return;
                }
            }
            RestoreVolumeIfNeeded();

            var sun = RenderSettings.sun;
            if (sun == null)
            {
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l != null && l.type == LightType.Directional) { sun = l; break; }
            }
            Vector3 toSun = Vector3.up;
            float ownAz = 0f; bool haveOwnAz = false;
            if (sun != null)
            {
                // r1.1: the lake's OWN azimuth (what the sun has now, before any weather write). Donor: elevation only.
                Vector3 fwd = sun.transform.forward;                 // the way the light travels; toSun = -fwd
                if (fwd.x * fwd.x + fwd.z * fwd.z > 1e-6f)
                {
                    ownAz = Mathf.Repeat(Mathf.Atan2(-fwd.x, -fwd.z) * Mathf.Rad2Deg, 360f);
                    haveOwnAz = true;
                }
                else Debug.LogWarning("[SkiView] weather sun points straight up/down: lake azimuth unreadable (BUG: this guard should never fire in a shipped lake; azimuth 0 for the sun, skybox _Rotation left as authored)");
                float el = m.sunEl * Mathf.Deg2Rad, az = ownAz * Mathf.Deg2Rad;
                toSun = new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az));
                sun.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);
                sun.color = C3(m.sunColor);
                sun.intensity = m.sunIntensity;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = m.shadowStrength;
                if (m.sunEl <= 15f) { sun.shadowBias = 0.03f; sun.shadowNormalBias = 0.28f; }
                else { sun.shadowBias = 0.05f; sun.shadowNormalBias = 0.4f; }
                RenderSettings.sun = sun;
            }

            string bgFile, reflFile;
            CubeFiles(m.hdri, lake, out bgFile, out reflFile);
            var bg = LoadCube(bgFile);
            var refl = LoadCube(reflFile);
            var srcSky = RenderSettings.skybox;
            if (srcSky != null)
            {
                if (skyInst == null) skyInst = new Material(srcSky) { name = srcSky.name + " (SkiViewWeather runtime)", hideFlags = HideFlags.DontSave };
                // Do not replace the skybox shader. Write _Tex/_Rotation/_Exposure/_Tint when the properties exist.
                if (bg != null && skyInst.HasProperty("_Tex")) skyInst.SetTexture("_Tex", bg);
                if (bg != null && haveOwnAz && skyInst.HasProperty("_Rotation")) skyInst.SetFloat("_Rotation", CubeRot(bgFile, ownAz));   // r1.1: follows the lake's own azimuth
                if (skyInst.HasProperty("_Exposure")) skyInst.SetFloat("_Exposure", m.skyExposure);
                if (skyInst.HasProperty("_Tint")) skyInst.SetColor("_Tint", new Color(m.skyTint.x, m.skyTint.y, m.skyTint.z, 0.5f));
                RenderSettings.skybox = skyInst;
                if (bg == null) Debug.LogWarning($"[SkiView] weather cube '{bgFile}' not loaded; left current _Tex (no shared Sky.mat write)");
            }
            if (refl != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = refl;
            }
            else Debug.LogWarning($"[SkiView] weather refl cube '{reflFile}' not loaded; left current customReflectionTexture");
            RenderSettings.reflectionIntensity = 1f;

            // LookFix AmbSkybox (Neutral, not in this fold-in tree): leave Skybox if that is the mode; still write trilight colours.
            if (RenderSettings.ambientMode != AmbientMode.Skybox) RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = C3(m.ambientSky);
            RenderSettings.ambientEquatorColor = C3(m.ambientEquator);
            RenderSettings.ambientGroundColor = C3(m.ambientGround);
            RenderSettings.ambientIntensity = 1f;

            Color authoredFog = RenderSettings.fogColor;   // r1 M2: the lake's baked fog, read BEFORE the weather write
            bool look = st.kind == Kind.Glassy && GlassyLookGate.Decide(GlassyLook, Application.isMobilePlatform, Application.platform == RuntimePlatform.WebGLPlayer, SkiViewQuality.Current);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = look ? m.fogDensity * GlassyMistMul : m.fogDensity;   // r1 glassy look: thin mist (UNTUNED)
            RenderSettings.fogColor = C3(m.fogColor);

            ApplyLakeVolume(m);
            ApplyHaze(C3(m.fogColor), toSun, authoredFog);
            if (look) ApplyGlassyWater();

            Shader.SetGlobalFloat(ID_Chop, st.chop);
            Shader.SetGlobalFloat(ID_Wind, st.wind);
            // Water identity this slice: no water-mat writes. Never _SVW1*, _Wake*, _SVWind, _SVWChop.

            appliedLake = lake;
            Current = new WeatherState { kind = st.kind, chop = st.chop, wind = st.wind, on = true, donorId = donorId, lakeId = lake };
            if (!loggedOn)
            {
                loggedOn = true;
                Debug.Log($"[SkiView] weather APPLY state={StateName(st.kind)} lake={lake} donor={donorId} hdri={m.hdri} bg={bgFile}{(bg != null ? "" : " MISSING")} refl={reflFile}{(refl != null ? "" : " MISSING")} sunEl={m.sunEl.ToString("0.##", CultureInfo.InvariantCulture)} sunAz={(haveOwnAz ? "own " + ownAz.ToString("0.#", CultureInfo.InvariantCulture) : "unreadable")} venue.json={m.sunAz.ToString("0.#", CultureInfo.InvariantCulture)} (authored wins; donor az not applied) int={m.sunIntensity.ToString("0.##", CultureInfo.InvariantCulture)} fog={m.fogDensity.ToString("0.#####", CultureInfo.InvariantCulture)} fogColor={m.fogColor.x},{m.fogColor.y},{m.fogColor.z} (locked venue.json; water/_SVWind/_SVW1* identity)");
            }
        }

        static string DonorId(Kind k, string lake)
        {
            if (k == Kind.Glassy) return "saguaro";
            if (k == Kind.Overcast || k == Kind.Rain) return "cedarbend";
            if (k == Kind.Evening)
            {
                if (lake == "heronmarsh" || lake == "marrowind" || lake == "tallpine") return lake;
                return "heronmarsh";
            }
            return null;
        }

        static void CubeFiles(string hdri, string lake, out string bgFile, out string reflFile)
        {
            hdri = hdri ?? "";
            bool overcast = hdri.Contains("overcast"), clear = hdri.Contains("syferfontein"), sunset = hdri.Contains("sunset");
            bool tall = lake == "tallpine", villa = lake == "villaserena";
            bgFile = overcast ? "overcast_bg_cube.hdr"
                : sunset ? (tall ? "sunset_bg_cap.hdr" : "sunset_bg_cube.hdr")
                : clear ? (villa ? "clear_bg_nosun.hdr" : "clear_bg_cube.hdr")
                : "sky_bg_cube.hdr";
            reflFile = overcast ? "overcast_reflection_cube.hdr"
                : sunset ? (tall ? "sunset_reflection_cap.hdr" : "sunset_reflection_cube.hdr")
                : clear ? (villa ? "clear_nosun_reflection_cube.hdr" : "clear_reflection_cube.hdr")
                : "sky_reflection_cube.hdr";
        }

        static float CubeRot(string bgFile, float sunAz)
        {
            float skyU = bgFile == "sunset_bg_cap.hdr" ? 0.4983f
                : bgFile == "sunset_bg_cube.hdr" ? 0.6086f
                : bgFile == "overcast_bg_cube.hdr" ? 0.5823f
                : (bgFile != null && bgFile.StartsWith("clear_")) ? 0.5999f
                : 0.5950f;
            return Mathf.Repeat(360f * skyU - 180f - sunAz, 360f);
        }

        static Cubemap LoadCube(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string n = System.IO.Path.GetFileNameWithoutExtension(file);
#if UNITY_EDITOR
            var ed = UnityEditor.AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/SkiView/Environment/Sky/" + file);
            if (ed != null) return ed;
#endif
            var res = Resources.Load<Cubemap>("SkiViewWeather/" + n);
            if (res != null) return res;
            foreach (var c in Resources.FindObjectsOfTypeAll<Cubemap>())
                if (c != null && c.name == n) return c;
            return null;
        }

        static Color C3(Vector3 v) => new Color(v.x, v.y, v.z, 1f);

        void ApplyLakeVolume(Mood m)
        {
            Volume best = null;
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v == null || !v.isGlobal || v.priority >= 999f) continue;   // never LookFix prio-999
                if (best == null) best = v;
                else if (v.name == "PostVolume") best = v;
                else if (best.name != "PostVolume" && v.priority < best.priority) best = v;
            }
            if (best == null)
            {
                Debug.LogWarning("[SkiView] weather no lake global Volume (prio < 999); skipped CA/WB");
                return;
            }
            // vol.profile clones at runtime and does not write Volume.asset. Remember the asset profile so we never keep a clone if we were destroyed while on.
            volUsed = best;
            volAssetProfile = best.sharedProfile;
            var prof = best.profile;
            if (prof == null) return;
            if (!prof.TryGet(out ColorAdjustments ca)) ca = prof.Add<ColorAdjustments>(true);
            ca.postExposure.Override(m.postExposure);
            ca.contrast.Override(m.contrast);
            ca.saturation.Override(m.saturation);
            if (!prof.TryGet(out WhiteBalance wb)) wb = prof.Add<WhiteBalance>(true);
            wb.temperature.Override(m.temperature);
            wb.tint.Override(m.tint);
            // Bloom / Vignette / Tonemapping left as baked. Do not steal ACES vs Neutral.
        }

        static void RestoreVolumeIfNeeded()
        {
            if (volUsed != null && volAssetProfile != null && volUsed.sharedProfile != volAssetProfile)
                volUsed.sharedProfile = volAssetProfile;
            volUsed = null;
            volAssetProfile = null;
        }

        /// <summary>r1 M2 (Justin): haze = weather fogColor + (authored haze - authored lake fogColor), per channel, clamped 0..1, alpha kept.
        /// PNW / flat / far-shore ridges keep their style offset; a card authored = fogColor (offset 0) tracks fog exactly as a82e2ad4 did.</summary>
        public static Color HazeM2(Color weatherFog, Color authoredHaze, Color authoredFog)
        {
            return new Color(Mathf.Clamp01(weatherFog.r + authoredHaze.r - authoredFog.r), Mathf.Clamp01(weatherFog.g + authoredHaze.g - authoredFog.g),
                             Mathf.Clamp01(weatherFog.b + authoredHaze.b - authoredFog.b), authoredHaze.a);
        }

        void ApplyHaze(Color fog, Vector3 toSun, Color authoredFog)
        {
            mpb ??= new MaterialPropertyBlock();
            int n = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null) continue;
                var mat = r.sharedMaterial;
                if (mat == null || mat.shader == null || mat.shader.name != "SkiView/BackdropHaze") continue;
                r.GetPropertyBlock(mpb);
                if (mat.HasProperty("_HazeColor"))
                {
                    Color authored = mat.GetColor("_HazeColor");   // shared .mat read only
                    Color h = HazeM2(fog, authored, authoredFog);
                    mpb.SetColor("_HazeColor", h);
                    if (!loggedOn && n < 12) Debug.Log($"[SkiView] weather haze {r.name}: authored=({authored.r:0.###},{authored.g:0.###},{authored.b:0.###}) lakeFog=({authoredFog.r:0.###},{authoredFog.g:0.###},{authoredFog.b:0.###}) -> ({h.r:0.###},{h.g:0.###},{h.b:0.###})");   // M2: log both
                }
                if (mat.HasProperty("_SunDir")) mpb.SetVector("_SunDir", new Vector4(toSun.x, toSun.y, toSun.z, 0f));
                r.SetPropertyBlock(mpb);
                n++;
            }
            if (!loggedOn) Debug.Log($"[SkiView] weather haze renderers={n} _HazeColor=weather fog + authored offset (M2; MPB, shared .mat not dirtied)");
        }

        /// <summary>r1 glassy look slice (look=1 only). Runtime instance of each SkiView/Water material; relative to the authored values so
        /// identity is whatever the lake baked. Never _SVW1*, _Wake*, _WakeHeight, _SunSpec or any global. Restored in OnDestroy.</summary>
        static bool waterOnlyLog;   // r1.6: logging only (the mist text must not claim a x3 the water-only default never applies)
        static void ApplyGlassyWater()
        {
            RestoreWater();
            int n = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var mat = r != null ? r.sharedMaterial : null;
                if (mat == null || mat.shader == null || mat.shader.name != "SkiView/Water") continue;
                var inst = new Material(mat) { name = mat.name + " (SkiViewWeather glassy)", hideFlags = HideFlags.DontSave };
                if (inst.HasProperty("_GlassyRipple")) inst.SetFloat("_GlassyRipple", mat.GetFloat("_GlassyRipple") * GlassyRippleMul);
                if (inst.HasProperty("_RippleStrength")) inst.SetFloat("_RippleStrength", mat.GetFloat("_RippleStrength") * GlassyRippleStrengthMul);
                if (inst.HasProperty("_ReflDistort")) inst.SetFloat("_ReflDistort", mat.GetFloat("_ReflDistort") * GlassyReflDistortMul);
                foreach (var w in WaveProps)
                    if (inst.HasProperty(w)) { var v = mat.GetVector(w); v.z *= GlassySteepMul; inst.SetVector(w, v); }
                waterSwaps.Add((r, mat, inst));
                r.sharedMaterial = inst;
                n++;
            }
            if (!loggedOn) Debug.Log($"[SkiView] weather glassy look (UNTUNED): water renderers={n} glassyRipple x{GlassyRippleMul:0.###} rippleStrength x{GlassyRippleStrengthMul} steep x{GlassySteepMul} reflDistort x{GlassyReflDistortMul} fog {(waterOnlyLog ? "x1 (water-only: lake fog kept)" : "x" + GlassyMistMul)} (runtime instance; shared .mat untouched)");
        }
        static readonly string[] WaveProps = { "_WaveA", "_WaveB", "_WaveC", "_WaveD" };

        static void RestoreWater()
        {
            foreach (var w in waterSwaps)
            {
                if (w.r != null && w.r.sharedMaterial == w.inst) w.r.sharedMaterial = w.shared;   // renderer gone (scene unloaded): nothing to restore
                if (w.inst != null) Object.Destroy(w.inst);                                         // never leak the runtime instance
            }
            waterSwaps.Clear();
        }

        void OnDestroy()
        {
            RestoreVolumeIfNeeded();
            RestoreWater();
            if (skyInst != null) Destroy(skyInst);
        }

        struct Mood
        {
            public string id, hdri;
            public float sunEl, sunAz, sunIntensity, shadowStrength, skyExposure, fogDensity, postExposure, contrast, saturation, temperature, tint;
            public Vector3 sunColor, ambientSky, ambientEquator, ambientGround, fogColor, skyTint;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Mood M(string id, string hdri, float sunEl, float sunAz, float sunIntensity, Vector3 sunColor, float shadowStrength, float skyExposure,
            Vector3 ambientSky, Vector3 ambientEquator, Vector3 ambientGround, Vector3 fogColor, float fogDensity,
            float postExposure, float contrast, float saturation, float temperature, float tint) => new Mood
        {
            id = id, hdri = hdri, sunEl = sunEl, sunAz = sunAz, sunIntensity = sunIntensity, sunColor = sunColor,
            shadowStrength = shadowStrength, skyExposure = skyExposure, ambientSky = ambientSky, ambientEquator = ambientEquator,
            ambientGround = ambientGround, fogColor = fogColor, fogDensity = fogDensity, postExposure = postExposure,
            contrast = contrast, saturation = saturation, temperature = temperature, tint = tint,
            skyTint = new Vector3(0.5f, 0.5f, 0.5f)   // skyTint absent in every locked venue.json; LakeSky neutral
        };

        // Copied from Assets/SkiView/Lakes/<id>/venue.json lake.mood; the trailing hash is the md5 of that file on 2026-12-03 where it still applies.
        // This table is used only by an explicit -weather / SV_WEATHER. A lake's normal look is its scene RenderSettings + Sun, its Volume.asset and
        // venue.json: change those first, then mirror them here (heronmarsh, marrowind and tallpine were re-synced Jan 2027).
        // Spec §8 rounded numbers were stale vs this tree (cedarbend/heronmarsh/marrowind/tallpine). File wins.
        // foliageRim is not a §3 write. Generated/venue.json (skiview) has no mood.
        static readonly Dictionary<string, Mood> Moods = new Dictionary<string, Mood>
        {
            { "cedarbend", M("cedarbend", "kloofendal_overcast_puresky_2k.hdr", 48.3f, 113.1f, 0.9f, V(0.96f, 0.97f, 1.0f), 0.42f, 1.12f,
                V(0.64f, 0.68f, 0.76f), V(0.56f, 0.59f, 0.6f), V(0.22f, 0.24f, 0.19f), V(0.74f, 0.77f, 0.81f), 0.0008f, 0.18f, 8.0f, -6.0f, -3.0f, 0.0f) },          // 8ed7d711
            { "gulfwind", M("gulfwind", "kloofendal_48d_partly_cloudy_puresky_2k.hdr", 45.0f, 122.5f, 1.45f, V(1.0f, 0.965f, 0.9f), 0.8f, 1.05f,
                V(0.58f, 0.64f, 0.8f), V(0.68f, 0.7f, 0.66f), V(0.36f, 0.36f, 0.26f), V(0.74f, 0.8f, 0.88f), 0.0007f, 0.0f, 8.0f, -6.0f, 4.0f, 0.0f) },              // 694356a1
            { "harrowpond", M("harrowpond", "kloofendal_48d_partly_cloudy_puresky_2k.hdr", 41.5f, 97.0f, 1.3f, V(1.0f, 0.97f, 0.9f), 0.78f, 1.0f,
                V(0.56f, 0.64f, 0.8f), V(0.6f, 0.64f, 0.58f), V(0.26f, 0.28f, 0.2f), V(0.76f, 0.82f, 0.9f), 0.00055f, 0.05f, 9.0f, 4.0f, 3.0f, 0.0f) },              // 8574fe15
            { "heronmarsh", M("heronmarsh", "rosendal_park_sunset_puresky_2k.hdr", 10.0f, 290.8f, 1.15f, V(1.0f, 0.82f, 0.64f), 0.7f, 0.95f,
                V(0.52f, 0.58f, 0.66f), V(0.58f, 0.56f, 0.50f), V(0.24f, 0.22f, 0.14f), V(0.76f, 0.78f, 0.76f), 0.0008f, 0.05f, 9.0f, -2.0f, 3.0f, 0.0f) },
            { "marrowind", M("marrowind", "rosendal_park_sunset_puresky_2k.hdr", 10.0f, 68.8f, 1.2f, V(1.0f, 0.82f, 0.64f), 0.68f, 0.95f,
                V(0.5f, 0.56f, 0.7f), V(0.64f, 0.60f, 0.54f), V(0.24f, 0.22f, 0.16f), V(0.78f, 0.78f, 0.76f), 0.00045f, 0.05f, 9.0f, 0.0f, 2.0f, 0.0f) },
            { "saguaro", M("saguaro", "syferfontein_18d_clear_puresky.hdr", 22.3f, 78.0f, 1.4f, V(1.0f, 0.93f, 0.82f), 0.85f, 1.0f,
                V(0.55f, 0.66f, 0.86f), V(0.74f, 0.68f, 0.58f), V(0.36f, 0.3f, 0.24f), V(0.82f, 0.84f, 0.88f), 0.0003f, 0.0f, 9.0f, 2.0f, 4.0f, 0.0f) },              // fd29268b
            { "saltwhite", M("saltwhite", "syferfontein_18d_clear_puresky.hdr", 21.8f, 75.8f, 1.35f, V(1.0f, 0.94f, 0.84f), 0.82f, 1.0f,
                V(0.52f, 0.62f, 0.8f), V(0.62f, 0.64f, 0.62f), V(0.4f, 0.38f, 0.3f), V(0.8f, 0.86f, 0.92f), 0.0004f, -0.05f, 9.0f, 2.0f, 3.0f, 0.0f) },               // 62c0dfbe
            { "tallpine", M("tallpine", "rosendal_park_sunset_puresky_2k.hdr", 14.0f, 287.7f, 1.25f, V(1.0f, 0.80f, 0.60f), 0.68f, 0.92f,
                V(0.62f, 0.7f, 0.88f), V(0.64f, 0.57f, 0.50f), V(0.3f, 0.28f, 0.22f), V(0.82f, 0.80f, 0.76f), 0.00034f, 0.08f, 9.0f, -8.0f, -5.0f, 0.0f) },
            { "villaserena", M("villaserena", "syferfontein_18d_clear_puresky.hdr", 38.0f, 130.8f, 1.45f, V(1.0f, 0.955f, 0.89f), 0.82f, 1.05f,
                V(0.62f, 0.7f, 0.84f), V(0.6f, 0.66f, 0.74f), V(0.36f, 0.38f, 0.28f), V(0.74f, 0.83f, 0.92f), 0.0005f, 0.0f, 10.0f, 4.0f, 4.0f, 0.0f) },              // f1e29674
        };
    }
}
