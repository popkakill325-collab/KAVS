# Tree Streaming / Renderer Architecture Audit
**Date:** 2026-12-29  
**Branch:** `work/tree-lods-2026-12-29`  
**Audit scope:** source review of tree generation, per-tree lifecycle, LOD, collisions, foliage rendering, URP and GPU Resident Drawer.  
**Runtime tests:** not performed, per request. No Unity compilation, Play Mode, Profiler or Frame Debugger is claimed.

> **Revision note:** Sections 1–10 preserve the original pre-fix audit and the evidence that led to the implementation. Their findings describe the code as it existed before the staging and shader commits. Section 11 records the current implementation state.

## 1. User-observed performance baseline

The following values were supplied by the project owner. They are observations, not independently captured measurements:

| State | Draw calls | Geometry / FPS |
|---|---:|---|
| Standing and looking into forest | ~600 | 4.5M triangles, ~6M vertices, ~105–120 FPS |
| Moving while a chunk streams in | peak near ~2,000 | severe one-frame / short micro-freeze |
| After streaming settles | ~700 | returns to usual performance |

Reported rendering breakdown: SRP Batcher ~90, Non-SRP Compatible ~260, Standard Instanced ~130, BRG / GPU Resident Drawer ~50–80. GPU Resident Drawer foldout: 2 unique materials, 16–18 unique meshes, 4–6 single-instance batches.

These counters are not to be added together unless the exact Statistics panel confirms they are disjoint counters of the same kind.

## 2. First conclusion: do not optimise the 16–18 mesh counter

The active Tree Kit has eight selectable entries: Oak, Birch, Pine, Spruce, Acacia, Sakura and two Palm variants. Every entry contains LOD0, LOD1, LOD2 and LOD4 meshes. All LOD0–LOD2 renderers share the Tree Cards material; every LOD4 renderer shares the Impostor material.

Therefore:
- Two unique materials are the intended, healthy result.
- 16–18 unique meshes are plausible when multiple species and two neighbouring LOD levels are present in the same frame.
- Four to six single-instance batches is not the first optimisation target.
- Do not merge different species into one mesh to force this counter down. The tree silhouettes must remain distinct.

### GPU Resident Drawer compatibility is already configured correctly

The source audit does not show a reason to "turn on instancing harder": PC URP already has Forward+, SRP Batcher and GPU Resident Drawer Instanced Drawing. The tree prefab path also appears to satisfy the main GRD rules while trees are standing:
- The tree LOD renderers are MeshRenderers.
- They use BlendProbes, not a Light Probe Proxy Volume or custom anchor.
- The Tree Cards and Impostor shaders include DOTS instancing variants.
- The LODGroup is configured for CrossFade but `animateCrossFading = false` (static distance cross-fade).
- There are no `OnWillRenderObject`, `OnBecameVisible` or `OnBecameInvisible` callbacks on the standing-tree components.
- Before the follow-up, `ConfigureWorldIdentity` cleared renderer property blocks. This was moved out of the staging path: current code clears chopping overrides only in `ResetRendererOverridesAfterPool`, after the root is inactive and returned to the pool.

This means the next work should not be a blind GRD compatibility rewrite. The current population is likely eligible, but the exact percentage and per-frame batch-update cost have not been captured. Unity states that GRD updates when GameObjects are created or changed; its Rendering Profiler exposes coverage, exclusion causes and pipeline timings. See the official requirements and exclusion list:
- https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer
- https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-exclusion-reasons-reference

The tree shader's `DisableBatching=True` tag only disables Dynamic Batching; it is not a reason to disable explicit GPU instancing or GPU Resident Drawer.

## 3. Current architecture, verified in source

### Placement and representation

- Terrain chunk: 64 × 64 m.
- Tree spacing: 5.5 m.
- Placement grid: 12 × 12 = 144 candidate cells per Terrain chunk. This is an upper bound; terrain masks and spawn probability remove many candidates.
- Individual prefab representation is retained while a chunk AABB is inside the near/far hysteresis band: far chunks enter near mode at 180 m, and published near chunks leave it at 190 m.
- A far chunk is represented by one combined far-impostor mesh renderer.
- The far combined mesh is built per Terrain chunk.
- Tree placement is generated on a Burst job, but the result is then materialised as GameObjects for the near representation.

At a player position near a chunk centre, the 180 / 190 m AABB hysteresis can still retain roughly three dozen chunk squares in individual prefab mode. Multiplying by the 144 candidate cells gives a broad upper placement-grid envelope before terrain filtering. This is not a measured live tree count; it demonstrates why the current near representation still creates a large GameObject working set even after the LOD setup path has been simplified.

