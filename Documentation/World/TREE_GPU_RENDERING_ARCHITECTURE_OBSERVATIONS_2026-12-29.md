# KAVS Tree Rendering Architecture — Source Observations

**Date:** 2026-12-29  
**Repository:** `popkakill325-collab/KAVS`  
**Branch:** `audit/tree-studio-library-runtime-2026-12-29`  
**Inspected branch HEAD:** `5cc7e822c4cbe3b0c4939e39b6e5d7fbcce38623`  
**Scope:** source/configuration observations only. This commit does not change runtime code, shaders, generated assets, Tree Studio data, or render-pipeline settings.

## 1. Evidence boundary

This is a static repository inspection of the named branch and commit. It is not a Unity Editor, Play Mode, Frame Debugger, Rendering Profiler, GPU capture, or target-hardware acceptance report.

The checked-in settings show that the project is configured for the GPU Resident Drawer. They do **not** prove which KAVS tree renderers are actually drawn by it in a running frame. Runtime coverage, exclusion reasons, actual batching, occlusion behaviour, and performance impact remain to be measured in Unity.

## 2. Runtime ownership and placement

The island forest is owned by the existing terrain streaming path:

1. `InfiniteTerrain.Setup()` captures the runtime kit with `TreeKit.LoadDefault()` from `Resources/KAVSTreeKit/ForestKit/Kit.asset`.
2. The terrain props job emits deterministic `TreeSpawnData` records alongside the existing prop generation. Each record contains chunk-local position, yaw, scale, logical variant, and a stable 64-bit tree ID.
3. Each active Terrain chunk owns one `KAVSTreeChunk`. The chunk stages the new representation and publishes it only after its apply completes.
4. `InfiniteTerrain.PumpTreeSpawnQueue()` spreads individual tree-instantiation work over frames. The current source constants are 24 tree spawn operations per frame, subject to the shared main-thread work budget.

Relevant current settings and contracts:

- Terrain chunk size: 64 m.
- Tree streaming radius: `treeRadius = 6` chunks by default.
- Requested placement spacing: 5.5 m by default; the placement grid is bounded to 13 × 13 cells per chunk to respect the 16-bit props-mesh budget.
- Interactive prefab representation radius: 1.5 chunks, through `InteractiveTreeRadius`.
- Tree density default: 0.8.

The editor-only `KAVSTreeForest` / **Add Test Forest To Scene** path is a separate preview/test-forest facility. It is not the source of the island trees streamed by `InfiniteTerrain`.

## 3. Two runtime representations

### 3.1 Interactive / near representation

Inside the 2.9-chunk near-representation radius (185.6 m for 64 m chunks), `KAVSTreeChunk` creates or reuses individual prefabs from the Tree Kit. The test is based on the nearest point of the chunk AABB to the player/interaction anchor, not the chunk's lower-left coordinate.

Each tree has:

- One root prefab with its own `LODGroup`.
- Separate child MeshRenderers for its LOD meshes.
- `KAVSTreeInfo` with the generated trunk-spine data.
- `ChoppableTree` for hit response, felling, logs, stump and debris.
- Trunk colliders requested only while the owning chunk is in the interactive/collision region.

The current builder defines four LODGroup entries in this order:

| LOD entry | Representation | Generator target | Screen-height transition |
|---|---|---:|---:|
| LOD0 | Full generated bark and foliage mesh | 5,600 tris | 45% |
| LOD1 | Reduced generated mesh | 2,500 tris | 22% |
| LOD2 | Reduced generated mesh | 700 tris | 4% (impostor entry) |
| LOD4 | Eight-view impostor, two-triangle quad | 2 tris | 1.2% (group cull boundary) |

The names deliberately skip LOD3: the last visual entry is named LOD4. `LODGroup.size` is calibrated to `treeHeight * 0.36`; this is a screen-size reference and does not scale the rendered meshes. It preserves the established near-detail handoff around 5–7 m while the lower 4% impostor threshold moves billboard use to the intended distant range. The impostor remains active between 4% and 1.2%; Unity culls the group below the last threshold.

