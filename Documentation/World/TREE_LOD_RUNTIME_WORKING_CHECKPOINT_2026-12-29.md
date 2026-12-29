# Tree LOD Runtime — Working Checkpoint (2026-12-29)

## Purpose

This branch isolates the next Tree Runtime investigation. The current task is not to redesign tree meshes or reduce foliage quality. It is to make the runtime choose the correct representation for each tree, at the correct world-space distance, with stable ownership and no visible duplicate or floating impostors.

The user-reported symptoms to reproduce and investigate are:

- Far impostors appear to overlap ordinary tree instances or appear in places where they are not visually needed.
- Some impostors appear to float above the terrain.
- Trees change representation abruptly while the camera turns or the player moves.
- The visible forest appears to contain species that do not belong to the local biome.
- The reported scene has roughly 450–500 Draw Calls, compared with an earlier observation around 300. These are user-observed figures, not a profiler capture from this repository session; attribution to trees is not yet established.

Do not change tree crown geometry, atlas appearance, materials, or species models as a first response to these runtime symptoms.

## Branch and source checkpoint

- Repository: `popkakill325-collab/KAVS`
- Working branch: `work/tree-lods-2026-12-29`
- Branch base: `audit/tree-studio-library-runtime-2026-12-29`
- Exact base commit: `b125d70f6877f4f64c696bcec98ed16db1073117`
- The source branch was compared against that exact SHA and reported identical before the new branch was created.
- At checkpoint creation, `main` was at `a9e672b480334fd177dcbfd9823d19295e66ee16`. The tree audit branch was one commit behind main and 119 commits ahead in the GitHub compare result. This new branch intentionally preserves the tree-audit HEAD; no merge, rebase, or main update was performed.
- `main` and the source audit branch remain untouched.

## User target: world-space distance policy

The desired visual bands are:

| Player-to-tree distance | Intended representation |
| --- | --- |
| 0–50 m | Highest-quality full tree |
| 50–100 m | Mid LOD, approximately 2,000 triangles |
| 100–180 m | Far mesh LOD, approximately 700 triangles |
| 180–250 m | Impostor, with atmospheric fog integration |
| Beyond 250 m | Culled / hidden by the world-distance limit |

These are target distances, not yet implemented or runtime-validated settings. The final controller must use a single authoritative distance policy and avoid competing independent thresholds in `LODGroup`, terrain streaming, and impostor batching.

Transitions must be visually continuous. Unity's standard LOD cross-fade is a screen-space representation blend; it does not morph one mesh's vertices into another mesh. Any actual geometry morph would require a compatible topology/vertex correspondence or a separate deliberate technique. Do not describe a dissolve as geometric movement.

## Confirmed source observations

### 1. Prefab LOD setup is screen-relative and cross-faded

In `Assets/Game/World/Trees/Editor/TreeKitBuilder.cs` and `TreeSpawnData.cs`:

- Generated levels are `LOD0`, `LOD1`, `LOD2`, and `LOD4` (the last is the impostor).
- Transition thresholds are derived from `TreeLODPolicy` distances (35 / 80 / 140 / 250 m), tree height, the calibrated `LODGroup.size`, camera FOV and `QualitySettings.lodBias`. They are not fixed serialized screen-height constants shared by every species.
- Generated groups use `LODFadeMode.CrossFade` with `TreeLODPolicy.CrossFadeWidth` (0.12), and runtime `ApplyDistanceLodPolicy` recalculates thresholds for the active camera and instance scale.
- `LODGroup.size` is based on tree height multiplied by `0.36`, with the reference point at half the tree height.

The prefab LOD chain is screen-relative; the chunk-level switch between prefab trees and combined far impostors is a separate decision. This distinction matters when diagnosing a LOD4 billboard seen among ordinary trees.

### 2. Individual trees and combined impostors are selected per Terrain chunk

