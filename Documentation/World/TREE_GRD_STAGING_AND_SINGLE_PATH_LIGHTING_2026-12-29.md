# Tree GRD Staging and Single-Path Foliage Lighting
**Date:** 2026-12-29  
**Branch:** `work/tree-lods-2026-12-29`  
**Scope:** separate staging from Renderer/GRD activation for near and far tree representations; remove duplicate foliage-lighting evaluation.  
**Validation:** source inspection only. No Unity compilation, shader import, Play Mode, Profiler or Frame Debugger is claimed.

## 1. Required lifecycle contract

A tree chunk must obey this order:

1. **Stage:** build new tree instances and far-impostor mesh data without activating a Renderer, registering a new active MeshRenderer with GPU Resident Drawer, or creating/enabling streamed trunk colliders.
2. **Publish:** after the complete replacement layout is ready, commit slot ownership and representation state. The previous published representation remains intact until this point.
3. **Activate:** only after publication, apply the published Renderer state and activate the new roots / far batch. Apply the committed collision policy after the object is published and active.
4. **Retire:** deactivate obsolete roots, clear their requested collision state and return them under the inactive staging/pool parent.

The important distinction is that a staged GameObject is not merely hidden by `Renderer.forceRenderingOff`. It is inactive in the hierarchy and therefore does not enter the active render/physics representation while being prepared.

## 2. Near-tree staging changes

### Inactive staging owner

`KAVSTreeChunk.Awake` creates a child called `Staged Trees` and deactivates it. Newly instantiated tree prefabs are parented directly under this inactive transform:

```csharp
root = Instantiate(prefab, EnsureStagingRoot(), false);
root.SetActive(false);
```

The staging root is identity-aligned with the Terrain chunk, so the tree's local position, rotation and scale remain the same when the object is reparented to the committed chunk transform.

### What the staging path does

`ApplySpawn` now performs only preparation work:
- assign the deterministic spawn transform;
- keep the root under the inactive staging parent;
- assign stable world identity and pool callbacks;
- prepare chopping profile / baked colours / shared chopping surfaces;
- calculate the tree's LOD thresholds and set its inactive LODGroup metadata.

The path no longer calls:
- `Renderer.forceRenderingOff`;
- `ApplyRenderingState`;
- `ApplyCollisionState`;
- `SetCollidersEnabled`;
- `SetActive(true)`.

`CreateSlot` caches the prefab's Renderer array but no longer toggles each Renderer or child Collider while the tree is staged.

### Gameplay setup is moved off the activation frame

A new `ChoppableTree.PrepareForWorld` contains the old non-rendering `Start` preparation: resolve the species profile, apply baked tree colours, prepare shared chopping surfaces, assign the gameplay tag and initialise health. `KAVSTreeChunk.ApplySpawn` calls it inside the existing tree-spawn pump, so the first `Start` after activation is idempotent and cheap.

The trunk spine `TreeLink` is still created lazily on the first actual axe hit, not for every visible tree.

This staging preparation intentionally does not create streamed trunk capsules or touch Renderer state.

### Identity reset and MaterialPropertyBlocks

`ChoppableTree.ConfigureWorldIdentity` no longer searches descendant Collider/Renderer components, enables colliders or clears property blocks. It resets gameplay state and queues the LOD override while the root is inactive.

When a chopped tree finishes and returns to the pool:
1. the root is deactivated;
2. `KAVSTreeInfo` receives a collider-disable request;
3. `ResetRendererOverridesAfterPool` clears chopping-only MaterialPropertyBlocks if that tree actually used them;
4. the root is reparented under the inactive staging owner.

Standing trees that were never chopped do not pay for a renderer hierarchy walk / MPB clear.

## 3. Two-phase chunk publication

`KAVSTreeChunk.CompleteApply` now has two explicit phases.

### Phase 1 — commit the completed layout

The code:
- resolves which tree slots belong to the completed layout;
- marks the used slots as `published`;
- moves new inactive roots from `Staged Trees` to the chunk transform;
- marks unused old slots unpublished;
- clears old collision requests, deactivates their roots and moves them back to the inactive staging owner;
- retains active falling trees.

No new tree Renderer is enabled and no staged trunk Collider is requested in this phase.

### Phase 2 — publish renderer state and activate

Only after all slot ownership has been committed:
- the previous far-impostor renderer is disabled when the new layout is interactive;
- for a near layout, the code sets the published `forceRenderingOff` state while each new root is still inactive, then activates the root;
- for a far layout, it publishes the already-built far mesh and activates the far-batch GameObject only after the slot commit;
- after roots are active and published, `ApplyCollisionState` applies the chunk's collision policy.

