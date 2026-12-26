# KAVS Rigidbody Character — code audit and corrective pass

**Date:** 2026-12-26  
**Status:** experimental; not accepted or merged  
**Implementation branch:** `feature/character-motor-2026-12-26`  
**Implementation HEAD after this pass:** `e95137629f68d93ab9545ebef01027fd3a3e01a5`  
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

## 4. Character visual / newly added FBX

A later user commit `1ca69ebb077f4337c1f6e7c56da790cd738a4beb` adds `Character_LowPoly.fbx` at the repository root. The file is stored through Git LFS. However, the current path is outside Unity's `Assets/` folder, so Unity will not import it as a project asset. There is also no adjacent `.meta` file, no prefab reference to this FBX, and the current Rigidbody experiment prefab still contains the built-in capsule mesh with no child Animator.

The repository does contain the separate Character Movement Fundamentals / Capguy sample package, including animation FBXs and a `CapguyAnimator.controller`. This is not a drop-in animation set for the newly added model:
- the Capguy model and its animation clips use `ModelImporter.animationType: 2`, which Unity defines as `Generic`, not Humanoid;
- Generic animation clips depend on the matching source skeleton/bone hierarchy and are not automatically retargetable to an unrelated FBX;
- the existing Capguy controller parameters (`HorizontalSpeed`, `VerticalSpeed`, `OnLand`, `IsGrounded`, etc.) do not match the KAVS motor's current Animator parameter contract (`Speed`, `Grounded`, `Jump`, `FreeFall`, `MotionSpeed`).

Consequently, the newly added FBX is a possible visual candidate, but it is not yet a usable Unity project asset and its rig/scale/mesh quality cannot be confirmed from the LFS pointer alone. Do not copy the Capguy controller onto it or attach the sample controller/motor; that would be an unsafe assumption about rig compatibility.

Next integration step once the asset is placed under `Assets/` with a committed Unity-generated `.meta`:
1. Inspect the imported FBX Rig tab and determine whether its skeleton is Generic or can validly be configured as Humanoid.
2. Select animation clips that match the chosen rig type (or obtain compatible clips for this exact skeleton).
3. Add a visual-only model child to the Rigidbody player, align its origin/scale to the capsule, and keep the physics root as the only Rigidbody/CapsuleCollider.
4. Add an Animator Controller whose parameters match the KAVS motor, then hide the visual mesh from the first-person Game camera without disabling it for Scene View.

Do not create a second physics body for the visual rig.
 
## 5. Static review notes / remaining risks

- `Rigidbody.useGravity = false` is intentional: the motor applies gravity once through `AddForce(..., ForceMode.Acceleration)`, and the water provider returns acceleration rather than moving the body.
- The Rigidbody is dynamic, interpolated, and rotation-locked on X/Z. Unity documents that interpolation owns the Rigidbody Transform between physics steps; do not write the root Transform directly while interpolation is enabled.
- `AddForce` accumulates acceleration for the next physics simulation; the motor's `FixedUpdate` use of `ForceMode.Acceleration` is consistent with the API contract.
- Ground support is still a 12-ray radial sample. It is bounded more tightly now, but steep/uneven terrain and Terrain seams remain a runtime risk.
- Step assist remains based on collision wall contact, a downward top ray, and an `OverlapCapsuleNonAlloc` clearance check. Its interaction with the tighter support probe is unverified.
- Water acceleration is queried before ground-state classification. The provider's current contract is acceleration-only, but entry/exit timing and buoyancy response still need in-game inspection.
- Audio is still emitted from fixed world-space contact points. The emitter pool no longer forcibly truncates active one-shots, but clip duration, perceived stereo placement, mixer routing, and the actual walk/run cadence need listening review.
- Grass trail is sourced from `terrain.target` (the first-person camera target), not an animated foot bone. It is a path-based approximation, not foot IK. It should no longer remain active at idle, but it can still look less convincing than footfall-driven deformation.
- The candidate `Character_LowPoly.fbx` is currently stored outside `Assets/`, has no committed `.meta`, and is not referenced by the player prefab.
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


## 9. Compile error and FBX follow-up (2026-12-26)

The user reported `CS1002: ; expected` at `KAVSRigidbodyMotor.cs:58`. The declaration of `groundProbeDistance` lacked its terminating semicolon. Corrected in implementation commit `5ca34cf843f89f7891579f61bfd5fbbab23c2b2a` (`Fix missing semicolon in Rigidbody motor`). The updated source was fetched again and the semicolon is present.

