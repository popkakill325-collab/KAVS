# Tree Studio Workshop Library — design

## Intent
Turn the existing Tree Studio Library into a local Workshop-style catalogue of reusable tree variants. The catalogue is a source library, not the runtime tree set. Artists can keep many variants per species, describe and classify them, search them, and assign selected entries to the existing runtime Active Set.

## Goals
- Store the editable variant catalogue outside the Unity repository, in the current user's local application data.
- Preserve existing TreeSettings, stable variant IDs, Active Set assignments, Build/Publish flow, and runtime TreeKit contract.
- Support unlimited variants per species.
- Add editable title, description, category/purpose, user tags, favourite state, and named collections.
- Search/filter by metadata and species; expose whether a variant is assigned to the Active Set.
- Migrate the current ProjectSettings JSON to the external location without deleting or rewriting the original source file.
- Keep generated meshes, materials, prefabs, LODs, impostors, and runtime Kit inside the Unity project as they are today.

## Non-goals
- No Steam account, Steam Workshop API, online sharing, subscriptions, comments, ratings, or downloads.
- No new tree-generation system and no changes to runtime tree rendering or spawning.
- No change to the eight-slot runtime TreeKit contract.

## Approaches
1. Keep the JSON in ProjectSettings and add metadata. Rejected: the catalogue remains inside the project and is coupled to Git/project copies.
2. Store the catalogue under the user's local application data and retain the current editor/runtime boundary. Selected: no package dependency, survives project cleanup, and requires only a focused Editor-side storage change.
3. Store each editable preset as a Unity ScriptableObject. Rejected: the catalogue remains a compact user-level settings file. A derived standalone prefab may be generated under `Assets/Game/World/Trees/LibraryModels`, but it is a baked model artifact, not the editable source of truth.

## Data and migration
- Store library.json and backups under the user's local application data in KAVS/TreeStudio/Library, outside the repository.
- Keep the existing JSON entry shape compatible; increment the schema version and add metadata with safe defaults.
- On first launch, if no external library exists but the legacy ProjectSettings file does, validate it, copy it to the external location, then load it. Never delete or overwrite the legacy file as part of migration.
- Preserve every valid existing entry. Convert legacy Active Set slot layouts to the current eight slots without pruning unassigned variants.
- Continue atomic temp-file replacement and refuse to overwrite malformed/newer-version data.
- Keep Active Set IDs and species mask in the same catalogue file for backward compatibility and user-level portability.

## User experience
- Library view behaves as a catalogue: searchable cards/list entries, species/assignment/favourite/category filters, selected-item details, editable title/description/category/tags, favourite toggle, and collection membership.
- Tags and categories are user-editable metadata, not hard-coded labels. The actual species remains a structured species field.
- Active Set remains the explicit mapping from catalogue entries to runtime species slots. Removing an assigned entry remains blocked until reassigned.
- Provide an Open Library Folder action and display the resolved external path.

## Safety and compatibility
- All changes stay in the Editor assembly. Runtime assemblies must not depend on Tree Studio or the external library.
- Existing TreeSettings and TreeKit serialization contracts remain unchanged.
- A failed read or migration leaves both source and destination intact; a failed write preserves the previous valid library.
- No project scene, prefab, runtime asset, or stable Kit is changed by catalogue edits.

## Acceptance criteria
- Existing library migrates to the external path and remains present in ProjectSettings unchanged.
- A new variant can be saved even when the species already has multiple variants.
- Metadata survives editor restart/domain reload.
- Search finds title, description, category, tags, species, seed, and ID.
- Filters distinguish active-set entries, library-only entries, and favourites.
- Collections can be created, renamed, and assigned to variants.
- Active Set can still select any variant of the correct species; Build/Publish uses the same eight runtime slots.
- Invalid JSON, unsupported future schema, duplicate IDs, and failed writes do not destroy valid data.
- No Runtime asmdef or runtime source gains an Editor dependency.

## Implementation update — standalone model artifacts and Build inputs (2027-01-01)

The catalogue remains settings-first, but each saved variant can now own a derived standalone prefab generation. The prefab and its generated dependencies are stored in the project under `LibraryModels`; the catalogue records its path and GUID. Rebuilds create a validated generation before switching the catalogue reference. Deletion is dependency-audited, and obsolete model generations are included in cleanup while current Library references and external references remain protected.

The Build workspace exposes the same eight slot selectors as Active Set, making the exact input set visible and editable at the point of baking. Both panels intentionally share one persisted selection; there is no second divergent Build configuration.
