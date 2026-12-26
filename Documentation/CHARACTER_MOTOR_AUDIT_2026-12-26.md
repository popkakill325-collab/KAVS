# KAVS Rigidbody Character — code audit and corrective pass

**Date:** 2026-12-26  
**Status:** experimental; not accepted or merged  
**Implementation branch:** `feature/character-motor-2026-12-26`  
**Implementation HEAD after this pass:** `91e2d706d0289bb6ab2e7ad5af1622413fc7609a`  
**Audit branch:** `audit/character-motor-2026-12-26`  
**Main:** `5695252763cbe347e07be5a4e1f3ad418c85008d` (unchanged)

## 1. User-reported symptoms

- Rigidbody character continues to drift while the player is not pressing movement.
- Footstep sounds arrive in short clusters (roughly 2–4), then leave an unnatural gap.
- Grass bending looks like a strong invisible force pushes the vegetation aside.
- The experiment player looks like a primitive capsule/sphere instead of a character.

Per user instruction, **no tests are to be run** in this repository. No CI, build, Harness, PlayMode, or Editor test was started during this corrective pass. All conclusions below are source/configuration review only.

## 2. Confirmed source-level causes and corrections

### 2.1 Ground support could classify a visibly separated capsule as grounded

Before the correction, the support probe used:
- `groundProbeDistance = 0.4 m`;
- an additional `maximumStepHeight = 0.25 m` extension while already grounded;
- a final acceptance condition that allowed `error <= groundProbeDistance + maximumStepHeight` even when the extension was not active.

That could preserve Grounded state with the sampled support surface as much as 0.65 m below the capsule's feet. The motor would then run its grounded movement path instead of falling/air-control logic. This is a concrete support-classification defect, not merely a tuning guess.

Correction:
- default support distance reduced to 0.16 m;
- support ray length no longer receives the step-height extension;
- accepted support error is bounded by the configured support distance;
- step climbing remains a separate wall/top/clearance operation in `TryStepAssist`.

The new prefab serializes `groundProbeDistance = 0.16`.

### 2.2 Ground stop response was too weak for the reported idle drift

The old fallback on a level plane used only `μk × normalGravity` (default coefficient 1.15, about 17.25 m/s² at 15 m/s² gravity). On non-perfectly level support, braking was delegated to the surface-material friction path, so a low-friction support material could leave residual movement longer than intended.

Correction:
- introduced `groundStopDeceleration = 32 m/s²`;
- on a level support with no movement input, the brake is the greater of this value and the material-derived kinetic-friction deceleration;
- the existing no-reversal cap still limits the braking impulse to the current tangent speed per fixed step;
- this does not change sprint takeoff momentum or air steering.

This is a deliberate player-control stop response, not an attempt to simulate physical material friction exactly.

### 2.3 Footstep scheduling could interrupt already-playing one-shots

The previous audio system had four world emitters. If all four were busy, `GetAvailableEmitter` stopped the next emitter and reused it. Unity documents that `AudioSource.isPlaying` includes clips played with `PlayOneShot`, so this branch can cut off an active footstep when the pool is saturated.

Correction:
- expanded the emitter pool from 4 to 8;
- removed the fallback that stops an active source;
- if every emitter is busy, the new event is skipped instead of chopping an existing sound;
- Rigidbody footsteps now require actual movement input in addition to grounded/non-sliding state, so residual physical drift does not sound like intentional walking.

The existing distance-based gait scheduling remains in place. The exact subjective cadence still needs to be judged in the game; no sound playback was tested.

### 2.4 Grass trail timestamps were refreshed while the player stood still

The previous `UpdateTrail` rewrote the current trail point and its timestamp every LateUpdate, even if the player had not moved by the minimum trail spacing. The shader uses that timestamp to calculate freshness. Therefore the latest point remained perpetually fresh while the player was idle, continuously bending grass around a stationary character. This directly matches the user's description of an invisible force.

Correction:
- a trail point is now written only after the player moves at least `TrailStep`;
- standing still no longer refreshes the last point's timestamp;
- trail history is cleared after a large teleport to avoid a long artificial deformation path;
- shader influence radius was reduced from 0.85 m to 0.6 m;
- bend target magnitude was reduced from 1.5 to 0.45;
- maximum combined bend magnitude was reduced from 1.2 to 0.55;
- vertical separation rejection tightened from 1.5 m to 0.65 m.

The intended result is a short-lived, localized footprint trail, not a radial force field around the player. The deformation remains shader-driven and must be visually reviewed in Unity.

## 3. Files changed on implementation branch

- `Assets/Starter Assets/Runtime/FirstPersonController/Scripts/KAVSRigidbodyMotor.cs`
- `Assets/Starter Assets/Runtime/FirstPersonController/Prefabs/PlayerCapsule_RigidbodyExperiment.prefab`
- `Assets/Game/Audio/Runtime/KAVSPlayerAudio.cs`
- `Assets/Game/World/Grass/Runtime/KavsGrass.cs`
- `Assets/Game/World/Grass/Resources/KAVSGrass.shader`

Commit:
- `91e2d706d0289bb6ab2e7ad5af1622413fc7609a` — Rigidbody experiment — tighten grounding, footsteps and grass trails

## 4. Character visual / Unity Robot

