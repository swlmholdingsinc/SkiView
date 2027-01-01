// SkiCamPolishController: runtime for the W3-07 Camera Polish Pack (Sol, Wave 3 P1, Fri Dec 11 2026 CT).
// Compiled only with SKIVIEW_CAM_POLISH. Runtime switch: env SKIVIEW_CAM_POLISH=0|1 < ?campolish=0|1 (default 1 when compiled).
// Per-feature switches (default 1): ?camclear= ?trickcam= ?camfov= ?camimpulse= ?jumplines= ?campolishvig=.
// Self-bootstrapping (RuntimeInitializeOnLoadMethod AfterSceneLoad, DontDestroyOnLoad), binds to SkiViewGame by lookup every 30 frames
// while unbound: 0 hook lines in r12 files.
// LateUpdate order 900: after SkiViewGame.Update has placed the camera, BEFORE PlanarReflection (1000) and every look component (10000+),
// so reflections, fog and spray see the polished pose. The replay controller (31000) and feel-v2 (31500) run after it.
// SkiCamPolishRestore (Update, -31900) puts the game's own pose back before the next SkiViewGame.Update, so nothing here ever feeds the
// game's SmoothDamp / blend state (Cams.cs behaviour is unchanged frame to frame).
// Steady state: zero managed allocation (one SphereCastNonAlloc into a preallocated buffer, one terrain sample; logs and string building only at
// boot / bind / line rebuild). No network, no file I/O, no PlayerPrefs writes (one PlayerPrefs read of the local jump best on rebuild).
#if SKIVIEW_CAM_POLISH
using UnityEngine;

namespace SkiView.CamPolish
{
    [DefaultExecutionOrder(900)]
    public sealed class SkiCamPolishController : MonoBehaviour
    {
        public const string ENV = "SKIVIEW_CAM_POLISH", ARG = "campolish";
        public static bool Enabled { get; private set; }
        public static int Features { get; private set; } = CamPolishCore.F_ALL;
        internal static SkiCamPolishController Instance;

        readonly CamPolishCore core = new CamPolishCore();
        readonly RaycastHit[] hits = new RaycastHit[8];
        SkiViewGame game; Camera cam; int bindWait = 29, mask;
        bool applied, wasFallen; Vector3 rawPos; Quaternion rawRot; float rawFov; Vector3 lastRaw; bool haveLast;
        int evCursor;
        // jump lines (cold-built mesh, per-frame only SetActive edges and label facing)
        GameObject lineGo; Mesh lineMesh; Material lineMat; readonly TextMesh[] labels = new TextMesh[CamPolishCore.MaxLines];
        readonly float[] lineDist = new float[CamPolishCore.MaxLines]; readonly byte[] lineKind = new byte[CamPolishCore.MaxLines];
        readonly char[] labelBuf = new char[16]; int lineCount; float builtPb = float.NaN; bool builtMetric; Vector3 builtLip; Transform builtRamp; bool linesOn;
        string pbKey, pbLake; Vector3[] lv; Color32[] lc; int[] lt;
        // vignette quad
        GameObject vigGo; Material vigMat; bool vigOn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Enabled = CamPolishCore.ResolveMaster(System.Environment.GetEnvironmentVariable(ENV), SkiViewArgs.Get(ARG));
            int f = CamPolishCore.F_ALL;
            f = CamPolishCore.ApplySwitch(f, CamPolishCore.F_CLEAR, SkiViewArgs.Get("camclear"));
            f = CamPolishCore.ApplySwitch(f, CamPolishCore.F_TRICK, SkiViewArgs.Get("trickcam"));
            f = CamPolishCore.ApplySwitch(f, CamPolishCore.F_FOV, SkiViewArgs.Get("camfov"));
            f = CamPolishCore.ApplySwitch(f, CamPolishCore.F_IMPULSE, SkiViewArgs.Get("camimpulse"));
            f = CamPolishCore.ApplySwitch(f, CamPolishCore.F_LINES, SkiViewArgs.Get("jumplines"));
            f = CamPolishCore.ApplySwitch(f, CamPolishCore.F_VIGNETTE, SkiViewArgs.Get("campolishvig"));
            Features = f;
            Debug.Log("[SkiView] campolish flag=" + (Enabled ? 1 : 0) + " features=0x" + f.ToString("X2") + " (compiled SKIVIEW_CAM_POLISH; env SKIVIEW_CAM_POLISH < ?campolish=)");
            if (!Enabled || Instance != null) return;
            var go = new GameObject("SkiCamPolish");
            DontDestroyOnLoad(go);
            go.AddComponent<SkiCamPolishController>();
            go.AddComponent<SkiCamPolishRestore>();
        }

