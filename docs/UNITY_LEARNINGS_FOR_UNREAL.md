# Ski View Unity learnings for the Unreal version

Source tree: live r12 backup (`r12-live-backup`, builds 211/213), Unity 6000.3.26f1, package `com.swlm.cutline`.
This note lists behaviour the Unity game already tunes tightly. Copy the values, not the layered pose correctives.

The shipped menu has **10 lakes**, not 13: `skiview`, `cedarbend`, `saltwhite`, `villaserena`, `tallpine`, `heronmarsh`, `harrowpond`, `gulfwind`, `saguaro`, `marrowind`. See `Assets/SkiView/Scripts/SkiViewLakeChoice.cs` and `Assets/SkiView/Scripts/UI/SkiViewUI.P19.cs`.

## Course geometry

`Assets/SkiView/Scripts/SkierSim.cs`

| Constant | Value |
|---|---|
| `BUOY_OFFSET` | 11.5 m |
| `BUOY_SPACING` | 41 m |
| `FIRST_BUOY` | 27 m |
| `COURSE_LENGTH` | 259 m |
| `PYLON_Y` | 1.285 m |
| `HANDLE_Y` | 0.92 m |
| `ARM_REACH` | 0.9 m |
| Rope lengths | 18.25, 16.00, 14.25, 13.00, 12.00, 11.25, 10.75, 10.25, 9.75 m |
| Rope labels | 15, 22, 28, 32, 35, 38, 39.5, 41, 43 OFF |

Boat guides and gates are documented in `Docs/N1-PROGRESS.md`: boat guides ±1.15 m, gates ±1.25 m, pre-gates 55 m outside each gate. Pass speed in the slice is 34 mph, held from 50 m before the entry pre-gates to the exit pre-gates.

## Physics and scoring

`SkierSim` is a C# port of the cutline pendulum. Useful defaults:

- `leanPower = 23`, `maxOmega = 2.45`, `gateHalf = 2.5`, `buoySlack = 1.9`
- Athlete stats: `cut = 1.06`, `hold = 1.06`, `edge = 1.08`, `reach = 1.04`
- Per-rope physics multiplier `ROPE_PHYS_MUL`: 1.00, 1.07, 1.04, 0.94, 0.98, 0.94, 0.92, 0.90, 0.88
- Gate extra metres: 0.22, 0.20, 0.12, 0.08, 0.04, then 0 from 38 OFF
- Buoy grace metres: 0.22, 0.18, 0.12, 0.08, 0.04, then 0 from 38 OFF
- Short-line restoring pull `RW_RESTORE = 15` from 35 OFF, with `RW_THETA0` 1.62 down to 1.30–1.42

A missed entry gate scores zero. Rope shortens only after a completed pass. These rules are the feel players already have.

## Control feel

- Touch: hold the left or right half of the screen. Keyboard: arrows or A/D.
- Wave 2 carve curve and an 80 ms touch buffer are on by default (`SkiFeatureFlags`).
- Autopilot exists for soak tests. Headless sim historically cleared 6 of 6 passes from 15 OFF through 38 OFF.

## Camera

`Assets/SkiView/Scripts/SkiViewGame.cs` and `SkiViewGame.Cams.cs`

- High chase in a pass: 9.5 m back, 3.6 m up, look 38% of the way from skier to boat, plus 1.2 m.
- Turn / non-pass chase: 14 m back, 7.5 m up.
- Close chase: about 5 m back, shoulder height, 62° FOV, aimed on the boat/course axis so screen left/right still matches the next buoy.
- Post-pass camera stays at eye level, `PostCamY = 2.1` m, clamped between 1.6 and 2.5 m, and slides back toward open water if the lens hits terrain.
- Jump approach camera stays on the open-water side of the ramp.

## Skier pose targets already measured from footage

`Assets/SkiView/Scripts/SkierPoses.cs` and `SkierRig.cs`

- Pull pose (Nate n05): lean 33°, hip 162°, knee 137°.
- Wake lean target: 34° (footage band 30–35°). Visual ski roll through the wakes is floored at 34°.
- Mid-pull ski roll floor: 50°. Pre-ball roll floor: 60° over the last 0.7 s.
- Apex body lean window: 59–69°, target 64°, centred about 0.33 s after the ball.
- Reach lean at short line: 67°.
- One-handed reach: the boat-side arm stays straight (`reachStraightLen = 1.06`). The free hand comes back by 0.28 s after the buoy.
- Rear boot yaw is 3° toes-out, not pigeon-toed (`SkiViewRiderKit.REAR_YAW`).
- Chest-deep sit / fall: root sink 1.02 m on the drop and deep-water start, 1.05 m on a fall, with the head kept at least 0.18 m above the water.

## Lakes and lighting

Each lake has its own scene, water material, and mood in `SkiViewWeather.Moods`. Cedar Bend is the foggy early-morning lake (`MorningFogLook211`): sun elevation 11°, fog density 0.002, cool fog colour `(0.80, 0.81, 0.85)`.

Water shader `Assets/SkiView/Shaders/SkiViewWater.shader` uses scene depth, a shallow/deep colour lerp, planar reflection, and a capped sun glitter. Phone presets scale reflection resolution, far-tree density, spray rate, and render scale (`SkiViewQuality`: Low 0.85, Med 0.92, High 1.0).

## What Unreal should not copy

The Unity skier pose is a long stack of per-build correctives (`SkierRig.cs`, Motion6e, PoseFix 211). The measured targets above are the useful part. The corrective stack is not a clean reference implementation.

## Store numbers

Last known public marketing version in the task brief was 2.0.5. iOS builds 214 and 215 were already uploaded (215 on 2026-12-15). This Unity pass sets marketing version 2.0.6 and build/versionCode 216 so the next store build stays monotonic. Confirm against App Store Connect and Play Console before submitting.
