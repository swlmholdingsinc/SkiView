using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkiView
{
    /// <summary>Caches runtime-only per-variant Material instances (HideFlags.DontSave) so renderers never use
    /// MaterialPropertyBlock (preserving Unity URP SRP Batcher compatibility with zero per-frame allocations)
    /// and never mutate shared .mat assets on disk. Instances are destroyed on scene unload.</summary>
    public static class SrpVariantMaterialCache
    {
        static readonly Dictionary<int, Dictionary<string, Material>> cache = new Dictionary<int, Dictionary<string, Material>>(128);
        static readonly Dictionary<int, Material> baseLookup = new Dictionary<int, Material>(128);
        static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            cache.Clear();
            baseLookup.Clear();
            hooked = false;
        }

        static void EnsureHook()
        {
            if (hooked) return;
            hooked = true;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        static void OnSceneUnloaded(Scene scene)
        {
            Clear();
        }

        public static void Clear()
        {
            foreach (var kv in cache)
            {
                if (kv.Value == null) continue;
                foreach (var mat in kv.Value.Values)
                {
                    if (mat == null) continue;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(mat);
                    else UnityEngine.Object.DestroyImmediate(mat);
                }
                kv.Value.Clear();
            }
            cache.Clear();
            baseLookup.Clear();
        }

        public static Material ResolveBase(Material mat)
        {
            if (mat == null) return null;
            return baseLookup.TryGetValue(mat.GetInstanceID(), out var orig) && orig != null ? orig : mat;
        }

        public static Material GetOrCreate(Material baseMat, string variantKey, Action<Material> configure)
        {
            if (baseMat == null) return null;
            EnsureHook();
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
