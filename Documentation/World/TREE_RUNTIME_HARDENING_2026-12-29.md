# Tree Runtime Hardening — 2026-12-29

## Scope and baseline

- Repository: `popkakill325-collab/KAVS`
- Audit branch: `audit/tree-studio-library-runtime-2026-12-29`
- Base branch: `feat/tree-studio-library-runtime-2026-12-28`
- Base commit: `e665e1bc2a2628963bd87509fb8d3ea48d7659fd`
- Unity target declared by the validation workflow: `6000.7.0f1`
- Main was not modified. No merge or pull request was created.

This pass focuses on data safety, tree-chunk publication, streamed retry behaviour, chopping integration contracts, and the tree-related Harness seam. It intentionally does not rewrite the tree art direction, mesh generation, material/shader design, or the Palm branch.

## Findings and changes

### TREE-HARDEN-001 — Tree Studio Library could overwrite unreadable or newer data

**Status: fixed**

The previous load path could fall through to an empty/default library after a parse error or an unsupported future version, then save that fallback over the existing file.

Changes:
- A failed parse, empty file, unsupported version, invalid active-set references, duplicate IDs, invalid species/colourway, or out-of-range/non-finite settings now blocks the editor window instead of replacing the source file.
- The blocked state prevents `SaveLibrary` from writing.
- The editor exposes an explicit retry and a way to reveal the original file.
- Legacy formats that intentionally have no populated editable entries remain importable through the existing baked Kit path.
- Before a legacy compaction/migration, the original is copied to `KAVSTreeStudioLibrary.json.pre-v3.bak` when no backup already exists.

The current checked-in Library is valid v3 and still contains eight entries/eight active IDs:
`oak_3`, `birch_3`, `pine_3`, `spruce_3`, `acacia_3`, `sakura_3`, `palm_3`, `palm_11`.
Its content was not changed by this audit.

### TREE-HARDEN-002 — Library writes were not atomic

**Status: fixed**

The Library is now serialized to a temporary file in the same directory and replaces the live JSON only after the full write completes. Failed writes attempt to remove the temporary file and leave the previous file in place when the filesystem supports atomic replacement.

### TREE-HARDEN-003 — Invalid settings could reach Tree Studio preview

**Status: fixed**

The editor loader now applies the same supported numeric ranges and finite-value checks used by Tree Kit baking. Corrupt dimensions, densities, colours, or enum values are rejected before the settings reach procedural geometry generation.

### TREE-HARDEN-004 — Failed tree-chunk rebuild could discard the last valid representation

**Status: fixed in source; Unity runtime acceptance pending**

The chunk previously mixed staging and published state:
- invalid variants or missing prefabs could end the apply without a durable failure state;
- old prefab roots could be disabled before the replacement was known to be complete;
- far-impostor build could clear/replace the currently published mesh before all pivot data was validated.

Changes:
- Each slot records its owning Kit and whether it is part of the published layout.
- New/recycled prefabs are staged separately. Staging renderers remain forced off and their colliders stay disabled until commit.
- An unchanged, already-published tree is reused without re-running `ConfigureWorldIdentity`; its current chopping health is not reset just because the chunk refreshes.
- A replacement prefab is committed only after the full apply succeeds. Old published roots remain available while the new layout is staged.
- Missing variants/prefabs and far-batch validation/build errors now fail the apply explicitly.
- `CreateSlot` hides renderers and disables colliders immediately after instantiation, before component setup; if setup throws before the slot is registered, the partial root is deactivated and destroyed instead of leaking outside the chunk's slot registry.
- Far impostors use two dynamic meshes. The replacement is built and validated in the staging mesh; renderer references and state are restored on a failed publication.
- Old-Kit pool slots are removed only after a successful replacement commit.
- `RuntimeTreeCount` counts published slots and the currently published far mesh, not hidden staging roots.

### TREE-HARDEN-005 — Props scheduler could drop a failed tree apply retry

**Status: fixed in source; Harness regression added**

A failed tree apply could be re-queued by `QueueProps`, but `PumpProps` had a second “already has Props in the same representation” early-out which discarded that retry.

Changes:
- `ApplyFailed` is part of the chunk-to-terrain retry contract.
- `QueueProps`, `PumpProps`, and `FinishProps` all treat a failed tree publication as a representation refresh even when the previous representation mode is unchanged.
- This includes the `FinishProps` exception path: an error while reapplying a failed tree chunk no longer falls into the ordinary initial-build cleanup path that clears the last published Props mesh/tree layout.
- The asynchronous tree-spawn queue retries failed applies with a one-second delay, avoiding a tight per-frame retry loop.
- The Harness stub mirrors the `ApplyFailed` property and an integration regression covers the scheduler's failed-publication queue path. Its teardown restores the previous stub state and removes any temporary component created by the test.

### TREE-HARDEN-006 — A tree could be removed from its fall during an overlapping chunk apply

**Status: fixed in source; Unity runtime acceptance pending**

A tree could begin felling after `BeginApply` had marked its old slot unused but before the replacement committed. The commit pass now checks `ChoppableTree.IsFelling` again and preserves the falling root through the swap.

