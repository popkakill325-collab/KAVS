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
| #13 | Mixed Terrain LOD / triangular mountain artifacts | Still a real publication-order risk: newly visible chunks are activated/rendered before the budgeted neighbor queue has completed `SetNeighbors`. | Add a publication/visibility gate around neighbor relinking and validate all four edges, pooled reuse and mountain silhouettes in PlayMode. |
| #26 | Physical tree fall and crown breakup | Current `ChoppableTree.Fall` is a Transform coroutine; `OnDepleted` disables the colliders. No Rigidbody is added to the falling tree. The trunk-only collider data already exists in `KAVSTreeInfo`. | Design a transient physical fall using the existing trunk capsules; keep leaves non-physical and preserve the current log/stump transfer and streamed-tree ownership. Requires Unity validation. |
| #30 | One-sided trunk wind offset | Confirmed in `KAVSTreeCommon.hlsl`: trunk sine is biased by +0.6 before multiplying by 0.5. | Remove the DC offset while preserving the authored amplitude/frequency. |
| #31 | Missing controllable tree wind in GameWorld | Confirmed statically: `KAVSTreeWind` exists and Tree Studio demo build creates one, but `GameWorld.unity` has no serialized instance. Shader fallback masks the absence. | Add exactly one world-level wind owner to GameWorld and verify global wind enable/disable and inspector controls. |
| #32 | Shared wind phase in far impostor batches | Confirmed statically: `SPWindOffset` derives phase from `UNITY_MATRIX_M`; combined per-chunk far batches share one matrix origin even though per-tree pivots are in vertex data. | Pass the per-tree world pivot to the wind function for impostors; keep prefab/canopy behavior and near/far phase continuity. |
| #33 | Unity Editor / EditMode CI coverage | Confirmed infrastructure gap: fast Harness compiles selected code against stubs; full Unity job is a manual Player build and does not report Editor tests. | Inspect test-framework package availability and CI licensing; add truthful Editor compile/EditMode gates without mislabeling skipped jobs as passes. |
| #34 | Tree Studio Library / Active Set / Build workflow | Current code builds from `library.activeIds` via `TryGetActiveVariants`; no separate ad-hoc Build selection is present. Existing UI has a validation block but must communicate the preset → Active Set → Bake boundary more clearly. | Compare current UI/spec and clarify the single-source-of-truth flow; do not create a second conflicting selection model. |
| #35 | Cleanup misses dependencies between candidate generations | Confirmed in `TreeKitBuilder.AnalyzeCleanup`: it excludes every candidate generation from the dependency-source scan, so candidate B referencing candidate A can be missed. | Rework dependency audit per generation (including other candidate generations) and recheck immediately before deletion. Add an Editor regression test if test infrastructure is available. |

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
