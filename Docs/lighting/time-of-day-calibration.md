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
