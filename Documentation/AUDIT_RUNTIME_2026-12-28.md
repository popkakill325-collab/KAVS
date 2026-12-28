# KAVS — runtime audit, 2026-12-28

## Scope and baseline

- Repository: `popkakill325-collab/KAVS`.
- Audited branch at the time of review: `work/MAIN-2026-12-27` (subsequently merged into `main` by PR #17).
- Audit baseline: `176ef42b85a50df7f2fe3b8aaed47a80d9697e55`.
- Runtime correction: `ea40504f630cc94872003c7ec5aa3628fb3e0f2d` — Integrate water physics with the KCC player.
- This is a source audit of the current branch, not a Unity Editor/Play Mode session.

Checked the Terrain streaming/job lifecycle, grass job and GPU resource ownership, world bootstrap, KCC player wiring, Water and Audio consumers, tree chopping/pooling, project documentation and GitHub Actions validation configuration.

## Findings and corrections

### AUD-RUNTIME-001 — KCC player had no WaterInteractor (High)

**Evidence at baseline `176ef42`:**

- `GameWorld.unity` contains no serialized component reference to `KAVSWaterInteractor`.
- `KavsGameWorldBootstrap` creates the player at runtime with `CapsuleCollider`, `KinematicCharacterMotor` and `ExampleCharacterController`, but previously only ensured `KAVSPlayerAudio`.
- `KAVSWaterInteractor.GetMovementAcceleration` rejected every actor without an enabled Unity `CharacterController`. The current KCC player intentionally has no such component.

**Failure mechanism:** no player WaterInteractor was installed by bootstrap; even if manually attached, the acceleration provider returned zero for the KCC actor. Player water buoyancy/drag therefore did not reach the movement owner. The same legacy-only gate also prevented KCC stable-ground state from selecting shallow-water footsteps.

**Correction in `ea40504`:**

- Bootstrap now calls `KAVSWaterInteractor.Ensure(playerRoot)`.
- WaterInteractor accepts an enabled KCC motor as a supported movement owner, validates `deltaTime`, and reads KCC stable-ground status for wading footsteps.
- KCC `UpdateVelocity` calls the provider exactly once and integrates returned acceleration as `velocity += acceleration * deltaTime`.
- KCC sprint state is shared by the stable movement target and audio state; sprint is not reported while the interactor reports swimming.
- No Rigidbody, Unity CharacterController or second movement loop was added.

**Confidence:** source-level defect confirmed; source correction committed. Runtime behavior remains unverified until Unity Play Mode.

### AUD-RUNTIME-002 — Current branch was excluded from push validation (High)

The validation workflow's push branch allow-list included `main`, two older feature branches and the previous audit branch, but not `work/MAIN-2026-12-27`. There were no Actions runs for this branch and no status checks on the baseline commit. Absence of CI results was therefore not a passing test result.

**Correction:** the current work branch was added to `push.branches` in `.github/workflows/kavs-validation.yml`. The workflow file itself is included in its path filter, so this correction should trigger validation for the latest pushed commit. The resulting run must still be inspected; it has not been assumed to pass.

### AUD-RUNTIME-003 — Project README described deleted player assets (Low)

The README still listed `Assets/Starter Assets/Runtime/` as the active player implementation. That folder is absent in this branch; the runtime player is created by `KavsGameWorldBootstrap` using KCC.

**Correction:** README now documents the current KCC runtime player, input bridge, and water acceleration handoff.

### AUD-RUNTIME-004 — Historical KCC audit had stale current-status wording (Low)

The earlier KCC cleanup audit correctly recorded its historical state, but its final follow-up said Audio/Water remained unintegrated after runtime player creation. The current water hookup supersedes that state.

**Correction:** a dated follow-up was appended to the historical audit rather than rewriting the original checkpoint record.

## Code-level review: areas inspected

### Terrain streaming and job ownership

- `InfiniteTerrain.PumpRefreshWanted` now processes nearest ring offsets incrementally and checks a time/work budget before continuing the active-chunk scan and recycle pass. The previous unbounded full-scan transition is not present in the inspected source.
- Terrain and props jobs are completed before their NativeArray buffers are returned or disposed. Terrain alphamap work transfers buffer ownership to a queued apply record; stale records release their resources before recycling their chunk.
- Scheduling, completion and main-thread application have quotas and retry paths. No evidence of an additional NativeArray lifetime defect was found in the inspected paths.

### Grass streaming

- Grass tile unload removes the tile from the draw collection immediately, then queues disposal.
- `PumpTileReleases` releases at most one queued tile per frame. `Clear` is a teardown path and completes pending jobs before disposing NativeLists.
- No additional source-level resource-lifetime defect was confirmed in the inspected schedule/apply/unload/clear paths.

### Tree chopping and pooling

- The current source contains the felling-preservation path: felling trees remain active through chunk refresh/clear and are returned to their pool only after the breakup/shrink callback.
- The earlier `LODGroup.isActiveAndEnabled` compile error was corrected in `176ef42` by checking `enabled` and `gameObject.activeInHierarchy`.
- The user-observed “tree falls but does not split” defect is **not marked resolved** here: neither the breakup coroutine nor generated stump/log physics has been run in Unity during this audit. Verify chopping after the current branch compiles.

### Performance

- The source contains explicit work budgets, job quotas and deferred releases. No optimization was applied solely to reduce line count or add speculative systems.
- No Unity Profiler capture, GPU capture or target-hardware benchmark was available in this audit. No FPS or frame-time improvement is claimed.
- Further tuning of `RefreshWanted`, grass scheduling, terrain uploads, shadows, foliage rendering or water passes must be driven by Profiler/Frame Debugger evidence. Do not lower visual quality as a substitute for finding the actual bottleneck.

## Validation status

**Performed**

- Fetched and inspected the branch tree and the relevant runtime/configuration files.
- Checked all six repository asmdef files: KCC runtime source is in the default project assembly; it is not isolated behind a KCC asmdef that would make the new KAVS reference cyclic.
- Verified patch invariants before commit: one KCC water-acceleration call site, a KCC motor acceptance path, KCC stable-ground usage, finite-positive delta-time guard and runtime player component installation.
- Fetched the committed files again and compared their contents with the committed source.

**Validation state at the initial audit checkpoint**

- The Unity Player build and Harness result are now recorded in the follow-up below; the original audit itself did not run the Unity Editor interactively.
- Unity Play Mode/Physics tests, scene deserialization, real Burst execution, URP/GPU rendering or water/grass visual tests have not been performed.
- Profiler/Frame Debugger/RenderDoc capture or performance benchmark has not been performed.

The current branch is included in the validation workflow. Use the exact run SHA and result below; do not infer a pass from a queued or in-progress run.

## Required Unity verification

1. Open GameWorld and confirm the player receives exactly one `KAVSWaterInteractor` and one `KAVSPlayerAudio`.
2. Walk through ankle/shallow water: confirm alternating foot contacts, not the broad capsule wake.
3. Enter deeper water while walking, sprinting and jumping: confirm buoyancy/drag feel continuous, no sudden velocity reset, and sprint state/audio switch is coherent.
4. Exit water and verify stale swimming state clears immediately.
5. Chop a generated tree: confirm the trunk reaches the ground, creates the stump and independent logs, and the original pooled tree is returned only after its shrink callback.
6. Run the Unity build and Harness workflow for this exact commit; then run Play Mode scenarios above.
7. Capture Profiler data while crossing chunk boundaries and loading/unloading grass before proposing further performance changes.

## Remaining known limits

- Dedicated swim locomotion/input (including vertical swim control) is not implemented by the water hookup commit; this commit wires buoyancy and drag into the existing KCC movement pipeline.
- Tree breakup behavior still needs direct Play Mode confirmation.
- Performance is not signed off without target-build measurements.


## Follow-up — repository hygiene and CI correction, 2026-12-28

### AUD-RUNTIME-005 — Terrain Harness omitted the tree runtime boundary (High, test infrastructure)

**Evidence:** the Unity 6000.7.0f1 Linux Player build completed successfully on `b97a470`. The following Harness compilation failed because `ChunkJobs` and `InfiniteTerrain` reference `TreeSpawnData`, `TreeKit` and `KAVSTreeChunk`, while `Harness/build.sh` compiles only Terrain runtime source plus its local stubs.

**Failure mechanism:** this was a Harness source-set omission, not a Unity Player compile error. The test target could not compile its Terrain source because it had no test-boundary definitions for the tree subsystem.

**Correction in `61c6bda`:** added `Harness/Stubs/TreeRuntime.cs` with the minimal spawn/kit/chunk API consumed by Terrain and documented that these stubs do not test tree lifecycle, pooling or PhysX. The actual tree runtime remains compiled by Unity Player build; the Harness does not pretend to exercise it.

**Validation:** CI for `61c6bda` was still running when this follow-up was written. Do not mark the Harness correction passed until its exact run completes.

### AUD-RUNTIME-006 — Obsolete CharacterController compatibility bridge remained in Water (Medium)

**Evidence:** `Assets/Game/KAVSCharacterContract.cs` defined an abstract `StarterAssets.FirstPersonController` and `ICharacterWaterMovement`. The only runtime consumer was `KAVSWaterInteractor`, which also retained legacy CharacterController bounds, validity and grounding branches. The active GameWorld player is KCC and has neither legacy component.

**Failure mechanism:** the fallback contract obscured the real supported actor type and kept dead compatibility branches in a component that is now installed specifically on the KCC player.

**Correction in `61c6bda`:** removed the unused interface and abstract compatibility type, removed the script and its `.meta`, and made WaterInteractor's movement provider and grounding path explicitly KCC-based. WaterInteractor still supports Rigidbody-based visual stamps; Rigidbody buoyancy remains owned by `KAVSBuoyancyBody`. The KCC audio lookup is retried only for a KCC actor, so the bootstrap's component-add order does not permanently leave water audio disconnected.

**Validation:** source-level reference scan of the relevant consumers passed; Unity Player build for `61c6bda` is pending. Play Mode verification is still required.

### Documentation hygiene

Current architecture documents now describe the KCC water hookup and tree chopping implementation. Historical audits retain their original dated findings. External tool/provider attribution was removed from the reference notes; the source is described by the actual video material rather than by the service used to inspect it.


### AUD-RUNTIME-007 — Repository hygiene and reference integrity

**Source scan**

- Scanned all 88 project-owned C# files under `Assets/Game`, `Assets/Editor` and `Harness` for TODO/FIXME, `NotImplementedException`, obsolete Starter Assets controller references and external service/provider mentions.
- No TODO/FIXME or unimplemented exception stubs were found. Remaining occurrences of the word “temporary” refer to legitimate RenderTexture lifetime and TreeStudio preview-object ownership.
- Scanned project-owned shader sources and Markdown/HTML documentation for external service and vendor names. The three historical reference-note attributions were rewritten to cite the source videos directly; no external service attribution remains in the current project-owned docs/source scan.
- Remaining `CharacterController` text in code is limited to a generic collision exclusion in `GroundProbe` and an explicit comment that the KCC player does not receive a Unity CharacterController. Water comments now describe KCC movement ownership.

**Unity asset metadata**

- 573 non-meta assets under `Assets`; all 573 have matching `.meta`.
- 102 Unity asset directories; all 102 have matching folder `.meta`.
- 675 metadata files total; no missing pairs or orphan metadata files.
- All 14 generated tree prefabs are referenced by `KAVSTreeKit/ForestKit/Kit.asset`; its remaining GUID reference resolves to the `TreeKit.cs` script.
- The audio library contains 166 clip-reference entries (the same count as the 166 tracked WAV files), plus its script and AudioMixer references. The serialized reference count was checked; every individual WAV GUID was not exhaustively re-fetched.
- Build Settings scene GUIDs and InputActionAsset GUID match their corresponding assets.
- Package manifest has 47 direct dependencies; all 47 have matching lock entries and versions. The lock contains 14 additional transitive dependencies.

**Cleanup in commits `61c6bda` and `a60ff07`**

- Removed the obsolete `KAVSCharacterContract.cs` and its metadata; Water no longer carries legacy CharacterController/Starter Assets branches.
- Removed 44 empty `.gitkeep` files and 15 folder metadata files for empty, unimplemented audio branches (Snow recordings, Music, UI and world ambience). Existing 166 WAV files and the serialized audio library were preserved.
- Updated current architecture documentation and removed service/provider attributions from reference notes.
- No backup/copy/temp/log artifacts or duplicate-style filenames were found in the repository tree.

**CI status**

- `b97a470`: Unity 6000.7.0f1 Linux Player build succeeded; Harness failed because tree runtime API stubs were missing.
- `61c6bda`: added the missing test-boundary stubs and removed the legacy Water bridge. Its Unity build was still running at the last status check.
- `b460340`: current code/Harness follow-up; its Actions run was queued behind the previous Unity build when this note was written. Do not mark the latest branch build clean until the run for this exact SHA completes.

### AUD-RUNTIME-008 — F2 collision anchor duplicated the rendered world (High, performance)

**Evidence:** in the F2 free-flight path, `TerrainRuntimePanel` moves `InfiniteTerrain.target` to the free camera and preserves the player root as `collisionAnchor`. Before this correction, both the nearest-camera visual radius and the collision-anchor radius were folded into one `shouldBeVisible` condition in `PumpRefreshWanted`. The anchor radius therefore kept its Terrain renderers visible and also retained/queued tree and prop content while the free camera streamed a second region elsewhere.

**Failure mechanism:** free flight could keep two spatially separated rendered/prop regions alive: the camera's visual region and the stationary player's collision region. This was not required for collision. The extra Terrain draw calls, vegetation rendering and shadow work could reduce FPS while flying away from the player.

**Correction in `0531b50` and `f7aa6dd`:**

- `InfiniteTerrain` now distinguishes visual visibility from chunk retention. The camera controls `Terrain.drawHeightmap`; the collision anchor only keeps the chunk GameObject and TerrainCollider resident.
- Prop meshes in collision-only chunks are hidden. The TerrainCollider remains resident across the player anchor radius; individual tree colliders are kept in the smaller player interaction radius. Collision-only anchor chunks outside that interaction radius do not queue hidden Props jobs.
- Collision-only chunks skip visual Terrain LOD-error refresh and neighbor-link updates; those are applied when the camera actually needs to render the chunk.
- `KAVSTreeChunk.SetRenderingEnabled` uses `Renderer.forceRenderingOff`, preserving active tree objects and their colliders without drawing them. Newly spawned pooled trees inherit the chunk's rendering state.
- Felling trees remain visible until their breakup/shrink lifecycle completes.
- No view radius, Terrain LOD, texture quality, shadow distance or graphics preset was reduced.

**Source validation:** the changed call sites were re-fetched from the branch. The visibility predicate no longer includes `keepForCollision`; collision retention remains in `shouldStayLoaded`, and `UpdateCollider` still includes the anchor area. Props completed after a chunk becomes collision-only are hidden immediately. Props jobs are queued for the anchor only inside the player interaction radius; the rest of the anchor area retains TerrainCollider without hidden vegetation work.

**Runtime validation still required:** this is a source-level correction, not a measured FPS claim. Run GameWorld with F2, fly beyond the player's collider radius, and confirm the player collision area remains solid while only the camera region renders. Compare Profiler markers, Terrain/prop renderer counts and frame time before/after on the same scene and graphics preset. Unity Play Mode and target-machine FPS have not been run from this source audit.

### AUD-RUNTIME-009 — Harness tree placement stub omitted TreeSpecies (High, validation)

**Evidence:** the Unity 6000.7.0f1 Player build for `61c6bda` succeeded. The Core Harness then failed to compile `ChunkJobs.cs` because the test source set included `TreeSpawnData`, `TreeKit` and `KAVSTreeChunk` stubs but omitted the `KAVS.World.Trees.TreeSpecies` identifiers used by Terrain's deterministic species selection.

**Correction in `b7bd03f`, `49e5963`, `a0e732c` and `f7ab5ba`:** added the seven species identifiers used by the Terrain placement job and mirrored the new `SetRenderingEnabled` method in `Harness/Stubs/TreeRuntime.cs`. Updated `Harness/README.md` to document the complete compile-time boundary. The stub remains compile-only; it does not claim to test the real tree kit or tree lifecycle.

**Validation:** Unity Player build `52190004158` passed with `Errors: 0`. Core Harness passed all checks, including near/far tree generation and felled-ID exclusion. Integration Harness then failed to compile because three existing pool tests still called the old `PropBuffers` constructor and one-argument `RentPropBuffers`. Updated `IntegrationTest.cs` in `e2d18b9` to use the new `(vertexCapacity, treeCapacity, felledCapacity)` key. Full follow-up run `52192222577` is queued for this corrected test state.

### AUD-RUNTIME-010 — Per-tree prefab rendering replaced chunk batching (Critical, sustained CPU/GPU load)

**Evidence:** comparing `ChunkJobs.cs` on `main` with the working branch showed that the original `BuildPropsJob` emitted tree geometry into each chunk's combined Props mesh. The branch's chopping integration changed that path to emit `TreeSpawnData` for every tree. `KAVSTreeChunk` then instantiated a prefab GameObject, `LODGroup`, renderers and chopping component for every placement across the full `treeRadius`.

At `treeRadius = 6`, the circular radius contains 113 possible chunk coordinates. With the current 13×13 maximum placement grid, this permits up to 19,097 candidate tree objects before density and terrain masks are applied. The spawn pump is capped at 24 trees per frame and shares the main-thread work budget, so a newly streamed forest can also keep spending main-thread time on prefab creation for many frames. This is a sustained workload, not just a one-frame spike.

**Correction in `1cb386a`, `9baef43`, `d3e507b`, `a9755e0`, `cb9713b`, `ae0c5d5`, `118b40a`, `6c15d6c`, `faeae79`, `90d43d0` and `e2d18b9`:**

- Individual Tree Kit prefabs are now generated only within a 1.5-chunk interaction radius around the physical player. That is 9 chunk coordinates instead of 113 eligible coordinates at radius 6, without changing `treeRadius` or removing distant trees.
- Outside the interaction radius, `BuildPropsJob` restores the original Burst-generated, combined per-chunk tree mesh. Far trees therefore remain visible with a small number of chunk renderers rather than one GameObject per tree.
- Near chunks retain the full Tree Kit prefab, LODGroup, chopping component and collision path. When chunks cross the interaction boundary, the props job switches representation and the old representation is cleared before the new one is published.
- The far mesh has low-poly LOD silhouettes for all seven species. Palm uses an umbrella-crown far silhouette; the dedicated palm prefab is used in the interaction radius.
- Felled tree IDs are copied into a sorted NativeArray snapshot for each props job. The Burst job excludes those IDs from both near spawn records and far merged geometry, so a chopped tree does not reappear when its chunk changes representation. A version check rejects results built against a stale felled-ID snapshot.
- F2 uses the physical player anchor for the interactive-prefab radius and the free camera for visual streaming. Collision-only anchor chunks outside the interaction radius retain terrain collision without scheduling hidden vegetation jobs. The camera can inspect distant forests without creating thousands of interactive tree GameObjects there.

**Harness coverage:** `TreeRenderModeTest` verifies that a near chunk emits interactive tree placements, a far chunk emits merged tree vertices with zero prefab placements, and a felled ID is absent in both modes. `IntegrationTest` also verifies that the props-buffer pool matches all three capacities, including the new felled-ID snapshot capacity.

**Runtime validation still required:** Unity Player build `52190004158` passed with `Errors: 0`, and Core Harness passed. Integration Harness compilation exposed stale buffer-pool test calls; these were corrected in `e2d18b9`. Follow-up run `52192222577` is queued. Play Mode and target-machine FPS have not been measured. The FPS improvement is strongly supported by the removed per-tree object workload, but it is not yet a measured benchmark. Compare `KAVSTreeChunk` active slot count, Renderer count, `BuildPropsJob` completion and frame time at the same seed/preset before and after.


### AUD-RUNTIME-011 — Duplicate compile-time tree contracts in Harness (High, test infrastructure)

**Evidence:** commit `852d213` appended tree contract types to `Harness/Stubs/Kavs.cs`, while the parent branch already contained the authoritative `Harness/Stubs/TreeRuntime.cs` with the same `TreeSpecies`, `TreeSpawnData`, `TreeKit` and `KAVSTreeChunk` declarations.

**Failure mechanism:** compiling both stub files would declare those types twice. The source change was caught during review before the result of the queued Actions run was treated as valid.

**Correction in `b4b9adc`:** removed the duplicate tree declarations from `Kavs.cs`. `TreeRuntime.cs` remains the single compile-time boundary for tree types. Kept the independent cleanup of two redundant `new` modifiers in the Unity API stubs, which removes CS0109 warnings.

**Validation:** source re-fetch confirms that `Kavs.cs` no longer declares `KAVS.World.Trees` types and `TreeRuntime.cs` contains the complete compile-time boundary, including the seven species identifiers and `SetRenderingEnabled`. CI run `52196612197` for `852d213` completed with a successful Unity Player build, then failed Core Harness compilation on duplicate definitions of `TreeSpecies`, `TreeSpawnData`, `TreeKit` and `KAVSTreeChunk`—the exact defect described above. That run does not validate `b4b9adc` or later commits; the corrected code is included in the pending run for `7ed83f6`.


### AUD-RUNTIME-012 — Unused Cinemachine package dependency (Low)

**Evidence:** `com.unity.cinemachine` was a direct manifest dependency, but no project-owned C# source, assembly definition, scene, or prefab references its API or serialized components. Its lockfile dependency graph showed that `com.unity.splines` and `com.unity.settings-manager` were reachable only through Cinemachine. No other package depended on those two entries.

**Correction:** removed `com.unity.cinemachine` from `Packages/manifest.json` and removed its three exclusive entries (`com.unity.cinemachine`, `com.unity.splines`, `com.unity.settings-manager`) from `Packages/packages-lock.json`. Shared dependencies such as Mathematics and IMGUI were retained.

**Validation:** manifest/lock versions match for every remaining direct dependency. Unity Package Manager resolution and Player build for this change are pending; the next CI run is the acceptance check.


### AUD-RUNTIME-013 — Integration Harness counted hidden preload chunks as rendered LOD tiles (Medium, test correctness)

**Evidence:** run `52192222577` built the Unity Player and passed Core Harness, but the Integration Harness reported `tiles=126 near=29 far=97 correctly configured=122` for the smooth Terrain LOD assertion.

**Failure mechanism:** the test compared the pixel-error setting of every resident chunk against the current camera center, even though the resident set also contains hidden preload chunks. Such chunks are intentionally not rendered and may retain their previous LOD value until they enter the visible radius. The failure output did not include a visibility breakdown for the four mismatches, so it does not prove that all four were hidden; it does prove that the assertion checked more tiles than the visible-rendering contract requires.

**Correction:** the Integration Harness now counts near/far LOD coverage and validates pixel error, maximum LOD, basemap distance and instancing only for chunks whose GameObject is active. It asserts that every visible chunk is correctly configured, while separate preload tests continue to validate hidden preparation and reveal reuse.

**Validation:** source-level assertion review completed. The Unity build and all Harness stages for the corrected test and current package manifest are pending in the next CI run.


## Integration follow-up — main, 2026-12-28

- The audited work branch was merged into `main` by PR [#17](https://github.com/popkakill325-collab/KAVS/pull/17), merge commit `3d8a33237d7d506bbb26b4551dc1f77041418949`.
- The latest completed successful validation before the merge is [run 52197546005](https://github.com/popkakill325-collab/KAVS/actions/runs/52197546005), head `7ed83f6fd3df7db617c94299a48572f2c0058736`. Unity 6000.7.0f1 Linux Player build and all Harness jobs passed. The two commits after that tested code commit and before the merge were documentation-only.
- The merge commit has its own validation run [52201872887](https://github.com/popkakill325-collab/KAVS/actions/runs/52201872887). At the time this note was prepared it was still in progress; consult the run for its final result.
- None of these checks constitute Unity Editor Play Mode, visual acceptance, water/physics gameplay validation, or a Profiler benchmark. The outstanding verification list above remains open.


## Repository freshness and governance review — 2026-12-28

### Последнее изменение основных областей

| Область | Последний commit в каталоге (UTC) | Оценка |
|---|---:|---|
| Terrain Runtime | 27 Dec 2026 | Активно менялась |
| Trees | 27 Dec 2026 | Активно менялась |
| Grass | 27 Dec 2026 | Активно менялась |
| Water | 27 Dec 2026 | Активно менялась |
| Audio | 27 Dec 2026 | Активно менялась |
| UI | 27 Dec 2026 | Активно менялась |
| Input | 27 Dec 2026 | Активно менялась |
| KCC | 27 Dec 2026 | Активно менялась |
| ShoreLine vendor package | 26 Dec 2026 | Сторонний пакет; не удалять по возрасту |
| Project Settings | 27 Dec 2026 | Активно менялась |
| Unity Settings assets | 24 Dec 2026 | Недавнее изменение |
| Terrain materials | 24 Dec 2026 | Недавнее изменение |
| Material Maker tools | 21 Dec 2026 | Недавнее изменение |
| Material generation tools | 24 Dec 2026 | Недавнее изменение |
| Design/Stitch | 17 Dec 2026 | Оставлен вне runtime-аудита по явному исключению |

Даты выше — последний commit, затронувший каталог целиком, а не утверждение, что каждый файл внутри него менялся в этот день. В проверенных областях нет каталога активной project-owned runtime-системы, последний commit которого старше 14 дней. Старые даты отдельных исторических документов, vendor-файлов и исходных art assets сами по себе не являются основанием для удаления. Baseline/optimization audits сохраняются как история; Stitch сохранён как отдельная дизайн-область.

### Защита основной ветки

На момент проверки `main` (`3d8a332`) не имел включённой branch protection и required status checks. Это governance-риск: прямой push может обойти Unity Player/Harness validation. В этом аудите защита не менялась, поскольку доступные GitHub actions позволяют читать состояние, но не управлять branch protection. Рекомендация: включить required check для `KAVS Unity and Harness Validation` после проверки его корректного поведения на `main` и PR.
