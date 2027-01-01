using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>w3dev4 (Diego, Justin's Nightfire polish): a subtle cool-white fill on the Nightfire grandstands so stands + the 210 W3-04 spectators
    /// stay readable at full night without lifting the stadium mood. Two parts: (1) one low-intensity cool spot per grandstand bay (URP additional light,
    /// no shadows; Phone-L skipped), (2) the crowd shader (SkiView/CrowdW304, main light + SH only) reads the globals _W3CrowdFill / _W3CrowdFillDir.
    /// Both are zero on every other lake. Kill switch / tuning: -nffill 0 (off) | 1 (default) | x (strength multiplier) or SKIVIEW_NFFILL. Render-only.</summary>
    [DefaultExecutionOrder(10060)]
    public class SkiViewNightfireFill : MonoBehaviour
    {
        static SkiViewNightfireFill live;
        static readonly int FillId = Shader.PropertyToID("_W3CrowdFill"), DirId = Shader.PropertyToID("_W3CrowdFillDir");
        static readonly Color Cool = new Color(0.62f, 0.78f, 1f);
        const float SpotIntensity = 450f, CrowdFill = 0.30f;   // spots sit close (8 m) so the dark stand treads / risers catch a faint cool wash; crowd term capped at x1.5
        readonly List<GameObject> owned = new List<GameObject>();

        static float Strength()
        {
            string a = SkiViewArgs.Get("nffill") ?? System.Environment.GetEnvironmentVariable("SKIVIEW_NFFILL");
            if (a == null) return 1f; a = a.Trim().ToLowerInvariant();
            if (a == "0" || a == "off" || a == "false" || a == "no") return 0f;
            return float.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? Mathf.Clamp(f, 0f, 8f) : 1f;
        }
        static void ClearGlobals() { Shader.SetGlobalVector(FillId, Vector4.zero); Shader.SetGlobalVector(DirId, new Vector4(0f, 1f, 0f, 0f)); }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { live = null; ClearGlobals(); }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init() { SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene; OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
        static void OnScene(Scene s, LoadSceneMode m)
        {
            string id = SkiViewWave2Lakes.LakeOf(s.name); if (id == null) return;   // lake scenes only
            if (live != null) { Destroy(live.gameObject); live = null; }
            ClearGlobals();
            if (id != "nightfire") return;
            float k = Strength();
            if (k <= 0f) { Debug.Log("[SkiView] nightfire-fill OFF (-nffill 0 / SKIVIEW_NFFILL=0)"); return; }
            var go = new GameObject("SkiViewNightfireFill") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, s);
            var c = go.AddComponent<SkiViewNightfireFill>(); live = c; c.Build(s, k);
        }
        void Build(Scene s, float k)
        {
            bool phoneL = Application.isMobilePlatform && SkiViewQuality.Current == SkiViewQuality.Preset.Low;
            var bays = new List<Transform>(); var sum = Vector3.zero;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t != null && t.gameObject.scene == s && t.name.StartsWith("nf_grandstand_bay") && (t.parent == null || !t.parent.name.StartsWith("nf_grandstand_bay"))) bays.Add(t);
            bays.Sort((a, b) => string.CompareOrdinal(a.name, b.name) != 0 ? string.CompareOrdinal(a.name, b.name) : a.position.x.CompareTo(b.position.x));
            int n = 0, flipped = 0;
            foreach (var b in bays)
            {
                Vector3 p = b.position, f = b.forward; f.y = 0f; if (f.sqrMagnitude < 1e-4f) f = Vector3.forward; f.Normalize();
                Vector3 toCourse = new Vector3(-p.x, 0f, 0f); if (toCourse.sqrMagnitude > 1f && Vector3.Dot(f, toCourse) < 0f) { f = -f; flipped++; }   // stands face the course
                sum += f; if (phoneL) continue;
                var g = new GameObject("NF_StandFill_" + n); g.hideFlags = HideFlags.HideAndDontSave; SceneManager.MoveGameObjectToScene(g, s); owned.Add(g);
                g.transform.position = p + f * 8f + Vector3.up * 4.5f;
                g.transform.rotation = Quaternion.LookRotation((p + Vector3.up * 4.2f - f * 2f) - g.transform.position, Vector3.up);
                var l = g.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 80f; l.innerSpotAngle = 35f; l.range = 24f;
                l.color = Cool; l.intensity = SpotIntensity * k; l.shadows = LightShadows.None; l.cullingMask = ~((1 << 29) | (1 << 31));
                n++;
            }
            Vector3 d = bays.Count > 0 ? sum.normalized : Vector3.up; d.y = 0.25f; d.Normalize();
            float ck = Mathf.Min(k, 1.5f);
            Shader.SetGlobalVector(FillId, new Vector4(Cool.r * CrowdFill * ck, Cool.g * CrowdFill * ck, Cool.b * CrowdFill * ck, 1f));
            Shader.SetGlobalVector(DirId, new Vector4(d.x, d.y, d.z, 0f));
            Debug.Log("[SkiView] nightfire-fill ON bays=" + bays.Count + " spots=" + n + " flipped=" + flipped + " strength=" + k.ToString("0.##") + " crowdFill=" + (CrowdFill * ck).ToString("0.###") + (phoneL ? " (Phone-L: no spots)" : "") + " (render-only)");
        }
        void OnDestroy() { if (live == this) { live = null; ClearGlobals(); } foreach (var g in owned) if (g != null) Destroy(g); owned.Clear(); }
    }
}
