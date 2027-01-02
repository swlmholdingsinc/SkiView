using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// During the deep-water sit, the end-of-pass sink, and the vest float, URP Lit gear draws over the lake
    /// and the skier reads as sitting on the surface. Swap those gear materials onto a waterline clip shader
    /// while the cover is active, then put the original materials back.
    /// </summary>
    public static class SkierWaterClip216
    {
        static readonly Dictionary<Renderer, Material[]> saved = new Dictionary<Renderer, Material[]>();
        static readonly List<Renderer> rendBuf = new List<Renderer>(64);
        static readonly List<Material> matBuf = new List<Material>(8);
        static Renderer[] clipRends;
        static Material[][] clipMats;
        static Transform clipOwner;
        static Shader clipShader;
        static bool on;
        static readonly int ID_Cover = Shader.PropertyToID("_SVSkierCover");
        static readonly int ID_ClipY = Shader.PropertyToID("_SVWaterClipY");

        public static void Sync(Transform skier, bool wantOn)
        {
            if (Shader.GetGlobalFloat(ID_ClipY) < 0.001f) Shader.SetGlobalFloat(ID_ClipY, 0.015f);
            if (skier == null) return;
            // Push the clip onto each skier material as well. A global alone has left the body drawn on top of the lake.
            if (wantOn) PushClip(skier);
            if (wantOn == on && (!wantOn || saved.Count > 0)) return;
            if (!wantOn) { Restore(); return; }
            if (clipShader == null) clipShader = Shader.Find("SkiView/SkierWaterClipLit");
            if (clipShader == null)
            {
                var proto = Resources.Load<Material>("SkierWaterClipLit");
                if (proto != null) clipShader = proto.shader;
            }
            if (clipShader == null)
            {
                Debug.LogWarning("[SkiView] waterclip shader SkiView/SkierWaterClipLit missing");
                return;
            }
            rendBuf.Clear();
            skier.GetComponentsInChildren(true, rendBuf);
            for (int i = 0; i < rendBuf.Count; i++)
            {
                var r = rendBuf[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                string n = r.name;
                if (n.IndexOf("SkiV3", System.StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("SkiBody", System.StringComparison.OrdinalIgnoreCase) >= 0 || n == "Ski") continue;
                if (n.IndexOf("Spray", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (n.IndexOf("Rope", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var src = r.sharedMaterials;
                bool any = false;
                for (int m = 0; m < src.Length; m++)
                {
                    if (src[m] == null || src[m].shader == null) continue;
                    string sn = src[m].shader.name;
                    if (sn == "Universal Render Pipeline/Lit" || sn == "Universal Render Pipeline/Simple Lit") any = true;
                }
                if (!any) continue;
                saved[r] = src;
                var dst = new Material[src.Length];
                for (int m = 0; m < src.Length; m++)
                {
                    var s = src[m];
                    if (s == null || s.shader == null || (s.shader.name != "Universal Render Pipeline/Lit" && s.shader.name != "Universal Render Pipeline/Simple Lit"))
                    {
                        dst[m] = s;
                        continue;
                    }
                    var c = new Material(clipShader) { name = s.name + " (waterclip)", hideFlags = HideFlags.HideAndDontSave };
                    if (s.HasProperty("_BaseMap") && c.HasProperty("_BaseMap")) c.SetTexture("_BaseMap", s.GetTexture("_BaseMap"));
                    else if (s.HasProperty("_MainTex") && c.HasProperty("_BaseMap")) c.SetTexture("_BaseMap", s.GetTexture("_MainTex"));
                    if (s.HasProperty("_BaseColor") && c.HasProperty("_BaseColor")) c.SetColor("_BaseColor", s.GetColor("_BaseColor"));
                    else if (s.HasProperty("_Color") && c.HasProperty("_BaseColor")) c.SetColor("_BaseColor", s.GetColor("_Color"));
                    if (s.HasProperty("_BumpMap") && c.HasProperty("_BumpMap")) c.SetTexture("_BumpMap", s.GetTexture("_BumpMap"));
                    if (s.HasProperty("_Smoothness") && c.HasProperty("_Smoothness")) c.SetFloat("_Smoothness", s.GetFloat("_Smoothness"));
                    dst[m] = c;
                }
                r.sharedMaterials = dst;
            }
            on = true;
            CacheClipTargets(skier);
            PushClip(skier);
        }

        static void CacheClipTargets(Transform skier)
        {
            rendBuf.Clear();
            skier.GetComponentsInChildren(true, rendBuf);
            clipOwner = skier;
            clipRends = rendBuf.ToArray();
            clipMats = new Material[clipRends.Length][];
            for (int i = 0; i < clipRends.Length; i++)
                clipMats[i] = clipRends[i] != null ? clipRends[i].sharedMaterials : null;
        }

        static void PushClip(Transform skier)
        {
            Vector4 cover = Shader.GetGlobalVector(ID_Cover);
            float clipY = Shader.GetGlobalFloat(ID_ClipY);
            if (clipY < 0.001f) clipY = 0.015f;
            rendBuf.Clear();
            skier.GetComponentsInChildren(true, rendBuf);
            for (int i = 0; i < rendBuf.Count; i++)
            {
                var r = rendBuf[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                matBuf.Clear();
                r.GetSharedMaterials(matBuf);
                for (int m = 0; m < matBuf.Count; m++)
                {
                    var mat = matBuf[m];
                    if (mat == null) continue;
                    mat.SetVector(ID_Cover, cover);
                    mat.SetFloat(ID_ClipY, clipY);
                }
            }
        }

        static void Restore()
        {
            foreach (var kv in saved)
            {
                if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
            }
            saved.Clear();
            clipRends = null; clipMats = null; clipOwner = null;
            on = false;
        }
    }
}