In `Assets/Game/World/Terrain/Runtime/InfiniteTerrain.cs`:

- At the original checkpoint, `IsIndividualTreesWanted` used a fixed 2.9-chunk (185.6 m) threshold; this value is historical and has been superseded.
- It measures the nearest distance to a Terrain chunk's XZ AABB, not the chunk origin.
- The whole Terrain chunk selects either individual prefab trees or one combined far-impostor mesh.
- This remains a chunk-granular handoff, not an independently evaluated radial band for every tree.

The fixed threshold has since been replaced by 180 m enter / 190 m exit hysteresis. The chunk-granular limitation remains: a whole 64 m chunk changes representation together. This does not provide the requested per-tree concentric distance policy, but prevents repeated mode rebuilds around one boundary.

The public source default for `treeRadius` is 6 chunks. Scene overrides and the effective runtime value must be inspected separately before treating that default as the active game setting.

### 3. Far impostors are combined into one mesh per chunk

In `Assets/Game/World/Trees/Chopping/Runtime/KAVSTreeChunk.cs`:

- Far tree quads are combined into a chunk-level mesh.
- Per-tree pivot XYZ and yaw are written to UV channel 2 / TEXCOORD2 for shader-side billboard reconstruction.
- CPU bounds are accumulated per tree from the source impostor mesh bounds, scale, and wind padding; the combined mesh receives the accumulated bounds.
- The far renderer disables shadow casting.
- A staged mesh is built before swapping the published mesh reference, with restoration of renderer state if the build throws.

The existence of a bounds calculation does not prove that the bounds match the final shader deformation, terrain coordinates, camera-facing width, or every supported tree scale. Those contracts still require direct verification.

### 4. Species selection needs a separate biome audit

`ForestLayout.Generate` is a deterministic grove-based layout helper with hand-authored species regions and a 10% random species substitution. It is not sufficient evidence of how the streamed game world chooses species.

The streamed terrain path uses `BuildPropsJob`; its actual species/biome selection and active-kit filtering must be traced before changing it. Do not assume the demo forest helper controls the streamed world, and do not remove species globally to hide a biome-selection bug.

### 5. Draw-call attribution is not established

The user's reported 450–500 Draw Calls are recorded as a symptom, not as a verified tree-only count. The far representation is combined per Terrain chunk, while the near representation contains individual prefab renderers. The actual contribution depends on visible chunks, active LODs, material/shader passes, shadows, SRP batching, and instancing.

Before changing batching or reducing the number of tree species, capture Frame Debugger / Profiler evidence and identify which renderers and passes contribute to the count.

## Investigation order

1. Trace the streamed tree spawn data from `BuildPropsJob` through the tree chunk publication path. Establish whether positions are chunk-local or world-space at every handoff.
2. Trace the near/far ownership transition and prove that one tree ID cannot be published simultaneously as both a live prefab and a far impostor.
3. Verify terrain grounding: sampled Terrain height, chunk transform, spawn Y, prefab pivot, impostor mesh pivot, and shader reconstruction must use one coordinate convention.
4. Verify impostor CPU bounds against the actual vertex shader's camera-facing and wind displacement. Check frustum and occlusion culling behavior.
5. Audit the streamed species-selection path against the biome data. Keep the existing canonical species models; only change selection rules when the actual mismatch is proven.
6. Measure Draw Calls with Frame Debugger and Profiler before changing renderer architecture.
7. Design one shared world-distance policy for the requested 0–50 / 50–100 / 100–180 / 180–250 / >250 m bands. Define chunk streaming as residency, not as the visual LOD decision.
8. Add hysteresis and an overlap window for representation handoff so small player/camera movement cannot toggle the same tree repeatedly.
9. Add shader-compatible cross-fade only after all relevant passes and the URP LOD Cross Fade setting have been audited. Also evaluate eight-view atlas angular popping separately; LOD cross-fade does not solve view-selection popping.

