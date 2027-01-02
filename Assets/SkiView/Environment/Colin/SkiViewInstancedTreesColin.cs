using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// GPU-instanced Terrain Tree Renderer (Colin Reid, Perf v02 / Look90 v01).
/// - Material-sorted Graphics.DrawMeshInstanced submission (eliminates redundant SetPass switches).
/// - Optional duplicate prototype consolidation (_B -> base, RipRapRock_B/C/D -> A) without modifying TerrainData.
/// - Distance culling for small understory plants beyond understoryMaxDistance.
/// - Dedicated low-poly shoreline impostor reflection pass for SkiViewPlanarReflectionColin (Layer 8, <= 3 SetPass).
/// - Zero-GC per-frame submission.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class SkiViewInstancedTreesColin : MonoBehaviour
{
    public float lod0Distance = 45f;
    public float lod1Distance = 110f;
    public float billboardDistance = 180f;
    public float maxTreeDistance = 950f;
    public float shadowDistance = 70f;
    public float understoryMaxDistance = 95f;
    public float cellSize = 60f;
    public bool disableTerrainTreeDraw = true;
    public bool mergeDuplicatePrototypes = true;

    [Header("Planar Reflection (ReflectShore Layer 8)")]
    public bool enableShorelineReflections = true;
    public float shoreReflectMaxY = 12f;
    public int maxReflectImpostorMaterials = 3;

    struct SubMeshDraw
    {
        public Mesh mesh;
        public int subMeshIndex;
        public Material material;
        public int matId;
        public bool castsShadows;
    }

    class ProtoInfo
    {
        public List<SubMeshDraw> lod0 = new List<SubMeshDraw>();
        public List<SubMeshDraw> lod1 = new List<SubMeshDraw>();
        public List<SubMeshDraw> lod2 = new List<SubMeshDraw>();
        public List<SubMeshDraw> lodFar = new List<SubMeshDraw>();
        public bool hasAny;
        public bool isSmallUnderstory;
        public int remapTarget = -1;
    }

    class CellProtoList
    {
        public int protoIndex;
        public Matrix4x4[] matrices;
    }

    class SpatialCell
    {
        public Bounds bounds;
        public Vector3 center;
        public List<CellProtoList> entries = new List<CellProtoList>();
    }

    struct PendingDraw
    {
        public Mesh mesh;
        public int subMeshIndex;
        public Material material;
        public int matId;
        public Matrix4x4[] buf;
        public int count;
        public ShadowCastingMode shadowMode;
        public bool receiveShadows;
    }

    sealed class PendingDrawComparer : IComparer<PendingDraw>
    {
        public int Compare(PendingDraw a, PendingDraw b)
        {
            int c = ((int)a.shadowMode).CompareTo((int)b.shadowMode);
            if (c != 0) return c;
            return a.matId.CompareTo(b.matId);
        }
    }

    const int B_LOD0 = 0;
    const int B_LOD1 = 1;
    const int B_LOD2 = 2;
    const int B_FAR  = 3;
    const int B_SHAD = 4;
    const int BUCKETS = 5;

    ProtoInfo[] protos;
    SpatialCell[] cells;
    SpatialCell[] reflCells;
    bool[] reflProtoAllowed;
    Matrix4x4[][][] mergeBufs;
    int[][] mergeCounts;
    Matrix4x4[][] reflBufs;
    int[] reflCounts;
    readonly List<Matrix4x4[]> chunkPool = new List<Matrix4x4[]>(64);
    int chunkPoolUsed;
    readonly List<PendingDraw> pendingDraws = new List<PendingDraw>(128);
    static readonly PendingDrawComparer s_Comparer = new PendingDrawComparer();
    readonly Plane[] frustumPlanes = new Plane[6];
    readonly Plane[] reflFrustumPlanes = new Plane[6];
    Terrain cachedTerrain;
    bool built;
    int lastSubmittedFrame = -1;

    void OnEnable()
    {
        Build();
    }

    static string CanonicalProtoName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        string low = name.ToLowerInvariant();
        if (low.Contains("douglas_fir") || low.StartsWith("douglasfir")) return "DouglasFir";
        if (low.Contains("western_red_cedar") || low.StartsWith("westernredcedar")) return "WesternRedCedar";
        if (low.Contains("maple")) return "BigleafMaple";
        if (low.Contains("cottonwood")) return "RedAlder";
        if (low.StartsWith("ripraprock_")) return "RipRapRock_A";
        if (name.EndsWith("_B", StringComparison.OrdinalIgnoreCase) || name.EndsWith("_b", StringComparison.Ordinal))
        {
            string stem = name.Substring(0, name.Length - 2);
            if (stem.IndexOf("Understory", StringComparison.OrdinalIgnoreCase) < 0)
                return stem;
        }
        return name;
    }

    public void Build()
    {
        built = false;
        cachedTerrain = GetComponent<Terrain>();
        if (cachedTerrain == null || cachedTerrain.terrainData == null) return;
        var td = cachedTerrain.terrainData;
        if (disableTerrainTreeDraw) cachedTerrain.treeDistance = 0f;

        var tProtos = td.treePrototypes;
        int pCount = tProtos.Length;
        protos = new ProtoInfo[pCount];
        var canonicalMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int p = 0; p < pCount; p++)
        {
            var pi = new ProtoInfo();
            protos[p] = pi;
            var pf = tProtos[p].prefab;
            if (pf == null) continue;

            string lowName = pf.name.ToLowerInvariant();
            pi.isSmallUnderstory = lowName.Contains("understory") || lowName.Contains("grass") || lowName.Contains("fern")
                || lowName.Contains("reed") || lowName.Contains("palmetto") || lowName.Contains("blackberry") || lowName.Contains("oats");

            if (mergeDuplicatePrototypes)
            {
                string canon = CanonicalProtoName(pf.name);
                if (canonicalMap.TryGetValue(canon, out int existingIdx))
                {
                    pi.remapTarget = existingIdx;
                }
                else
                {
                    canonicalMap[canon] = p;
                }
            }

            var lg = pf.GetComponent<LODGroup>();
            if (lg != null && lg.lodCount > 0)
            {
                var lods = lg.GetLODs();
                int n = lods.Length;
                int i0 = 0;
                int i1 = n >= 4 ? 1 : 0;
                int i2 = n >= 4 ? 2 : (n >= 2 ? n - 1 : 0);
                int iFar = n - 1;
                CollectRenderers(lods[i0].renderers, pi.lod0, !pi.isSmallUnderstory);
                CollectRenderers(lods[i1].renderers, pi.lod1, !pi.isSmallUnderstory);
                CollectRenderers(lods[i2].renderers, pi.lod2, !pi.isSmallUnderstory);
                CollectRenderers(lods[iFar].renderers, pi.lodFar, false);
            }
            else
            {
                var mrs = pf.GetComponentsInChildren<MeshRenderer>(false);
                CollectRenderers(mrs, pi.lod0, !pi.isSmallUnderstory);
                CollectRenderers(mrs, pi.lod1, !pi.isSmallUnderstory);
                CollectRenderers(mrs, pi.lod2, !pi.isSmallUnderstory);
                CollectRenderers(mrs, pi.lodFar, false);
            }

            if (pi.lod0.Count == 0 && pi.lodFar.Count > 0) pi.lod0.AddRange(pi.lodFar);
            if (pi.lod1.Count == 0) pi.lod1.AddRange(pi.lod0);
            if (pi.lod2.Count == 0) pi.lod2.AddRange(pi.lod1);
            if (pi.lodFar.Count == 0) pi.lodFar.AddRange(pi.lod2);
            pi.hasAny = pi.lod0.Count > 0;
        }

        Vector3 tPos = cachedTerrain.transform.position;
        Vector3 tSize = td.size;
        var instances = td.treeInstances;
        var cellMap = new Dictionary<long, Dictionary<int, List<Matrix4x4>>>(128);
        var cellBoundsMap = new Dictionary<long, Bounds>(128);
        var reflCellMap = new Dictionary<long, Dictionary<int, List<Matrix4x4>>>(64);
        var reflBoundsMap = new Dictionary<long, Bounds>(64);
        var reflMatCounts = new Dictionary<int, int>(16);
        float invCell = 1f / Mathf.Max(20f, cellSize);

        for (int i = 0; i < instances.Length; i++)
        {
            var ti = instances[i];
            int p = ti.prototypeIndex;
            if (p < 0 || p >= pCount) continue;
            if (protos[p].remapTarget >= 0 && protos[protos[p].remapTarget].hasAny)
                p = protos[p].remapTarget;
            if (!protos[p].hasAny) continue;

            Vector3 wp = tPos + new Vector3(ti.position.x * tSize.x, ti.position.y * tSize.y, ti.position.z * tSize.z);
            Quaternion rot = Quaternion.AngleAxis(ti.rotation * Mathf.Rad2Deg, Vector3.up);
            Vector3 scl = new Vector3(ti.widthScale, ti.heightScale, ti.widthScale);
            Matrix4x4 m = Matrix4x4.TRS(wp, rot, scl);

            int cx = Mathf.FloorToInt(wp.x * invCell);
            int cz = Mathf.FloorToInt(wp.z * invCell);
            long key = ((long)cx << 32) | (uint)cz;

            if (!cellMap.TryGetValue(key, out var pMap))
            {
                pMap = new Dictionary<int, List<Matrix4x4>>();
                cellMap[key] = pMap;
                cellBoundsMap[key] = new Bounds(wp + Vector3.up * 10f, new Vector3(16f, 32f, 16f));
            }
            else
            {
                var b = cellBoundsMap[key];
                b.Encapsulate(wp);
                b.Encapsulate(wp + Vector3.up * 26f);
                cellBoundsMap[key] = b;
            }
            if (!pMap.TryGetValue(p, out var list))
            {
                list = new List<Matrix4x4>(32);
                pMap[p] = list;
            }
            list.Add(m);

            // Shoreline reflection candidate: non-understory, low elevation near lake shore, has impostor
            if (!protos[p].isSmallUnderstory && wp.y >= -1.0f && wp.y <= shoreReflectMaxY && protos[p].lodFar.Count > 0)
            {
                if (!reflCellMap.TryGetValue(key, out var rpMap))
                {
                    rpMap = new Dictionary<int, List<Matrix4x4>>();
                    reflCellMap[key] = rpMap;
                    reflBoundsMap[key] = new Bounds(wp + Vector3.up * 10f, new Vector3(16f, 32f, 16f));
                }
                else
                {
                    var rb = reflBoundsMap[key];
                    rb.Encapsulate(wp);
                    rb.Encapsulate(wp + Vector3.up * 26f);
                    reflBoundsMap[key] = rb;
                }
                if (!rpMap.TryGetValue(p, out var rlist))
                {
                    rlist = new List<Matrix4x4>(16);
                    rpMap[p] = rlist;
                }
                rlist.Add(m);

                int matId = protos[p].lodFar[0].matId;
                reflMatCounts.TryGetValue(matId, out int mc);
                reflMatCounts[matId] = mc + 1;
            }
        }

        cells = new SpatialCell[cellMap.Count];
        int ci = 0;
        foreach (var kv in cellMap)
        {
            var sc = new SpatialCell { bounds = cellBoundsMap[kv.Key], center = cellBoundsMap[kv.Key].center };
            foreach (var pkv in kv.Value)
                sc.entries.Add(new CellProtoList { protoIndex = pkv.Key, matrices = pkv.Value.ToArray() });
            cells[ci++] = sc;
        }

        // Restrict reflection impostors to top maxReflectImpostorMaterials materials (<= 3 SetPass)
        var allowedMats = new HashSet<int>();
        var sortedMats = new List<KeyValuePair<int, int>>(reflMatCounts);
        sortedMats.Sort((a, b) => b.Value.CompareTo(a.Value));
        for (int i = 0; i < sortedMats.Count && i < maxReflectImpostorMaterials; i++)
            allowedMats.Add(sortedMats[i].Key);

        reflProtoAllowed = new bool[pCount];
        for (int p = 0; p < pCount; p++)
            reflProtoAllowed[p] = protos[p].hasAny && !protos[p].isSmallUnderstory && protos[p].lodFar.Count > 0 && allowedMats.Contains(protos[p].lodFar[0].matId);

        reflCells = new SpatialCell[reflCellMap.Count];
        int rci = 0;
        foreach (var kv in reflCellMap)
        {
            var sc = new SpatialCell { bounds = reflBoundsMap[kv.Key], center = reflBoundsMap[kv.Key].center };
            foreach (var pkv in kv.Value)
                if (reflProtoAllowed[pkv.Key])
                    sc.entries.Add(new CellProtoList { protoIndex = pkv.Key, matrices = pkv.Value.ToArray() });
            reflCells[rci++] = sc;
        }

        mergeBufs = new Matrix4x4[pCount][][];
        mergeCounts = new int[pCount][];
        reflBufs = new Matrix4x4[pCount][];
        reflCounts = new int[pCount];
        for (int p = 0; p < pCount; p++)
        {
            mergeBufs[p] = new Matrix4x4[BUCKETS][];
            mergeCounts[p] = new int[BUCKETS];
            for (int b = 0; b < BUCKETS; b++)
                mergeBufs[p][b] = new Matrix4x4[1023];
            reflBufs[p] = new Matrix4x4[1023];
        }

        built = true;
    }

    static void CollectRenderers(Renderer[] renderers, List<SubMeshDraw> dst, bool allowShadow)
    {
        if (renderers == null) return;
        foreach (var r in renderers)
        {
            if (r == null || !r.enabled) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Mesh mesh = mf.sharedMesh;
            var mats = r.sharedMaterials;
            bool castSh = allowShadow && r.shadowCastingMode != ShadowCastingMode.Off;
            int subCount = Math.Min(mesh.subMeshCount, mats.Length);
            for (int s = 0; s < subCount; s++)
            {
                var mat = mats[s];
                if (mat == null) continue;
                if (!mat.enableInstancing) mat = SkiView.SrpVariantMaterialCache.GetOrCreate(mat, "colin_inst_tree", m => m.enableInstancing = true);
                dst.Add(new SubMeshDraw { mesh = mesh, subMeshIndex = s, material = mat, matId = mat.GetInstanceID(), castsShadows = castSh });
            }
        }
    }

    Matrix4x4[] RentChunk()
    {
        if (chunkPoolUsed < chunkPool.Count) return chunkPool[chunkPoolUsed++];
        var arr = new Matrix4x4[1023];
        chunkPool.Add(arr);
        chunkPoolUsed++;
        return arr;
    }

    void PushMatrices(int p, int bucket, Matrix4x4[] src)
    {
        int idx = 0;
        while (idx < src.Length)
        {
            int cur = mergeCounts[p][bucket];
            int space = 1023 - cur;
            int take = Math.Min(space, src.Length - idx);
            Array.Copy(src, idx, mergeBufs[p][bucket], cur, take);
            mergeCounts[p][bucket] = cur + take;
            idx += take;
            if (mergeCounts[p][bucket] >= 1023) QueueBucket(p, bucket);
        }
    }

    void QueueBucket(int p, int bucket)
    {
        int cnt = mergeCounts[p][bucket];
        if (cnt <= 0) return;
        var pi = protos[p];
        var chunk = RentChunk();
        Array.Copy(mergeBufs[p][bucket], 0, chunk, 0, cnt);
        mergeCounts[p][bucket] = 0;

        if (bucket == B_SHAD)
        {
            var draws = pi.lod2;
            for (int d = 0; d < draws.Count; d++)
            {
                var sd = draws[d];
                if (!sd.castsShadows) continue;
                pendingDraws.Add(new PendingDraw { mesh = sd.mesh, subMeshIndex = sd.subMeshIndex, material = sd.material, matId = sd.matId, buf = chunk, count = cnt, shadowMode = ShadowCastingMode.ShadowsOnly, receiveShadows = false });
            }
        }
        else
        {
            List<SubMeshDraw> draws = (bucket == B_LOD0) ? pi.lod0 : (bucket == B_LOD1 ? pi.lod1 : (bucket == B_LOD2 ? pi.lod2 : pi.lodFar));
            for (int d = 0; d < draws.Count; d++)
            {
                var sd = draws[d];
                pendingDraws.Add(new PendingDraw { mesh = sd.mesh, subMeshIndex = sd.subMeshIndex, material = sd.material, matId = sd.matId, buf = chunk, count = cnt, shadowMode = ShadowCastingMode.Off, receiveShadows = true });
            }
        }
    }

    public void SubmitForCamera(Camera cam, bool explicitTarget = false)
    {
        if (!built || cells == null || cells.Length == 0 || cam == null) return;
        GeometryUtility.CalculateFrustumPlanes(cam, frustumPlanes);
        Vector3 camPos = cam.transform.position;
        float maxDistSq = maxTreeDistance * maxTreeDistance;
        Camera targetCam = explicitTarget ? cam : null;
        chunkPoolUsed = 0;
        pendingDraws.Clear();

        for (int c = 0; c < cells.Length; c++)
        {
            var cell = cells[c];
            Vector3 diff = cell.center - camPos;
            float distSq = diff.sqrMagnitude;
            if (distSq > maxDistSq + cellSize * cellSize) continue;
            if (!GeometryUtility.TestPlanesAABB(frustumPlanes, cell.bounds)) continue;

            float dist = Mathf.Sqrt(distSq);
            float edgeDist = Mathf.Max(0f, dist - cellSize * 0.45f);

            int bucket;
            if (edgeDist <= lod0Distance) bucket = B_LOD0;
            else if (edgeDist <= lod1Distance) bucket = B_LOD1;
            else if (edgeDist <= billboardDistance) bucket = B_LOD2;
            else bucket = B_FAR;

            bool castShadow = edgeDist <= shadowDistance;

            var entries = cell.entries;
            for (int e = 0; e < entries.Count; e++)
            {
                var entry = entries[e];
                int p = entry.protoIndex;
                if (protos[p].isSmallUnderstory && edgeDist > understoryMaxDistance) continue;
                PushMatrices(p, bucket, entry.matrices);
                if (castShadow && !protos[p].isSmallUnderstory)
                    PushMatrices(p, B_SHAD, entry.matrices);
            }
        }

        for (int p = 0; p < protos.Length; p++)
            for (int b = 0; b < BUCKETS; b++)
                if (mergeCounts[p][b] > 0) QueueBucket(p, b);

        // Sort by (shadowMode, materialInstanceID) so shared materials never bounce SetPass!
        pendingDraws.Sort(s_Comparer);
        for (int i = 0; i < pendingDraws.Count; i++)
        {
            var pd = pendingDraws[i];
            Graphics.DrawMeshInstanced(pd.mesh, pd.subMeshIndex, pd.material, pd.buf, pd.count, null, pd.shadowMode, pd.receiveShadows, 0, targetCam, LightProbeUsage.Off);
        }

        lastSubmittedFrame = Time.frameCount;
    }

    public int maxReflectInstances = 4000;
    public int LastReflTris { get; private set; }
    public int LastReflDraws { get; private set; }
    public int LastReflSetPass { get; private set; }

    public void SubmitForReflectionCamera(Camera reflCam, int reflectLayer, float maxDist)
    {
        SubmitForReflectionCamera(reflCam, Camera.main, 0f, reflectLayer, maxDist);
    }

    public void SubmitForReflectionCamera(Camera reflCam, Camera srcCam, float waterY, int reflectLayer, float maxDist)
    {
        LastReflTris = 0; LastReflDraws = 0; LastReflSetPass = 0;
        if (!built || !enableShorelineReflections || reflCells == null || reflCells.Length == 0 || reflCam == null) return;
        Camera frustumCam = srcCam != null ? srcCam : reflCam;
        GeometryUtility.CalculateFrustumPlanes(frustumCam, reflFrustumPlanes);
        Vector3 camPos = frustumCam.transform.position;
        float padSq = (maxDist + cellSize) * (maxDist + cellSize);

        for (int p = 0; p < protos.Length; p++) reflCounts[p] = 0;
        int totalSubmitted = 0;
        int rTris = 0, rDraws = 0, rMats = 0;
        int cap = maxReflectInstances > 0 ? maxReflectInstances : 4000;

        for (int c = 0; c < reflCells.Length; c++)
        {
            if (totalSubmitted >= cap) break;
            var cell = reflCells[c];
            if (cell.entries.Count == 0) continue;
            float dx = cell.center.x - camPos.x;
            float dz = cell.center.z - camPos.z;
            if (dx * dx + dz * dz > padSq) continue;

            Bounds b = cell.bounds;
            Vector3 mc = b.center;
            mc.y = 2f * waterY - mc.y;
            Bounds mirrored = new Bounds(mc, b.size);
            if (!GeometryUtility.TestPlanesAABB(reflFrustumPlanes, mirrored)) continue;

            for (int e = 0; e < cell.entries.Count; e++)
            {
                if (totalSubmitted >= cap) break;
                var entry = cell.entries[e];
                int p = entry.protoIndex;
                var src = entry.matrices;
                int idx = 0;
                while (idx < src.Length && totalSubmitted < cap)
                {
                    int cur = reflCounts[p];
                    int remCap = cap - totalSubmitted;
                    int take = Math.Min(Math.Min(1023 - cur, src.Length - idx), remCap);
                    Array.Copy(src, idx, reflBufs[p], cur, take);
                    reflCounts[p] = cur + take;
                    idx += take;
                    totalSubmitted += take;
                    if (reflCounts[p] >= 1023)
                    {
                        var sd = protos[p].lodFar[0];
                        Graphics.DrawMeshInstanced(sd.mesh, sd.subMeshIndex, sd.material, reflBufs[p], reflCounts[p], null, ShadowCastingMode.Off, false, reflectLayer, reflCam, LightProbeUsage.Off);
                        rDraws++; rTris += (int)(sd.mesh.GetIndexCount(sd.subMeshIndex) / 3) * reflCounts[p];
                        reflCounts[p] = 0;
                    }
                }
            }
        }

        for (int p = 0; p < protos.Length; p++)
        {
            if (reflCounts[p] > 0)
            {
                var sd = protos[p].lodFar[0];
                Graphics.DrawMeshInstanced(sd.mesh, sd.subMeshIndex, sd.material, reflBufs[p], reflCounts[p], null, ShadowCastingMode.Off, false, reflectLayer, reflCam, LightProbeUsage.Off);
                rDraws++; rMats++; rTris += (int)(sd.mesh.GetIndexCount(sd.subMeshIndex) / 3) * reflCounts[p];
                reflCounts[p] = 0;
            }
        }
        LastReflTris = rTris;
        LastReflDraws = rDraws;
        LastReflSetPass = Math.Min(rMats, maxReflectImpostorMaterials);
    }
    void LateUpdate()
    {
        if (lastSubmittedFrame == Time.frameCount) return;
        Camera cam = Camera.main;
        if (cam != null) SubmitForCamera(cam, false);
    }
}