The current builder uses hard LOD transitions: `LODGroup.fadeMode = None`, `animateCrossFading = false`, and `fadeTransitionWidth = 0` for every level. The Cards and Impostor shaders do not compile or call `LODFadeCrossFade` in forward, shadow, depth, or depth-normal passes. This deliberately removes translucent/dithered foliage during LOD handoffs. The builder validates the four visual levels, thresholds, calibrated size, renderer/mesh/material references, and shader assignment.

These are generator target budgets. They are not measurements of the actual visible triangle count in a captured scene.

### 3.2 Far representation

Outside the 2.9-chunk near radius, the same deterministic placements are represented by baked LOD4 impostors rather than individual prefab GameObjects. The serialized world scene currently limits tree placement to `treeRadius = 4` chunks (256 m). The 2.9-chunk switch is deliberately inside that radius so the combined-impostor representation takes over only after the individual LODGroup has already reached its impostor band for normal tree scales.

`KAVSTreeChunk.ApplyFarImpostor()` stages one `CombineInstance` per selected tree. `BuildFarBatch()` combines the source impostor meshes into one dynamic mesh and publishes it through one `MeshFilter` + `MeshRenderer` owned by the Terrain chunk.

The combined mesh keeps the per-tree pivot and yaw in `TEXCOORD2` / UV3. The impostor vertex shader therefore selects the appropriate atlas views around each tree's own pivot, even though all quads share one chunk renderer.

Important consequences:

- Far trees are not thousands of independent GameObjects.
- The far path has one combined impostor renderer per populated Terrain chunk, not one renderer per tree.
- The chunk renderer's bounds cover the aggregated tree extents. The current source adds 1.1 m horizontal and 0.05 m vertical padding for wind deformation.
- Far impostor shadow casting is disabled; the close prefab LODs retain their own shadow settings.
- A far chunk is spatially culled as a combined renderer. The current path does not independently frustum-/occlusion-cull each tree inside that combined mesh.

This far path already addresses renderer-count pressure through CPU-side mesh aggregation. GPU Resident Drawer instancing should not be mistaken for per-tree culling inside this combined mesh.

## 4. Shared materials, shaders, and wind

The normal standing-tree path is deliberately compact in material usage:

- `KAVS/World/Trees/Cards` is the shared near-tree material/shader for bark and foliage meshes.
- `KAVS/World/Trees/Impostor` is the shared far/last-LOD material/shader.
- The builder creates both materials with GPU instancing enabled and shares them across the Tree Kit variants.
- Bark surface layers are packed into a shared `Texture2DArray`; foliage and impostor data use shared atlases.

Both tree shaders contain `#pragma multi_compile_instancing` and include URP's DOTS shader library with `#include_with_pragmas .../DOTS.hlsl`. They also declare `DisableBatching=True` in the SubShader tags. That tag is recorded here as a shader characteristic, **not** as proof that the shaders are excluded from GPU Resident Drawer; the actual Frame Debugger/Profiler result must decide that.

Tree motion is performed in the vertex shaders. `KAVSTreeWind` writes the global `_SPWind` vector; the shader deforms trunk/branch/leaf or impostor vertices. The normal wind path therefore does not require updating every tree Transform every frame.

The chopping path is intentionally different. During felling, `ChoppableTree` applies per-renderer `MaterialPropertyBlock` overrides for cut height and wind changes. The overrides are reset when a pooled tree is configured for reuse. This is a localized interaction state, not a reason to redesign the standing-tree renderer.

## 5. GPU Resident Drawer configuration already present

The current PC render-pipeline assets contain the configuration expected by the Unity 6000.7 URP GPU Resident Drawer workflow:

