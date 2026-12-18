# KAVS Water

## Water types

### Open ocean
The ocean is one continuous ShoreLine Generated + Ocean Mode surface whose mean height is `TerrainPalette.waterLevel`.
Its clipmap follows the camera and reaches the horizon. ShoreLine samples the camera depth texture per pixel: when terrain is above the sea surface, the water is depth-faded/occluded; the global ocean mesh is not a water-volume mesh pushed through the island.

The KAVS ocean does not use a sum of directional Gerstner/sine waves. Its surface is displaced by a time-evolving, domain-warped 3D value-noise field. Four seeded layers have characteristic feature sizes around 18 / 9 / 4.5 / 2.25 m and decreasing vertical amplitudes. The seed changes each layer's domain offset and phase, so the water pattern is repeatable for the same world seed but does not form parallel wave trains. The shader derives its geometric normal from the noise gradient.

The CPU mirror in `KAVSNoiseWaves` supplies the same height and slope to ShoreLine surface queries and buoyancy. The legacy Gerstner path remains available to other ShoreLine materials; only the KAVS open-ocean material enables the noise mode.

### Calm inland water
`KAVSCalmWaterBody` is separate from the ocean. Add it to a GameObject with a shoreline-shaped MeshFilter mesh and MeshRenderer, assign/keep the still-water material, and set the GameObject Y to that lake/pond's surface height. Its mesh bounds define the water body's footprint. It does not use Ocean Mode, does not follow the camera, and has no Gerstner waves.

The world generator currently generates the open sea only; it does not invent lakes or ponds. This component is the supported path for authored calm water bodies at independent elevations.

## Underwater camera

One `KAVSUnderwaterController` is installed on the player camera. It resolves the nearest active `WaterSurface` every frame, uses that surface's CPU wave query, and blends:
- exponential-squared underwater fog with depth-dependent density;
- deep-water camera background, color grading, subtle chromatic aberration and lens distortion;
- one world-projected caustic pattern on visible opaque geometry below the selected water level;
- a drifting field of suspended particles with a low-frequency Particle System Noise module.

The underwater caustic pass uses one caustic image warped by a separate low-frequency flow-noise texture. It reconstructs the visible world position from camera depth, estimates a screen-space surface normal from depth derivatives, and attenuates light on vertical surfaces. The water material skips its own caustic contribution when viewed from below, avoiding a second overlapping grid. The overlay is active only while submerged and uses a camera-visible layer.

## Foam motion

Shore/intersection and open-water foam share one animated noise field. Two low-frequency samples warp its UV domain before the final foam lookup. The same field breaks the phase and continuity of the shore bands, so those bands are not fixed texture marks or perfect concentric rings. Open-ocean foam density is deliberately kept sparse.

## Floating objects

Attach a non-kinematic Rigidbody, a solid Collider and `KAVS/Water/Плавучесть Rigidbody`.

`bodyDensity` controls whether the object floats or sinks (wood roughly 450–750 kg/m³; water 1000 kg/m³; dense stone above 2200 kg/m³). Four points are generated from collider bounds by default; custom local probes can be supplied for long hulls. Buoyancy queries the nearest active ShoreLine surface, so it also works in calm inland bodies.

## Current boundaries

- KAVS ocean rendering and buoyancy share the same seeded noise field and time source. Other ShoreLine water materials retain the Gerstner fallback.
- The underwater effect is a lightweight depth-based rendering layer, not a ray-marched volumetric fluid simulation.
- Splash particles on impact, boat wakes and player swimming are not implemented yet.
- Underwater plants, fish and an authored network of generated lakes/ponds are not implemented yet.
- The legacy `LowPoly/Water` shader and its SeaQuad are removed.
- Unity compilation, scene rendering and in-game physics still require verification in the Unity Editor.
