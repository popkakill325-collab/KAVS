# Main cleanup audit — 2 January 2027

## Scope and baseline

- Repository: `popkakill325-collab/KAVS`.
- Audited ref: `main`.
- Baseline commit: `d038bc0313019d092fc8cb6c20585bc0a6cbd2f4` (`flowers`).
- Unity: `6000.7.0f1`; URP: `17.7.0`.
- Work branch: `main-cleanup-audit-2027-01-02`.
- No changes in this audit are applied to `main`.

## Repository inventory

The recursive Git tree contains 2,416 entries: 2,187 blobs and 229 directories. The inventory includes 144 C# files, 38 shader files, 25 HLSL files, 8 assembly definitions, 10 Unity scenes, 34 prefabs, 98 Unity assets, 134 materials and 1,093 Unity metadata files.

### Unity metadata integrity

- Every tracked non-`.meta` path under `Assets/` has a matching `.meta` file.
- No orphan `.meta` files were found.
- No case-insensitive path collisions were found.
- Small binary-looking files are expected Git LFS pointer blobs under the repository's LFS rules; their small Git object sizes are not evidence of broken assets. Real payload availability still requires an LFS checkout.

## Confirmed findings

### DOC-001 — stale project overview validation snapshot

`Documentation/KAVS_PROJECT_OVERVIEW.md` still named `b1549a3f20e5c1a850aba4b8a28e83a268434b3f` as current HEAD and claimed that Unity source/assets, Packages, ProjectSettings and Harness had not changed after PR #17. That statement is no longer true: the current history includes later grass and rendering source/asset changes.

**Action:** corrected the overview's state section to identify the actual baseline commit, remove the invalid validation inheritance claim and point to this audit. Historical audit files retain their original dated snapshots.

### DOC-002 — broken tree canopy reference

`Assets/Game/World/Trees/README.md` linked to missing `CANOPY_DESIGN.md`. Replaced the dead relative link with the existing tree GPU-rendering architecture note in `Documentation/World/`.

## Areas reviewed and disposition

- Root project files, Unity manifest, lock file, Git attributes and ignore rules.
- Project-owned runtime source: world bootstrap, Terrain/Jobs, Grass, Trees/Chopping, tree generation/runtime, Water, Audio, Input and UI.
- Project-owned editor tooling: Terrain tools, Tree Studio, tree kit builder, chopping setup and audio library builder.
- Tree runtime asset topology: generated build folder, stable runtime Kit asset and Tree Studio Library JSON.
- Documentation index, project overview, asset/system boundaries and structure descriptions.
- Third-party and reference roots: ShoreLine, Kinematic Character Controller, Point Grass Renderer, Vefects packages, Toon Trees Lite reference, FlowerForge, Design/Stitch, Bug Screen and Harness.

No blanket deletion was made. Vendor package content, sample scenes, demo scripts, reference projects, bug screenshots, source graphs, generated tree assets and Unity metadata were not treated as junk by filename alone.

## Retained legacy / compatibility candidates

1. `Assets/Game/World/Trees/Runtime/Unity/KAVSTreeForest.cs` and the `TreeKitBuilder.BuildForestKit()` / `AddDemoForest()` entry points are outside the current InfiniteTerrain streamed-tree path. The builder still exposes these entry points and can create the demo forest, so removing them without checking external editor workflows would be unsafe. Keep; classify as legacy/demo tooling.
2. `Assets/Game/World/Trees/Generated/TreeKits/Build_20261230_194404_535_505724b4/` is not orphaned: the stable `Resources/KAVSTreeKit/ForestKit/Kit.asset` points to this exact generation. Do not delete.
3. `Flower/` is a standalone Blender/Unity FlowerForge source and asset staging area outside the Unity `Assets/` tree. It is not imported by the current Unity project path. Keep as an independent authoring/reference source until its ownership and future use are confirmed.
4. `toon-trees-lite-demo-1.0.3/` is a self-contained Godot reference project, not Unity runtime content. Keep as reference material.
5. `Assets/ThirdParty/` and `Assets/HardArtcore/ShoreLine/` contain vendor packages, demos, extras and documentation. No vendor content was removed; license and restore dependencies make filename-based cleanup unsafe.

## Risks requiring further verification

