# Bugfix Audit — 2027-01-02

## Scope and baseline

- Repository: `popkakill325-collab/KAVS`
- Baseline branch: `main`
- Baseline commit: `d038bc0313019d092fc8cb6c20585bc0a6cbd2f4`
- Audit branch: `bugfix-audit-2027-01-02`
- Audit starts from the exact baseline commit; `main` is unchanged.
- Complete recursive Git tree inspected: 2,416 entries; GitHub reported `truncated=false`.
- Project inventory at baseline: 1,997 files under `Assets`; 144 C# files; 38 shader files; 10 Unity scenes; 40 files under `Documentation`.

This is a live audit log, not a declaration that all issues are fixed. Every finding must distinguish static evidence from Unity Editor/PlayMode/Profiler evidence. No asset is to be deleted solely because a text search did not find a reference.

## Top-level repository inventory

| Area | Files / dirs | Initial classification |
|---|---:|---|
| `.github` | 3 files / 2 dirs | CI, Dependabot and material-generation workflow |
| `Assets/Game` | 1,000+ files across Art, Audio, Input, Scenes, UI and World | Primary owned game implementation |
| `Assets/Editor` | 2 editor scripts | Project/editor bootstrap and ShoreLine installer |
| `Assets/HardArtcore/ShoreLine` | 124 files | Integrated water package source; must preserve unless dependency audit proves safe |
| `Assets/KinematicCharacterController` | 19 core files + docs/examples | Runtime KCC dependency; inspect sample assets separately |
| `Assets/ThirdParty/PointGrassRenderer` | 131 files | Third-party reference/integration source; KAVS uses only the studied displacement model, not its renderer |
| `Assets/ThirdParty/Vefects` | 666 files | Third-party VFX content; usage still needs reference validation |
| `Flower` | 22 files | FlowerForge source/art package outside Unity's `Assets`; inspect as pending content, not runtime code |
| `toon-trees-lite-demo-1.0.3` | 52 files | External Godot reference package, not Unity runtime content |
| `Tools` | 13 files | Material-generation tools and imported package archives; preserve until provenance/use is known |
| `Harness` | 11 files | .NET 8 CPU validation harness and stubs |
| `Packages` | 2 files | Unity package manifest and lock |
| `ProjectSettings` | 30 files | Unity project settings and Tree Studio library state |
| `Documentation` | 40 files / 6 dirs | Project architecture, audits, rendering/world docs |

## Open issues created 2026-12-26 through 2027-01-02

The GitHub issue search returned 9 open issues in the requested date range.