        bool On(int bit) => (Features & bit) != 0;

        void Awake()
        {
            Instance = this;
            mask = ~((1 << PlanarReflection.SKIER_BODY_LAYER) | (1 << PlanarReflection.FP_LAYER) | (1 << PlanarReflection.NO_REFLECT_LAYER) | (1 << 2));
        }

        void Bind()
        {
            if (++bindWait < 30) return;
            bindWait = 0;
            game = FindFirstObjectByType<SkiViewGame>();
            if (game == null || game.cam == null) { game = null; return; }
            cam = game.cam; core.Silence(); haveLast = false; wasFallen = false;
            evCursor = SkiViewEvents.Head;   // feel only what happens from now on
            builtRamp = null; builtPb = float.NaN;
            Debug.Log("[SkiView] campolish bound: lake=" + game.lakeId + " clearR=" + CamPolishCore.ClearRadius.ToString("0.00") + " trick=" + CamPolishCore.TrickBack.ToString("0.0") + "/" + CamPolishCore.TrickHeight.ToString("0.0")
                      + "m fov+" + CamPolishCore.MaxBoostDeg.ToString("0.0") + " vig=" + CamPolishCore.VigDur.ToString("0.0") + "s");
        }

        /// <summary>Put the camera back to the pose the game wrote (SkiCamPolishRestore.Update, and every mute path).</summary>
        internal void RestoreCam()
        {
            if (!applied) return;
            applied = false;
            if (cam == null) return;
            cam.transform.SetPositionAndRotation(rawPos, rawRot);
            cam.fieldOfView = rawFov;
        }

