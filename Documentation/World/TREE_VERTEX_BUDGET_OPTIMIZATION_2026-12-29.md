# KAVS Tree Vertex Budget — Dense Forest Optimization
**Date:** 2026-12-29  
**Code baseline:** `97c2c763ec16760e3a1f925292c1f075966ba53b`  
**Implementation branch:** `work/tree-lods-2026-12-29`  
**Status:** LOD distance tuning committed; Unity visual/performance validation pending.

## Objective

Reduce vertex load in dense forests without reducing tree placement density, crown size, leaf-card coverage, or the authored appearance of the close-range trees.

The reported scene value of approximately 17 million vertices has not yet been attributed to a specific renderer. The tree system is a significant candidate, but grass, understorey, rocks, Terrain, water and shadow passes also contribute. No source-only estimate can prove which subsystem produced the runtime Stats value.

## Source audit: current tree geometry

The generated Tree Kit contains four visual levels:

| Level | Oak sample mesh vertices | Generator target |
|---|---:|---:|
| LOD0 | 9,691 | 5,600 triangles |
| LOD1 | 4,688 | 2,500 triangles |
| LOD2 | 1,340 | 700 triangles |
| LOD4 impostor | 4 | 2 triangles |

Other generated LOD0 species inspected in the Active Set range from approximately **7,218 to 10,477 vertices per tree**. These values come from the committed generated mesh assets, not from a runtime profiler capture.

The generator builds bark first and fills the remaining triangle budget with foliage cards. The foliage builder deliberately uses two layers: an outer canopy shell for silhouette and an interior volume layer so the crown remains full when viewed from below or inside. The generated mesh budgets are therefore not arbitrary unused detail.

The project already has a good multi-stage representation:
- Three mesh LODs for near and mid-range trees.
- An eight-view impostor atlas, with 256 px cells for desktop builds.
- A per-Terrain-chunk combined far-impostor mesh for trees outside the individual-prefab radius.
- Shared tree materials and deterministic palette/placement variation.

The safe first lever is therefore the distance at which expensive representations stop contributing, not cutting foliage cards out of the hero mesh.

## Change applied

### Tree LOD distances

| Transition/end | Previous | New |
|---|---:|---:|
| LOD0 end | 50 m | **35 m** |
| LOD1 end | 100 m | **80 m** |
| LOD2 end | 180 m | **140 m** |
| Impostor end | 250 m | **250 m** |

The 12% position-based CrossFade width is unchanged. I also checked the active PC render configuration: `ProjectSettings/QualitySettings.asset` has `enableLODCrossFade = 1`, and its assigned pipeline GUID resolves to `Assets/Settings/PC_RPAsset.asset`, where `m_EnableLODCrossFade = 1`. CrossFade is therefore enabled in the serialized PC configuration. The change is applied in `TreeLODPolicy`, which is consumed by both:
- Runtime `KAVSTreeChunk.ApplyDistanceLodPolicy`.
- Editor `TreeKitBuilder` when baking fallback LOD thresholds.

The later r13 source revision and active Tree Kit generation were created in the user's `220` commit. The follow-up runtime optimizations do not modify baked mesh topology or material contracts and do not require another Tree Studio bake.

### Why these ranges

The full-detail radius drops from 50 m to 35 m. In a uniform forest, that reduces the area using LOD0 by approximately 51%.

LOD1 ends at 80 m instead of 100 m, and LOD2 ends at 140 m instead of 180 m. The existing eight-view impostor then carries the far tree silhouette. The transition ranges remain separated, monotonic and cross-faded.

The end of the impostor range remains 250 m because this is the current baked material cutoff. The scene's visual props radius is four 64 m chunks (nominally 256 m); the small margin between 250 and 256 m is retained. The separate switch from individual tree prefabs to a combined far-impostor mesh is chunk-level and now uses AABB-distance hysteresis: far chunks enter individual mode at 180 m, and published individual chunks remain near until 190 m.

## Expected geometry effect — corrected model, not benchmark

The original 40% estimate in the first version of this document is **withdrawn**. It assumed the table's nominal distances were the distances at which Unity actually switched LODs. The PC quality profile's `lodBias = 2` invalidated that assumption.

Before the compensation fix, the idealized effective tree-LOD bands for the PC profile were approximately:
- Original authored `50 / 100 / 180 m` → effective `100 / 200 / 360 m`.
- First authored tuning `35 / 80 / 140 m` → effective `70 / 160 / 280 m`.

