using UnityEngine;

namespace SkiView
{
    /// <summary>Per-lake gelcoat tint: cached per-variant shared Material instances (SRP Batcher compatible, zero MPB).</summary>
    [ExecuteAlways]
    public class BoatPalette : MonoBehaviour
    {
        public string lake = "skiview";
        public Color deck = new Color32(0xF4, 0xF5, 0xF2, 0xFF), band = new Color32(0x1C, 0x3F, 0x9E, 0xFF),
                     accent = new Color32(0xB9, 0xC0, 0xC9, 0xFF), livery = Color.white;
        public float accentMetallic = 0.35f;

        void OnEnable() => Apply();
        void OnValidate() => Apply();

        public void Apply()
        {
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var baseMat = SrpVariantMaterialCache.ResolveBase(mats[i]);
                    if (baseMat == null) continue;
                    string n = baseMat.name;
                    Color? c = n.StartsWith("M_Gelcoat_Deck") ? deck : (n.StartsWith("M_Gelcoat_Band") || n.StartsWith("M_Driver_SWLM")) ? band
                             : n.StartsWith("M_Gelcoat_Accent") ? accent : n.StartsWith("M_Livery") ? livery : (Color?)null;
                    if (c == null) continue;
                    bool isAccent = n.StartsWith("M_Gelcoat_Accent");
                    Color col = c.Value;
                    float met = accentMetallic;
                    string key = "bp_" + SrpVariantMaterialCache.ColorKey(col) + (isAccent ? "_" + Mathf.RoundToInt(met * 100f) : "");
                    var vm = SrpVariantMaterialCache.GetOrCreate(baseMat, key, m =>
                    {
                        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                        if (isAccent && m.HasProperty("_Metallic")) m.SetFloat("_Metallic", met);
                    });
                    if (!ReferenceEquals(mats[i], vm)) { mats[i] = vm; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }
    }
}
