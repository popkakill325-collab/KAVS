# Performance Regression Review — 2026-12-26

## Scope and comparison points

- Review branch: `audit/full-project-current-2026-12`
- Initial comparison HEAD: `63b41e79e4e78b92c71c83292111922a5aa625ac`
- Latest code changes: TerrainCollider activation fix `98e40cb97c735c9e4c84f66a259f2728640860e9`, comment clarification `352b9084e915ba89adb444b0cecffb8cd53ce38f`, grass streaming profiler markers `078f50b1f2a00831b5cd54fcca36bab443c47988`, chunk-boundary refresh subphase markers `8371bece354735265cd36640de221795c6831665`, prop-queue ordering optimization `a8dcd0182ada7b21e19e8105e03c341a07677697` / `c2ddb5a216e0263912ff90a4a1dff2453a89328d`, prop/grass cleanup-search markers `94e19ee04d6a721e1b8ee2082f952473ab324e6f` / `5c14c7a6914b6933f616500a3ec220a6c26d0af9`, airborne sprint gating `7cf269cbd4d2ef1cd1525ff8059a80f9f85291ac`, zero-copy ownership transfer for completed grass job lists `807fdb1ee610d0a623011037aa2979d047bc6555`, grass heightmap cache expansion `4c19f41ccb526ad875a671ea03caaba0d9589476`, empty-list ownership cleanup `2ddffbdfd2440ad6ef9d923aa29a2bba22c16075` / `5e7cc2939cbe5a27b8f6cecc7f691a93e8279181`, cut-snapshot revision filtering `6b45ef0ff3b0e63dd94f3fd6a52484578cd3dbda` / `b4aeaa1c3162203bb8da180c1c45f69d43128157`, pending-cut profiler marker `4bc0b8adc587267ecb5647618d0ddb02a9eb65f2`, no-new-cut fast path `92297e020144415770153ffc53efb3ea8ae27d64`, and binary-search cut filtering `1b3b247b25a2e9348d77673bc22c64a089539e82`.
- Exact pre-audit base: `feature/player-physics` at `4d7e3c4d4ecda76bcb1366f526f6777b1cb39ec9`
- Initial comparison difference: 62 commits ahead, 37 changed files; the current branch also contains the targeted TerrainCollider fix and its comment-only clarification.
- `main` is older than the pre-audit base and is not the correct A/B baseline for attributing this audit's changes.
- At the time of this review, the remote repository exposed four branches: `main`, `feature/player-physics`, `audit/full-project-2026-12`, and `audit/full-project-current-2026-12`. No separate tree-system branch was present in that branch list.

This is a static comparative review. It does not claim a Unity Profiler capture, a local PlayMode run, or an A/B runtime performance result.

## Findings relevant to the reported hitches

### 1. Terrain chunk scheduler was not materially changed by this audit

The current `InfiniteTerrain` implementation still uses the existing scheduling/pump structure for terrain jobs, props jobs, alphamap upload, heightmap synchronization, LOD refresh, neighbor refresh, and grass work. The audit did not rewrite the chunk queue, job quotas, per-frame application limits, or main-thread work-budget mechanism.

The `InfiniteTerrain.cs` changes relative to the exact base are:
- Sanitize missing `TerrainNoise` / `TerrainPalette` references during setup.
- Derive Terrain vertical bounds from the sanitized `NoiseParams` instead of raw inspector values.
- Expand procedural props mesh horizontal bounds from 5 m to 8 m.

Therefore, the static diff does not support a claim that the audit rewrote or inherently made the Terrain streaming scheduler more expensive. Runtime hitches still need attribution from Profiler data.

### 2. Props bounds expansion is a plausible visibility-cost regression

Commit `edc8ca36ac` changes each combined props mesh bounds from a 5 m horizontal margin to 8 m. This was intended to prevent large tree crowns and boulder clusters from being culled at chunk edges.

Trade-off: larger bounds can keep a chunk renderer considered visible when more of its actual geometry is outside the camera frustum, and can affect shadow-caster culling as well. This can increase rendered props work without increasing object count or necessarily producing an obvious draw-call increase.

Status: plausible GPU/render-culling cost; not proven to cause the reported streaming hitches. Must be profiled against the 5 m baseline before retaining.

### 3. High-quality SMAA adds a per-frame rendering pass

Both MainMenu and GameWorld cameras changed from no post-process antialiasing to High-quality SMAA.

Trade-off: this improves edge quality but adds a full-screen post-processing cost. It is a steady rendering cost rather than an obvious explanation for repeated CPU-side chunk streaming stalls.

