# KAVS Rendering & Art-Direction Gap Audit

**Date:** 2027-01-02  
**Repository:** `popkakill325-collab/KAVS`  
**Audit base:** `e49f920cf3d69a01e6fd3cee856183682ad1011f` (`main` at audit time)  
**Branch:** `docs/rendering-art-direction-gap-audit-2027-01-02`  
**Scope:** static inspection of the checked-in Unity 6 / URP project settings, GameWorld scene, Volume Profile, Renderer Features and custom foliage/water shaders.

## Why this document exists

This is a running checklist of rendering and art-direction capabilities that KAVS already has, has only partially implemented, or does not yet have in its checked-in configuration. It is intended to prevent us from repeatedly overlooking major image-quality controls while iterating on individual materials.

The target is not a generic post-processing stack. The target is a coherent, painterly, natural island image: lush readable foliage, soft contact with the ground, believable light passing through leaves, atmospheric depth, and restrained color separation.

## Status legend

- **Configured** — the feature is present and enabled in the inspected project settings.
- **Partial / approximation** — a related effect exists, but it is stylized, local, limited, or not equivalent to the full rendering technique.
- **Not configured in inspected path** — no active implementation was found in the inspected Renderer, Volume Profile, scene, or shaders. This does not claim the feature is impossible in URP or absent from every third-party asset.
- **Needs Unity verification** — static source inspection cannot establish the final visual result, runtime compatibility, or actual per-material contribution.

## 1. What is already configured

| Capability | Current evidence / state |
|---|---|
| HDR camera output | Main Camera has HDR enabled; PC URP asset supports HDR. |
| SMAA | GameWorld camera uses SMAA, High quality. |
| Bloom | Active in `KAVS_GlobalVolumeProfile`; intensity 0.32, scatter 0.65. |
| Tonemapping | ACES active. |
| Basic color grading | Color Adjustments active; Contrast +10, Saturation +10, Post Exposure 0. |
| Sky and atmospheric distance | Procedural watercolor sky and linear scene fog are configured. Fog starts at 260 m and ends at 900 m; Main Camera far clip is 1000 m. |
| Realtime shadows | Main-light shadows, four cascades and soft shadows are supported in the PC URP asset. |
| Screen-space ambient occlusion | `PC_Renderer` has an active `ScreenSpaceAmbientOcclusion` Renderer Feature, and `KAVS_GlobalVolumeProfile` now contains an active GTAO Volume Override (High quality; intensity 0.28; radius 0.24 m; direct-light strength 0.08; falloff 42 m; minimum radius 12 px). The matching asset is used by GameWorld and the PC URP asset. Actual rendering and visual acceptance still require Unity Editor / Play Mode verification. |
| Reflection-probe support | Reflection-probe blending, box projection and atlas support are enabled in the PC URP asset. This confirms pipeline support, not that every region has a correctly placed/baked probe. |
| Water transmission | ShoreLine water shader has a stylized subsurface/crest-lighting term. The desktop water material sets `_SubsurfaceColor` with strength 0.50. |
| Tree/grass light-through approximations | Tree shader has a leaf backlight term; grass shader has restrained directional transmission and local root AO. |
| Local vegetation AO | Grass has analytical clump/root darkening. Tree cards and impostors use authored/geometric canopy AO data. |

## 2. Important gaps and partial systems

### A. Organic-material light transport

**Status: Partial / approximation. Full SSS is not implemented in the inspected foliage shaders.**

Existing:
- `KAVSTreeCommon.hlsl` adds a view/light-direction-dependent backlight contribution to leaves through the `SPToon` path.
- `KAVSGrass.shader` adds a restrained directional transmission term near the blade tips.
- The ShoreLine water shader has its own stylized subsurface-like lighting for wave crests and shallow water.

Missing:
- A material-thickness-driven subsurface model for foliage.
- More convincing light transport through dense leaf clusters, with transmission shaped by thickness, orientation and light direction.
- A consistent set of artist-facing controls shared by tree cards, impostors and grass.

**Recommended direction:** build a controlled foliage-transmission model, not an expensive generic skin SSS system. Start with tree cards and compare front-lit, back-lit, dense overlapping and underside views. Keep the existing canopy volume shading and avoid a glowing/neon leaf rim. Make the impostor bake/runtime path reproduce the same light response closely enough to avoid LOD color pops.

### B. Dynamic indirect illumination / bounced light