The same review confirmed that `Character_LowPoly.fbx` was added at repository root rather than under `Assets/`, with no adjacent `.meta`. It therefore is not imported/referenced by the Unity player yet. The experiment player prefab still has its Capsule mesh and no Animator component. The separate Capguy sample package's animation assets are Generic-rig assets, and its controller uses parameter names incompatible with the current KAVS motor. No attempt was made to force those clips onto the new FBX.

No Unity compile, build, Editor, PlayMode, Harness, or other tests were run. This remains a source/repository inspection only. `main` remains unchanged at `5695252763cbe347e07be5a4e1f3ad418c85008d`.


## 10. Follow-up audio compile error (2026-12-26)

The user reported `CS1002: ; expected` at `Assets/Game/Audio/Runtime/KAVSPlayerAudio.cs:21`. The current feature-branch source contained `const int WorldEmitterCount = 8` without a terminating semicolon. Corrected to `const int WorldEmitterCount = 8;` in implementation commit `7b35119c55733c0b1fdb0d6aeef11e181efabb93`.

The exact source line was re-fetched after the update. No Unity compile/build/editor/test was run; this confirms the repository source correction only, not the local Editor state. `main` remains unchanged.


## 11. Full audit of the actual GameWorld movement path

**Important correction to the earlier Rigidbody-focused pass:** the active player in `Assets/Game/Scenes/GameWorld.unity` is the ordinary Starter Assets `PlayerCapsule`, not `PlayerCapsule_RigidbodyExperiment`. The scene prefab instance references GUID `c5efc39a8aaf6e64ea40e9ad573e9b47`, which matches `PlayerCapsule.prefab.meta`. The Rigidbody experiment has a different GUID (`b8c5f124d90347f8a6e2c10b5d7a9341`) and is not referenced by GameWorld. Therefore changes made only to `KAVSRigidbodyMotor.cs` could not change the character controlled by this scene. The live movement owner is `FirstPersonController` + `CharacterController`.

### 11.1 Runtime ownership and movement path

Reviewed the GameWorld scene and both player prefabs, including their component flags and meta GUIDs:
- `GameWorld.unity` instantiates `PlayerCapsule`.
- Its root has an enabled `CharacterController`, enabled `FirstPersonController`, `StarterAssetsInputs`, `PlayerInput`, `BasicRigidBodyPush`, and the KAVS water interactor. It does not have a Rigidbody.
- The separate Rigidbody experiment has its own Rigidbody motor and disabled legacy CharacterController/FirstPersonController components. It is not the active scene player.
- `KavsGameWorldBootstrap.Start` disables the active controller while Terrain is prepared, places the player at the selected spawn, then re-enables it and invokes `ResetAfterTeleport`. Later it only relocates the player on below-terrain recovery. It is not a per-frame locomotion owner.
- `InfiniteTerrain.LiftTarget` can move a target once during initial setup, but GameWorld bootstrap explicitly sets `liftTargetAboveGround = false` before rebuilding the gameplay Terrain.
- `FirstPersonController.Update` is the active movement loop: `GroundedCheck`, `JumpAndGravity`, then one `CharacterController.Move` in `Move`. The persistent `_physicsVelocity` is integrated there. Unity's CharacterController is not force-driven; movement occurs through its Move call.
- `KAVSWaterInteractor.GetMovementAcceleration` returns acceleration; it does not move the root Transform. In the dry state it returns zero. Its serialized water velocity defaults to zero.
- `KAVSPlayerAudio`, grass, camera/underwater FX, and the water wake code read the player/camera Transform for effects but do not write player position or velocity.
- `BasicRigidBodyPush` applies an impulse to a *hit dynamic Rigidbody*, not to the CharacterController player.
- No separate root Transform writer or `AddImpulse` caller was found in the Assets C# sweep. Terrain chunks, camera rigs, water surfaces, particle emitters, and preview cameras move their own transforms only.

### 11.2 Confirmed input and idle-motion issues

1. **The active motor's grounded braking was too dependent on material friction.** The active `PlayerCapsule` has no Physics Material on the CharacterController, and runtime TerrainCollider creation does not assign one. The fallback `DefaultGroundKineticFriction = 1.15` at gravity 15 m/s² gives roughly 17.25 m/s² on level ground. That is finite braking, but it leaves an unnecessarily long coast after a sprint. Added `GroundStopDeceleration = 32` and use the greater of this value and the computed kinetic-friction deceleration in the grounded, no-input branch. `Vector3.MoveTowards` still limits the braking step to the remaining tangent speed, so the velocity cannot reverse. The separate steep-slope sliding path is unchanged. Approximate stop times on flat ground: 7 m/s → 0.22 s; 4 m/s → 0.13 s, assuming continuous grounded state and zero input.

