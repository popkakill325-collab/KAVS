# KAVS — Global World Visual LOD Policy
**Date:** 2026-12-29  
**Baseline:** `97c2c763ec16760e3a1f925292c1f075966ba53b`  
**Status:** Architecture target / implementation not yet applied

## Decision

KAVS uses one world-wide visual-distance policy. The policy covers the whole rendered world, not only trees:

- Terrain and distant landforms.
- Trees, forests, bushes, grass and other vegetation.
- Rocks, debris, small clutter and ground decoration.
- Buildings, landmarks and other world props.
- Water appearance, shoreline detail, particles and other distance-sensitive effects.
- Shadows, wind animation, material complexity and streaming/culling behavior.

The intended visual envelope is **0–1,024 metres from the player**. This is not a requirement to render every object individually to 1,024 m. The outer ranges must be represented by increasingly aggregated, inexpensive visual proxies. Beyond 1,024 m, ordinary world-object geometry is not required; atmospheric perspective, fog and sky provide the final transition. Exceptional authored landmarks may receive a dedicated distant silhouette when composition requires it.

The objective is to preserve a convincing, continuous world while removing per-object CPU, GPU, animation, shadow and physics costs as distance increases. Close-range visual quality and authored geometry must not be reduced simply to make the distance budget look better.

## Distance bands

These are world-level policy bands. Individual asset classes may use different internal LOD thresholds inside a band, based on projected screen size, silhouette importance and visual tests.

| Range | Role | Expected representation |
|---|---|---|
| 0–256 m | Primary world | Full gameplay world. Individual high-quality assets and normal per-asset LOD chains. Only nearby objects retain interaction, collision and full animation. |
| 256–512 m | Extended background | Supplemental representation. Prefer chunk/sector batches, cluster impostors, simplified terrain and merged decoration. No individual gameplay objects. |
| 512–1,024 m | Horizon background | Extremely cheap macro representation: distant terrain silhouettes, forest-mass impostors and selected landmark silhouettes. No per-object physics, interaction, individual wind, or ordinary real-time shadow casting. |
| Beyond 1,024 m | Atmosphere | No ordinary streamed world-object geometry. Fade into fog/atmosphere/sky; retain only explicitly authored exceptions if the composition needs them. |

### Primary world: 0–256 m

This is where visual identity and gameplay detail matter most.

- Preserve dense, attractive tree crowns and authored silhouettes.
- Use conventional mesh LODs and high-quality impostors where appropriate.
- Grass and small vegetation may thin/fade or become terrain-integrated detail with distance, but must not visibly pulse or disappear as a hard ring.
- Keep collision and interaction only where gameplay needs them; visual residency and collision residency are separate concerns.
- Use shadows selectively by object importance and distance; do not make every asset cast shadows by default.

For trees, the first tuning pass is now **35 / 80 / 140 / 250 m** for LOD0, LOD1, LOD2 and the end of the impostor range. The 12% CrossFade width, mesh budgets, placement density and crown geometry are unchanged. This is a source-level tuning awaiting Unity visual/Profiler validation; see [TREE_VERTEX_BUDGET_OPTIMIZATION_2026-12-29.md](TREE_VERTEX_BUDGET_OPTIMIZATION_2026-12-29.md).

### Extended background: 256–512 m

This band supplements the primary world; it does not extend gameplay.

- Replace individual vegetation with grouped forest/vegetation representations.
- Group rocks and clutter by terrain chunk or sector; tiny props should be baked into terrain/material masks or represented by aggregate detail.
- Keep large rocks, buildings and landmarks only as simplified silhouette-preserving proxies.
- Use low-cost materials and restrained colour variation. Preserve biome colour masses so the world does not turn into a flat green strip.
- Disable per-object physics, chopping, interaction, detailed wind and ordinary real-time shadows.
- Prefer one or a small number of bounded render batches per sector over one renderer/GameObject per distant object.

### Horizon background: 512–1,024 m

This is a backdrop layer, not a second fully simulated world.

- Terrain should use very low-resolution distant geometry or a horizon mesh that preserves the large landform silhouette.
- Forests should be represented as grouped masses/clusters, not individual tree impostors submitted one by one.
- Small plants, grass blades, loose debris and tiny rocks should not exist as individual distant objects.
- Only visually important landmarks may keep distinct silhouettes.
- Use static or extremely simplified shading; no individual wind animation, per-object shadow maps, colliders, interaction or per-instance update loops.
- Batch and cull by sector. A sector must have conservative bounds so the horizon does not pop when the camera turns or moves.

### Beyond 1,024 m

The normal world representation ends. Atmospheric perspective, fog and sky carry the image. A distant authored landmark is an explicit exception, not permission to keep the whole asset population alive.

## Rules applying to every handoff

