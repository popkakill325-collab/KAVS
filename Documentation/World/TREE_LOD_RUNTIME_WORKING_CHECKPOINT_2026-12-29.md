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

### 1. Prefab LOD setup is currently hard-switched

In `Assets/Game/World/Trees/Editor/TreeKitBuilder.cs`:

- Generated levels are `LOD0`, `LOD1`, `LOD2`, and `LOD4` (the last is the impostor).
- The current thresholds are `0.45`, `0.22`, `0.04`, and `0.012`.
- `LODGroup.fadeMode` is `LODFadeMode.None`; `animateCrossFading` is false; each transition width is zero.
- `LODGroup.size` is based on tree height multiplied by `0.36`, with the reference point at half the tree height.

Therefore, the prefab LOD chain is currently screen-relative and hard-switched. It is not implementing the requested fixed world-distance bands or cross-fades.

### 2. Individual trees and combined impostors are selected per Terrain chunk

In `Assets/Game/World/Terrain/Runtime/InfiniteTerrain.cs`:

- `InteractiveTreeRadius` is `2.9` chunks; with the current 64 m chunk size this is 185.6 m.
- `IsIndividualTreesWanted` measures the nearest distance to a Terrain chunk's XZ AABB, not the chunk origin.
- A chunk is queued for a new props representation when `hasIndividualTrees` no longer matches the desired individual/far mode.
- The props build path selects `individualTrees` for the whole chunk.

This means the near/far ownership boundary is currently chunk-granular, not an independently evaluated radial band for every tree. A 64 m chunk can therefore change its representation as a group. This is a confirmed architectural limitation relative to the requested per-tree concentric distance policy; it is not, by itself, proof of the reported floating or duplicate visuals.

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

1. **Per-tree prefab LOD4:** every generated prefab includes the baked impostor as its fourth `LODGroup` level. Its current screen-relative threshold is `0.04`. This can display impostors inside the interactive-tree radius, well before the combined far-forest handoff.
2. **Combined far chunk impostor:** once a whole Terrain chunk is outside the 185.6 m individual-tree AABB radius, its tree records are rendered by one combined impostor mesh owned by that chunk.

This distinction is important. Seeing impostor cards among ordinary trees does not necessarily mean the combined far batch is being overlaid on top of near trees; it may be the prefab's own LOD4. The requested 180–250 m impostor band requires controlling both paths with one distance policy, not merely moving the chunk handoff.

The current scene's `treeRadius: 4` is a chunk-grid inclusion radius, while `InteractiveTreeRadius: 2.9` is a nearest-AABB distance test. They are separate policies and should be unified under the new distance controller after the tree spawn/streaming lifecycle is fully mapped.
