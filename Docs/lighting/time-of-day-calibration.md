# Five times of day: calibration (15 Dec 2026)

Code: `Assets/Scripts/Lighting/` (TimeOfDayProfile, TimeOfDaySystem, CinematicVolumeController, ViewModelLightingRig, HeightFogPass), shaders in `Assets/Resources/Lighting/` (HeightFog, SkyBlend). Data: `Assets/Resources/Lighting/TOD_*.asset`, written by the build from `TimeOfDayProfile.Defaults` when missing. Edit them in the inspector; the build never overwrites an existing asset (`-todreset` does).

## Table

Third brief (15 Dec 2026, "production-ready cinematic lighting"), as the built player reports it (`-timeshots`, "matrix tod" lines). The "EV used" column is the light meter (`log2(E/2.5)`, with E = sun + half the sky) plus compensation, clamped to the profile's range. "Game units" is what the sun and the trilight get after pre-exposure and the gamma conversion; noon's sun is pinned to the owner's 1.5. The sun's hex is the brief's (a linear chromaticity) and the "drawn" hex what the Gamma-space light gets (x^(1/2.2)).

| State | Window | Sun X / Y (deg) | Sun lux | Sky lux | Kelvin, brief hex → drawn | EV brief | EV meter | EV used | Game units sun / sky | Post-exposure (stops) | Fog: density /m, falloff /m, g, shafts, heat | SSAO radius / intensity / direct | Shadows tint #131720 (strength) | Dew / gun wetness | Bloom / threshold / lens dirt |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| DAWN | 05:30–06:30 | 4.8→6.2 / 82.5 | 2,400 | 900 | 2800, #FFC88A → #FFE4C1 | 10.6 | 10.15 | 10.75 | 1.00 / 0.64 | +0.27 | 0.0018, 0.09, 0.76, 1.0, 0 | 0.75 / 1.35 / 0.42 | 0.18 | 0.55 / +0.35 | 0.15 / 0.95 / 0.7 |
| NOON | 12:00–13:30 | 83.5 / 180 | 105,000 | 18,000 | 5600, #FFFFFF → #FFFFFF | 14.8 | 15.48 | 15.48 | 1.50 / 0.67 | +0.02 | 0.0009, 0.045, 0.72, 0, 1.0 | 0.75 / 1.35 / 0.42 | 0.15 | 0 / 0 | 0.15 / 0.95 / 0.5 |
| LATE AFTERNOON | 16:30–18:00 | 20 / 245 | 34,000 | 9,000 | 3700, #FFAF5E → #FFD7A2 | 12.6 | 13.91 | 14.31 | 1.21 / 0.66 | +0.12 | 0.0016, 0.06, 0.74, 0.5, 0.35 | 0.75 / 1.35 / 0.42 | 0.15 | 0 / 0 | 0.15 / 0.95 / 0.5 |
| SUNSET | 18:30–19:30 | 2.2 / 275 | 3,800 | 900 | 2150, #FF6A33 → #FFAB7B | 9.6 | 10.73 | 10.93 | 1.19 / 0.62 | +0.25 | 0.0022, 0.07, 0.78, 0.9, 0 | 0.75 / 1.35 / 0.42 | 0.13 | 0.15 / +0.10 | 0.15 / 0.95 / 0.7 |
| MIDNIGHT | 23:30–01:30 | 45 / 145 | 0.12 | 0.012 | 4800, #4B628A → #C1DAFF | 4.2 | −4.31 | −3.50 (lens floor) | 0.43 / 0.15 | +1.47 | 0.0018, 0.07, 0.72, 0, 0 | 0.75 / 1.35 / 0.42 | 0.08 | 0.40 / +0.35 | 0.15 / 0.95 / 0.5 |

Shared by all five: lift #121620 (+0.015), gamma #787775, gain #E5D5C0; shadow bias 0.70 / normal 0.45, near plane 0.2; sky zenith and horizon from the brief (dawn #162338 / #EAD1B2, midnight #080D15); adaptation 0.4 s into the light, 0.8 s into the dark; the physical lens f/2.8, 35 mm (kept as data, see 13). The detail normals on the city are scaled by the sun's height (×0.85 at noon to ×1.33 at sunset).

