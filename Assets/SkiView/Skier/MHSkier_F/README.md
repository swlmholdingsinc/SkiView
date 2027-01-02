# Ski View Unity — Female MetaHuman Skier Package (v107)
Athletes: Hannah Brooks (LINNET) & Sofia Lind (KESTREL)
Updated: 2027-01-02 08:59 CT

## Package Files (Exact Inventory — 24 files)
- SkiView_Body_MHSkier_F.fbx — Shared female Mixamo Armature (71 bones), SkiView_Body_F_LOD0/1/2 (16,077 / 5,196 / 2,424 tris; hand skin under gloves trimmed cleanly at |x| = 0.598m), SkiView_Gear_F_LOD0/1/2 (18,926 / 7,682 / 2,506 tris; body-derived double-walled solidified neoprene — 3.0mm vest, 2.0mm shorts, 1.2mm gloves — with outward outer normals, inward inner normals, filled rims, 0 non-manifold edges, exact 4 connected components: 1 vest + 1 shorts + 2 gloves; 0 penetrations on all LODs and tested poses).
- SkiView_Head_MHSkier_Hannah.fbx — SkiView_Head_Hannah_LOD0/1/2 + SkiView_Hair_Hannah_LOD0/1/2 (25,973 / 6,170 / 2,986 tris; source MHHeads12/LINNET, honey-blonde).
- SkiView_Head_MHSkier_Sofia.fbx — SkiView_Head_Sofia_LOD0/1/2 + SkiView_Hair_Sofia_LOD0/1/2 (25,968 / 6,170 / 2,984 tris; source MHHeads12/KESTREL, dark brunette).
- SkiView_Anim_PowerGrip_13in_F.fbx — Calibrated female power-grip animation clip wrapping the 13in waterski handle (r = 1.395 cm), exported with Armature + solidified SkiView_Gear_Gloves_F_LOD0 (30/40 finger bones curled). The clip was re-exported with the updated v107 gloves; the grip animation is unchanged.
- SkiView_MHSkier_F_ReviewSheet.jpg — 20-panel review sheet rendered with backface culling ON (matching Unity URP/Lit), heads and hair visible in all panels, camera clip_start 0.001, and true end-on bar wrap.
- materials.json, PROVENANCE.md, README.md, MD5SUMS.txt
- Textures/ — 15 texture maps (4096x2048 Skin BaseColor/Normal + 2048x1024 MaskMS per athlete; 2048x2048 GearAtlas BaseColor/Normal + 1024x1024 MaskMS; 1024x1024 Hair BaseColorAlpha/Normal + 512x512 MaskMS per athlete).

## Performance & QA Summary (Blake v3 Caps)
- Materials / SetPass: 3 materials / 2 expected SetPass per skier (URP/Lit, SRP Batcher compatible).
- Bones: 71 (cap <= 142). Max weights per vertex: 4 / 4 / 2 (LOD0 / LOD1 / LOD2). Draws: <= 6 / 4 / 2.
- Total LOD0 / LOD1 / LOD2: 60,976 / 19,048 / 7,916 tris (Hannah); 60,971 / 19,048 / 7,914 tris (Sofia) (caps 66,500 / 28,500 / 9,500).
- Body LOD0 / LOD1 / LOD2: 16,077 / 5,196 / 2,424 tris.
- Gear LOD0 / LOD1 / LOD2: 18,926 / 7,682 / 2,506 tris (caps 19,000 / 8,550 / 2,755).
  - Gear LOD0 breakdown: Vest 5,436 tris (1 island) + Shorts 3,764 tris (1 island) + Gloves 9,726 tris (2 islands).
- Connected Components (Islands): Vest=1, Shorts=1, Gloves=2 (Total=4); Non-manifold edges on Gear LOD0/1/2: 0 / 0 / 0.
- Penetrations across all LODs and poses: see the table below.

## v107 Collar, Neck Seam, Vest and Glove Fixes
- The glossy back-collar oval was replaced with a muted, soft-edged pale band. The gear center seams and upper back collar are non-metallic and match the surrounding neoprene roughness.
- The lower ends of both heads were trimmed at a shared neck ring on all three LODs. A smooth body neck bridge meets that ring and receives the head normals and matching seam weights. Original head armature, hair and export placement are preserved.
- The front V neckline is a symmetric, smooth curve on all three LODs.
- LOD0 gloves use smooth shading and weighted normals, with one additional loop on each of the ten fingers. Hidden inner glove geometry was reduced to stay within the gear cap.
- The lower vest now sits over the shorts at the waist. Both garments share body-derived deformation weights around this junction, reducing intersections in posed views; a few small intersections can remain in extreme poses.
- Small local adjustments to covered body skin preserve zero body vertices inside the gear.
- Use the v107 body FBX together with both v107 head FBXs and the updated gear textures.

## Previous v55 Skin Seam, Vest and Glove Fixes
- Hannah's and Sofia's body skin base colors were matched separately to each head's neck albedo, with a local blend around the neck seam. The color jump is substantially reduced, but a geometric transition line can still be seen in extreme close-ups.
- The vest was rebuilt from its body-derived outer surface on all three LODs with smoothed armholes, neckline and lower hem, and a two-segment rolled rim. Back, shoulder and side views were checked with backface culling ON.
- The shoulder straps were narrowed and fitted closer to the skin. Central shoulder samples are mostly 2–4 mm from skin to the inner strap surface; clearance and narrowing vary near the front and back transitions and are less uniform on LOD2.
- The LOD2 lower front hem fold was removed. The LOD1 and LOD2 lower vest now overlaps the waistband of the shorts more cleanly.
- LOD0 gloves received additional knuckle loops and smoothing, with grip contact retained. Hidden inner glove geometry was simplified to stay within the gear cap, and finger weights were blended near the knuckles.
- Two small local body adjustments, at the LOD0 forearm and LOD2 hip, remove remaining contacts with the gear.
- Panel 18 is a close rear three-quarter chase shot showing the head, torso and grip.
- Keep the v55 body FBX together with the updated per-athlete skin base-color textures.

## Previous v40 Changes
- Continuous shoulder straps, relaxed shoulder skin, and a smaller matte off-white back-collar band were introduced in v40 and are retained.

Penetration check — body vertices inside the gear solid, using ray-parity testing:
| Pose | LOD0 | LOD1 | LOD2 |
|---|---:|---:|---:|
| Rest | 0 | 0 | 0 |
| A-pose | 0 | 0 | 0 |
| @SlalomStance | 0 | 0 | 0 |
| @LeanLeft | 0 | 0 | 0 |
| FallForward | 0 | 0 | 0 |
| DeepWaterStart | 0 | 0 | 0 |

Rest is the undeformed pose. A-pose is the rendered pose with both arms lowered 40 degrees.
All three LODs have zero penetrations in every tested pose.