The current repository tree contains no Unity Robot / Robot Kyle model or prefab. The Rigidbody experiment prefab's child `Capsule` contains Unity's built-in capsule mesh renderer, which explains the primitive-looking body. The collider and renderer are currently on the same child object; hiding the renderer does not require disabling the CapsuleCollider.

Unity's official Asset Store listing for **First Person + Third Person | Character Controllers** is free, lists URP compatibility through Unity 6000.3, and its package content includes a Robot Kyle character controller according to the package description. The listing currently shows package v2.0.2 (Oct 26, 2026), 76.6 MB, and a non-standard EULA. It is not present in the KAVS repository, so no robot mesh can be referenced safely yet and no third-party mesh was fabricated as a placeholder.

Before a robot prefab can be integrated, import that official package into the project and confirm its actual asset paths/metadata. Then create a child visual rig, exclude its renderers from the first-person camera's culling mask (while retaining Scene View visibility), and keep the Rigidbody + CapsuleCollider as the only physics body. Do not put colliders or a second Rigidbody on the visual rig.

## 5. Static review notes / remaining risks

- `Rigidbody.useGravity = false` is intentional: the motor applies gravity once through `AddForce(..., ForceMode.Acceleration)`, and the water provider returns acceleration rather than moving the body.
- The Rigidbody is dynamic, interpolated, and rotation-locked on X/Z. Unity documents that interpolation owns the Rigidbody Transform between physics steps; do not write the root Transform directly while interpolation is enabled.
- `AddForce` accumulates acceleration for the next physics simulation; the motor's `FixedUpdate` use of `ForceMode.Acceleration` is consistent with the API contract.
- Ground support is still a 12-ray radial sample. It is bounded more tightly now, but steep/uneven terrain and Terrain seams remain a runtime risk.
- Step assist remains based on collision wall contact, a downward top ray, and an `OverlapCapsuleNonAlloc` clearance check. Its interaction with the tighter support probe is unverified.
- Water acceleration is queried before ground-state classification. The provider's current contract is acceleration-only, but entry/exit timing and buoyancy response still need in-game inspection.
- Audio is still emitted from fixed world-space contact points. The emitter pool no longer forcibly truncates active one-shots, but clip duration, perceived stereo placement, mixer routing, and the actual walk/run cadence need listening review.
- Grass trail is sourced from `terrain.target` (the first-person camera target), not an animated foot bone. It is a path-based approximation, not foot IK. It should no longer remain active at idle, but it can still look less convincing than footfall-driven deformation.
- No Unity Robot model is currently available inside the repository.
- No automated or runtime tests were run by request. No claim is made that the code compiles or that the movement/audio/grass feel is accepted.

## 6. Unity documentation consulted

- Rigidbody interpolation (6000.6): https://docs.unity.com/en-us/engine/6000.6/manual/physics-section/physics-overview/rigidbody/rigidbody-interpolation
- Rigidbody component / dynamic and interpolation settings (6000.6): https://docs.unity.com/en-us/engine/6000.6/manual/physics-section/physics-overview/rigidbody/class-rigidbody
- Rigidbody.linearVelocity (6000.7 API reference): https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/rigidbody/linearvelocity
- Rigidbody.AddForce and ForceMode.Acceleration (6000.7): https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/rigidbody/addforce
- AudioSource.isPlaying including PlayOneShot (6000.6): https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/audiosource/isplaying
- Terrain grass detail modes and instanced meshes (6000.6): https://docs.unity.com/en-us/engine/6000.6/manual/creating-environments/script-terrain/terrain-grass
- Terrain grass wind/bending settings (6000.6): https://docs.unity.com/en-us/engine/6000.6/manual/creating-environments/script-terrain/terrain-other-settings
- Unity Robot Kyle package candidate: https://assetstore.unity.com/packages/3d/characters/first-person-third-person-character-controllers-196526

## 7. Acceptance status

Not accepted. The next in-Editor review should cover:
1. Release all movement input on flat ground and on a shallow slope; observe residual drift.
2. Walk/run at steady speed for at least 15 seconds; listen for stable alternating cadence without clipped samples.
3. Stand still for 5 seconds, then walk through grass; verify that grass returns to upright after the trail lifetime and is not bent at idle.
4. Inspect the Rigidbody root, capsule collider, and eventual Robot Kyle visual rig separately in Scene View.
5. Check step-up, water entry/exit, pushing dynamic props, and camera interpolation.

No changes were made to `main`. No new branch was created.

## 8. Follow-up refinement after the first corrective commit

A second source review found two related edge cases and they were corrected in implementation commit `6354e05f817750d6e89eeb7ae328f56f250d6e94`:

- A low-friction support Physics Material could still allow a character to break away on a slope that the motor classified as walkable. For non-sliding support, the motor now enforces a minimum static-friction coefficient derived from the configured walkable slope limit (`tan(walkableSlopeLimit) × 1.05`). This keeps the walkable/sliding policy internally consistent. Steep sliding retains the support material's friction values.
- The previous footstep accumulator could emit up to two catch-up steps in one LateUpdate after a frame hitch. It now emits at most one audible step per rendered frame and discards whole-step backlog after a hitch, preventing clustered catch-up bursts.

The latest implementation HEAD is now `6354e05f817750d6e89eeb7ae328f56f250d6e94`. No tests were run.
