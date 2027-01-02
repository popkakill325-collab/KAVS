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
