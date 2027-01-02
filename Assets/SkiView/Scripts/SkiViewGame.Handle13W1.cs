using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Fold-in W1 (Diego): Nora's 13" tournament handle + rubber-sleeved V-bridle (SkiView_Handle_VBridle_13in_LOD012, md5 1ac1d6e8)
    /// and Christopher's IWWF short-line rope colours (SHORTLINE-COLOR-TABLE c2837061 via Nora shortline_colors.json).
    /// Switches (environment, read once, logged once):
    ///   SKIVIEW_W1HANDLE=1    opt-in (default OFF): draw Nora's handle mesh instead of the legacy bar, oriented X = bar, Z = tow, Y = up
    ///                         (Nora REPORT "Orientation change needed"); the rope line ends at the mesh's Tow_Attach and the legacy
    ///                         line-renderer V collapses. Default OFF because Nora measured 12-13 mm glove/grip interpenetration on the
    ///                         current Palm125 placement; it needs a capture + Justin's call before it ships on.
    ///   SKIVIEW_W1HANDHALF=0  with W1HANDLE on, keep rig.handHalf at the 0.10 runtime value instead of Nora's 0.0625 socket spacing.
    ///   SKIVIEW_W1ROPECOLOR=0 keep the legacy RopeColors[] (default ON: Christopher's IWWF hexes, same index order).
    /// The rope mesh (SkiView_ShortLine_Rope_LOD012) is NOT wired: the sagging line-renderer rope stays the runtime rope.
    /// </summary>
    public partial class SkiViewGame
    {
        const string W1_HANDLE_RES = "Wave1/SkiView_Handle_VBridle_13in_LOD012";
        static int w1HandleOn = -1, w1HandHalfOn = -1, w1RopeColOn = -1;

        static void W1HandleLoad()
        {
            if (w1HandleOn >= 0) return;
            w1HandleOn = System.Environment.GetEnvironmentVariable("SKIVIEW_W1HANDLE") == "0" ? 0 : 1;
            w1HandHalfOn = w1HandleOn == 1 && System.Environment.GetEnvironmentVariable("SKIVIEW_W1HANDHALF") != "0" ? 1 : 0;
            w1RopeColOn = System.Environment.GetEnvironmentVariable("SKIVIEW_W1ROPECOLOR") == "0" ? 0 : 1;
            Debug.Log("[SkiView] foldin w1handle " + (w1HandleOn == 1 ? "ON" : "OFF") + " (SKIVIEW_W1HANDLE, default OFF) handhalf0625 " + (w1HandHalfOn == 1 ? "ON" : "OFF")
                      + " (SKIVIEW_W1HANDHALF) ropecolor " + (w1RopeColOn == 1 ? "SHORTLINE" : "LEGACY") + " (SKIVIEW_W1ROPECOLOR)");
        }

        internal static bool Handle13W1On { get { W1HandleLoad(); return w1HandleOn == 1; } }

        // Christopher / Nora RopeColor_cs_recommended (sRGB), index = sim.ropeIndex (0 = 15 off ... 8 = 43 off).
        static readonly Color[] RopeColorsW1 = {
            Color.white,                          // 15 off   white vertex tint (multiplies charcoal material)
            new Color(0.878f, 0.416f, 0.118f),   // 22 off   orange
            new Color(0.886f, 0.725f, 0.149f),   // 28 off   yellow
            new Color(0.169f, 0.541f, 0.267f),   // 32 off   green
            new Color(0.137f, 0.369f, 0.710f),   // 35 off   blue
            new Color(0.420f, 0.247f, 0.627f),   // 38 off   violet
            new Color(0.839f, 0.847f, 0.863f),   // 39.5 off white
            new Color(0.851f, 0.310f, 0.541f),   // 41 off   pink
            new Color(0.149f, 0.157f, 0.173f),   // 43 off   black
        };

        /// <summary>Hook from ApplyRopeColor: the IWWF colour for this rope index when SKIVIEW_W1ROPECOLOR is on, else the legacy colour.</summary>
        static Color RopeColorW1(int i, Color legacy)
        {
            W1HandleLoad();
            return w1RopeColOn == 1 && i >= 0 && i < RopeColorsW1.Length ? RopeColorsW1[i] : legacy;
        }

        [System.NonSerialized] Transform h13Root, h13Tow; [System.NonSerialized] Renderer[] h13Legacy; [System.NonSerialized] bool h13Tried;

        /// <summary>Hook right after the legacy handle transform is written (hp = bar centre, bar = palm-to-palm axis).</summary>
        void Handle13W1Apply(Vector3 hp, Vector3 pyl, Vector3 bar)
        {
            if (!Handle13W1On || handle == null) return;
            if (!h13Tried)
            {
                h13Tried = true;
                var pf = Resources.Load<GameObject>(W1_HANDLE_RES);
                if (pf == null) { Debug.LogWarning("[SkiView] foldin w1handle: Resources/" + W1_HANDLE_RES + " missing, legacy handle kept"); return; }
                var go = Instantiate(pf); go.name = "W1_Handle13_Runtime";   // never parented under Gear125 (its filter destroys "Handle" renderers)
                h13Root = go.transform; h13Tow = FindChildW1(h13Root, "Tow_Attach");
                h13Legacy = handle.GetComponentsInChildren<Renderer>(true);
                foreach (var r in h13Legacy) if (r != null) r.forceRenderingOff = true;   // survives the per-frame enabled toggles
                float hh0 = rig != null ? rig.handHalf : -1f;
                if (w1HandHalfOn == 1 && rig != null) rig.handHalf = 0.0625f;
                int tris = 0; foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) tris += (int)(mf.sharedMesh.GetIndexCount(0) / 3);
                Debug.Log("[SkiView] foldin w1handle mesh=" + pf.name + " tow=" + (h13Tow != null) + " legacyHidden=" + h13Legacy.Length
                          + " handHalf " + hh0.ToString("0.000") + "->" + (rig != null ? rig.handHalf.ToString("0.000") : "n/a") + " lodTris(sub0)=" + tris);
            }
            if (h13Root == null) return;
            Vector3 tw = Vector3.ProjectOnPlane(pyl - hp, bar);
            if (tw.sqrMagnitude < 1e-6f) tw = Vector3.ProjectOnPlane(boatFwd, bar);
            if (tw.sqrMagnitude < 1e-6f || bar.sqrMagnitude < 1e-6f) return;
            tw.Normalize();
            h13Root.SetPositionAndRotation(hp, Quaternion.LookRotation(tw, Vector3.Cross(tw, bar)));   // local X = bar, Z = tow, Y = up
            bool vis = !DropRopeHidden && (h13Legacy == null || h13Legacy.Length == 0 || h13Legacy[0] == null || h13Legacy[0].enabled);
            if (h13Root.gameObject.activeSelf != vis) h13Root.gameObject.SetActive(vis);
        }

        /// <summary>Rope hook: with the handle mesh drawn, the line starts at its Tow_Attach (the mesh carries the V-bridle).</summary>
        Vector3 Handle13W1TowOr(Vector3 legacyApex)
        {
            return h13Root != null && h13Tow != null && h13Root.gameObject.activeSelf ? h13Tow.position : legacyApex;
        }

        bool Handle13W1DrawsBridle => h13Root != null && h13Tow != null && h13Root.gameObject.activeSelf;

        static Transform FindChildW1(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindChildW1(t.GetChild(i), n); if (r != null) return r; }
            return null;
        }
    }
}
