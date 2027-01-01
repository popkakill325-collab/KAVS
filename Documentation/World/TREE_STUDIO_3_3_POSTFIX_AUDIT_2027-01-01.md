# Tree Studio 3.3 — post-fix audit

- **Branch:** `0.3.3-Refresh-free-game`
- **Audited HEAD:** `e2be5a6706f4f9ab396467730d85dec2620905a7`
- **Audit date:** 2027-01-01
- **Scope:** standalone Library prefab lifecycle, Build / Active Set selection, cleanup dependency checks, Library persistence and available CI coverage.
- **Method:** static source review against the branch plus inspection of the latest GitHub Actions run. Unity Editor, asset import and Play Mode were not run in this audit.

## Summary

- **Confirmed code defect:** 1 medium-severity cleanup dependency issue.
- **Low-severity issue:** incomplete localization of some new error/status messages.
- **Verification gap:** the passing Fast CPU Harness does not compile the Tree Studio Editor scripts; the Unity job was skipped on the push run.
- No additional compile-time error is claimed or ruled out by this static audit.

## Findings

### TS33-AUD-01 — Cleanup can miss references between two candidate model generations

**Severity:** Medium (data integrity / unsafe cleanup classification)

**Location:** `Assets/Game/World/Trees/Editor/TreeKitBuilder.cs`, `AnalyzeCleanup()` around lines 720–785 and `DeleteSafeGroups()` around lines 820–855.

**Evidence and cause**

1. `AnalyzeCleanup()` collects assets from every candidate generation into one `allCandidates` set.
2. It builds `externalAssets` from all project assets **except every asset in that combined set**.
3. It computes incoming dependencies only from `externalAssets`.
4. Consequently, an asset in candidate generation B that references a prefab/mesh/material in candidate generation A is not considered an external reference to A, because B was excluded from the dependency scan too.
5. Both generations can therefore appear in `safeGroups`. `DeleteSafeGroups()` allows the user to select only A and delete it, leaving the unselected B generation with a broken reference.

The per-model delete method `DeleteLibraryModelAsset()` scans all other project assets except the one folder being deleted, so this blind spot is specific to the **batch cleanup** path.

**Reproduction scenario**

1. Create two standalone Library model generations, A and B, and ensure neither is currently referenced by a Library entry.
2. Add a serialized reference from an asset inside generation B to an asset inside generation A (for example, make a prefab or material in B use an asset from A).
3. Run **Analyze obsolete generated assets**.
4. Select only generation A and delete it.
5. The dependency from B to A can be missed; B remains but now contains a missing reference.

Normal generated variants are intended to be self-contained, so this scenario requires a cross-generation reference (for example, a user-authored reference or a future shared-asset optimization). The cleanup must nevertheless fail closed when such a reference exists.

**Required correction**

- Do not use one global exclusion set that removes every candidate generation from dependency analysis.
- Evaluate incoming dependencies per candidate generation, treating assets in every other generation (including unselected candidates) as potential external dependants.
- If any asset outside the generation being reviewed references any asset inside it, protect the whole generation.
- Repeat the same per-generation dependency audit immediately before deletion.
- Add an Editor test that creates two temporary generation folders, gives B a dependency on A, verifies A is protected, then verifies deleting A is impossible while B remains.

### TS33-AUD-02 — New failure messages are not fully localized

**Severity:** Low (Editor usability only)

**Locations:**
- `TreeStudioWindow.DrawBuildSelectionPanel()`: the Library-save rollback message is authored as English text and has no Russian translation entry.
- `TreeStudioWindow.DrawLibraryModelAssetControls()`: a failure returned by `TreeKitBuilder.DeleteLibraryModelAsset()` is placed directly into `statusMessage`.
- `TreeKitBuilder.DeleteLibraryModelAsset()`: dependency and path rejection messages are English.

**Impact**

In Russian mode, some failure/help messages appear in English. This does not alter saving, building or deletion behavior.

**Suggested correction**

Route stable user-facing status codes through `Tr()` and keep technical asset paths / exception details as an optional diagnostic suffix.

### TS33-AUD-03 — Editor-code validation is not covered by the passing Fast Harness

**Severity:** High verification gap; not a confirmed product-code defect.

**Evidence**

- `.github/workflows/kavs-validation.yml` runs the fast Harness against the default terrain Runtime source and explicit Terrain, ShoreLine and Water Runtime source directories.
- `Harness/build.sh` defaults to `Assets/Game/World/Terrain/Runtime`; the workflow never passes `Assets/Game/World/Trees/Editor`.
- No Tree Studio / TreeKitBuilder Editor tests were found in the repository tree during this audit.
- The workflow's `unity-and-harness` job has `if: github.event_name == 'workflow_dispatch'`. On the push run for the audited HEAD, this job was **skipped**.

**Impact**

The green Fast Harness result does not verify compilation of `TreeStudioWindow.cs` or `TreeKitBuilder.cs`, Unity AssetDatabase behavior, PrefabUtility serialization, dependency analysis or Editor UI behavior. It must not be presented as a successful Tree Studio Unity validation.

**Required validation**

- Add Unity Editor tests for single-model bake/reload, Library save/reload and rollback, GUID resolution after asset move, direct deletion with an external scene/prefab reference, and batch cleanup with cross-generation references.
- Run a Unity 6 Editor batchmode compilation/test pass against this branch. Separately test prefab import and the complete Bake → Import → Play Mode path.

### TS33-RISK-01 — Project-local model references live in a per-user Library file

**Severity:** Low / conditional portability risk; not reproduced as a failure.

The catalogue file is stored under `Application.persistentDataPath`, while its new model references point to project-relative paths and Unity GUIDs under `Assets/Game/World/Trees/LibraryModels`.

If multiple project copies share the same persistent-data location, the presets can appear in both copies while generated model assets exist only in one. In the other copy, the stored path/GUID may not resolve. The procedural settings remain available and can be used to regenerate the model, so this is not data loss of the preset.

**Suggested correction**

Record a project identity with model references, or maintain project-specific model-reference metadata separately from the user-level preset catalogue. On project mismatch, show a clear **model not present in this project** state and offer regeneration rather than silently trusting a stale path.

## Positive findings checked

- Library schema v5 preserves the existing settings/metadata entries and accepts older schema versions in the loader.
- New standalone-model generation validates the prefab / LOD structure before saving its path and GUID into the catalogue.
- A failed Library write during model rebuild restores the previous settings and model pointer and attempts to remove the newly generated folder.
- Build selectors and Active Set selectors use the same eight persisted `activeIds`; there is not a second divergent Build configuration.
- The direct single-model deletion method rejects paths outside the managed `LibraryModels/Variant_*` folder and keeps the model when dependency enumeration fails.
- Runtime Build and explicit Import remain separate operations; the stable Resources Kit is not modified by the isolated Bake step.

## Audit disposition

Keep the existing Tree Studio issue open until the Editor validation is completed. Track TS33-AUD-01 as [GitHub issue #35](https://github.com/popkakill325-collab/KAVS/issues/35) and fix it before treating batch cleanup as safe for all dependency layouts. The current Fast Harness success is useful for the Runtime areas it covers, but it does not close the Editor-code verification gap.
