# Five times of day: calibration (15 Dec 2026)

Code: `Assets/Scripts/Lighting/` (TimeOfDayProfile, TimeOfDaySystem, CinematicVolumeController, ViewModelLightingRig, HeightFogPass), shaders in `Assets/Resources/Lighting/` (HeightFog, SkyBlend). Data: `Assets/Resources/Lighting/TOD_*.asset`, written by the build from `TimeOfDayProfile.Defaults` when missing. Edit them in the inspector; the build never overwrites an existing asset (`-todreset` does).

## Table

The "EV used" column is the light meter (`log2(E/2.5)`, with E = sun + half the sky) plus compensation, clamped to the profile's range. "Game units" is what the sun and the trilight get after pre-exposure and the gamma conversion; noon's sun is pinned to the owner's 1.5.

| State | Window | Sun X / Y (deg) | Sun lux | Sky lux | Kelvin (hex) | EV brief | EV meter | EV used | Game units sun / sky | Post-exposure (stops) | Fog: density /m, height falloff /m, g, shafts | SSAO radius / intensity / direct | Lift / Gamma / Gain (hue, strength, lift offset) | Contrast / saturation |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| DAWN | 05:30–06:30 | 4.8→6.5 / 82 | 2,200 | 700 | 2400 (#FFB866) | 10.5 | 9.99 | 10.39 | 1.08 / 0.64 | +0.27 | 0.0028, 0.09, 0.72, 1.0 | 0.85 / 1.45 / 0.45 | #13161C / #7E7A75 / #E3C29E, 0.28, +0.02 | 12 / −10 |
| NOON | 12:00–13:30 | 82 / 180 | 105,000 | 18,000 | 5600 (#FFFFFF) | 14.8 | 15.48 | 15.48 | 1.50 / 0.67 | +0.02 | 0.0009, 0.045, 0.55, 0 | 0.85 / 1.45 / 0.45 | #15171A / #7E7D7A / #F2EDE6, 0.25, 0 | 13 / −8 |
| LATE AFTERNOON | 16:30–18:00 | 20 / 245 | 35,000 | 9,000 | 3800 (#FFAE59) | 12.5 | 13.95 | 14.15 | 1.29 / 0.70 | +0.12 | 0.0016, 0.06, 0.65, 0.5 | 0.85 / 1.45 / 0.45 | #16171B / #7E7B76 / #EED4B0, 0.30, +0.01 | 13 / −8 |
| SUNSET | 18:30–19:30 | 2.2 / 272 | 4,200 | 900 | 2000 (#FF5E2B) | 9.8 | 10.86 | 11.36 | 1.08 / 0.54 | +0.25 | 0.0022, 0.07, 0.75, 0.9 | 0.85 / 1.45 / 0.45 | #17141A / #7F7974 / #E8B48A, 0.18, +0.015 | 12 / −6 |
| MIDNIGHT | 23:30–01:30 | 42 / 135 | 0.08 | 0.012 | 4500 (#4E658C) | 4.2 | −4.86 | −3.50 (lens floor) | 0.36 / 0.15 | +1.47 | 0.0018, 0.07, 0.50, 0 | 0.85 / 1.45 / 0.45 | #0F1524 / #75797F / #C9D6EE, 0.12, +0.015 | 7 / −14 |

The scattering column of the brief: Rayleigh 0.0116 /km at every time (sea-level, 550 nm). Mie is 0.042 at dawn (coastal dew), 0.021 at noon, 0.028 in the late afternoon, 0.035 at sunset and 0.025 at night. Extinction multipliers run 1.4 / 1.0 / 1.1 / 1.25 / 1.1. The fallback haze uses them (`RenderSettings` exponential fog, 1/km to 1/m); so does the height fog pass, as its floor density.

## Where the brief's numbers could not be taken as written

1. **The project is in Gamma color space** (`m_ActiveColorSpace: 0`). Lux has no meaning in its lights. The lux values are kept as data and turned into game units in one place (`TimeOfDaySystem.Rendered`): pre-exposed (Lagarde 2014), taken relative to noon's sun, raised to 1/2.2, and pinned so noon's sun is the owner's 1.5. The first pass, without the 1/2.2, drew the sky light at a third of the photographed sky.
2. **The brief's EV and lux disagree.** For each state, the EV that its own lux gives on an incident meter is in the "EV meter" column. Taken as written, the late afternoon is 1.3 stops over, sunset 0.9 over, dawn 0.7 under, and midnight 9 stops under (black). The meter is used; the brief's EV is kept in each asset (`briefEV100`). `-todmanual` uses the brief's EV for comparison.
3. **URP 17.6 has no volumetric fog** (no override, no HDRP fog). The air is an analytic exponential height fog in one full-screen pass. It is integrated exactly along each ray, lit by the sky and by the sun through a Henyey-Greenstein phase, with a 10-step march through the sun's shadow map in the first 60 m for the shafts (16 steps at ULTRA, off at LOW). Over the photographed sky it may only add light, never darken it.
4. **URP has no auto-exposure.** The exposure is physical, but it sits in the lights, pre-exposed, the way HDRP does it internally. The camera follows the meter with the brief's time constants: 0.4 s into the light, 0.8 s into the dark. The indoor eye (`TimeOfDay.Eye`) uses the same constants and never opens past the profile's EV minimum.
5. **URP's ACES has no parameters.** The "black shoulder" is held by the lift offset, which keeps the deepest shade off pure black.
6. **Lift/Gamma/Gain read only a color's chroma.** The brief's lift #13161C, as given, is so dark that its chroma is almost nothing. Each hex is used as the hue of its trackball, scaled by `gradeStrength`.
7. **The SSAO values (0.85 / 1.45 / 0.45) are the brief's.** They are close to what the owner turned down on 11 Dec 2026 (0.9 / 1.75 / 0.45, "soot on the shoulder"). The noon and sunset close-ups of the soldier showed no soot this time. If it comes back, the three numbers are per profile.
8. **The windows leave only 30 minutes between 18:00 (20°) and 18:30 (2.2°).** The sun falls 18° in that half hour, about three times the real rate. It is continuous, but it is the steepest stretch of the day.
9. **APV, GPU Resident Drawer and Forward+ were not switched on.** APV with a moving sun needs one bake per state and scenario blending. The GPU Resident Drawer needs the renderer moved to Forward+ and every BRG variant kept: a render-path change across all quality tiers, with its own test.
10. **Sun direction.** The scene's +Z is south and +X is west (`SceneBuilder`, web coordinates). So the brief's Y is the compass azimuth and X the elevation: `Light.rotation = Euler(X, Y, 0)`. Each photographed sky is turned so its sun stands where the light is. The dawn photograph has no sun in it and is not turned.

## Measurements

Built player, HIGH, vsync off. Each figure is an average over 2 views × 150 frames, with GPU and CPU times from FrameTimingManager.

| Run | Resolution | GPU ms | CPU main ms | Frame ms (fps) | Draw calls | Set-pass | VRAM peak, whole GPU (nvidia-smi) |
|---|---|---|---|---|---|---|---|
| Old presets (`-oldtod`, same build) | 1600×900 | 3.22–3.71 | 3.94–4.96 | 5.35–6.04 (166–187) | 3,935–5,795 | 357–369 | 3,210 MB |
| New system | 1600×900 | 3.29–3.77 | 4.16–4.65 | 5.5–6.2 (161–182) | 3,769–4,719 | 354–366 | 3,237 MB |
| New system | 1920×1200 (the screen's limit; 2560×1440 was clamped) | 4.22–4.80 | 3.99–4.25 | 6.0–6.45 (155–167) | 3,542–4,400 | 342–350 | 3,350 MB |

- **Cost of the new system:** +0.06 to +0.4 ms GPU, most at the late afternoon and sunset, where the shafts run. CPU is within noise.
- **1440p:** not measured on this screen. Scaled from 1920×1200 by pixel count (×1.6), the GPU time would be about 7.5 ms, so above 90 fps. This is an estimate.
- **Unity's own counters:** "Gfx Used Memory" and "Batches Count" read 0 in a release player, so VRAM is nvidia-smi's figure for the whole card, desktop included.
- **Continuity:** the day sweep runs the clock round once in 60 s (0.4 game minutes a frame). There were 0 one-frame jumps in sun direction, strength, exposure, color or fog (`-timeshots`, "day sweep" line). The fastest change is 1.6° of sun per game minute at 18:15 (point 8 above).
