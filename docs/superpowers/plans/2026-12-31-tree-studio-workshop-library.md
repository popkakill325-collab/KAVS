# Implementation plan — Tree Studio Workshop Library

Target branch: Treee-Studio-Refresh-0.1

## Task 1 — Add regression coverage for catalogue rules
- Locate the existing Unity EditMode test assembly and its conventions.
- Add tests for unlimited same-species entries, metadata defaults/round-trip, tag/category search, collection membership, schema migration, and preservation of unassigned legacy entries.
- Run the new tests before implementation and confirm expected failures.

## Task 2 — Externalize library storage safely
- Replace the ProjectSettings-only path with a platform-local user data path outside the repository.
- Keep a legacy ProjectSettings path solely for one-time migration.
- Migrate only when the external destination is absent; validate before copying; preserve the legacy file.
- Keep atomic writes, temporary-file cleanup, future-version rejection, and backup behavior.
- Do not change TreeKit runtime loading or the generated asset pipeline.

## Task 3 — Expand catalogue schema without breaking existing data
- Add title, description, category/purpose, tags, favourite, timestamps, and collection IDs to each entry.
- Add named collection records to the library payload.
- Bump the schema version and provide defaults for old entries.
- Convert old Active Set layouts while retaining all valid library entries.
- Remove the per-species variant cap; keep the existing eight Active Set slots.

## Task 4 — Implement Workshop catalogue interactions
- Add metadata editing for the selected variant.
- Add tag/category/description search and species, assignment, favourite, and collection filters.
- Add favourite toggle and collection create/rename/assignment controls.
- Show external library path and Open Library Folder action.
- Keep current Preview and Active Set workflows intact.

## Task 5 — Integrate and verify
- Inspect every changed method and all references to the old library path/version/cap.
- Verify Editor-only assembly placement and absence of Runtime-to-Editor references.
- Run Unity EditMode tests and compile/import in Unity if an attached editor is available; otherwise report static validation and CI evidence separately.
- Review the diff for accidental changes to TreeKitBuilder, runtime files, scenes, prefabs, and generated assets.
- Commit focused changes on Treee-Studio-Refresh-0.1; do not merge or modify main.

## Risks and rollback
- External data migration is the highest-risk area: never delete the old file, and never overwrite an existing destination automatically.
- Preserve the existing schema fields and variant IDs; make metadata additive.
- Keep Active Set slot count fixed at eight to avoid runtime contract changes.
- If validation fails, restore the previous commit on this feature branch; do not force-push or touch other branches.