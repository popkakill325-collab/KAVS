# KAVS Grass — natural foliage shading and irregular LOD clumps

**Date:** 2027-01-02  
**Branch:** `work/grass-natural-shading-lod-2027-01-02`  
**Base:** `main` at `3410741f4aa60c3b9c6fc3484a5542b17c09f00f`  
**Status:** source changes committed; Unity Editor / Play Mode visual and performance validation pending.

## Artistic and technical target

Use Dreamscape Nature: Meadows as a visual reference for layered, irregular stylized grass and its use of dedicated vegetation rendering. This is a reference for the result, not a claim that KAVS reproduces its internal implementation.

Public package material describes 26 grass/foliage meshes with 1–3 LODs and 200–1000 polygons, with the demo screenshots made using Nature Renderer and Standard RP. The artist describes recreating shaders with Amplify Shader Editor, placing foliage with Nature Renderer, and adjusting post-processing / colour correction between engines.

References:
- https://assetstore.unity.com/packages/3d/environments/fantasy/dreamscape-nature-meadows-stylized-open-world-environment-186894
- https://ioanasm.artstation.com/projects/w6RVqX

For KAVS, the target is softer and less saturated: an irregular tuft silhouette, darker local roots, and subtle directional light transmission through upper blades. Avoid a camera-wide glow or heavy global post effect.

## Changes

### Irregular tuft geometry and LOD continuity

- Replaced the golden-angle / monotonically increasing-radius root pattern with an authored asymmetric eight-root layout.
- The first four root positions and their deterministic shape data are shared by both meshes. Near LOD uses 8 blades; far LOD uses those same 4 anchor blades.
- Near-only blades 5–8 keep their existing 16–22 m fade, so the far clump does not need to invent a different silhouette at the LOD boundary.
- Each blade receives independent height, width, yaw and lean variation. The roots are staggered in depth rather than placed on a uniform ring.
- Blade cross-section narrows toward the root, fills through the shoulders and middle, then converges to the tip.
- Near geometry keeps its existing 4-segment profile (7 triangles per blade). Far geometry uses 3 segments (5 triangles per blade instead of 3) to keep a readable curved silhouette at distance. Far clumps remain substantially cheaper than near clumps.

### Local root occlusion

The shader applies a restrained, analytical clump-AO term to grass blades:
- 11–20% darkening at the base, depending on how close a blade root is to the centre of its tuft.
- The occlusion fades out by roughly the lower 44% of blade height.
- Flower colours are not affected.

This is a low-cost local shading approximation, not a real shadow map and not screen-space AO. It gives the roots and overlaps more depth without enabling expensive grass shadow casting.

### Directional foliage transmission and soft tips

- Replaced the broad view-only backlight boost with a gated transmission term. It becomes visible when the main light is behind the blade from the camera's point of view, is further shaped by the blade normal, and strengthens toward the upper leaf.
- The transmission tint is a restrained warm green, multiplied by the existing main-light shadow and distance attenuation.
- Softened the default tip and sun-patch multipliers so the upper blades retain colour without looking fluorescent.
- The existing terrain-derived ground tint, world-space wind, flowers, mowing, trails and regrowth remain in place.

This is per-material foliage lighting, not a global post-processing effect. No Bloom, global colour grade, or camera-wide SSAO settings were changed.

## Intentionally unchanged

- Grass candidate count, clumps per square metre and density presets.
- Eight near / four far blades per clump and the existing 16–22 m near-only blade fade.
- Existing grass instance buffers, tile streaming, Burst jobs and wind field.
- Terrain coverage masks and world palette.
- Flower meshes and flower palette.
- The grass renderer's shadow-casting mode remains Off; the new local root shade is deliberately analytic.

## Validation still required

The GitHub repository connection can edit and inspect source but cannot launch the project's local Unity Editor. These checks are therefore still pending:

1. Compile all shader passes on Unity 6000.7.0f1 / URP 17.7.0.
2. Compare the same seed / grass patch with the sun in front, to the side and behind the blades. Transmission should be visible mainly in the backlit case and must not read as emission.
3. Inspect root contact, inner tuft shade and upper blade silhouette from both standing and low camera angles.
4. Inspect the 16–23 m LOD transition and the far clump at 25–50 m. The first four blades must not pop or form an obvious regular cross.
5. Check on slopes and across a streamed 64 m Terrain chunk boundary.
6. Measure GPU time, overdraw and frame time. Near triangle count per clump is unchanged; far geometry adds only two triangles per blade. Wider blade coverage and the transmission fragment term can still increase pixel cost.

Do not turn this into a high-intensity glow or a global post effect to hide geometry problems. Tune the clump layout, AO strength and transmission response against the same in-game camera and seed.

## CI record

Workflow run [#1089](https://github.com/popkakill325-collab/KAVS/actions/runs/53231244855) completed successfully. The Fast KAVS CPU Harness job passed. The full Unity Player build job was skipped because no matching successful Unity build artifact was available. The Harness README explicitly states that KavsGrass mesh generation, wind, rendering, URP rendering and GPU work are outside its runtime coverage. Therefore this CI result is a passing repository Harness run, **not** a grass shader compile or a Play Mode / visual validation.
