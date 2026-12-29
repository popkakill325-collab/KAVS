# Tree runtime audit and correction plan — 2026-12-28

## Scope and baseline

- Repository: `popkakill325-collab/KAVS`.
- Branch: `feat/tree-studio-library-runtime-2026-12-28`.
- Source baseline: `7cdab5be2ad4e844af801ee585c77b95239d2202`.
- Unity project: Unity 6 / URP; repository CI targets Unity `6000.7.0f1`.
- This document separates source-confirmed defects from hypotheses requiring an Editor/Player capture.
- No Unity Editor, Play Mode, Frame Debugger, Profiler or target GPU session was available during this source pass.

## Findings and code corrections

### TREE-RUNTIME-001 — Far-to-interactive transition hid the old representation too early (High)

**Evidence:** `KAVSTreeChunk.BeginApply` disabled `_farMeshRenderer` immediately. `InfiniteTerrain.PumpTreeSpawnQueue` then created interactive prefabs incrementally, capped by `MaxTreeSpawnsPerFrame` and the main-thread work budget. A chunk could therefore have neither the old far batch nor a complete set of new interactive trees.

**Correction:** keep the currently published far mesh enabled while the replacement is staged. Only `CompleteApply` switches it off after all interactive placements have been pumped. The far batch is similarly rebuilt and published only after the new far layout is complete.

**Additional correctness:** `RuntimeTreeCount` now counts active published prefab instances plus the published far batch, rather than reading the staging list after it has been cleared. This keeps diagnostics meaningful during transitions.

### TREE-RUNTIME-002 — Active pooled slots could ignore chunk visibility/collision changes during a rebuild (Medium)

**Evidence:** `BeginApply` marks non-felling slots as unused but leaves the old roots active until `CompleteApply`. `SetRenderingEnabled` and `SetCollisionEnabled` previously updated only slots whose `used` flag was already true. A chunk visibility/collision change during that window could leave old active slots rendering or colliding.

**Correction:** apply rendering and collision state to every active slot, including the old published layout while the replacement is pending. Newly spawned slots still receive the current state from `ApplySpawn`.

### TREE-RUNTIME-003 — Distant impostor batches cast detached shadows (Medium)

**Evidence:** the far combined `MeshRenderer` inherited Unity's default shadow casting mode. The `KAVS/World/Trees/Impostor` shader contains a ShadowCaster pass that rebuilds each quad to face the light. The far batch can therefore cast billboard silhouettes even where its camera-facing representation is no longer useful.

**Correction:** disable shadow casting on the far combined impostor renderer and on the prefab's final LOD4 impostor renderer. LOD0.1 through LOD3 retain their existing shadow behavior. Far impostors continue to receive lighting/shadows in their color pass.

**Runtime verification still required:** compare the same forest with the old and new build in direct sunlight, under soft shadows, and while rotating the camera around the forest edge. Confirm that near-tree shadows remain unchanged and only far-impostor shadows disappear.

### TREE-RUNTIME-004 — Active Tree Kit could report current after generator/LOD code changed (High)

**Evidence:** Tree Studio's fingerprint included the Active Set species mask and serialized `TreeSettings`, but not a revision of the code that bakes LOD geometry, transition thresholds, or shadow policy. The active generated prefab set was baked before the source's `LodDistanceSizeMultiplier = 0.36f` change; an inspected prefab still contained the older larger `LODGroup.size`.

**Correction:** add `TreeKitBuilder.BuildRevision` to the Active Set fingerprint. A bake-affecting source change now requires a revision increment and causes Tree Studio to flag the existing Kit as stale.

**Required Editor action:** open Tree Studio and run **Bake & Apply Active Set** once after this commit. This session cannot regenerate Unity assets or claim that the active prefab set has been rebuilt.

## Geometry and performance analysis

### Trees

- Near chunks use individual prefab instances with six LOD levels.
- Far chunks use one combined impostor mesh per Terrain chunk; each source impostor is two triangles.
- Far batching reduces renderer/draw-call count, but it does not reduce the number of submitted impostor triangles below two per tree.
- The combined mesh uses a per-tree pivot in UV3/TEXCOORD2. Its custom bounds must continue to enclose all tree pivots and the maximum billboard extent.

### Grass is a credible contributor to multi-million-triangle frames

Current source values at Ultra:

