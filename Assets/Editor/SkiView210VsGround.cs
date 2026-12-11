using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>210 Villa Serena: fill the false eastern flood in the heightmap and clip the
/// water plane to the shore so land around the lake reads as ground. Does not move the
/// course or boat path. Editor-only. Never -nographics.</summary>
public static class SkiView210VsGround
{
    public const string OutDir = @"C:\Users\BHeus\SWLM-Archives-inbox\r6b23\build210final";
    const string Scene = @"Assets/SkiView/Scenes/SkiViewLake_villaserena.unity";
    const string Venue = @"Assets/SkiView/Lakes/villaserena/venue.json";
    const float LandY = 1.15f;
    const float WetY = 0.20f;
    const float ShoreMargin = 4f;

    public static void FixAndCapture()
    {
        int n = Fix();
        Capture();
        Debug.Log("[SkiView] VS ground fix cells=" + n + " capture written");
    }

    public static int Fix()
    {
        EditorSceneManager.OpenScene(Scene);
        var terrain = Object.FindFirstObjectByType<Terrain>();
        if (terrain == null) { Debug.LogError("[SkiView] VS ground: no Terrain"); if (Application.isBatchMode) EditorApplication.Exit(2); return 0; }
        float[] shore = ReadShore();
        if (shore == null || shore.Length < 8) { Debug.LogError("[SkiView] VS ground: no shore"); if (Application.isBatchMode) EditorApplication.Exit(2); return 0; }

        var td = terrain.terrainData;
        Vector3 tpos = terrain.transform.position;
        Vector3 tsize = td.size;
        int res = td.heightmapResolution;
        float[,] hs = td.GetHeights(0, 0, res, res);
        int ar = td.alphamapResolution;
        var al = td.GetAlphamaps(0, 0, ar, ar);
        int layers = al.GetLength(2);
        int filled = 0;
        float want = Mathf.Clamp01((LandY - tpos.y) / tsize.y);

        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float wx = tpos.x + (x + 0.5f) / (res - 1) * tsize.x;
                float wz = tpos.z + (z + 0.5f) / (res - 1) * tsize.z;
                float wy = tpos.y + hs[z, x] * tsize.y;
                if (wy >= WetY) continue;
                if (InsideShore(shore, wx, wz, ShoreMargin)) continue;
                hs[z, x] = want;
                filled++;
                int ax = Mathf.Clamp(Mathf.RoundToInt(x * (ar - 1f) / (res - 1f)), 0, ar - 1);
                int az = Mathf.Clamp(Mathf.RoundToInt(z * (ar - 1f) / (res - 1f)), 0, ar - 1);
                for (int li = 0; li < layers; li++) al[az, ax, li] = li == 0 ? 1f : 0f;
            }

        td.SetHeights(0, 0, hs);
        td.SetAlphamaps(0, 0, al);
        EditorUtility.SetDirty(td);