| Setting | Checked-in value | Observation |
|---|---:|---|
| URP asset `m_GPUResidentDrawerMode` | 1 | Instanced Drawing |
| URP asset `m_UseSRPBatcher` | 1 | SRP Batcher enabled |
| URP asset `m_GPUResidentDrawerEnableOcclusionCullingInCameras` | 1 | GPU occlusion culling enabled for cameras |
| PC Universal Renderer `m_RenderingMode` | 2 | Forward+ |
| Graphics `m_BrgStripping` | 2 | KeepAll |
| URP package in `Packages/manifest.json` | 17.7.0 | Current project package declaration |
| Quality `m_CurrentQuality` | 0 | The checked-in default quality index |
| Quality 0 render-pipeline reference | PC_RPAsset | The PC URP asset is assigned to the active quality entry |

This is a source/configuration finding. It confirms the project has the relevant settings in its checked-in PC configuration; it does not establish that every runtime tree renderer meets the compatibility requirements or appears in a Hybrid Batch Group.

Unity's documented GPU Resident Drawer requirements include a compatible MeshRenderer/material/shader, DOTS-instancing shader support, no MaterialPropertyBlock on participating renderers, and supported Forward+ or Deferred+ rendering. Animated LOD cross-fading is unsupported; static distance-based cross-fading is supported. KAVS already sets `animateCrossFading = false` in the tree prefab builder.

References:

- [Unity 6000.7 — Enable the GPU Resident Drawer in URP](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer)
- [Unity 6000.7 — Make a GameObject compatible with the GPU Resident Drawer](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/make-object-compatible-gpu-rendering)
- [Unity 6000.7 — Analyze the GPU Resident Drawer](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-analyze)
- [Unity 6000.7 — GPU occlusion culling in URP](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/gpu-culling)

## 6. What the current configuration means for KAVS

### Near trees are the main GPU Resident Drawer candidate

The interactive representation has many separate MeshRenderers, repeated Mesh/Material combinations, static LOD cross-fading, and shared materials. That is the part of the tree system where GPU Resident Drawer coverage can materially reduce CPU-side draw submission work.

However, shader includes and URP settings alone do not prove compatibility. A real capture must establish:

- Which standing-tree LOD renderers appear in the GPU Resident Drawer coverage count.
- Whether any renderer is excluded because of shader/material compatibility, probe configuration, a MaterialPropertyBlock, or another reason.
- Whether all intended LOD passes are represented correctly.
- What happens to a tree while it is being felled and its renderers receive MaterialPropertyBlocks.

### Far trees already have a different optimization

A far chunk's entire impostor forest is already one combined mesh and one renderer. Since the combined mesh is unique to that chunk, there is no per-tree repeated-Mesh instancing opportunity for the GPU Resident Drawer to recover there. The primary far-path questions are combined-mesh bounds, per-chunk culling granularity, overdraw, and rebuild/upload cost.

### No second tree renderer is justified by source inspection alone

The inspected tree runtime path contains no tree-owned Compute Shader and no custom `Graphics.DrawMeshInstancedIndirect` / `Graphics.RenderMeshIndirect` renderer. The existing architecture is:

- Burst/job-driven deterministic placement.
- Unity prefab + LODGroup for interactive trees.
- CPU-combined impostor mesh per far Terrain chunk.
- URP GPU Resident Drawer configured for eligible MeshRenderers.
- Vertex-shader wind and impostor view selection.

A second custom GPU culling/indirect-rendering system would duplicate part of this design and introduce another owner for visibility, LOD, material compatibility, bounds, and representation changes. It should not be started unless profiling identifies a concrete limitation that the current URP path cannot solve.

## 7. Bounds and wind checks still required

Three source-level checks remain for runtime validation:

1. Near generated meshes call `RecalculateBounds()` and then expand the result by `(cardReach + 0.6f) * 2`. Foliage-card corners are expanded in the vertex shader and wind also deforms vertices. Validate that the current margin prevents camera-edge/shadow popping at the project's highest supported wind settings and smallest tree scales. Palm fronds use solid geometry rather than the standard card path and should be included in the test.
2. Far impostor bounds explicitly add 1.1 m horizontal and 0.05 m vertical padding. Validate the margin against the maximum supported global wind and material wind amount for all seven species, including the billboard's view changes.
3. Tree placement used the continuous `WorldField.Height`, while Unity Terrain renders its sampled 65×65 heightmap with interpolation. The runtime tree apply queue now samples `TerrainData.GetInterpolatedHeight` for each spawn before publishing either the near prefab or far impostor, so the tree pivot follows the rendered surface rather than a different analytic height. Confirm that slopes, all species, and far billboard pivots now sit correctly in Play Mode.

