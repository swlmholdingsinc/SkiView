using UnityEngine;
namespace SkiView
{
    /// <summary>Slalom rope colour by length. 15–38 off as Scott specified (red, orange, yellow, green, blue, purple).
    /// 39.5 / 41 / 43 off follow IWWF World Waterski Rules 2026, Rule 5.09e (white, pink, black). See NOTES.md.
    /// 6d2n (Colin): also force a LineRenderer-safe unlit shader. The scene Rope.mat is URP/Lit
    /// (guid 933532a4fcc9baf4fa0491de14d08ed7) with generateLightingData=0, which renders
    /// Hidden/InternalErrorShader (bright error-magenta) in gameplay / rear / tower / wide shots.
    /// Does not change rope length, sag, physics, or IWWF colours. Never "make ropes easier".</summary>
    public partial class SkiViewGame
    {
        // IWWF 2026 5.09e: 18.25 red, 16.00 orange, 14.25 yellow, 13.00 green, 12.00 blue,
        // 11.25 violet (blue/white), 10.75 white, 10.25 pink, 9.75 black. Index matches SkierSim.ROPE_LABEL.
        public static readonly Color[] RopeColors = {
            Color.white,                       // 15 off  white vertex tint (multiplies charcoal material)
            new Color(0.95f, 0.45f, 0.05f),   // 22 off  orange
            new Color(0.95f, 0.82f, 0.10f),   // 28 off  yellow
            new Color(0.12f, 0.62f, 0.22f),   // 32 off  green
            new Color(0.12f, 0.32f, 0.86f),   // 35 off  blue
            new Color(0.48f, 0.16f, 0.72f),   // 38 off  purple / IWWF violet
            new Color(0.92f, 0.92f, 0.92f),   // 39.5 off white (IWWF 5.09e)
            new Color(0.95f, 0.40f, 0.62f),   // 41 off  pink  (IWWF 5.09e)
            new Color(0.08f, 0.08f, 0.08f),   // 43 off  black (IWWF 5.09e)
        };
        Material ropeMatRt; int ropeColorIdx = -1; int ropeShaderId; bool ropeShaderBroken = true;
        static Shader ropeUnlit211; static bool ropeUnlitTried, ropeFixLogged;

        static Shader FindRopeUnlit211()
        {
            if (ropeUnlitTried) return ropeUnlit211;
            ropeUnlitTried = true;
            // Resources first so the player cannot strip it. Then Shader.Find fallbacks.
            var rm = Resources.Load<Material>("SkiView/RopeUnlit211") ?? Resources.Load<Material>("Materials125/RopeUnlit211");
            if (rm != null && rm.shader != null) ropeUnlit211 = rm.shader;
            if (ropeUnlit211 == null) ropeUnlit211 = Shader.Find("SkiView/RopeUnlit");
            if (ropeUnlit211 == null) ropeUnlit211 = Shader.Find("Universal Render Pipeline/Unlit");
            if (ropeUnlit211 == null) ropeUnlit211 = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (ropeUnlit211 == null) ropeUnlit211 = Shader.Find("Sprites/Default");
            return ropeUnlit211;
        }

