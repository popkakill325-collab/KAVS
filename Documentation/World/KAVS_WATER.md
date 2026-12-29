# KAVS Water

## Water types

### Open ocean

The ocean is one continuous ShoreLine Generated + Ocean Mode surface whose mean height is `TerrainPalette.waterLevel`.
Its clipmap follows the camera and reaches the horizon. On desktop, KAVS selects Medium for streaming radii up to 3 chunks, LongCompact through 6 chunks (same wave spacing through 432 m), and the original Long layout for larger radii. KAVS uses the PC water layout only. ShoreLine samples the camera depth texture per pixel: when terrain is above the sea surface, the water is depth-faded/occluded; the global ocean mesh is not a water-volume mesh pushed through the island.

The KAVS ocean does not use a sum of directional Gerstner/sine waves. Its surface is displaced by a time-evolving, domain-warped 3D value-noise field. Four seeded layers have characteristic feature sizes around 18 / 9 / 4.5 / 2.25 m and decreasing vertical amplitudes. The seed changes each layer's domain offset and phase, so the water pattern is repeatable for the same world seed but does not form parallel wave trains. The shader derives its geometric normal from the noise gradient.

The CPU mirror in `KAVSNoiseWaves` supplies the same height and slope to ShoreLine surface queries and buoyancy. The legacy Gerstner path remains available to other ShoreLine materials; only the KAVS open-ocean material enables the noise mode.

### Calm inland water

`KAVSCalmWaterBody` is separate from the ocean. Add it to a GameObject with a shoreline-shaped MeshFilter mesh and MeshRenderer, assign/keep the still-water material, and set the GameObject Y to that lake/pond's surface height. Its mesh bounds define the water body's footprint. It does not use Ocean Mode, does not follow the camera, and has no Gerstner waves.

The world generator currently generates the open sea only; it does not invent lakes or ponds. This component is the supported path for authored calm water bodies at independent elevations.

## Alive water

The base ocean surface is gentle: its real slopes are about 2.5 degrees RMS, so light sees almost no wave shape. The "alive" layer keeps the physical surface almost as it was and adds motion and shading on top. All of it is controlled by material properties on the KAVS ocean materials; every default is 0 / off, so other ShoreLine materials render as before.

Surface (CPU mirror in `KAVSNoiseWaves` + `KAVSWaveStyle`, GPU in `HAW_Waves.hlsl`, so buoyancy follows it):
- `_KavsWind` (X, Z): wind heading. `InfiniteTerrain` sets it per world seed, after all the draws that build the layers, so existing seeds keep their layers.
- `_KavsDrift`: each layer travels downwind at this share of its deep-water speed (`1.77 * sqrt(feature size)` m/s), each at its own fixed heading (0, 0.5, -0.65, 1.1 rad off the wind). Large swells outrun small chop, which is what reads as a moving sea. The in-place evolution stays on top.
- `_KavsGust`: the low-frequency warp noise also scales the wave height (1 +- gust), giving slow rougher and calmer patches. Bounds use `MaxHeightScale = 1 + gust`.

Shading only (`HAW_Alive.hlsl`, `HAW_WaterForward.hlsl`), enabled by `_AliveEnabled`:
- `_KavsNormalBoost`: multiplies the vertex-normal slope (geometry and physics untouched).
- `_RippleDrift`: the detail normal map travels with the wind instead of barely scrolling.
- Body color follows swell height: crests lean toward Shallow Color, troughs toward Deep Color.
- `_SubsurfaceColor` (A = strength): light through crests, strongest looking toward the sun.
- `_GlitterStrength`, `_GlitterScale`: twinkling facets on the sun's glint path, faded out between 25 and 90 m. Disabled on the current water material.
- Steep, gust-roughened slopes add to the surface-foam crest term (needs Surface Foam on).

### Choppy crests (`_KavsChop`)

Points of the surface are also moved sideways along the wave slope (per layer: `chop * amplitude * noise gradient`), so crests pinch together and troughs widen, like a Gerstner wave but on the noise field. The mapping's Jacobian (computed from the noise Hessian) says where points bunch up: that drives whitecap foam (`pinch` in the water shader) and gives the normal of the displaced surface. Jacobian below `0.15` is clamped for the normal so a fold can't blow it up. Measured with the shipped layers: chop 1.0 never folds, 1.4 folds on 0.01% of the surface, 2.0 on 0.3%, 3.0 on 3%; the PC runtime uses 1.2.

The CPU query finds the grid point that lands on the asked position (two fixed-point steps), so buoyancy sees the displaced surface: height error averages about 1 mm and is a few cm at worst, against ~3 cm average and ~20 cm worst without the inversion. The noise fade is only C1, so the Hessian jumps at noise cell edges: the pinch foam is interpolated between vertices, which hides it; watch for faint cell-aligned lines in the foam if you push chop high.

### Splashes, wakes and ripples

`KAVSWaterFx` (a `WaterEffectSource`, created on demand) draws stamps into the Surface Effects buffer with `KAVS/Water/Stamp`: an expanding ring wave (height and normal tilt) plus foam. It registers with ShoreLine only while a stamp is alive, so a calm scene pays nothing.

`KAVSWaterInteractor` turns a moving transform into stamps: a splash when it enters the water, a wake link every `wakeSpacing` metres while moving through it, and a faint ring while idle. It is automatically ensured by `KAVSBuoyancyBody` for configured buoyant Rigidbody objects and by `KavsGameWorldBootstrap` for the runtime KCC player. The KCC controller calls its acceleration provider once from `UpdateVelocity`; the interactor does not move the character itself.

