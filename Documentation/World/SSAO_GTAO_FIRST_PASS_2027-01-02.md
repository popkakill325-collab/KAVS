# GTAO First Pass — KAVS Art Direction

**Date:** 2027-01-02  
**Branch:** `work/ssao-art-direction-2027-01-02`  
**Base:** `main` at `e49f920cf3d69a01e6fd3cee856183682ad1011f`  
**Unity:** `6000.7.0f1`  
**URP:** `17.7.0`  
**Status:** Source/configuration changes committed to this work branch. Unity Editor shader compilation, Frame Debugger inspection, Play Mode comparison and GPU profiling are still required before visual acceptance.

## 1. Goal

Add subtle, localized contact shading to the existing painterly KAVS image. The effect should help grass, tree roots, rocks and props sit naturally in the environment without turning dense crowns into dirty black clusters.

This is not a request for stronger global darkness. Existing authored canopy AO, grass root AO, tree volume shading, watercolor palette, fog, sky, light direction and foliage density must remain intact.

## 2. URP 17.7 setup

The project uses the URP 17.7 / Unity 6000.7 SSAO workflow. The live effect requires both:

1. An enabled `ScreenSpaceAmbientOcclusion` Renderer Feature on the camera's Universal Renderer.
2. An active `ScreenSpaceAmbientOcclusionVolumeOverride` on a Volume Profile affecting that camera.

The PC Renderer already had the required Renderer Feature. The active profile `Assets/Settings/KAVS_GlobalVolumeProfile.asset` was missing the Volume Override. The profile is referenced by the GameWorld Global Volume and by `PC_RPAsset.asset`, so one shared profile update covers the intended PC path and scene volume.

The new Volume Override uses the URP 17.7 package script GUID:

`5182da28fcdc1ac41a47126f0d404cf8`

This GUID was checked against the `ScreenSpaceAmbientOcclusionVolumeOverride.cs.meta` file in the Unity Graphics `6000.7/staging` branch, whose package manifest identifies URP `17.7.0`. No project-local replacement component or extra dependency was added.

## 3. Initial art-directed settings

| Setting | Value | Reason |
|---|---:|---|
| Mode | GTAO | More accurate contact occlusion and less over-darkening than legacy SSAO. |
| Quality | High | PC target; full-resolution path and high-quality preset. |
| Intensity | 0.28 | Deliberately restrained; avoid heavy black creases. |
| Radius | 0.24 m | Keep AO local to nearby contacts and cavities. |
| Direct Lighting Strength | 0.08 | Reduce darkening on sunlit materials and protect foliage readability. |
| Falloff Distance | 42 m | Keep the effect focused on nearby readable geometry. |
| Minimum Radius (Pixels) | 12 | Avoid a broad screen-space footprint on distant details. |
| After Opaque | Off | Keep occlusion in the lighting path rather than multiplying the finished opaque image. |
| Use Compute Shader | Off | Use the fragment GTAO path for this first pass. |
| Temporal Filter | Off | Avoid adding history-dependent ghosting around animated grass and moving foliage. |

The High quality preset is selected explicitly; its preset-controlled quality fields are left unoverridden. The key artistic controls above are explicit Volume overrides.

These values are a conservative starting point, not a claim that the final look is already accepted. Any tuning must be based on fixed-camera captures at the target QHD resolution.

## 4. Custom shader integration

The project uses custom lighting paths, so the Volume Override alone would not ensure every important material visibly consumes the AO texture. The required DepthNormals passes already exist; the forward paths now sample the screen-space AO data explicitly.

### Tree cards and chopped foliage

`KAVSTreeCards.shader` and `KAVSTreeChopLeaf.shader` already compiled the `_SCREEN_SPACE_OCCLUSION` variant. Their shared `KAVSTreeCommon.hlsl` now calls `GetScreenSpaceAmbientOcclusion`.

The toon path:
- Receives the fragment `SV_POSITION` from each Forward pass and normalizes it with URP's `GetNormalizedScreenSpaceUV(positionCS)` helper. This is intentional: URP's helper expects fragment screen coordinates, not clip-space coordinates reconstructed from World Position.
- Applies the returned direct AO factor to the direct-light/shade term.
- Applies the indirect AO factor to the existing spherical-harmonic ambient term.
- Blends the indirect screen-space AO contribution toward neutral on leaves with a weight of 0.55. This keeps local authored canopy AO as the main small-scale crown signal and limits card-to-card darkening.
- Retains the existing authored/geometric canopy AO, cool shade floor, shadow response and backlight.

### Tree impostors

`KAVSTreeImpostor.shader` already had a DepthNormals pass and routes leaf shading through the same shared toon function. Its Forward pass now compiles `_SCREEN_SPACE_OCCLUSION`, so the impostor uses the same restrained screen-space AO path rather than changing appearance abruptly at the LOD transition.

### Grass

`KAVSGrass.shader` already had a DepthNormals pass. Its ForwardLit pass now compiles the AO keyword and separates the existing lighting into:
- Ambient SH multiplied by `indirectAmbientOcclusion`.
- Main directional light multiplied by `directAmbientOcclusion`.
- The existing restrained blade transmission, also scaled by the direct AO factor.
- Additional direct lights, also scaled by the direct AO factor.