Status: runtime GPU cost not measured. It should be included in the A/B isolation, not assumed free.

### 4. Terrain shader keyword changes increase variant count

The runtime-created Terrain shader and basemap shader changed selected local keywords from `shader_feature_local` to `multi_compile_local` to prevent required runtime combinations being stripped from player builds.

Trade-off: more shader variants are retained/compiled. This is principally a build size, memory, and possible first-use shader compilation consideration; it is not evidence of recurring per-chunk CPU work. No shader warmup or runtime compilation profile was captured.

Status: retain only after verifying actual player-build rendering and first-use behavior. Do not attribute recurring hitches to this change without a capture.

### 5. Grass changes are mostly allocation/lifecycle corrections

Relative to the exact base:
- Grass job cleanup now isolates completion/disposal failures.
- Flower output NativeList capacity is sized to the job's maximum candidate count instead of 64; this removes avoidable growth/reallocation in the job.
- Grass tile horizontal bounds increase from `tileSize + 1` to `tileSize + 1.5`.
- CPU cut/trail timestamps now use `Time.time` to match URP shader `_Time.y`.

The preallocation is intended to reduce job allocation overhead. The slightly larger tile bounds can increase culling conservatism, but the change is small. No evidence currently shows these changes causing the reported hitch pattern.

### 6. Forced TerrainCollider enable is a no-op in the current serialized GameWorld scene

The bootstrap now forces `terrain.colliders = true` if disabled, because player spawning waits for a TerrainCollider. However, the current GameWorld scene already serializes `colliders: 1` at the pre-audit base. This guard therefore does not change the default scene's collider setting during an ordinary run.

The audit also adds `Physics.SyncTransforms()` during fall recovery; that is an exceptional recovery path, not a per-frame streaming operation.

### 7. Player physics delta cap changes hitch response, not the source of the hitch

The audit added `MaxPhysicsDeltaTime = 0.05f` and uses the capped value for acceleration integration and the single `CharacterController.Move` displacement.

This bounds movement after a long frame but discards the portion of elapsed frame time above 50 ms for locomotion integration. It can change displacement and momentum recovery during a hitch. It does not reduce the CPU/GPU work that caused the hitch.

Status: needs PlayMode verification; do not describe it as a performance fix. Compare movement with the exact base under controlled frame hitches.

### 8. Airborne sprint was pre-existing and is now corrected

The exact pre-audit base selected `SprintSpeed` whenever `_input.sprint` was held, regardless of ground contact. This was not introduced by the audit, but it was an unresolved defect reported during testing.

Commit `7cf269cb` gates sprint speed and the public `IsSprinting` state to grounded movement or swimming. Jumping now removes the sprint multiplier immediately; swimming retains its separate sprint mode. Run #189 passed the Unity Player build and configured Harness tests for this change.

Directional air steering remains unchanged: the controller still applies movement input directly in the air. That is a separate behavior requiring a deliberate control model and PlayMode tuning.

### 12. Chunk-boundary refresh bypasses the main-thread work budget

`RefreshWanted` runs synchronously only when the player enters a different chunk. On that boundary frame it:
- scans the active chunk dictionary to find and recycle out-of-range chunks;
- rebuilds the wanted-coordinate queue by traversing every offset in the preload ring;
- scans all active chunks again to change visibility, toggle colliders, clear props, and queue Terrain neighbor/LOD updates;
- scans active chunks again to clear props outside the retention radius, then rebuilds the nearest-first props queue from pre-sorted offsets (the repeated per-boundary sort has since been removed in commits `a8dcd018` / `c2ddb5a2`).

Unlike the later pumps, this method does not call `HasMainThreadWorkBudget()` or yield between chunk operations. The 1.5 ms work budget therefore does not protect the boundary-frame refresh itself. This is a credible cause of periodic chunk-boundary spikes, especially with larger view distances or many resident chunks. It is pre-existing at the exact pre-audit base, not a change introduced by the current audit.

The existing `KAVS.Terrain.RefreshWanted` marker wraps the whole method. Commit `8371bece` adds child markers `KAVS.Terrain.RefreshRecycle`, `KAVS.Terrain.RefreshQueue`, `KAVS.Terrain.RefreshActive`, and `KAVS.Terrain.RefreshPropsQueue` to isolate the expensive phase. If the refresh phases dominate the hitch frame, the correct next change is a nearest-first incremental queue with a bounded per-frame operation budget. That refactor must preserve immediate nearby visibility and collider correctness; it should not be attempted blindly without measuring these markers first.

