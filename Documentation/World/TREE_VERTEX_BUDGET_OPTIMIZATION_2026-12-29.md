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

`TreeKitBuilder.BuildRevision` was advanced from `2026-12-29-r9` to `2026-12-29-r10`, so Tree Studio marks the existing baked Active Set as stale. Rebuild and apply the Active Set in Tree Studio, then restart Play Mode, to refresh the baked fallback thresholds and validate the new revision. Runtime currently applies the shared thresholds when it initializes each spawned tree, but the baked asset must still be refreshed before treating the Active Set as clean.

### Why these ranges

The full-detail radius drops from 50 m to 35 m. In a uniform forest, that reduces the area using LOD0 by approximately 51%.

LOD1 ends at 80 m instead of 100 m, and LOD2 ends at 140 m instead of 180 m. The existing eight-view impostor then carries the far tree silhouette. The transition ranges remain separated, monotonic and cross-faded.

The end of the impostor range remains 250 m because this is the current baked material cutoff. The scene's visual props radius is four 64 m chunks (nominally 256 m); the small margin between 250 and 256 m is retained rather than changing the far shader/material contract in this patch. The separate switch from individual tree prefabs to a combined far-impostor mesh remains at the existing 2.9-chunk threshold (185.6 m); it was not moved in this change.

## Expected geometry effect — corrected model, not benchmark

The original 40% estimate in the first version of this document is **withdrawn**. It assumed the table's nominal distances were the distances at which Unity actually switched LODs. The PC quality profile's `lodBias = 2` invalidated that assumption.

Before the compensation fix, the idealized effective tree-LOD bands for the PC profile were approximately:
- Original authored `50 / 100 / 180 m` → effective `100 / 200 / 360 m`.
- First authored tuning `35 / 80 / 140 m` → effective `70 / 160 / 280 m`.

The individual tree-prefab mode is handed off to the combined far-impostor representation at the chunk-level threshold of about 185.6 m. In the original setup, this meant individual prefabs could remain at LOD0 until about 100 m and then at LOD1 until the prefab-to-batch handoff; LOD2 could effectively be skipped. The first tuning improved that only partially.

With the bias compensation now in `TreeLODPolicy`, the target bands are again the authored world distances: `35 / 80 / 140 / 250 m`. This lets LOD2 and the four-vertex prefab impostor participate at their intended distances before the chunk-level far batch takes over.

This is still not a measured vertex reduction. The chunk selection uses distance to chunk AABBs rather than a perfect circle, tree scales vary, foliage is mask-dependent, and CrossFade temporarily draws both adjacent representations. Measure the same seed, view and camera position in Unity before reporting a percentage or an FPS gain.

## Root cause found after the first tuning pass: global LOD Bias

The PC quality asset stores `lodBias = 2` in `ProjectSettings/QualitySettings.asset`. Unity 6.7 documents that values above 1 delay transitions to lower-quality LODs; at a bias of 2, the LOD transition happens at half the normal screen-height threshold, which means the higher-detail representation persists to roughly twice the intended camera distance.

This explains why the authored bands did not behave like the world-metre values in the table:
- Original `50 / 100 / 180 m` bands could behave approximately like `100 / 200 / 360 m`.
- First tuning `35 / 80 / 140 m` could behave approximately like `70 / 160 / 280 m`.
- But individual tree prefabs are replaced by the combined far-impostor representation at about **185.6 m** (2.9 × 64 m). So the original policy could leave many individual trees at LOD0/LOD1 until the representation handoff, and could fail to reach the intended lower mesh LODs.

Unity reference: https://docs.unity.com/en-us/engine/6000.7/manual/unity-editor/editor-settings-reference/comp-manager-group/class-quality-settings

### Correction committed

`TreeLODPolicy.ScreenRelativeHeight` now compensates for the active global `QualitySettings.lodBias` by calculating the threshold at `authoredDistance / lodBias`. Unity then applies its global bias, leaving the intended authored world-distance transition intact. The orthographic helper applies the equivalent compensation to its screen-height threshold.

This compensation is deliberately local to KAVS tree thresholds:
- The project-wide PC `lodBias = 2` is unchanged.
- Unrelated LODGroups in the rest of the world retain their existing quality behavior.
- Both runtime per-tree thresholds and Tree Studio baked fallback thresholds use the same helper.
- Tree Kit BuildRevision has advanced to `2026-12-29-r11` so Tree Studio invalidates the previous baked fingerprint.

Commit:
- `28a97afa3cb24f7e30e5dd40f9b3f665cb386b4a` — `fix(trees): compensate global LOD bias in distance policy`.
- `2551e27a2bc5e8a9e8dfe7b547285014d28354a9` — `chore(trees): invalidate kit after LOD bias correction`.

The nominal tree bands `35 / 80 / 140 / 250 m` now represent actual camera-distance targets under the current PC bias of 2, instead of being silently delayed. This is a source-level correction, not yet a Unity runtime measurement.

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
5. **Replace distant per-tree prefab submission with a batched LOD2/cluster representation only if CPU submission remains high.** The existing far impostor combines trees by Terrain chunk, but individual prefabs remain active until a 2.9-chunk (~185.6 m) threshold. A batched intermediate mesh or instance buffer can preserve exact LOD2 geometry, transforms, colour and silhouette without keeping thousands of independent GameObjects. The current prefab-to-far-impostor handoff should not simply be moved inward without accounting for tree scale and visible LOD transitions.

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