The existing clump-local root AO remains unchanged. Flower palettes and instance layout are unchanged.

### Standard PBR materials

Tree bark rendered through `SPLit` uses URP's `UniversalFragmentPBR` path and supplies normalized screen-space UVs in `InputData`, allowing URP's standard lighting implementation to consume AO.

## 5. What was deliberately not changed

- Tree geometry, canopy density, LOD distances, impostor atlas contents or tree species palettes.
- Grass geometry, density, placement, wind, cut/regrowth or trails.
- Main Directional Light, shadow cascades, biases, sky, fog or color grading.
- Terrain material values, water shaders or reflection settings.
- Volume Bloom, ACES, contrast or saturation.
- Renderer Feature legacy serialized fields; URP 17.7 treats these as reference-only after migration, while the new Volume Override supplies the live configuration.

## 6. Static verification performed

Repository/source checks confirm:

- The new Volume component is referenced exactly once by `KAVS_GlobalVolumeProfile.asset`.
- Its script GUID matches URP 17.7's `ScreenSpaceAmbientOcclusionVolumeOverride.cs.meta`.
- The asset is the profile referenced by GameWorld and `PC_RPAsset.asset`.
- The PC Renderer still has the active SSAO Renderer Feature.
- The active GameWorld camera uses post-processing and the same Volume layer path.
- Tree Cards, Tree Impostors and Grass have DepthNormals passes.
- Tree Cards and chopped leaves already compile `_SCREEN_SPACE_OCCLUSION`; Tree Impostors and Grass now compile it too.
- The custom tree toon path and grass forward path each call URP's `GetScreenSpaceAmbientOcclusion` API from URP 17.7.
- No new package, script class, renderer feature or global lighting system was introduced.

## 7. Unity Editor acceptance checklist

Static source inspection is not a substitute for importing and rendering the project. The following checks are still required:

1. Open the project with Unity `6000.7.0f1` and allow asset reimport.
2. Check Console for missing script, Volume Profile, shader compile or variant errors.
3. In GameWorld, confirm the active Volume stack contains Screen Space Ambient Occlusion, with Mode GTAO and the values in section 3.
4. Use Frame Debugger to confirm the GTAO pass executes and the DepthNormals prepass includes terrain, tree cards, tree impostors and grass.
5. Capture the same camera position with AO enabled and disabled.
6. Compare tree roots, blade bases, stones, prop intersections, crown interiors and canopy undersides.
7. Inspect transitions from tree cards to impostors. The crown must not visibly darken or brighten as the LOD changes.
8. Inspect the view while moving through animated grass. There must be no temporal ghosting, noisy crawling, black halos or screen-edge stains.
9. Record GPU frame time and compare against the same no-AO baseline.

### Visual acceptance criteria

- Contact shading is visible where objects meet or overlap, but remains soft.
- Grass roots gain depth without making the entire ground look dirty.
- Tree trunks and roots sit naturally on terrain.
- Dense crowns retain a continuous, lush mass; no disconnected black patches between cards.
- The underside of the crown remains readable.
- Impostor transitions do not introduce a tonal pop.
- Distant geometry does not acquire broad AO halos.
- The painterly color palette and existing sunlit foliage remain intact.

### Rollback/tuning order if the image is too dark

Do not disable the entire lighting stack or weaken the Directional Light. Tune this AO pass in the following order:

1. Reduce Intensity from 0.28 toward 0.22.
2. Reduce Radius from 0.24 m toward 0.18 m.
3. Reduce foliage's 0.55 indirect AO weight toward 0.35 if the issue is limited to tree crowns.
4. Only then consider a small reduction in Falloff Distance.

Do not increase radius to fix missing large-scale contact shadows; SSAO/GTAO is a local screen-space approximation, not global illumination.

## 8. Limitations

- Screen-space AO only sees geometry represented in the current camera depth/normal buffers. Off-screen and hidden occluders cannot contribute.
- GTAO does not create bounced light and does not replace GI.
- It does not provide true subsurface scattering or light transmission through leaf thickness.
- The current implementation is a conservative first pass; visual tuning and GPU timing are not yet verified in Unity.

## 9. References

- Unity 6000.7 — [Enable ambient occlusion in your project](https://docs.unity.com/en-us/engine/6000.7/manual/lighting-overview/lighting/shadows-in-urp/post-processing-ssao/add-ssao-renderer-feature-to-renderer)
- Unity 6000.7 — [Ambient occlusion modes in URP](https://docs.unity.com/en-us/engine/6000.7/manual/lighting-overview/lighting/shadows-in-urp/post-processing-ssao/ambient-occlusion-modes)
- Unity 6000.7 — [Screen Space Ambient Occlusion Volume Override reference](https://docs.unity.com/en-us/engine/6000.7/manual/lighting-overview/lighting/shadows-in-urp/post-processing-ssao/ssao-renderer-feature-reference)
- Unity Graphics `6000.7/staging` — `Packages/com.unity.render-pipelines.universal/Runtime/Overrides/ScreenSpaceAmbientOcclusionVolumeOverride.cs`
- Unity Graphics `6000.7/staging` — `Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl`

---

**Maintenance:** update this file after the first Unity visual acceptance pass with the tested screenshot/camera, Console status, GPU time and any final parameter changes.
