using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>code-audit (2.0.2): replacements for the last primitive placeholders in the home-lake builder:
/// the 3rd-person tow handle, the house-G palms and the dock Adirondack chairs. No colliders anywhere.</summary>
public static partial class SkiViewBuilder
{
    /// <summary>Tournament handle, 0.330 m bar along handle-local +Y (SkiViewGame sets rotation = FromToRotation(up, bar)),
    /// unit-scaled root (SkiViewGame.Colin125 only rescales a primitive root). Ribbed 2.7 cm rubber grip over 26 cm,
    /// brushed aluminium bar showing at the ends, blue end plugs, bridle eyelets at +-0.141 m.</summary>
    static Transform BuildTowHandle3P(Transform root)
    {
        var rubber = Lit("HandleGrip", new Color(0.07f, 0.07f, 0.075f), 0.22f);
        var alu = Lit("HandleAlu", new Color(0.72f, 0.73f, 0.75f), 0.62f, 0.9f);
        var plug = Lit("HandlePlug", new Color(0.10f, 0.20f, 0.42f), 0.35f);
        var h = new GameObject("Handle").transform; h.SetParent(root, false);
        var c = new List<Vector3>(); var r = new List<Vector2>();
        for (float y = -0.130f; y <= 0.1301f; y += 0.0025f) { float rib = 0.5f + 0.5f * Mathf.Cos(y / 0.005f * Mathf.PI); c.Add(new Vector3(0, y, 0)); r.Add(Vector2.one * (0.0128f + 0.0007f * rib)); }
        LoftObj("Grip", h, FpLoft("tp_handle_grip", c, r, Vector3.right, 14), rubber);
        LoftObj("Bar", h, FpLoft("tp_handle_bar", new[] { new Vector3(0, -0.165f, 0), new Vector3(0, 0.165f, 0) }, new[] { Vector2.one * 0.0115f, Vector2.one * 0.0115f }, Vector3.right, 12), alu);
        for (int k = -1; k <= 1; k += 2)
        {
            LoftObj("Plug", h, FpLoft("tp_handle_plug" + (k < 0 ? "L" : "R"), new[] { new Vector3(0, k * 0.164f, 0), new Vector3(0, k * 0.171f, 0), new Vector3(0, k * 0.173f, 0) },
                new[] { Vector2.one * 0.0135f, Vector2.one * 0.0135f, Vector2.one * 0.010f }, Vector3.right, 12), plug);
            var eye = new List<Vector3>();
            for (int i = 0; i <= 14; i++) { float a = i / 14f * Mathf.PI * 2f; eye.Add(new Vector3(0.0105f * Mathf.Cos(a), k * 0.141f, 0.0105f * Mathf.Sin(a))); }
            LoftObj("Eyelet", h, FpLoft("tp_handle_eyelet" + (k < 0 ? "L" : "R"), eye, Taper(eye.Count, 0.0028f, 0.0028f), Vector3.up, 6, false), alu);
        }
        return h;
    }