### TREE-HARDEN-007 — Chopping input and physical occlusion

**Audit result: no functional change**

The current player input bridge resolves `Player/Interact` and calls `ChopTool.TryChop` with a 3 m reach. The current hit-selection rule intentionally lets the nearest physical collider block an axe swing; ignoring every non-choppable hit would allow chopping through walls/rocks. No change was made to this rule.

The chopping module's typed tree-data/spine contract, stable felled-tree ID format, and existing KCC input bridge were inspected. The save callback writes uppercase 16-character hexadecimal IDs and the loader parses the same format.

## Compatibility and asset state

- `TreeKit.TryResolveEntryIndex` still supports both the current compact eight-variant layout and the legacy fourteen-entry layout.
- The editable Tree Studio Library is v3/eight entries.
- The currently checked-in runtime `Kit.asset` still contains fourteen legacy entries. Runtime compatibility mapping is in place; this audit did not bake or rewrite generated assets.
- Updating the runtime Kit to the compact eight-entry layout requires opening Tree Studio in Unity and running its normal **Build Active Set / Bake** workflow. That operation is deliberately not simulated through source-file edits.
- The tree directory contains no paths named with a `SolarPunk`/ `Solarpunk` prefix.
- `PalmMesher`, generated tree meshes/prefabs, materials, textures, and tree shaders were not modified.

## Adjacent systems reviewed without speculative edits

- `TreeKitBuilder.ValidateSettings` already rejects invalid enum values, non-finite numeric inputs, and settings outside supported ranges; the Library now applies those guards before preview as well.
- `TreeKit` legacy/current entry mapping was checked against the actual fourteen-entry baked Kit and the current eight-slot Library.
- `KAVSTreeInfo` contract v2, spine-derived trunk colliders, and the typed data consumed by chopping were reviewed.
- `ChoppableTree` LOD override handling was checked against the previously identified disabled-`LODGroup` failure path; no new API or property was introduced.
- `KavsGrass` unload/release work is already budgeted through its pending-release pump. No broader grass lifecycle rewrite was justified by this tree audit.
- Terrain Props and tree-spawn work remain quota-driven; only the failed tree-apply retry path was changed.

## Validation record

### Completed static checks

- Confirmed the source branch starts from the requested tree-studio runtime base SHA.
- Confirmed the current Library JSON is valid v3 with eight settings entries and eight active IDs.
- Confirmed the current baked Kit has fourteen legacy entries and that runtime resolution contains a legacy mapping.
- Confirmed the player input action map contains `Player/Interact` and routes it to the chopping tool with a 3 m reach.
- Confirmed the chopping runtime asmdef references both `KAVSTrees.Runtime` and `Unity.InputSystem`.
- Confirmed the audit branch is included in the validation workflow's push branch filter.
- Added a Harness regression for re-queueing a failed tree publication.
- Compared the audit branch to its base: it is ahead and has no commits behind.

### CI status — blocked before runner execution

The audit branch did trigger the repository's Unity/Harness workflow. The observed run `52427844640` completed as `failure`, but its only job had `runner_id = 0`, an empty `steps` array, and no downloadable logs. A retry of the previous no-runner attempt showed the same condition. This is not a compiler/test result and must not be reported as a failing C# test or as a passing build.

### Still required in Unity Editor / Play Mode

This branch has not been compiled or run inside the Unity Editor from the connected repository session. Before treating it as runtime-accepted, test:

1. Open Tree Studio with the current v3 Library; then test a copy of a malformed JSON and a future-version JSON to confirm the originals remain untouched and the window blocks saving.
2. Run Build Active Set in Unity and inspect the newly baked compact Kit before accepting generated assets.
3. Stream a chunk near-to-far and far-to-near while watching renderer count, collider enablement, and the far impostor.
4. Force a missing/invalid variant or a failed far-batch build and confirm the last published layout remains visible and the retry succeeds after the cause is removed.
5. Start felling a tree while its chunk is rebuilding; confirm the fall, stump, logs, and stable felled ID survive the transition.
6. Recycle/unload a chunk during a fall and verify the fall's independent spawned pieces survive as intended.
7. Profile the real Play Mode path after these functional checks; this source pass does not establish a performance improvement.

## Files changed

- `.github/workflows/kavs-validation.yml`
- `Assets/Game/World/Terrain/Runtime/InfiniteTerrain.cs`
- `Assets/Game/World/Trees/Chopping/Runtime/KAVSTreeChunk.cs`
- `Assets/Game/World/Trees/Editor/TreeStudioWindow.cs`
- `Harness/Stubs/TreeRuntime.cs`
- `Harness/Tests/IntegrationTest.cs`
- `Assets/Game/World/Trees/Chopping/Runtime/ChopTool.cs` (comment only; the physical-blocker rule is unchanged)

## Acceptance boundary

This is a source hardening branch, not a Unity visual approval or a finished runtime acceptance. Keep it separate from `main` until the Unity checks above have been run and reviewed.
