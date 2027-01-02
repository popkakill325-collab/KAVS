# KAVS Grass — individual blade fullness pass

**Date:** 2027-01-02  
**Branch:** `work/grass-blade-fullness-2027-01-02`  
**Base:** `main` at `959c0eb1d0fa59c30f10c64b6af43869b16de9f9`  
**Status:** source changes committed; Unity Editor / Play Mode visual and performance validation pending.

## Intent

Make the existing KAVS grass read a little denser by improving each blade's silhouette and dimensions, not by increasing clump count, candidate density, or mesh complexity.

## Changes

- Default blade height: 0.34 m → 0.36 m (+5.9%).
- Default blade width: 0.045 m → 0.048 m (+6.7%).
- Grass blade mesh rows now use a restrained organic width profile: a slightly narrower root with fuller shoulders and middle. Flower stems retain their previous straight profile.
- Shader taper reduced from 0.55 to 0.50 so the upper blade holds a little more body instead of thinning too quickly.

## Intentionally unchanged

- Clumps per square metre and all density / distance presets.
- Blade count per clump (8 near / 4 far), segment counts, and vertex / triangle count.
- Near/far LOD transition distances and fade logic.
- Wind field, ground-driven tint, grass palette, flowers, mowing, trails, and regrowth.
- Point Grass Renderer assets and renderer are not used.

The change should make nearby grass overlap more naturally through fuller individual blades while keeping the existing placement, rendering workload, and overall KAVS art direction.

## Validation still required

The GitHub repository connection can edit and inspect source but cannot launch the project's local Unity Editor. These checks remain pending:
1. Shader compilation on Unity 6000.7.0f1 / URP 17.7.0.
2. Visual comparison on the same broad grass patch and seed: standing view, low-angle view, and moving camera.
3. Confirmation that the broader blade profile does not make the grass read as flat ribbons at close range.
4. CPU/GPU time, overdraw, and frame-time comparison. Triangle count per blade is unchanged, but wider geometry can change pixel coverage and overdraw.

Do not compensate for an unsatisfactory result by increasing density automatically; first tune the blade silhouette and dimensions.