2. **The CharacterController received a support-bias Move delta even after input had been released.** The grounded path always added `-groundNormal * GroundStickSpeed` to the per-frame Move vector. That vector is intended to keep a moving capsule attached to uneven ground, but there is no need to keep issuing an extra support displacement while the player is idle and the horizontal motor is braking. The final implementation applies the support bias in the ordinary walkable-ground path only while `inputMagnitude > 0`. The steep-slope sliding path retains its normal-directed support bias so the slope solver remains independent. This change does not directly set the root Transform and does not erase stored horizontal momentum; it removes the extra idle Move component.

3. **The active prefab had analog movement disabled.** With `analogMovement = 0`, any analog vector above the motor deadzone was promoted to full movement magnitude. The active action asset is `StarterAssets.inputactions` (GUID `4419d82f33d36e848b3ed5af4c8da37e`), not the separate `Assets/Game/Input/InputSystem_Actions.inputactions`; the active left-stick binding already has `StickDeadzone`. The prefab now sets `analogMovement = 1`, so movement magnitude is preserved after that processor/deadzone. Keyboard composite values remain full magnitude.

4. **Input state was not explicitly cleared on application focus loss or input-device loss.** `StarterAssetsInputs.OnApplicationFocus` previously updated only cursor state; there was no `PlayerInput.OnDeviceLost` handler. A lost release/device event could leave the cached `move` or `sprint` state set. Added one `ClearInputState` method and invoke it when focus is lost, the Input System reports device loss, and UI focus is enabled. This is input-state hardening, distinct from physical braking.

### 11.3 Final files changed in this audit

- `Assets/Starter Assets/Runtime/FirstPersonController/Scripts/FirstPersonController.cs`: serialized `GroundStopDeceleration`; grounded no-input braking; support bias is no longer issued during idle on walkable ground.
- `Assets/Starter Assets/Runtime/FirstPersonController/Prefabs/PlayerCapsule.prefab`: serializes `GroundStopDeceleration: 32` and `analogMovement: 1` on the prefab actually instantiated by GameWorld.
- `Assets/Starter Assets/Runtime/InputSystem/StarterAssetsInputs.cs`: clears cached input when the app loses focus or PlayerInput loses its device, and reuses the same clearing method when UI takes focus.

Implementation commits:
- `7e5fdbdaa1920c01edda41ff3aa01fd6d6bfe76b` — `Fix grounded CharacterController drift` (braking field + no-input braking; the intermediate world-down support-bias experiment was subsequently corrected).
- `f7a81ae8314d8f6a2c8077685f164c5cef09fcdf` — `Tune PlayerCapsule grounded stop and analog input`.
- `ee10c4880392398c1a8b841cb3dd5ea1c1f5feeb` and `a359bbb8eaf3edf218fe3560901863f04cab3edf` — final support-bias condition: preserve normal-directed bias for steep sliding, apply it on walkable ground only while moving.
- `e95137629f68d93ab9545ebef01027fd3a3e01a5` — `Clear stale player input on focus or device loss`.

### 11.4 Source inventory checked

All 57 C# files under `Assets/` were swept for direct root-transform, CharacterController.Move, Rigidbody velocity/force, MovePosition/MoveRotation, and AddImpulse writers. The active movement/input, water acceleration, bootstrap, Terrain target, push, audio, grass, and camera paths were then inspected in depth. The sweep found no second per-frame player-root movement owner beyond `FirstPersonController`; matches in Terrain, camera, water, and FX code were writes to their own environment/effect transforms.

