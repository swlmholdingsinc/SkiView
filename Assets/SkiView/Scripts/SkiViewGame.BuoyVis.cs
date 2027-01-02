using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>Buoys (Scott 5:54: plain, realistic buoys; nothing that looks like UI).
    /// Turn and gate balls: saturated tournament orange, lit PBR (URP Lit clone of the builder's BuoyTurn material), slightly glossy,
    /// a touch brighter than the original. Guide and pre-gate balls keep their original builder materials and colours.
    /// Only help: on the phone tier, turn and gate balls are drawn 1.25x (same XZ, same freeboard ratio; scoring uses the real 23 cm
    /// positions), and every course ball is its own renderer outside any LOD group and never occlusion-culled, so far balls don't vanish.</summary>
    public partial class SkiViewGame
    {
        class Vis { public Transform t; public MeshRenderer mr; public Vector3 basePos, baseScale; public float wl; public bool big, orange; public int turnIdx = -1; public float bobT; }
        List<Vis> buoyVis; bool buoyVisTried; float buoyVisScale = -1f; LakeDetail lakeDetail; bool slalomHidden; GameObject slalomCourse; Material buoyOrange; Material buoyOrangeFar;
        public static bool BuoyVisOff; public static float BuoyScreenH = -1f;   // capture hooks (BuoyScreenH no longer used for sizing)
        // Script SetColor stores these values directly. The linear decode of sRGB orange rendered as red, not tournament orange.
        // Near balls stay (1, 0.32, 0.01). Far course balls pick up a slightly hotter orange and emission so fog and water haze
        // cannot wash them to pale yellow at the far end of the course.
        public static readonly Color BUOY_ORANGE = new Color(1f, 0.105f, 0.006f, 1f);
        public static readonly Color BUOY_EMIT = new Color(0.75f, 0.054f, 0.0034f, 1f);
        static readonly Color BUOY_ORANGE_FAR = new Color(1f, 0.105f, 0.006f, 1f);
        static readonly Color BUOY_EMIT_FAR = new Color(0.90f, 0.065f, 0.0040f, 1f);
        public const float PHONE_BUOY_SCALE = 1.25f;
        const int BUOY_KEEP_N = 24;
        static readonly int ID_BuoyKeep = Shader.PropertyToID("_SVBuoyKeep");
        static readonly int ID_BuoyKeepN = Shader.PropertyToID("_SVBuoyKeepN");
        static readonly Vector4[] buoyKeep = new Vector4[BUOY_KEEP_N];

        public static void PaintTournamentOrange(Material m)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseMap") && m.name != "M_BuoyCourse") m.SetTexture("_BaseMap", null); if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", BUOY_ORANGE);
            if (m.HasProperty("_Color")) m.SetColor("_Color", BUOY_ORANGE);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.18f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", BUOY_EMIT);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            // GPU instancing kept enabled per Package 1 material setup.
        }

        void InitBuoyVis()
        {
            buoyVisTried = true;
            var course = GameObject.Find("SlalomCourse"); if (course == null) return;
            // the builder merges the course balls into one mesh per material (MergeRig); the named ball transforms stay as markers.
            // Draw each ball as its own sphere (so it can carry its own scale and sits in no LOD group) with the original materials.
            Material orig(string n) { foreach (var mr in course.GetComponentsInChildren<MeshRenderer>(true)) foreach (var m in mr.sharedMaterials) if (m != null && m.name.StartsWith(n)) return m; return null; }
            Material turnO = orig("BuoyTurn") ?? orig("M_BuoyCourse"), gateO = orig("BuoyGate") ?? orig("M_BuoyCourse"), guideM = orig("BuoyGuide") ?? orig("M_BuoyCourse"), preM = orig("BuoyPreGate") ?? orig("M_BuoyCourse");
            if (turnO == null) { Debug.LogWarning("[SkiView] buoys: BuoyTurn material not found, leaving the builder's course as is"); return; }
            var orange = new Material(turnO) { name = "BuoyTournamentOrange", hideFlags = HideFlags.DontSave };
            PaintTournamentOrange(orange);
            buoyOrange = orange;
            var far = new Material(orange) { name = "BuoyTournamentOrangeFar", hideFlags = HideFlags.DontSave };
            PaintTournamentOrange(far);
            if (far.HasProperty("_BaseColor")) far.SetColor("_BaseColor", BUOY_ORANGE_FAR);
            if (far.HasProperty("_Color")) far.SetColor("_Color", BUOY_ORANGE_FAR);
            if (far.HasProperty("_EmissionColor")) far.SetColor("_EmissionColor", BUOY_EMIT_FAR);
            buoyOrangeFar = far;
            // P0-1: never mutate tracked BuoyTurn/BuoyGate .mat assets in-place; RepaintCourseBuoys assigns DontSave orange/far variants
            // P0-1: never mutate tracked BuoyTurn/BuoyGate .mat assets in-place; RepaintCourseBuoys assigns DontSave orange/far variants
            Debug.Log($"[SkiView] buoy orange base={orange.GetColor("_BaseColor")} emit={(orange.HasProperty("_EmissionColor") ? orange.GetColor("_EmissionColor") : Color.black)} smooth={(orange.HasProperty("_Smoothness") ? orange.GetFloat("_Smoothness") : -1f)}");
            if (guideM == null) guideM = turnO; if (preM == null) preM = turnO;
            var sphere = LoadBuoyMesh80();
            var balls = new List<Transform>(course.GetComponentsInChildren<Transform>(true));
            buoyVis = new List<Vis>();
            foreach (Transform t in balls)
            {
                if (t.name.EndsWith("_vis")) continue;
                bool turn = t.name.StartsWith("Turn"), gate = t.name.StartsWith("Gate"), guide = t.name.StartsWith("Guide"), pre = t.name.StartsWith("PreGate");
                if (!turn && !gate && !guide && !pre) continue;
                if (turn && t.name.Length > 5) continue;
                float d0 = Mathf.Abs(t.lossyScale.x); if (d0 < 0.15f || d0 > 0.35f) d0 = 0.23f;   // b9: a marker without its 23 cm scale (stale lake scenes) drew a 1 m ball
                var go = new GameObject(t.name + "_vis"); go.layer = t.gameObject.layer; go.transform.SetParent(course.transform, true);
                go.transform.position = t.position; go.transform.localScale = Vector3.one * d0;
                go.AddComponent<MeshFilter>().sharedMesh = sphere;
                var r = go.AddComponent<MeshRenderer>(); r.allowOcclusionWhenDynamic = false;
                r.sharedMaterial = (turn || gate || pre) ? orange : guideM;
                int tIdx = -1; if (turn && t.name.Length == 5 && t.name[4] >= '1' && t.name[4] <= '6') tIdx = t.name[4] - '1';
                buoyVis.Add(new Vis { t = go.transform, mr = r, basePos = t.position, baseScale = Vector3.one * d0, big = turn || gate, orange = turn || gate || pre, wl = t.position.y + d0 * 0.5f - (turn ? 0.09f : 0.115f), turnIdx = tIdx });
            }
            // Ensure Guide / PreGate / Gate visual buoy pairs clear the boat hull (>= 1.52 m half-width from course centerline).
            const float MIN_HULL_CLEAR_HALF = 1.52f;
            var pairMap = new Dictionary<string, Vis>();
            foreach (var v in buoyVis)
            {
                string n = v.t.name.Replace("_vis", "");
                if ((n.StartsWith("Guide") || n.StartsWith("PreGate") || n.StartsWith("Gate")) && (n.EndsWith("_L") || n.EndsWith("_R")))
                    pairMap[n] = v;
            }
            foreach (var kv in pairMap)
            {
                if (!kv.Key.EndsWith("_L")) continue;
                string rKey = kv.Key.Substring(0, kv.Key.Length - 2) + "_R";
                if (!pairMap.TryGetValue(rKey, out var vr)) continue;
                var vl = kv.Value;
                Vector3 mid = 0.5f * (vl.basePos + vr.basePos);
                Vector3 diff = vl.basePos - mid; diff.y = 0f;
                float half = diff.magnitude;
                if (half > 0.05f && half < MIN_HULL_CLEAR_HALF)
                {
                    Vector3 dir = diff / half;
                    vl.basePos = new Vector3(mid.x + dir.x * MIN_HULL_CLEAR_HALF, vl.basePos.y, mid.z + dir.z * MIN_HULL_CLEAR_HALF);
                    vr.basePos = new Vector3(mid.x - dir.x * MIN_HULL_CLEAR_HALF, vr.basePos.y, mid.z - dir.z * MIN_HULL_CLEAR_HALF);
                    vl.t.position = vl.basePos;
                    vr.t.position = vr.basePos;
                }
            }
            foreach (var mr in course.GetComponentsInChildren<MeshRenderer>(true)) if (!mr.name.EndsWith("_vis")) mr.enabled = false;
            RepaintCourseBuoys(orange);
            PrewarmTrickAndJumpGear();
        }

        void RepaintCourseBuoys(Material orange)
        {
            if (orange == null || buoyVis == null) return;
            PaintTournamentOrange(orange);
            for (int i = 0; i < buoyVis.Count; i++)
            {
                var v = buoyVis[i];
                if (v == null || !v.orange) continue;
                var mr = v.mr != null ? v.mr : (v.t != null ? v.t.GetComponent<MeshRenderer>() : null);
                if (mr == null) continue;
                v.mr = mr;
                mr.SetPropertyBlock(null);
                mr.sharedMaterial = orange;
            }
        }

        /// <summary>Wave 2 diegetic beat: subtle physical water-wash dip &amp; damped bob on a cleanly cleared turn buoy (no UI/glow).</summary>
        void TriggerBuoyWashBob(int buoyIndex0Based)
        {
            if (buoyVis == null || ReducedMotion || buoyIndex0Based < 0 || buoyIndex0Based > 5) return;
            for (int i = 0; i < buoyVis.Count; i++)
                if (buoyVis[i].turnIdx == buoyIndex0Based) buoyVis[i].bobT = 0.65f;
        }

        void TickBuoyWashBobs(float dt)
        {
            if (buoyVis == null) return;
            float s = buoyVisScale > 0f ? buoyVisScale : 1f;
            for (int i = 0; i < buoyVis.Count; i++)
            {
                var v = buoyVis[i];
                if (v.bobT <= 0f) continue;
                v.bobT = Mathf.Max(0f, v.bobT - dt);
                float k = v.big ? s : 1f;
                float baseY = v.wl + (v.basePos.y - v.wl) * k;
                float elapsed = 0.65f - v.bobT;
                // -4.5 cm initial wash dip, 2.8 Hz damped water bob
                float dy = v.bobT > 0f ? -0.045f * Mathf.Exp(-elapsed * 4.5f) * Mathf.Cos(elapsed * 2.8f * Mathf.PI * 2f) : 0f;
                v.t.position = new Vector3(v.basePos.x, baseY + dy, v.basePos.z);
            }
        }

        void TickBuoyVis()
        {
            if (BuoyVisOff) { PublishBuoyWaterKeep(); return; } if (!buoyVisTried) InitBuoyVis();
            // Scott 9:31 / Holly: SetJumpGear never hid SlalomCourse - hide every slalom buoy, gate and guide whenever the jump gear is on
            bool hide = JumpGearOn || TrickGearOn; TickJumpBuoys();
            if (hide != slalomHidden) { if (slalomCourse == null) slalomCourse = GameObject.Find("SlalomCourse"); if (slalomCourse != null) { slalomCourse.SetActive(!hide); slalomHidden = hide; } }
            if (buoyVis == null) { PublishBuoyWaterKeep(); return; }
            // A later material instance can put a gate or turn ball back on the old washed orange. Keep the shared tournament paint.
            RepaintCourseBuoys(buoyOrange);
            BoostDistantBuoys();
            var det = lakeDetail != null ? lakeDetail : (lakeDetail = FindFirstObjectByType<LakeDetail>());
            float s = (det != null ? det.Tier : LakeDetail.AutoTier) >= 2 ? PHONE_BUOY_SCALE : 1f;
            if (Mathf.Approximately(s, buoyVisScale)) TickBuoyWashBobs(Time.deltaTime);
            else
            {
                buoyVisScale = s;
                foreach (var v in buoyVis)
                {
                    float k = v.big ? s : 1f;
                    v.t.localScale = v.baseScale * k;
                    v.t.position = new Vector3(v.basePos.x, v.wl + (v.basePos.y - v.wl) * k, v.basePos.z);
                }
            }
            PublishBuoyWaterKeep();
        }

        /// <summary>Capture cameras move after ApplyVisuals. Re-run the distance paint against the lens that will actually render.</summary>
        public void RefreshBuoyDistancePaint() { BoostDistantBuoys(); }

        /// <summary>Far gate and turn balls sit in fog and water haze. Swap them onto a slightly hotter orange so they stay tournament orange.</summary>
        void BoostDistantBuoys()
        {
            if (buoyVis == null || cam == null || buoyOrange == null) return;
            Material far = buoyOrangeFar != null ? buoyOrangeFar : buoyOrange;
            Vector3 cp = cam.transform.position;
            for (int i = 0; i < buoyVis.Count; i++)
            {
                var v = buoyVis[i];
                if (v == null || !v.big || v.t == null) continue;
                var mr = v.mr != null ? v.mr : (v.mr = v.t.GetComponent<MeshRenderer>());
                if (mr == null) continue;
                float dist = Vector3.Distance(cp, v.t.position);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 14f, dist));
                mr.SetPropertyBlock(null);
                mr.sharedMaterial = k >= 0.45f ? far : buoyOrange;
            }
        }

        /// <summary>Tell the water shader where the tournament balls sit so the film over the submerged face cannot lift them to salmon.</summary>
        void PublishBuoyWaterKeep()
        {
            int n = 0;
            if (!BuoyVisOff && !slalomHidden && buoyVis != null)
            {
                for (int i = 0; i < buoyVis.Count && n < BUOY_KEEP_N; i++)
                {
                    var v = buoyVis[i];
                    if (v == null || !v.big || v.t == null) continue;
                    float rad = 0.5f * Mathf.Abs(v.t.lossyScale.x) + 0.055f;
                    buoyKeep[n++] = new Vector4(v.t.position.x, v.t.position.z, rad, v.t.position.y);
                }
            }
            for (int i = n; i < BUOY_KEEP_N; i++) buoyKeep[i] = Vector4.zero;
            Shader.SetGlobalFloat(ID_BuoyKeepN, n);
            Shader.SetGlobalVectorArray(ID_BuoyKeep, buoyKeep);
        }

        static Mesh _buoyMesh80;
        static Mesh LoadBuoyMesh80()
        {
            if (_buoyMesh80 != null) return _buoyMesh80;
            _buoyMesh80 = Resources.Load<Mesh>("Buoy/SM_Buoy_80");
#if UNITY_EDITOR
            if (_buoyMesh80 == null)
                _buoyMesh80 = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>("Assets/SkiView/Meshes/SM_Buoy_80.fbx");
#endif
            if (_buoyMesh80 == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _buoyMesh80 = tmp.GetComponent<MeshFilter>().sharedMesh;
                if (Application.isPlaying) Destroy(tmp); else DestroyImmediate(tmp);
            }
            return _buoyMesh80;
        }
    }
}
