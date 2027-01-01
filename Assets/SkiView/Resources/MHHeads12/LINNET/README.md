# LINNET — r12 MetaHuman head hand-off (unity_handoff/)
Holly, **r3** Sat Dec 5 2026, ~1:25 AM CST (r2c ~12:25 AM; r1 Fri Dec 4 ~11:25 PM CST). Schema: Sol `r12-mhheads/HOLLY-CHECKLIST.md`. Validator: `python3 /workspace/skiview-qa/sol/huge-update/r12-mhheads/verify/check_handoff.py` -> READY.

## Files
| file | what |
|---|---|
| `MH_LINNET_Head.fbx` | prefab `MH_LINNET_Head`: renderers `MH_LINNET_Head_LOD0/1/2` (26,435 / 3,211 / 1,411 tris incl. brows), 7 slots `MH_LINNET_{Skin,Eye,Cornea,EyeWet,Lashes,TeethMouth,Brows}`, shape keys Blink_L/R, Squint_L/R, LidFollow_Up/Down (all LODs), 1 UV set |
| `MH_LINNET_Hair.fbx` | prefab `MH_LINNET_Hair`: renderers `MH_LINNET_Hair_LOD0/1/2` (14,858 / 3,182 / 1,742 tris; incl. the card ponytail, nape fuzz and flyaways; LOD2 = 342 cap + 1,400 card tris), slots `MH_LINNET_Hair_Cap`, `MH_LINNET_Hair_Cards`, one UV set (combined atlas), vertex colour `Col` (R value, G jitter, B AO, **A ponytail sway weight**, see note 10) for `_UseVertexColor` 1, 100% `mixamorig:Head` |
| `materials.json` | Sol schema (Skin/Eye/Cornea/EyeWet/Lashes/Brows/Hair/TeethMouth), `body` `SkierV5_F_r5c_211`, `_N6Wet` 1, per-role `render_state` (r3), `lod_tris` [41,293, 6,393, 3,153], `legacy_ponytail125` false, `neck_ring_distinct` [32,32,32], `neck_ring_ids0..2` |
| `T_LINNET_*.png` + `.meta` | Skin BaseColor/Normal/MaskMS at 2k and 1k; Eye 1k; Hair atlas 1k (cards top 7/8, cap strip bottom 1/8); Lashes 1k; Brows 512; EyeWet 256; Mouth 64 |

Totals head+hair (r3): LOD0 41,293 <= 41,590; LOD1 6,393 <= 7,996; LOD2 3,153 <= 3,260.

