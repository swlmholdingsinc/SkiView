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
        const float TreeSetbackY = 2.35f;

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
                SlopeShoreTerrain(terrain);
                PaintShoreLawn(terrain);
                SetBackTrees(terrain, game);
                PlantIslandTrees(terrain, game);
                PlantShoreBelt(terrain);
                var instTrees216 = terrain.GetComponent<SkiViewInstancedTreesColin>(); if (instTrees216 == null || !instTrees216.enabled) terrain.drawTreesAndFoliage = true;
                if (System.Environment.GetEnvironmentVariable("SKIVIEW_TREE_DIAG") == "1") Debug.Log($"[SkiView][TreeDiag] lake={(game!=null?game.lakeId:"?")} treeDist={terrain.treeDistance:0} drawTrees={terrain.drawTreesAndFoliage} instTrees={(instTrees216!=null && instTrees216.enabled)} treeInstances={(terrain.terrainData!=null?terrain.terrainData.treeInstanceCount:0)} quality={SkiViewQuality.Current}");
            }

            SoftenBanks();
            SoftenShoreLip();
            HideRipRapTrees();
            HideRetainingWalls();
            HideShoreWalls();
            HideLooseShoreRocks();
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

        /// <summary>The near bank is a short cliff in the rider cameras. Ease that lip down so the lawn runs into the water.</summary>
        static void SlopeShoreTerrain(Terrain terrain)
        {
            var td = terrain.terrainData;
            int res = td.heightmapResolution;
            float[,] h = td.GetHeights(0, 0, res, res);
            float y0 = terrain.transform.position.y;
            float sy = td.size.y;
            if (sy < 0.01f) return;
            float cell = Mathf.Max(0.5f, td.size.x / Mathf.Max(1, res - 1));
            int reach = Mathf.Clamp(Mathf.RoundToInt(32f / cell), 4, 36);
            var dist = new int[res, res];
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                dist[z, x] = y0 + h[z, x] * sy < 0.10f ? 0 : reach + 1;
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                int d = dist[z, x];
                if (x > 0) d = Mathf.Min(d, dist[z, x - 1] + 1);
                if (z > 0) d = Mathf.Min(d, dist[z - 1, x] + 1);
                if (x > 0 && z > 0) d = Mathf.Min(d, dist[z - 1, x - 1] + 1);
                if (x + 1 < res && z > 0) d = Mathf.Min(d, dist[z - 1, x + 1] + 1);
                dist[z, x] = d;
            }
            for (int z = res - 1; z >= 0; z--)
            for (int x = res - 1; x >= 0; x--)
            {
                int d = dist[z, x];
                if (x + 1 < res) d = Mathf.Min(d, dist[z, x + 1] + 1);
                if (z + 1 < res) d = Mathf.Min(d, dist[z + 1, x] + 1);
                if (x + 1 < res && z + 1 < res) d = Mathf.Min(d, dist[z + 1, x + 1] + 1);
                if (x > 0 && z + 1 < res) d = Mathf.Min(d, dist[z + 1, x - 1] + 1);
                dist[z, x] = d;
            }
            int sloped = 0;
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float wy = y0 + h[z, x] * sy;
                int best = dist[z, x];
                if (wy < 0.04f || wy > 6.5f || best <= 0 || best > reach) continue;
                // Ramp from the waterline up to the lawn. A dark vertical face stayed in the bank cameras after a partial drop.
                float along = (best - 1) / (float)reach;
                float want = Mathf.Lerp(0.02f, wy, along * along * along);
                if (want >= wy - 0.01f) continue;
                h[z, x] = Mathf.Clamp01((want - y0) / sy);
                sloped++;
            }
            if (sloped > 0) td.SetHeights(0, 0, h);
            Debug.Log($"[SkiView] lake finish bank: sloped {sloped} shore samples");
        }

        /// <summary>The waterline splat is a dark gravel or shore-rock band, and from the rider cameras that band reads as a retaining wall.
        /// Paint the sloped bank as lawn so the grass runs into the water.</summary>
        static void PaintShoreLawn(Terrain terrain)
        {
            var td = terrain.terrainData;
            var layers = td.terrainLayers;
            if (layers == null || layers.Length == 0) return;
            int lawn = -1;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] == null) continue;
                string n = layers[i].name;
                if (n.IndexOf("Lawn", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Grass", System.StringComparison.OrdinalIgnoreCase) >= 0)
                { lawn = i; break; }
            }
            if (lawn < 0) lawn = 0;
            int aw = td.alphamapWidth, ah = td.alphamapHeight, ln = td.alphamapLayers;
            if (aw < 2 || ah < 2 || lawn >= ln) return;
            float[,,] map = td.GetAlphamaps(0, 0, aw, ah);
            float y0 = terrain.transform.position.y;
            int painted = 0;
            for (int z = 0; z < ah; z++)
            for (int x = 0; x < aw; x++)
            {
                float wy = y0 + td.GetInterpolatedHeight(x / (float)(aw - 1), z / (float)(ah - 1));
                if (wy < -0.08f || wy > 1.65f) continue;
                float shore = 1f - Mathf.InverseLerp(0.15f, 1.65f, wy);
                shore = Mathf.Clamp01(shore);
                if (shore < 0.08f) continue;
                for (int l = 0; l < ln; l++)
                    map[z, x, l] = Mathf.Lerp(map[z, x, l], l == lawn ? 1f : 0f, shore);
                painted++;
            }
            if (painted > 0) td.SetAlphamaps(0, 0, map);
            Debug.Log($"[SkiView] lake finish bank: painted {painted} shore samples as lawn");
        }

        static void SetBackTrees(Terrain terrain, SkiViewGame game)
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
                bool nearWater = wy < TreeSetbackY;
                if (!nearWater)
                {
                    for (int k = 0; k < 8 && !nearWater; k++)
                    {
                        float ang = k * 0.785398f;
                        float sx = wx + Mathf.Cos(ang) * 11f;
                        float sz = wz + Mathf.Sin(ang) * 11f;
                        float sy = terrain.SampleHeight(new Vector3(sx, 0f, sz)) + pos.y;
                        if (sy < 0.25f) nearWater = true;
                    }
                }
                if (nearWater && !(game != null && OnTurnIsland(game, new Vector3(wx, wy, wz)))) { dropped++; continue; }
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
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var baseMat = SrpVariantMaterialCache.ResolveBase(mats[i]);
                    if (baseMat == null) continue;
                    string n = baseMat.name;
                    bool rock = n.IndexOf("ShoreRock", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("seawall", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    bool mud = n.IndexOf("ShoreMud", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!rock && !mud) continue;
                    Color lawn = rock ? new Color(0.30f, 0.40f, 0.20f) : new Color(0.34f, 0.40f, 0.22f);
                    var vm = SrpVariantMaterialCache.GetOrCreate(baseMat, rock ? "lf216_bank_rock" : "lf216_bank_mud", m =>
                    {
                        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.Lerp(m.GetColor("_BaseColor"), lawn, 0.72f));
                        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.06f);
                    });
                    if (!ReferenceEquals(mats[i], vm)) { mats[i] = vm; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>The baked shore strip has a raised lip that reads as a wall from the air. Drop that lip so the bank slopes into the lawn.</summary>
        static void SoftenShoreLip()
        {
            var go = GameObject.Find("ShorelineEdging");
            if (go == null) return;
            if (GameObject.Find("ShorelineEdgingFinish") != null) { HideBatchedShore(go); return; }
            var mf = go.GetComponent<MeshFilter>();
            Mesh source = mf != null ? mf.sharedMesh : null;
            if (source == null || source.vertexCount == 0)
            {
                // A static batch can strip the source mesh. Rebuild the slope from the batched draw if it is still the wall.
                var batched = go.GetComponent<MeshRenderer>();
                if (batched != null) source = batched.GetComponent<MeshFilter>() != null ? batched.GetComponent<MeshFilter>().sharedMesh : null;
            }
            if (source == null || source.vertexCount == 0) { HideBatchedShore(go); return; }
            var mesh = Object.Instantiate(source);
            mesh.name = source.name + " (finish216)";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            var verts = mesh.vertices;
            var tf = go.transform;
            var terrain = Terrain.activeTerrain;
            Vector3 lakeCenter = terrain != null && terrain.terrainData != null
                ? terrain.transform.position + new Vector3(terrain.terrainData.size.x * 0.5f, 0f, terrain.terrainData.size.z * 0.5f)
                : Vector3.zero;
            int n = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                // Work in world metres. Dropping height alone leaves a vertical face. Pull the high lip inland so the bank slopes.
                Vector3 w = tf.TransformPoint(verts[i]);
                if (w.y < -0.55f || w.y > 5.2f) continue;
                Vector3 inland = w - lakeCenter;
                inland.y = 0f;
                if (w.y > 0.02f && inland.sqrMagnitude > 1f)
                {
                    // Pull the raised lip inland and drop it to the waterline. A partial drop left a dark wall in the rider cameras.
                    float rise = Mathf.Max(0f, w.y - 0.02f);
                    w += inland.normalized * Mathf.Min(3.2f, 0.55f + rise * 1.8f);
                    w.y = Mathf.Lerp(w.y, 0.04f, 0.94f);
                }
                else if (w.y <= 0.02f) w.y = Mathf.Lerp(w.y, -0.06f, 0.35f);
                verts[i] = tf.InverseTransformPoint(w);
                n++;
            }
            if (n == 0) { HideBatchedShore(go); return; }
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
            var rend = go.GetComponent<Renderer>();
            // The baked strip is statically batched, so a runtime mesh swap never reaches the drawn wall.
            // Draw the eased bank from a fresh renderer and hide the batched original.
            if (rend != null)
            {
                var drawn = new GameObject("ShorelineEdgingFinish");
                drawn.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation);
                drawn.transform.localScale = go.transform.lossyScale;
                drawn.AddComponent<MeshFilter>().sharedMesh = mesh;
                var copy = drawn.AddComponent<MeshRenderer>();
                copy.sharedMaterials = rend.sharedMaterials;
                copy.shadowCastingMode = rend.shadowCastingMode;
                copy.receiveShadows = rend.receiveShadows;
                HideBatchedShore(go);
                rend = copy;
            }
            if (rend != null)
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var baseMat = SrpVariantMaterialCache.ResolveBase(mats[i]);
                    if (baseMat == null || !baseMat.HasProperty("_BaseColor")) continue;
                    var vm = SrpVariantMaterialCache.GetOrCreate(baseMat, "lf216_shore_lip", m =>
                    {
                        m.SetColor("_BaseColor", Color.Lerp(m.GetColor("_BaseColor"), new Color(0.28f, 0.38f, 0.18f), 0.55f));
                    });
                    if (!ReferenceEquals(mats[i], vm)) { mats[i] = vm; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
            var mc = go.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = mesh;
            var finish = GameObject.Find("ShorelineEdgingFinish");
            if (finish != null)
            {
                var ff = finish.GetComponent<MeshFilter>();
                var fr = finish.GetComponent<Renderer>();
                if (ff != null && ff.sharedMesh != null)
                {
                    var lip = ff.sharedMesh.vertices;
                    var lipTf = finish.transform;
                    int pulled = 0;
                    for (int i = 0; i < lip.Length; i++)
                    {
                        Vector3 w = lipTf.TransformPoint(lip[i]);
                        if (w.y <= 0.12f) continue;
                        Vector3 inland = w - lakeCenter;
                        inland.y = 0f;
                        if (inland.sqrMagnitude > 1f) w += inland.normalized * Mathf.Min(3.6f, 0.8f + w.y * 1.6f);
                        w.y = 0.04f;
                        lip[i] = lipTf.InverseTransformPoint(w);
                        pulled++;
                    }
                    if (pulled > 0)
                    {
                        ff.sharedMesh.vertices = lip;
                        ff.sharedMesh.RecalculateNormals();
                        ff.sharedMesh.RecalculateBounds();
                        Debug.Log($"[SkiView] lake finish shore: pulled {pulled} lip vertices still above the water");
                    }
                }
                if (fr != null) fr.enabled = true;
            }
            Debug.Log($"[SkiView] lake finish shore: eased {n} lip vertices");
            var finishGo = GameObject.Find("ShorelineEdgingFinish");
            var finishR = finishGo != null ? finishGo.GetComponent<Renderer>() : null;
            if (finishR != null)
            {
                Bounds fb = finishR.bounds;
                Debug.Log($"[SkiView] lake finish shore mesh minY={fb.min.y:0.00} maxY={fb.max.y:0.00} size={fb.size.ToString("F1")}");
                // A finish strip that is still taller than a lawn lip reads as the retaining wall the ease was meant to remove.
                if (fb.size.y > 0.22f || fb.max.y > 0.28f)
                {
                    finishR.enabled = false;
                    Debug.Log("[SkiView] lake finish: hid the remaining shore wall mesh");
                }
            }
        }

        /// <summary>Static batching can keep drawing the baked shore wall after its renderer is disabled.</summary>
        static void HideBatchedShore(GameObject go)
        {
            if (go == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r != null) r.enabled = false;
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = null;
            go.SetActive(false);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled) continue;
                if (r.gameObject.name == "ShorelineEdgingFinish") continue;
                var filter = r.GetComponent<MeshFilter>();
                string meshName = filter != null && filter.sharedMesh != null ? filter.sharedMesh.name : "";
                bool shore = r.name.IndexOf("ShorelineEdging", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || meshName.IndexOf("shoreline", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!shore) continue;
                r.enabled = false;
            }
        }

        /// <summary>Riprap rocks planted as terrain trees read as a retaining wall along the bank. Drop those instances from the runtime terrain.</summary>
        static void HideRipRapTrees()
        {
            var terrain = Terrain.activeTerrain;
            if (terrain != null && terrain.terrainData != null)
            {
                var td = terrain.terrainData;
                var protos = td.treePrototypes;
                if (protos != null && protos.Length > 0)
                {
                    var rockProto = new bool[protos.Length];
                    for (int i = 0; i < protos.Length; i++)
                    {
                        var prefab = protos[i].prefab;
                        string prefabName = prefab != null ? prefab.name : "";
                        bool rock = prefabName.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0
                            || prefabName.IndexOf("Riprap", System.StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!rock && prefab != null)
                        {
                            foreach (var rend in prefab.GetComponentsInChildren<Renderer>(true))
                            {
                                if (rend == null || rend.sharedMaterial == null) continue;
                                string mn = rend.sharedMaterial.name;
                                if (mn.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0
                                    || mn.IndexOf("ShoreRock", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                { rock = true; break; }
                            }
                        }
                        rockProto[i] = rock;
                        if (rock) Debug.Log($"[SkiView] lake finish riprap prototype {i} {prefabName}");
                    }
                    var keep = new List<TreeInstance>(td.treeInstanceCount);
                    int removed = 0;
                    foreach (var ti in td.treeInstances)
                    {
                        int idx = ti.prototypeIndex;
                        if (idx >= 0 && idx < rockProto.Length && rockProto[idx]) { removed++; continue; }
                        keep.Add(ti);
                    }
                    if (removed > 0)
                    {
                        td.treeInstances = keep.ToArray();
                        terrain.Flush();
                    }
                    Debug.Log($"[SkiView] lake finish: removed {removed} riprap rocks from the bank");
                }
            }
            int hidden = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled || r is Terrain) continue;
                string n = r.name;
                bool rock = n.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!rock && r.sharedMaterial != null)
                    rock = r.sharedMaterial.name.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!rock) continue;
                r.enabled = false;
                hidden++;
            }
            if (hidden > 0) Debug.Log($"[SkiView] lake finish: hid {hidden} riprap rock renderers");
            PaintShoreRockAsBank();
        }

        /// <summary>The shoreline rock submesh still reads as a gray retaining wall after the lip is eased. Paint that strip as bank.</summary>
        static void PaintShoreRockAsBank()
        {
            var finish = GameObject.Find("ShorelineEdgingFinish");
            if (finish == null) return;
            var rend = finish.GetComponent<Renderer>();
            if (rend == null) return;
            var mats = rend.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var baseMat = SrpVariantMaterialCache.ResolveBase(mats[i]);
                if (baseMat == null) continue;
                string n = baseMat.name;
                if (n.IndexOf("ShoreRock", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var vm = SrpVariantMaterialCache.GetOrCreate(baseMat, "lf216_shorerock_bank", m =>
                {
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.27f, 0.36f, 0.16f, 1f));
                    if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(0.27f, 0.36f, 0.16f, 1f));
                });
                if (!ReferenceEquals(mats[i], vm)) { mats[i] = vm; changed = true; }
            }
            if (changed) rend.sharedMaterials = mats;
        }

        /// <summary>A shoreline strip that is still a vertical rock face reads as a retaining wall. Hide those faces so the lawn meets the water.</summary>
        static void HideShoreWalls()
        {
            int n = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled) continue;
                string name = r.name;
                if (name.IndexOf("ShorelineEdgingFinish", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("Dock", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("House", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("Ramp", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("Boat", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                Bounds b = r.bounds;
                bool shoreName = name.IndexOf("Shore", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Rock", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Bank", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Wall", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Edging", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!shoreName && r.sharedMaterial != null)
                {
                    string mn = r.sharedMaterial.name;
                    shoreName = mn.IndexOf("ShoreRock", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || mn.IndexOf("seawall", System.StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (!shoreName && r.sharedMaterial != null)
                {
                    string mn = r.sharedMaterial.name;
                    shoreName = mn.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || mn.IndexOf("ShoreDesert", System.StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (!shoreName)
                {
                    shoreName = name.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("Riprap", System.StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (!shoreName) continue;
                // A shoreline strip around the whole lake can be taller than 3.2 m and still read as a wall at the water.
                bool longShore = b.size.x > 20f || b.size.z > 20f;
                if (b.size.y < 0.28f || b.min.y > 0.55f || b.max.y < 0.08f) continue;
                if (!longShore && b.max.y > 3.2f) continue;
                // Riprap is a row of small rocks. Skipping anything under 4 m left that wall standing.
                bool rockBank = (name.IndexOf("Rock", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Riprap", System.StringComparison.OrdinalIgnoreCase) >= 0) && b.min.y < 0.45f;
                if (!rockBank && b.size.x < 4f && b.size.z < 4f) continue;
                r.enabled = false;
                n++;
            }
            if (n > 0) Debug.Log($"[SkiView] lake finish: hid {n} shoreline wall faces");
        }

        /// <summary>Individual shore stones sit in a row too short for the long-wall test, and they still read as a retaining wall.</summary>
        static void HideLooseShoreRocks()
        {
            int n = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled) continue;
                string name = r.name;
                if (name.IndexOf("Dock", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("House", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("Ramp", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("Boat", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("Post", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("Leg", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf("Tree", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                string mn = r.sharedMaterial != null ? r.sharedMaterial.name : "";
                bool rock = name.IndexOf("Rock", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Riprap", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Stone", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || mn.IndexOf("Rock", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || mn.IndexOf("RipRap", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || mn.IndexOf("ShoreRock", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || mn.IndexOf("Stone", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!rock) continue;
                Bounds b = r.bounds;
                if (b.min.y > 0.85f || b.max.y < -0.15f) continue;
                if (b.size.y > 3.4f) continue;
                r.enabled = false;
                n++;
            }
            if (n > 0) Debug.Log($"[SkiView] lake finish: hid {n} loose shore rocks");
        }

        static void HideRetainingWalls()
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t == null) continue;
                string name = t.name;
                if (name.IndexOf("seawall", System.StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("retaining", System.StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("shorewall", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                t.gameObject.SetActive(false);
                n++;
            }
            if (n > 0) Debug.Log($"[SkiView] lake finish: hid {n} retaining-wall pieces");
            int shown = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled) continue;
                Bounds b = r.bounds;
                if (b.size.y < 0.55f || b.min.y > 0.45f || b.max.y < 0.15f || b.max.y > 4f) continue;
                if (b.size.x > 80f && b.size.z > 80f) continue;
                Debug.Log($"[SkiView] shorewall {r.name} minY={b.min.y:0.00} maxY={b.max.y:0.00} size={b.size.ToString("F1")}");
                if (++shown >= 12) break;
            }
        }

        static void VaryHouses()
        {
            var roots = new Dictionary<string, List<Transform>>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t == null || t.parent == null) continue;
                string n = t.name;
                bool house = n.IndexOf("kit_", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("house", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("villa", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("ranch", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("pueblo", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("cottage", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("bldg", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!house) continue;
                if (t.GetComponent<Renderer>() == null && t.GetComponentInChildren<Renderer>() == null) continue;
                // Prefer the placed instance, not every child mesh.
                if (t.parent.name.IndexOf("kit_", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || t.parent.name.IndexOf("house", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                string key = n;
                int cut = key.IndexOf(" (");
                if (cut > 0) key = key.Substring(0, cut);
                if (!roots.TryGetValue(key, out var list)) { list = new List<Transform>(); roots[key] = list; }
                list.Add(t);
            }
            foreach (var kv in roots)
            {
                var list = kv.Value;
                for (int k = 0; k < list.Count; k++)
                {
                    var root = list[k];
                    float hue = ((k * 37 + 11) % 100) / 100f;
                    Color tint = Color.HSVToRGB(hue, 0.28f + 0.08f * (k % 3), 0.86f + 0.04f * (k % 4));
                    if (k > 0)
                    {
                        bool anyStaticBatch = false;
                        foreach (var sr in root.GetComponentsInChildren<Renderer>(true))
                            if (sr != null && sr.isPartOfStaticBatch) { anyStaticBatch = true; break; }
                        if (!anyStaticBatch)
                        {
                            root.localScale = Vector3.Scale(root.localScale, new Vector3(1f + 0.06f * (k % 3), 1f + 0.04f * ((k + 1) % 3), 1f + 0.05f * ((k + 2) % 3)));
                            root.localRotation *= Quaternion.Euler(0f, (k % 2 == 0 ? 1f : -1f) * (5f + 3f * (k % 4)), 0f);
                        }
                    }
                    int bucket = k % 6;
                    float bhue = ((bucket * 37 + 11) % 100) / 100f;
                    Color btint = Color.HSVToRGB(bhue, 0.28f + 0.08f * (bucket % 3), 0.86f + 0.04f * (bucket % 4));
                    string vkey = "lf216_house_" + bucket;
                    foreach (var r in root.GetComponentsInChildren<Renderer>())
                    {
                        if (r == null) continue;
                        var mats = r.sharedMaterials;
                        bool changed = false;
                        for (int m = 0; m < mats.Length; m++)
                        {
                            var baseMat = SrpVariantMaterialCache.ResolveBase(mats[m]);
                            if (baseMat == null) continue;
                            if (!baseMat.HasProperty("_BaseColor") && !baseMat.HasProperty("_Color")) continue;
                            var vm = SrpVariantMaterialCache.GetOrCreate(baseMat, vkey, mat =>
                            {
                                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.Lerp(mat.GetColor("_BaseColor"), btint, 0.55f));
                                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.Lerp(mat.GetColor("_Color"), btint, 0.55f));
                            });
                            if (!ReferenceEquals(mats[m], vm)) { mats[m] = vm; changed = true; }
                        }
                        if (changed) r.sharedMaterials = mats;
                    }
                }
                if (list.Count > 1) Debug.Log($"[SkiView] lake finish houses: varied {list.Count} copies of {kv.Key}");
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
            float k = lakeId == "heronmarsh" || lakeId == "tallpine" || lakeId == "marrowind" ? 0.62f : 0.40f;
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

        static readonly int IdAuthoredColor = Shader.PropertyToID("_SkiViewAuthoredColor");
        static readonly int IdBedClarity    = Shader.PropertyToID("_BedClarity");
        static readonly int IdShallowColor  = Shader.PropertyToID("_ShallowColor");
        static readonly int IdDeepColor     = Shader.PropertyToID("_DeepColor");

        static void ShowLakeBed(string lakeId)
        {
            // Shallows show the bed. A 1.35 m clarity made the whole 6 ft lake read as a dry bed from the rider cameras.
            float clarity = lakeId == "nightfire" ? 0.40f : lakeId == "heronmarsh" ? 0.50f : 0.72f;
            string bedKey = "lf216_bed_" + (lakeId ?? "default");
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool any = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var baseMat = SrpVariantMaterialCache.ResolveBase(mats[i]);
                    if (baseMat == null || baseMat.shader == null || baseMat.shader.name != "SkiView/Water") continue;
                    bool authored = baseMat.HasProperty(IdAuthoredColor) && baseMat.GetFloat(IdAuthoredColor) > 0.5f;
                    var vm = SrpVariantMaterialCache.GetOrCreate(baseMat, authored ? bedKey + "_auth" : bedKey, m =>
                    {
                        if (m.HasProperty(IdBedClarity)) m.SetFloat(IdBedClarity, Mathf.Max(m.GetFloat(IdBedClarity), clarity));
                        if (!authored)
                        {
                            if (m.HasProperty(IdShallowColor)) m.SetColor(IdShallowColor, Color.Lerp(m.GetColor(IdShallowColor), new Color(0.16f, 0.28f, 0.24f), 0.55f));
                            if (m.HasProperty(IdDeepColor)) m.SetColor(IdDeepColor, Color.Lerp(m.GetColor(IdDeepColor), new Color(0.035f, 0.09f, 0.10f), 0.45f));
                        }
                    });
                    if (!ReferenceEquals(mats[i], vm)) { mats[i] = vm; any = true; }
                }
                if (any) r.sharedMaterials = mats;
            }
        }

        static void ClampSky()
        {
            var sky = RenderSettings.skybox;
            if (sky == null) return;
            if (sky.HasProperty("_Exposure") && sky.GetFloat("_Exposure") > 1.02f)
            {
                var inst = SrpVariantMaterialCache.GetOrCreate(sky, "lf216_sky_exp1", m => m.SetFloat("_Exposure", 1.0f));
                if (inst != null) RenderSettings.skybox = inst;
            }
        }
    }
}