The original individual-to-far chunk handoff used a fixed AABB radius of about 185.6 m. That could leave many individual prefabs active until the chunk boundary even when their own LOD4 was visually active. The current implementation now uses 180 m enter / 190 m exit hysteresis; the chunk still changes representation as a group.

With the bias compensation now in `TreeLODPolicy`, the target bands are again the authored world distances: `35 / 80 / 140 / 250 m`. This lets LOD2 and the four-vertex prefab impostor participate at their intended distances before the chunk-level far batch takes over.

This is still not a measured vertex reduction. The chunk selection uses distance to chunk AABBs rather than a perfect circle, tree scales vary, foliage is mask-dependent, and CrossFade temporarily draws both adjacent representations. Measure the same seed, view and camera position in Unity before reporting a percentage or an FPS gain.

## Root cause found after the first tuning pass: global LOD Bias

The PC quality asset stores `lodBias = 2` in `ProjectSettings/QualitySettings.asset`. Unity documents that a larger LOD bias delays transitions to lower-quality LODs. The active GameWorld camera uses FOV 60°.

The previous implementation rebuilt every per-tree LODGroup at runtime to compensate for instance scale and active camera settings. The follow-up optimisation now preserves the baked thresholds and changes only the instance's local `LODGroup.size` using its original prefab size, inverse lossy scale, runtime/reference FOV ratio and reference/runtime bias ratio. Unity documents `LODGroup.size` as local-space size, and `Transform.lossyScale` as global scale.

The active eight-prefab Tree Kit was checked from serialized mesh assets. Its baked screen-relative thresholds resolve to 35 / 80 / 140 / 250 m under FOV60 / lodBias2. A separate numerical test of the runtime size-compensation formula covered 108 combinations of instance scale, FOV and LOD bias; the maximum calculated transition-distance error was below 1e-10 m. These are asset and formula checks, not Unity Play Mode observations.

The chunk-level switch between individual trees and combined far impostors now uses AABB distance with 180 m enter / 190 m exit hysteresis. This removes one hard toggle, but it does not yet convert the whole forest into per-tree distance bands.

Unity references:
- [QualitySettings.lodBias](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/qualitysettings/lodbias)
- [LODGroup](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/lodgroup)
- [Transform.lossyScale](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/transform/lossyscale)

### Current LOD calibration

- `TreeLODPolicy.BakedLodBias = 2` is the explicit reference used when TreeKitBuilder bakes fallback thresholds.
- The PC project's global bias remains 2; no unrelated LODGroup is changed.
- Per-tree runtime setup no longer allocates/copies LOD arrays or calls `GetLODs()` / `SetLODs()`. It captures the prefab local size once per Slot, then changes one scalar `LODGroup.size` to preserve the same projected-size thresholds for instance scale, FOV and current bias.
- The active Tree Kit is the r13 generation produced by user commit `220`; this follow-up did not alter its LOD mesh geometry or baked thresholds.

The target bands remain 35 / 80 / 140 / 250 m. This is a source/asset/formula verification only, not a Unity runtime measurement.

## Why geometry and density were not reduced

- LOD0/1/2 meshes are built around a deliberate two-layer canopy. Reducing the card count globally risks making the crown sparse when seen from below.
- The tree placement probability and spacing are not the cause of excessive per-tree mesh cost. Reducing them would create visible holes and would simply thin the forest.
- The 8-view impostor already replaces a 9–10k-vertex tree with a four-vertex quad. It is the intended far representation; the useful optimization is reaching it at a distance where its projected image is sufficient.
- CrossFade is retained. Unity documents that both adjacent LODs render during a cross-fade, so transition zones can temporarily increase vertex work; removing the fade outright would reintroduce visible popping. The current width is kept unchanged until a visual A/B test proves a narrower value safe.

## Grass and understorey: do not cut density blindly

The grass implementation was inspected alongside the tree path:

- GPU-instanced clumps are generated in Burst jobs and stored in per-tile GraphicsBuffers.
- Current graphics preset 2 uses a 55 m radius and density multiplier 1.0; the component's nominal candidate rate is 14 clumps/m² before terrain-mask rejection.
- The near grass mesh is built from 6 blades with 4 segments (42 triangles in the current mesh); the far mesh uses 3 blades with 2 segments (9 triangles).
- The additional three blades fade between 16 and 22 m. A tile uses the near mesh until its nearest point is outside 23 m, so clumps in the fade band do not suddenly lose their extra blades.
- Grass does not cast shadows. The far representation already reduces geometry substantially.