- `ChoppableTree.Fall` in the audited main snapshot is Transform-driven and uses geometry/contact probes; it does not use a temporary Rigidbody. This is a behavioral design/bugfix candidate, not dead code. Any replacement must preserve stump/log split, collision and pool lifecycle and be tested in Play Mode.
- Tree Studio cleanup deliberately scans only its managed legacy/generated tree locations. It is not a repository-wide asset garbage collector. Expanding deletion scope requires a complete dependency and dynamic-loading audit first.
- Runtime code contains guarded `DestroyImmediate` calls in edit-mode cleanup paths. These were not removed: runtime destruction branches use deferred `Destroy` while playing.
- Several large runtime classes (notably `InfiniteTerrain`, `KAVSTreeChunk`, `TreeStudioWindow`) are large but have clear existing ownership boundaries. Splitting them solely by line count would increase coupling and is not justified by this audit.
- This repository inspection is static. No local Unity Editor, scene import, Play Mode, PhysX, Burst, URP render or GPU performance validation is claimed.

### Source scan notes

- The project-owned C# source was inspected across runtime, editor and tool areas; no project-owned `TODO`, `FIXME` or `HACK` markers were found by the source scan.
- Remaining TODO comments found in Point Grass Renderer belong to the isolated vendor source (density-aware point distribution, cache preparation and data packing). They are not KAVS-owned unfinished tasks and were not edited.
- The Kinematic Character Controller Core contains upstream TODO comments about internal motor simplification and mass handling. The package is vendored; do not modify those without a separate upstream compatibility review.
- Third-party Vefects and ShoreLine sources contain expected guarded edit-mode destruction and package diagnostics. No KAVS-specific dead-code removal was justified there.
- The standalone FlowerForge scripts are not part of Unity's `Assets/` import tree. Their warning logs describe authoring/setup validation, not runtime KAVS diagnostics.

## Cleanup policy applied

Only remove code/assets when both ownership and non-use are demonstrated, including serialized Unity references, Resources loading, reflection, editor menu entry points, build settings, package restore and external vendor obligations. Ambiguous candidates stay in place and are documented here.

## Large-class responsibility audit

The review distinguishes source-file length from responsibility coupling. Splitting a class into partial files or moving methods without changing ownership is not considered a refactor.

### 1. InfiniteTerrain.cs — 2,922 lines

**Finding: genuinely over-centralized; refactor recommended.**

The class is not only the world-streaming coordinator. It currently owns several distinct lifecycles:

- Serialized world configuration and public integration API (including the grass source and tree persistence callbacks).
- Terrain material inspection, mask-map generation, TerrainLayer creation and resource destruction (`SetupUnityTerrain`, `CreateTerrainMaskMap`, `DestroyTerrainMaskMaps`, `DestroyTerrainLayers`).
- Streaming residency and refresh scheduling (`BeginRefreshWanted`, `PumpRefreshWanted`, collision/visual residency decisions, ring queues).
- Job scheduling, completion, native-buffer pooling and budget rotation (`Schedule`, `PumpJobs`, `FinishTerrain`, `RentTerrainJobBuffers`).
- Terrain heightmap/alphamap application, neighbour links and LOD refresh queues.
- Props generation, tree spawn transactions, tree-felling persistence and chunk pooling.
- ShoreLine ocean creation, wave profile configuration and teardown.
- Fog and target bootstrap.

The large methods are not isolated one-offs: `PumpRefreshWanted` is 217 lines and coordinates the active chunk dictionary, queue cursors, pending terrain/props work, residency and the frame budget. `SetupUnityTerrain` is 146 lines; `CreateTerrainMaskMap` is 112; `FinishProps` is 130; `ClearAll` is 96. This makes the file harder to navigate and makes unrelated changes share one review surface.

**Why not split the scheduler immediately:** the streaming state is deliberately coordinated. `active`, pending job sets, queue heads, terrain apply queues, pooled buffers and per-frame budgets are shared across the same state transitions. Moving `PumpRefreshWanted` or the job pumps into a helper that merely receives many mutable collections would create a pass-through object with the same coupling and make invariants harder to follow.

**Recommended extraction order:**

1. Extract the ShoreLine lifecycle into a small `TerrainOceanRuntime` owner: setup, graphics preset application, wave profile and teardown. Give it explicit inputs (material, world seed, effective view radius, shadow setting) and let it own only the water GameObject/surface references it creates. Keep ocean setup out of terrain streaming.
2. Extract Terrain material/layer preparation into `TerrainMaterialRuntime`: source material fingerprinting, mask-map generation, layer construction and disposal. Return a prepared bundle of TerrainLayers/material resources; do not let it own chunk streaming state.
3. Only after the above, evaluate a `TerrainStreamingState` / scheduler extraction. Move the residency queues, cursors, active dictionary and pending work together as one cohesive owner; do not split individual queue methods into separate classes. Keep `InfiniteTerrain` as the MonoBehaviour façade and serialized configuration owner.
4. Keep props/tree application coordinated with the streaming scheduler until a clear transaction boundary is established. Do not extract tree spawning independently while `FinishProps`, chunk recycle and tree spawn queue still share chunk lifetime decisions.