        // write raw heightmap + splat next to the terrain for consistency
        string lakeDir = Path.GetFullPath(Path.Combine(Application.dataPath, "SkiView/Lakes/villaserena"));
        var raw = new byte[res * res * 2];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                int v = Mathf.Clamp(Mathf.RoundToInt(hs[z, x] * 65535f), 0, 65535);
                int i = (z * res + x) * 2;
                raw[i] = (byte)(v & 255); raw[i + 1] = (byte)(v >> 8);
            }
        File.WriteAllBytes(Path.Combine(lakeDir, "heightmap.r16"), raw);

        var water = GameObject.Find("Water");
        if (water != null)
        {
            var mf = water.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
                RebuildWater(mf.sharedMesh, water.transform.position, shore);
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        Debug.Log("[SkiView] VS ground: raised " + filled + " flood cells to land, water clipped to shore. course/path untouched.");
        return filled;
    }

    static void RebuildWater(Mesh mesh, Vector3 origin, float[] shore)
    {
        // Keep a 2 m grid over the shore bbox, only quads whose centre is inside the shore.
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
        for (int i = 0; i < shore.Length; i += 2)
        {
            if (shore[i] < x0) x0 = shore[i]; if (shore[i] > x1) x1 = shore[i];
            if (shore[i + 1] < z0) z0 = shore[i + 1]; if (shore[i + 1] > z1) z1 = shore[i + 1];
        }
        const float cell = 2f, pad = 2f;
        x0 = Mathf.Floor(x0 - pad); x1 = Mathf.Ceil(x1 + pad);
        z0 = Mathf.Floor(z0 - pad); z1 = Mathf.Ceil(z1 + pad);
        int nx = Mathf.CeilToInt((x1 - x0) / cell) + 1, nz = Mathf.CeilToInt((z1 - z0) / cell) + 1;
        var verts = new List<Vector3>(nx * nz);
        var tris = new List<int>();
        var idx = new int[nz, nx];
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                float wx = x0 + i * cell, wz = z0 + j * cell;
                idx[j, i] = verts.Count;
                verts.Add(new Vector3(wx - origin.x, 0f, wz - origin.z));
            }
        int kept = 0;
        for (int j = 0; j < nz - 1; j++)
            for (int i = 0; i < nx - 1; i++)
            {
                float cx = x0 + (i + 0.5f) * cell, cz = z0 + (j + 0.5f) * cell;
                if (!InsideShore(shore, cx, cz, 1.5f)) continue;   // slight outward so the bank is wet
                int a = idx[j, i], b = idx[j, i + 1], c = idx[j + 1, i], d = idx[j + 1, i + 1];
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
                kept++;
            }
        mesh.Clear();
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        Debug.Log("[SkiView] VS water mesh clipped: quads=" + kept + " verts=" + verts.Count);
    }

    public static void Capture()
    {
        EditorSceneManager.OpenScene(Scene);
        Directory.CreateDirectory(OutDir);
        var cam = Camera.main;
        if (cam == null)
        {
            var g = Object.FindFirstObjectByType<SkiView.SkiViewGame>();
            if (g != null) { if (g.cam == null) g.Init(); cam = g.cam; }
        }
        if (cam == null)
        {
            var go = new GameObject("VSGroundCam", typeof(Camera));
            cam = go.GetComponent<Camera>();
        }
        // High 3/4 view over the east bank: flooded trench was at x~50-110, lake at x~-45..27
        cam.transform.position = new Vector3(95f, 62f, 8f);
        cam.transform.LookAt(new Vector3(20f, 0f, 8f));
        cam.fieldOfView = 50f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 4000f;
        Write(cam, Path.Combine(OutDir, "villaserena-ground-210.png"));
    }

    static void Write(Camera cam, string dest)
    {
        const int W = 1920, H = 1080;
        cam.aspect = (float)W / H;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
        rt.Create();
        bool ok = false;
        try
        {
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) { RenderPipeline.SubmitRenderRequest(cam, req); ok = true; }
        }
        catch (System.Exception e) { Debug.LogWarning("[210-vs] capture req " + e.Message); }
        if (!ok) { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = prev;
        File.WriteAllBytes(dest, tex.EncodeToPNG());
        Debug.Log("[SkiView] wrote " + dest + " bytes=" + new FileInfo(dest).Length);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
    }

    static float[] ReadShore()
    {
        string text = File.ReadAllText(Venue);
        int i = text.IndexOf("\"shore\"");
        if (i < 0) return null;
        int a = text.IndexOf('[', i), b = text.IndexOf(']', a);
        if (a < 0 || b < 0) return null;
        var parts = text.Substring(a + 1, b - a - 1).Split(',');
        var s = new List<float>(parts.Length);
        foreach (var p in parts)
        {
            float v;
            if (float.TryParse(p.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
                s.Add(v);
        }
        if (s.Count >= 4 && (s[0] != s[s.Count - 2] || s[1] != s[s.Count - 1]))
        { s.Add(s[0]); s.Add(s[1]); }
        return s.ToArray();
    }

    /// <summary>Even-odd test with an optional outward margin (positive = grow the polygon).</summary>
    static bool InsideShore(float[] s, float x, float z, float margin)
    {
        if (margin != 0f)
        {
            // if already inside, stay; if outside, accept when within |margin| of an edge and margin>0
            bool inn = Pip(s, x, z);
            if (margin <= 0f) return inn;
            if (inn) return true;
            return DistToShore(s, x, z) <= margin;
        }
        return Pip(s, x, z);
    }

    static bool Pip(float[] s, float x, float z)
    {
        bool odd = false;
        int n = s.Length / 2;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            float yi = s[i * 2 + 1], yj = s[j * 2 + 1], xi = s[i * 2], xj = s[j * 2];
            if (((yi > z) != (yj > z)) && (x < (xj - xi) * (z - yi) / ((yj - yi) + 1e-18f) + xi)) odd = !odd;
        }
        return odd;
    }

    static float DistToShore(float[] s, float x, float z)
    {
        float best = float.MaxValue;
        int n = s.Length / 2;
        for (int i = 0; i < n - 1; i++)
        {
            float ax = s[i * 2], az = s[i * 2 + 1], bx = s[i * 2 + 2], bz = s[i * 2 + 3];
            float dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
            float t = l2 < 1e-8f ? 0f : Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / l2);
            float px = ax + t * dx, pz = az + t * dz;
            float d = (x - px) * (x - px) + (z - pz) * (z - pz);
            if (d < best) best = d;
        }
        return Mathf.Sqrt(best);
    }
}
