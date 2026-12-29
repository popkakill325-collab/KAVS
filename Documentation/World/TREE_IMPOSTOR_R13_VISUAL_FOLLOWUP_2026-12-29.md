# Tree Impostor r13 — Visual Follow-up and Deferred Work

**Date:** 2026-12-29  
**Branch:** `work/tree-impostor-r13-visual-followup-2026-12-29`  
**Parent branch:** `work/tree-impostor-r13-followup-2026-12-29`  
**Parent commit:** `87c87d017707a61896a2c58ea64a55617d150bde`  
**Scope:** documentation-only follow-up. No runtime, shader, prefab, Tree Kit, GRD or terrain code is changed in this commit.

## 1. Why this branch exists

This branch preserves the current r13 tree optimization work as a stable base and records the remaining work separately. The previous pass reduced avoidable CPU-side work and validated the serialized LOD mesh budgets, but it did not complete the medium-distance renderer redesign or a Unity visual/performance validation pass.

This branch is not a claim that the remaining visual problem is solved. It is a hand-off/checkpoint for the unfinished work and the latest visual feedback.

## 2. Latest user-observed visual feedback — not yet reproduced by a capture

The project owner reports the following while looking at the current streamed forest:

- Far tree image representations still appear too high / appear to float above their intended ground contact or anchor. Their visual placement should sit down toward the lower/base part of the tree image and align with the tree's ground position. The result currently reads as floating imagery rather than a tree whose base is planted in the terrain.
- During streaming, LODs now appear to arrive/change gradually and relatively smoothly. This is a positive visual observation, but it has not yet been recorded as a video or verified in Play Mode by this audit.
- It is not currently clear from appearance alone whether the distant representation being observed is a true atlas impostor image or the 700-triangle mesh LOD. The owner also cannot currently provide a controlled performance capture, so FPS and vertex-cost conclusions remain open.

These are user observations, not independently reproduced defects. Do not silently convert them into a confirmed shader or pivot root cause.

### Important distinction: 700 triangles is not the impostor

The active Tree Kit has these serialized geometry levels:

| Level | Representation | Geometry |
|---|---|---:|
| LOD0 | Full tree mesh | 5,599–5,600 triangles |
| LOD1 | Reduced tree mesh | 2,498–2,500 triangles |
| LOD2 | Reduced tree mesh | **700 triangles** |
| LOD4 | Atlas impostor quad | **2 triangles / 4 vertices** |

Therefore:
- A representation at 700 triangles is still mesh geometry, not a single flat poster.
- The actual LOD4 impostor is a two-triangle quad sampling the eight-view impostor atlas.
- Unity's LOD CrossFade can make the switch look gradual because adjacent representations overlap/blend during the transition. A smooth transition does not establish which representation is visible at a given moment.
- A tree that appears like a flat image may be LOD4, but the same visual impression can be produced by a low-detail mesh at a particular distance/angle. The exact active renderer must be identified before changing the LOD thresholds or atlas.

## 3. Deferred implementation plan — not completed

The next significant performance step remains a custom chunk/sector medium-distance instanced tree renderer. It must reduce the number of individual tree GameObjects and LODGroups; merely reducing triangle budgets further or moving the current chunk threshold is not an adequate replacement.

### Phase A — establish a reproducible visual baseline

1. Capture the affected tree from a fixed camera position and angle while standing still.
2. Repeat while moving across a chunk publication boundary and while rotating the camera.
3. Identify the exact active level at the affected distance: LOD2 mesh (700 tris), prefab LOD4 atlas impostor (2 tris), or the combined far-impostor chunk mesh.
4. Use Frame Debugger / Rendering Profiler and a temporary editor-only diagnostic if needed to identify the renderer, mesh, material, tree ID, chunk ID, pivot, and active representation.
5. Record whether the visual offset is constant per species, per prefab, per instance scale, per chunk, or only during the representation handoff.

Do not infer the active representation from its visual appearance alone.

### Phase B — fix impostor anchoring and placement

Inspect the complete transform contract before changing assets:

- Source impostor mesh pivot and local bounds.
- Tree root / ground-contact position and scale.
- Per-tree pivot and yaw metadata stored in UV channel 2 / TEXCOORD2.
- The combined-mesh transform and per-tree world-space placement.
- Camera-facing reconstruction and any shader-side height/width offset.
- Wind displacement and bounds padding.

The visible bottom/base of the impostor must correspond to the same ground-contact point as the source tree. Correct the data or transform that causes the offset; do not use a larger renderer bounds as a substitute for moving incorrectly placed geometry. Bounds control culling, not the actual billboard position.

Validate all eight active Tree Kit entries and multiple instance scales. Include ground contact on uneven terrain and chunk edges. Preserve the existing atlas, species silhouettes, yaw, scale, and wind unless a test demonstrates that one of those contracts is itself wrong.

### Phase C — custom medium-distance instanced renderer

Keep the existing authored mesh chain and replace the large population of medium-distance individual tree GameObjects with per-chunk/per-sector instanced submissions.

Proposed representation bands to evaluate, not yet implemented:

| Approximate player distance | Intended representation |
|---|---|
| 0–20 m | Individual interactive tree GameObject |
| 20–35 m | Instanced LOD0 |
| 35–80 m | Instanced LOD1 |
| 80–140 m | Instanced LOD2 |
| 140–180 m | Instanced impostor / LOD4 |
| 180–190 m | Existing chunk-level representation handoff with hysteresis |
| Beyond 190 m | Existing combined far-impostor representation |

The 20 m enter / 24 m exit interaction bubble is a candidate for testing, not an accepted final setting. Keep ChoppableTree, colliders and interaction components only where interaction is actually needed. The medium/far visual population should not require one LODGroup and gameplay component hierarchy per tree.