This path may still contribute millions of submitted vertices in a large view, but reducing its density or moving the mesh handoff inward without a visual test could thin the ground cover or create a ring. No grass density, mesh, radius, flower count or shader value was changed in this tree optimization commit.

Bushes and rocks are emitted into a combined chunk props mesh rather than one GameObject per object. Their vertex contribution must be profiled separately before changing their density or merge strategy.

## What established vegetation systems do

The KAVS design is aligned with several established production techniques:

1. **SpeedTree LOD** keeps the detailed 3D tree nearby, reduces branch geometry progressively, then transitions to billboards. Its foliage LOD can shrink some leaf cards while the remaining cards grow, preserving crown coverage instead of uniformly thinning every leaf. KAVS already has three mesh LODs and an eight-view impostor; this patch moves the handoff ranges earlier while leaving the authored canopy assets intact.
   - Unity SpeedTree LOD: https://docs.unity.com/en-us/speedtree-runtime-sdk/10/level-of-detail
   - SpeedTree GPU performance: https://docs.unity.com/en-us/speedtree-runtime-sdk/10/gpu-performance

2. **Nanite Assemblies / Nanite Foliage** move from detailed instances to simplified clusters and then voxel-like aggregate representations at distance. Unity URP does not provide Nanite's renderer, so the practical KAVS translation is chunk/sector HLOD and grouped impostors for the 256–1,024 m background, not an attempt to copy Nanite internals.
   - https://dev.epicgames.com/documentation/en-us/unreal-engine/nanite-assemblies
   - https://dev.epicgames.com/documentation/en-us/unreal-engine/nanite-foliage

3. **Unity GPU instancing** is used to submit repeated copies of shared meshes/materials without treating every copy as a unique draw. KAVS grass already uses `Graphics.RenderMeshPrimitives`; its distant small props should continue toward chunk-level batching rather than adding distant GameObjects.
   - https://unity.com/blog/rendering-at-scale-efficient-strategies-for-massive-object-counts

4. **Unity LOD CrossFade** blends adjacent representations, but both render during the transition. CrossFade therefore preserves visual continuity at a temporary geometry cost; it should be kept purposeful and profiled rather than disabled merely to lower the vertex counter.
   - https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/lod/lod-group/lod-transitions-lod-group

## Required visual and performance validation

Use the same seed, graphics preset, camera/FOV and camera path for before/after captures.

### Visual pass
- Dense broadleaf forest from ground height, including views up into the crowns.
- Spruce and pine silhouettes, especially against bright sky.
- Palm and sakura crowns at oblique angles.
- Forest edge against open grassland and beach.
- Slow camera rotation while stationary, then forward movement through Terrain chunk boundaries.
- Look for holes, sudden crown thinning, billboard angle jumps, density rings and visible LOD flashes.

### Performance pass
Record in Unity Profiler and Frame Debugger:
- Total vertices and triangles, separated by tree, grass, props and Terrain draws.
- Number of trees by species and visible LOD, where possible.
- Number of grass instances and near/far tile submissions.
- Shadow-caster geometry separately from camera colour geometry.
- CPU main-thread/render-thread time and GPU time.

Capture at approximately 25, 35, 50, 80, 100, 140, 180, 200 and 250 m in a dense forest, then repeat in open terrain. Compare steady-state and cross-fade frames.

## Second CPU-side finding: idle per-tree shake callback

Every spawned world tree receives `ChoppableTree`, which derives from `ChopTarget`. Before the follow-up change, `ChopTarget` implemented a `LateUpdate` method. Unity therefore dispatched this callback for every active tree on every frame, including trees that were standing still; the first line only checked `_shakeTime < 0` and returned.

For a dense streamed forest, this is a concrete avoidable CPU cost: one managed per-object callback per active tree per frame, even when no tree is being hit.

The callback was replaced by a short coroutine:
- It starts only when a tree is hit and begins shaking.
- It executes the same damped sine rotation for approximately 0.4 seconds.
- Additional hits during the same shake update the direction and restart the shake time without creating another coroutine.
- The coroutine is stopped and the original local rotation restored when the target is disabled/returned to a pool or the shake is cancelled.

Commits:
- `4c2ff45559e2626afd1e3c73b6f8ba3eb9f3201b` — `perf(chopping): tick tree shakes only while active`.
- `a6941f0584275ecb5ee341da70de86d710871c92` — `fix(chopping): stop active shake when target disables`.