**Status: Not configured as a dynamic GI solution in the inspected project settings.**

Evidence:
- GameWorld has realtime lightmaps disabled.
- The PC URP asset has Adaptive Probe Volume streaming/scenario support disabled.
- The project has ambient/environment lighting and reflection-probe support, but these are not equivalent to dynamic diffuse light bouncing between arbitrary runtime objects.

Missing:
- A verified runtime solution for diffuse indirect bounce from ground, rocks, trees and buildings.
- A verified probe-volume solution for the streamed world.
- A documented fallback for dynamically generated or moved objects.

**Recommended direction:** investigate a solution compatible with the streamed/procedural world before selecting an implementation. Validate memory, bake/update workflow, probe placement/streaming and custom shader support. Do not promise full dynamic GI merely because ambient probes or reflection probes are enabled.

### C. Volumetric atmosphere and light shafts

**Status: Not configured in the inspected scene/pipeline path.**

Existing:
- Linear RenderSettings fog is enabled.
- The sky and fog create basic atmospheric perspective.

Missing:
- Volumetric fog with spatial density and light scattering.
- Soft sun shafts through forest canopies.
- Local fog layers and depth variation between near and distant terrain.

Evidence: the scene uses linear fog; the inspected PC URP asset has volumetric-fog prefiltering disabled. No active volumetric-fog Renderer Feature or scene component was identified in this audit.

**Recommended direction:** treat this as a separate atmospheric rendering feature. Prototype it against the actual island composition and verify interactions with the sky, tree shadows and water. Avoid a flat full-screen ray overlay; the effect must respond to geometry and lighting and remain subtle.

### D. Screen-space reflections

**Status: Not configured as an active screen-space reflection pass in the inspected PC Renderer.**

Existing:
- Reflection-probe support is enabled.
- Some terrain material assets contain a `_ScreenSpaceReflections` material property.

Important distinction: a material property or a shader keyword does not, by itself, prove that a screen-space reflection pass is active. No SSR Renderer Feature was found in `PC_Renderer.asset`.

**Recommended direction:** first verify the exact reflection path available in the pinned URP version and the custom renderer. Then test SSR selectively on wet stone, damp sand, shallow water edges and other surfaces where screen-space information is useful. Preserve reflection probes as fallback; SSR has screen-edge and off-screen-object limitations.

### E. SSAO coverage in custom shaders

**Status: Configured in project assets; Unity visual/runtime verification pending.**

The active `ScreenSpaceAmbientOcclusion` Renderer Feature remains enabled in `PC_Renderer.asset`. The active `KAVS_GlobalVolumeProfile.asset` now contains the URP 17.7 `ScreenSpaceAmbientOcclusionVolumeOverride`, with GTAO / High quality and restrained art-direction settings. The Volume Profile is referenced by both the GameWorld Global Volume and the PC URP asset. The old Renderer Feature values remain in the asset as legacy/reference data; URP 17.7 takes the live controls from the Volume Override.

The tree cards, tree impostors and grass all provide DepthNormals passes. Custom forward shading now explicitly samples screen-space AO: tree toon shading applies full AO to its ambient term but scales the screen-space indirect contribution on dense foliage to 0.55; grass applies AO separately to ambient and direct light. Tree impostors and grass now compile the `_SCREEN_SPACE_OCCLUSION` variant. Tree Cards and chopped leaves already had that variant. Standard URP PBR bark consumes AO through the normal URP lighting path.

**Next action:** open the project in Unity 6000.7.0f1, check Console and Frame Debugger, then capture fixed-camera A/B comparisons. Check tree roots, grass bases, stones and prop intersections, plus crown underside and tree LOD transitions. This is intentionally a gentle first pass; do not raise intensity globally to make foliage darker. See `SSAO_GTAO_FIRST_PASS_2027-01-02.md` for the exact values, rationale and acceptance checklist.

### F. Expanded color grading controls

**Status: Basic grading configured; advanced grading controls not present in the active Volume Profile.**

Present:
- ACES tonemapping.
- Contrast and saturation.
- Exposure override.

Not found as active components in the inspected profile:
- White Balance.
- Lift / Gamma / Gain.
- Color Curves.
- Channel Mixer.
- A project-authored grading LUT workflow.

**Recommended direction:** build the look with a restrained grading reference/LUT after lighting and material values are stable. Keep the watercolor palette in the assets and lighting; grading should unify the world, not replace correct material colors. Test shaded foliage, limestone, sand, soil, snow, sky and water together.

