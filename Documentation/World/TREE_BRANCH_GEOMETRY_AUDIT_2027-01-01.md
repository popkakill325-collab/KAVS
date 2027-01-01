# Tree Branch Geometry Audit — 2027-01-01

## Scope and baseline

- Repository: `popkakill325-collab/KAVS`
- Working branch: `REFRESH-TREE-0.2`
- Base: `Treee-Studio-Refresh-0.2`
- Scope: woody branch trajectory, branch presence by species, branch taper inputs, and the gap between CPU validation and visual acceptance.
- No changes to `main`, no merge, no generated asset deletion, and no claim of Unity Editor visual approval.

## Reference documentation reviewed

1. `Assets/Game/World/Trees/CANOPY_DESIGN.md` — the current canopy design contract. It requires a continuous, dense crown from side and underside views, large foliage cards, and preservation of species-specific silhouettes. It explicitly describes an implementation awaiting Unity visual acceptance.
2. `Assets/Game/World/Trees/README.md` — the canonical Tree Studio workflow: inspect all species at LOD0, inspect Under Canopy, compare all LODs, then bake an isolated generation and import only after approval.
3. `Documentation/World/TREE_STUDIO_MENU_AUDIT.md` — confirms preview settings are non-destructive and the preview uses the same `ShapeBuilder.Build → GameTreeGenerator.Build` path as the bake.
4. `Documentation/World/TREE_RUNTIME_HARDENING_2026-12-29.md` — records source-level hardening and repeatedly distinguishes source checks from Unity Editor/Play Mode acceptance.
5. `Documentation/World/TREE_RUNTIME_AUDIT_2026-12-28.md` — records the runtime and rendering constraints; it does not certify procedural branch art.

The documentation did not contain a visual acceptance record for the current implicit bark and branch trajectories. The previous hierarchy test also checked parent indices and determinism, but not whether a Bezier branch reversed direction along its chord or whether a species had any actual woody branches.

## Findings

### TREE-BRANCH-001 — Downward branch targets could produce hooked Bezier stems

**Root cause**

`ShapeBuilder.Grow.Reach` split the endpoint delta into horizontal distance and a clamped positive rise:

- `rise = Mathf.Max(0.3f, delta.y)`
- the first control point always moved upward;
- the second control point also used the positive rise, even when the target mass was below the attachment.

For a child branch targeting a lower crown mass, the first Bezier handle could project backwards along the start-to-end chord. This can create an S-shaped or hooked branch before it reaches its foliage mass. This is a geometry-construction defect, not a shading or LOD issue.

**Correction**

- Control handles now use the full three-dimensional endpoint delta.
- The decorative bend is a small deterministic lateral offset projected perpendicular to that delta.
- Control-point chord progress is monotonic by construction: 0 → 0.34 → 0.78 → 1.
- The existing authored radius taper and branch hierarchy are retained; this correction does not globally inflate every branch.

### TREE-BRANCH-002 — Spruce had no woody branch limbs

**Root cause**

The spruce generator created a trunk mast and seven tiers of foliage masses, but did not call `Reach` for any of those masses. The foliage could appear detached from a skeletal branch structure; the bark mesh contained only the trunk.

**Correction**

- Added a restrained set of radial woody limbs from the mast to representative masses in every tier.
- Branch attachment height follows tier height, with small deterministic variation.
- The tiered foliage silhouette and central mass generation remain intact.
- The hierarchy regression now enforces minimum woody branch counts per species: Oak 7, Birch 5, Pine 7, Spruce 14, Acacia 9, Sakura 6. Palm remains on its separate frond pipeline and is excluded from woody branch count.

### TREE-BRANCH-003 — Bark UV/tangent frame could rotate abruptly on near-vertical curves

**Root cause**

The implicit bark vertex mapper called `TreeMath.Perpendicular(tangent)` independently for every surface vertex. That helper switches its reference axis from world-up to world-right when the tangent crosses the near-vertical threshold. The bark geometry itself is not rotated by this operation, but the circumferential UV coordinate and normal-map tangent basis can jump around the limb, which can read as a twisted bark pattern.

