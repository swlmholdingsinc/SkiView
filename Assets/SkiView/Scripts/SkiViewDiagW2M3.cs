// SkiViewDiagW2M3.cs - Diego, Dec 12 2026 (w3dev1: no 6 s fallback gate) (DMLE-26 / w2dev3 Part 2; w2dev5 feet + bldg targets). QA-only, inert unless an env var is set.
//  SKIVIEW_DIAGW2M3=<file>     : after SKIVIEW_DIAGW2M3_SEC (default 6 s) dump every renderer under the boat / skier / ski and every renderer
//                                whose bounds touch a 25 m sphere around the boat or the skier (name path, mesh, bounds, materials, LODGroup level).
//  SKIVIEW_SHOTCAM=<target>|ox,oy,oz|lx,ly,lz|fov : override the game camera every frame (target = boat|skier|ski|obj:<name>|world|feet|bldg:<name>);
//                                feet (w2dev5): centre = mid of the rig's L/R foot bones, frame heading = rear foot -> front foot (the ski axis in every mode).
//                                bldg:<name> (w2dev5): instances whose name CONTAINS <name>, renderer bounds filtered to 3 m <= max(size) <= 45 m (lake-wide combined
//                                meshes and 0.1 m empties skipped, LODGroup size as fallback), nearest instance to the boat; camera on the water side
//                                (building -> boat), 18-25 m away (ox = extra yaw deg, oy = height above water or 0 = auto, oz = distance or 0 = auto), looking at
//                                bounds.center; yaw tried 0,+-20,+-40,+-60 deg and the first line of sight not crossing another 1-60 m renderer wins.
//                                position = target.pos + target.rot*offset, look at target.pos + target.rot*look (world: plain coords).
using System.Collections.Generic; using System.Globalization; using System.Text; using UnityEngine; using UnityEngine.Rendering;
namespace SkiView
{
    [DefaultExecutionOrder(-100)]
    public class SkiViewDiagW2M3 : MonoBehaviour
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        string dumpPath; float dumpAt = 6f; bool dumped; string shotTarget; Vector3 shotOff, shotLook; float shotFov = 0f; SkiViewGame game;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string d = System.Environment.GetEnvironmentVariable("SKIVIEW_DIAGW2M3"), s = System.Environment.GetEnvironmentVariable("SKIVIEW_SHOTCAM");
            if (string.IsNullOrEmpty(d) && string.IsNullOrEmpty(s)) return;
            var go = new GameObject("SkiViewDiagW2M3"); DontDestroyOnLoad(go); var c = go.AddComponent<SkiViewDiagW2M3>();
            c.dumpPath = d; if (float.TryParse(System.Environment.GetEnvironmentVariable("SKIVIEW_DIAGW2M3_SEC"), NumberStyles.Float, IC, out var t) && t > 0f) c.dumpAt = t;
            if (!string.IsNullOrEmpty(s)) { var p = s.Split('|'); c.shotTarget = p[0]; if (p.Length > 1) c.shotOff = V(p[1]); if (p.Length > 2) c.shotLook = V(p[2]); if (p.Length > 3) float.TryParse(p[3], NumberStyles.Float, IC, out c.shotFov); }
            Debug.Log("[SkiView] diagw2m3 dump=" + (d ?? "-") + " shotcam=" + (s ?? "-"));
        }
        static Vector3 V(string s) { var a = s.Split(','); float f(int i) => i < a.Length && float.TryParse(a[i], NumberStyles.Float, IC, out var v) ? v : 0f; return new Vector3(f(0), f(1), f(2)); }
        void OnEnable() { RenderPipelineManager.beginCameraRendering += BeginCam; }
        void OnDisable() { RenderPipelineManager.beginCameraRendering -= BeginCam; }
        Transform Target()
        {
            if (game == null) game = FindFirstObjectByType<SkiViewGame>(); if (game == null) return null;
            if (shotTarget == "boat") return game.boat; if (shotTarget == "skier") return game.skier; if (shotTarget == "ski") return game.ski;
            if (shotTarget != null && shotTarget.StartsWith("obj:")) { string n = shotTarget.Substring(4); foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (t.name == n) return t; }
            return null;
        }
        void Place(Camera c)
        {
            if (c == null || string.IsNullOrEmpty(shotTarget)) return;
            Vector3 p, l; if (shotTarget == "world") { p = shotOff; l = shotLook; }
            else if (shotTarget.StartsWith("bldg:")) { if (!Building(shotTarget.Substring(5), out p, out l)) return; }
            else if (shotTarget == "feet") { if (!Feet(out var fc, out var fy)) return; var r = Quaternion.Euler(0f, fy, 0f); p = fc + r * shotOff; l = fc + r * shotLook; }
            else if (shotTarget.StartsWith("bounds:")) { if (!BoundsOf(shotTarget.Substring(7), out var bb)) return; float ext = Mathf.Max(bb.extents.magnitude, 2f); l = bb.center + shotLook; p = bb.center + shotOff.normalized * ext * Mathf.Max(1f, shotOff.magnitude); } else { var t = Target(); if (t == null) return; var r = Quaternion.Euler(0f, t.eulerAngles.y, 0f); p = t.position + r * shotOff; l = t.position + r * shotLook; }
            c.transform.position = p; var dir = l - p; if (dir.sqrMagnitude > 1e-6f) c.transform.rotation = Quaternion.LookRotation(dir, Vector3.up); if (shotFov > 1f) c.fieldOfView = shotFov;
        }
        Bounds bCache; bool bHave; float bNext;
        bool BoundsOf(string n, out Bounds b)
        {
            if (Time.unscaledTime >= bNext) { bNext = Time.unscaledTime + 1f; bHave = false;
                foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (t.name == n || t.name.StartsWith(n + "_")) foreach (var r in t.GetComponentsInChildren<Renderer>(false)) { if (r is ParticleSystemRenderer) continue; if (!bHave) { bCache = r.bounds; bHave = true; } else bCache.Encapsulate(r.bounds); }
                if (bHave && !loggedB) { loggedB = true; Debug.Log("[SkiView] diagw2m3 bounds " + n + " ctr " + bCache.center.ToString("0.0") + " size " + bCache.size.ToString("0.0")); } }
            b = bCache; return bHave;
        }
        bool loggedB;
        // ---- w2dev5: feet / ski close-up target ----
        Animator anim; bool loggedF;
        bool Feet(out Vector3 c, out float yaw)
        {
            c = Vector3.zero; yaw = 0f; if (game == null || game.skier == null) return false;
            if (anim == null || !anim.isHuman) { anim = null; foreach (var an in game.skier.GetComponentsInChildren<Animator>(false)) if (an.isHuman && an.GetBoneTransform(HumanBodyBones.LeftFoot) != null) { anim = an; break; } }
            if (anim == null) { foreach (var an in FindObjectsByType<Animator>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (an.isHuman && an.GetBoneTransform(HumanBodyBones.LeftFoot) != null && Vector3.Distance(an.transform.position, game.skier.position) < 5f) { anim = an; break; } }
            if (anim == null) { if (game.ski == null) return false; c = game.ski.position + Vector3.up * 0.1f; yaw = game.ski.eulerAngles.y; return true; }
            Transform lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot), rf = anim.GetBoneTransform(HumanBodyBones.RightFoot); if (lf == null || rf == null) return false;
            c = (lf.position + rf.position) * 0.5f; Vector3 ax = lf.position - rf.position; ax.y = 0f;   // LeftFootForward: rear (R) -> front (L)
            if (ax.sqrMagnitude > 0.01f) yaw = Mathf.Atan2(ax.x, ax.z) * Mathf.Rad2Deg; else yaw = (game.ski != null ? game.ski : game.skier).eulerAngles.y;
            if (!loggedF && Time.timeSinceLevelLoad > 3f) { loggedF = true; var sb = new StringBuilder("[SkiView] diagw2m3 feet ctr " + F(c) + " yaw " + yaw.ToString("0", IC) + " near:");
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) { if (!r.enabled || r is ParticleSystemRenderer) continue; if (r.bounds.SqrDistance(c) < 0.25f && r.bounds.size.magnitude < 4f) sb.Append(" " + r.name + "[" + F(r.bounds.size) + "]"); }
                Debug.Log(sb.ToString()); }
            return true;
        }
        // ---- w2dev5: building target ----
        bool bldDone; float bldNext; Vector3 bldP, bldL;
        bool Building(string n, out Vector3 p, out Vector3 l)
        {
            if (!bldDone && Time.unscaledTime >= bldNext && game != null && game.boat != null) { bldNext = Time.unscaledTime + 1f; ChooseBuilding(n); }
            p = bldP; l = bldL; return bldDone;
        }
        static float Mx(Vector3 v) => Mathf.Max(v.x, Mathf.Max(v.y, v.z));
        void ChooseBuilding(string n)
        {
            var all = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var inst = new Dictionary<Transform, Bounds>(); var cnt = new Dictionary<Transform, int>(); int seen = 0, big = 0, tiny = 0;
            foreach (var r in all)
            {
                if (r is ParticleSystemRenderer || !r.enabled) continue;
                Transform root = null; for (var t = r.transform; t != null; t = t.parent) if (t.name.Contains(n)) root = t;
                if (root == null) continue; seen++; var b = r.bounds; float m = Mx(b.size);
                if (m > 45f) { big++; continue; } if (m < 0.05f) { tiny++; continue; }
                if (inst.TryGetValue(root, out var ib)) { ib.Encapsulate(b); inst[root] = ib; cnt[root]++; } else { inst[root] = b; cnt[root] = 1; }
            }
            foreach (var g in FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!g.name.Contains(n) || inst.ContainsKey(g.transform)) continue; float sz = g.size * Mx(g.transform.lossyScale);
                if (sz >= 3f && sz <= 45f) { inst[g.transform] = new Bounds(g.transform.TransformPoint(g.localReferencePoint), Vector3.one * sz); cnt[g.transform] = 0; }
            }
            Vector3 w = game.boat.position; Transform best = null; float bd = float.MaxValue; var log = new StringBuilder();
            foreach (var kv in inst) { float m = Mx(kv.Value.size); bool ok = m >= 3f && m <= 45f; float d = Vector3.Distance(new Vector3(kv.Value.center.x, w.y, kv.Value.center.z), w);
                if (log.Length < 1500) log.Append(" [" + kv.Key.name + " n=" + cnt[kv.Key] + " ctr " + F(kv.Value.center) + " size " + F(kv.Value.size) + (ok ? "" : " REJ") + " dBoat " + d.ToString("0", IC) + "]");
                if (ok && d < bd) { bd = d; best = kv.Key; } }
            Debug.Log("[SkiView] diagw2m3 bldg " + n + " renderersMatched=" + seen + " skippedBig(>45m)=" + big + " skippedTiny=" + tiny + " instances=" + inst.Count + log);
            if (best == null && inst.Count > 0)
            {   // w2dev5b: the kit geometry is merged per lake (no per-instance 3-45 m renderer); aim at the nearest instance's own markers instead,
                //  as a 16 x 14 x 16 m building box standing on them (Nora's med_villa_tower / tour_judges_tower footprints are 10-30 m).
                foreach (var kv in inst) { float d = Vector3.Distance(new Vector3(kv.Value.center.x, w.y, kv.Value.center.z), w); if (d < bd) { bd = d; best = kv.Key; } }
                var mb = inst[best]; inst[best] = new Bounds(new Vector3(mb.center.x, w.y + 7f, mb.center.z), new Vector3(16f, 14f, 16f));
                Debug.Log("[SkiView] diagw2m3 bldg " + n + " FALLBACK marker-anchored box at " + F(inst[best].center) + " (instance " + best.name + ", dBoat " + bd.ToString("0", IC) + ")");
            }
            if (best == null) { if (Time.timeSinceLevelLoad > 20f) { bldDone = true; bldP = w + Vector3.up * 30f; bldL = w; Debug.Log("[SkiView] diagw2m3 bldg " + n + " NOT FOUND"); } return; }
            Bounds bb = inst[best]; float mxs = Mx(bb.size);
            Vector3 dir = w - bb.center; dir.y = 0f; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            float dist = shotOff.z > 0f ? Mathf.Clamp(shotOff.z, 18f, 25f) : Mathf.Clamp(12f + 0.6f * mxs, 18f, 25f);
            float camY = shotOff.y != 0f ? w.y + shotOff.y : Mathf.Max(w.y + 2.5f, bb.center.y);
            float[] yaws = { 0f, 20f, -20f, 40f, -40f, 60f, -60f }; int bestHits = int.MaxValue; Vector3 bp = Vector3.zero; float by = 0f; var hitN = new StringBuilder();
            foreach (float y0 in yaws)
            {
                Vector3 dd = Quaternion.Euler(0f, y0 + shotOff.x, 0f) * dir, pc = new Vector3(bb.center.x, 0f, bb.center.z) + dd * dist; pc.y = camY;
                Vector3 toC = bb.center - pc; float lim = toC.magnitude - 0.5f * mxs; var ray = new Ray(pc, toC.normalized); int hits = 0; string first = null;
                foreach (var r in all) { if (r == null || !r.enabled || r is ParticleSystemRenderer) continue; var rb = r.bounds; float m = Mx(rb.size); if (m < 1f || m > 60f) continue;
                    bool mine = false; for (var t = r.transform; t != null; t = t.parent) if (t == best) { mine = true; break; } if (mine) continue;
                    if (rb.Contains(pc) || (rb.IntersectRay(ray, out float hd) && hd < lim)) { hits++; if (first == null) first = r.name; } }
                hitN.Append(" yaw" + (y0 + shotOff.x).ToString("0", IC) + ":" + hits + (first != null ? "(" + first + ")" : ""));
                if (hits < bestHits) { bestHits = hits; bp = pc; by = y0 + shotOff.x; } if (hits == 0) break;
            }
            bldP = bp; bldL = bb.center; bldDone = true;
            Debug.Log("[SkiView] diagw2m3 bldg " + n + " AIM " + best.name + " ctr " + F(bb.center) + " size " + F(bb.size) + " cam " + F(bldP) + " dist " + Vector3.Distance(bldP, bb.center).ToString("0.0", IC) + " yaw " + by.ToString("0", IC) + " occluders " + bestHits + " tried" + hitN);
        }
        void BeginCam(ScriptableRenderContext ctx, Camera c) { if (game != null && c == game.cam) Place(c); }
        void LateUpdate()
        {
            if (game == null) game = FindFirstObjectByType<SkiViewGame>();
            if (game != null && !string.IsNullOrEmpty(shotTarget)) Place(game.cam);
            if (!dumped && !string.IsNullOrEmpty(dumpPath) && Time.timeSinceLevelLoad >= dumpAt && game != null) { dumped = true; try { Dump(); } catch (System.Exception e) { Debug.LogWarning("[SkiView] diagw2m3 dump failed " + e); } }
        }
        static string Path(Transform t) { var s = new List<string>(); while (t != null) { s.Add(t.name); t = t.parent; } s.Reverse(); return string.Join("/", s); }
        static string F(Vector3 v) => v.x.ToString("0.00", IC) + "," + v.y.ToString("0.00", IC) + "," + v.z.ToString("0.00", IC);
        void Dump()
        {
            var sb = new StringBuilder(); var lodOf = new Dictionary<Renderer, string>();
            foreach (var g in FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { var l = g.GetLODs(); for (int i = 0; i < l.Length; i++) foreach (var r in l[i].renderers) if (r != null) lodOf[r] = g.name + "#L" + i + (g.enabled ? "" : "(grpOFF)"); }
            Vector3 bp = game.boat != null ? game.boat.position : Vector3.zero, sp = game.skier != null ? game.skier.position : Vector3.zero;
            sb.AppendLine("# diagw2m3 t=" + Time.timeSinceLevelLoad.ToString("0.00", IC) + " scene=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + " boat=" + F(bp) + " skier=" + F(sp) + " cam=" + (game.cam != null ? F(game.cam.transform.position) : "-"));
            sb.AppendLine("path\ttype\tactive\tenabled\tvisible\tmesh\tverts\tctr\tsize\tdBoat\tdSkier\tlod\tmats");
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var b = r.bounds; bool under = (game.boat != null && r.transform.IsChildOf(game.boat)) || (game.skier != null && r.transform.IsChildOf(game.skier)) || (game.ski != null && r.transform.IsChildOf(game.ski));
                float db = Mathf.Sqrt(b.SqrDistance(bp)), ds = Mathf.Sqrt(b.SqrDistance(sp));
                if (!under && db > 25f && ds > 25f) continue; if (!under && !r.gameObject.activeInHierarchy) continue;
                string mesh = "-"; int verts = 0; var mf = r.GetComponent<MeshFilter>(); Mesh m = mf != null ? mf.sharedMesh : (r is SkinnedMeshRenderer smr ? smr.sharedMesh : null); if (m != null) { mesh = m.name; verts = m.vertexCount; }
                var ms = new StringBuilder(); foreach (var mt in r.sharedMaterials) { if (mt == null) { ms.Append("NULL;"); continue; } var bm = mt.HasProperty("_BaseMap") ? mt.GetTexture("_BaseMap") : null; var bc = mt.HasProperty("_BaseColor") ? mt.GetColor("_BaseColor") : Color.clear; ms.Append(mt.name + "|" + (mt.shader != null ? mt.shader.name : "-") + "|" + (bm != null ? bm.name : "-") + "|" + ColorUtility.ToHtmlStringRGBA(bc) + "|q" + mt.renderQueue + ";"); }
                sb.AppendLine(Path(r.transform) + "\t" + r.GetType().Name + "\t" + (r.gameObject.activeInHierarchy ? 1 : 0) + "\t" + (r.enabled ? 1 : 0) + "\t" + (r.isVisible ? 1 : 0) + "\t" + mesh + "\t" + verts + "\t" + F(b.center) + "\t" + F(b.size) + "\t" + db.ToString("0.0", IC) + "\t" + ds.ToString("0.0", IC) + "\t" + (lodOf.TryGetValue(r, out var lo) ? lo : "-") + "\t" + ms);
            }
            foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) { float db = Vector3.Distance(ps.transform.position, bp); if (db < 25f) sb.AppendLine("PS\t" + Path(ps.transform) + "\tplaying=" + ps.isPlaying + "\tcount=" + ps.particleCount + "\tdBoat=" + db.ToString("0.0", IC)); }
            foreach (var pr in FindObjectsByType<Projector>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) sb.AppendLine("PROJ\t" + Path(pr.transform));
            System.IO.File.WriteAllText(dumpPath, sb.ToString()); Debug.Log("[SkiView] diagw2m3 dumped " + dumpPath);
        }
    }
}