### G. Cinematic/optical effects

**Status: Mostly absent or intentionally disabled.**

- Depth of Field: no active Volume override found.
- Film Grain: no active Volume override found.
- Chromatic Aberration: no active Volume override found.
- Lens Distortion: no active Volume override found.
- Vignette: component exists but is disabled.
- Motion Blur: component exists but is disabled.

These are not priorities for the regular gameplay camera. Depth of Field may be useful for menu/cinematic shots. Film Grain, Chromatic Aberration and Lens Distortion should not be enabled just to make the image look more “cinematic”.

## 3. Prioritized art-direction backlog

| Priority | Work item | Expected visual improvement | Main risk / validation |
|---:|---|---|---|
| 1 | Visually accept the new GTAO integration and tune only if needed | Better grounding of grass, trunks, rocks and props without dirty foliage | Halos, dirty darkening, double AO, GPU cost |
| 2 | Improve foliage transmission / SSS approximation | Leaves and grass feel less flat when back-lit | Glowing crowns, LOD mismatch, over-bright tips |
| 3 | Establish a controlled color-grading workflow | More consistent painterly palette across biomes and lighting | Global grade hides incorrect materials |
| 4 | Evaluate streamed-world indirect illumination | More natural light in shade and between objects | Bake/probe workflow, runtime memory, procedural terrain |
| 5 | Evaluate spatial volumetric atmosphere | Forest depth, soft shafts, distance separation | Cost, noise, fog flattening the watercolor palette |
| 6 | Evaluate SSR selectively | Better wet-surface reflections | Screen-edge artifacts, cost, custom shader compatibility |
| 7 | Optional cinematic camera profile | Better presentation for menu and selected shots | Avoid degrading gameplay readability |

## 4. Guardrails for future rendering work

1. Preserve the existing painterly palette and material identity. Do not use global post-processing to hide a shader/material problem.
2. Do not indiscriminately strengthen SSAO or realtime shadows. Dense foliage can turn into disconnected black layers.
3. Foliage transmission should be broad and soft, not a sharp glowing rim. Test the underside and interior of dense crowns, not only isolated leaves.
4. Any new screen-space effect must have a fallback path and must be checked at the target QHD resolution.
5. The world is streamed and partly procedural. Any GI, volumetric or reflection system must be evaluated against runtime generation and unloading, not only a static demo scene.
6. Keep cinematic-only effects out of the default gameplay camera unless a deliberate art-direction decision is made.
7. Record Unity Editor/Play Mode evidence before marking a visual feature accepted.

## 5. Required verification pass in Unity

This audit is a static repository inspection, not a rendered-image acceptance test. Before changing priorities, capture the same fixed GameWorld view and compare:

- SSAO on/off, including a close foliage view, tree roots, rocks and terrain contact.
- Tree and grass transmission in front-lit, back-lit and overcast lighting.
- Cards versus impostors during LOD transition, including crown underside.
- Water, wet ground and rough surfaces with their current reflection settings.
- Near, middle and distant terrain under the current fog.
- GPU frame time and memory with each candidate system enabled independently.

Use Frame Debugger and Rendering Profiler to establish which passes actually execute. Do not infer runtime behavior from a serialized flag alone.

## 6. Source files inspected

- `Assets/Settings/PC_RPAsset.asset`
- `Assets/Settings/PC_Renderer.asset`
- `Assets/Settings/KAVS_GlobalVolumeProfile.asset`
- `Assets/Game/Scenes/GameWorld.unity`
- `Assets/Game/World/Trees/Shaders/KAVSTreeCommon.hlsl`
- `Assets/Game/World/Trees/Shaders/KAVSTreeCards.shader`
- `Assets/Game/World/Trees/Shaders/KAVSTreeImpostor.shader`
- `Assets/Game/World/Trees/Chopping/Runtime/Resources/KAVSTreeChopLeaf.shader`
- `Assets/Game/World/Grass/Resources/KAVSGrass.shader`
- `Assets/Game/World/Water/Resources/KAVS_Water_Desktop.mat`
- `Assets/HardArtcore/ShoreLine/Shaders/Includes/HAW_WaterForward.hlsl`

---

**Maintenance rule:** update this document whenever a rendering feature is added, removed, enabled or accepted visually. Keep the status labels evidence-based; a feature is not “done” until its runtime and visual behavior have been checked in Unity.
