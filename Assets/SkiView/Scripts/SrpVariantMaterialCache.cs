using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>Caches per-variant Material instances so renderers never use MaterialPropertyBlock
    /// (preserving Unity URP SRP Batcher compatibility with zero per-frame allocations).</summary>
    public static class SrpVariantMaterialCache
    {
        static readonly Dictionary<int, Dictionary<string, Material>> cache = new Dictionary<int, Dictionary<string, Material>>(128);
        static readonly Dictionary<int, Material> baseLookup = new Dictionary<int, Material>(128);

        public static Material ResolveBase(Material mat)
        {
            if (mat == null) return null;
            return baseLookup.TryGetValue(mat.GetInstanceID(), out var orig) && orig != null ? orig : mat;
        }

        public static Material GetOrCreate(Material baseMat, string variantKey, Action<Material> configure)
        {
            if (baseMat == null) return null;
            var root = ResolveBase(baseMat);
            int id = root.GetInstanceID();
            if (!cache.TryGetValue(id, out var byKey) || byKey == null)
            {
                byKey = new Dictionary<string, Material>(8);
                cache[id] = byKey;
            }
            if (byKey.TryGetValue(variantKey, out var existing) && existing != null) return existing;
            var inst = new Material(root)
            {
                name = root.name,
                hideFlags = HideFlags.DontSave
            };
            configure?.Invoke(inst);
            byKey[variantKey] = inst;
            baseLookup[inst.GetInstanceID()] = root;
            return inst;
        }

        public static void SetSharedSlot(Renderer r, int slot, Material mat)
        {
            if (r == null || mat == null) return;
            var arr = r.sharedMaterials;
            if (slot < 0 || slot >= arr.Length || ReferenceEquals(arr[slot], mat)) return;
            arr[slot] = mat;
            r.sharedMaterials = arr;
        }

        public static string ColorKey(Color c)
        {
            Color32 c32 = c;
            return $"{c32.r:X2}{c32.g:X2}{c32.b:X2}{c32.a:X2}";
        }
    }
}