- Grass radius: 75 m.
- Candidate density: (14 \times 1.15 = 16.1) clumps/m².
- Theoretical candidate pool in a 75 m disk: approximately 284,500 positions before terrain-cover filtering.
- Near clump mesh: 6 blades × 7 triangles = 42 triangles.
- Far clump mesh: 3 blades × 3 triangles = 9 triangles.
- Near/far mesh switch: 23 m.
- Grass does not cast shadows, but GPU instancing does not remove per-instance vertex/triangle work.

This is an upper-bound workload model, not a measured visible-triangle count. Terrain cover rejection, rank-based distance thinning, tile-distance culling and shader fade reduce the actual workload. The job writes blade candidates in increasing normalized rank order, so the prefix instance-count reduction is consistent with the rank thinning. Do not reduce grass density or visual quality until a GPU capture identifies the actual bottleneck.

### Unity rendering options

Unity 6 GPU Resident Drawer is a BatchRendererGroup-backed draw-call optimization, not a triangle-count reduction. Its URP compatibility depends on rendering path, compute support, material compatibility, absence of MaterialPropertyBlocks on participating renderers, and other constraints. GPU occlusion culling can help scenes with substantial occlusion, but can add setup cost and must be measured.

References:
- Unity LODGroup reference: https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/lodgroup
- GPU Resident Drawer requirements: https://docs.unity.com/en-us/engine/6000.5/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer
- GPU occlusion culling: https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.high-definition/Documentation~/gpu-culling.md
- Choosing draw-call optimization methods: https://docs.unity.com/en-us/engine/6000.6/manual/analysis/graphics-performance-profiling/reduce-draw-calls/optimizing-draw-calls-choose-method

No GPU Resident Drawer, BRG, custom indirect renderer, or baked occlusion system was introduced in this correction. First verify the existing URP asset and actual bottleneck.

## Deletion review

**No tree assets or generated builds are deleted by this change.**

- The active generated Tree Kit folder is preserved.
- Existing historical build folders are preserved.
- No source shaders, meshes, materials, prefabs, Tree Studio library entries or metadata are removed.
- Existing Tree Studio cleanup remains a separate explicit operation: it groups generated generations, checks recursive external dependencies, protects an entire generation if any asset is referenced, and re-audits immediately before deletion. It was not invoked here.

Potential future cleanup candidates must be listed with exact paths, reference/dependency evidence, reason for removal and rollback path before any deletion. Do not remove old build generations merely because they are not currently active.

## Validation

### Static checks performed for this correction

- Confirm the old far renderer is no longer disabled in `BeginApply`.
- Confirm the far renderer is disabled only after interactive publication or explicit `Clear`.
- Confirm far published count is not derived from the cleared staging list.
- Confirm active old slots receive rendering/collision changes during a pending apply.
- Confirm far batch and LOD4 impostors do not cast shadows.
- Confirm the Tree Kit build revision participates in the Active Set fingerprint.
- Confirm the current branch is included in push-triggered CI.

### Automated validation

The repository workflow performs:
1. Unity 6000.7.0f1 Linux Player build.
2. Core terrain Harness.
3. Terrain streaming integration Harness.
4. ShoreLine water noise Harness.
5. Water stamp CPU formula parity Harness.

The workflow previously did not include this feature branch in its push allow-list. This correction adds it. A pass must be read from the exact resulting commit's completed workflow run; a queued or missing run is not a pass.

The existing Harness stubs do not execute the real `KAVSTreeChunk` lifecycle. A successful Harness run therefore does not replace the manual tree transition checks below.

### Required Unity Editor / Play Mode checks

1. **Far → interactive:** approach a forest chunk slowly and at sprint speed. Confirm no empty frame or batch-sized pop while individual trees are instantiated.
2. **Interactive → far:** move away across the 1.5-chunk interaction boundary. Confirm the far batch appears before interactive roots disappear.
3. **Repeated boundary crossing:** oscillate across both boundaries at least 20 times. Check for duplicate trees, missing trees, stale batches, and growing renderer counts.
4. **Visibility/collision during pending apply:** hide a chunk or move the collision anchor while its spawn queue is non-empty. Confirm old slots obey `forceRenderingOff` and collider state.
5. **Shadow cutoff:** compare near LOD0–LOD3 shadows against the old build; confirm far LOD4 and combined impostors no longer cast shadows.
6. **Tree felling:** fell a tree during chunk refresh and during a representation transition. Confirm felling animation, stump/log creation, and preservation of the active falling object.
7. **Stale kit:** verify Tree Studio marks the current Kit stale, bake the Active Set, stop/start Play Mode, and confirm the loaded build ID and fingerprint match.
8. **Performance capture:** use a built Player, fixed seed/position/FOV/quality preset. Capture CPU/GPU frame time, batches, SetPass, triangles/vertices, shadow caster cost, grass tile count and tree instance count. Compare stationary view, camera rotation, chunk crossing and initial load.

