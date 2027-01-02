using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SkiView
{
    /// <summary>w3dev3 (Diego): trick ski waterline. Measures the TrickSki_V1 LOD0 deck-top world Y against the SkiView/Water surface Y and the
    /// front/rear foot yaw against the ski yaw, logs them, and once (after 6 samples, median) lifts TrickSki_V1 so the deck top rides TargetAbove
    /// metres over the water plane (clamped 0..0.30 m). Trick ski only: slalom / jump skis are never touched. Kill switch SKIVIEW_TRICKWL=0.</summary>
    public class SkiViewTrickWaterline : MonoBehaviour
    {
        const float TargetAbove = 0.05f;
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        SkiViewGame game; Renderer water; float next; int logs; bool applied; readonly List<float> d = new List<float>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var e = System.Environment.GetEnvironmentVariable("SKIVIEW_TRICKWL"); if (e == "0") return;
            var go = new GameObject("SkiViewTrickWaterline") { hideFlags = HideFlags.HideAndDontSave }; DontDestroyOnLoad(go); go.AddComponent<SkiViewTrickWaterline>();
        }
        static string F(float v) => v.ToString("0.000", IC);
        public static bool DiagLog = false;
        void Update()
        {
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.5f;
            if (game == null) { game = FindFirstObjectByType<SkiViewGame>(); water = null; d.Clear(); applied = false; logs = 0; }
            if (game == null || game.ski == null) return;
            var ts = game.ski.Find("TrickSki_V1"); if (ts == null || !ts.gameObject.activeInHierarchy) return;
            var l0 = ts.Find("TrickSki_V1_LOD0"); var r = l0 != null ? l0.GetComponent<Renderer>() : null; if (r == null) return;
            if (water == null) foreach (var w in FindObjectsByType<Renderer>(FindObjectsSortMode.None)) { var m = w != null ? w.sharedMaterial : null; if (m != null && m.shader != null && m.shader.name == "SkiView/Water") { water = w; break; } }
            float wy = water != null ? water.transform.position.y : 0f;
            var b = r.bounds; float top = b.max.y - wy, bot = b.min.y - wy;
            float skiYaw = ts.eulerAngles.y, fy = float.NaN, ry = float.NaN, fFootY = float.NaN, rFootY = float.NaN;
            var an = game.skier != null ? game.skier.GetComponentInChildren<Animator>() : null;
            if (an != null && an.isHuman)
            {
                var lf = an.GetBoneTransform(HumanBodyBones.LeftFoot); var rf = an.GetBoneTransform(HumanBodyBones.RightFoot);
                if (lf != null) { fy = Mathf.DeltaAngle(skiYaw, lf.eulerAngles.y); fFootY = lf.position.y - b.max.y; }
                if (rf != null) { ry = Mathf.DeltaAngle(skiYaw, rf.eulerAngles.y); rFootY = rf.position.y - b.max.y; }
            }
            if (Time.timeSinceLevelLoad > 1f && !applied && bot < 0f && top < 0.30f) d.Add(top);   // on-water samples only (airborne tricks excluded)
            if (logs < 14) { logs++; if (DiagLog) Debug.Log("[SkiView] trickwl t=" + F(Time.timeSinceLevelLoad) + " waterY=" + F(wy) + " deckTop-water=" + F(top) + " hullMin-water=" + F(bot) + " skiLocalY=" + F(ts.localPosition.y) + " skiYaw=" + F(skiYaw) + " frontFootYawVsSki=" + F(fy) + " rearFootYawVsSki=" + F(ry) + " frontFootAboveDeck=" + F(fFootY) + " rearFootAboveDeck=" + F(rFootY) + (water == null ? " (no SkiView/Water renderer, y=0)" : "")); }
            if (!applied && d.Count >= 6)
            {
                applied = true; var s = new List<float>(d); s.Sort(); float med = s[s.Count / 2];
                float dy = Mathf.Clamp(TargetAbove - med, 0f, 0.30f);
                ts.position += Vector3.up * dy;
                if (DiagLog) Debug.Log("[SkiView] trickwl APPLY medianDeckTop-water=" + F(med) + " lift=" + F(dy) + " -> deckTop-water=" + F(med + dy) + " newSkiLocalY=" + F(ts.localPosition.y));
            }
        }
    }
}