### Per-tree creation path

In the original implementation, each near tree was instantiated under the active chunk, then renderer visibility and collider state were repeatedly changed while it was being prepared. Current code instantiates under an inactive `Staged Trees` parent, caches Renderers, prepares gameplay metadata and LOD while inactive, then moves committed roots to the chunk. Renderer visibility and GameObject activation happen only after the new layout has been marked published.

The streaming queue is limited to 24 tree records per frame. This limits the number of records processed, but does not remove the repeated GameObject, component, LOD and physics work.

The key distinction is that GPU Resident Drawer reduces compatible render submissions after the renderer exists. It does not remove the CPU cost of creating the GameObject hierarchy, invoking component lifecycle, changing LODGroup data, adding/removing colliders or publishing a replacement layout.

### Current rendering setup

The checked PC render path has:
- URP Forward+.
- SRP Batcher enabled.
- GPU Resident Drawer in Instanced Drawing mode.
- GRD occlusion culling enabled.
- LOD cross-fade enabled.
- PC SSAO renderer feature active with Depth Normals source.
- Main-light shadows enabled with four cascades and 120 m distance in the serialized PC asset. Runtime graphics presets can override these settings.

Tree Cards and Tree Impostor shaders have Forward, ShadowCaster, DepthOnly and DepthNormals passes. The Tree Cards shader performs card-facing, wind, canopy-normal and alpha-clip work in the vertex/fragment pipeline. LOD0–LOD2 cast shadows; LOD4 does not.

Consequently, 4.5M triangles / 6M vertices should not automatically be interpreted as a single colour-pass geometry budget. Depth-normal and shadow passes can process foliage again. This remains a plausible contributor to the stationary GPU cost, but it does not by itself explain the short draw-call burst.

### Additional steady GPU candidate: duplicated foliage lighting work

Before the shader follow-up, Tree Cards and Tree Impostor each evaluated a painted toon path and a separate PBR leaf path, then blended them with `lerp(painted, lit, _LeafPBR)`. This performed two complete leaf-lighting models for the same foliage fragment.

The current Cards, Impostor and chopped-leaf shaders use one shared `SPToon` path for foliage; `SPLitLeaf`, its duplicate PBR/through-light path and the `_LeafPBR` blend controls have been removed. Bark remains on the existing `SPLit` PBR path. In `SPToon`, the main-light direction now comes directly from URP's frame global `_MainLightPosition`, so the function makes one shadow-aware `GetMainLight` call rather than first fetching an unshadowed Light and fetching it again with shadows. The shadow-mask/cookie/fog overload remains in use.

This removes the duplicate foliage lighting model at source level. The exact GPU frame-time improvement remains unmeasured, and the change to all-toon foliage is visually significant enough to require an Active Tree Kit r12 rebake and visual comparison.


## 4. Confirmed avoidable work in the near-tree lifecycle

### A. Colliders are enabled, then immediately disabled during staging

Before the staging fix, `ChoppableTree.ConfigureWorldIdentity` enabled every child Collider via `GetComponentsInChildren`, then `ApplyCollisionState` rejected unpublished or out-of-radius slots and disabled them again.

Current code removes collider work from `ConfigureWorldIdentity` entirely. `ApplyCollisionState` rejects unpublished/inactive roots, and `KAVSTreeInfo` caches its four trunk capsule references and only creates/enables them after publication. `SetCollidersEnabled(false)` returns without a hierarchy scan when no capsules were built.

The collision policy is also chunk-based:
- `colliderRadius = 2` means about 13 chunk coordinates can request terrain/tree collision around the centre.
- At the original audit point, the fixed 2.9-chunk threshold could retain individual tree GameObjects across about 37 chunk squares. The current implementation uses AABB enter/exit hysteresis at 180 / 190 m; the large near-object working set remains.
- Therefore most individually represented tree chunks are outside the collision circle. The runtime already has a large population of individual tree GameObjects that should never need PhysX trunk capsules.

### B. Component arrays and renderer resets are repeated on pooled trees

The original code retained Renderer[] but did not cache trunk colliders, and it reset child Renderer property blocks in the identity-reset path. The current `Slot` retains its Renderer array; `KAVSTreeInfo` retains its four trunk capsule references in a fixed array. Chopping-only property blocks are only searched and cleared when a tree actually used overrides and has returned to the inactive pool.

The remaining first-use hierarchy search is limited to building the cache for a tree that actually receives trunk colliders. Ordinary staging and repeated disabled-state updates do not traverse the hierarchy.