## Sign-off limits

- Source-level corrections are not proof of correct Unity rendering or physics behavior.
- No 100×/1000× performance claim is made. The actual gain must be measured.
- No visual-quality reduction was applied to hero tree geometry or grass density.
- No Unity Editor, Play Mode, Frame Debugger, Profiler or target-hardware test was available during this source correction.


## Follow-up — GPU Resident Drawer eligibility, 2026-12-28

### TREE-RUNTIME-005 — Tree LODGroups opted themselves out of GPU Resident Drawer (High)

**Project configuration evidence:**

- `Assets/Settings/PC_RPAsset.asset` has `m_GPUResidentDrawerMode: 1` and `m_GPUResidentDrawerEnableOcclusionCullingInCameras: 1`.
- `Assets/Settings/PC_RPAsset.asset.meta` GUID matches the PC quality profile's `customRenderPipeline` reference.
- `Assets/Settings/PC_Renderer.asset` has `m_RenderingMode: 2`; Unity URP's `RenderingMode.ForwardPlus` enum value is 2.
- `ProjectSettings/GraphicsSettings.asset` has `m_BrgStripping: 2`; Unity's `BatchRendererGroupStrippingMode.KeepAll` enum value is 2.
- `PC_RPAsset` has SRP Batcher enabled.

The project-level prerequisites are therefore already set: Forward+, GPU Resident Drawer, GPU occlusion culling, SRP Batcher and Keep All BRG shader variants. The key tree-specific exclusion found in this audit was the generated LODGroup's animated cross-fade flag, not a missing global graphics setting.
- Both tree shaders include URP's DOTS pragma include and GPU instancing variants.
- Tree renderers use Blend Probes and no custom probe anchor is assigned.
- Normal pooled trees have no per-renderer MaterialPropertyBlock. `ChoppableTree` applies blocks only while a tree is falling and `ConfigureWorldIdentity` clears them before the pooled tree is reused.

**Confirmed exclusion:** `TreeKitBuilder` set `LODGroup.animateCrossFading = true`. Unity 6000.7 lists "LODGroup Animate Cross-fading enabled" as a GPU Resident Drawer exclusion cause. The tree renderers therefore could not use the already-configured GPU Resident Drawer while this flag was set.

**Correction in BuildRevision r3:**

- Disable animated/time-based cross-fading on generated tree LODGroups.
- Keep `LODFadeMode.CrossFade` and use a 0.25 screen-relative transition width per LOD for static dither cross-fading.
- Extend `ValidateBakedKit` so a future build fails instead of silently publishing a Kit with animated cross-fading or an invalid static fade width.
- Increment the build revision so Tree Studio marks all existing generated prefabs stale and requires a fresh bake.

This preserves screen-space LOD cross-fading while removing the documented GPU Resident Drawer exclusion. The existing card and impostor shaders already compile `LODFadeCrossFade`, so the static transition path is present in shader source.

**Important limits:** GPU Resident Drawer coverage is per renderer and must be inspected in Unity's Rendering Profiler/Frame Debugger. A renderer can still be excluded for another reason or fall back while a per-renderer MaterialPropertyBlock is active (for example, during tree felling). This source change is not proof that every tree renderer is instanced in the built Player.

References:
- Unity 6000.7 GPU Resident Drawer exclusion reasons: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-exclusion-reasons-reference
- Unity 6000.7 GPU Resident Drawer requirements: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer
- Unity 6000.7 LOD cross-fade configuration: https://docs.unity.com/en-us/engine/6000.0/manual/analysis/graphics-performance-profiling/simplifying-distant-meshes-with-level-of-detail-lod/class-lodgroup
- Unity issue UUM-91634: https://issuetracker.unity.com/issues/3427

### Additional deletion review

No files were deleted in this follow-up. No generated prefab was manually edited. The existing Active Set must be rebuilt through Tree Studio so that the generated prefab data and its stable `Kit.asset` reference match BuildRevision r3.


### TREE-RUNTIME-006 — Far impostor bounds omitted shader wind displacement (Medium)