## Change and validation rules

- Preserve current tree geometry, dense crowns, textures, and visual identity unless a demonstrated defect requires a narrowly scoped asset fix.
- Do not use triangle count reduction as a substitute for solving ownership, distance, biome, or bounds bugs.
- Do not globally enable cross-fade without checking every relevant tree shader pass and URP renderer configuration.
- Do not use `QualitySettings.lodBias` as a replacement for a fixed-distance policy.
- Keep source changes small and commit each coherent fix with a corresponding documentation update.
- Report source inspection, static tests, CI, Unity compilation, Play Mode, Frame Debugger, and Profiler as separate validation levels. Never claim Unity runtime validation unless it was actually performed.
- Do not merge this branch or alter other branches without explicit instruction.

## Validation status at checkpoint

- Branch creation and base identity: confirmed through GitHub branch/compare operations.
- Source inspection: partial; the files and code regions listed above were fetched and reviewed.
- Runtime reproduction: not performed in this repository session.
- Unity compilation / Play Mode: not performed.
- Frame Debugger / Profiler capture: not available.
- No runtime source, scene, prefab, mesh, material, or shader changes are included in this checkpoint commit.


## Follow-up audit findings — streamed species selection

A follow-up trace from `InfiniteTerrain.ScheduleProps` into `Assets/Game/World/Terrain/Runtime/ChunkJobs.cs` confirmed that the streamed forest does not use `ForestLayout.Generate`. The streamed placement path is `BuildPropsJob`.

The current streamed species decision is a set of height/moisture thresholds and random weights, not a discrete biome-to-species lookup:

- Humid coastal belt: palms can be selected with a 22% random threshold when the local moisture test is met.
- Above 40 m: spruce or pine.
- Below that, dry moisture: acacia or understorey bush.
- Above 24 m: pine or spruce.
- Moist areas above 0.35: sakura, oak, birch, or bush.
- Remaining eligible areas: oak, birch, pine, or bush.

This explains why the runtime can legitimately emit multiple species within one broad region even though it has height/moisture rules. It does **not** prove the precise cause of the user's observed scene composition, because the actual terrain palette, moisture field, active kit mask, and scene seed still need to be evaluated together.

The next biome pass should replace or refine the random threshold selection with an explicit, deterministic species suitability policy driven by the project's actual biome classification (if one exists) or a documented climate/height region model. It must preserve per-cell stable IDs so chopping persistence and near/far representation swaps remain deterministic. Do not patch this by globally disabling species.

## Follow-up audit findings — ownership and transition

The streamed job emits the same `TreeSpawnData` record format for both near and far representations. The record stores local chunk coordinates `x/y/z`, a stable ID derived from world cell coordinates and seed, a canonical kit variant, yaw, and scale.

`KAVSTreeChunk` stages either individual prefab slots or a combined far impostor batch according to the chunk mode. The code has a publication/commit path intended to keep the previous representation visible while a replacement is staged. This is a useful basis for a safe handoff, but it does not yet establish per-tree distance ownership: the current choice is still made for the whole Terrain chunk.

The shader reconstructs each far quad around its per-tree pivot in the vertex stage. The CPU bounds code includes horizontal wind padding and vertical padding, but the exact vertex reconstruction and coordinate-space contract must be compared against the chunk transform before changing the bounds formula. Floating impostors remain an open defect, not a diagnosed root cause.

## Next concrete source checks

- Inspect the remainder of `KAVSTreeChunk.CompleteApply` and abort/cleanup paths to prove the old renderer is disabled only after the new representation is fully published.
- Inspect `KAVSTreeImpostor.shader` vertex reconstruction from pivot to world position, including camera-facing basis and wind.
- Inspect `TreeSpawnData` declaration and the Terrain chunk transform setup to prove the local-to-world coordinate contract.
- Inspect the active `TreeKit` mask and the current `GameWorld` scene values before altering species weights or tree radius.