### C. Per-tree LOD setup — array rebuild removed, object count remains

The original code copied an `LOD[]`, allocated a distance array, rewrote four thresholds and called `SetLODs()` for every newly materialised tree. The follow-up pass removes that work:

- The Slot captures the prefab's original local `LODGroup.size` once.
- Runtime preserves the baked four-level thresholds and changes only the scalar local `LODGroup.size`.
- Scale, FOV and LOD-bias compensation is calculated without `GetLODs()`, `SetLODs()` or temporary threshold arrays.

This removes per-tree LOD array allocations and repeated renderer-level LOD rewrites. It does **not** remove the individual GameObject, LODGroup component, renderer hierarchy or the runtime LOD evaluation for each tree. Thousands of individual LODGroups can still have meaningful CPU cost.

The active r13 prefabs were checked: their baked thresholds resolve to 35 / 80 / 140 / 250 m at FOV 60° / lodBias 2. A 108-case formula test across instance scale, FOV and bias preserved those world-distance targets to below 1e-10 m calculated error. This is not yet a Unity runtime LOD measurement.

The next architecture step still removes individual LODGroups from the medium-distance population using a chunk/sector instanced renderer, rather than weakening the LOD policy.

### D. Slot lookup and far batch allocation — first-pass fixes applied

- `FindById` now uses a dictionary keyed by stable tree ID instead of walking the Slot list. Slot reassignment and old-Kit retirement update the index with reference checks.
- Far batch staging reuses a cached `CombineInstance[]` scratch buffer instead of allocating `_farCombine.ToArray()` for each publication.
- Far combine records, stable IDs and per-vertex pivot data are checked for count/vertex alignment before upload.
- Far records are filtered against active falling/felled IDs before publication, preventing a live falling prefab from being duplicated by its far proxy.

`Mesh.CombineMeshes`, the native mesh upload, per-vertex pivot upload and the final renderer publication remain. A batch commit can still cause CPU/GPU work; measure it with Profiler and Frame Debugger before deciding whether a different far representation is warranted.

### E. Distant trees initialise the chopping system even though they cannot be chopped

Every near-representation tree slot still receives a `ChoppableTree` component. Its profile, baked colour variant and shared chopping surfaces now prepare through `PrepareForWorld` in the time-budgeted staging queue, before activation. The trunk spine adapter is still lazy and is only created on the first hit.

This moves gameplay setup away from the commit/activation frame, but does not remove `ChoppableTree` from every individual-representation tree in the 180 / 190 m near/far band. Distant trees still carry gameplay components and prepare chopping profiles/materials even though the player cannot interact with most of them. Moving those components into a smaller interaction bubble remains a separate architecture change.

The proposed 20 m enter / 24 m exit interaction bubble is inside the current 35 m LOD0 band. That would allow the near/far renderer handoff to use the same LOD0 mesh on either side while only a nearby subset keeps chopping and collision components. It remains a design target, not an implementation in this branch.

### F. Chunk publication concentrates renderer changes into one frame

The original code used per-Renderer `forceRenderingOff` as a staging mask after instantiating trees under the active chunk, so GRD could observe Renderer creation/state changes before the chunk was committed.

Current code keeps each staged root under an inactive parent and does not change Renderer or Collider state in `ApplySpawn`. `CompleteApply` first marks the completed slot layout as published and moves used roots out of the staging hierarchy; only in its second phase does it set published renderer state and activate the roots. This makes the ordering explicit and prevents GRD/PhysX registration churn during tree-by-tree staging.

The final activation is still atomic per Terrain chunk, not spread across multiple later frames. This preserves an atomic visual handoff and avoids gradually revealing a partially prepared forest. If the single post-commit activation still produces a measurable spike, a double-buffered published-root swap or post-commit activation scheduler should be considered as a separate follow-up; simply activating trees progressively could create visible holes or duplicates.


## 5. Grass explains part of Standard Instanced, not the whole hitch

Grass is rendered through explicit `Graphics.RenderMeshPrimitives` calls, not as ordinary MeshRenderer GameObjects. A 64 m Terrain chunk is split into 4 × 4 = 16 m grass tiles. Each visible tile can submit a blade draw and a flower draw.

At the preset-2 radius of 55 m, the theoretical visible tile count is around 45–52 depending on camera alignment and edge inclusion; that is roughly 90–104 possible submissions. At preset-3 radius of 75 m, the count can reach around 89 tiles / 178 submissions. Actual submissions depend on which tile buffers exist and contain geometry.