**Evidence:** the impostor vertex shader calls `SPWindOffset` after converting each vertex to world space. `KAVSTreeChunk.ApplyFarImpostor` previously accumulated bounds from the static source mesh only. The supported global wind strength and material wind amount both reach 2; the shader's maximum horizontal displacement is approximately 1.06 world metres. The renderer's custom bounds therefore did not fully enclose its animated geometry, allowing frustum or GPU occlusion culling to remove a tree before its visible wind-deformed silhouette left the camera.

**Correction:**

- Expand each far tree's horizontal bounds by 1.1 m and vertical bounds by 0.05 m, covering the shader's supported wind range.
- Validate the per-vertex pivot/yaw buffer count before publishing. If the combined mesh vertex count differs, cancel publication and log an explicit error instead of rendering a corrupted batch with missing UV3 pivot data.
- Remove `Mesh.RecalculateBounds()` from the far-batch build. Its result was immediately overwritten by the custom pivot-aware bounds, so it was a redundant full vertex scan on the main thread.

**Validation limit:** this is a source-derived conservative bound. Confirm in Play Mode at maximum `KAVSTreeWind.strength` and material `_WindAmount`, while moving the camera along frustum edges and through GPU-occluded forest rows.


### TREE-RUNTIME-007 — InfiniteTerrain cleared Props before scheduling a tree LOD-mode refresh (High)

**Evidence:** both the nearest-first refresh pass and the retained-active-chunk pass called `ClearProps(chunk)` when `chunk.hasIndividualTrees` no longer matched `IsIndividualTreesWanted`. `ClearProps` disabled the existing Props mesh and cleared `KAVSTreeChunk`; only afterward did the code queue a new `BuildPropsJob`. This created a gap covering job scheduling, Burst execution, result application and incremental tree spawning. The earlier `KAVSTreeChunk.BeginApply` correction alone could not close this gap because it ran after the old representation had already been cleared.

**Correction:**

- A mode mismatch now queues a Props refresh without clearing the currently published chunk.
- `QueueProps` and `PumpProps` allow an already-populated chunk to schedule work only when its requested tree representation differs from the published mode.
- `FinishProps` recognizes a representation-only refresh. Since bushes and rocks are unchanged by the interactive/impostor switch, it preserves the current Props mesh and only stages the new tree layout.
- The existing `KAVSTreeChunk` transaction keeps the old far batch or active prefab roots visible until the new representation is complete.
- If a representation-only apply fails, the last published Props mesh/tree layout is retained and the staged tree queue is allowed to continue/retry rather than being unconditionally cleared.
- `PumpProps` now discards queued coordinates whose chunk GameObject was deactivated before scheduling, avoiding wasted Burst work on stale queue entries.

**Transition contract:** for an in-range chunk, the published representation remains visible while the replacement job runs. At commit time, the new representation is built first; only then does `KAVSTreeChunk.CompleteApply` disable the old representation. The same contract applies in both directions.

**Validation required:** move across the interactive boundary repeatedly, including while props jobs are in flight. Confirm there is no blank chunk, no duplicated representation after completion, no stale collision, and no lost felling state. This is not yet a Play Mode result.


### TREE-RUNTIME-008 — Harness compile contract and refresh-queue regression test

The first CI attempt built the Unity Player successfully but the terrain Harness did not compile because `Harness/Stubs/TreeRuntime.cs` lacked the current `ITreeKitRuntimeSource` interface and the expanded `KAVSTreeChunk` diagnostic/signature surface.

**Correction:** the compile-only stub now mirrors the interface properties consumed by `InfiniteTerrain`, the four-argument `BeginApply` contract, and the tree count/pending count diagnostics. The stub remains intentionally inert and is not treated as a test of the actual tree lifecycle.

**Regression test added:** `Harness/Tests/IntegrationTest.cs` now verifies that a populated active chunk whose published mode is far impostors can queue an interactive-mode refresh while retaining `hasProps` and the old published mode. It also verifies that a chunk already in the requested mode does not enqueue a redundant rebuild.

This tests the queue admission contract. It does not simulate Unity renderer publication, GPU culling, shadows, or the real `KAVSTreeChunk`; those remain Editor/Player checks.


## Follow-up — Harness alignment, forest scaling guidance and deletion candidates

### TREE-RUNTIME-009 — Harness still described the retired tree-mesh path