- `Assets/Editor/KavsPlayModeBootstrap.cs`
- `Assets/Editor/KavsShoreLinePackageInstaller.cs`
- `Assets/Game/Audio/Editor/KAVSAudioLibraryBuilder.cs`
- `Assets/Game/Audio/Runtime/KAVSAudioLibrary.cs`
- `Assets/Game/Audio/Runtime/KAVSPlayerAudio.cs`
- `Assets/Game/Player/Runtime/KAVSCharacterMovementMath.cs`
- `Assets/Game/UI/KavsMenu.cs`
- `Assets/Game/UI/KavsMenuWorldPreview.cs`
- `Assets/Game/World/Grass/Runtime/KavsGrass.cs`
- `Assets/Game/World/Grass/Runtime/KavsGrassJob.cs`
- `Assets/Game/World/KavsGameWorldBootstrap.cs`
- `Assets/Game/World/KavsGraphicsSettings.cs`
- `Assets/Game/World/Terrain/Editor/KAVSTerrainSetup.cs`
- `Assets/Game/World/Terrain/Editor/TerrainToolsWindow.cs`
- `Assets/Game/World/Terrain/Runtime/ChunkJobs.cs`
- `Assets/Game/World/Terrain/Runtime/FlyCamera.cs`
- `Assets/Game/World/Terrain/Runtime/InfiniteTerrain.cs`
- `Assets/Game/World/Terrain/Runtime/TerrainPalette.cs`
- `Assets/Game/World/Terrain/Runtime/TerrainPresets.cs`
- `Assets/Game/World/Terrain/Runtime/TerrainRuntimePanel.cs`
- `Assets/Game/World/Terrain/Runtime/WorldField.cs`
- `Assets/Game/World/Terrain/Runtime/WorldNoise.cs`
- `Assets/Game/World/Water/Editor/KavsShoreLineRendererInstaller.cs`
- `Assets/Game/World/Water/Runtime/KAVSBuoyancyBody.cs`
- `Assets/Game/World/Water/Runtime/KAVSCalmWaterBody.cs`
- `Assets/Game/World/Water/Runtime/KAVSUnderwaterController.cs`
- `Assets/Game/World/Water/Runtime/KAVSWaterFx.cs`
- `Assets/Game/World/Water/Runtime/KAVSWaterInteractor.cs`
- `Assets/Game/World/Water/Runtime/KAVSWaterPhysicsMath.cs`
- `Assets/Game/World/Water/Runtime/KAVSWaterStampMath.cs`
- `Assets/Game/World/Water/Runtime/KAVSWaterStrideMath.cs`
- `Assets/HardArtcore/ShoreLine/Editor/AssemblyInfo.cs`
- `Assets/HardArtcore/ShoreLine/Editor/CoreDefines.cs`
- `Assets/HardArtcore/ShoreLine/Editor/ShoreLineSetup.cs`
- `Assets/HardArtcore/ShoreLine/Editor/ShoreLineShaderGUI.cs`
- `Assets/HardArtcore/ShoreLine/Editor/WaterInspectorMath.cs`
- `Assets/HardArtcore/ShoreLine/Editor/WaterInspectorStyles.cs`
- `Assets/HardArtcore/ShoreLine/Editor/WaterMeshWindow.cs`
- `Assets/HardArtcore/ShoreLine/Editor/WaterSurfaceEditor.cs`
- `Assets/HardArtcore/ShoreLine/Editor/WaveCardDrawer.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/Effects/ShoreLineFeature.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/Effects/WaterEffectSource.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/Effects/WaterEffects.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/Effects/WaterSample.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/GerstnerWaves.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/KAVSNoiseWaves.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/OceanLod.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/ShoreLineInfo.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/WaterMeshBuilder.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/WaterQuality.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/WaterSurface.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/WaterTuning.cs`
- `Assets/HardArtcore/ShoreLine/Runtime/WaveDistance.cs`
- `Assets/Starter Assets/Runtime/Common/BasicRigidBodyPush.cs`
- `Assets/Starter Assets/Runtime/FirstPersonController/Scripts/FirstPersonController.cs`
- `Assets/Starter Assets/Runtime/FirstPersonController/Scripts/KAVSRigidbodyMotor.cs`
- `Assets/Starter Assets/Runtime/InputSystem/StarterAssetsInputs.cs`

### 11.5 Documentation and verification boundary

Unity documentation consulted:
- CharacterController.Move: https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/charactercontroller/move — `Move` accepts a movement delta and does not apply gravity.
- CharacterController: https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/charactercontroller — CharacterController movement is performed through explicit movement calls; it is not driven by Rigidbody forces.
- OnControllerColliderHit: https://docs.unity.cn/6000.6/Documentation/ScriptReference/MonoBehaviour.OnControllerColliderHit.html — collision callback occurs during CharacterController movement and is used by the push/contact logic.
- PlayerInput notification behavior: https://docs.unity.cn/Packages/com.unity.inputsystem@1.6/manual/PlayerInput.html — Send Messages uses GameObject.SendMessage; device-loss notification is named `OnDeviceLost`, matching the handler added to `StarterAssetsInputs`.

The source and prefab files were fetched again after the updates and the final declarations/conditions were confirmed in repository content. **No Unity compile, build, Editor, PlayMode, Harness, CI, or other tests were run**, per the repository testing constraint. This is a static source/configuration correction, not a claim that runtime movement has been verified on the user's machine. The active feature branch is `e95137629f68d93ab9545ebef01027fd3a3e01a5`; `main` remains `5695252763cbe347e07be5a4e1f3ad418c85008d` and unchanged. No branch was created.