The scattering column of the brief: Rayleigh 0.0116 /km at every time (sea-level, 550 nm). Mie is 0.042 at dawn (coastal dew), 0.021 at noon, 0.028 in the late afternoon, 0.035 at sunset and 0.025 at night. Extinction multipliers run 1.4 / 1.0 / 1.1 / 1.25 / 1.1. The fallback haze uses them (`RenderSettings` exponential fog, 1/km to 1/m); so does the height fog pass, as its floor density.

## The real coast of Libya, and the clean sky (16 Dec 2026)

This replaces the sky, exposure and light-key values of the table above by day. The project is in Linear colour space now (note 1 below is history).

**The sun** (solar position for Benghazi, 32.12 N 20.07 E, UTC+2; elevation / azimuth). The game's noon is the sun of about 28 April:

| | Game | 28 April, computed |
|---|---|---|
| Noon | 72 / 180 | 72 / 186 (12:45) |
| 16:30 | 28.6 / 245 | 34 / 265 |
| Low sun, evening | 2.2 / 275 | 3 / 285 (19:00) |
| Sunrise | dawn window 05:30-06:30 | about 06:00, azimuth 73 |

**The sky** (screen hex, top of the frame down to the horizon). Photographs on Wikimedia Commons; phone and camera processing differs, so they set the direction, not exact values:

| Time | Real photographs | Game now |
|---|---|---|
| Clear day | Sidi Khrebish lighthouse 5171BE, 8097C7; Benghazi waterfront 698CB8, A5B0AB; Tobruk haze 909CC0, ADB0BC | noon 5B7DA2, ACB7BA |
| Late afternoon | Benghazi waterfront (low light) 698CB8, 95AFC2, A5B0AB | 647AA0, 9EA2AE, B8B5B2 |
| Sunset | coast 415F83, 6F8599, 999B8C, C19F79; Benghazi toward the sun B1B2AE, C2A183, CE9F73 | 4C5E83, 6F758D, 968F94, B4A797 |
| Night | Benghazi lake 0E121C, 21252A, with the lit city's glow | the photographed night sky; a dark city |
| Dawn | none found; set by the sunset's rule, paler and hazier | - |

Grey card, sun face over shade face, in stops: dawn 1.70, noon 1.84, afternoon 2.29, sunset 1.70, night 5.12.

**The frozen probe.** The scene's one reflection probe was rendered once, at the session's first hour, and lit every shaded surface by it for the whole session. It is off; `TimeOfDaySystem.DrawEnv` draws the sky's own reflection cube as the clock moves. `-oldenv` restores the old way, `-lightparts` (with `-todshots`) takes each light away in turn at night.

## Where the brief's numbers could not be taken as written