The next CI pass found that the old `CoreTest` still expected `BuildPropsJob.makeChoppableTrees` and expected far-tree mesh vertices to be generated by the job. That path no longer exists: `BuildPropsJob` emits `TreeSpawnData`; `KAVSTreeChunk` selects individual prefab instances or far impostors at runtime. The Harness UnityEngine stub also lacked `GameObject.activeInHierarchy`, which current `InfiniteTerrain` uses.

**Correction:**

- Replaced the retired near/far geometry assertions with tests for deterministic `TreeSpawnData`, exclusion of felled IDs, and zero tree records when `makeTrees=false`.
- Added hierarchy-aware `activeInHierarchy` to the compile-only UnityEngine stub.
- Kept the separate representation-refresh queue regression test. It verifies queue admission and preservation of the previous mode while work is pending; it does not pretend to execute the real renderer swap.

### Rendering architecture guidance applied to KAVS

Sources reviewed:

- Unity 6.7 GPU Resident Drawer exclusion reference: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-exclusion-reasons-reference
- Unity GPU Resident Drawer performance considerations: https://docs.unity.com/en-us/engine/6000.6/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-performance
- Mega Cat Studios / Unity, *Rendering at scale: Efficient strategies for massive object counts* (2026-08-14): https://unity.com/blog/rendering-at-scale-efficient-strategies-for-massive-object-counts

Applied conclusions:

- Profile CPU and GPU separately before selecting the next optimization. GPU Resident Drawer primarily reduces CPU draw submission and can slightly increase GPU workload; it is not a triangle reducer.
- Keep interactive/choppable trees dynamic and eligible for GPU instancing. Static batching is for truly static objects; do not mark choppable trees static.
- KAVS already avoids per-tree `Update` loops: `ChoppableTree` and `KAVSTreeInfo` have no per-frame callbacks; wind is driven by one global `KAVSTreeWind.Update` and vertex-shader deformation.
- Keep the existing shared tree materials, DOTS-capable shaders, per-tree LODs, and far impostor batches. Do not replace them with a custom BRG until the Rendering Profiler shows a remaining CPU draw-submission bottleneck.
- Grass already uses `Graphics.RenderMeshPrimitives` and per-tile instance buffers. It is not made cheaper by the tree GPU Resident Drawer change. If a capture identifies grass as the remaining bottleneck, investigate finer spatial culling or a dedicated BRG/compute-culling path before reducing density or blade quality.
- The PC renderer already uses Forward+ and Depth Priming Auto. Static batching has no explicit Standalone override in `ProjectSettings/ProjectSettings.asset`; it was not changed globally in this pass because that could affect unrelated static world geometry. Confirm the effective Player setting in Editor before changing it.

### Exact generated-asset deletion plan

**Keep now:**

- Active generated generation: `Assets/Game/World/Trees/Generated/TreeKits/Build_20261228_150742_063_63e65bec/`
- Stable runtime pointer: `Assets/Game/World/Trees/Resources/KAVSTreeKit/ForestKit/Kit.asset`

The stable `Kit.asset` currently references that generation. Deleting it now would break the runtime kit. No other old generated Tree Kit generation was found in the audited tree; no orphan or missing `.meta` files were found in the 708-file metadata check.

**Candidate only after a successful r3 Bake & Apply:**

- `Assets/Game/World/Trees/Generated/TreeKits/Build_20261228_150742_063_63e65bec/`

After the new generation is active, run Tree Studio **Cleanup → Analyze**. Delete this old generation only if the cleanup tool marks the entire generation safe after recursive dependency analysis. The current `BuildActiveSet` operation preserves previous generated generations; it removes its temporary staged `Kit.asset` wrapper after activation and only removes a newly created staging folder on build failure. It does not automatically delete the previous active generation.

**Not approved for deletion:** stable `Kit.asset`, shared card/impostor materials, atlases, active prefabs/meshes, any referenced asset, or any `.meta` file considered independently. No deletion was performed in this audit.

### Validation status at this revision

- Unity Player build succeeded on an earlier source commit containing the runtime transition and LOD changes.
- The latest CI run for `9248d121397a25d9b44d8b6bacb6b594daf491c5` is still in progress; do not treat it as passed until its completed result is available.
- No Unity Editor/Play Mode, Rendering Profiler, Frame Debugger or target-GPU capture has been run in this session.
- No FPS multiplier is claimed. The next performance decision must use a built Player capture with fixed seed, camera/FOV and quality preset.
