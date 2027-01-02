// SKI VIEW Rope V2 - SkiRopeV2Renderer.cs. Self-bootstrapping renderer (RuntimeInitializeOnLoadMethod + sceneLoaded): finds the
// SkiViewGame, adds itself, and draws a 4-sided tube mesh (69 main rings + 4 bridle rings, per-vertex IWWF colours) from the core.
// The legacy LineRenderer keeps being written by the game every frame; Rope V2 only sets its forceRenderingOff while active and
// restores the original value when it turns off or is destroyed. SkierSim / SkierRig / game fields are never written.
// Flags: scripting define SKIVIEW_ROPE_V2 (OFF by default: this file compiles to nothing). Runtime, when compiled in:
//   ?ropev2= / -ropev2  0 = off (legacy rope, no object created) | 1 = on (default)   (wins over env SKIVIEW_ROPE_V2=0/1)
//   ?ropev2trail= / env SKIVIEW_ROPE_V2_TRAIL  0 = keep the legacy let-go hide | 1 = trail the loose rope behind the boat (default)
// Order 10030: after the game's Update (rope block) and the rig; before rendering.
#if SKIVIEW_ROPE_V2
using UnityEngine;
using UnityEngine.SceneManagement;
using SkiView.RopeV2;

namespace SkiView
{
    [DefaultExecutionOrder(10030)]
    public sealed class SkiRopeV2Renderer : MonoBehaviour
    {
        public static bool Enabled = true, Trail = true, Parsed;
        const int Sides = 4, Main = RopeV2State.MainRings, Bridle = 4, Rings = Main + Bridle, Verts = Rings * Sides;

        SkiViewGame game; RopeV2Live live; readonly RopeV2State st = new RopeV2State();
        Mesh mesh; GameObject go; MeshRenderer mr; Material mat;
        Vector3[] verts; Color32[] cols; Vector3[] ring;   // ring: bridle centres (4)
        LineRenderer legacy; bool legacyWasOff, legacyHeld, colorsDirty = true, logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Parse();
            if (!Enabled) return;
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            Attach();
        }
        static void OnScene(Scene s, LoadSceneMode m) => Attach();

        public static void Parse()
        {
            if (Parsed) return; Parsed = true;
            Enabled = !IsOff(SkiViewArgs.Get("ropev2") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_ROPE_V2"));
            Trail = !IsOff(SkiViewArgs.Get("ropev2trail") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_ROPE_V2_TRAIL"));
        }
        public static bool IsOff(string v)
        {
            if (v == null) return false;
            v = v.Trim().ToLowerInvariant();
            return v == "0" || v == "off" || v == "false" || v == "no";
        }

        static void Attach()
        {
            if (!Application.isPlaying || !Enabled) return;
            var g = Object.FindFirstObjectByType<SkiViewGame>();
            if (g == null || g.GetComponent<SkiRopeV2Renderer>() != null) return;
            g.gameObject.AddComponent<SkiRopeV2Renderer>();
        }

        void Awake()
        {
            game = GetComponent<SkiViewGame>();
            verts = new Vector3[Verts]; cols = new Color32[Verts]; ring = new Vector3[Bridle];
            go = new GameObject("RopeV2_Runtime"); go.hideFlags = HideFlags.DontSave;
            mesh = new Mesh { name = "RopeV2_Tube" }; mesh.MarkDynamic();
            mesh.vertices = verts; mesh.colors32 = cols;
            int segs = (Main - 1) + (Bridle - 1), t = 0; var idx = new int[segs * Sides * 6];
            for (int s = 0; s < Rings - 1; s++)
            {
                if (s == Main - 1) continue;   // no quad between the last main ring and the first bridle ring
                for (int k = 0; k < Sides; k++)
                {
                    int a = s * Sides + k, b = s * Sides + (k + 1) % Sides, c2 = a + Sides, d = b + Sides;
                    idx[t++] = a; idx[t++] = c2; idx[t++] = b; idx[t++] = b; idx[t++] = c2; idx[t++] = d;
                }
            }
            mesh.SetIndices(idx, MeshTopology.Triangles, 0);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            var sh = SkiViewGame.RopeV2Shader();
            if (sh != null) { mat = new Material(sh) { name = "RopeV2_rt" }; if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white); if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white); mr.sharedMaterial = mat; }
            for (int i = 0; i < RopeTable.Count - 1; i++) st.palette[i + 1] = Pack(SkiViewGame.RopeV2Color(i));
            Debug.Log("[SkiView] ropev2: on (SKIVIEW_ROPE_V2) rings=" + Rings + " verts=" + Verts + " tris=" + (t / 3) + " trail=" + (Trail ? "1" : "0") + " shader=" + (sh != null ? sh.name : "none"));
        }

        static uint Pack(Color c)
        {
            Color32 k = c;
            return ((uint)k.r << 24) | ((uint)k.g << 16) | ((uint)k.b << 8) | 0xFFu;
        }

        void LateUpdate()
        {
            SkiView.SkiViewGcTrace.Begin("SkiView.RopeV2");
            LateUpdateRope();
            SkiView.SkiViewGcTrace.End("SkiView.RopeV2");
        }

