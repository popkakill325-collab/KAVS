# KAVS Grass — spatial wind and coverage pass

**Date:** 2027-01-02  
**Branch:** `work/grass-art-direction-2027-01-02`  
**Base:** `main` at `23bcca2a1d68854c5d9270dba0af338e8fe77245`  
**Status:** source changes committed; Unity Editor / Play Mode visual and performance validation pending.

## Wind reference

Point Grass Renderer uses a continuously scrolling 3D simplex-noise field. Its wind controller advances a world-space noise offset every frame; its Shader Graph samples the field at world position plus surface normal, scales the coordinates, remaps noise to a signed range, and applies the result along a wind direction. This produces coherent moving gust regions shared by nearby blades and Terrain chunks.

KAVS now uses that same spatial-field principle in its own grass shader. The 3D simplex function and uniforms are KAVS-owned; the grass does not depend on the vendor renderer, material, Shader Graph, geometry, or displacement manager. The direction still comes from `InfiniteTerrain.WindDirection`, preserving the seeded world direction. The noise offset advances continuously on the CPU, matching the vendor controller; no component-wise modulo is applied because the simplex lattice is skewed and such a wrap could introduce a phase discontinuity.

Inspector controls:
- `windStrength`: bend amplitude.
- `windNoiseScale`: spatial scale of the field (default 0.25).
- `windNoiseRange`: remap range (default -0.45..1).
- `windScroll`: world-space noise offset velocity (default 0.75, -0.1, 0.25).

The old pair of 2D value-noise bands, per-blade sine flutter, and gust-driven brightness pulse were removed. KAVS trail flattening, grass regrowth, flowers, Terrain-derived ground tint, and existing world-seeded wind direction remain.

## Native grass coverage

- Near clumps changed from 6 to 8 blades; far clumps from 3 to 4.
- The first four blade roots use identical deterministic positions in both LOD meshes to reduce silhouette popping.
- Near-only blades 5–8 fade during the existing 16–22 m LOD transition; the far mesh retains its four shared blades.
- The point-placement jitter applied to the R2 low-discrepancy sequence was reduced from 0.012 to 0.0025 UV. The intent is to keep natural irregularity while preventing large perturbations from opening visible gaps.

No Point Grass Renderer grass mesh, material, palette, or renderer was adopted. No Terrain density, KAVS color palette, flower palette, or gameplay behavior was changed.

## Validation still required

The repository connector can inspect and commit source, but it does not run the local Unity Editor. Therefore the following are **not yet verified**:
1. Shader compilation on Unity 6000.7.0f1 / URP 17.7.0, including all three passes.
2. Actual bend amplitude, gust travel speed, and appearance on the project’s target camera path and seed.
3. Near/far LOD silhouette continuity at 16–23 m and visual grass coverage on steep or partially painted GRAS terrain.
4. CPU/GPU time, triangles, overdraw, and memory impact of the extra blades.

The first Unity review should check a standing camera on a broad grass patch, a moving pass across a 64 m Terrain chunk boundary, and the 16–23 m LOD transition. Tune `windNoiseScale`, `windScroll`, and `windStrength` from that capture rather than reducing grass density pre-emptively.
