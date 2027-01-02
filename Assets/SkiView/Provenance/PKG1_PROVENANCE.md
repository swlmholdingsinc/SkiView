# Package 1 provenance (phone art quick wins)

Author: Nora Bergstrom, in-house (SWLM Holdings). Branch `nora/phone-art-pkg1`, based on 6bfb5c6.

No Fab, Megascans, Quixel, Unity/UE Starter Content, Epic sample, or UE-only plugin content is included in this package. No AWSA, IWWF, Nautique or Zero-Off text is present in any file this package adds or changes.

| Asset | Change | Author | Tool | Source |
|---|---|---|---|---|
| Assets/SkiView/Materials/BuoyTurn.mat | Base colour and emission set to tournament orange, sRGB (255, 60, 10), stored linear (1, 0.0452, 0.003); emission linear (0.35, 0.0158, 0.0011); GPU instancing variants enabled | Nora Bergstrom, in-house | YAML edit | Existing project material, URP/Lit; buoys are Unity built-in spheres |
| Assets/SkiView/Materials/BuoyGate.mat | Same as BuoyTurn | Nora Bergstrom, in-house | YAML edit | Existing project material, URP/Lit |
| Assets/SkiView/Materials/Rope.mat | Base colour set to near-black charcoal, sRGB (28, 28, 30), stored linear (0.0116, 0.0116, 0.013) | Nora Bergstrom, in-house | YAML edit | Existing project material, URP/Lit |
| Assets/SkiView/Resources/SkiView/RopeUnlit211.mat | Base colour set to the same charcoal, linear (0.0116, 0.0116, 0.013) | Nora Bergstrom, in-house | YAML edit | Existing project material, SkiView/RopeUnlit shader (in-house) |
| Assets/SkiView/Generated/T_Livery_SWLM.png | Fictional registration "WN 272" removed (cleared to transparent at x 1870-2047, y 165-229); "SWLM" kept | Nora Bergstrom, in-house | Python/Pillow edit of the existing hand-made texture | Generated earlier in-house by Tools/gen_livery_lake.py |
| Assets/SkiView/Generated/T_Livery_SWLM.png.meta | Android override ASTC 6x6 at 2048; new iPhone override ASTC 6x6 at 2048; mipmaps on | Nora Bergstrom, in-house | YAML edit | Existing .meta, GUID unchanged |
| Assets/SkiView/Ramp/Textures/T_Ramp_V1_Surface_BaseColor.png | Replaced flat orange-red with a waxed light-grey fibreglass surface, subtle grain, wax streaks and faint scuffs; 2048x2048 | Nora Bergstrom, in-house | Procedural, Python/Pillow/NumPy | Hand-made procedural texture, no external source |
| Assets/SkiView/Ramp/Textures/T_Ramp_V1_Surface_Normal.png | Re-authored at 2048x2048 with faint grain and scuff relief | Nora Bergstrom, in-house | Procedural, Python/Pillow/NumPy | Hand-made procedural texture |
| Assets/SkiView/Ramp/Textures/T_Ramp_V1_Surface_MetallicSmoothness.png | Re-authored at 2048x2048: metallic ~0.02, smoothness ~0.86 for a wet waxed sheen, lower on scuffs | Nora Bergstrom, in-house | Procedural, Python/Pillow/NumPy | Hand-made procedural texture |
| Ramp surface .meta files (BaseColor, Normal, MetallicSmoothness) | Android and iPhone overrides at 2048: colour ASTC 6x6, normal ASTC 5x5, mask ASTC 8x8; mipmaps on | Nora Bergstrom, in-house | YAML edit | Existing .meta files, GUIDs unchanged |

Unchanged on purpose: BuoyGuide (yellow) and BuoyPreGate (green) keep their builder colours. Scripts, prefabs, scenes and FBX files are not changed in this package.

Later packages will add their own provenance notes in this folder.