### 9. New-chunk TerrainCollider activation could request unnecessary heightfield work

Static call-order finding in the pre-fix code:
- `Terrain.CreateTerrainGameObject(data)` creates an active Terrain GameObject with a TerrainCollider.
- The chunk root is hidden while data is prepared, but when the chunk becomes publishable the code previously activated the root before calling `UpdateCollider`.
- `UpdateCollider` then disabled colliders outside `colliderRadius`. That ordering allowed a newly created, default-enabled TerrainCollider to become active briefly even when the chunk was not supposed to participate in gameplay physics.
- Unity documents TerrainCollider as heightmap-based: PhysX generates its collision geometry from the assigned TerrainData heightmap, and Unity automatically generates Terrain colliders when creating a Terrain. This makes the transient activation a legitimate unnecessary-physics-work candidate, although documentation alone cannot prove its exact synchronous cost on this project/hardware.

**Fix in `98e40cb9`:**
- Deactivate the new Terrain surface during configuration.
- Explicitly disable its TerrainCollider before assigning/publishing the TerrainData.
- Keep the collider disabled while activating the chunk root, then let `UpdateCollider` enable it only when the chunk is inside the configured collider radius.
- Add the `KAVS.Terrain.UpdateCollider` Profiler marker so the required collider-enable path can be measured separately.

This does not reduce Terrain heightmap resolution, collider accuracy, view distance, vegetation density, or visual quality. It removes only the unnecessary activation path for chunks outside the collision radius. Colliders inside the required radius are still enabled normally.

**Validation status:** source/diff reviewed. Unity Player build and Harness run #181 passed for the TerrainCollider activation fix. The later profiler-marker-only commits were not included in that run. Runtime Profiler A/B is still required to establish whether this was a material contributor to the reported hitch.

### 10. The main-thread work budget is a soft budget, not a hard frame-time cap

`HasMainThreadWorkBudget()` is checked before scheduling/applying work, but Unity API calls already in progress cannot be interrupted. In particular:
- `FinishTerrain` rents/creates a Terrain chunk, copies 65×65 height samples into a managed array, and calls `TerrainData.SetHeightsDelayLOD`.
- `PumpTerrainAlphamapApply` converts and uploads one 32-row alphamap batch per call.
- `PumpTerrainHeightmapSync` calls `TerrainData.SyncHeightmap` before publishing the chunk.
- `CreateUnityTerrainSurface` creates/configures Unity Terrain objects on the main thread.

The current implementation already spreads alphamap uploads and heightmap synchronization across frames. The remaining indivisible native calls can still exceed the 1.5 ms budget individually. Do not lower heightmap/alphamap resolution to hide this. First measure the existing markers (`KAVS.Terrain.FinishTerrain`, `CreateSurface`, `SetHeightsDelayLOD`, `SetAlphamaps`, `SyncHeightmap`, and the new `UpdateCollider`) on a long frame.

### 11. Terrain Jobs are Burst-compiled; ordinary completion is guarded by IsCompleted

`BuildTerrainHeightmapJob` and `BuildTerrainAlphamapJob` are Burst-compiled `IJobParallelFor` jobs. The normal terrain and props pumps call `JobHandle.Complete` only after `IsCompleted` is true; Unity documents that `Complete` returns immediately for an already-completed job. This makes an unconditional main-thread wait in the ordinary chunk path less likely than a costly Unity native apply/activation call.

The props builder is a Burst `IJob` (single Execute on one worker), while Terrain height and alphamap generation use parallel jobs. A long props job can still occupy a worker and delay other job chains; Unity recommends splitting long-running jobs because they do not yield. This remains a secondary profiler hypothesis, not a proven regression. The core `ChunkJobs.cs` file is byte-identical to the exact pre-audit base.

### 13. Grass tile release and GPU-buffer creation are outside the Terrain pump budget

`KavsGrass.LateUpdate` calls `Unload` independently of `InfiniteTerrain`'s main-thread work budget. When tiles leave the grass radius or their Terrain chunk is recycled, `Unload` can release multiple tiles in one frame. Each tile can release two `GraphicsBuffer` objects and dispose its persistent NativeArrays. The same grass streaming path creates a new `GraphicsBuffer` and uploads its contents with `SetData` when a tile job is applied.

These operations do not change Terrain heightmap generation, but their timing can coincide with chunk transitions and appear as a chunk-loading hitch. They must be distinguished from `FinishTerrain` and collider work before changing either system.