`SetRenderingEnabled` and `SetCollisionEnabled` ignore unpublished roots. `ApplyCollisionState` also returns for a null, unpublished or inactive slot.

During an active tree-layout transaction, `SetCollisionEnabled` stores only the latest requested collision policy. It does not walk or toggle the still-published PhysX representation while the replacement is being staged. `CompleteApply` resolves that request after phase 1 and before the newly published roots are activated; `AbortApply` resolves it against the previous committed layout after staged roots have been discarded. Thus both GRD Renderer updates and tree-collider policy changes are kept out of the per-tree staging loop.

A chunk can be disabled/re-enabled by terrain streaming. `KAVSTreeChunk.OnEnable` reapplies the current render/collision state only to already-published roots and restores the far renderer's current `forceRenderingOff` setting.

### Parent Terrain-chunk publication order

The caller in `InfiniteTerrain.FinishProps` also commits the parent chunk state before calling `KAVSTreeChunk.EndApply`:
- decide whether the tree chunk is required and create its owner if needed;
- set `hasProps` and `hasIndividualTrees`;
- apply the parent chunk's visual-enabled state;
- set the desired tree-collision state;
- only then call `EndApply` and queue any remaining per-tree work.

This matters because `EndApply` can call `CompleteApply` synchronously when the new tree list is empty. The parent Terrain chunk is now already logically published before that synchronous activation path can run.

The collision-policy request is recorded before `EndApply`, but `KAVSTreeChunk.SetCollisionEnabled` defers applying it while a replacement layout is in progress. The previous published PhysX state stays intact during staging; the last requested policy is applied after commit or abort.

## 4. Far-impostor publication is also staged

The far path previously violated the same ordering rule: `BuildFarBatch` called `Mesh.CombineMeshes`, assigned the new mesh to the active `MeshFilter`, changed `MeshRenderer` fields and enabled the renderer inside the batch-build method.

It is now split:

- `BuildFarBatch` only clears/builds `_farStagingMesh`, combines the input meshes, writes per-tree pivot/yaw UV data, assigns bounds and records the prepared tree count. It does not read or change the published MeshRenderer.
- `EnsureFarBatchObjects` creates the far-batch GameObject inactive, so the first MeshRenderer is not registered during staging.
- `PublishFarBatch` swaps the prepared mesh into the MeshFilter, assigns material/shadow/visibility state, updates the published count, and activates the far-batch GameObject only after phase 1 has committed the chunk layout.
- An empty far layout is published by disabling the old far renderer after commit.
- If far-batch construction fails, the previous published renderer/mesh is not replaced.

This covers both near prefabs and the combined far-impostor representation. The old visual representation remains in place until the new chunk layout is committed.

## 5. Collider caching and adoption safety

`KAVSTreeInfo` now owns a fixed four-element `CapsuleCollider[]` cache:
- the first collision build discovers any existing named trunk capsules once;
- missing capsule segments are created only when the tree is actually made collidable;
- subsequent enable/disable operations use cached references;
- repeated disabled requests do not traverse the hierarchy if no capsules were built;
- geometry is refreshed from the trunk spine when `SyncColliders` is called.

The `Adopt` path explicitly cycles the cached collision request once after assigning the new Tree Kit data. This ensures an already-cached capsule layout is rebuilt when an older placed tree adopts a new trunk-spine contract.

## 6. One foliage-lighting path

Before this change, the main foliage shaders evaluated two separate colour models per leaf fragment:
- painted toon lighting via `SPToon`;
- PBR + wrapped/through-light via `SPLitLeaf`;

then blended both results through `lerp(painted, lit, _LeafPBR)`.

This has been removed from all three foliage surfaces.

### Tree Cards
- Leaf branch calls only `SPToon`.
- Bark still uses the original `SPLit` PBR path and bark normal/roughness data.
- The unused leaf PBR material properties were removed from the shader.

### Tree Impostor
- Leaf branch calls only `SPToon`.
- Bark still uses `SPLit`.
- The leaf PBR blend properties were removed.
- The builder assigns the same toon shadow/backlight values as the Tree Cards material.

### Chopped foliage
- The dropped twig/branch leaf shader now includes the shared `KAVSTreeCommon.hlsl` and calls `SPToon` once.
- Its duplicate PBR helper and leaf blend properties were removed.
- `ChopAssets.MatchFoliage` now copies only the remaining shared controls: `_ShadowStrength` and `_Translucency`.
- `ChoppableTree.MatchTwigs` identifies the crown material using `_ShadowStrength`, not the removed `_LeafPBR`.