This makes the reported ~130 Standard Instanced draws plausible as a substantial grass contribution, but it is not proof: other explicit-instancing systems may contribute. Do not reduce grass density or radius based on this counter alone.

## 6. Root-cause ranking

| Priority | Finding | Current status | Why it matters |
|---|---|---|---|
| 1 | Individual GameObjects / LODGroups / ChoppableTree retained through the 180 / 190 m handoff | Still present | Large object population and per-object lifecycle/LOD work remain the biggest source-level CPU candidate |
| 2 | Chunk commit activates previously staged roots atomically | Still present by design | Preserves a complete forest handoff, but may concentrate Renderer/GRD registration in one frame |
| 3 | Chopping profiles/components exist on all individual-representation trees | Still present | Gameplay-only CPU and memory overhead extends well beyond the interaction area |
| 4 | Far batch mesh combine/upload | Partially optimised | Array allocation is removed and alignment is checked, but native combine and mesh upload remain |
| 5 | Shadows, DepthNormals and SSAO over dense foliage | Requires profiling | Reprocess foliage in additional passes and may dominate GPU cost |
| 6 | Grass tiles and foliage overdraw | Requires profiling | May contribute a large part of total frame work; no density changes made |
| 7 | GRD renderer registration during chunk publish | Ordering fixed; cost unmeasured | Staging no longer mutates Renderer state, but final activation still occurs at commit |

The likely shape remains two different problems: (1) a high steady GPU cost from dense foliage and render passes, and (2) CPU cost from the large GameObject/LODGroup/ChoppableTree working set plus chunk publication. The duplicate leaf-lighting path, repeated LOD array setup, linear stable-ID lookup and staging-time renderer churn have been addressed at source level. Their effect on actual FPS and hitch time still requires a same-seed runtime capture.

One important refinement: the standing tree renderers appear to be GRD-compatible already. Therefore explicit instancing is not proposed because GRD is "broken" or because it must produce fewer settled draw calls. The purpose is to remove the large medium-distance population of GameObjects, LODGroups, ChoppableTree components and unused physics objects. The tree geometry can stay visually identical. A custom instance renderer may move some submissions from the GRD counter to Standard Instanced while reducing lifecycle work; judge the total frame cost and total submissions, not one counter in isolation.

## 7. Recommended direction — preserve the forest, reduce object count

The next architecture should separate three responsibilities:

1. **World data:** deterministic tree placement records, stable IDs, variant, transform and felled state. This data belongs to streamed chunks and remains available regardless of render representation.
2. **Near interaction objects:** real GameObjects only for trees inside a short player interaction bubble, with ChoppableTree and trunk colliders. A practical starting policy is to materialise a real tree when it enters 20 m and return it to the instanced set only after it leaves 24 m. The 4 m hysteresis prevents repeated spawn/despawn at the boundary. This is a design starting point, not a measured final value; it keeps interaction objects inside the existing LOD0 distance band (35 m) and gives the player several seconds of warning even at sprint speed.
3. **Forest renderer:** all non-interactive trees are rendered by explicit instanced batches, grouped by the existing eight tree meshes and current LOD level. The existing Tree Kit meshes/materials are reused; the forest is not simplified.

Proposed distance bands, measured from the camera / interaction target using the existing policy:
- 0–20 m: real interactive tree GameObjects; LOD0, chopping and collision.
- 20–35 m: instanced LOD0.
- 35–80 m: instanced LOD1.
- 80–140 m: instanced LOD2.
- 140–180 m: instanced LOD4 impostor.
- 180–190 m: hysteretic ownership handoff from near instanced representation to the chunk's combined far impostor.
- Beyond 190 m: retain the existing per-chunk combined far-impostor path for the first implementation.

Keep the existing authored 35 / 80 / 140 / 250 m LOD policy and the existing impostor assets. The new short interaction bubble is only a representation boundary; it is not permission to reduce tree density or remove the canopy.

### Why use explicit instancing rather than another mesh merge

The existing tree card shader obtains each tree's origin, scale, rotation, wind phase and billboard transform from the per-object transform matrix. A plain `Mesh.CombineMeshes` of LOD1/LOD2 across multiple trees collapses those per-object matrices into one object transform. That changes the inputs used by the wind and billboard code, and can break per-tree deformation, card expansion and correct tree placement.

The lower-risk first renderer is `Graphics.RenderMeshInstanced`:
- It draws many copies of one existing mesh/material using a per-instance object-to-world matrix.
- The current Tree Cards and Impostor shaders already compile instancing variants and use Unity's object matrices.
- Per-instance transforms preserve each tree's position, yaw, uniform scale, wind origin and billboard basis.
- Grouping by variant and LOD gives a small fixed number of draw groups instead of hundreds/thousands of individual renderer objects.