## Scene and active-kit configuration confirmed

The checked-in `Assets/Game/Scenes/GameWorld.unity` currently serializes:

- `treeRadius: 4` (four 64 m chunks; this is a chunk-grid radius, not an exact 256 m circular cutoff).
- `treeSpacing: 5.5`.
- `treeDensity: 0.8`.
- `viewRadius: 22` for Terrain streaming.

The active `ForestKit/Kit.asset` has `activeSpeciesMask: 127`, which enables all seven defined species (`Oak`, `Birch`, `Pine`, `Spruce`, `Acacia`, `Sakura`, `Palm`). Therefore the active Kit does not restrict the streamed generator to a subset of species. Combined with the height/moisture probability rules above, the runtime is currently configured to allow the full species set across the generated world.

This is a concrete contributor to the user's biome-composition complaint: the selection algorithm is climate-heuristic rather than biome-locked, and the active Kit permits every species. The correct fix belongs in the placement policy, not in deleting canonical tree assets or arbitrarily shrinking the active Kit.

## LOD interpretation — two distinct impostor paths

There are two different impostor mechanisms in the current runtime:

1. **Per-tree prefab LOD4:** every generated prefab includes the baked impostor as its fourth `LODGroup` level. It is selected by that prefab's screen-relative LOD chain and is bounded by the impostor material's `_MaxViewDistance`.
2. **Combined far chunk impostor:** a Terrain chunk changes from individual prefab trees to the combined impostor through the AABB hysteresis handoff: a far chunk re-enters individual mode at 180 m, and a published individual chunk exits it at 190 m. The combined mesh reuses the LOD4 mesh, atlas and shader from the active Tree Kit.

Seeing a billboard within the individual-tree radius can therefore be the prefab's own LOD4; it does not, by itself, prove that the combined far batch overlaps the near representation. Both paths share the same baked projection contract, so a defect in the baker affects both.

The current scene's `treeRadius: 4` is a chunk-grid props-residency radius. The current near/far visual handoff is a separate 180 / 190 m nearest-AABB hysteresis test. Residency, collision/interaction and visual representation therefore remain separate policies; only the near/far mode now has hysteresis.


## Confirmed floating-impostor root cause and source fix (r13)

### Root cause

The two impostor paths share the same baked LOD4 mesh and atlas:

- `TreeKitBuilder` bakes `ImpostorBaker.Bake(LOD0)` and creates the per-tree `LOD4` quad from the returned `ImpostorFrame`.
- `KAVSTreeChunk.BuildFarAssetCache` takes that same LOD4 mesh from the prefab, and the combined far batch writes its per-tree pivot into TEXCOORD2.
- `KAVSTreeImpostor.shader` constructs an upright billboard: its right vector has Y = 0 and its vertical vertex coordinate is `input.positionOS.y`. Runtime reconstruction rotates only around world Y; it does not pitch the billboard.

Before this fix, `ImpostorBaker.Elevation` was 10 degrees. The baker projected vertices with `dot(position, viewUp) + uv.w`, where the pitched view-up vector contains a horizontal component. Horizontal depth was therefore folded into the atlas's vertical coordinate. The runtime then mapped that image onto a strictly upright billboard with one shared base pivot. The image baseline consequently shifted between azimuth views relative to the tree root, which makes the impostor silhouette appear to hover or bob as the camera direction changes. This is a projection-space mismatch, not a Terrain sample or tree-spawn Y offset.

A checked-in r12 Oak sample supports the diagnosis: its tree data height is 9.5655 m, while its LOD4 mesh local AABB is centred at Y = 5.500134 m with Y extent 6.0087485 m (approximately -0.5086 to 11.5089 m, a 12.0175 m vertical envelope). The pitched projection expands the vertical frame beyond the source tree's vertical extent. This asset measurement is static evidence from the committed r12 bake, not a Play Mode measurement.