### One main-light fetch inside SPToon

URP 17.7 exposes the directional vector through `_MainLightPosition.xyz`. The function now uses that frame global to position the leaf self-shadow lookup and makes one shadow-aware `GetMainLight(shadowCoord, positionWS, shadowMask)` call. That overload preserves the current shadow-mask, cookie and fog attenuation handling.

This is one foliage shading path and one main-light fetch, not two complete toon/PBR branches blended together. Bark PBR remains intentionally separate.

## 7. Tree Kit revision

`TreeKitBuilder.BuildRevision` is now `2026-12-29-r12`.

The r12 builder:
- no longer writes the removed leaf PBR blend properties into Tree Cards;
- assigns `_ShadowStrength = 0.72` and `_Translucency = 0.12` to Tree Cards;
- assigns the same values to Impostor;
- retains the existing foliage atlas, impostor atlas, model meshes, vertex colours, wind, canopy volume shading and tree placement.

**Editor action required:** open Tree Studio, Bake and Apply the Active Set using revision r12. This regenerates the Cards/Impostor materials from the current shader/property contract. The source change alone does not rewrite the active Resources Kit.

The visual result is intentionally now toon-only for all foliage LODs. Compare the close Cards and far Impostor after the r12 bake; do not assume the former 18% PBR blend remains visible.

## 8. Static validation performed

The current branch source was re-fetched after the implementation. The following checks passed at source level:

- `CreateSlot` instantiates under the inactive staging root and contains no Renderer visibility or Collider activation writes.
- `ApplySpawn` contains no `ApplyRenderingState`, `ApplyCollisionState`, `forceRenderingOff`, `SetPropertyBlock`, `SetCollidersEnabled`, `SetActive(true)` or Collider enable writes.
- `ConfigureWorldIdentity` contains no child Renderer/Collider traversal or property-block clearing.
- `CompleteApply` marks the slot layout published before activating tree roots.
- `BuildFarBatch` only touches the staging Mesh; it no longer assigns the active MeshFilter or enables the far Renderer.
- `PublishFarBatch` is called from the post-publication phase.
- Tree Cards, Tree Impostor and chopped foliage contain no `SPLitLeaf`, `_LeafPBR`, `_LeafSmoothness`, `_LeafWrap` or `lerp(painted, lit, ...)` branch.
- The shared foliage toon function contains one shadow-aware `GetMainLight` call.
- Tree Kit build revision is r12.

These are static source checks, not a Unity compilation.

## 9. Remaining risks / explicit limits

- All new near tree roots are activated atomically for a chunk in the post-commit phase. This avoids partial forest reveal, but a large chunk can still produce a post-commit renderer-registration burst. A double-buffered root swap / activation scheduler is a separate follow-up if a runtime capture confirms it remains necessary.
- Trunk colliders are requested only after publication, but their first four-capsule creation is still performed in the commit frame for chunks inside the collision radius. If the Physics Profiler shows a remaining spike, collision activation needs its own post-commit budget without weakening terrain or trunk collision.
- Every near-representation tree still carries a `ChoppableTree` component and prepares shared chopping materials across the existing 185.6 m individual-tree representation radius. The smaller interaction bubble / medium-distance instance renderer from the earlier architecture plan remains future work.
- The foliage lighting change may alter the image because former Cards used an 18% PBR blend and Impostor defaulted to full PBR. The r12 visual comparison is required.
- No Unity compilation, shader compilation, Play Mode, Frame Debugger, Rendering Profiler, Physics Profiler or visual A/B was run. No FPS gain or hitch removal is claimed.

## 10. Relevant commits

- `a14cb95d` — inactive staging root and ordered publish/activation.
- `6eee93c` — remove residual renderer mutation from ApplySpawn.
- `f15fbde` — defer chopping-only renderer override reset until pool return.
- `7824804` — cache trunk collider references.
- `6cf8573` / `8c8c958` — prewarm chopping profile/surfaces during staging.
- `6e838e0`, `8362932`, `c73d86d`, `45a88a8` — remove dual foliage lighting from Cards, Impostor and chopped foliage.
- `8f447d4` — align Cards/Impostor toon values and bump Tree Kit revision to r12.
- `20520b4`, `507a9da` — align chopping material matching with the new leaf controls.
- `6a960a3` — use one main-light fetch in the shared toon shader.
- `447b592` — refresh cached capsules when adopting a Tree Kit.
- `a70f87e` — build the far impostor Mesh without mutating its published MeshRenderer; publish only after chunk commit.
- `a1c45d3` — publish the parent Terrain chunk's props/representation flags before the tree chunk can complete synchronously.