**Correction**

- Each sampled Bezier curve now builds a rotation-minimising frame by parallel transport from one sample to the next.
- Surface vertices interpolate that stable frame instead of independently selecting a world reference axis.
- The extracted surface and authored centre-lines are unchanged; this corrects the bark UV/tangent orientation, not the physical branch trajectory.
- The bark Harness additionally checks that every generated tangent remains finite and unit length.

## LOD follow-up after the spruce branch addition

The first post-change CI run passed the 84 hierarchy cases, then correctly failed six spruce LOD2 cases: bark alone reached 752–840 triangles against the 700-triangle target. This happened because the newly added lower-tier branch roots were retained by the LOD2 branch filter, increasing the extracted bark surface. The regression was not hidden by changing the test limit. The spruce LOD2 sampling step was changed from 0.42 m to the existing 0.62 m far-grid value; Birch retains 0.42 m because its slim mast previously produced empty far meshes at the coarser step. LOD0/LOD1 resolution is unchanged. The adjustment passed CI run #917: 252 bark mesh cases, no topology/empty-mesh failures, and no LOD2 budget overages. Average bark-only counts are 2,770 / 1,080 / 326 triangles for LOD0/LOD1/LOD2. This is the CPU result only; the updated tangent-frame change is validated by a later run.

## Regression coverage added

`Harness/Tests/TreeShapeHierarchyTest.cs` now checks, across all seven species and twelve deterministic seeds:

- parent index, parent parameter and attachment position;
- hierarchy level and deterministic repeat generation;
- finite positive branch radii and a non-increasing base-to-tip taper;
- monotonic Bezier progress along the branch start-to-end chord at 20 samples;
- minimum woody branch counts for non-palm species.

These checks are structural and mathematical. They do not measure perceived branch thickness, crown density, silhouette quality, or visual twisting caused by shader deformation.

## Deliberately not changed yet

- No arbitrary global branch-radius multiplier was added. Radius should be adjusted per species only after comparing accepted LOD0 previews; otherwise the implicit union can merge neighboring limbs into swollen collars and exceed the wood budget.
- No foliage-card count or card size was reduced to hide branch defects.
- No LOD sampling values were changed in this audit.
- No changes were made to the palm frond generator.
- No generated Tree Kit or stable runtime asset was rewritten.

## Required validation

1. Run the updated CPU hierarchy and bark mesh tests on the exact commit.
2. In Unity Tree Studio, compare all species at LOD0, inspect from four sides and Under Canopy, then compare all LODs.
3. Specifically inspect Acacia's descending secondary branches and all Spruce tiers for hooked trajectories, missing stems, and abrupt radius loss.
4. Check branch junctions at close range for swollen smooth-union nodes and for UV/wind discontinuities.
5. Bake to an isolated generation only after preview acceptance. Do not import it into the world until all eight variants and all LODs have been reviewed.
6. In Play Mode, test wind at rest and at the configured maximum strength. The CPU Harness does not execute the vertex shader.

## Current status

- [x] Correct the 3D branch handle construction.
- [x] Add real woody branches to the spruce tiers.
- [x] Add branch-trajectory, taper and per-species branch-count regression checks.
- [x] Fix the first CI compile error: the revised handle code had removed the local `flat` vector but one wind-bend calculation still referenced it. The compiler reported CS0103 at `ShapeBuilder.cs(83,83)`; the calculation now uses the explicitly retained horizontal reach.
- [x] Confirm the updated CPU hierarchy and bark mesh tests in CI run #917 (84 hierarchy cases; 252 bark cases; all passed).
- [ ] Confirm Unity Editor compilation and Tree Studio preview.
- [ ] Confirm visual branch thickness, species silhouette, wind response and LOD transitions.
- [ ] Confirm chopping and end-grain appearance in Play Mode.

A passing Harness is necessary but not sufficient. This branch is not visually accepted until the Unity checks above are completed.
