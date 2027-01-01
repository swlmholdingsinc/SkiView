using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// 2.0.7 lake finish, applied once per lake load on a runtime copy of the terrain so the baked assets stay untouched.
    /// Lakes stay at most 6 ft (1.83 m) deep, shore trees stand back from the water, both turn islands keep trees,
    /// retaining-wall shore rock reads as a sloped bank, and duplicate house colours are nudged apart.
    /// </summary>
    public static class LakeFinish216
    {
        public const float MaxDepthM = 1.83f;
        const float TreeSetbackY = 1.55f;

        public static void Apply(SkiViewGame game)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain != null && terrain.terrainData != null && terrain.terrainData.name.IndexOf("finish216", System.StringComparison.Ordinal) < 0)
            {
                var src = terrain.terrainData;
                var copy = Object.Instantiate(src);
                copy.name = src.name + " (finish216)";
                copy.hideFlags = HideFlags.HideAndDontSave;
                terrain.terrainData = copy;
                var col = terrain.GetComponent<TerrainCollider>();
                if (col != null) col.terrainData = copy;
                RaiseBed(terrain);
                SetBackTrees(terrain);
                PlantIslandTrees(terrain, game);
                PlantShoreBelt(terrain);
                terrain.drawTreesAndFoliage = true;
            }

            SoftenBanks();
            SoftenShoreLip();
            HideRetainingWalls();
            SetBackMeshTrees(game);
            VaryHouses();
            SoftenWarmGrade(game != null ? game.lakeId : null);
            ShowLakeBed(game != null ? game.lakeId : null);
            ClampSky();
        }

        static void RaiseBed(Terrain terrain)
        {
            var td = terrain.terrainData;
            int res = td.heightmapResolution;
            float[,] h = td.GetHeights(0, 0, res, res);
            float y0 = terrain.transform.position.y;
            float sy = td.size.y;
            if (sy < 0.01f) return;
            float floor01 = Mathf.Clamp01((-MaxDepthM - y0) / sy);
            int raised = 0;
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                if (h[z, x] >= floor01) continue;
                h[z, x] = floor01;
                raised++;
            }
            if (raised > 0) td.SetHeights(0, 0, h);
            Debug.Log($"[SkiView] lake finish bed: raised {raised} samples to {MaxDepthM:0.00} m");
        }

        static void SetBackTrees(Terrain terrain)
        {
            var td = terrain.terrainData;
            var trees = td.treeInstances;
            if (trees == null || trees.Length == 0) return;
            var keep = new List<TreeInstance>(trees.Length);
            int dropped = 0;
            Vector3 pos = terrain.transform.position;
            Vector3 size = td.size;
            for (int i = 0; i < trees.Length; i++)
            {
                var t = trees[i];
                float wx = pos.x + t.position.x * size.x;
                float wz = pos.z + t.position.z * size.z;
                float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + pos.y;
                if (wy < TreeSetbackY) { dropped++; continue; }
                keep.Add(t);
            }
            if (dropped > 0) td.treeInstances = keep.ToArray();
            Debug.Log($"[SkiView] lake finish trees: removed {dropped} in or beside the water, kept {keep.Count}");
        }

        static void PlantIslandTrees(Terrain terrain, SkiViewGame game)
        {
            if (game == null) return;
            game.EnsureIslandCentresPublic();
            var centres = game.islandCentres;
            if (centres == null || centres.Length < 2) return;
            var td = terrain.terrainData;
            if (td.treePrototypes == null || td.treePrototypes.Length == 0) return;
            int proto = 0;
            for (int i = 0; i < td.treePrototypes.Length; i++)
                if (td.treePrototypes[i].prefab != null) { proto = i; break; }
            var list = new List<TreeInstance>(td.treeInstances);
            int planted = 0;
            Vector3 pos = terrain.transform.position;
            Vector3 size = td.size;
            for (int i = 0; i + 1 < centres.Length; i += 2)
            {
                float cx = centres[i], cz = centres[i + 1];
                int nearby = 0;
                for (int t = 0; t < list.Count; t++)
                {
                    float wx = pos.x + list[t].position.x * size.x;
                    float wz = pos.z + list[t].position.z * size.z;
                    if ((wx - cx) * (wx - cx) + (wz - cz) * (wz - cz) < 18f * 18f) nearby++;
                }
                if (nearby >= 3) continue;
                for (int k = 0; k < 5; k++)
                {
                    float ang = k * 1.2566f;
                    float rad = 3.2f + (k % 3) * 1.4f;
                    float wx = cx + Mathf.Cos(ang) * rad;
                    float wz = cz + Mathf.Sin(ang) * rad;
                    float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + pos.y;
                    if (wy < 0.35f) continue;
                    var inst = new TreeInstance
                    {
                        position = new Vector3((wx - pos.x) / size.x, 0f, (wz - pos.z) / size.z),
                        widthScale = 0.85f + 0.08f * k,
                        heightScale = 0.9f + 0.06f * k,
                        color = Color.white,
                        lightmapColor = Color.white,
                        prototypeIndex = proto
                    };
                    inst.position.y = (wy - pos.y) / size.y;
                    list.Add(inst);
                    planted++;
                }
            }
            if (planted > 0) td.treeInstances = list.ToArray();
            if (planted > 0) Debug.Log($"[SkiView] lake finish islands: planted {planted} trees");
        }

        /// <summary>Barren banks (Floodlight Arena, Glacier Mirror) get a set-back tree line when the terrain has a prototype.</summary>
        static void PlantShoreBelt(Terrain terrain)
        {
            var td = terrain.terrainData;
            if (td.treePrototypes == null || td.treePrototypes.Length == 0) return;
            if (td.treeInstances != null && td.treeInstances.Length >= 80) return;
            int proto = 0;
            for (int i = 0; i < td.treePrototypes.Length; i++)
                if (td.treePrototypes[i].prefab != null) { proto = i; break; }
            var list = new List<TreeInstance>(td.treeInstances ?? System.Array.Empty<TreeInstance>());
            Vector3 pos = terrain.transform.position;
            Vector3 size = td.size;
            int planted = 0;
            for (int i = 0; i < 48; i++)
            {
                float u = (i + 0.5f) / 48f;
                float ang = u * Mathf.PI * 2f;
                float rad = 0.42f;
                float wx = pos.x + size.x * (0.5f + Mathf.Cos(ang) * rad);
                float wz = pos.z + size.z * (0.5f + Mathf.Sin(ang) * rad);
                float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + pos.y;
                if (wy < TreeSetbackY + 0.4f) continue;
                list.Add(new TreeInstance
                {
                    position = new Vector3((wx - pos.x) / size.x, (wy - pos.y) / size.y, (wz - pos.z) / size.z),
                    widthScale = 0.9f + 0.15f * (i % 3),
                    heightScale = 0.95f + 0.12f * ((i + 1) % 3),
                    color = Color.white,
                    lightmapColor = Color.white,
                    prototypeIndex = proto
                });
                planted++;
            }
            if (planted > 0)
            {
                td.treeInstances = list.ToArray();
                Debug.Log($"[SkiView] lake finish shore belt: planted {planted} trees");
            }
        }

        static void SoftenBanks()
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null) continue;
                var mats = r.materials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    string n = m.name;
                    bool rock = n.IndexOf("ShoreRock", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("seawall", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    bool mud = n.IndexOf("ShoreMud", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!rock && !mud) continue;
                    if (m.HasProperty("_BaseColor"))
                    {
                        Color c = m.GetColor("_BaseColor");
                        Color lawn = rock ? new Color(0.30f, 0.40f, 0.20f) : new Color(0.34f, 0.40f, 0.22f);
                        m.SetColor("_BaseColor", Color.Lerp(c, lawn, 0.72f));
                    }
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.06f);
                    changed = true;
                }
                if (changed) r.materials = mats;
            }
        }

        /// <summary>The baked shore strip has a raised lip that reads as a wall from the air. Drop that lip so the bank slopes into the lawn.</summary>
        static void SoftenShoreLip()
        {
            var go = GameObject.Find("ShorelineEdging");
            if (go == null) return;
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            var mesh = Object.Instantiate(mf.sharedMesh);
            mesh.name = mf.sharedMesh.name + " (finish216)";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            var verts = mesh.vertices;
            int n = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                if (verts[i].y < 0.12f || verts[i].y > 1.55f) continue;
                verts[i].y = Mathf.Lerp(verts[i].y, 0.08f, 0.82f);
                n++;
            }
            if (n == 0) return;
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
            var mc = go.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = mesh;
            Debug.Log($"[SkiView] lake finish shore: eased {n} lip vertices");
        }

        static void HideRetainingWalls()
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t == null) continue;
                string name = t.name;
                if (name.IndexOf("seawall", System.StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("retaining", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                t.gameObject.SetActive(false);
                n++;
            }
            if (n > 0) Debug.Log($"[SkiView] lake finish: hid {n} retaining-wall pieces");
        }

        static void VaryHouses()
        {
            var seen = new Dictionary<string, int>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null) continue;
                string n = r.name;
                if (n.IndexOf("kit_", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("house", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("villa", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("ranch", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("pueblo", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("cottage", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("bldg", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                string key = (r.sharedMaterial != null ? r.sharedMaterial.name : n) + "|" + n;
                seen.TryGetValue(key, out int k);
                seen[key] = k + 1;
                if (k == 0) continue;
                float hue = ((k * 37) % 100) / 100f;
                Color tint = Color.HSVToRGB(hue, 0.22f, 1f);
                r.transform.localScale = Vector3.Scale(r.transform.localScale, new Vector3(1f + 0.03f * (k % 3), 1f + 0.02f * ((k + 1) % 3), 1f + 0.025f * ((k + 2) % 3)));
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", tint);
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>Mesh trees (not terrain instances) that stand in the water or on the wet lip get hidden. Island trees stay.</summary>
        static void SetBackMeshTrees(SkiViewGame game)
        {
            var terrain = Terrain.activeTerrain;
            int hidden = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t == null || t.parent == null) continue;
                string n = t.name;
                if (n.IndexOf("tree", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("palm", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("oak", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("pinetree", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (t.GetComponent<Renderer>() == null && t.GetComponent<LODGroup>() == null) continue;
                Vector3 p = t.position;
                float ground = terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : p.y;
                if (ground >= TreeSetbackY) continue;
                if (game != null && OnTurnIsland(game, p)) continue;
                t.gameObject.SetActive(false);
                hidden++;
            }
            if (hidden > 0) Debug.Log($"[SkiView] lake finish mesh trees: hid {hidden} at the water");
        }

        static bool OnTurnIsland(SkiViewGame game, Vector3 p)
        {
            game.EnsureIslandCentresPublic();
            var c = game.islandCentres;
            if (c == null) return false;
            for (int i = 0; i + 1 < c.Length; i += 2)
            {
                float dx = p.x - c[i], dz = p.z - c[i + 1];
                if (dx * dx + dz * dz < 22f * 22f) return true;
            }
            return false;
        }

        static void SoftenWarmGrade(string lakeId)
        {
            // A warm key plus a hot sky reads as an orange cast on skin. Ease every lake, and ease the bright lanes harder.
            float k = lakeId == "heronmarsh" || lakeId == "tallpine" || lakeId == "marrowind" ? 0.55f : 0.28f;
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light == null || light.type != LightType.Directional) continue;
                Color c = light.color;
                light.color = Color.Lerp(c, new Color(1f, 0.97f, 0.93f), k);
                if (lakeId == "marrowind" && light.intensity > 1.05f) light.intensity = 1.05f;
            }
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, new Color(0.62f, 0.61f, 0.58f), k);
            if (RenderSettings.fog) RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, new Color(0.76f, 0.79f, 0.82f), k);
        }

        static void ShowLakeBed(string lakeId)
        {
            float clarity = lakeId == "marrowind" ? 0.45f : lakeId == "heronmarsh" ? 0.4f : lakeId == "nightfire" ? 0.25f : 0.65f;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool any = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || m.shader == null || m.shader.name != "SkiView/Water") continue;
                    if (!m.HasProperty("_BedClarity")) continue;
                    if (m.GetFloat("_BedClarity") < 0.05f) { m.SetFloat("_BedClarity", clarity); any = true; }
                }
                if (any) r.sharedMaterials = mats;
            }
        }

        static void ClampSky()
        {
            var sky = RenderSettings.skybox;
            if (sky == null) return;
            if (sky.HasProperty("_Exposure") && sky.GetFloat("_Exposure") > 1.2f)
                sky.SetFloat("_Exposure", 1.15f);
        }
    }
}