1. **No hard visual rings.** Use cross-fade, dither transition or another stable blend between representations. The transition must not reveal a hole or a sudden density change.
2. **Hysteresis for streaming.** Entry and exit thresholds must differ enough to prevent repeated rebuilding when the player moves around a boundary.
3. **Prepare before replacing.** Build and validate the incoming representation before removing the currently visible one. Keep the previous representation published until the new one is ready.
4. **One owner per range.** Avoid two complete representations rendering over one another outside the intentional transition window.
5. **Use screen contribution, not distance alone.** A mountain, a large tree and a small pebble should not share identical cutoffs. Large silhouettes may remain visible farther; small clutter should become aggregate detail much earlier.
6. **Keep visual and gameplay residency separate.** A distant visual proxy must not create colliders, interaction components, chopping logic or per-object CPU updates.
7. **Preserve authored quality nearby.** Do not lower close LOD geometry, crown density, grass richness or material quality as a substitute for building proper distant representations.
8. **Avoid uncontrolled draw-call growth.** Beyond the primary world, aggregate by chunk/sector and measure submissions with Frame Debugger.
9. **Atmosphere is the final blend, not a repair for missing content.** Fog must hide the terminal range naturally, not conceal broken LOD transitions inside the visible world.

## Current state found at baseline

This section records the scene/code values observed in the baseline. They are not a declaration that all categories currently render to the same radius.

- `Assets/Game/Scenes/GameWorld.unity` stores `chunkSize = 64` and `viewRadius = 22`, but does not serialize `terrainViewRadiusLimit`. The component source initializes that limit to `10`; `EffectiveViewRadius` clamps `viewRadius` to that limit. Under the scene's current serialized state, the effective Terrain streaming radius is therefore approximately **640 m** (10 × 64 m), subject to the circular chunk selection.
- The same scene stores `treeRadius = 4`. Props generation is therefore limited to approximately **256 m** (4 × 64 m) around the active center, subject to chunk-boundary behavior.
- `InfiniteTerrain` derives the fog range from `EffectiveViewRadius × chunkSize`; with the effective radius above, linear fog end is approximately **608 m** (95% of 640 m). The code raises the camera far clip to at least approximately **704 m** (110% of 640 m) when needed.
- The tree path has its own LOD thresholds and a separate switch between individual prefab trees and the combined far-impostor renderer. The individual/far representation handoff is not the same thing as Terrain streaming.
- The tree impostor shader has a maximum-view-distance clip, configured by the Tree Kit builder. Extending the global world envelope therefore requires coordinated changes to the representation and its material limit, not just changing one tree radius.

**Important discrepancy:** the scene stores `viewRadius = 22`, but the code-level `terrainViewRadiusLimit = 10` clamps the effective Terrain radius to about 640 m. Generated props/vegetation are configured around 256 m. This explains why distant terrain can exist without corresponding distant vegetation or clutter. The reported 512 m limit still needs to be traced to the specific camera, category or renderer before changing global settings; it is not the effective Terrain radius calculated from the current source defaults.

## Implementation plan

### Phase 0 — Baseline and ownership audit

Before changing thresholds, record the actual owner and cutoff for each category:

- Terrain geometry, heightmap LOD and horizon.
- Trees: prefab LODGroup, individual/far handoff, combined impostor and shader cutoff.
- Grass and low vegetation.
- Bushes, rocks and small props.
- Buildings/landmarks and any other generated meshes.
- Water/shoreline, particles and distance effects.
- Shadows, fog and camera far clip.

Capture representative scenes and distances with Unity Profiler, Frame Debugger and visual screenshots. Record batches, draw submissions, triangles, visible instances, GPU time, CPU time and memory. Do not infer measured performance from source code alone.

### Phase 1 — Primary world (0–256 m)

Tune internal LODs per category. Keep hero geometry and dense vegetation intact. Fix transition continuity, bounds and streaming handoffs. Validate forest, open terrain, coastline and mountain views.

### Phase 2 — Extended background (256–512 m)

Introduce or improve chunk/sector-level proxies. Convert distant vegetation to grouped forest masses; merge or bake small props into terrain/sector detail. Remove all gameplay-only components from this representation.

### Phase 3 — Horizon background (512–1,024 m)

Build the lowest-cost distant terrain and vegetation silhouette. Keep only the silhouettes that contribute meaningfully to composition. Verify that horizon coverage remains stable during camera rotation, player movement and streaming.

### Phase 4 — Terminal atmosphere

Align fog, camera far clip and horizon fade with the 1,024 m world envelope. Test high-contrast coastlines, mountain silhouettes and clear-weather views so fog does not flatten the scene prematurely.

### Phase 5 — Profile and regression

Compare against the baseline. Accept changes only when they preserve the visual target and improve measured CPU/GPU/memory or streaming behavior. Keep the old representation available until the replacement passes visual and runtime checks.

## Non-goals

- No global reduction of tree density, crown size, grass density or close-range geometry.
- No per-object 1,024 m rendering.
- No blanket replacement of all distant content with flat billboards.
- No new global manager or extra architecture layer unless the audit proves existing world/graphics settings cannot own the shared policy cleanly.
- No asset deletion before GUID, scene and prefab reference checks.

## Validation status

This is an architecture decision and audit plan only. No runtime LOD thresholds, scene settings, shaders, prefabs, meshes, grass density or camera values were changed by this document. Unity Editor, Play Mode, Profiler and Frame Debugger validation are still required before implementation values can be approved.
