# KESTREL — r12 MetaHuman head hand-off (unity_handoff/)
Holly, Sat Dec 5 2026, ~1:20 AM CST (built to LINNET r3 standards). Schema: Sol `r12-mhheads/HOLLY-CHECKLIST.md`. Validator: `python3 /workspace/skiview-qa/sol/huge-update/r12-mhheads/verify/check_handoff.py` -> READY.

## Files
| file | what |
|---|---|
| `MH_KESTREL_Head.fbx` | prefab `MH_KESTREL_Head`: renderers `MH_KESTREL_Head_LOD0/1/2` (26,496 / 3,235 / 1,421 tris incl. brows), 7 slots `MH_KESTREL_{Skin,Eye,Cornea,EyeWet,Lashes,TeethMouth,Brows}`, shape keys Blink_L/R, Squint_L/R, LidFollow_Up/Down (all LODs), 1 UV set |
| `MH_KESTREL_Hair.fbx` | prefab `MH_KESTREL_Hair`: renderers `MH_KESTREL_Hair_LOD0/1/2` (14,869 / 3,075 / 1,623 tris incl. the card ponytail; LOD2 = 367 cap + 1,256 card tris), slots `MH_KESTREL_Hair_Cap`, `MH_KESTREL_Hair_Cards`, one UV set (combined atlas), vertex colour `Col` (see below), 100% `mixamorig:Head` |
| `materials.json` | Sol schema (Skin/Eye/Cornea/EyeWet/Lashes/Brows/Hair/TeethMouth), `body` `SkierV5_F_r5c_211`, `lod_tris` [41,365, 6,310, 3,044], `legacy_ponytail125` false, `_N6Wet` 1, `neck_ring_distinct` [32,32,32], `neck_ring_ids0..2`, per-role `render_state` (documentation) |
| `T_KESTREL_*.png` + `.meta` | Skin BaseColor/Normal/MaskMS at 2k and 1k; Eye 1k; Hair atlas 1k (cards top 7/8, cap strip bottom 1/8); Lashes 1k; Brows 512; EyeWet 256; Mouth 64 |

Totals head+hair: LOD0 41,365 <= 41,590; LOD1 6,310 <= 7,996; LOD2 3,044 <= 3,260.

