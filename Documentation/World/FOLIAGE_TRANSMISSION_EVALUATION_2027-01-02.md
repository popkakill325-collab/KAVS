# Foliage Transmission / SSS — Evaluation Result

**Date:** 2027-01-02  
**Decision:** DEFERRED — no demonstrated value for the current KAVS foliage renderer.  
**Main branch status:** The experimental shader changes were **not merged**.  
**Experiment branch:** `render/foliage-transmission-sss-2027-01-02`

## Result

The experimental foliage-transmission pass was reviewed in the actual KAVS scene. The user reported no noticeable visual difference. The feature is therefore considered **useless for the current project setup for now** and is not approved for production integration.

This is a project-specific decision, not a claim that subsurface scattering or leaf transmission is universally useless.

## Why it does not fit the current tree system

KAVS does not use a conventional foliage setup whose visual target is light visibly shining through a translucent canopy. Its trees use a custom rendering approach and deliberately dense, fully filled stylized crowns. Their intended appearance is an opaque, continuous painted crown; light is not expected to pass through the crown as it would through a sparse, physically oriented collection of translucent leaves.

A generic back-light / thin-surface approximation therefore does not have a meaningful visual target in the current crown representation. Adding more shader logic without a clearly visible result is not justified.

## Decision and guardrails

- Do not merge the experimental tree or grass transmission shader edits into `main`.
- Do not add a dedicated SSS pass, thickness texture, transmission buffer, or other supporting infrastructure for this feature.
- Do not change tree crown density, geometry, material palette, or the custom tree architecture to accommodate this effect.
- Do not treat the absence of visible transmission as a defect in the current tree system.
- Keep the experiment branch only as historical reference; it is not production-ready and must not be used as the new baseline.
- Existing tree and grass lighting remain unchanged on `main`.

Reconsider this only if a future, explicitly approved change to the custom tree renderer establishes a real visual need and a test scene can demonstrate a clear improvement. The effect must then be evaluated against KAVS's own crown representation, not assumed from conventional translucent foliage techniques.

## Validation boundary

The only visual conclusion recorded here is the user's in-scene assessment: no noticeable difference was seen. No claim is made that the experimental shaders passed Unity compilation, that they improve image quality, or that they have a measured GPU cost. The experiment branch contains source changes and static checks only.