**Instrumentation in `078f50b1`:** added nested markers `KAVS.Grass.Unload`, `KAVS.Grass.ReleaseTile`, `KAVS.Grass.ReadTerrainHeightmap`, `KAVS.Grass.CreateBuffer`, and `KAVS.Grass.UploadBufferData`. The existing `KAVS.Grass.Apply` marker remains the outer apply scope. These markers do not change grass density, geometry, draw behavior, or buffer lifetime.

Status: instrumentation is included in successful Unity CI run #189 (the earlier nested markers) and later refresh/cleanup marker commits. The markers only establish compilation; they do not prove the measured cost. Do not introduce pooling or defer releases until the Profiler shows that tile release or buffer creation is materially contributing to the long frame.

### 14. Remove per-boundary prop-queue sort without changing candidate membership

Before the fix, `RefreshWanted` iterated the active chunk dictionary to collect eligible prop chunks, then sorted that list by squared distance to `lastCenter` on every player chunk-boundary crossing.

The `ringOffsets` list is already constructed during `Setup` and sorted once by squared distance. The new implementation:
- retains the existing active-chunk pass that clears props outside the retention radius;
- walks the pre-sorted offsets from nearest to farthest;
- stops as soon as the offset distance exceeds `treeRadius`;
- adds only active, visible, not-yet-built, non-pending chunks.

This removes the repeated `O(n log n)` sort from the boundary path and replaces it with a bounded nearest-first lookup over precomputed offsets. Candidate membership is equivalent for visible active chunks because their coordinates are inside `EffectiveViewRadius`, which is never greater than `EffectivePreloadRadius`, the radius used to build `ringOffsets`. No vegetation density, visibility radius, or mesh quality is changed.

The ordering among chunks at exactly equal squared distance can differ because `List.Sort` is not stable; all such chunks remain in the same distance tier. The nearest-first scheduling contract is preserved.

### 15. Airborne sprint multiplier was a confirmed movement defect

The previous target-speed selection applied `SprintSpeed` whenever Shift was held, regardless of ground contact. This allowed the sprint speed target to remain active after jumping. The fix gates sprint mode to grounded movement or swimming, both in the movement speed selection and the public `IsSprinting` state used by player audio.

This removes the sprint multiplier while airborne. It does **not** yet change directional air steering: the controller still applies the current movement direction as direct horizontal control in the air. That is a separate locomotion behavior and requires its own controlled tuning/PlayMode verification rather than being conflated with sprint.

### 16. Remove the second persistent grass-instance copy during tile publication

Before the fix, a completed grass job held its output in persistent `NativeList<GrassInstance>` buffers. `TryApplyNext` then allocated new persistent `NativeArray<GrassInstance>` buffers, copied every blade and flower into them, uploaded those copies with `GraphicsBuffer.SetData`, and finally disposed the job lists.

That meant the main thread performed an avoidable full CPU copy and persistent allocation for every published grass tile, while both source and destination allocations were alive.

The new ownership flow transfers the completed job's `NativeList` storage directly to the resident `Tile`:
- call `Complete` before transferring ownership;
- assign each completed list to the tile and reset the pending owner's field to `default`;
- use `NativeList.AsArray()` for CPU cuts, dirty-range uploads, and `GraphicsBuffer.SetData`;
- dispose transferred lists through `Tile.Dispose`, while the pending `finally` block disposes only lists that were not transferred.

This removes one full CPU copy and one extra persistent allocation per non-empty grass buffer without changing generated instances, their order, density, positions, colors, or GPU buffer contents. The required GPU upload remains. Error paths were checked: if either upload fails, the tile disposes any storage already transferred, and the pending object disposes any storage it still owns.

**Validation status:** GitHub Actions run #193 passed the Unity 6000.7.0f1 Player build and all configured Harness tests for NativeList ownership transfer, empty-list cleanup, and the 16-entry heightmap cache. Empty output lists are released instead of being retained as unused tile capacity. Non-empty NativeLists retain their preallocated candidate capacity, which can exceed their final length; this trades some bounded resident CPU memory for removing the main-thread copy/allocation. PlayMode profiling is still required to quantify the frame-time improvement.

### 17. Grass heightmap cache now covers the maximum nearby Terrain footprint

The grass radius can reach 75 m. With the enforced minimum Terrain chunk size of 64 m and four grass tiles per side, the radius can intersect a 4×4 Terrain-chunk neighborhood. The previous cache held only eight complete Terrain heightmaps, so an interleaved nearest-first tile schedule could evict a still-needed chunk heightmap and call `TerrainData.GetHeights` again later.