Implementation constraints:

- Preserve exact instance transform, yaw, scale, species, palette and stable tree ID.
- Preserve child-renderer-to-root transforms when baking instance matrices.
- Preserve the correct wind origin/phase for each tree; do not make all instances share an incorrect world-space pivot.
- Calculate correct per-instance or conservative per-batch bounds, including shader deformation.
- Retain frustum and occlusion behaviour without dropping off-screen shadow casters incorrectly.
- Respect the supported instance-count limits and split large populations into deterministic batches.
- Keep the existing LOD fade behaviour or replace it with an equally controlled transition. No hard pop to hide cost.
- Ensure that one tree ID has exactly one published visual owner at a time (except for the intentional, bounded cross-fade window).
- Keep falling/felled trees out of the static instanced and far-impostor batches.
- Validate on chunk boundaries, during rapid movement, camera rotation, and publication/cancellation of staged chunks.

### Phase D — GPU Resident Drawer (GRD) publication contract

The staging/publication split is mandatory:

1. Do not activate, register, unregister, or otherwise mutate GRD participation while building/staging an unpublished chunk.
2. Complete tree data, renderer data, bounds, representation ownership and chunk state first.
3. Publish the chunk atomically.
4. Only after publication, perform the required GRD activation/update.
5. On cancellation or failed staging, discard the staged data without exposing a partial chunk or perturbing the currently published GRD state.

Keep GRD publication/update separate from chunk staging. Do not move activation earlier as a shortcut. Verify the exact Unity API/runtime behaviour before deciding which post-publication operation is required.

### Phase E — performance and visual acceptance

Use the same world seed, PC preset, camera/FOV, camera path and view for before/after captures.

Capture at least:
- Standing still in a dense forest.
- Moving across a chunk boundary.
- Rotating the camera through a forest.
- A transition through LOD0 → LOD1 → LOD2 → LOD4.
- The individual-to-instanced and instanced-to-far chunk handoffs.
- A tree falling/chopping while the surrounding forest streams.

Record CPU main-thread/render-thread time, GPU frame time, draw calls/batches, vertices/triangles, active GameObjects/LODGroups, GRD coverage/exclusion reasons, allocations and publication spikes. Report the steady-state and transition-frame results separately.

No percentage FPS gain, including a 100x claim, is accepted without matched captures. Do not reduce canopy density, crown size, shadow quality, or forest population merely to manufacture a lower counter.

## 4. Existing work that is already in the parent branch

The parent branch includes the following source changes and static checks:

- Stable tree-ID dictionary lookup instead of a linear Slot scan.
- Per-variant reusable Slot stacks instead of scanning the entire Slot list for reusable instances.
- Reusable far-combine staging scratch data, stable-ID alignment checks, and filtering of falling/felled trees before far-batch publication.
- Runtime LOD size compensation without per-tree `GetLODs()`, `SetLODs()`, or temporary LOD arrays.
- 180 m enter / 190 m exit hysteresis for chunk-level individual-tree representation.
- Tree Cards and Impostor shader texture-fetch reductions while retaining the existing blend path.
- Tree Kit builder reuse of generated LOD0 data for metadata and validation of LOD0–LOD2 budgets plus the two-triangle impostor.
- Static audit of the chopping runtime: no persistent per-tree `Update` / `LateUpdate` / `FixedUpdate` loop was found in the inspected components.

The active eight-entry Tree Kit's serialized mesh budgets were checked. The runtime formula was numerically tested over 108 scale/FOV/LOD-bias combinations. These are asset/source/formula checks, not Unity Play Mode results.

## 5. Explicitly not completed / not verified

- Custom medium-distance instanced renderer: **not implemented**.
- Moving interaction components into a small near-player bubble: **not implemented**.
- Fixing the reported high/floating impostor placement: **not implemented; root cause not yet isolated**.
- Proving whether the representation seen by the owner is LOD2 (700-triangle mesh), prefab LOD4 (two-triangle atlas quad), or the combined far-impostor mesh: **not yet done**.
- Unity Editor compile/import and Player build: **not run in this audit**.
- Play Mode visual sweep and streaming-boundary validation: **not run**.
- Frame Debugger / Rendering Profiler / GPU timing / matched FPS A/B / memory capture: **not performed**.
- GRD post-publication activation behaviour under the proposed instanced renderer: **not implemented or validated**.

Do not describe any of these items as finished.

## 6. Working rules for the next implementation pass

- Keep `main` untouched. Continue only on this follow-up branch or a child branch.
- Do not rewrite the Tree Kit, canopy meshes, atlas or shader appearance before the visual baseline identifies the actual failure.
- Preserve the 5,600 / 2,500 / 700 / 2 triangle geometry budgets until visual and profiler data justify a specific change.
- Do not trade away dense canopy coverage to make distant trees cheaper.
- Keep chunk staging isolated from publication and GRD mutation.
- Make small, reviewable commits and update this document with measured evidence, exact commit IDs and unresolved issues.
- If the required Unity capture cannot be obtained yet, continue with source-level preparation only and label it as such. Do not fabricate runtime validation.

## 7. Parent references

- Parent branch: `work/tree-impostor-r13-followup-2026-12-29`
- Parent commit: `87c87d017707a61896a2c58ea64a55617d150bde`
- Architecture audit: `Documentation/World/TREE_STREAMING_RENDERER_ARCHITECTURE_AUDIT_2026-12-29.md`
- LOD working checkpoint: `Documentation/World/TREE_LOD_RUNTIME_WORKING_CHECKPOINT_2026-12-29.md`
- Vertex budget report: `Documentation/World/TREE_VERTEX_BUDGET_OPTIMIZATION_2026-12-29.md`