### Fix

- `ImpostorBaker.Elevation` is now 0 degrees. All eight atlas views are level around the tree's vertical axis, matching the runtime yaw-only billboard basis. Each azimuth therefore shares the same world-up projection and root-relative vertical frame.
- `TreeKitBuilder.BuildRevision` is now `2026-12-29-r13`. This invalidates the r12 Active Set fingerprint so Tree Studio cannot treat the old tilted atlas/LOD4 meshes as current.
- No LOD0–LOD2 geometry, crown generation, tree density, species selection, near/far distance thresholds, Terrain placement, GRD or collision code was changed for this fix.

### Required asset rebuild

The r13 source revision and regenerated Active Kit are present in the subsequent user commit `220` (the current Active Kit points to `Build_20261229_144435_373_f36bec92`). The latest follow-up changes do not alter baked mesh topology or material contracts, so they do not require another Tree Studio bake. Restart Play Mode/world setup after Unity has imported the current branch so the runtime captures the Active Kit. The original r12 impostor meshes are no longer the active Kit generation.

### Validation boundary

Source inspection confirms that both prefab LOD4 and the combined far batch consume the same baked LOD4 data, and the shader's runtime billboard is upright/yaw-only. The r13 source revision and bake-angle change are committed. Unity asset regeneration, shader/material import, Play Mode, the eight-direction grounding comparison, Frame Debugger and Profiler have **not** been run here. The runtime visual fix is therefore pending the r13 bake and in-Editor acceptance; no claim is made that the floating is already visually eliminated in the current r12 assets.


## Follow-up — tree runtime correctness and performance pass (2026-12-29)

**Branch:** `work/tree-impostor-r13-followup-2026-12-29`  
**Starting point:** user commit `55c9deb81f87dc5d9fc7e028819b6274286766fa` (`220`, updated r13 Tree Kit).

### Confirmed active mesh budgets

The eight prefabs referenced by the active Resources Kit were inspected from the serialized Unity mesh assets. Their actual index counts are inside the generator contract:

| Level | Target | Observed active range | Representation |
| --- | ---: | ---: | --- |
| LOD0 | 5,500 tris | 5,599–5,600 | Full generated tree |
| LOD1 | 2,500 tris | 2,498–2,500 | Mid mesh |
| LOD2 | 700 tris | 700 | Reduced mesh |
| LOD4 | 2 tris | 2 | Four-vertex impostor |

LOD0 vertex counts across the eight active variants are approximately 7.2k–10.5k per tree. A 5,600-triangle tree can therefore account for around 9.7k vertices (Oak); triangle count is not a substitute for the vertex counter. No crown geometry, placement density or foliage-card count was reduced in this pass.

### Implemented runtime changes

1. `KAVSTreeChunk` now indexes slots by stable world-tree ID. Lookup of an already materialised tree no longer walks the whole slot list; identity changes update the dictionary with reference checks so a pooled slot cannot remove another slot's mapping. Free roots are held in per-variant stacks, so `FindReusable` no longer scans the complete Slot list; a per-slot membership flag prevents duplicate pushes, and the stacks are invalidated when the active Tree Kit changes.
2. The far-impostor staging path reuses its `CombineInstance[]` scratch array instead of allocating `_farCombine.ToArray()` for every published batch. Per-tree IDs are tracked alongside combine records and pivot data; alignment is checked before mesh publication.
3. A far batch is filtered immediately before publication against the current falling/felled tree IDs. A live falling prefab is not added again as a far impostor. The in-place compaction preserves the parallel order of combine records, IDs and per-vertex pivot data.
4. Chunk representation uses AABB distance with 180 m enter / 190 m exit hysteresis. The previously published representation remains the hysteresis owner while a replacement is staged; this avoids rebuilding the same chunk repeatedly near one threshold. The handoff remains chunk-level, not per-tree.
5. Runtime per-tree LOD setup no longer copies `LOD[]`, allocates a four-distance array, calls `GetLODs()` and `SetLODs()` for every tree. The prefab's four baked thresholds remain fixed. A slot stores its original local `LODGroup.size`; the staged instance changes only that scalar to compensate for instance scale, camera FOV and LOD bias.
6. Tree Cards now sample the leaf atlas only for painted foliage and the bark texture array only for bark. Palm solid foliage remains on its existing non-atlas path. Cross-fade, alpha cutoff, crown geometry, wind and lighting are unchanged.
7. The impostor shader fetches one albedo view outside the narrow existing angular cross-blend interval, and both views only inside it. The original 16% transition band and alpha coverage are preserved.
8. Tree Kit baking reuses the LOD0 mesh already generated for the variant when extracting crown colour metadata. It no longer generates the same LOD0 canopy a second time for that metadata pass.
9. `ValidateBakedKit` rejects mesh budgets outside the actual LOD0–LOD2 generator ranges and rejects an LOD4 that is not exactly two triangles / four vertices.