Unity 6.7's `Graphics.RenderMeshInstanced` API has two constraints that must shape the implementation:
- Unity culls and sorts each submitted instance set using one aggregate bound. It does not provide the same per-tree culling that a GameObject renderer/LOD system supplies. Build a compact visible-instance list for each camera before drawing; use chunk bounds as a coarse reject and per-tree bounds as a fine reject. Include off-screen shadow casters conservatively.
- With the default matrix payload, Unity supports up to 511 instances per call because it stores both object-to-world and world-to-object matrices. The API maximum can reach 1023 when the shader declares `#pragma instancing_options assumeuniformscaling`, but do not add that option until the entire transform chain is confirmed to be uniformly scaled. The safe first pass is to split at 511.

The API's custom instance structure only consumes `objectToWorld` and optional `renderingLayerMask` / `prevObjectToWorld`; additional custom fields are ignored by the draw API. Per-instance LOD / representation fade therefore needs an instanced shader property populated through reusable `MaterialPropertyBlock` arrays, not an extra C# struct field. This explicit-draw MaterialPropertyBlock is separate from the per-Renderer MaterialPropertyBlock exclusion rule for GameObjects managed by GRD.

The current Cards shader already uses the Unity object matrix for card expansion, wind origin and scale. The instanced matrix is therefore the correct data path to preserve those calculations. The current Tree Kit builder also stores the LOD renderers as child transforms; the renderer cache must retain each child-to-root matrix and compose it with the world tree transform, not assume all future prefab children are identity transforms.

Official API details: https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Graphics.RenderMeshInstanced.html

This is preferable to a custom BatchRendererGroup implementation as the first step. Unity already uses BRG internally for GPU Resident Drawer; a second bespoke BRG should be considered only if a simpler explicit-instancing renderer is still too expensive.

### Important constraints for the custom renderer

- `RenderMeshInstanced` culls a submitted group as a group, not every tree independently. The renderer must build a visible-instance list before submission. Use spatial buckets and/or Burst culling; do not submit the whole island as one enormous bound.
- Keep shadow caster inclusion conservative. Camera colour-frustum culling alone can remove trees outside the screen that still cast visible shadows. Preserve shadow casting on LOD0–LOD2 and keep the far impostor shadowless until an A/B demonstrates otherwise.
- Support every rendering camera, not only Camera.main. Use explicit camera ownership / per-camera culling and avoid relying on a single cached camera for all views.
- Preserve the current cross-fade. Per-instance transition fade must be carried through instanced shader properties and applied consistently in Forward, ShadowCaster, DepthOnly and DepthNormals passes. A hard LOD switch or a hard GameObject/instance switch is not acceptable because it will recreate visible popping.
- Use preallocated instance-matrix and fade arrays / reusable buffers. Avoid a new managed List, Matrix4x4[] or MaterialPropertyBlock per tree per frame.
- Keep the existing two shared tree materials, all eight model variants, vertex colours, bark atlas, leaf atlas, wind, normal data, canopy volume shading and crown geometry.
- Keep tree IDs stable so a felled tree is absent from both the near GameObject representation and all instanced LOD groups. Do not allow duplicate rendering during representation handoff.
- Keep terrain-collider streaming independent from tree-trunk collider streaming.

The existing far-impostor combined mesh remains the long-range fallback in the first version. Its chunk-level `CombineMeshes` path can be optimised separately if later evidence points to it.

## 8. Implementation order

### Phase 0 — small lifecycle fixes before the renderer rewrite
1. Make collision state single-owner: `ConfigureWorldIdentity` must not enable colliders. `KAVSTreeChunk.ApplyCollisionState` decides whether a published tree is collidable.
2. Do not add `ChoppableTree` to the medium/far instance population. Only create it when the stable tree ID enters the 20 m interaction bubble; initialise chopping surfaces once for that genuinely interactive tree.
3. Cache Collider references in the tree Slot or KAVSTreeInfo; remove repeated descendant searches from the ordinary reset / disabled path.
4. Make `SetCollidersEnabled(false)` a no-op when already disabled; avoid allocating a new CapsuleCollider array on every enable.
5. Reset renderer property blocks only for a slot that actually used chopping overrides. Keep the renderer array already cached in Slot.
6. Remove unused camera-distance calculation from `ApplyDistanceLodPolicy`. Do not remove scale-aware LOD compensation from the still-individual near objects.
7. Replace slot-list scans with stable-ID lookup and reusable slots by variant only if the resulting dictionary/free-list design remains simpler than the renderer architecture.

