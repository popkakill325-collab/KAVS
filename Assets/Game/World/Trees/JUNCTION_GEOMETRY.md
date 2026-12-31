# Tree Branch Junction Geometry

## Scope

This work is based on `REFRESH-TREE-0.2`. The objective is to replace the visible intersecting-tube appearance at woody branch roots with a continuous, smooth organic surface. A decorative collar, a larger overlapping tube, or a cap hidden inside the parent limb is not an acceptable final solution.

## Current pipeline

- `ShapeBuilder` creates a deterministic Bezier skeleton.
- `BarkMesher` now emits six non-palm species as one implicit bark surface. Each tapered Bezier limb contributes a signed-distance field; a polynomial smooth minimum merges intersecting parent/child volumes, and marching tetrahedra extracts the resulting surface.
- Palm keeps its authored ringed trunk path and now closes both tube ends.
- The unified field closes terminal wood ends as rounded surfaces. The chopping system retains its separate flat end-grain material; detached branch bases and terminal ends receive caps in a dedicated submesh with the end-grain material.
- `GameTreeGenerator` builds three geometry LODs with whole-tree triangle targets of 5,600 / 2,500 / 700, each with a ±5% range. The bark field uses 0.25 m / 0.37 m sampling for LOD0/LOD1; LOD2 uses 0.62 m except Birch and Spruce, which use 0.42 m to retain their slimmer trunks.
- Palm fronds are stored separately from woody limbs; the palm trunk must retain its authored ring treatment.

## Skeleton relationship data

Each `Limb` now records:

- `parentIndex`: index of the limb it grows from; the trunk uses -1.
- `parentT`: attachment parameter on the parent's Bezier curve.

`ShapeBuilder.Build` validates that every non-trunk limb references an earlier valid parent and that its start point matches the recorded attachment. This is structural metadata only; it does not itself smooth the mesh.

## Geometry requirements

1. Produce one visually continuous bark surface at every parent-child junction.
2. Avoid exposed internal caps, z-fighting, intersecting tube silhouettes, and visible collars.
3. Keep branch taper, authored Bezier curvature, trunk flare, and species identity.
4. Preserve bark UV tiling, tangent-space normal mapping, vertex tint/AO, and wind channels.
5. Keep all generated meshes deterministic for identical settings and seeds.
6. Respect the existing LOD triangle budgets and avoid runtime mesh generation.
7. Keep the palm trunk/frond pipeline intact unless a separately validated change is required.

## Implementation direction

The current implementation evaluates the complete woody skeleton as a smooth-union field during Tree Kit baking. It does not overlay a decorative collar or keep intersecting tube shells underneath the junction. The field uses the authored Bezier centre-lines, radius taper, and trunk-foot flare; mesh extraction is offline and deterministic.

A global voxel remesh is not the default solution: it risks unnecessary triangle growth, bark UV discontinuities, loss of the authored trunk profile, and expensive bake times. Any implicit or polygonal transition must be measured against the existing mesh budgets and material/wind contracts before adoption.

## Validation gates

- Structural hierarchy validation for every generated species and seed.
- Mesh topology checks for invalid indices, non-finite channels, degenerate faces, inconsistent winding, boundary edges, and non-manifold edges.
- Separate checks for geometric self-intersections; edge-incidence checks alone cannot detect intersecting closed shells.
- Bake all three LODs and verify their triangle counts remain within the existing limits.
- Inspect close-up branch roots, trunk forks, detached/cut branch ends, and all species in Unity.
- Do not call the junction work complete until Unity compilation and visual inspection pass.

## Status

- [x] Record parent limb index and attachment parameter.
- [x] Validate the generated limb hierarchy before mesh generation.
- [x] Replace intersecting tube shells with a continuous smooth-union surface for six non-palm species.
- [x] Add CPU hierarchy regression coverage: all seven species across twelve seeds (84 generated cases; 492 limbs / 408 parent links in the current run).
- [x] Add CPU bark-buffer regression for all seven species, twelve seeds, and three LODs (252 mesh cases).
- [x] Pass welded-by-position edge-incidence and orientation validation for all 252 bark mesh cases (all seven species × twelve seeds × three LODs).
- [ ] Add independent geometric self-intersection validation; edge-incidence alone cannot detect intersecting shells.
- [x] Add end-grain caps to detached branch base and terminal wood ends; add hidden palm trunk end caps.
- [ ] Verify chopping and cut surfaces in Unity.
- [ ] Unity Editor compile and Tree Kit bake; inspect close-up junctions, trunk silhouettes, bark shading/UVs/wind, and chopped branch end-grain in Play Mode.