### LOD-distance calibration

The checked-in GameWorld camera uses FOV 60° and PC Quality Settings uses `lodBias = 2`. The active eight prefab assets were checked: their baked thresholds resolve to 35 / 80 / 140 / 250 m under those settings.

The runtime compensation has the same algebraic form: keep the baked threshold, and scale only local `LODGroup.size` by inverse instance scale and by the runtime/reference FOV and baked/runtime LOD-bias ratios. A numerical check covered 108 combinations of instance scales 0.8 / 1.0 / 1.5, FOV 60° / 75° / 90°, bias 0.5 / 2 / 4 and all four transition distances. Maximum calculated distance error was below 1e-10 m. This is a formula check; Unity's runtime selection still needs Play Mode confirmation. Unity 6.0.7 documents `LODGroup.size` as local-space size and `QualitySettings.lodBias` as a global multiplier that delays transitions when increased. [LODGroup](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/lodgroup) · [QualitySettings.lodBias](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/qualitysettings/lodbias).

### Harness and CI

- Added `TreeRepresentationHysteresisTest` to Terrain streaming integration Harness: checks far-to-near entry and near-to-far exit around 180 / 190 m.
- Added the follow-up branch to the existing GitHub Actions push trigger.
- Static source checks passed for dictionary indexing, parallel far buffers, pre-publish falling-tree filtering, scratch-array reuse, no per-tree LOD array APIs, LOD size compensation, shader fetch branching, LOD0 metadata reuse and baked triangle validation.
- At documentation update time, the GitHub Actions run for the current branch is pending. Do not treat it as passed until its Unity Player build and Harness steps complete.

### Remaining high-cost architecture

The largest known CPU-side cost is still the population of individual prefab GameObjects, their LODGroups and `ChoppableTree` components retained in chunks through the 180–190 m representation handoff. GRD does not remove that CPU/object/component cost. The next major gain likely requires a separate medium-distance instanced renderer, with real interactive GameObjects retained only in a much smaller chopping/collision bubble. That is a larger representation-ownership change and is not included here; simply moving the chunk radius inward would create holes or duplicate trees unless the new instanced representation is staged and published atomically.

The post-commit near-tree activation also remains atomic per Terrain chunk. This protects the image from partial tree layouts but can still produce a renderer-registration burst when a complete chunk is published. A progressive activation scheme must not be added without an overlap/coverage strategy.

### Validation limits

No Unity Editor compilation/import, Play Mode, visual LOD sweep, Frame Debugger, Rendering Profiler, GPU timing or FPS A/B was run in this session. Serialized assets, source code and threshold math were checked; the GitHub Actions build is pending. Consequently, no numeric FPS improvement is claimed and the requested 100x gain is not established. The visual quality is intentionally preserved at the source/asset level; the new shader branches and LOD scalar compensation still require runtime acceptance.