### Phase 1 — introduce instanced medium-distance trees
1. Keep a canonical per-chunk list of `TreeSpawnData` and stable IDs; never make the prefab GameObject the only record of a tree.
2. Build a small runtime cache from the active Tree Kit: for each of the eight variants, cache LOD0/1/2/4 meshes, their local-to-root transforms and the correct shared material.
3. Introduce a single tree-instance rendering owner. It builds batches by variant and LOD from all chunks in the visible/retained tree radius.
4. Start with `Graphics.RenderMeshInstanced`, preallocated transforms and per-camera culling. Split batches before the Unity per-call instance limit.
5. Implement complementary per-instance dither transitions for both LOD changes and near GameObject ↔ instanced representation changes.
6. Spawn / enable the actual ChoppableTree and trunk colliders only as a tree enters the 20 m interaction bubble; retire it back to instanced representation after it exits the 24 m hysteresis boundary.
7. Keep the existing combined far impostors beyond the current chunk-level 180 / 190 m hysteresis handoff.

### Phase 2 — use evidence to decide further work
- If GRD Pipeline / renderer registration was the hitch source, the reduction in live GameObjects and LODGroups should address the correct CPU work.
- If Physics remains expensive, make tree-collider residency independent from TerrainCollider residency and compute it per tree / interaction sector, with a prewarmed entry band.
- If the remaining peak correlates with `BuildFarBatch` or Props uploads, stage those mesh uploads across frames and reuse scratch arrays.
- If the settled GPU frame is dominated by DepthNormals or ShadowCaster, perform an isolated visual A/B for SSAO source / tree shadow policy. Do not change shadow distance, cascades or foliage quality globally without that evidence.

## 9. Expected outcome — architectural targets, not measured promises

The goal is to make the count of live interactive tree GameObjects proportional to trees inside a much smaller interaction bubble, rather than every tree in chunks within the current 180 / 190 m near/far hysteresis band. The rest of the forest should be represented by a small number of variant/LOD instanced groups.

This should materially reduce:
- GameObject and component creation during chunk streaming.
- The count of active per-tree LODGroups.
- per-tree component discovery and managed allocations.
- unnecessary PhysX collider enable/disable operations.
- GRD renderer registration churn for distant trees.

It is reasonable to expect the Standard Instanced counter to rise when trees move from GRD-managed MeshRenderers into explicit RenderMeshInstanced submissions. That alone is not regression: judge the total Draw Calls, CPU main/render thread time and the duration of the streaming hitch. The success criterion is a much smaller total tree submission footprint and fewer main-thread spikes, not a low number in one batching category.

No FPS improvement, exact draw-call target or successful integration is claimed until the code is implemented and later validated.

## 10. Validation explicitly not performed

Per request, this was a source-only architecture audit. No Unity build, Play Mode, Rendering Profiler, Frame Debugger, Physics Profiler, memory capture or visual A/B was run. The user's reported draw calls / triangles / FPS were used as the design baseline.

Official Unity references:
- GPU Resident Drawer requirements and update behaviour: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer
- GPU Resident Drawer analysis / exclusion reasons: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-analyze
- Rendering Profiler: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/profile-rendering/profiler-rendering
- Graphics.RenderMeshInstanced API, aggregate bounds, instance data and per-call limit: https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Graphics.RenderMeshInstanced.html
- MaterialPropertyBlock.SetFloatArray: https://docs.unity3d.com/6000.7/Documentation/ScriptReference/MaterialPropertyBlock.SetFloatArray.html
- ShaderLab DisableBatching tag: https://docs.unity3d.com/6000.7/Documentation/Manual/SL-SubShaderTags.html
- BatchRendererGroup: https://docs.unity3d.com/6000.7/Documentation/Manual/batch-renderer-group.html


## 11. Post-audit implementation status — 2026-12-29

### Staging / publication / GRD lifecycle