        void LateUpdate()
        {
            RestoreCam();   // safety: the restore component did not run since the last apply
            if (game == null || game.cam == null) { game = null; cam = null; Mute(); ShowLines(false); Bind(); return; }
            cam = game.cam;
            UpdateLines();   // world objects: also shown in pause / broadcast replay
            var ui = SkiView.UI.SkiViewUI.Instance;
            if ((ui != null && ui.MenuOpen) || Time.timeScale <= 0f || !game.cameraFollow) { evCursor = SkiViewEvents.Head; Mute(); return; }
            bool rm = SkiViewGame.ReducedMotion;
            float dt = Time.deltaTime;
            int cm = game.CamPolishCam;
            bool close = cm == (int)SkiViewGame.CamMode.CloseChase, high = cm == (int)SkiViewGame.CamMode.SkierChase, fp = cm == (int)SkiViewGame.CamMode.FirstPerson;
            bool chase = (close || high) && !game.JumpCamOn;
            Transform ct = cam.transform;
            Vector3 p = ct.position; Quaternion q = ct.rotation; float fov = cam.fieldOfView;
            rawPos = p; rawRot = q; rawFov = fov;
            if (haveLast && (p - lastRaw).sqrMagnitude > CamPolishCore.CutJumpM * CamPolishCore.CutJumpM) { core.ResetClear(); core.ResetTrick(); }   // game hard cut / respawn
            lastRaw = p; haveLast = true;

            // events: wake crossings (impulse + FP spray beat), read-only cursor
            while (SkiViewEvents.TryRead(ref evCursor, out SkiViewEvent e))
            {
                if (e.Kind != SkiViewEventKind.WakePop) continue;
                float k = e.Src == SkiViewEventSrc.Sim ? CamPolishCore.Clamp01(e.Value) : CamPolishCore.Clamp01(e.Value / 3f);
                if (chase && On(CamPolishCore.F_IMPULSE)) core.Kick(k, rm);
                if (fp && k >= CamPolishCore.VigSprayMin) core.Splash(k * CamPolishCore.VigSprayGain);
            }
            bool fallen = game.CamPolishFallen;
            if (fallen && !wasFallen && fp) core.Splash(CamPolishCore.VigFall);
            wasFallen = fallen;

            // 2. Trick Chase (default stop of the Tricks camera cycle)
            bool trickWant = core.TrickWanted(game.trickMode, cm, close || high, SkiViewGame.CamCycle.Length) && chase && On(CamPolishCore.F_TRICK) && game.CamPolishTrickRun;
            Vector3 sp = game.CamPolishSkierPos, bf = game.CamPolishBoatFwd;
            Vector3 right = new Vector3(bf.z, 0f, -bf.x);
            float lat = Vector3.Dot(sp - game.CamPolishBoatPos, right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right);
            float w = core.StepTrick(trickWant, new CpV3(sp.x, sp.y, sp.z), bf.x, bf.z, lat, dt, rm, out CpV3 tp, out CpV3 tl);
            if (w > 0f)
            {
                Vector3 tpos = new Vector3(tp.X, tp.Y, tp.Z), tlook = new Vector3(tl.X, tl.Y, tl.Z) - tpos;
                p = Vector3.Lerp(p, tpos, w);
                if (tlook.sqrMagnitude > 1e-6f) q = Quaternion.Slerp(q, Quaternion.LookRotation(tlook, Vector3.up), w);
                fov = Mathf.Lerp(fov, CamPolishCore.TrickFov, w);
            }

            // 3. carve-load FOV + wake micro impulse (exactly 0 under ReducedMotion)
            float boost = core.StepFov(Mathf.Abs(game.LeanDeg), game.CamPolishJumpCut, chase && On(CamPolishCore.F_FOV) && game.CamPolishSlalomLoad && !fallen, rm, dt);
            fov = CamPolishCore.ApplyFov(fov, boost);
            float iy = core.StepImpulse(dt, rm || !chase);
            p.y += iy;

            // 1. obstacle spherecast clearance (last, so trick framing and impulse can never push into a dock or tree)
            if (chase && On(CamPolishCore.F_CLEAR))
            {
                Vector3 pivot = sp + Vector3.up * CamPolishCore.PivotUp, d = p - pivot;
                float desired = d.magnitude, hit = float.PositiveInfinity;
                if (desired > CamPolishCore.MinDist)
                {
                    Vector3 dir = d / desired;
                    int n = Physics.SphereCastNonAlloc(pivot, CamPolishCore.ClearRadius, dir, hits, desired, mask, QueryTriggerInteraction.Ignore);
                    Transform boat = game.boat, skier = game.skier;
                    for (int i = 0; i < n; i++)
                    {
                        var c = hits[i].collider;
                        if (c == null || hits[i].distance <= 0f) continue;   // overlap at the pivot (start inside): not an occluder
                        Transform t = c.transform;
                        if ((boat != null && t.IsChildOf(boat)) || (skier != null && t.IsChildOf(skier))) continue;
                        if (c.bounds.size.sqrMagnitude < 1f) continue;   // buoys, gates, handle: never camera blockers
                        if (hits[i].distance < hit) hit = hits[i].distance;
                    }
                    float use = core.StepClearance(desired, hit, dt, rm);
                    if (use < desired) p = pivot + dir * use;
                }
                else core.ResetClear();
                p.y = CamPolishCore.ClampY(p.y, SkiViewGame.CamPolishWaterY(p), game.CamPolishGroundY(p));
            }
            else core.ResetClear();

            if (p != rawPos || q != rawRot || fov != rawFov)
            {
                ct.SetPositionAndRotation(p, q); cam.fieldOfView = fov; applied = true;
            }

            // 4. first-person splash beat
            float a = fp && On(CamPolishCore.F_VIGNETTE) ? core.StepVignette(dt, rm) : 0f;
            if (!fp) core.ResetVignette();
            Vignette(a, rm);
        }

        void Mute()
        {
            RestoreCam();
            core.Silence();
            Vignette(0f, false);
        }