1. **The project is in Gamma color space** (`m_ActiveColorSpace: 0`). Lux has no meaning in its lights. The lux values are kept as data and turned into game units in one place (`TimeOfDaySystem.Rendered`): pre-exposed (Lagarde 2014), taken relative to noon's sun, raised to 1/2.2, and pinned so noon's sun is the owner's 1.5. The first pass, without the 1/2.2, drew the sky light at a third of the photographed sky.
2. **The brief's EV and lux disagree.** For each state, the EV that its own lux gives on an incident meter is in the "EV meter" column. Taken as written, the late afternoon is 1.3 stops over, sunset 0.9 over, dawn 0.7 under, and midnight 9 stops under (black). The meter is used; the brief's EV is kept in each asset (`briefEV100`). `-todmanual` uses the brief's EV for comparison.
3. **URP 17.6 has no volumetric fog** (no override, no HDRP fog). The air is an analytic exponential height fog in one full-screen pass. It is integrated exactly along each ray, lit by the sky and by the sun through a Henyey-Greenstein phase, with a 10-step march through the sun's shadow map in the first 60 m for the shafts (16 steps at ULTRA, off at LOW). Over the photographed sky it may only add light, never darken it.
4. **URP has no auto-exposure.** The exposure is physical, but it sits in the lights, pre-exposed, the way HDRP does it internally. The camera follows the meter with the brief's time constants: 0.4 s into the light, 0.8 s into the dark. The indoor eye (`TimeOfDay.Eye`) uses the same constants and never opens past the profile's EV minimum.
5. **URP's ACES has no parameters.** The "black shoulder" is held by the lift offset, which keeps the deepest shade off pure black.
6. **Lift/Gamma/Gain read only a color's chroma.** The brief's lift #13161C, as given, is so dark that its chroma is almost nothing. Each hex is used as the hue of its trackball, scaled by `gradeStrength`.
7. **The SSAO values (0.75 / 1.35 / 0.42) are the third brief's.** They are close to what the owner turned down on 11 Dec 2026 (0.9 / 1.75 / 0.45, "soot on the shoulder"); the owner's own LookStandard is 0.22 / 0.90 / 0.07. If the soot comes back, the three numbers are per profile.
8. **The windows leave only 30 minutes between 18:00 (20°) and 18:30 (2.2°).** The sun falls 18° in that half hour, about three times the real rate. It is continuous, but it is the steepest stretch of the day.
9. **APV, GPU Resident Drawer and Forward+ were not switched on.** APV with a moving sun needs one bake per state and scenario blending. The GPU Resident Drawer needs the renderer moved to Forward+ and every BRG variant kept: a render-path change across all quality tiers, with its own test.
11. **No ACES 1.3 and no contact shadows in URP 17.6.** URP's ACES tonemapper is the only ACES there is; the shadows' navy-charcoal #131720 is a Shadows/Midtones/Highlights tint on the shadows, per profile. SSAO stands in for contact shadows.
12. **Depth of field stays off.** The first-person gun is drawn by its own overlay camera: a Bokeh pass on the world camera blurs the world behind a sharp gun only if the gun is not in its depth, and the overlay is. `depthOfField` in a profile turns it on (f/2.8, 15 m).
13. **The focal length does not set the field of view.** The game's FOV is the player's setting (and the sights'); 35 mm is kept in the profile as data.
14. **MaterialPropertyBlock on the gun only.** A block takes a renderer out of the SRP Batcher, so the wetness and the bare-metal clamp (`TacticalWeaponPBRController`) touch the first-person gun's slots only (147 slots, 43-119 blocks); the city's wet ground is its materials' own smoothness, set and restored by `EnvironmentDetailNormalMapper`. No material is made at run time by either.
15. **Heat shimmer** is a UV wobble in the height fog's pass, past 60 m, near the horizon, never on the sky: 1.0 at noon, 0.35 in the late afternoon.
10. **Sun direction.** The scene's +Z is south and +X is west (`SceneBuilder`, web coordinates). So the brief's Y is the compass azimuth and X the elevation: `Light.rotation = Euler(X, Y, 0)`. Each photographed sky is turned so its sun stands where the light is. The dawn photograph has no sun in it and is not turned.

## Measurements

Built player, HIGH, vsync off. Each figure is an average over 2 views × 150 frames, with GPU and CPU times from FrameTimingManager.

| Run | Resolution | GPU ms | CPU main ms | Frame ms (fps) | Draw calls | Set-pass | VRAM peak, whole GPU (nvidia-smi) |
|---|---|---|---|---|---|---|---|
| Old presets (`-oldtod`, same build) | 1600×900 | 3.22–3.71 | 3.94–4.96 | 5.35–6.04 (166–187) | 3,935–5,795 | 357–369 | 3,210 MB |
| New system | 1600×900 | 3.29–3.77 | 4.16–4.65 | 5.5–6.2 (161–182) | 3,769–4,719 | 354–366 | 3,237 MB |
| New system | 1920×1200 (the screen's limit; 2560×1440 was clamped) | 4.22–4.80 | 3.99–4.25 | 6.0–6.45 (155–167) | 3,542–4,400 | 342–350 | 3,350 MB |
| Third brief + 4K weapon sheets | 1920×1200 | 3.99–4.68 | 4.04–4.71 | 4.4–4.9 (205–230) | 3,667–4,407 | 350–360 | 2,954 MB |
| Old presets (`-oldtod`), the build an hour before (same lighting code) | 1920×1200 | 3.89–4.39 | 4.04–4.78 | — | 3,678–5,315 | 355–368 | — |

- **Cost of the new system:** +0.06 to +0.4 ms GPU, most at the late afternoon and sunset, where the shafts run. CPU is within noise. With the third brief (heat shimmer, lens dirt, shadows tint, the second normal layer on the city and the guns, the guns' 4K sheets): +0.1 to +0.4 ms over the old presets, all five states under 5 ms GPU at 1920×1200. A run while another program used the GPU read 16-17 ms at sunset and midnight; on the free machine those were 4.3 and 4.0.
- **1440p:** not measured on this screen. Scaled from 1920×1200 by pixel count (×1.6), the GPU time would be about 7.5 ms, so above 90 fps. This is an estimate.
- **Unity's own counters:** "Gfx Used Memory" and "Batches Count" read 0 in a release player, so VRAM is nvidia-smi's figure for the whole card, desktop included.
- **Continuity:** the day sweep runs the clock round once in 60 s (0.4 game minutes a frame). There were 0 one-frame jumps in sun direction, strength, exposure, color or fog (`-timeshots`, "day sweep" line). The fastest change is 1.6° of sun per game minute at 18:15 (point 8 above).

## Fourth brief: the four times against the photographs (15 Dec 2026)

`TimeOfDayProfile.FourTimesBrief` sets these values on top of `Defaults`. `-todreset` writes them to `TOD_*.asset`. Midnight is unchanged.

| Time | Clock | Sun elevation | Kelvin → sun hex (from the kelvin) | Sky lux | Fog σ at base, /m → half-contrast (ln2/σ) | Contrast / saturation | Split shadows / highlights | Bloom |
|---|---|---|---|---|---|---|---|---|
| Dawn | 06:15 | 5.9° from the east (land) | 3300 | 1,450 | 0.0012 → 580 m (brief 450–700) | 8 / −10 | cold (0.45,0.49,0.58) / rose (0.55,0.5,0.5) | 0.25 @ 1.2 |
| Noon | 12:30 | 72° (Benghazi 32.1°N: 81.3° at most; the old 83.5° was impossible) | 5900 | 40,000 | 0.00048 → 1,440 m (1.2–1.8 km) | 11 / 0 | neutral | 0.25 @ 1.2 |
| Late afternoon | 16:30 | 29°, from the south-west | 4500 | 20,000 | 0.00058 → 1,195 m (1.0–1.5 km) | 12 / +5 | (0.48,0.5,0.54) / amber (0.56,0.51,0.44) | 0.25 @ 1.2 |
| Sunset | 18:45 | 3.4°, from the west (the sea) | 2900 | 1,700 | 0.00085 → 815 m (700–1000 m) | 13 / +8 | teal (0.44,0.52,0.54) / amber (0.57,0.51,0.43) | 0.25 @ 1.2 |

Other changes:
- Dawn: ground mist 0.25 and photo exposure 0.7. The mist at 1 and the photo at 0.8 left the sea side milky white. The fog is now rose-grey #B9B5C6 and the horizon #D8BBB2.
- Sunset: the photograph is graded 0.4 toward a horizon of #E39A72. At 0.1 it read white toward the sun.

The shade is filled by the sky's lux and the bounce, never by lifting the blacks.

### Sun / shade, measured

`-todshots` puts a 50 % grey matte cube in the frame, its top below the eye and one side square to the sun's azimuth. It picks the faces by their normals and reads them off the finished frame, after the tone curve. The stops are log2 of linear luma.

| Time | First pass (the brief's values, before the fill was tuned) | Final | Brief |
|---|---|---|---|
| Dawn, wall in the sun vs wall out of it | 1.04 (1,500 lux), 1.54 (1,300) | 1.23 | 1.0–1.5 |
| Noon, sunlit ground vs wall in shade | 5.05 (shade #192C42, navy) | 2.21 | 2.0–2.5 |
| Late afternoon, wall in the sun vs shade | 2.55 | 1.89 | ~2.0 |
| Sunset, wall in the sun vs shade | 1.00 | 1.52 | 1.5–2.0 |
| Midnight | 4.2 | 4.2 (unchanged) | — |

### The frames (Tools/lighting_metrics.py)

The shots are 4 times × 3 views (toward the sun, away from it, the corniche to the lighthouse) at 2560×1440 and 3840×2160, taken with `ScreenCapture` superSize 2 and 3 from a 1280×720 window. The monitor's limit is 1920×1200.

- **Clipped** (any channel ≥ 254, sun disc excluded): 0.00–0.01 % in every frame (limit 0.5 %).
- **Crushed** (luma ≤ 3): 0.00–0.01 % (limit 1 %).
- 4K and 2K measure the same, within 0.02 stop.
- **The photographs.** The two reference photographs (AK-74 low sun; PKM noon/afternoon/sunset) are not on disk. `--ref` (CIE76 ΔE of sky, lit and shaded stone) is ready but has not been run against them.

### Quality tiers (GraphicsQuality)

| Tier | Shadows | Soft shadows | Render scale / upscaler | Frame at 1280×720, RTX 5060 Laptop, vsync off |
|---|---|---|---|---|
| LOW (HD) | 1024, 2 cascades, 80 m | low | 0.75 FSR | 3.19 ms |
| MEDIUM (FHD) | 2048, 4, 120 m | medium | 1.0 | 3.86 ms |
| HIGH (2K) | 4096, 4, 150 m | high | 1.0 | 4.03 ms |
| ULTRA (4K) | 4096, 4, 200 m | high | 0.75 STP (native possible: scale 1.0) | 3.87 ms |

Every camera has dithering on (8-bit banding in the sky). Chromatic aberration is 0, vignette 0.18 and grain 0.06.

**The effects at priority 40 are zeroed, not switched off.** Switching them off let `PostFX.asset` show through underneath: CA 0.09, grain 0.2, vignette 0.26, bloom 0.34 @ 0.95.

**The fps are for a 1280×720 window.** This screen cannot show a native 2K or 4K output.

## The dawn every stage begins at (16 Dec 2026, owner)

"Make dawn the default for starting any stage, then sunrise, then the rest, and keep it changeable during the game."

- A sixth time, FAJR (`TOD_FAJR.asset`, clock 05:30, window 05:21–05:39), between the night (to 05:00) and the sunrise (from 06:00). The sun is under the horizon (it rises 05:57): a broad weak glow over the land to the east and the whole blue sky; no sun disc (`SunDisc`); the street lamps half lit (`TimeOfDay.NightShare`).
- It is index 5 (`TimeOfDay.Fajr`), so 0–4 stay what scripts and probes know. The day's own order for the menu and the T key is `TimeOfDay.Order`: dawn, sunrise, noon, afternoon, sunset, the night before dawn. Index 0 is now named Sunrise on the screen; `-time dawn` still means index 0 for the probes, `-time fajr` the new one.
- `HeroRoster.StartTimeOfDay` and a new checkpoint begin at FAJR; a checkpoint saved before keeps its own hour. The clock runs in real time, so a stage played past half an hour sees the sun rise.
- Keys for FAJR, set by looking at ten city streets and the Corniche (`Benghazi.exe -citynight`): sun 0.5, sky 1.0, side light 0.62. With the side light at 1 every wall stood white over black paving. GPU at dawn in the ten streets: mean 5.3 ms, worst 6.35 ms (1920x1200, HIGH); night 4.9 / 5.9.
- The street lamps are six times their first strength (`-lampgain 6` is the default): at 1 their pools were lost beside the moon.