Do not enlarge every tree's bounds indiscriminately: excessive bounds reduce culling efficiency. Change a margin only after a reproducible culling pop is captured.

## 8. Runtime verification plan

Use the real island scene and the active PC quality level. Keep seed, tree density, spacing, camera path, resolution, quality, wind, and scene state identical between captures.

1. **Configuration sanity:** confirm the active URP asset is PC_RPAsset, GPU Resident Drawer is set to Instanced Drawing, SRP Batcher is enabled, the active Universal Renderer is Forward+, and BRG variants are kept.
2. **Rendering Profiler:** capture representative frames after the forest has streamed in. Record GRD coverage, excluded renderer count/reasons, GRD pipeline timings, batches, SetPass calls, CPU main-thread time, GPU frame time, vertices and triangles.
3. **Frame Debugger:** inspect Hybrid Batch Group events and the GRD Exclusion Cause for tree draws. Check LOD0/LOD1/LOD2 child renderers separately; do not infer coverage from the parent prefab.
4. **Rendering Debugger:** use Batching Type to distinguish GPU Resident Drawer, SRP Batcher, and unbatched renderers. Confirm actual events in Frame Debugger rather than relying only on predicted colours.
5. **Near/far boundary:** walk and rotate around the 2.9-chunk AABB-distance transition. Confirm the individual prefab LOD4 and the far combined impostor produce the same silhouette and pivot, with no gaps, duplicates, or sudden representation change.
6. **Occlusion and frustum:** look through dense canopy and around terrain/rock occluders. Confirm near trees are culled at useful granularity and far chunks are not drawn unnecessarily when outside the view.
7. **Wind and palms:** test all seven species at default and maximum supported wind, including silhouette edges and shadow passes.
8. **Felling:** chop a near tree, observe the temporary MaterialPropertyBlock state, complete felling, then allow the pooled/reused tree to return. Confirm the normal standing renderer path recovers and trunk colliders remain correct.
9. **Controlled comparison:** capture the same scenario with GPU Resident Drawer enabled and disabled as a diagnostic baseline only. Compare CPU and GPU frame time; do not assume that fewer draw calls automatically reduce GPU time.

The Unity 6000.7 Rendering Profiler's GPU Resident Drawer section reports coverage, exclusion reasons, and pipeline time. Frame Debugger events report `Hybrid Batch Group` and the exclusion cause. These are the authoritative next observations; static code review cannot replace them.

## 9. Active Tree Kit compatibility note

At the inspected branch HEAD, `Assets/Game/World/Trees/Resources/KAVSTreeKit/ForestKit/Kit.asset` contains 14 serialized prefab entries and does not serialize the current entry-layout version field. The runtime `TreeKit.TryResolveEntryIndex()` retains a compatibility mapping from the current eight logical slots to the legacy 14-entry layout.

The current logical layout is eight slots: one each for Oak, Birch, Pine, Spruce, Acacia, and Sakura, plus two Palm variants. Do not equate the eight-slot logical contract with proof that the stable Resources Kit has already been rebaked into eight physical entries. The README's documented Tree Studio **BAKE & APPLY ACTIVE SET** workflow is still the authoritative way to generate and activate the compact set.

No Kit, prefab, mesh, material, texture, Library, or generated build was modified by this observations commit.

## 10. Decision

Keep the existing KAVS tree architecture. The next engineering task should be a measured GPU Resident Drawer coverage/exclusion audit in Unity, followed by targeted corrections only where the capture proves a real problem. Do not add a parallel Compute/Indirect tree renderer, reduce foliage quality, widen all bounds, or rewrite tree placement as a speculative optimization.