## Skeleton / ring
- mixamorig only (67 bones; Face125's 4 non-skinning helpers `forearm_twist_L/R`, `DeltoidHelper_L/R` are dropped at export). Head skins to Head/Neck/Spine1/Spine2/L+R Shoulder/L+R Arm/L+R Eye (collar follows the body like Face125); hair to Head only.
- Neck ring = lowest boundary loop, 32 distinct verts on LOD0/1/2, no branches (verified after an FBX round-trip import). `neck_ring_idsN` are FBX control-point indices (= Blender vertex order), not Unity vertex indices after import splits.
- Ring weights = player body weights (uvref `INTERNAL_ONLY_125_Body_LOD0`, F r5c v5) interpolated at the nearest body-surface point; collar blends back to the Face125-transferred weights over 20 mm. Ring mean: Spine2 .588, Spine1 .219, Neck .157, RShoulder .031, LShoulder .005. Sol r12 passes these through as authored.

## Import settings (Unity)
- FBX: Scale Factor 1 (exported FBX_SCALE_ALL, -Z forward, Y up), Import BlendShapes on, Normals Import, Tangents Import (exported), no animation. Rig: Generic, bind by bone name (Hair125.cs:152 pattern).
- Normal maps: `textureType: 1`, `sRGBTexture: 0`. MaskMS: linear (sRGB 0), RGBA. BaseColor/atlas/alpha cards: sRGB. Metas are cloned from Diego's r11 OSPREY211 skin metas (platform overrides kept), guid = md5 of the Resources path.

## Binding notes
1. Blink driver: repoint to `MH_LINNET_Head_LOD0` (keys Blink_L/R, Squint_L/R, LidFollow_Up/Down).
2. **ponytail125 OFF for LINNET (r2).** The ponytail is now our own soft alpha cards inside `MH_LINNET_Hair_LOD0/1/2` (cards slot, same AnisoHair material and `_BaseColor`), skinned 100% to `mixamorig:Head` like the rest of the hair: no spring, no extra bones, no extra renderer. Cards: 28 shell cards in 2 rings + 3 crossing cards + 2 wrap cards at the tie + 14 tip wisps (LOD0 47 cards; LOD1 and LOD2 use the same subset, every 3rd shell card, up to 5 segments, so the ponytail doesn't change at the Phone-L switch). Sol's `Mh12CollectHide` already disables ponytail125 renderers whenever the MH head shows (`SkiMhHeadCore.HideLegacy`, MHHeads12.cs:220), so no code change is needed; `materials.json` carries `legacy_ponytail125: false` as a record. PonytailSpring125 swing is lost for LINNET (the cards follow the Head bone rigidly).
3. Hair `_BaseColor` is written as a raw linear vector (0.1706, 0.0272, 0.0100, 1) = LINNET hair sRGB (0.45, 0.18, 0.10). AnisoHair base = `_BaseColor` x lerp(0.82, 1.12, atlas luminance); the atlas only modulates.
   - Diego: Athletes.cs:220 disables any renderer whose name contains "hair" unless it is live hair, and :230 overwrites `_BaseColor` (cap white / Hair125 grey / at.hair). Sol's glue runs after that loop; if that loop ever runs again after spawn, MH_LINNET_Hair would be disabled or recoloured. Renderer names do not contain "cap", so the white-cap rule does not hit them.
4. Lashes/Brows use URP Lit with `_AlphaClip` 1 / `_Cutoff` 0.35 floats. A float alone does not enable `_ALPHATEST_ON`; r3: the keyword set is now written per role in `render_state` (note 11) and Colin's SkiMhLook12 hook sets it (Diego's r4a white eyes / grey flecks were these missing keywords).
5. Phone-L LOD1->LOD2: hard cut until the crossfade proposal (`../../shader/PROPOSAL-lod-crossfade.diff`) lands; offline switch pair mean |diff| see `../review/switch_PhoneL_metric.json` (r2 re-measure; r1 was 5.67/255).
6. Hair LOD2 stays a full card set (subset of LOD1 cards plus fringe stubs), so LOD2 still reads as hair, not a helmet. r2: LOD2 keeps every LOD1 nape card, and LOD1/LOD2 cards start narrow at the root (45% width over the first 30%), so the nape edge doesn't go ragged or pop at the switch.
7. r2 textures: skin BaseColor/Normal/MaskMS regenerated (neck band removed, under-eye spray breakup); Brows atlas regenerated (stronger). Same names, paths and metas.
8. r2c (Justin 12:10 AM / Colin light check): skin BaseColor low-pass is pulled region by region (forehead, temples, cheeks, jaw, chin, throat, plus a 4.5 cm jaw/throat ramp at z 1.500 to 1.545) toward the neck/body Lab. Cheek, lip and nose flush stays local (70% protected), and the neck ring is unchanged (54.44, 5.39, 8.65). MaskMS A now ramps from face to neck over about 5 cm (it used to step 0.65 to 0.42 within 2 cm). (r3: superseded for R, see note 12.)
9. Eye: `T_LINNET_Eye_1k` stays at the authored iris size (limbus r 0.138 and pupil r 0.042 of the texture width, 8.8 mm iris), per Justin 12:10 AM. The EyeCornea UV scale (1.38) and the EyeCatch hook are being fixed in code by Colin, Sol and Diego. A 1.38x pre-scaled alt is kept off-handoff at `_work/LINNET/alt_eye_iris138/` and is NOT the default. `materials.json` Eye now carries `_ScleraColor` = (0.82, 0.78, 0.74, 1) as a raw vector, a starting value per Justin.

## r3 (Sat Dec 5 2026, ~1:25 AM CST)
10. **Hair vertex colour A = ponytail sway weight** (no sway diff): ponytail cards 0 at the root to 1 at the tip (length-normalised along the ponytail, tip wisps continue to 1); everything else (cap, scalp cards, fringe, nape fuzz, flyaways) A = 0. Survives the FBX round-trip (`_work/LINNET/build/vcolA_check_fbx.json`: LOD0 A 0..1, 5.6% of loops > 0; LOD1 0..1; LOD2 0..0.996). The live SkiViewAnisoHair reads only vc.r/g/b under `_UseVertexColor`, so A does not multiply alpha or colour; Sol's patched sway reads vc.a with `_PonyWeightSrc` 1. **No UV2 needed.**
11. **render_state** per role in `materials.json` (documentation, mirrors Colin's SkiMhLook12.cs; the validator ignores the key): Cornea transparent, premultiply, queue 3000; EyeWet transparent SrcAlpha/OneMinusSrcAlpha, ZWrite 0, `_SURFACE_TYPE_TRANSPARENT`, queue 3001; Lashes/Brows `_ALPHATEST_ON`, cutoff .35, LashQueue 2450, cull off (lashes), no shadow caster; Hair float `_AlphaClip`, queue 2450, **A2C requested on desktop only** (`_AlphaToMask`; not written into the floats, so phones keep plain clip).
12. **MaskMS R for the `_N6` path** (Colin 12:40, `_N6Wet` 1, R12DEFAULTS=1): neck/collar R 0.65 at z <= 1.47 (head frame), held to 1.50, smoothstep to the face R over 1.50-1.57; ring R 0.65 = body ring R. A unchanged. **The legacy path (R12DEFAULTS=0) is unchanged** (R not read there).
13. **Skin face pull (Colin 12:40 keys only):** forehead k_ab 1.2 / k_L 1.0 / target (53.0, 5.8, 9.2); cheeks k_ab 1.35 / k_L 1.0 / target (52.6, 5.8, 9.2); chin k_ab 1.0; forehead/cheek regions per Colin; flush_keep 1.0 (FLUSH coordinates unchanged); face_pull_ramp_z [1.5, 1.545]. No face-only warmth.
14. **Hair silhouette (Justin 12:30/12:54):** irregular front hairline (azimuth noise + strand-tip cap alpha), front sweep cards, flyaways at the temples and crown edge to break the skullcap read, lower nape hairline with nape fuzz cards. Cap boundary protected in decimation; cap strip alpha has strand-tip edges (cap material is alpha-tested now). Phone-L LOD1/2 pair re-measured, see `../review/`.
15. Eye stays authored (iris re-bake cancelled).
16. `body` = `SkierV5_F_r5c_211` in `materials.json`.

## r4 (Dec 10, 2026)
17. **Hair `_BaseColor`:** HANNAH BROOKS lineup colour, sRGB (0.58, 0.44, 0.26), linear (0.2957, 0.1626, 0.0550), divided by the atlas mean linear lum 0.516 (clamped at 1) → **(0.5733, 0.3152, 0.1066)**. r3 was (0.1706, 0.0272, 0.0100). See `hair_basecolor_r4` in materials.json.
18. **No alpha-to-coverage.** It draws opaque on non-MSAA targets. Card edges use the alpha-test cutoff 0.35, with the atlas RGB dilated into the clipped texels on every mip. The alpha-tested texture metas have `mipMapsPreserveCoverage: 1` and `alphaTestReferenceValue: 0.35`.
19. **Hair:**
    - crown lift 5 mm with 7 clumps and part lines toward the tie
    - soft sideburn cards in front of the ear (az 50–82)
    - new cards wrapped behind the ear (az 100–128)
    - lower, irregular nape with fuzz
    - LOD2 keeps the LOD1 cards rooted within 12 mm of the cap edge (no dark crown-edge gap)
    - the cap UV edge distance is recomputed after decimation
20. **Skin:** the scalp under the hair is darkened toward the new hair colour (cap_srgb 148/112/66, ×0.6 tint, ×0.55 core under the cap). Cheek L hue target moved +0.4° toward the neck hue (F1). The face sculpt, eyes, eye texture, brows and neck seam are unchanged from r3 (eye, lash and brow textures md5-identical).
21. **materials.json:**
    - `display_name` "HANNAH BROOKS" added
    - `athlete` stays "LINNET", because check_handoff (:79) and SkiMhHeadCore.ValidateManifest (:335) require it to equal the folder key
    - Hair floats now include `_PonyWeightSrc` 1
22. **Neck ring:** LOD0/1/2 ids are identical after the FBX round trip and unchanged from r3. Tris: 41,244 / 6,594 / 3,234.
23. **No Faceform Wrap** anywhere in this head (see PROVENANCE "Faceform Wrap audit (Dec 10)").

## r4.1 (Thu Dec 10, 2026, ~5:55 PM CST): hair colour hotfix
24. **r4.1: hair colour compensation removed; shader doesn't multiply by atlas.** The r4 note above divided `_BaseColor` by the atlas mean linear luminance (about 0.516). That was wrong: SkiViewAnisoHair.shader:61-63 only scales `_BaseColor` by a strand factor, `clamp(lerp(0.82, 1.12, lum), 0.78, 1.15)`, with a mean of about 0.9309 over the kept atlas texels. So the r4 value (0.5733, 0.3152, 0.1066) rendered about 1.8× too bright. Hair `_BaseColor` is now **(0.3176, 0.1747, 0.0591)** = linear(HANNAH BROOKS lineup colour, sRGB (0.58, 0.44, 0.26)) / 0.9309. Geometry and all textures are unchanged from r4; only `materials.json` and this README changed. The r4 value is kept in `hair_basecolor_r4.r4_sent_linear`.

## r4b (Thu Dec 10, 2026, ~6:30 PM CST): hair re-export
25. **Hair geometry re-exported** (FBX `MH_LINNET_Hair.fbx` and `MH_LINNET_Head.fbx`); textures unchanged. Hair `_BaseColor` stays at the r4.1 value **(0.3176, 0.1747, 0.0591)** (note above; `hair_basecolor_r4` carries r4_sent_linear and shader_strand_mean).
    - crown: outer layer 5.8 mm at the front blending to 6.8 mm toward the crown; card roots one ring closer to the hairline (interior_ring 1); full root width
    - front hairline: higher-frequency edge noise and ~50 fine baby-hair cards (LOD0 only)
    - behind the ear: thinner, more numerous tapered cards (az 100–128); the cap-edge alpha fade now runs behind the ear too (only the ear-top rim stays opaque)
    - Tris 41,575 / 6,713 / 3,169 (budgets 41,590 / 7,996 / 3,260). Neck ring: 32 distinct ids on every LOD after the FBX round trip.

## r4c (Thu Dec 10, 2026, ~9:35 PM CST): hair rework, STAGING (not yet in unity_handoff)
26. **Hair geometry, hair atlas, hair cap textures and the skin BaseColor (1k/2k) are new; the materials.json hair `_BaseColor` is unchanged at the r4.1 value HANNAH BROOKS (0.3176, 0.1747, 0.0591).** Skin MaskMS/Normal, eye, lash, brow and mouth textures are unchanged.
    - crown: the front/top layer is strand-flow cards (jittered roots in the hairline band, tangent to the scalp to the tie, one smooth standoff shell, ~3 mm extra volume over the crown/temples, pointed tips, thin silhouette cards along the top edge); the old row layers start behind the ear
    - atlas: row 5 is a dense strand row (about 0.6 coverage) used only by temple/side cards; strand alpha falls off toward card edges
    - hairline: ~5 mm scalp-tint gradient in the skin BaseColor (1k/2k), baby hairs 3 mm either side of the edge
    - nape/behind the ear: feathered back-layer starts; KESTREL cap-edge alpha fade lengthened (0.4 -> 0.7) and more nape fuzz
    - Tris (head+hair) LOD0/1/2 41,153 / 6,593 / 3,109 (budgets 41,590 / 7,996 / 3,260). Neck ring: 32 distinct ids on every LOD. Review sheet: `_work/review/r4c_candidate/LINNET_r4b_vs_r4c_h5.png`.

## r4d (Thu Dec 10, 2026, ~10:30 PM CST): nape / silhouette polish, STAGING (not yet in unity_handoff; r4c is the promoted build)
- Changes vs r4c: `MH_LINNET_Hair.fbx` and `MH_LINNET_Head.fbx` re-exported; `T_LINNET_Skin_BaseColor_1k/2k.png` changed (nape-only scalp-tint gradient below the nape hair edge, scalp shadow colour lightened so card gaps read as hair shadow rather than black). MaskMS / Normal / all other textures are byte-identical to r4c; `.meta` files and GUIDs are copied unchanged from r4c.
- Hair geometry: finer short nape fuzz (extra low-alpha cards, some combed down over the neck), narrower pointed nape card roots, nape wisps narrowed (LINNET); ponytail inner/shell/tip-wisp radii pulled in (same pony code as KESTREL).
- Tris hair LOD0/1/2 15,018 / 3,382 / 1,698; head+hair 41,453 / 6,593 / 3,109. Neck ring 32 distinct ids on every LOD. Ponytail sway clearance (Sol peak 53.2 mm): 40.6 mm head/neck, 42.8 mm body. `_BaseColor` unchanged (pinned r4.1). Phone-L still goes to the crossfade (LOD1/LOD2 not changed in a way that moves the switch metric).
- Vertex colour `Col` note: the proxy renders ignore `Col`; the nape value/AO darkening I added is only visible in Unity with `_UseVertexColor` 1.

## r4d drop updates (Fri Dec 11, 2026, ~12:15 AM CST): Colin's verified targets for Diego's dev5
- PC Standalone override: the 8 colour-map `.meta` files (Eye, EyeWet, Brows, Lashes, Hair_Atlas, Mouth, Skin_BaseColor 1k/2k) now use `textureFormat: 4` (RGBA32) instead of 74 (RGBA64, which ignored sRGB). Normal and Skin MaskMS `.meta` files unchanged. All existing GUIDs unchanged.
- New `T_LINNET_Hair_MaskMS_256.png` (linear, sRGBTexture 0): R 0, B 255, G 128 +/- per-strand noise (kept in 60..196), A 102 (smoothness 0.40). Hair role binds `_MaskMS` and sets `_SpecIntensity` 0.16.
- Hair `_BaseColor`: LINNET set to Colin's target (0.3667, 0.2017, 0.0682, 1.0).
- `MH_LINNET_Hair.fbx`: back layer-0 card vertex colour B lifted 0.62 -> 0.85 (sRGB-encoded value); R, G and A (pony sway) unchanged; geometry unchanged.
- Nape-atlas work is on hold until Diego's dev5 close rear 3/4 nape capture.