Implemented:
- `KAVSTreeChunk` creates an inactive `Staged Trees` child.
- New prefab instances are instantiated under that inactive parent and then set inactive.
- `CreateSlot` no longer sets `Renderer.forceRenderingOff` or toggles child Colliders.
- `ApplySpawn` prepares transform, identity, tree profile/chopping surfaces and LOD metadata without activating the root or mutating Renderer/Collider state.
- `ChoppableTree.ConfigureWorldIdentity` no longer walks child Colliders or Renderers and no longer clears property blocks.
- `CompleteApply` has an explicit two-phase order: mark the completed slot layout as published and move used roots out of staging first; only after that set renderer visibility, activate roots and apply the committed collision policy.
- Far-impostor mesh combination now writes only to an inactive staging Mesh. `PublishFarBatch` swaps that Mesh into the active `MeshFilter`, changes the far `MeshRenderer` and activates a newly created far-batch object only after the slot layout commit.
- `InfiniteTerrain.FinishProps` now commits the parent chunk's `hasProps`, representation mode and visual state before `EndApply`; this covers the synchronous empty-tree-list completion path.
- `SetCollisionEnabled` defers the latest requested PhysX policy for the duration of a replacement transaction, preserving the previous committed collider state until commit/abort.
- Renderer/collision state updates ignore unpublished slots.
- Chopping-only property blocks are cleared after a felled tree is inactive and has returned to the pool.

The post-commit activation is still atomic per Terrain chunk. This is intentional for the first implementation: gradually activating trees over several frames can reveal partial forest layouts. It does mean the last publication frame can still have a bounded burst of renderer registration for a new chunk. If that remains measurable, the next safe improvement is a double-buffered published-root swap or a post-commit activation scheduler with visual handoff, not reintroducing renderer updates during staging.

### Collider cache

Implemented:
- `KAVSTreeInfo` caches up to four trunk capsules in a fixed array.
- Repeated disable calls no longer traverse the hierarchy when no capsules have been built.
- Repeated enable calls reuse and update cached capsules.
- `Adopt` explicitly disables/re-enables once when replacing the tree data contract, ensuring an already-cached trunk is rebuilt against the adopted spine.

### One-path foliage lighting

Implemented:
- Tree Cards leaves: `SPToon` only.
- Tree Impostor leaves: `SPToon` only.
- Chopped branch / leaf material: same shared `SPToon` helper.
- Removed `SPLitLeaf`, `_LeafPBR`, `_LeafSmoothness`, `_LeafWrap` and the `lerp(painted, lit, ...)` foliage branch.
- Bark remains on the original PBR `SPLit` path.
- `SPToon` now reads `_MainLightPosition.xyz` for the light-direction offset and makes one shadow-aware `GetMainLight` call per foliage fragment.
- Cards and Impostor receive consistent `_ShadowStrength = 0.72` and `_Translucency = 0.12` from the builder.
- `TreeKitBuilder.BuildRevision` is now `2026-12-29-r12`.

### Relevant commits

- `a14cb95d` — inactive staging root and ordered publish/activation.
- `6eee93c` — no residual renderer mutation from ApplySpawn.
- `f15fbde` — renderer override reset moved to inactive pool return.
- `7824804` — cached trunk collider references.
- `6cf8573` / `8c8c958` — chopping profile/material setup moved into the budgeted staging path.
- `6e838e0`, `8362932`, `c73d86d`, `45a88a8` — remove dual leaf lighting from Cards, Impostor and chopped leaf shader.
- `8f447d4` — align Cards/Impostor toon controls and bump Tree Kit revision to r12.
- `20520b4`, `507a9da` — keep chopping material matching on remaining toon controls.
- `6a960a3` — use one main-light fetch in the shared toon lighting function.
- `447b592` — refresh cached capsules when adopting a Tree Kit.
- `a70f87e` — build the far impostor Mesh without mutating its published MeshRenderer; publish only after chunk commit.
- `a1c45d3` — publish parent Terrain chunk flags before synchronous tree chunk completion.
- `ebb798b` — defer trunk-collision policy changes until the tree-layout commit or abort.
- `23c19ff` — document parent Terrain chunk publication order.
- `0bcfca7` — document deferred collision-policy application.
- `9e0c522` — document near/far renderer staging, post-commit publication and single-path foliage lighting.

### Required editor action and validation status

The r13 Active Tree Kit and impostor assets were regenerated in user commit `220` and are already the active Resources Kit. The follow-up runtime/shader changes in this branch do not change baked mesh or material properties, so no additional Tree Studio bake is required for these changes. Restart Play Mode/world setup after Unity has imported the current branch so the runtime captures the updated assets.

