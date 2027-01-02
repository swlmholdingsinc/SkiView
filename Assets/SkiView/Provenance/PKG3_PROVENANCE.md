# Package 3 Asset Provenance (nora/phone-art-pkg3)

- **Author:** Nora Bergstrom (Lead Hard-Surface & Gear Artist, in-house)
- **Date:** January 2, 2027
- **Base:** Package 2 commit 4f47767f62dd7d359bf1c1fad79ac254e470b428
- **Authorization:** Ported from Nora's in-house Unreal-era kits with Scott Seeley's 11:03 PM CT approval to port Unreal assets directly to Unity.
- **Third-Party / Marketplace Content:** NONE. Zero Fab, Megascans, Quixel, or Epic Games content.
- **Reference images:** Real photos and kit renders were used only for visual comparison. No reference image was copied into the repository or any stage folder.
- **Trademark hygiene:** Deck graphics in the gear atlas use only the approved in-house marks SKI VIEW and PRO TOURNAMENT. Zero real brand marks. None of the restricted fibre trade names appear in any file, material, or texture.

## Sources
1. **Slalom skis (SkiV3_ToePlate.fbx, SkiV3_DoubleBoot.fbx):** Hulls are the existing in-house SkiV3 hulls, kept at the original LOD0 and LOD2 geometry (LOD1 decimated) with their original UVs kept so the runtime colourways in Resources/Skis/V3 still map correctly. Bindings rebuilt in Blender 5.2 as rubber tournament boots (high-wrap front boot, rear boot or rear toe piece, instep strap, lace rows, lace eyelets, ankle wrap band, cuff opening, mounting plate) modelled on the in-house slalom gear macro kit (slalom_gear_99_macro_kit). The aluminium slalom fin faces from the original bindings are kept.
2. **Trick ski (TrickSki_V1.fbx):** Hull kept at the original LOD0 and LOD2 geometry (LOD1 decimated), original UVs kept. Front boot, rear boot and rear toe strap rebuilt as separate objects so the SetupTrickBind toggle keeps working.
3. **Jump skis (JumpSki_V1_Pair.fbx):** Hulls decimated to 3,000 tris at LOD0 (limited by the 14,250 combined-gear cap for the pair plus handle), LOD2 kept at the original 492; original UVs kept. Bindings rebuilt as front and rear boots per ski, modelled on the in-house pro 3-event kit jump pair. Fins kept and moved onto the bindings atlas material.
4. **Handle + V-bridle (SkiView_Handle_VBridle_13in_LOD012.fbx):** Geometry from the in-house Kit A handle SM_AAA_Handle_VBridle_13in_v2.fbx (sv200_kitA_rope_handle_decal): 13 in bar, EVA grip, end caps, bridle V with wrap and knot, rope to the splice. Rotated 180 degrees about X to match the W1 orientation (bridle along -Y), decimated per LOD, re-UV'd into the gear atlas. Grip_L / Grip_R moved from +/-6.25 cm to +/-7.0 cm.
5. **Gear atlas (Assets/SkiView/Gear/Textures/T_Gear_Atlas_BaseColor/Normal/ORM.png):** Generated procedurally in-house (Python/PIL) at 2048x2048 (raised from 1024 for the Blake v3 pass). Binding, strap, hardware, grip, rope and end-cap regions. Phone overrides: ASTC 6x6 base colour, ASTC 5x5 normal, ASTC 8x8 ORM, mips on.

## Blake v3 pass
The v3 pass restored the slalom and trick hull edges and bevels, added an ankle wrap band and lace eyelets to the boots, raised boot, strap and lace tessellation, moved the strap and lace UVs onto the blue webbing swatch, raised the handle and bridle tessellation, and raised the gear atlas to 2k. No new source material was introduced.