        // ---------------- vignette quad (camera-space, FP layer, never reflected) ----------------
        void Vignette(float alpha, bool rm)
        {
            bool want = alpha > 0.002f && cam != null;
            if (want && vigGo == null && !BuildVignette()) return;
            if (vigGo == null) return;
            if (want != vigOn) { vigGo.SetActive(want); vigOn = want; }
            if (!want) return;
            Transform ct = cam.transform;
            float d = cam.nearClipPlane + 0.02f, h = 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            vigGo.transform.SetPositionAndRotation(ct.position + ct.forward * d, ct.rotation);
            vigGo.transform.localScale = new Vector3(h * Mathf.Max(0.5f, cam.aspect) * 1.02f, h * 1.02f, 1f);
            vigMat.color = new Color(1f, 1f, 1f, alpha);
            if (!rm) vigMat.mainTextureOffset = new Vector2(0f, -0.06f * core.VigT / CamPolishCore.VigDur);   // droplets run down; static with ReducedMotion
            else vigMat.mainTextureOffset = Vector2.zero;
        }

        bool BuildVignette()
        {
            var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) return false;
            const int N = 128;
            var px = new byte[N * N * 4]; CamPolishCore.BuildVignette(px, N, 0x5EE1E7u);
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "CamPolishVignette" };
            tex.LoadRawTextureData(px); tex.Apply(false, true);
            vigMat = new Material(sh) { name = "CamPolishVignette", mainTexture = tex, renderQueue = 4000 };
            vigGo = GameObject.CreatePrimitive(PrimitiveType.Quad); vigGo.name = "CamPolishVignette";
            Destroy(vigGo.GetComponent<Collider>());
            vigGo.layer = PlanarReflection.FP_LAYER; vigGo.transform.SetParent(transform, false);
            var r = vigGo.GetComponent<MeshRenderer>(); r.sharedMaterial = vigMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            vigGo.SetActive(false); vigOn = false;
            return true;
        }

        // ---------------- jump water distance lines ----------------
        void ShowLines(bool on) { if (lineGo != null && on != linesOn) { lineGo.SetActive(on); linesOn = on; } }

        void UpdateLines()
        {
            bool want = On(CamPolishCore.F_LINES) && game.jumpMode && game.CamPolishHasRamp;
            if (!want) { ShowLines(false); return; }
            Transform ramp = game.jumpRamp;
            bool metric = SkiView.UI.SkiViewUI.Kmh;
            if (!ReferenceEquals(pbLake, game.lakeId)) { pbLake = game.lakeId; pbKey = "sv.best.jump." + pbLake; builtRamp = null; }   // cold: lake change
            if (ramp != builtRamp || game.jphase == SkiViewGame.JPhase.None && Time.frameCount % 30 == 0) RebuildIfChanged(ramp, metric);
            else if (metric != builtMetric) RebuildIfChanged(ramp, metric);
            ShowLines(lineGo != null);
            if (!linesOn) return;
            Transform ct = cam.transform;
            for (int i = 0; i < lineCount; i++)
                if (labels[i] != null) labels[i].transform.rotation = Quaternion.LookRotation(labels[i].transform.position - ct.position, Vector3.up);
        }

        void RebuildIfChanged(Transform ramp, bool metric)
        {
            float pb = PlayerPrefs.GetFloat(pbKey, -1f);   // the local best saved by SkiViewUI.Records (read only)
            Vector3 lip = ramp.position;
            if (ramp == builtRamp && metric == builtMetric && (pb == builtPb || (float.IsNaN(pb) && float.IsNaN(builtPb))) && lip == builtLip) return;
            builtRamp = ramp; builtMetric = metric; builtPb = pb; builtLip = lip;
            if (lineGo == null && !BuildLineObjects()) return;
            lineCount = CamPolishCore.LineSet(pb, lineDist, lineKind);
            Vector3 ax = game.CamPolishJumpAxis; if (ax.sqrMagnitude < 1e-6f) ax = ramp.forward;
            const int S = CamPolishCore.LineSegs; int v = 0, t = 0; float hw = CamPolishCore.LineWidth * 0.5f;
            for (int l = 0; l < CamPolishCore.MaxLines; l++)
            {
                bool live = l < lineCount; float r = live ? CamPolishCore.LineRadius(lineDist[l]) : 1f;
                Color32 col = !live ? new Color32(0, 0, 0, 0) : lineKind[l] == CamPolishCore.KIND_PB ? new Color32(255, 206, 64, 200) : new Color32(240, 248, 255, 140);
                for (int i = 0; i <= S; i++)
                {
                    float s = -CamPolishCore.LineHalfSpan + 2f * CamPolishCore.LineHalfSpan * i / S;
                    CamPolishCore.ArcPoint(lip.x, lip.z, ax.x, ax.z, r - hw, s, out float x0, out float z0);
                    CamPolishCore.ArcPoint(lip.x, lip.z, ax.x, ax.z, r + hw, s, out float x1, out float z1);
                    lv[v] = new Vector3(x0, CamPolishCore.LineY + 0.004f * l, z0); lv[v + 1] = new Vector3(x1, CamPolishCore.LineY + 0.004f * l, z1);
                    float edge = 1f - System.Math.Abs(s) / CamPolishCore.LineHalfSpan; byte fa = (byte)(col.a * Mathf.Clamp01(edge * 4f));   // soft ends
                    lc[v] = lc[v + 1] = new Color32(col.r, col.g, col.b, fa);
                    if (i < S) { lt[t++] = v; lt[t++] = v + 2; lt[t++] = v + 1; lt[t++] = v + 1; lt[t++] = v + 2; lt[t++] = v + 3; }
                    v += 2;
                }
                var lab = labels[l];
                if (lab == null) continue;
                lab.gameObject.SetActive(live);
                if (!live) continue;
                int n = CamPolishCore.FormatLabel(lineDist[l], lineKind[l] == CamPolishCore.KIND_PB, metric, labelBuf);
                lab.text = new string(labelBuf, 0, n);   // cold: only on rebuild
                lab.color = lineKind[l] == CamPolishCore.KIND_PB ? new Color(1f, 0.82f, 0.25f, 0.95f) : new Color(1f, 1f, 1f, 0.85f);
                CamPolishCore.ArcPoint(lip.x, lip.z, ax.x, ax.z, r, CamPolishCore.LineHalfSpan + 0.8f, out float lx, out float lz);
                lab.transform.position = new Vector3(lx, 0.55f, lz);
            }
            lineMesh.vertices = lv; lineMesh.colors32 = lc; lineMesh.triangles = lt; lineMesh.RecalculateBounds();
            Debug.Log("[SkiView] campolish jump lines: n=" + lineCount + " pb=" + (pb > 0f ? pb.ToString("0.0") : "none") + " metric=" + (metric ? 1 : 0));
        }

        bool BuildLineObjects()
        {
            var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) return false;
            int verts = CamPolishCore.MaxLines * (CamPolishCore.LineSegs + 1) * 2;
            lv = new Vector3[verts]; lc = new Color32[verts]; lt = new int[CamPolishCore.MaxLines * CamPolishCore.LineSegs * 6];
            lineGo = new GameObject("CamPolishJumpLines"); lineGo.transform.SetParent(transform, false); lineGo.layer = PlanarReflection.NO_REFLECT_LAYER;
            lineMesh = new Mesh { name = "CamPolishJumpLines" }; lineMesh.MarkDynamic();
            lineGo.AddComponent<MeshFilter>().sharedMesh = lineMesh;
            lineMat = new Material(sh) { name = "CamPolishJumpLines", renderQueue = 3050 };
            var mr = lineGo.AddComponent<MeshRenderer>(); mr.sharedMaterial = lineMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int i = 0; i < CamPolishCore.MaxLines && font != null; i++)
            {
                var g = new GameObject("CamPolishJumpLabel" + i); g.transform.SetParent(lineGo.transform, false); g.layer = PlanarReflection.NO_REFLECT_LAYER;
                var tm = g.AddComponent<TextMesh>(); tm.font = font; tm.fontSize = 64; tm.characterSize = 0.06f; tm.anchor = TextAnchor.MiddleCenter; tm.fontStyle = FontStyle.Bold;
                g.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                labels[i] = tm;
            }
            linesOn = true;
            return true;
        }

        void OnApplicationPause(bool paused) { if (paused) Mute(); }
        void OnDisable() { Mute(); ShowLines(false); }
        void OnDestroy() { Mute(); if (Instance == this) Instance = null; }
    }
}
#endif