This does not change tree geometry, shader work, LODs, crown silhouette, placement density or steady-state visible pixels. It removes the idle callback dispatch path. The expected CPU benefit scales with the number of active tree GameObjects; it has not been measured in Unity.

## Renderer pipeline configuration audit

The PC configuration was inspected in source rather than assuming instancing was disabled:

- `ProjectSettings/QualitySettings.asset` selects the `PC` quality level and references `PC_RPAsset.asset`.
- `PC_RPAsset.asset` has `m_GPUResidentDrawerMode = 1` (`GPUResidentDrawerMode.InstancedDrawing`), `m_UseSRPBatcher = 1`, and LOD cross-fade enabled.
- `PC_Renderer.asset` has `m_RenderingMode = 2`, which is URP Forward+.
- `ProjectSettings/GraphicsSettings.asset` has BRG shader stripping set to `2` (KeepAll in the Unity enum).
- Tree card and impostor shaders include instancing and DOTS variants.

This means "enable GPU instancing" is not the next code change. The serialized project already requests GPU Resident Drawer / BatchRendererGroup instanced drawing. It does **not** prove that every KAVS renderer is actually covered by that path. The Rendering Profiler must report GPU Resident Drawer coverage and exclusion reasons; the Frame Debugger should show Hybrid Batch Group draws. Any fallback renderers must be investigated by material, renderer type, property blocks and shader compatibility.

Official Unity references:
- GPU Resident Drawer setup and requirements: https://docs.unity.com/6000.3/Documentation/Manual/urp/gpu-resident-drawer
- Profiling GPU Resident Drawer coverage: https://docs.unity.com/6000.3/Documentation/Manual/urp/gpu-resident-drawer-profile
- Rendering at scale and batching strategies: https://unity.com/blog/rendering-at-scale-efficient-strategies-for-massive-object-counts

## Next bottleneck candidates, in evidence order

1. **Measure GPU Resident Drawer coverage first.** Do not add a custom indirect renderer until the Profiler shows the current path is failing to batch a material class.
2. **Count active tree colliders.** `colliderRadius = 2` in the current scene and `KAVSTreeInfo.SyncColliders()` can create up to four capsule segments for each enabled trunk. The collision system currently enables colliders by whole Terrain chunk, not by each tree's exact distance. This is a plausible PhysX/broadphase cost in dense forest, but no runtime collider count has been captured. Do not blindly shrink the radius; design a distance-to-tree/sector residency policy that keeps nearby trunks solid while preparing collision before the player reaches them.
3. **Inspect tree shadow passes.** LOD0/1/2 renderers cast shadows; the PC pipeline uses a 120 m shadow distance, four cascades and a 2048 main-light shadow map. The tree card shader has a two-sided foliage surface and a ShadowCaster pass. Measure shadow-caster vertices and cost separately from the camera colour pass before changing shadow policy.
4. **Profile grass and overdraw.** The grass vertex shader repeats wind noise and an eight-entry trail loop for every vertex in each clump. This is a strong shader-side candidate for per-instance precomputation, but its contribution and GPU cost need a capture. Do not reduce grass density or crown coverage to hide this.
5. **Replace distant per-tree prefab submission with a batched LOD2/cluster representation only if CPU submission remains high.** The existing far impostor combines trees by Terrain chunk, but individual prefabs remain active until the chunk crosses its 180 / 190 m hysteresis handoff. A batched intermediate mesh or instance buffer can preserve exact LOD2 geometry, transforms, colour and silhouette without keeping thousands of independent GameObjects. The current prefab-to-far-impostor handoff should not simply be moved inward without accounting for tree scale and visible LOD transitions.

## Validation limits

No Unity Editor, Play Mode, Frame Debugger or GPU Profiler was available during this source-level change. GitHub source and generated asset YAML were inspected. The new LOD distances are committed, but the image quality and actual vertex reduction are **not yet runtime-verified**.

Do not claim the 17M total is fixed until a Frame Debugger capture shows which renderers contribute it and a like-for-like before/after capture confirms the change.


## Follow-up — r12 staging and foliage lighting update (2026-12-29)

The earlier Tree Kit notes in this document reference build revision `2026-12-29-r11`. That was the revision used for the LOD-bias correction at the time of the original audit. It has since been superseded by `2026-12-29-r12`.