The cache is now bounded at 16 entries, enough for that maximum 4×4 neighborhood. At the project's 65×65 heightmap resolution, the raw height samples occupy about 265 KiB for all 16 entries. This does not change terrain resolution or grass generation; it only retains already-read CPU heightmaps longer. The `KAVS.Grass.ReadTerrainHeightmap` marker can verify whether misses fall in the actual player path.

### 18. Do not reapply cuts already included in a grass job snapshot

The grass job copies the current `cuts` list into a NativeArray and applies those cuts in `BuildGrassTileJob.CutTimeAt`. Before this fix, `Upload` then iterated the entire current `cuts` list again and scanned every emitted blade/flower instance for every historical cut, even though the job had already applied all cuts present when it was scheduled.

Each cut now receives a monotonically increasing revision. The pending tile records the revision included in its job snapshot. During publication, the main thread applies only cuts with a newer revision—the cuts that could have happened while the job was running. This preserves the race-safe behavior for mowing during generation while avoiding repeated full instance scans for old cuts.

The `KAVS.Grass.ApplyPendingCuts` marker isolates the remaining post-snapshot work. The job still applies its captured cuts exactly as before; no cut geometry or regrowth timing is changed.

**Validation status:** static ordering/ownership review completed. Run #198 is validating the latest binary-search implementation. PlayMode testing should include mowing while a tile job is pending to verify that the newly added cut is applied on publication.

## Configuration clarification

The GameWorld scene serializes `viewRadius: 22`, but `KavsGameWorldBootstrap.ApplyGraphicsSettings` overwrites it before rebuilding Terrain using the saved `kavs.viewDistance` preference. With the default preference index 1, the runtime value is 4 chunks; the available preset values are 2, 4, 6, 8, and 10. This behavior is present at the pre-audit base.

A previous preliminary note saying the scene's 22-chunk value was effectively clamped to 10 was inaccurate. The runtime bootstrap override is the relevant behavior.

The PC URP asset's serialized defaults at both base and HEAD are identical: render scale 1.0, shadow distance 120 m, 4 cascades, and 2048 main-light shadow map. These match the High graphics preset. The Ultra preset would request render scale 1.10, shadow distance 150 m, and 4096 shadow map, so the selected PlayerPrefs preset matters when testing.

## Validation state

- GitHub Actions run #180 passed for the earlier code HEAD `63b41e79e4e78b92c71c83292111922a5aa625ac`.
- GitHub Actions run #181 completed successfully for the TerrainCollider activation fix at `98e40cb97c735c9e4c84f66a259f2728640860e9`.
- GitHub Actions run #184 passed for the refresh subphase profiler-marker commit `8371bece354735265cd36640de221795c6831665`.
- Run #185 completed the Unity 6000.7.0f1 Player build and all configured Harness tests successfully for `a8dcd0182ada7b21e19e8105e03c341a07677697` (prop-queue sort removal).
- Run #189 passed the Unity 6000.7.0f1 Player build and all configured Harness tests for airborne sprint gating at `7cf269cbd4d2ef1cd1525ff8059a80f9f85291ac`.
- Runs #190–#192 were cancelled by subsequent pushes while queued.
- Run #193 passed the Unity Player build and all configured Harness tests for NativeList ownership, empty-list cleanup, and the 16-entry heightmap cache at `5e7cc2939cbe5a27b8f6cecc7f691a93e8279181`.
- Run #198 is validating the latest code HEAD `1b3b247b25a2e9348d77673bc22c64a089539e82`, including post-snapshot cut filtering, its binary-search fast path, and the profiler marker. This run must pass before the latest cut-filtering code is called CI-validated.
- CI validates compilation and the configured Harness targets; it does not establish stable frame time, prove absence of streaming hitches, or validate TerrainCollider activation and grass buffer release cost in PlayMode.
- No Unity Profiler capture or A/B runtime result is available in this review.

## Required next steps before accepting the branch

