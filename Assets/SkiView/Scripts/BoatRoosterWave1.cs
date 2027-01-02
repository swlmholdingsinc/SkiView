// Wave 1 (Colin) — backlit droplet rooster tail at the tow-boat stern, plus a soft
// stern-to-skier spray transition. Builds on 6d2n SkiViewSprayParticle (_SV211SprayBacklit)
// and does NOT touch SkiSpray systems (LookFix6d2n owns those). Only game.boatSpray / boatSheet
// plus an optional transition mist we create. No emission-rate fight with SkiViewGame.WaterFx:
// Game keeps the 650/1400 * rooster * quality rates; we only change renderer mode, sheet
// stretch, material, and the extra transition system.
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    [DefaultExecutionOrder(10004)]
    public sealed class BoatRoosterWave1 : MonoBehaviour
    {
        public static bool Parsed;
        public static bool Master = true;
        public static bool Rooster = true;
        public static bool Transition = true;
        static readonly bool MistAllowed = System.Environment.GetEnvironmentVariable("SKIVIEW_W1MIST") != "0";   // 6d2n7 MISTFIX kill switch

        static readonly int ID_Backlit = Shader.PropertyToID("_SV211SprayBacklit");

        SkiViewGame game;
        ParticleSystem transMist;
        Material dropMat;
        bool logged, applied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Parse();
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            Attach();
        }
        static void OnScene(Scene s, LoadSceneMode m) => Attach();

        public static void Parse()
        {
            if (Parsed) return; Parsed = true;
            string env = System.Environment.GetEnvironmentVariable("SKIVIEW_WAVE1") ?? System.Environment.GetEnvironmentVariable("SV_WAVE1");   // fold-in alias
            if (!string.IsNullOrEmpty(env) && (env == "0" || env.ToLowerInvariant() == "off"))
                Master = false;
            var a = System.Environment.GetCommandLineArgs();
            string w1env = System.Environment.GetEnvironmentVariable("SKIVIEW_W1");   // fold-in: same syntax as -svw1, e.g. SKIVIEW_W1=water=0,probe=0
            for (int i = -1; i < a.Length - 1; i++)
            {
                string spec = i < 0 ? w1env : (a[i] == "-svw1" ? a[i + 1] : null);
                if (string.IsNullOrEmpty(spec)) continue;
                foreach (var kv in spec.ToLowerInvariant().Split(','))
                {
                    var p = kv.Split('=');
                    if (p.Length != 2) continue;
                    bool on = p[1] != "0" && p[1] != "off";
                    switch (p[0])
                    {
                        case "on":
                        case "all":
                            Master = on; break;
                        case "rooster":
                            Rooster = on; break;
                        case "transition":
                        case "trans":
                            Transition = on; break;
                    }
                }
            }
            Debug.Log($"[SkiView] wave1 rooster master={Master} rooster={Rooster} transition={Transition}");
        }

        public static BoatRoosterWave1 Attach()
        {
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null) return null;
            var c = g.GetComponent<BoatRoosterWave1>();
            if (c == null) c = g.gameObject.AddComponent<BoatRoosterWave1>();
            c.hideFlags = HideFlags.DontSave;
            c.game = g;
            return c;
        }

        void LateUpdate()
        {
            if (game == null) { game = FindFirstObjectByType<SkiViewGame>(); if (game == null) return; }
            bool on = Master && Rooster;
            var spray = game.boatSpray;
            var sheet = game.boatSheet;
            if (!on)
            {
                if (transMist != null)
                {
                    var em = transMist.emission; em.rateOverTime = 0f;
                }
                return;
            }
            // Droplets: Stretch -> Billboard so 6d2n sun-forward backlit shader reads as water, not grey streaks.
            // Sheet: keep a short stretch (transom sheet is a film, not a droplet).
            ConvBillboard(spray);
            ShrinkSheet(sheet, 0.030f, 1.20f);
            EnsureDropMat(spray);
            if (LookFixBacklit())
            {
                // Shader already keys off the 6d2n global. Re-assert so a late LookFix disable is visible,
                // but do not flip it on if LookFix set spray=0.
                Shader.SetGlobalFloat(ID_Backlit, 1f);
            }
            if (Transition && MistAllowed) TickTransition();
            if (!logged)
            {
                logged = true;
                var rs = spray != null ? spray.GetComponent<ParticleSystemRenderer>() : null;
                Debug.Log($"[SkiView] wave1 rooster spray={(spray != null)} mode={(rs != null ? rs.renderMode.ToString() : "null")} sheet={(sheet != null)} trans={transMist != null} backlit={LookFixBacklit()} quality={SkiViewQuality.Current}");
            }
        }

        static int lookFixBacklit = -1;
        static System.Reflection.FieldInfo lookFixField;
        static bool LookFixBacklit()
        {
            // Default true matches LookFix6d2n.SprayBacklit. If that type is in the build, honour it.
            if (lookFixBacklit < 0)
            {
                var t = System.Type.GetType("SkiView.LookFix6d2n");
                lookFixField = t != null ? t.GetField("SprayBacklit", BindingFlags.Public | BindingFlags.Static) : null;
                lookFixBacklit = 1;
            }
            if (lookFixField == null) return true;
            if (lookFixBacklit < 2)
            {
                object v = lookFixField.GetValue(null);
                lookFixBacklit = v is bool bv && bv ? 3 : 2;
            }
            return lookFixBacklit == 3;
        }

        static void ConvBillboard(ParticleSystem ps)
        {
            if (ps == null) return;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r == null) return;
            if (r.renderMode == ParticleSystemRenderMode.Stretch)
            {
                r.renderMode = ParticleSystemRenderMode.Billboard;
                r.velocityScale = 0f;
                r.lengthScale = 1f;
            }
        }

        static void ShrinkSheet(ParticleSystem ps, float vel, float len)
        {
            if (ps == null) return;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r == null || r.renderMode != ParticleSystemRenderMode.Stretch) return;
            r.velocityScale = vel;
            r.lengthScale = len;
        }

        void EnsureDropMat(ParticleSystem ps)
        {
            if (applied || ps == null) return;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r == null) return;
            // Prefer the 6d2n (or shipping) SkiView/SprayParticle already on the system. Only swap if
            // something else landed on the renderer — never invent a second spray shader.
            var sh = Shader.Find("SkiView/SprayParticle");
            if (sh != null && (r.sharedMaterial == null || r.sharedMaterial.shader != sh))
            {
                // ART-1 rev3: new Material(sh) leaves _BaseMap null (shader default is the string
                // "white"; GetTexture returns null). That is GUARD who=boatrooster-drop in Diego's
                // r12r4a audit. Boat_PropDroplets already had Spray_drop / spray_drop at
                // wall125-ensure; this swap still ran because Shader.Find is a different Shader
                // object than the one on the shared .mat. Bind spray_drop the same way the other
                // drop emitters do: clone a scene SprayParticle material that already has the tex
                // (Spray_drop.mat -> Assets/SkiView/Generated/spray_drop.png, guid
                // 822eef483db550cf99e1c5260140fb0f), or SetTexture from that tex. Guard stays a
                // safety net and must not fire once the bind holds.
                if (dropMat == null) dropMat = SprayTexGuard.Guarded(MakeDropMat(sh, r.sharedMaterial), "boatrooster-drop", true);   // ART-1
                r.sharedMaterial = dropMat;
            }
            applied = true;
        }

        // Resolution order (keep in sync with tools/test-spraydrop-bind.cs): existing renderer
        // mat, then any in-scene SprayParticle whose _BaseMap is spray_drop, then
        // Resources.Load("spray_drop") (not under Resources in the tree; last resort).
        static Material MakeDropMat(Shader sh, Material existing)
        {
            var src = DropSource(existing);
            var m = src != null
                ? new Material(src) { name = "BoatRoosterWave1_Drop", hideFlags = HideFlags.HideAndDontSave }
                : new Material(sh) { name = "BoatRoosterWave1_Drop", hideFlags = HideFlags.HideAndDontSave };
            var tex = SprayDropTex(src != null ? src : existing);
            if (tex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            return m;
        }

        public static string ResolveSprayDropName(string existing, string[] siblings, string resources)
        {
            if (IsDropName(existing)) return existing;
            if (siblings != null)
                for (int i = 0; i < siblings.Length; i++)
                    if (IsDropName(siblings[i])) return siblings[i];
            if (IsDropName(resources)) return resources;
            return null;
        }

        static bool IsDropName(string n) { return n == "spray_drop"; }

        static Material DropSource(Material existing)
        {
            if (IsDropMat(existing)) return existing;
            var rs = Object.FindObjectsOfType<ParticleSystemRenderer>();
            Material any = null;
            for (int i = 0; i < rs.Length; i++)
            {
                var m = rs[i] != null ? rs[i].sharedMaterial : null;
                if (!IsDropMat(m)) continue;
                if (m.name == "Spray_drop" || (m.name != null && m.name.StartsWith("Spray_drop"))) return m;
                if (any == null) any = m;
            }
            return any;
        }

        static bool IsDropMat(Material m)
        {
            if (m == null || m.shader == null || m.shader.name != "SkiView/SprayParticle") return false;
            return SprayDropTexFrom(m) != null;
        }

        static Texture SprayDropTex(Material prefer)
        {
            var t = SprayDropTexFrom(prefer);
            if (t != null) return t;
            var rs = Object.FindObjectsOfType<ParticleSystemRenderer>();
            for (int i = 0; i < rs.Length; i++)
            {
                t = SprayDropTexFrom(rs[i] != null ? rs[i].sharedMaterial : null);
                if (t != null) return t;
            }
            return Resources.Load<Texture2D>("spray_drop");
        }

        static Texture SprayDropTexFrom(Material m)
        {
            if (m == null || !m.HasProperty("_BaseMap")) return null;
            var t = m.GetTexture("_BaseMap");
            if (t == null || t == Texture2D.whiteTexture) return null;
            return t.name == "spray_drop" ? t : null;
        }

        void TickTransition()
        {
            if (game.boatSprayPoint == null || game.skier == null) return;
            if (transMist == null) transMist = MakeMist();
            if (transMist == null) return;
            // Midpoint on the water between transom spray and the skier, slightly aft of mid-rope.
            Vector3 a = game.boatSprayPoint.position; a.y = 0.05f;
            Vector3 b = game.skier.position; b.y = 0.05f;
            Vector3 mid = Vector3.Lerp(a, b, 0.35f);
            transMist.transform.position = mid;
            Vector3 aft = (a - b); aft.y = 0f;
            if (aft.sqrMagnitude > 1e-4f) transMist.transform.rotation = Quaternion.LookRotation(aft.normalized, Vector3.up);
            var q = SkiViewQuality.Current;
            float scale = SkiViewQuality.Spray * (q == SkiViewQuality.Preset.Low ? 0.35f : q == SkiViewQuality.Preset.Med ? 0.70f : 1f);
            // Low: very small extra rate so the p95 budget stays with existing boatSpray/sheet.
            var em = transMist.emission;
            em.rateOverTime = 180f * scale;
        }

        ParticleSystem MakeMist()
        {
            var go = new GameObject("BoatRoosterWave1_TransitionMist") { hideFlags = HideFlags.DontSave };
            var ps = go.AddComponent<ParticleSystem>();
            SkiSpray.RegisterSpraySystem(ps);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.70f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
            main.startColor = new Color(0.85f, 0.90f, 0.93f, 0.35f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = SkiViewQuality.Current == SkiViewQuality.Preset.Low ? 80 : SkiViewQuality.Current == SkiViewQuality.Preset.Med ? 160 : 240;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 18f;
            sh.radius = 0.8f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            // 6d2n7 MISTFIX (Colin): never leave the AddComponent default particle material on the
            // renderer. It is a built-in-pipeline shader and draws MAGENTA under URP whenever
            // Shader.Find("SkiView/SprayParticle") misses (stripped / not referenced in the store build).
            // 1) clone the game's own boat spray/sheet material (guaranteed in the build), 2) Shader.Find,
            // 3) otherwise hide the mist renderer (fail closed, logged). Env SKIVIEW_W1MIST=0 disables mist.
            var m = MistMaterial();
            if (m != null) r.sharedMaterial = m;
            else
            {
                r.enabled = false;
                var em0 = ps.emission; em0.enabled = false;
                Debug.LogWarning("[SkiView] wave1 mistfix: no SkiView/SprayParticle material available -> transition mist OFF (no magenta)");
            }
            Debug.Log($"[SkiView] wave1 mistfix src={mistSrc} renderer={r.enabled}");
            return ps;
        }

        string mistSrc = "none";
        Material MistMaterial()
        {
            Material src = null;
            foreach (var p in new[] { game != null ? game.boatSpray : null, game != null ? game.boatSheet : null })
            {
                if (p == null) continue;
                var pr = p.GetComponent<ParticleSystemRenderer>();
                var sm = pr != null ? pr.sharedMaterial : null;
                if (sm != null && sm.shader != null && sm.shader.name == "SkiView/SprayParticle" && sm.shader.isSupported) { src = sm; mistSrc = "boatSpray-material"; break; }
            }
            if (src != null) return SprayTexGuard.Guarded(new Material(src) { name = "BoatRoosterWave1_Mist", hideFlags = HideFlags.HideAndDontSave }, "boatrooster-mist", true);   // ART-1
            var sh = Shader.Find("SkiView/SprayParticle");
            if (sh != null && sh.isSupported) { mistSrc = "Shader.Find"; return SprayTexGuard.Guarded(new Material(sh) { name = "BoatRoosterWave1_Mist", hideFlags = HideFlags.HideAndDontSave }, "boatrooster-mist", true); }   // ART-1
            mistSrc = "none";
            return null;
        }

        void OnDisable()
        {
            if (transMist != null)
            {
                var em = transMist.emission; em.rateOverTime = 0f;
            }
        }
    }
}