**Priority:** high for maintainability, medium for immediate runtime risk. The current file is difficult to read, but its complexity is mostly explicit state-machine complexity rather than proof of a runtime defect.

### 2. KAVSTreeChunk.cs — 1,287 lines

**Finding: large but mostly cohesive; one meaningful subsystem boundary exists.**

The core responsibility is a streamed tree chunk's transactional representation lifecycle: queueing spawn records, staging/reusing prefab slots, preserving already-published trees, collision/render policy, felling exceptions, and atomically committing or aborting a replacement layout. `CompleteApply` (115 lines) and `AbortApply` (53 lines) are long because they protect the published representation during replacement; they are not arbitrary utility methods.

A distinct far-impostor subsystem occupies roughly lines 422–770: impostor lookup and cache, filtering unavailable/felling trees, building a combined mesh, publishing the far batch and creating its renderer objects. It owns a separate cluster of `_far*` fields and a mesh lifecycle.

**Recommended extraction:** introduce a `KAVSTreeFarBatch` owner in the same runtime assembly. It should own the far asset cache, combine scratch data, staging/published meshes, bounds, batch GameObject, MeshFilter and MeshRenderer. Expose a narrow transaction API such as prepare/build, publish, clear and dispose. `KAVSTreeChunk` should remain responsible for deciding which spawn records are eligible and when the far representation may be committed relative to interactive slots. Do not move collision policy, slot reuse, felling callbacks or the transaction coordinator into the new class.

This extraction is worthwhile if it can be done without exposing the private `Slot` type or passing a long list of mutable fields. The far batch should consume compact render records (mesh, transform, stable tree ID) and return success/failure plus bounds/count. If that contract cannot be kept small, defer the split.

**Priority:** medium. The class's size is noticeable, but the main lifecycle has a coherent reason to live together. Extract the far renderer, not arbitrary groups of methods.

### 3. TreeStudioWindow.cs — 1,993 lines

**Finding: mixed responsibilities; the editor window is doing too much non-UI work.**

The file combines IMGUI layout and workflow navigation, preview generation/resource ownership, Library persistence and migration, payload validation, Active Set operations, build orchestration, runtime status polling and cleanup analysis. The UI itself belongs in the EditorWindow, but disk persistence and schema migration do not need to be coupled to IMGUI.

The strongest boundary is Library storage: `LoadLibrary` (168 lines), `ValidateLibraryPayload` (94), `ValidateLibrarySettings` (28), `SaveLibrary` (37), plus entry lookup/add/update helpers. These methods form a coherent persistence/schema responsibility, not UI drawing.

**Recommended extraction order:**

1. Extract `TreeStudioLibraryStore` into its own Editor file. It should own the file path, JSON read/write, atomic replacement, schema validation and explicit version migration. It should return structured success/error results; it must not write `statusMessage`, display dialogs or call IMGUI. Keep selection, user confirmation and status presentation in `TreeStudioWindow`.
2. Keep the four workflow panels and IMGUI composition in the window, but split long drawing methods into named private section methods in the same class first. In particular, divide `DrawRuntimePanel` into build/runtime status and cleanup sections so its control flow is scannable.
3. Consider extracting preview resource ownership (`PreviewRenderUtility`, temporary meshes/materials, regenerate/release) only after the Library store is separated. A preview renderer can be a small disposable owner; it must not become a second UI controller.
4. Keep Active Set selection and bake orchestration in the window until the Library store API and builder API are stable. Do not create a generic manager/controller hierarchy.

**Priority:** high for readability and change safety. This is the clearest case where non-UI work should leave the EditorWindow.

### Cross-cutting decision

- Do not use `partial` classes solely to distribute line count across files. That hides the class boundary instead of improving it.
- Do not create a class per method or per queue. Extract owners of a complete resource/state lifecycle with a small API.
- Do not change runtime behaviour as part of the structural refactor. Each extraction should be behaviour-preserving and committed separately.
- Required validation before merging: compile in Unity 6000.7.0f1; run EditMode tests for Library migration and validation; run PlayMode/integration coverage for terrain streaming, tree chunk apply/abort, felling and far-impostor publication; inspect profiler markers and verify no new allocations or frame spikes.
- No structural refactor was applied during this review. The branch contains the audit/report changes only; these findings are recommendations, not claimed fixes.