        static bool RopeShaderBroken211(Shader sh)
        {
            if (sh == null) return true;
            string n = sh.name ?? "";
            if (n.IndexOf("InternalError", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Hidden/Internal", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n == "Hidden/InternalErrorShader") return true;
            // URP Lit on a LineRenderer with generateLightingData=0 is the 6d2m magenta cause.
            if (n == "Universal Render Pipeline/Lit" || n == "Universal Render Pipeline/Simple Lit") return true;
            return false;
        }

        // 6d2n ROPEWIDTH6N (Diego, Karthik GO 12:44 PM CT Nov 27): the builder rope is 22 mm wide (real slalom rope ~6-8 mm; read as a ribbon in
        //   wide/rear/tower). Default ON at 9 mm. SKIVIEW_ROPEWIDTH6N=0 keeps the builder 22 mm; a number in metres (0.004..0.03) overrides,
        //   e.g. SKIVIEW_ROPEWIDTH6N=0.010. Width only: colours, shader (Colin 01), length, sag and SkierSim untouched.
        const float ROPEWIDTH6N_DEF = 0.0065f; static float ropeWidth6n = -2f; static bool ropeWidthLogged6n;
        void RopeWidth6n()
        {
            if (ropeWidth6n < -1f)
            {
                string e = System.Environment.GetEnvironmentVariable("SKIVIEW_ROPEWIDTH6N"); float v;
                if (e == "0") ropeWidth6n = -1f;
                else if (!string.IsNullOrEmpty(e) && float.TryParse(e, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= 0.004f && v <= 0.03f) ropeWidth6n = v;
                else ropeWidth6n = ROPEWIDTH6N_DEF;
            }
            if (ropeWidth6n < 0f) { if (!ropeWidthLogged6n) { ropeWidthLogged6n = true; Debug.Log($"[SkiView] 6d2n ropewidth6n OFF (builder {rope.startWidth * rope.widthMultiplier * 1000f:0.0} mm; SKIVIEW_ROPEWIDTH6N=0)"); } return; }
            if (Mathf.Abs(rope.widthMultiplier - 1f) > 1e-4f) rope.widthMultiplier = 1f;
            float wNow = ropeWidth6n;
            if (cam != null && cam.pixelHeight > 0)
            {
                Vector3 rMid = 0.5f * ((boatTow != null ? boatTow.position : boatPos) + skierPos);
                float dist = Mathf.Max(1f, Vector3.Distance(cam.transform.position, rMid));
                float pxWorld = 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / cam.pixelHeight;
                wNow = Mathf.Clamp(Mathf.Max(ropeWidth6n, pxWorld * 1.5f), ropeWidth6n, 0.03f);
            }
            if (Mathf.Abs(rope.startWidth - wNow) > 1e-5f || Mathf.Abs(rope.endWidth - wNow) > 1e-5f)
            {
                float was = rope.startWidth * 1000f; rope.startWidth = rope.endWidth = wNow;
                if (!ropeWidthLogged6n) { ropeWidthLogged6n = true; Debug.Log($"[SkiView] 6d2n ropewidth6n ON {was:0.0} -> {ropeWidth6n * 1000f:0.0} mm (SKIVIEW_ROPEWIDTH6N; 0 = builder 22 mm, number = metres)"); }
            }
        }

        public void EnsureRopeUnlit211()
        {
            if (rope == null) return;
            RopeWidth6n();   // 6d2n ROPEWIDTH6N
            var want = FindRopeUnlit211();
            var cur = rope.sharedMaterial;
            var curSh = cur != null ? cur.shader : null;
            if (want == null)
            {
                if (!ropeFixLogged) { ropeFixLogged = true; Debug.LogWarning("[SkiView] 6d2n rope: no unlit shader in the player (Resources/SkiView/RopeUnlit211 + Shader.Find all missed). Magenta may remain."); }
                return;
            }
            if (cur != null && cur.shader == want && ropeMatRt == cur) return;
            if (ropeMatRt == null || ropeMatRt.shader != want)
            {
                ropeMatRt = new Material(want) { name = "Rope_rt_6d2n" };
                if (cur != null && cur.HasProperty("_BaseMap") && ropeMatRt.HasProperty("_BaseMap")) ropeMatRt.SetTexture("_BaseMap", cur.GetTexture("_BaseMap"));
            }
            rope.sharedMaterial = ropeMatRt;
            if (!ropeFixLogged)
            {
                ropeFixLogged = true;
                Debug.Log($"[SkiView] 6d2n rope shader '{(curSh != null ? curSh.name : "null")}' -> '{want.name}' (LineRenderer unlit; generateLightingData stays 0). Rope colours unchanged.");
            }
        }

        public void ApplyRopeColor(int ropeIndex)
        {
            if (rope == null) return;
            int i = Mathf.Clamp(ropeIndex, 0, RopeColors.Length - 1);
            // Jump uses a 23 m (0-off / long-line) rope, which is not a coloured slalom loop. Leave the builder yellow.
            // Still swap the error shader so jump is not magenta either.
            EnsureRopeUnlit211();
            if (jumpMode) return;
            if (ropeMatRt != null)
            {
                var sh = ropeMatRt.shader; int sid = sh != null ? sh.GetInstanceID() : 0;
                if (sid != ropeShaderId) { ropeShaderId = sid; ropeShaderBroken = RopeShaderBroken211(sh); }   // shader.name allocates; only re-read when the shader changes
            }
            if (i == ropeColorIdx && ropeMatRt != null && !ropeShaderBroken) return;
            Color c = RopeColorW1(i, RopeColors[i]);   // fold-in W1: IWWF colours (SKIVIEW_W1ROPECOLOR=0 = legacy)
            rope.startColor = rope.endColor = c;
            if (rope.colorGradient != null)
            {
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                rope.colorGradient = g;
            }
            EnsureRopeUnlit211();
            if (ropeMatRt != null)
            {
                // Keep Nora's charcoal base color (linear 0.0116, 0.0116, 0.013 -> sRGB ~28,28,30) while vertex color stays white.
                Color matCol = (c == Color.white) ? new Color(0.0116f, 0.0116f, 0.013f, 1f).gamma : c;
                if (ropeMatRt.HasProperty("_BaseColor")) ropeMatRt.SetColor("_BaseColor", matCol);
                if (ropeMatRt.HasProperty("_Color")) ropeMatRt.SetColor("_Color", matCol);
                rope.sharedMaterial = ropeMatRt;
            }
            ropeColorIdx = i;
        }
    }
}
