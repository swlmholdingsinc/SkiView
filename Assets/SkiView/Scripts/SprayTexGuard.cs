// ART-1 rev2 (Colin, Dec 5 2026; Justin ruling: fallback must be transparent and logged, never white or any visible texture).
// NEW FILE, additive. No physics, no SkierSim / BoatPath / Kelvin / scoring, no Shader Graph, no SkiViewQuality.Spray change.
// Hard-edged squares = SkiView/SprayParticle quads whose _BaseMap sampled the shader default ("white", alpha 1 over the whole quad).
// This guard is a SAFETY NET only. It does not bind spray_drop / spray_sheet / spray_mist (that rebind is the real fix, once Diego
// names the emitter from the GUARD line). Any null, white, or alpha-less _BaseMap is replaced by a 1x1 ARGB32 texture with alpha 0,
// so the quad draws nothing instead of a white square.
//   Guarded(mat, who[, owned]): bound texture with an alpha format -> same instance, zero writes. Otherwise a runtime copy
//     (or in-place if owned) gets the transparent 1x1, and one log line per emitter:
//     "[SkiView] spraytex GUARD who=<emitter> was=<null|white|noalpha> -> transparent"
//     Shared assets are never written.
//   Audit(tag): one row per ParticleSystemRenderer. Only when -spraytexaudit or SKIVIEW_SPRAYAUDIT=1. Off = no work.
using UnityEngine;

namespace SkiView
{
    public static class SprayTexGuard
    {
        static Texture2D clear;
        static int guarded;
        public static int GuardedCount => guarded;
        static readonly string[] seen = new string[16];
        static int nSeen;

        /// <summary>1x1 ARGB32, RGBA all 0. Never white, never a visible texture.</summary>
        public static Texture2D Transparent()
        {
            if (clear != null) return clear;
            var t = new Texture2D(1, 1, TextureFormat.ARGB32, false, false)
            {
                name = "SprayTexGuard_Transparent",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            t.SetPixel(0, 0, new Color(0f, 0f, 0f, 0f));
            t.Apply(false, true);
            clear = t;
            return clear;
        }

        /// <summary>true = this material would draw a flat square: no _BaseMap, the white default, or a texture format with no alpha channel.</summary>
        public static bool Unbound(Material m, out string why)
        {
            why = null;
            if (m == null || !m.HasProperty("_BaseMap")) return false;   // not a SprayParticle-style material: not ours
            var t = m.GetTexture("_BaseMap");
            if (t == null) { why = "null"; return true; }
            if (t == Texture2D.whiteTexture) { why = "white"; return true; }
            var t2 = t as Texture2D;
            if (t2 != null && NoAlpha(t2.format)) { why = "noalpha"; return true; }
            return false;
        }

        static bool NoAlpha(TextureFormat f)
        {
            return f == TextureFormat.RGB24 || f == TextureFormat.DXT1 || f == TextureFormat.ETC_RGB4 || f == TextureFormat.ETC2_RGB
                || f == TextureFormat.PVRTC_RGB2 || f == TextureFormat.PVRTC_RGB4 || f == TextureFormat.RGB565 || f == TextureFormat.RGB9e5Float;
        }

        /// <summary>Return mat if it has a real alpha texture, else a runtime copy with the 1x1 transparent fallback (owned=true: the caller's own clone, fixed in place). Never writes a shared asset. Null in, null out. Never binds a visible texture.</summary>
        public static Material Guarded(Material m, string who, bool owned = false)
        {
            string why;
            if (!Unbound(m, out why)) return m;
            var c = owned ? m : new Material(m) { name = m.name + " (spraytex guard)", hideFlags = HideFlags.HideAndDontSave };
            c.SetTexture("_BaseMap", Transparent());
            guarded++;
            bool dup = false;
            for (int i = 0; i < nSeen; i++) if (seen[i] == who) { dup = true; break; }
            if (!dup)
            {
                if (nSeen < seen.Length) seen[nSeen++] = who;
                Debug.Log("[SkiView] spraytex GUARD who=" + who + " was=" + why + " -> transparent");
            }
            return c;
        }

        static bool auditOn, auditRead;
        static bool AuditOn()
        {
            if (auditRead) return auditOn; auditRead = true;
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++) if (a[i] == "-spraytexaudit") auditOn = true;
            if (System.Environment.GetEnvironmentVariable("SKIVIEW_SPRAYAUDIT") == "1") auditOn = true;
            return auditOn;
        }

        /// <summary>Diego's deterministic check: one line per ParticleSystemRenderer. A square emitter is the row with UNBOUND=null / white / noalpha, or the matching GUARD line (always logged, audit or not).</summary>
        public static void Audit(string tag)
        {
            if (!AuditOn()) return;
            var rs = Object.FindObjectsOfType<ParticleSystemRenderer>();
            int bad = 0;
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i]; var m = r.sharedMaterial; string why;
                bool u = Unbound(m, out why); if (u) bad++;
                Texture t = m != null && m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                var t2 = t as Texture2D;
                Debug.Log("[SkiView] spraytex AUDIT " + tag + " go=" + r.gameObject.name + " mode=" + r.renderMode + " enabled=" + r.enabled +
                          " mat=" + (m != null ? m.name : "NULL") + " shader=" + (m != null && m.shader != null ? m.shader.name : "NULL") +
                          " tex=" + (t != null ? t.name : "null") + (t2 != null ? " fmt=" + t2.format + " " + t2.width + "x" + t2.height + " mips=" + t2.mipmapCount : "") +
                          " UNBOUND=" + (u ? why : "no"));
            }
            Debug.Log("[SkiView] spraytex AUDIT " + tag + " renderers=" + rs.Length + " unbound=" + bad + " guarded=" + guarded);
        }
    }
}
