using UnityEngine;
using UnityEngine.Rendering;

namespace SkiView
{
    /// 6d2g skier-layer ambient (Karthik 17:15 ruling 2): port of ONLY the skieramb value from Colin's lf6j scratch (SunsetLook211.lf6j.cs :232-299,
    /// "Colin's ambient fix PASS" per Justin). Nothing else comes from SunsetLook211; no L1c. Skier renderers only (game.skier hierarchy + layers 29/31):
    /// LightProbeUsage.CustomProvided with the ambient SH they would get (interpolated probes if the scene has any, else RenderSettings.ambientProbe),
    /// every coefficient desaturated about Rec.709 luma: c' = Y + k (c - Y), k = 0.7 (luma kept, so the HumanSkin floor and the shadow side do not move).
    /// Same k for every camera (skierambcc / skierambi are NOT ported). No shader, keyword or RenderSettings change: sky, lake, trees and boat keep the
    /// global ambient. Off: SKIVIEW_SKIERAMB=0 (or =1); SKIVIEW_SKIERAMB=<0..1> overrides k.
    public sealed class SkiViewSkierAmb211 : MonoBehaviour
    {
        public const float DEFAULT_K = 0.7f;
        static SkiViewSkierAmb211 inst;
        float k = DEFAULT_K; bool on = true;
        readonly System.Collections.Generic.List<Renderer> rs = new System.Collections.Generic.List<Renderer>();
        readonly System.Collections.Generic.List<LightProbeUsage> usage = new System.Collections.Generic.List<LightProbeUsage>();
        readonly System.Collections.Generic.List<Renderer> scanBuf = new System.Collections.Generic.List<Renderer>(64);
        Renderer[] layerRends211;
        void TryAddAmb(Renderer r, Transform root)
        {
            if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) return;
            int l = r.gameObject.layer;
            if (!((root != null && r.transform.IsChildOf(root)) || l == 29 || l == 31) || rs.Contains(r)) return;
            rs.Add(r); usage.Add(r.lightProbeUsage);
        }
        readonly SphericalHarmonicsL2[] sh = new SphericalHarmonicsL2[1];
        MaterialPropertyBlock mpb; SkiViewGame game; int scanFrame = -100000, logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("SV_SkierAmb211"); DontDestroyOnLoad(go); go.hideFlags = HideFlags.HideInHierarchy;
            inst = go.AddComponent<SkiViewSkierAmb211>();
            string e = System.Environment.GetEnvironmentVariable("SKIVIEW_SKIERAMB");
            if (e == "0") inst.on = false;
            else if (!string.IsNullOrEmpty(e) && float.TryParse(e, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) { inst.k = Mathf.Clamp01(f); if (inst.k >= 0.999f) inst.on = false; }
            Debug.Log("[SkiView] skieramb211 " + (inst.on ? "ON k=" + inst.k.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " (skier renderers only, SH desat about luma, every camera)" : "OFF") + " (SKIVIEW_SKIERAMB), 6d2g port of Colin lf6j skieramb");
        }

        static SphericalHarmonicsL2 Desat(SphericalHarmonicsL2 s, float k)
        {
            for (int i = 0; i < 9; i++) { float y = 0.2126f * s[0, i] + 0.7152f * s[1, i] + 0.0722f * s[2, i]; s[0, i] = y + k * (s[0, i] - y); s[1, i] = y + k * (s[1, i] - y); s[2, i] = y + k * (s[2, i] - y); }
            return s;
        }

        void Scan()
        {
            var root = game != null ? game.skier : null;
            if (root != null)
            {
                scanBuf.Clear();
                root.GetComponentsInChildren(true, scanBuf);
                for (int i = 0; i < scanBuf.Count; i++) TryAddAmb(scanBuf[i], root);
            }
            if (layerRends211 == null) layerRends211 = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < layerRends211.Length; i++)
            {
                var r = layerRends211[i];
                if (r == null) continue;
                int l = r.gameObject.layer;
                if (l == 29 || l == 31) TryAddAmb(r, root);
            }
        }

        public static bool DiagLog = false;
        void LateUpdate()
        {
            SkiViewGcTrace.Begin("SkiView.SkierAmb");
            LateUpdateAmb();
            SkiViewGcTrace.End("SkiView.SkierAmb");
        }

        void LateUpdateAmb()
        {
            if (!on) return;
            if (game == null) { game = FindFirstObjectByType<SkiViewGame>(); if (game == null) return; }
            if (Time.frameCount - scanFrame >= 300) { scanFrame = Time.frameCount; Scan(); }   // late spawns / athlete swap
            var t = game.skier; if (t == null || rs.Count == 0) return;
            var lp = LightmapSettings.lightProbes; bool probes = lp != null && lp.count > 0;
            SphericalHarmonicsL2 s0; if (probes) LightProbes.GetInterpolatedProbe(t.position + Vector3.up * 1.2f, rs[0], out s0); else s0 = RenderSettings.ambientProbe;
            sh[0] = Desat(s0, k); mpb ??= new MaterialPropertyBlock();
            for (int i = 0; i < rs.Count; i++) { var r = rs[i]; if (r == null) continue; if (r.lightProbeUsage != LightProbeUsage.CustomProvided) r.lightProbeUsage = LightProbeUsage.CustomProvided; r.GetPropertyBlock(mpb); mpb.CopySHCoefficientArraysFrom(sh); r.SetPropertyBlock(mpb); }
            if (logged < 3 && (Time.frameCount % 600 == 90)) { logged++; if (DiagLog) Debug.Log($"[SkiView] skieramb211 f{Time.frameCount} k={k:0.00} renderers={rs.Count} src={(probes ? "probes" : "ambientProbe")} L0 rgb=({s0[0, 0]:0.000},{s0[1, 0]:0.000},{s0[2, 0]:0.000})->({sh[0][0, 0]:0.000},{sh[0][1, 0]:0.000},{sh[0][2, 0]:0.000})"); }
        }

        void OnDisable() { for (int i = 0; i < rs.Count; i++) if (rs[i] != null) rs[i].lightProbeUsage = usage[i]; }
    }
}