        void LateUpdateRope()
        {
            if (game == null || mesh == null) { Release(); return; }
            game.RopeV2Read(ref live);
            if (!live.valid) { mr.enabled = false; Release(); return; }
            HoldLegacy(live.legacy);
            bool hiddenByGame = live.ropeHidden && !Trail;
            bool attached = !live.ropeHidden && live.hasHandle;
            mr.enabled = !hiddenByGame && live.legacy != null;

            int t = live.jump ? RopeTable.Long : RopeTable.FromSim(live.simRopeIndex);
            if (st.layoutTable != t || st.layoutJump != (live.jump ? 1 : 0)) { RopeV2Core.BuildLayout(st, t, live.jump); colorsDirty = true; }

            st.radius = Mathf.Clamp(live.legacyWidth * 0.5f, 0.002f, 0.015f);
            RopeV2Input inp;
            inp.pylon = V(live.pylon); inp.apex = V(live.apex); inp.trailDir = V(-live.boatFwd);
            inp.nominalM = live.nominalM; inp.tension01 = live.tension01; inp.dt = Time.deltaTime;
            inp.attached = attached; inp.released = live.released; inp.reducedMotion = SkiViewGame.ReducedMotion;
            RopeV2Core.Step(st, in inp);

            Vector3 apex = live.apex, hc = live.handleC, bar = live.handleBar;
            bool bridle = attached && !live.w1Bridle;
            ring[0] = apex; ring[1] = bridle ? hc - bar * 0.16f : apex; ring[2] = bridle ? hc + bar * 0.16f : apex; ring[3] = apex;
            WriteTube();
            if (colorsDirty) { WriteColors(); colorsDirty = false; }
            if (!logged) { logged = true; Debug.Log("[SkiView] ropev2: first frame table=" + t + " D=" + st.chordD.ToString("0.00") + " f=" + st.f.ToString("0.000")); }
        }

        static RV3 V(Vector3 v) => new RV3(v.x, v.y, v.z);

        void WriteTube()
        {
            float r = st.radius;
            for (int i = 0; i < Rings; i++)
            {
                Vector3 p, prev, next; float rs;
                if (i < Main)
                {
                    var q = st.pos[i]; p = new Vector3(q.x, q.y, q.z); rs = st.ringR[i];
                    var a = st.pos[i > 0 ? i - 1 : 0]; var b = st.pos[i < Main - 1 ? i + 1 : Main - 1];
                    prev = new Vector3(a.x, a.y, a.z); next = new Vector3(b.x, b.y, b.z);
                }
                else
                {
                    int j = i - Main; p = ring[j]; rs = 1f;
                    prev = ring[j > 0 ? j - 1 : 0]; next = ring[j < Bridle - 1 ? j + 1 : Bridle - 1];
                }
                Vector3 tg = next - prev;
                if (tg.sqrMagnitude < 1e-10f) tg = live.apex - live.pylon;
                if (tg.sqrMagnitude < 1e-10f) tg = Vector3.forward;
                tg.Normalize();
                Vector3 n1 = Vector3.Cross(tg, Vector3.up);
                if (n1.sqrMagnitude < 1e-6f) n1 = Vector3.Cross(tg, Vector3.right);
                n1.Normalize(); Vector3 n2 = Vector3.Cross(tg, n1);
                float rr = r * rs; int o = i * Sides;
                verts[o] = p + n1 * rr; verts[o + 1] = p + n2 * rr; verts[o + 2] = p - n1 * rr; verts[o + 3] = p - n2 * rr;
            }
            mesh.SetVertices(verts, 0, Verts);
            mesh.RecalculateBounds();
        }

        void WriteColors()
        {
            for (int i = 0; i < Rings; i++)
            {
                uint c = i < Main ? st.ringRgba[i] : 0x2A2C30FFu;   // bridle: dark rubber sleeve
                var k = new Color32((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
                int o = i * Sides; cols[o] = k; cols[o + 1] = k; cols[o + 2] = k; cols[o + 3] = k;
            }
            mesh.colors32 = cols;
        }

        void HoldLegacy(LineRenderer lr)
        {
            if (lr == legacy && legacyHeld) { if (!lr.forceRenderingOff) lr.forceRenderingOff = true; return; }
            Release();
            legacy = lr; if (lr == null) return;
            legacyWasOff = lr.forceRenderingOff; lr.forceRenderingOff = true; legacyHeld = true;
        }

        void Release()
        {
            if (legacyHeld && legacy != null) legacy.forceRenderingOff = legacyWasOff;
            legacyHeld = false; legacy = null;
        }

        /// <summary>Runtime off switch (console / dev HUD): restores the legacy rope and hides Rope V2.</summary>
        public void SetActive(bool on)
        {
            enabled = on; if (go != null) go.SetActive(on);
            if (!on) Release();
        }

        void OnDisable() { Release(); if (go != null) go.SetActive(false); }
        void OnEnable() { if (go != null) go.SetActive(true); }
        void OnDestroy()
        {
            Release();
            if (go != null) Destroy(go);
            if (mesh != null) Destroy(mesh);
            if (mat != null) Destroy(mat);
        }
    }
}
#endif