Static source checks completed:
- New tree creation / ApplySpawn contains no Renderer visibility or Collider activation operations.
- ConfigureWorldIdentity contains no descendant Renderer/Collider traversal or property-block clearing.
- CompleteApply publishes the slot layout before activation.
- InfiniteTerrain commits parent chunk flags/visibility before EndApply can synchronously publish an empty tree layout.
- SetCollisionEnabled defers the latest collider-policy change while the new layout is staged; the old committed PhysX state is not toggled mid-stage.
- BuildFarBatch only writes its staging Mesh; PublishFarBatch runs after the layout commit and updates the MeshFilter/Renderer then.
- No `SPLitLeaf`, `_LeafPBR` or painted/PBR leaf blend remains in the three foliage shader paths.
- The shared toon function contains one shadow-aware `GetMainLight` call.

Not performed:
- Unity compilation, shader import/variant compilation, Play Mode, visual comparison, Rendering Profiler, Frame Debugger or PhysX profiling.
- No FPS or hitch improvement is claimed until these are measured.


## 12. Follow-up implementation status — r13 runtime optimisation branch

Branch: `work/tree-impostor-r13-followup-2026-12-29`, based on user commit `220`.

Implemented in this follow-up:
- Stable Slot lookup by `Dictionary<ulong, Slot>`.
- Idle roots are held in per-variant free stacks; `FindReusable` no longer scans the full Slot list. Duplicate membership is guarded and stacks are cleared when the active Tree Kit changes.
- Reusable far `CombineInstance[]` staging array rather than `ToArray()` allocations.
- Stable ID tracking parallel to far combine records and pivot data, with pre-publish alignment validation.
- Falling/felled tree filtering before far impostor publication to prevent two representations of one active falling tree.
- Chunk AABB handoff hysteresis at 180 m enter / 190 m exit.
- Per-tree LOD setup now stores the prefab's base local size once and adjusts only `LODGroup.size` for current instance scale/FOV/LOD bias. It does not allocate or copy `LOD[]` or call `GetLODs()` / `SetLODs()` at spawn.
- Tree Cards skips the leaf atlas for bark/solid geometry and skips bark-array sampling for leaves.
- Tree Impostor samples a single atlas view outside the existing 16% angular blend window and both views only inside it.
- Tree Kit builder reuses already-built LOD0 data for crown metadata and validates generated LOD triangle budgets before activation.
- Harness covers the new 180 / 190 m chunk-handoff hysteresis; GitHub Actions push validation includes this branch.

Active Asset verification: the eight current Tree Kit entries contain 5,599–5,600 LOD0 tris, 2,498–2,500 LOD1 tris, 700 LOD2 tris and a 2-triangle / 4-vertex LOD4. This verifies the serialized asset budgets, not the runtime total-vertex count or per-frame pass cost.

### Chopping and per-frame component audit

The project-owned tree/chopping runtime scripts were checked for hot per-frame callbacks:

- `ChoppableTree` has no `Update`, `LateUpdate` or `FixedUpdate`. `PrepareForWorld` is idempotent; the detailed `TreeLink` spine adapter is created lazily on the first hit. Shake/fall work runs in coroutines only after an interaction.
- `ChopTool` performs a `Physics.SphereCastNonAlloc` only when input is pressed and the cooldown has expired, using one fixed 32-hit buffer.
- `GroundProbe` uses `Physics.RaycastNonAlloc` with a fixed 24-hit buffer and is event-driven rather than a per-tree Update loop.
- `KAVSTreeWind` has one global `Update` per wind-controller object to publish the shared shader wind vector; it is not attached to each generated tree.
- `ShrinkAway` updates only transient objects while logs/stumps/debris are being removed.

No new per-tree per-frame gameplay loop was found. This narrows the persistent near-forest CPU/memory problem to the population of GameObjects, LODGroups, Renderers and gameplay components, plus the chunk publication burst—not a hidden Update method running on every tree.

Static source checks passed for the new dictionary, far-buffer alignment and filtering, scratch-array reuse, LOD scalar path, shader fetch branches, metadata reuse and mesh budget validation. The active prefabs' baked transition values resolve to 35 / 80 / 140 / 250 m under the checked GameWorld FOV60 / PC lodBias2 configuration. A 108-case formula check of scale/FOV/bias compensation preserved those targets mathematically.

**Still not performed:** Unity Editor compile/import, Player build result, Play Mode, visual LOD sweep, Frame Debugger, Rendering Profiler, GPU timings, FPS A/B or memory capture. No numeric FPS increase is claimed. The GitHub Actions run was pending at the source inspection checkpoint.

The main unresolved CPU-side cost remains individual prefab objects and gameplay components retained through the near/far chunk boundary. A medium-distance instanced tree renderer plus a smaller interaction bubble remains the recommended next major architecture phase. It must preserve per-tree transforms, wind, shadows, bounds, felling state and a single-owner visual handoff; do not simply shorten the current chunk radius.