1. Capture a long-frame CPU Timeline while crossing a chunk boundary. Compare `KAVS.Terrain.RefreshWanted` and its `RefreshRecycle` / `RefreshQueue` / `RefreshActive` / `RefreshPropsQueue` children, `KAVS.Terrain.UpdateCollider`, `FinishTerrain`, `CreateSurface`, `SetHeightsDelayLOD`, `SetAlphamaps`, `SyncHeightmap`, `KAVS.Grass.Unload`, `KAVS.Grass.ReleaseTile`, `KAVS.Grass.CreateBuffer`, and `KAVS.Grass.UploadBufferData`.
2. Isolate the audit-only rendering changes: props bounds 8 m vs 5 m, SMAA on vs off, and selected graphics preset. Change one variable at a time.
3. Compare the exact base `4d7e3c4d4ecda76bcb1366f526f6777b1cb39ec9` against current HEAD under the same seed, view distance, graphics preset, camera route, and build configuration.
4. Verify physics separately: sprint must not accelerate in air unless explicitly intended; air steering must have a deliberate, bounded control model; compare hitch behavior with and without the 50 ms integration cap.
5. Do not merge this branch until the recurring hitch source is identified, the relevant regression is removed or justified with measurements, and the gameplay checks pass.

## Current disposition

**NOT READY FOR ACCEPTANCE.** The unnecessary TerrainCollider activation path is corrected; the per-boundary prop-queue sort is removed; airborne sprint is gated; and the redundant grass CPU copy is removed. Runtime impact and the remaining unbudgeted refresh/Unity API costs still require Unity PlayMode profiling. Graphics settings were not changed. This report commit itself changes documentation only.

## Implementation follow-up — 2026-12-27 (`archive/KCC-WORK-2026-12-27`)

The source-level follow-up addresses the three streaming candidates identified above. These commits do not claim a measured frame-time improvement; they make the suspected unbounded work incremental and remove avoidable stale uploads.

- `8724179` — `KavsGrass.TryApplyNext` now completes a ready tile job and checks that its source Terrain chunk is still active and the tile remains inside the existing retention radius before allocating or uploading any `GraphicsBuffer`. Stale completed results release their NativeLists without GPU allocation. Jobs that are still running are not force-completed or cancelled; they remain pending until the normal completion path can safely release their output.
- `c57ba52` — `KavsGrass.Unload` immediately removes stale tiles from the draw dictionary, then queues their resource release. The streaming pump releases at most one tile per frame (up to two GraphicsBuffers plus its NativeLists). A full world/component clear drains the queue synchronously as lifecycle cleanup.
- `4d1e3c9` — the Terrain-unavailable cleanup condition also checks `pendingRelease`, so queued buffers are drained if the Terrain source is disabled or not ready. The no-camera branch continues pumping the deferred release queue as well.
- `a9d9b4f` — `InfiniteTerrain.RefreshWanted` is now `BeginRefreshWanted` plus `PumpRefreshWanted`. The nearest-first `ringOffsets` queue is populated in bounded batches (64 offsets maximum per frame); the refresh itself has a 0.45 ms soft sub-budget, further limited by the configured Terrain work budget. Active visibility/collider/LOD updates are processed incrementally, then obsolete chunks are recycled incrementally.
- The active-dictionary scan persists its enumerator across frames. `PumpTerrainHeightmapSync` does not publish new entries while that enumerator is alive; recycling begins only after enumeration completes. `ClearAll` invalidates the enumerator before clearing the dictionary. Static call-site review found structural writes to `active` only in `PumpTerrainHeightmapSync`, `Recycle`, and `ClearAll`, with those operations gated/ordered around the enumeration.
- Existing terrain heightmap resolution, alphamap resolution, visible radius, collider radius, grass radius, grass density, geometry generation, and material quality are unchanged.

**Validation state:** Git diff and source-level invariants were reviewed, including branch/file SHA verification. No Unity compilation, Play Mode, Profiler capture, Player build, or Harness run was performed for these commits. The next acceptance gate remains a Timeline capture on the same seed/preset/route, checking `KAVS.Terrain.RefreshWanted` children, `KAVS.Grass.Unload`, and `KAVS.Grass.ReleaseTile`. Do not describe the changes as a proven FPS improvement until that capture exists.


## Integration status follow-up — 2026-12-28

This review is a historical static comparison of `audit/full-project-current-2026-12` against its recorded feature baseline. Statements above about the then-current `main`, branch inventory, and unmerged tree work describe the repository on 26 Dec only; they are not a current status report for `main` after PR #17. The current integrated baseline is merge commit `3d8a33237d7d506bbb26b4551dc1f77041418949`. The original hypotheses (props bounds, SMAA, shader variants, grass bounds/lifecycle) remain hypotheses unless a current Unity Profiler A/B capture confirms or rejects them. Use `Documentation/Performance/OPTIMIZATION_PLAN.md` and the current runtime audit for present-day architecture and open verification work.
