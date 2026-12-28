# Tree LOD and variant layout — 29 Dec 2026

## Runtime contract

The active Tree Kit contains **8 logical slots** in stable order:

| Slot | Species | Variants |
|---:|---|---:|
| 0 | Oak | 1 |
| 1 | Birch | 1 |
| 2 | Pine | 1 |
| 3 | Spruce | 1 |
| 4 | Acacia | 1 |
| 5 | Sakura | 1 |
| 6–7 | Palm | 2 |

Terrain placement, the editor Active Set, the test forest and near/far render paths use the same compact logical indices. Regular species always resolve to their single canonical entry; only Palm selects between two entries.

The previous serialized 14-entry Kit remains readable until the next successful **BAKE & APPLY ACTIVE SET**. Compatibility resolution maps regular species to their first selected legacy entry and maps both Palm slots to both legacy Palm entries. The Tree Studio migration keeps those eight assigned designs and removes unassigned regular-species duplicates from the editable Library. New builds write entry layout version 2 and contain exactly eight prefabs. Old generated assets and the previous active Kit remain untouched until a successful bake.

## Geometry and transitions

The prefab LODGroup contains four render levels:

| Level | Target triangles per complete tree | Accepted generator range | Screen-relative transition range |
|---|---:|---:|---:|
| LOD0 | 5,600 | 5,320–5,880 | 55–100% |
| LOD1 | 2,500 | 2,375–2,625 | 22–55% |
| LOD2 | 700 | 665–735 | 6.5–22% |
| LOD4 | 2-triangle impostor | fixed | 1.2–6.5% |

Below 1.2% screen height, the LODGroup culls the tree. The numeric triangle ranges apply to the generated whole-tree meshes, including bark and foliage. They are generator targets with a ±5% allowance for different branch topology, not a claim that every imported prefab has already been visually accepted.

The close-up Hero-only tier and LOD3 mesh tier are removed. Former Hero geometry quality becomes LOD0; the previous mid and reduced profiles become LOD1 and LOD2. Palm keeps its specialised frond geometry and maps the same quality progression onto its own mesher.

## Build and migration procedure

1. Open **Tools → KAVS → Trees → Tree Studio** and review all species, the under-canopy angle and all four representations.
2. In **Active Set**, select one entry for each regular species and two Palm entries.
3. Run **BAKE & APPLY ACTIVE SET**. The builder writes a new isolated generation, validates every prefab/LOD/mesh/material/data reference, then updates the stable Resources Kit.
4. Restart Play Mode/world setup so the terrain captures the newly baked Kit.
5. Run Tree Studio Cleanup analysis before considering any old generated generation for deletion. The compatibility pass does not delete old assets.

## Validation boundaries

Harness covers the compact logical slot mapping, emitted tree spawn indices, deterministic placement, felled-ID exclusion and the terrain streaming tests. Unity Player CI checks compile/build integration. The Harness does not render real prefab LODs or execute the actual tree-chunk renderer swap.

Editor/Player acceptance still requires checking the baked prefab's four LODs, cross-fade, palm fronds, wind, shadows, felling/colliders, far impostor views and actual triangle counts. No visual or performance acceptance is claimed until these checks are run in Unity.
