# Package 2 Asset Provenance (nora/phone-art-pkg2)

- **Author:** Nora Bergstrom (Lead Hard-Surface & Gear Artist, in-house)
- **Date:** January 1, 2027
- **Authorization:** Ported from Nora's in-house Unreal kits with Scott Seeley's 11:03 PM CT approval to port Unreal assets directly to Unity.
- **Third-Party / Marketplace Content:** **NONE.** Zero Fab, Megascans, Quixel, or Epic Games content.
- **Trademark Hygiene:** Only approved in-house marks (SV-200, SKI VIEW 200, SKI VIEW, PRO TOURNAMENT) appear in textures, meshes, and filenames. Zero Nautique, Zero-Off, AWSA, or IWWF marks.

## Source Kits (In-House Blender / Unreal Builds)
1. **Closed-Bow Tournament Tow Boat (Assets/SkiView/Boat/SkiBoat.fbx + T_SV200_Atlas_*):**
   - Geometry & 4k PBR source maps ported from Nora's in-house Blender Kit B3 (/workspace/krc40_stage/phase1_sv200_kitB3_motorbox_99, MD5-identical to D:\SkiViewScratch\sv200_kitB3_motorbox) and Kit A un-mirrored SKI VIEW 200 hull decals (T_AAA_SV200_HullGelcoat_BaseColor_4k.png, MD5 8d48bdc334b2151f7062d436b3e6a4c3).
   - Re-packed and decimated in Blender 5.2 to meet Blake's v2 mobile caps (LOD0 32,658 tris <= 34k; LOD1 5,408 tris <= 6k; 3 materials: 2 opaque + 1 thin transparent glass skipped on LOD1; 1x 2k hull/deck atlas + 1x 1k ORM).
2. **Smooth Tournament Buoy (Assets/SkiView/Meshes/SM_Buoy_80.fbx):**
   - Built from scratch in Blender 5.2 (80 tris exact, smooth normals, unit 1.0 m diameter matching Unity PrimitiveType.Sphere).
3. **Jump Ramp 2-Material Merge (Assets/SkiView/Ramp/Ramp_V1.fbx, RampV1_M_Ramp_V1_Apron.mat, Ramp_V1.prefab, T_Ramp_V1_ApronFrame_*):**
   - Derived from existing in-house Ramp_V1.fbx and its Apron/Frame textures; UVs remapped and Apron + Frame merged into a single 2k atlas material (2 materials total: Surface + ApronFrame).