The r12 follow-up:
- isolates streamed tree instances beneath an inactive staging parent;
- keeps near-tree Renderer / GRD and trunk Collider state untouched during ApplySpawn;
- commits the completed slot layout before activating near tree Renderers;
- prepares far impostor mesh data in a staging Mesh and only switches the published far MeshRenderer after the chunk commit;
- removes the duplicate PBR leaf-lighting branch from Tree Cards, Tree Impostor and chopped foliage;
- retains the shared toon foliage path, original bark PBR, existing tree meshes, atlases, crown geometry and placement;
- uses one shadow-aware `GetMainLight` call inside the shared foliage toon function.

Tree Kit r12 must be baked and applied through Tree Studio so the current material properties are regenerated. The source change alone does not update the active Resources Kit.

No Unity compilation, shader import, Play Mode, visual A/B, Rendering Profiler or Frame Debugger capture was run for this follow-up. No runtime FPS gain is claimed. See `Documentation/World/TREE_GRD_STAGING_AND_SINGLE_PATH_LIGHTING_2026-12-29.md` for the detailed implementation record.


## Follow-up — tree runtime performance pass (2026-12-29)

Branch: `work/tree-impostor-r13-followup-2026-12-29`, forked from the user-updated r13 Tree Kit commit `220`.

### Confirmed active mesh budgets

All eight prefabs in the active Resources Kit were inspected from serialized Unity Mesh assets. LOD0 contains 5,599–5,600 triangles, LOD1 2,498–2,500, LOD2 700 and LOD4 exactly 2 triangles / 4 vertices. LOD0 vertex counts range from 7,218 to 10,477 across those variants. These asset counts establish the mesh budgets; they do not establish the number of submitted vertices in a camera frame, because cross-fade, shadows, depth passes, visibility and overdraw contribute separately.

### Runtime CPU/allocation changes

- Stable tree ID lookup uses a dictionary rather than scanning every Slot for each spawn.
- Idle roots are stored in per-variant free stacks; `FindReusable` now pops an eligible slot instead of rescanning the whole list. Duplicate pool membership is guarded on each Slot and old stacks are cleared when the active Tree Kit changes.
- The far impostor batch reuses its `CombineInstance[]` scratch storage rather than allocating `ToArray()` each commit.
- Parallel far combine records, IDs and per-vertex pivot values are validated before publication. Trees that are already felled or actively falling are filtered before the far mesh becomes visible, so a falling prefab cannot overlap its own far proxy.
- The prefab/far representation handoff uses chunk-AABB distance with 180 m enter / 190 m exit hysteresis.
- Per-tree LOD setup no longer allocates/copies LOD arrays or calls `GetLODs` / `SetLODs`. It adjusts only local `LODGroup.size` from the saved prefab size and current scale/FOV/bias.
- Tree Kit baking reuses the LOD0 mesh already in memory for crown metadata rather than generating the same LOD0 a second time.
- The bake validator checks triangle counts for LOD0–LOD2 and exact two-triangle LOD4 topology before publishing the Active Kit.

### Shader work without geometry reduction

- Cards shader samples the Leaf Atlas only for painted foliage and BarkMaps only for bark.
- Impostor shader reads the selected atlas view alone outside its existing 16% angular blend window, and reads both only inside it. The original cross-blend interval and alpha coverage are preserved.
- Existing wind, alpha coverage, lighting, cross-fade width, mesh geometry, crown coverage and tree placement are unchanged.

### Validation

Source checks passed for the dictionary index, far-buffer alignment, falling-tree exclusion, scratch-array reuse, no per-tree LOD array APIs, shader sampling branches, LOD0 metadata reuse and baked triangle validation. A Terrain integration Harness test covers the 180 / 190 m handoff hysteresis. GitHub Actions Player build/Harness validation is pending at this document update. No Unity Play Mode, Frame Debugger, Rendering Profiler, GPU timing or visual A/B was run.

### Remaining largest cost

The current near representation still materialises each tree as an individual GameObject with its own LODGroup and `ChoppableTree` component until the chunk's far handoff. This large working set is likely the next major CPU/memory target. A medium-distance instanced renderer with gameplay objects restricted to a small interaction bubble is the next architectural step, but it requires a new atomic representation handoff and shadow-safe renderer path. Moving the current boundary inward without that replacement would create holes or duplicates. No 100x FPS improvement is claimed; only a same-seed Unity capture can quantify the gain.