| Issue | Topic | Initial static status | Required next step |
|---|---|---|---|
| #12 | Terrain refresh / grass release spikes | Both paths are now budgeted in current source: `PumpRefreshWanted` limits ring offsets and the active scan by time budget; `KavsGrass` queues releases and disposes one tile per frame. This does not prove runtime performance. | Compare current implementation with issue snapshot; require Unity Profiler evidence and repeated chunk-transition validation before closure. |
| #13 | Mixed Terrain LOD / triangular mountain artifacts | **Publication-order mitigation added statically in audit branch.** Newly activated visible tiles are kept out of `drawHeightmap` until their center and adjacent `SetNeighbors` queue is drained. | Unity PlayMode validation on mountain silhouettes, all four edges, pooled reuse, rapid direction changes and long-distance LOD remains required. |
| #26 | Physical tree fall and crown breakup | Current `ChoppableTree.Fall` is a Transform coroutine; `OnDepleted` disables the colliders. No Rigidbody is added to the falling tree. The trunk-only collider data already exists in `KAVSTreeInfo`. | Design a transient physical fall using the existing trunk capsules; keep leaves non-physical and preserve the current log/stump transfer and streamed-tree ownership. Requires Unity validation. |
| #30 | One-sided trunk wind offset | **Fixed statically in audit branch.** Removed the +0.6 DC bias from trunk sway; sine frequency and 0.5 amplitude are retained. | Unity PlayMode visual check for all tree species/LODs remains required. |
| #31 | Missing controllable tree wind in GameWorld | **Connected statically in audit branch.** `GameWorld.unity` now has one root `KAVS Global Wind` object with the `KAVSTreeWind` script and an inspector strength of 0.5. | Confirm scene deserialization, live direction/strength control and `OnDisable` reset in Unity. |
| #32 | Shared wind phase in far impostor batches | **Fixed statically in audit branch.** `SPWindOffset` now accepts explicit world-space tree origin; individual cards pass their object origin and combined impostors pass their per-tree vertex pivot. | Unity PlayMode validation across near/far handoff and multiple trees in one far batch remains required. |
| #33 | Unity Editor / EditMode CI coverage | Confirmed infrastructure gap: fast Harness compiles selected code against stubs; full Unity job is a manual Player build and does not report Editor tests. | Inspect test-framework package availability and CI licensing; add truthful Editor compile/EditMode gates without mislabeling skipped jobs as passes. |
| #34 | Tree Studio Library / Active Set / Build workflow | Current code builds from `library.activeIds` via `TryGetActiveVariants`; no separate ad-hoc Build selection is present. Existing UI has a validation block but must communicate the preset → Active Set → Bake boundary more clearly. | Compare current UI/spec and clarify the single-source-of-truth flow; do not create a second conflicting selection model. |
| #35 | Cleanup misses dependencies between candidate generations | **Fixed statically in audit branch.** Dependency scans now include other candidate generations as sources, while excluding internal references from the same generation. Two Editor regression tests cover B → A and same-generation-only references. | Run the Editor tests in Unity and verify that cleanup UI marks A protected when B references it; no generated assets were deleted. |

## Guardrails

- Do not change `main` during this audit.
- Do not delete branches, archived references, imported package source, generated tree generations or files with unknown consumers.
- Do not lower vegetation density, mesh quality, terrain resolution or graphics presets as a performance workaround.
- Do not claim Unity compilation, asset import, PlayMode behavior or CPU/GPU timings unless an actual Unity run or profiler capture supplies the evidence.
- Keep unresolved items listed with the reason they cannot safely be changed or verified in this environment.

## Current phase

1. Baseline, complete tree inventory and open-issue triage: complete.
2. Runtime systems and issue fixes: in progress.
3. Full folder/dependency/legacy audit, CI/settings review and cleanup decisions: pending.
4. Static checks, CI run review, final report and branch summary: pending.


## Audit update — first runtime-code fixes

### Tree wind: issues #30 and #32

Changed in the audit branch:

- `Assets/Game/World/Trees/Shaders/KAVSTreeCommon.hlsl`
  - trunk sway no longer has a positive DC offset; it now oscillates around zero;
  - `SPWindOffset` takes an explicit `treeOriginWS` parameter, and phase derives from that origin.
- `Assets/Game/World/Trees/Shaders/KAVSTreeCards.shader`
  - passes the individual object's world origin, preserving the existing per-tree phase for near trees.
- `Assets/Game/World/Trees/Shaders/KAVSTreeImpostor.shader`
  - passes the vertex's per-tree world pivot. Multiple trees combined into one chunk therefore no longer inherit the same chunk transform phase;
  - reuses the same calculated pivot for view-distance and impostor metadata.

Audit-branch commits:
- `d40bc601777280f74eb2e924fd447a32fe773bf7` — shared wind math.
- `e0dcc1547a9f325789894181f68eece32c3ed7dc` — near tree cards call site.
- `4eebc15a28d70086670f0afd9acdcb68b482ba35` — far impostor call site.

Static invariants checked after the edits:
- all shader call sites use the new explicit-origin signature;
- no remaining 3-argument `SPWindOffset` call remains;
- far impostor pivot data already existed in TEXCOORD2 and is now reused, so no additional buffer or vertex attribute was added;
- no wind strength, frequency, foliage density, geometry budget or LOD threshold was reduced.