## Skeleton / ring
- mixamorig only (Face125's 4 non-skinning helpers dropped at export). Head skins to Head/Neck/Spine1/Spine2/L+R Shoulder/L+R Arm/L+R Eye; hair to Head only.
- Neck ring = lowest boundary loop, 32 distinct verts on LOD0/1/2, no branches (verified after an FBX round-trip import). `neck_ring_idsN` are FBX control-point indices.
- Ring weights = player body weights (uvref F r5c v5 body), collar blends back to the Face125 weights over 20 mm. Ring mean: Spine2 .588, Spine1 .219, Neck .157, RShoulder .031, LShoulder .005 (same body as LINNET: `SkierV5_F_r5c_211`).

## Import settings (Unity)
- FBX: Scale Factor 1, Import BlendShapes on, Normals Import, Tangents Import, no animation. Rig: Generic, bind by bone name.
- Normal maps: `textureType: 1`, `sRGBTexture: 0`. MaskMS: linear, RGBA. BaseColor/atlas/alpha cards: sRGB. Phone platform overrides 1k.

## Binding notes
1. Blink driver: repoint to `MH_KESTREL_Head_LOD0`.
2. **ponytail125 OFF.** The ponytail is our own alpha cards inside `MH_KESTREL_Hair_LOD0/1/2` (cards slot), 100% `mixamorig:Head`; LOD1 and LOD2 share the same ponytail subset so it doesn't change at the Phone-L switch.
3. **Hair vertex colour `Col`:** R value (0.78-1.0 along the card), G jitter, B AO; **A = ponytail sway weight**: 0 at the ponytail root to 1 at the tip (length-normalised), 0 on everything else (cap, scalp cards, fringe, nape fuzz, flyaways). Checked after the FBX round-trip (`_work/KESTREL/build/vcolA_check_fbx.json`: A 0..1 on LOD0/1/2, about 5.5% of LOD0 loops > 0). SkiViewAnisoHair (live) does not read vc.a, so A is free for Sol's sway (`_PonyWeightSrc` 1). No UV2 needed.
4. Hair `_BaseColor` is a raw linear vector (0.0031, 0.0023, 0.0015, 1) = KESTREL hair sRGB (0.04, 0.03, 0.02), near-black. Diego: same Athletes.cs:220/:230 caveat as LINNET (renderer names contain "hair"; Sol's glue must run after that loop).
5. **render_state** (per role in `materials.json`, mirrors Colin's SkiMhLook12.cs; documentation only, the applier/Look12 sets keywords): Cornea transparent premultiply, queue 3000; EyeWet transparent SrcAlpha/OneMinusSrcAlpha, ZWrite 0, `_SURFACE_TYPE_TRANSPARENT`, queue 3001; Lashes/Brows `_ALPHATEST_ON`, cutoff .35, LashQueue 2450, cull off on lashes; Hair float `_AlphaClip`, queue 2450, **A2C requested on desktop only** (`_AlphaToMask`; not set in the floats, phones keep clip).
6. **Skin MaskMS R (`_N6Wet` 1, R12DEFAULTS=1 path):** neck/collar R 0.65 (z <= 1.47-1.50 head frame), smoothstep to face R over 1.50-1.57; ring R 0.65 = body ring R. MaskMS A ramps face to neck over ~5 cm. The legacy path (R12DEFAULTS=0) is unchanged (R not read).
7. Phone-L LOD1->LOD2 is a hard cut; offline switch pair see `../review/`. Cap boundary is protected in decimation and the cap strip alpha has strand-tip edges.
8. Eye: authored iris size (no 1.38x alt). `_ScleraColor` (0.82, 0.78, 0.74, 1) as for LINNET.
9. Sol: `SkiMhHeadCore` AthleteKey/HandoffFolder already use `KESTREL` (src, r4c-layer-frozen, r4a, r4bp all checked 1:45 AM CST). My earlier "n" flag was a misread; no mapping needed.

## r4 (Dec 10, 2026)
10. **Hair `_BaseColor`:** the SOFIA LIND lineup colour, sRGB (0.16, 0.10, 0.06), linear (0.0222, 0.0100, 0.0049), divided by the atlas mean linear lum 0.508 (clamped at 1) → **(0.0433, 0.0197, 0.0096)**. r3 was (0.0031, 0.0023, 0.0015), from hair_rgb 0.04/0.03/0.02. See `hair_basecolor_r4` in materials.json. The scalp under the hair is darkened to match (cap_srgb 41/26/15, ×0.6 tint, ×0.55 core).
11. **No alpha-to-coverage.** Card edges use the alpha-test cutoff 0.35 and the atlas RGB dilated into the clipped texels on every mip. The alpha-tested metas have `mipMapsPreserveCoverage: 1` and `alphaTestReferenceValue: 0.35`.
12. **Hair:**
    - K1: softer 3/4 hairline (cap-edge alpha strand tips, front fuzz)
    - K2: the same crown lift and clumps, sideburn and behind-ear cards as LINNET r4
    - K4: ponytail centreline trimmed 30 mm; tips now end 32 mm higher (lowest tip z 1.450 → 1.481 m, median tip 1.464 → 1.498 m); vertex colour A re-normalised (0 at the root, 1 at the tip)
    - LOD2 keeps the edge cards
13. **Skin (K3):** the blotchy mottling on the cheeks, jaw and neck is evened out (`blotch2`). It stays non-recognisable, and the face sculpt, eyes and neck seam are unchanged.
14. **materials.json:**
    - `display_name` "SOFIA LIND" added
    - `athlete` stays "KESTREL" (the folder key, needed by check_handoff and ValidateManifest)
    - Hair floats include `_PonyWeightSrc` 1
    - `mh_face_maps` records that the Creator face maps were 1k, upsampled to 2k (Lanczos, RGB only, no ML) before our grade
15. **Neck ring:** LOD0 ids are identical to r3. LOD1 and LOD2 are the **same 32-id sets as r3, listed in a different order**. The manifest order equals the ring walk of this exported FBX after the round trip, and the validator only requires 32 distinct ids.
16. **Tris:** 41,198 / 6,609 / 3,225. No Faceform Wrap anywhere (see PROVENANCE).

## r4.1 (Thu Dec 10, 2026, ~5:55 PM CST): hair colour hotfix
17. **r4.1: hair colour compensation removed; shader doesn't multiply by atlas.** The r4 note above divided `_BaseColor` by the atlas mean linear luminance (about 0.516). That was wrong: SkiViewAnisoHair.shader:61-63 only scales `_BaseColor` by a strand factor, `clamp(lerp(0.82, 1.12, lum), 0.78, 1.15)`, with a mean of about 0.9288 over the kept atlas texels. So the r4 value (0.0433, 0.0197, 0.0096) rendered about 1.8× too bright. Hair `_BaseColor` is now **(0.0237, 0.0108, 0.0053)** = linear(SOFIA LIND lineup colour, sRGB (0.16, 0.10, 0.06)) / 0.9288. Geometry and all textures are unchanged from r4; only `materials.json` and this README changed. The r4 value is kept in `hair_basecolor_r4.r4_sent_linear`.

## r4b (Thu Dec 10, 2026, ~6:30 PM CST): hair re-export
18. **Hair geometry re-exported** (FBX `MH_KESTREL_Hair.fbx` and `MH_KESTREL_Head.fbx`); textures unchanged except the skin BaseColor scalp-tint edge (softer, tint_blur 16). Hair `_BaseColor` stays at the r4.1 value **(0.0237, 0.0108, 0.0053)** (note above; `hair_basecolor_r4` carries r4_sent_linear and shader_strand_mean).
    - crown: outer layer 5.8 mm at the front blending to 6.8 mm toward the crown; card roots one ring closer to the hairline (interior_ring 1); full root width
    - front hairline: higher-frequency edge noise and ~50 fine baby-hair cards (LOD0 only)
    - behind the ear: thinner, more numerous tapered cards (az 100–128); the cap-edge alpha fade now runs behind the ear too (only the ear-top rim stays opaque)
    - Tris 41,512 / 6,731 / 3,105 (budgets 41,590 / 7,996 / 3,260). Neck ring: 32 distinct ids on every LOD after the FBX round trip.

## r4c (Thu Dec 10, 2026, ~9:35 PM CST): hair rework, STAGING (not yet in unity_handoff)
19. **Hair geometry, hair atlas, hair cap textures and the skin BaseColor (1k/2k) are new; the materials.json hair `_BaseColor` is unchanged at the r4.1 value SOFIA LIND (0.0237, 0.0108, 0.0053).** Skin MaskMS/Normal, eye, lash, brow and mouth textures are unchanged.
    - crown: the front/top layer is strand-flow cards (jittered roots in the hairline band, tangent to the scalp to the tie, one smooth standoff shell, ~3 mm extra volume over the crown/temples, pointed tips, thin silhouette cards along the top edge); the old row layers start behind the ear
    - atlas: row 5 is a dense strand row (about 0.6 coverage) used only by temple/side cards; strand alpha falls off toward card edges
    - hairline: ~5 mm scalp-tint gradient in the skin BaseColor (1k/2k), baby hairs 3 mm either side of the edge
    - nape/behind the ear: feathered back-layer starts; KESTREL cap-edge alpha fade lengthened (0.4 -> 0.7) and more nape fuzz
    - Tris (head+hair) LOD0/1/2 41,010 / 6,551 / 3,015 (budgets 41,590 / 7,996 / 3,260). Neck ring: 32 distinct ids on every LOD. Review sheet: `_work/review/r4c_candidate/KESTREL_r4b_vs_r4c_h5.png`.

## r4d (Thu Dec 10, 2026, ~10:30 PM CST): nape / silhouette polish, STAGING (not yet in unity_handoff; r4c is the promoted build)
- Changes vs r4c: `MH_KESTREL_Hair.fbx` and `MH_KESTREL_Head.fbx` re-exported; `T_KESTREL_Skin_BaseColor_1k/2k.png` changed (nape-only scalp-tint gradient below the nape hair edge, scalp shadow colour lightened so card gaps read as hair shadow rather than black). MaskMS / Normal / all other textures are byte-identical to r4c; `.meta` files and GUIDs are copied unchanged from r4c.
- Hair geometry: finer short nape fuzz (extra low-alpha cards, some combed down over the neck), narrower pointed nape card roots, nape wisps narrowed; two/three silhouette patch cards at the top-left silhouette and top-right crown edge (KESTREL see-through spots); ponytail inner/shell/tip-wisp radii pulled in so no thin cards float off the outer edge.
- Tris hair LOD0/1/2 14,860 / 3,346 / 1,612; head+hair 41,308 / 6,557 / 3,021. Neck ring 32 distinct ids on every LOD. Ponytail sway clearance (Sol peak 53.2 mm): 46.9 mm head/neck, 61.4 mm body. `_BaseColor` unchanged (pinned r4.1). Phone-L still goes to the crossfade (LOD1/LOD2 not changed in a way that moves the switch metric).
- Vertex colour `Col` note: the proxy renders ignore `Col`; the nape value/AO darkening I added is only visible in Unity with `_UseVertexColor` 1.

## r4d drop updates (Fri Dec 11, 2026, ~12:15 AM CST): Colin's verified targets for Diego's dev5
- PC Standalone override: the 8 colour-map `.meta` files (Eye, EyeWet, Brows, Lashes, Hair_Atlas, Mouth, Skin_BaseColor 1k/2k) now use `textureFormat: 4` (RGBA32) instead of 74 (RGBA64, which ignored sRGB). Normal and Skin MaskMS `.meta` files unchanged. All existing GUIDs unchanged.
- New `T_KESTREL_Hair_MaskMS_256.png` (linear, sRGBTexture 0): R 0, B 255, G 128 +/- per-strand noise (kept in 60..196), A 102 (smoothness 0.40). Hair role binds `_MaskMS` and sets `_SpecIntensity` 0.16.
- Hair `_BaseColor`: KESTREL unchanged (0.0237, 0.0108, 0.0053, 1.0).

- Nape-atlas work is on hold until Diego's dev5 close rear 3/4 nape capture.