For dynamic Rigidbody sources, impact/wake strength is gently scaled by mass (20 kg reference, bounded to 0.75–1.35); kinematic and non-Rigidbody sources use the non-mass-scaled path. Splash foam radius also uses the collider-derived horizontal half-width. The system needs `ShoreLineFeature` on the renderer. The same ring-packet height, slope and a restrained radial surface-flow estimate are mirrored by `KAVSWaterFx.AddSurface`, so `WaterSurface.SampleSurface` and Rigidbody buoyancy/drag query the active ripples and wakes in phase with the rendered field. Combined stamp flow is bounded before it reaches Rigidbody drag. Rigidbody-created stamps retain their source owner and are skipped by matching `SurfaceQuery.Ignore` queries, preventing an object from reacting to its own wake. This CPU flow is a lightweight gameplay coupling, not a full fluid solver. Foam and droplets remain render-only. Capacity is 64 stamps (24 on handhelds); the oldest is overwritten.

`Harness/Tests/WaterNoiseTest.cs` checks the CPU side (slope vs finite difference, downwind travel, gust bounds, mean sea level). The HLSL was only syntax-checked with DXC; visual tuning and the CPU/GPU match still need the Unity Editor.

## Underwater camera

In `GameWorld`, `KavsGameWorldBootstrap` configures `KAVSUnderwaterController` on the active Main Camera. The component resolves the nearest active `WaterSurface` every frame, uses that surface's CPU wave query, and blends:
- exponential-squared underwater fog with depth-dependent density;
- deep-water camera background, color grading, subtle chromatic aberration and lens distortion;
- one world-projected caustic pattern on visible opaque geometry below the selected water level;
- a drifting field of suspended particles with a low-frequency Particle System Noise module.

This is a camera rendering effect, separate from character movement. It can render underwater visuals while KCC movement is handled by the motor/controller pipeline.

The underwater caustic pass uses one caustic image warped by a separate low-frequency flow-noise texture. It reconstructs the visible world position from camera depth, estimates a screen-space surface normal from depth derivatives, and attenuates light on vertical surfaces. The water material skips its own caustic contribution when viewed from below, avoiding a second overlapping grid. The overlay is active only while the camera is submerged and uses a camera-visible layer.

## Foam motion

Shore/intersection and open-water foam share one animated noise field. Two low-frequency samples warp its UV domain before the final foam lookup. The same field breaks the phase and continuity of the shore bands, so those bands are not fixed texture marks or perfect concentric rings. Open-ocean foam density is deliberately kept sparse.

## Floating objects

Attach a non-kinematic Rigidbody, a solid Collider and `KAVS/Water/Плавучесть Rigidbody`.

`bodyDensity` controls whether the object floats or sinks (wood roughly 450–750 kg/m³; water 1000 kg/m³; dense stone above 2200 kg/m³). Four points are generated from collider bounds by default; custom local probes can be supplied for long hulls. Buoyancy queries the nearest active ShoreLine surface, so it also works in calm inland bodies.

## Current boundaries

- KAVS ocean rendering and buoyancy share the same seeded noise field and time source. Other ShoreLine water materials retain the Gerstner fallback.
- The underwater effect is a lightweight depth-based rendering layer, not a ray-marched volumetric fluid simulation.
- KCC remains the sole movement owner for the player. `KAVSWaterInteractor` calculates buoyancy/drag acceleration; `ExampleCharacterController.UpdateVelocity` integrates it once per movement tick. It does not add Rigidbody or Unity CharacterController to the player.
- `KAVSWaterInteractor` uses KCC grounding for shallow-water footsteps and sends water footstep/splash events to `KAVSPlayerAudio`. This source path is connected; physical feel and audio timing still require Play Mode verification.
- Dedicated swim locomotion/input, including vertical control in deep water, is not implemented. `KAVSUnderwaterController` remains a camera rendering effect; `KAVSBuoyancyBody` handles configured Rigidbody buoyancy for separate objects.
- Underwater plants, fish and an authored network of generated lakes/ponds are not implemented yet.
- The legacy `LowPoly/Water` shader and its SeaQuad are removed.
- Unity compilation, scene rendering and in-game physics still require verification in the Unity Editor.


## Изолированный vendor reference: Free Interactive Water - URP

`Assets/ThirdParty/Vefects/FreeInteractiveWater/` содержит сторонний пакет Vefects для оценки. Он **не входит** в активный water rendering/physics path KAVS. Текущая реализация остаётся на KAVS-компонентах в `Assets/Game/World/Water/` и ShoreLine backend в `Assets/HardArtcore/ShoreLine/`.

Пакет требует Unity 6000.0.23f1 или новее, URP 17, включённый Render Graph (Compatibility Mode off), Depth Texture и Opaque Texture. По инструкции поставщика сцене также нужны baked Reflection Probe с Blend Distance 0 и ambient light. Water prefab находится в `VFX/Prefabs/Vefects_Water.prefab`; пакет использует собственные `Vefects_Water`, `Water_Pass`, mask и buoyancy components. Его render passes добавляются самим компонентом воды; отдельную Renderer Feature вручную добавлять не требуется.

Эта папка сохранена как isolated vendor source. Ни KAVS player, ни `KAVSWaterInteractor`, ни текущие сцены и материалы на этот API не переключены. Полная карта ассетов и статус проверки — `Documentation/ThirdParty/FREE_INTERACTIVE_WATER_URP.md`. Unity Editor/Play Mode и GPU Profiler проверки ещё не выполнены.