    /// <summary>Authored RoyalPalm prefab scaled to height; false if the prefab is missing.</summary>
    static bool PlacePalm(Transform parent, Vector3 pos, float height, float yaw, int seed)
    {
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SkiView/Environment/Prefabs/RoyalPalm.prefab");
        if (pf == null) return false;
        var g = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        g.name = "RoyalPalm_" + seed; g.transform.localPosition = pos; g.transform.localRotation = Quaternion.Euler(0, yaw, 0); g.transform.localScale = Vector3.one;
        var rs = g.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return true;
        var b = rs[0].bounds; foreach (var rr in rs) b.Encapsulate(rr.bounds);
        if (b.size.y > 0.1f) g.transform.localScale = Vector3.one * (height / b.size.y);
        foreach (var col in g.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
        return true;
    }

    /// <summary>Fallback palm: gently curved lofted trunk + 9 arched, drooping frond blades (lofted strips), no sphere.</summary>
    static void BuildFrondPalm(Transform parent, string name, Vector3 pos, float height, float yaw, Material trunk)
    {
        var frondM = Lit("PalmFrondLofted", new Color(0.20f, 0.36f, 0.14f), 0.25f);
        var p = new GameObject(name).transform; p.SetParent(parent, false); p.localPosition = pos; p.localRotation = Quaternion.Euler(0, yaw, 0);
        var c = new List<Vector3>(); var r = new List<Vector2>();
        for (int i = 0; i <= 10; i++) { float u = i / 10f; c.Add(new Vector3(0.6f * u * u, height * u, 0)); r.Add(Vector2.one * Mathf.Lerp(0.24f, 0.14f, u)); }
        LoftObj("Trunk", p, FpLoft(name + "_trunk", c, r, Vector3.forward, 10), trunk);
        Vector3 crown = c[c.Count - 1];
        for (int f = 0; f < 9; f++)
        {
            float az = f * 40f * Mathf.Deg2Rad, len = 2.6f + 0.4f * Mathf.Sin(f * 2.3f);
            Vector3 dir = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
            var fc = new List<Vector3>(); var fr = new List<Vector2>();
            for (int i = 0; i <= 8; i++)
            {
                float u = i / 8f;
                fc.Add(crown + dir * (len * u) + Vector3.up * (0.9f * u - 1.9f * u * u));   // rises off the crown then droops
                fr.Add(new Vector2(Mathf.Lerp(0.05f, 0.45f, Mathf.Sin(u * Mathf.PI) * 0.9f + 0.1f * (1 - u)), 0.015f));   // wide flat blade, pointed ends
            }
            LoftObj("Frond" + f, p, FpLoft(name + "_frond" + f, fc, fr, Vector3.up, 8), frondM);
        }
    }

    /// <summary>Adirondack chair, same proportions as the DockV5 chairs (SkiViewBuilderEnv): sloped seat, raked back, wide arms, legs.
    /// pos = floor contact point.</summary>
    static void AdirondackChair(Transform parent, string name, Vector3 pos, float yaw, Material m)
    {
        var ch = new GameObject(name).transform; ch.SetParent(parent, false); ch.localPosition = pos; ch.localRotation = Quaternion.Euler(0, yaw, 0);
        Box("Seat", ch, new Vector3(0, 0.36f, 0.05f), new Vector3(0.62f, 0.06f, 0.55f), m, new Vector3(-8, 0, 0));
        Box("Back", ch, new Vector3(0, 0.62f, -0.28f), new Vector3(0.6f, 0.62f, 0.05f), m, new Vector3(-22, 0, 0));
        for (int k = -1; k <= 1; k += 2)
        {
            Box(k < 0 ? "ArmL" : "ArmR", ch, new Vector3(k * 0.36f, 0.52f, 0.02f), new Vector3(0.12f, 0.03f, 0.62f), m);
            Box(k < 0 ? "LegFL" : "LegFR", ch, new Vector3(k * 0.33f, 0.26f, 0.28f), new Vector3(0.05f, 0.52f, 0.05f), m);
            Box(k < 0 ? "LegBL" : "LegBR", ch, new Vector3(k * 0.30f, 0.17f, -0.20f), new Vector3(0.05f, 0.34f, 0.05f), m, new Vector3(-15, 0, 0));
        }
    }

    /// <summary>code-audit: tileable micro-normal on the first-person skin / glove / sleeve materials (null-safe).</summary>
    static void BindFpDetail(Material m, string tex, float tiling, float strength)
    {
        string p = "Assets/SkiView/FP/Textures/" + tex + ".png";
        if (AssetImporter.GetAtPath(p) is TextureImporter ti && (ti.textureType != TextureImporterType.NormalMap || ti.wrapMode != TextureWrapMode.Repeat))
        { ti.textureType = TextureImporterType.NormalMap; ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 4; ti.maxTextureSize = 512; ti.SaveAndReimport(); }
        var n = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        if (m == null || n == null) return;
        m.SetTexture("_BumpMap", n); m.SetTextureScale("_BumpMap", Vector2.one * tiling); m.SetTextureScale("_BaseMap", Vector2.one * tiling);
        m.SetFloat("_BumpScale", strength); m.EnableKeyword("_NORMALMAP"); EditorUtility.SetDirty(m);
    }
}