Validation not performed here: Unity shader compilation, PlayMode wind animation, and visual inspection of near/far transition. Issues #30 and #32 remain open pending that validation.


## Audit update — Tree Studio dependency cleanup (#35)

Changed in the audit branch:

- `TreeKitBuilder.AnalyzeCleanup` now calls `FindReferencedCandidatePaths`.
- The helper first collects dependencies from all non-candidate project assets, as before.
- It then queries each candidate generation once and compares its dependency set against the assets of every other generation.
- Dependencies within the same generation do not count as external; dependencies from generation B to generation A do.
- `DeleteSafeGroups` still reruns `AnalyzeCleanup` immediately before deletion. No generated tree generation or asset was removed by this audit.

Regression tests added under `Assets/Game/World/Trees/Editor/Tests/`:
- `OtherCandidateGenerationProtectsReferencedAsset`
- `ReferencesInsideSameGenerationDoNotProtectGeneration`

The tests use temporary Mesh and Prefab assets under `Assets/__KAVSCleanupDependencyTests`, and remove that temporary folder in TearDown. Unity Test Framework is already present in `Packages/packages-lock.json`. These tests are authored but have **not** been run in Unity in this environment.

Audit-branch implementation commits:
- `6d1f2676583be0d2d1edcbe33bfdf9546a83847c` — initial cross-generation dependency detection.
- `3fab0b508e7f5e12adda1a61b4ec8cc34144b8dc` — remove unused local from the helper.
- `d52ba83318fb16c808eb5b93db97c398dccf35b3` — Editor test assembly.
- `7caa1af881d7d47d42d18b9d884f22bad295eaca` — regression tests.
- `fe1b6c12add3def6b4bc4f064289929e55bd2e0d`, `6e6c613276b42614736da2fbaefc60e886a9d254`, `4f7afe5568ba08fd8f3dc25b6c000cb51b88361e` — Unity metadata for test folder/assets.

## Audit update — GameWorld global tree wind (#31)

- Added one root object named `KAVS Global Wind` to `Assets/Game/Scenes/GameWorld.unity`.
- The serialized script reference uses the verified `KAVSTreeWind.cs.meta` GUID `7e3d0525a1e3ff07d480cd77c58652b0`.
- The object has a neutral world rotation (forward = +Z) and default strength 0.5, editable in the Inspector.
- Static scene scan shows exactly one object name and one script GUID reference. No per-tree wind component or second runtime wind loop was introduced.

Audit-branch commit:
- `2faf9dfceb6992103cc446f37437763baabcb56f` — add GameWorld wind controller.

Unity scene import and wind behavior are still unverified.


## Audit update — Terrain neighbor publication barrier (#13)

Changed in the audit branch:

- Newly activated visible chunks are added to `terrainNeighborPendingVisibility`.
- Their own and the four adjacent resident Terrain coordinates are queued through the existing deduplicated, time-budgeted neighbor queue.
- `SetChunkVisualsEnabled` keeps `Terrain.drawHeightmap` false for a pending chunk; props and tree rendering remain governed by the existing visibility rules.
- When the neighbor queue drains, each still-active pending chunk restores visibility from `IsChunkVisuallyWanted`. Chunks unloaded or recycled while waiting are ignored.
- `ClearAll` clears the pending set together with the other neighbor queues.
- The barrier does not change TerrainData, heightmap resolution, LOD thresholds, view radius or geometry.

Audit-branch commit:
- `98c6abb52daf0a6aaa237ad61f7dd0ac4eaff7de` — gate visible Terrain until neighbor relinking completes.

Static call-site review:
- both active-dictionary reactivation paths use `QueueTerrainActivationNeighbors`;
- newly synchronized Terrain uses the same activation helper and immediately applies `SetChunkVisualsEnabled`;
- deactivation and recycle continue using the existing neighbor invalidation queue.

Validation not performed: mountain-island PlayMode traversal, all four chunk edges, rapid reversals, pooled chunk reuse, and visual inspection for a temporary tile hole or seam. This issue remains open pending those tests.
