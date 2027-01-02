// Wave 2 skis fine-tune (Colin, skis-r1, Dec 11 2026): ski look + ski-edge spray / rooster-tail emitter attachment. RENDER-ONLY.
// Stock URP Lit + C# only (no Shader Graph, no custom shader). Two jobs, both presentation:
//  (1) EMIT: SkiSpray.Drive places every emitter at transform.position + skiFwd * (-0.72 + 1.67 f) (f = tailZ / sheetZ / bootsZ, Vector3.Lerp
//      clamps f to 0..1), i.e. it assumes the SkiSpray root sits ~0.72 m ahead of the tail. The live slalom V3 (v3 at z 0.671, mesh tail 0.677
//      behind its root) and TrickSki_V1 (z 0.56, centred 1.092 m) put the SkiSpray root at the TAIL, so the rooster / foam start ~0.64 m behind
//      the ski (floating), the #125 wall launches ~0.22 m behind the tail, and Setup.cs:208 writes a METRE value (SprayEmitter z) into the 0..1
//      tailZ. This component measures each ski in its SkiSpray root frame (Nora's child anchors first, Renderer.localBounds fallback) and writes
//      tailZ / sheetZ / bootsZ so the existing lerp lands on the real tail / fin, rail station and front binding of slalom, jump (L+R) and trick.
//      After SkiSpray.Drive (SkiViewGame.Update, order 0) and before the particle update (PreLateUpdate), it moves the sheet / #125 wall / boot
//      spray from SkiSpray's fixed 0.06-0.08 m side offset (inside the 0.088 / 0.110 / 0.140 m half-widths) to the engaged rail + 12 mm.
//  (2) LOOK: subtle spray-driven wet lift on URP Lit ski hull / binding-shell slots only: _Smoothness multiplier by MPB, 1.0 at baseline (the
//      MaskMS alpha carries the final wet-in-water sheen; Setup sets _Smoothness 1 / _Metallic 1 / _BumpScale 1), lifted only while that ski's
//      own spray is alive, capped so the slot's brightest MaskMS texel never exceeds 0.88. Metal (fin, wing, screws, buckles) and neoprene liner
//      are never written. Non-URP-Lit ski materials (live SkiView/ClearCoatSki) are skipped and counted.
// Never reads or writes SkierSim, BoatPath, Kelvin wake, scoring, emission rates, particle counts caps or SkiViewQuality (spray reads
// particleCount / maxParticles only as a 0..1 wetness cue). Zero per-frame GC: scans (names, sharedMaterials) run only when a ski's
// active-children signature changes.
// Kill switch: -wave2skis 0  or  SKIVIEW_WAVE2_SKIS=0 (arg wins; default ON). Off = the component is never created (legacy bit-exact).
// Partial: -wave2skis emit=0,rail=0,look=0,log=1. Developer log only; nothing is player-visible.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    [DefaultExecutionOrder(10012)]
    public sealed class SkiLookWave2 : MonoBehaviour
    {
        public struct Cfg { public bool master, emit, rail, look, log; public string src; }

        // Child anchor names Nora bakes on each ski root (see COORD-NORA.md). Local axes: +Z = tip, +Y = up (deck normal), +X = skier right.
        public const string AnchorBevelL = "Anchor_BevelL", AnchorBevelR = "Anchor_BevelR", AnchorTail = "Anchor_Tail", AnchorFin = "Anchor_Fin";
        /// <summary>SkiSpray.Drive span: f = 0 -> root - 0.72 * fwd, f = 1 -> root + 0.95 * fwd (SkiSpray.cs Drive / DriveTurnWall125).</summary>
        public const float SpanBack = 0.72f, SpanFwd = 0.95f;
        public const float SheetAt = 0.55f;          // live sheetZ intent: 0.55 of the ski from the tail
        public const float RailGap = 0.012f;         // spray leaves 12 mm outside the rail
        public const float SmoothCap = 0.88f;        // wet ceiling (Nora lock)
        public const float HullAmax = 0.83f, ShellAmax = 0.58f;   // brightest MaskMS A per slot (Nora 8:46 PM: gloss carbon 0.80-0.83, baked max 0.8275 -> full +0.05 wet pop, 0.83 x 1.0602 = 0.88; boot shell 0.48-0.58)
        public const float HullLift = 0.05f, ShellLift = 0.05f;   // wanted lift at the slot median before the cap

        static Cfg cfg; static bool parsed, booted;
        static readonly int ID_Smooth = Shader.PropertyToID("_Smoothness");
        static readonly int ID_MSMap = Shader.PropertyToID("_MetallicGlossMap");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { parsed = false; booted = false; }

        public static Cfg Parse(string env, string arg)
        {
            var c = new Cfg { master = true, emit = true, rail = true, look = true, log = false, src = "default" };
            Apply(ref c, env, "env"); Apply(ref c, arg, "arg");
            return c;
        }
        static void Apply(ref Cfg c, string spec, string src)
        {
            if (string.IsNullOrEmpty(spec)) return;
            c.src = src;
            foreach (var raw in spec.ToLowerInvariant().Split(','))
            {
                string kv = raw.Trim(); if (kv.Length == 0) continue;
                int e = kv.IndexOf('=');
                string k = e < 0 ? "on" : kv.Substring(0, e), v = e < 0 ? kv : kv.Substring(e + 1);
                bool on = !(v == "0" || v == "off" || v == "false" || v == "no");
                switch (k)
                {
                    case "on": case "all": case "master": c.master = on; break;
                    case "emit": case "anchors": c.emit = on; break;
                    case "rail": c.rail = on; break;
                    case "look": case "wet": c.look = on; break;
                    case "log": c.log = on; break;
                }
            }
        }
        public static Cfg Current { get { if (!parsed) { parsed = true; cfg = Parse(System.Environment.GetEnvironmentVariable("SKIVIEW_WAVE2_SKIS"), SkiViewArgs.Get("wave2skis")); } return cfg; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (booted) return; booted = true;
            var c = Current;
            Debug.Log(string.Format("[SkiView] wave2-skis {0} emit={1} rail={2} look={3} src={4} (render-only; SkierSim/BoatPath/Kelvin/scoring untouched; kill: -wave2skis 0 | SKIVIEW_WAVE2_SKIS=0)",
                c.master ? "on" : "off", c.emit ? 1 : 0, c.rail ? 1 : 0, c.look ? 1 : 0, c.src));
            if (!c.master) return;
            var go = new GameObject("SkiLookWave2"); DontDestroyOnLoad(go); go.AddComponent<SkiLookWave2>();
        }

        /// <summary>Pure helper (unit-testable): the SkiSpray fraction whose lerp lands at local z (metres along the ski from the SkiSpray root).</summary>
        public static float FracFor(float z) { return Mathf.Clamp01((z + SpanBack) / (SpanBack + SpanFwd)); }
        /// <summary>Pure helper: front-heel ratio from the tail by ski length (trick 0.500 L, jump 0.420 L, slalom 0.445 L; Nora wave2-pro-skis REPORT).</summary>
        public static float HeelRatio(float len) { return len < 1.30f ? 0.500f : (len > 1.95f ? 0.420f : 0.445f); }
        /// <summary>Pure helper: largest smoothness multiplier for a slot (wanted lift at its median, capped at SmoothCap on its brightest texel).</summary>
        public static float MulMax(float aMax, float lift) { float aMed = aMax - 0.05f; return Mathf.Max(1f, Mathf.Min(1f + lift / Mathf.Max(0.05f, aMed), SmoothCap / Mathf.Max(0.05f, aMax))); }

        const int MaxSlots = 24;
        sealed class Track
        {
            public SkiSpray s; public Transform root; public Transform ski; public Vector3 axDir; public int side; public int sig = int.MinValue;   // ski = node whose subtree holds this ski's geometry/anchors (jump: the SprayEmitter's parent)
            public float tailF, sheetF, bootsF, halfW = 0.088f, len; public bool ok; public byte srcTail, srcSheet;   // 0 none 1 anchor 2 socket 3 legacy empty 4 bounds
            public readonly Renderer[] rs = new Renderer[MaxSlots]; public readonly int[] idx = new int[MaxSlots]; public readonly float[] mul = new float[MaxSlots], baseS = new float[MaxSlots]; public readonly Material[] baseMat = new Material[MaxSlots];
            public int n, skipped; public float wet, lastMul;
        }
        static readonly string[] SkiLookKeys = { "skilook_0", "skilook_1", "skilook_2", "skilook_3", "skilook_4", "skilook_5", "skilook_6", "skilook_7", "skilook_8", "skilook_9", "skilook_10" };
        readonly Track[] tracks = { new Track(), new Track(), new Track() };   // 0 slalom/trick (game.ski), 1 jump L, 2 jump R
        readonly List<Renderer> rbuf = new List<Renderer>(64);
        readonly List<Material> mbuf = new List<Material>(8);
        MaterialPropertyBlock mpb;
        SkiViewGame game; Transform lastSki; SkiSpray skiSpray; int findCooldown;

        void Awake() { if (mpb == null) mpb = new MaterialPropertyBlock(); SceneManager.sceneLoaded += OnScene; }
        void OnDestroy() { SceneManager.sceneLoaded -= OnScene; }
        void OnScene(Scene s, LoadSceneMode m) { game = null; lastSki = null; skiSpray = null; findCooldown = 0; for (int i = 0; i < tracks.Length; i++) { tracks[i].s = null; tracks[i].sig = int.MinValue; tracks[i].n = 0; } }

        void Update()
        {
            if (game == null) { if (--findCooldown > 0) return; findCooldown = 60; game = FindFirstObjectByType<SkiViewGame>(); if (game == null) return; }
            if (game.ski != lastSki) { lastSki = game.ski; skiSpray = lastSki != null ? lastSki.GetComponent<SkiSpray>() : null; }
            Step(tracks[0], skiSpray);
            Step(tracks[1], game.jumpSprayL);
            Step(tracks[2], game.jumpSprayR);
        }

        void Step(Track t, SkiSpray s)
        {
            if (s != t.s) { RestoreLook(t); t.s = s; t.root = s != null ? s.transform : null; t.ski = SkiOf(t.root); t.side = SideOf(t.root); t.sig = int.MinValue; }
            if (s == null || !s.isActiveAndEnabled) return;
            int sig = Signature(t.root) ^ (t.ski != t.root && t.ski != null ? Signature(t.ski) : 0);
            if (sig != t.sig) { RestoreLook(t); t.sig = sig; Scan(t); }
            if (!t.ok) return;
            var c = Current;
            if (c.emit)
            {   // re-asserted every frame: Setup.cs:208 rewrites tailZ (in metres) on every ski pick
                if (s.tailZ != t.tailF) s.tailZ = t.tailF;
                if (s.sheetZ != t.sheetF) s.sheetZ = t.sheetF;
                if (s.bootsZ != t.bootsF) s.bootsZ = t.bootsF;
            }
            if (c.rail) Rail(t, s);
            if (c.look) Look(t, s);
        }

        static int Signature(Transform root)
        {
            int h = root.childCount * 31;
            for (int i = 0; i < root.childCount; i++) { var ch = root.GetChild(i); h = h * 486187739 + (ch.gameObject.activeSelf ? ch.GetInstanceID() : 7); }
            return h;
        }

        // ---------------------------------------------------------------- measure (scan time only)
        void Scan(Track t)
        {
            t.ok = false; t.n = 0; t.skipped = 0;
            var root = t.root;
            if (t.ski == null) t.ski = SkiOf(root);
            var ski = t.ski != null ? t.ski : root;
            t.axDir = Vector3.zero;   // ski forward in the SkiSpray root frame: longest hull axis, signed toward the tip (slalom/trick +Z; the live
                                      // jump SprayEmitter_L/R is +90 deg X and the jump ski node runs along +Y, so it is resolved from geometry)
            Renderer hull = null; float bestLen = 0f; Vector3 hMin = Vector3.zero, hMax = Vector3.zero; int ax = 2;
            ski.GetComponentsInChildren(true, rbuf);   // jump: the mesh siblings live under the ski node, not under its SprayEmitter
            for (int i = 0; i < rbuf.Count; i++)
            {
                var r = rbuf[i];
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.enabled || !r.gameObject.activeInHierarchy || r.GetComponent<ParticleSystem>() != null) continue;
                string rn = r.name.ToLowerInvariant();
                if (rn.Contains("boot") || rn.Contains("bind") || rn.Contains("strap") || rn.Contains("fin") || rn.Contains("wing") || rn.Contains("plate") || rn.Contains("hardware")) continue;
                Vector3 mn, mx; LocalAabb(root, r, out mn, out mx);
                Vector3 e = mx - mn; int k = e.x >= e.y && e.x >= e.z ? 0 : (e.y >= e.z ? 1 : 2); float ext = e[k];
                if (ext > bestLen) { bestLen = ext; hull = r; hMin = mn; hMax = mx; ax = k; }
            }
            if (hull == null || bestLen < 0.5f) return;
            // tip sign: tail-end markers sit at the tail (slalom/trick/jump SprayEmitter, FinTip, Nora Anchor_Tail / Anchor_Fin); the hull centre is
            // on the tip side of them. Without a marker: the ski node's +Z points to the tip (V3 laid flat by AlignSkiV3207), else the hull's longer reach.
            Vector3 u = ax == 0 ? Vector3.right : ax == 1 ? Vector3.up : Vector3.forward;
            float mid = 0.5f * Vector3.Dot(hMin + hMax, u), sgn;
            Transform mk = FindAnchor(ski, AnchorTail, t.side) ?? FindAnchor(ski, AnchorFin, t.side) ?? FindSided(ski, "FinTip", t.side) ?? FindSided(ski, "SprayEmitter", t.side);
            float mkA = mk != null ? Vector3.Dot(root.InverseTransformPoint(mk.position), u) : 0f;
            if (mk != null && Mathf.Abs(mid - mkA) > 0.1f) sgn = Mathf.Sign(mid - mkA);
            else
            {
                Vector3 fS = root.InverseTransformDirection(ski.forward);
                if (Mathf.Abs(fS[ax]) > 0.5f) sgn = Mathf.Sign(fS[ax]);
                else sgn = Mathf.Abs(Vector3.Dot(hMax, u)) >= Mathf.Abs(Vector3.Dot(hMin, u)) ? 1f : -1f;
            }
            t.axDir = ax == 0 ? new Vector3(sgn, 0f, 0f) : ax == 1 ? new Vector3(0f, sgn, 0f) : new Vector3(0f, 0f, sgn);
            float c0 = Vector3.Dot(hMin, t.axDir), c1 = Vector3.Dot(hMax, t.axDir); float zTail = Mathf.Min(c0, c1), len = Mathf.Abs(c1 - c0); t.len = len;
            // rooster / foam station: Anchor_Fin > Anchor_Tail > W2 socket <Ski>_Tail > legacy FinTip / SprayEmitter > bounds tail + 2 cm
            Transform a;
            float zR; byte sr;
            if ((a = FindAnchor(ski, AnchorFin, t.side)) != null) { zR = Along(t, a); sr = 1; }
            else if ((a = FindAnchor(ski, AnchorTail, t.side)) != null) { zR = Along(t, a); sr = 1; }
            else if ((a = FindSided(ski, "_Tail", t.side)) != null) { zR = Along(t, a); sr = 2; }
            else if ((a = FindSided(ski, "FinTip", t.side) ?? FindSided(ski, "SprayEmitter", t.side)) != null) { zR = Along(t, a); sr = 3; }
            else { zR = zTail + 0.02f; sr = 4; }
            zR = Mathf.Max(zR, zTail);   // never behind the tail
            // rail station + half-width: Anchor_BevelL/R > bounds (0.55 L from the tail, max half-width)
            var bl = FindAnchor(ski, AnchorBevelL, t.side); var br = FindAnchor(ski, AnchorBevelR, t.side);
            float zS, hw; byte ss;
            if (bl != null && br != null)
            {
                Vector3 pl = root.InverseTransformPoint(bl.position), pr = root.InverseTransformPoint(br.position);
                zS = 0.5f * Vector3.Dot(pl + pr, t.axDir);
                Vector3 lat = pr - pl; lat -= t.axDir * Vector3.Dot(lat, t.axDir);   // rail-to-rail span across the ski
                hw = 0.5f * lat.magnitude; ss = 1;
            }
            else { zS = zTail + SheetAt * len; hw = 0.5f * Vector3.Dot(hMax - hMin, AbsV(Vector3.Cross(t.axDir, Vector3.up))); ss = 4; }   // width axis = across the ski
            // boot spray at the front heel: W2 socket <Ski>_Origin_FrontHeel / legacy FrontBoot > length ratio
            float zB;
            if ((a = FindSided(ski, "_Origin_FrontHeel", t.side) ?? FindSided(ski, "FrontBoot", t.side)) != null) zB = Along(t, a);
            else zB = zTail + HeelRatio(len) * len;
            t.tailF = FracFor(zR); t.sheetF = FracFor(zS); t.bootsF = FracFor(zB);
            t.halfW = Mathf.Clamp(hw, 0.05f, 0.20f); t.srcTail = sr; t.srcSheet = ss; t.ok = true;
            ScanLook(t);
            if (Current.log)
                Debug.Log(string.Format("[SkiView] wave2-skis bind {0} hull={1} len={2:F3} tail={3:F3}({4}) sheet={5:F3}({6}) boots={7:F3} halfW={8:F3} f={9:F3}/{10:F3}/{11:F3} wetSlots={12} skipped={13}",
                    root.name + " on " + ski.name, hull.name, len, zR, sr, zS, ss, zB, t.halfW, t.tailF, t.sheetF, t.bootsF, t.n, t.skipped));
        }

        static void LocalAabb(Transform root, Renderer r, out Vector3 mn, out Vector3 mx)
        {
            Bounds b = r.localBounds; Matrix4x4 m = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
            mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); mx = -mn;
            for (int i = 0; i < 8; i++)
            {
                var p = m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
            }
        }

        /// <summary>Ski node for a SkiSpray root: itself when it carries the ski geometry (slalom/trick ski root); otherwise its parent when the
        /// SkiSpray sits on a child marker (live jump: SkiSpray on SprayEmitter_L/R under JumpSki_L/R). Scan time only.</summary>
        static Transform SkiOf(Transform root)
        {
            if (root == null) return null;
            if (HasHull(root, false)) return root;
            var p = root.parent;
            if (p != null && HasHull(p, true)) return p;
            return root;
        }
        static bool HasHull(Transform t, bool kidsOnly)
        {
            if (!kidsOnly && IsHull(t)) return true;
            for (int i = 0; i < t.childCount; i++) if (IsHull(t.GetChild(i))) return true;
            return false;
        }
        static bool IsHull(Transform t)
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("boot") || n.Contains("bind") || n.Contains("strap") || n.Contains("fin") || n.Contains("wing") || n.Contains("plate") || n.Contains("hardware")) return false;
            var r = t.GetComponent<Renderer>();
            return r is MeshRenderer || r is SkinnedMeshRenderer;
        }
        /// <summary>0 = unsuffixed ski (slalom/trick), 1 = L ski, 2 = R ski, from the SkiSpray root name or its parent's (SprayEmitter_L, JumpSki_L).</summary>
        static int SideOf(Transform root)
        {
            if (root == null) return 0;
            if (root.name.EndsWith("_L", System.StringComparison.Ordinal)) return 1;
            if (root.name.EndsWith("_R", System.StringComparison.Ordinal)) return 2;
            var p = root.parent;
            if (p != null && p.name.EndsWith("_L", System.StringComparison.Ordinal)) return 1;
            if (p != null && p.name.EndsWith("_R", System.StringComparison.Ordinal)) return 2;
            return 0;
        }
        static Vector3 AbsV(Vector3 v) { return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)); }
        static float Along(Track t, Transform a) { return Vector3.Dot(t.root.InverseTransformPoint(a.position), t.axDir); }

        /// <summary>Nora anchor lookup: exact name first (slalom/trick Anchor_BevelL ...), else the jump pair's _L / _R suffixed name
        /// (Anchor_BevelL_L on the L ski, Anchor_BevelL_R on the R ski). If this ski's side is unknown, either suffix is accepted.</summary>
        static Transform FindAnchor(Transform ski, string key, int side)
        {
            var e = FindActive(ski, key, false); if (e != null) return e;
            if (side != 2 && (e = FindActive(ski, key + "_L", false)) != null) return e;
            if (side != 1 && (e = FindActive(ski, key + "_R", false)) != null) return e;
            return null;
        }
        /// <summary>Legacy / socket marker: exact key, key_L / key_R by side, or suffix key (W2 <Ski>_Tail).</summary>
        static Transform FindSided(Transform ski, string key, int side)
        {
            var e = FindAnchor(ski, key, side); if (e != null) return e;
            return FindActive(ski, key, true);
        }

        /// <summary>Depth-first, active subtrees only (a hidden colourway / binding variant never wins). suffix = name ends with key.</summary>
        static Transform FindActive(Transform t, string key, bool suffix)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i); if (!c.gameObject.activeSelf) continue;
                string n = c.name;
                if (suffix ? n.EndsWith(key, System.StringComparison.Ordinal) : n == key) return c;
                var f = FindActive(c, key, suffix); if (f != null) return f;
            }
            return null;
        }

        // ---------------------------------------------------------------- rail offset (every frame, after SkiSpray.Drive)
        void Rail(Track t, SkiSpray s)
        {
            Vector3 o = t.root.position, f = t.root.TransformDirection(t.axDir); f.y = 0f;   // ski forward, not the emitter's +Z (jump SprayEmitter is +90 deg X)
            if (f.sqrMagnitude < 1e-6f) return; f.Normalize();
            Vector3 side;
            if (!RailMove(s.sheet, o, f, t.halfW + RailGap, out side)) return;   // the sheet is the side reference (SkiSpray puts it on the away rail)
            RailMove(s.wall125, o, f, t.halfW + RailGap, out _);
            RailMove(s.wallEdge125, o, f, t.halfW + RailGap, out _);
            if (s.legs != null)
            {   // boot spray: centred on the binding in SkiSpray; moved to the engaged rail at the same station (idempotent)
                var lt = s.legs.transform; Vector3 p = lt.position, d = p - o; d.y = 0f;
                Vector3 onAxis = o + f * Vector3.Dot(d, f); onAxis.y = p.y;
                lt.position = onAxis + side * (0.85f * t.halfW);
            }
        }
        /// <summary>Moves an emitter that SkiSpray offset sideways (2..20 cm) from the ski axis line to exactly dist from it. Idempotent.</summary>
        static bool RailMove(ParticleSystem ps, Vector3 o, Vector3 f, float dist, out Vector3 side)
        {
            side = Vector3.zero;
            if (ps == null) return false;
            var tr = ps.transform; Vector3 p = tr.position, d = p - o; d.y = 0f;
            Vector3 lat = d - f * Vector3.Dot(d, f);
            float m = lat.magnitude;
            if (m < 0.02f || m > 0.20f) return false;
            side = lat / m;
            tr.position = p + side * (dist - m);
            return true;
        }

        // ---------------------------------------------------------------- wet look (MPB on URP Lit hull / shell slots only)
        void ScanLook(Track t)
        {
            for (int i = 0; i < rbuf.Count; i++)
            {
                var r = rbuf[i];
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.gameObject.activeInHierarchy || r.GetComponent<ParticleSystem>() != null) continue;
                r.GetSharedMaterials(mbuf);
                for (int k = 0; k < mbuf.Count && t.n < MaxSlots; k++)
                {
                    var m = mbuf[k]; if (m == null) continue;
                    float mx = SlotMul(m.name.ToLowerInvariant());
                    if (mx <= 1f) continue;
                    if (m.shader == null || m.shader.name != "Universal Render Pipeline/Lit" || !m.HasProperty(ID_MSMap) || m.GetTexture(ID_MSMap) == null || !m.HasProperty(ID_Smooth)) { t.skipped++; continue; }
                    t.rs[t.n] = r; t.idx[t.n] = k; t.mul[t.n] = mx; t.baseS[t.n] = m.GetFloat(ID_Smooth); t.baseMat[t.n] = SrpVariantMaterialCache.ResolveBase(m); t.n++;
                }
            }
            t.wet = 0f; t.lastMul = 0f;
        }
        /// <summary>Pure classifier: max multiplier for a material name (1 = never written: metal, neoprene liner, unknown).</summary>
        public static float SlotMul(string n)
        {
            if (n.Contains("alumin") || n.Contains("metal") || n.Contains("steel") || n.Contains("screw") || n.Contains("buckle") || n.Contains("hardware")
                || n.Contains("fin") || n.Contains("wing") || n.Contains("liner") || n.Contains("neoprene") || n.Contains("strap")) return 1f;
            if (n.Contains("bindingshell") || n.Contains("boot_shell") || n.Contains("bootshell") || n.Contains("shell")) return MulMax(ShellAmax, ShellLift);
            if (n.Contains("_hull") || n.Contains("top") || n.Contains("base") || n.Contains("sidewall") || n.Contains("skin")) return MulMax(HullAmax, HullLift);
            return 1f;
        }

        void Look(Track t, SkiSpray s)
        {
            if (t.n == 0) return;
            float target = 0f;
            if (s.sheet != null && s.rooster != null)
            {
                int cap = s.sheet.main.maxParticles + s.rooster.main.maxParticles;
                if (cap > 0) target = Mathf.Clamp01((s.sheet.particleCount + s.rooster.particleCount) / (0.35f * cap));
            }
            float dt = Time.deltaTime, tau = target > t.wet ? 0.12f : 1.4f;   // fast wet-up in the cut, slow sheeting off
            t.wet += (target - t.wet) * (1f - Mathf.Exp(-dt / tau));
            float w = t.wet < 0.01f ? 0f : t.wet;
            int step = Mathf.RoundToInt(Mathf.Clamp01(w) * 10f);
            float q = step / 10f;
            if (q == t.lastMul) return;
            t.lastMul = q;
            for (int i = 0; i < t.n; i++)
            {
                var r = t.rs[i]; var bm = t.baseMat[i]; if (r == null || bm == null) continue;
                if (step == 0) { SrpVariantMaterialCache.SetSharedSlot(r, t.idx[i], bm); continue; }
                float sm = t.baseS[i] * (1f + (t.mul[i] - 1f) * q);
                var vm = SrpVariantMaterialCache.GetOrCreate(bm, SkiLookKeys[step], m => m.SetFloat(ID_Smooth, sm));
                SrpVariantMaterialCache.SetSharedSlot(r, t.idx[i], vm);
            }
        }

        void RestoreLook(Track t)
        {
            for (int i = 0; i < t.n; i++)
            {
                var r = t.rs[i]; if (r == null) continue;
                if (t.baseMat[i] != null) SrpVariantMaterialCache.SetSharedSlot(r, t.idx[i], t.baseMat[i]);
                t.rs[i] = null;
            }
            t.n = 0; t.wet = 0f; t.lastMul = 0f;
        }
    }
}
