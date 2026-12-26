# KAVS Character Motor — implementation audit
**Date:** 2026-12-26  
**Status:** implementation in progress; not accepted or merged  
**Working branch:** `feature/character-motor-2026-12-26`  
**Working HEAD audited:** `a630964687fc96c3ce5bea5b965b5416d647ed4f`  
**Base checkpoint / main at start:** `5695252763cbe347e07be5a4e1f3ad418c85008d`  
**Audit branch:** `audit/character-motor-2026-12-26` (documentation-only branch)

## 1. Scope and decision

The player remains a kinematic `CharacterController`. No `Rigidbody` is added to the player. The intended result is an upright, responsive first-person character with physically motivated acceleration, momentum, slope sliding and air motion—not a fully dynamic physics prop.

The existing Starter Assets Input System, Cinemachine camera, player capsule, water rendering and world/terrain systems are retained. The character motor remains the single owner of player velocity and performs exactly one `CharacterController.Move` per frame.

## 2. Baseline inventory

The checkpoint's player was configured with:
- `CharacterController`: height 1.7 m, radius 0.3 m, step offset 0.25 m.
- Starter Assets input and Cinemachine camera target.
- `MoveSpeed = 4 m/s`, `SprintSpeed = 7 m/s`, `JumpHeight = 1.5 m`, gravity magnitude 15 m/s².
- Existing `ICharacterWaterMovement` provider implemented by `KAVSWaterInteractor`.
- Existing `BasicRigidBodyPush` component, initially disabled in the PlayerCapsule prefab.

The previous motor had separate `controlledVelocity`, vertical velocity and slope velocity paths. It also exposed fixed slide acceleration/speed/braking values (8, 8 m/s and 16 m/s²), and a hard fall-speed clamp (-53 m/s). Ground support could be inferred from a sphere overlap without examining the actual support normal.

## 3. Implemented architecture

### One velocity owner

`FirstPersonController` now stores one persistent world-space `_physicsVelocity`. Ground steering, sliding, jump takeoff, air control, external impulses and water acceleration all update this same state.

There is one `_controller.Move(movementVelocity * deltaTime)` call in the motor. The camera and Input System remain separate from movement integration.

### Surface classification

- Support is sampled using 12 downward vertical Raycasts around the bottom capsule footprint.
- Trigger colliders and layers outside `GroundLayers` are ignored.
- The hit's actual surface normal is used. A support must face upward and be no steeper than 88°.
- Ordinary walking/sprinting uses a separate `WalkableSlopeLimit = 55°`.
- A 3° hysteresis is used when leaving the active slide state (52° stop threshold).
- A 90° wall is a collision, not a support plane. Contact with a wall cannot turn it into walkable ground.
- Support separation is evaluated by the velocity component along the support normal, not world-space Y. Uphill or downhill tangent motion therefore remains attached to the plane even when its world Y component is positive or negative.
- `OnControllerColliderHit` removes only velocity directed into the collision plane and retains tangential momentum.

The prefab's native `CharacterController.slopeLimit` is set to 89° so Unity's built-in movement geometry does not impose the old 55° uphill-climb policy before the motor can apply its own walk/slide classification. The motor still rejects support normals over 88° and still uses 55° as its walkability threshold.

### Ground movement and friction

- Walk and sprint targets remain 4 and 7 m/s.
- Ground steering uses `GroundAcceleration = 28 m/s²` toward the requested tangent velocity.
- Releasing input no longer applies an arbitrary fixed deceleration. Residual momentum is reduced by kinetic friction using `a_f = μ_k g_n`, where `g_n` is the gravity component normal to the current support plane.
- Ordinary grounded braking now has a separate fallback kinetic-friction coefficient of 1.15; steep-slope sliding retains 0.75. A collider's Physics Material dynamic friction overrides the corresponding fallback when available.

### Input noise and idle drift

- Ground movement now applies a 0.15 stick/input dead zone before building a requested velocity. Analog input is remapped across the remaining range; non-analog input becomes full magnitude only after crossing the dead zone.
- This is intended to reject controller noise that previously turned any non-zero input value into a full-speed request. Actual device-level drift still requires runtime validation.

### Slope sliding

The player receives no fixed slide speed and no hand-authored slide braking constant. Ordinary input steering is suppressed while sliding.

The support-plane calculation uses:
- gravity projected onto the support plane;
- static friction to decide whether a resting character breaks away;
- kinetic friction once sliding has begun;
- quadratic resistance opposing sufficiently fast tangential velocity.

At rest, sliding starts only when tangential gravity exceeds static friction. Once moving, acceleration uses kinetic friction. The helper now receives the integration delta time and limits only the kinetic-friction impulse so it cannot reverse a near-zero tangent velocity in a single frame; gravity and quadratic drag remain active. Coefficients are currently provisional:
- fallback static friction: 0.95;
- fallback kinetic friction: 0.75 for steep-slope sliding; ordinary grounded braking uses a separate 1.15 fallback;
- quadratic slope drag coefficient: 0.15 m⁻¹.

If a support collider has a Physics Material, its static and dynamic friction are read from that support-side material. This is a motor-level surface profile, **not** a reproduction of PhysX's effective pair friction: the current implementation does not combine the character's and support collider's materials through `frictionCombine`. TerrainLayer-specific friction sampling is not implemented; Unity Terrain currently uses its TerrainCollider material or the shared fallback value.

### Jump and airborne movement

Jump takeoff adds a vertical component to the existing velocity:
`v_after = v_before + up * sqrt(2 * |g| * JumpHeight)`.

The pre-jump tangential/horizontal momentum is not replaced or clamped. Air control remains acceleration-based:
- normal air-control acceleration: 4 m/s²;
- sprint air-control acceleration: 7 m/s².

Shift in air therefore adds controlled acceleration; it does not apply an instantaneous speed bonus or replace accumulated momentum.

Air resistance is quadratic and split by axis:
- vertical coefficient: 0.005 m⁻¹;
- horizontal coefficient: 0.02 m⁻¹.

There is no hard terminal-velocity clamp. Jump is allowed from a valid steep support while sliding; it adds upward takeoff velocity without replacing the existing tangent momentum. With gravity magnitude 15 m/s², the idealized vertical equilibrium is approximately 54.8 m/s. With 7 m/s² sustained horizontal air-sprint acceleration and coefficient 0.02 m⁻¹, the idealized horizontal drag equilibrium is approximately 18.7 m/s. These are mathematical equilibria, not velocity caps.

### Frame-budgeted streaming cleanup

- `InfiniteTerrain.RefreshWanted` now snapshots recycle/active candidates and processes chunk recycling, visibility/collider/LOD updates, and prop-queue construction incrementally through the existing `mainThreadWorkBudgetMilliseconds` budget. Queue construction remains a bounded synchronous pass over the already distance-sorted ring offsets.
- `KavsGrass.Unload` now releases at most one stale tile per `LateUpdate`. A stale tile is already excluded from rendering by the distance test in `Draw`, so deferred disposal temporarily retains memory but does not intentionally keep out-of-range grass visible.
- These changes remove unbounded batches of Unity-side chunk operations and GPU buffer releases from a single frame. They are code-level mitigations; only a Unity Profiler capture and high-speed traversal can establish the actual frame-time improvement.

### Water and prop interactions

The existing `ICharacterWaterMovement` contract remains in place. The water provider returns acceleration in m/s² and does not move the character. The water interactor and water visuals/effects have not been rewritten in this work.

The existing Starter Assets `BasicRigidBodyPush` component was enabled on the player prefab with strength 1.1 and layer mask Default only. This lets the kinematic player impart a small impulse to eligible dynamic props without making the player a Rigidbody.

## 4. Assembly dependency correction

The first implementation placed `KAVSCharacterMovementMath` in the predefined `Assembly-CSharp` while the Starter Assets controller belongs to `Unity.StarterAssets`. An asmdef assembly must not depend on the predefined `Assembly-CSharp` assembly.

The current working HEAD corrects this by:
- adding `Assets/Game/Player/Runtime/KAVS.Character.asmdef`;
- making the shared math type public;
- adding `KAVS.Character` to `Unity.StarterAssets.asmdef`.

This was a static architecture correction. The Unity build must still confirm that all assembly references resolve in the actual editor/player compilation.

## 5. Changed files

- `Assets/Game/Player/Runtime/KAVS.Character.asmdef` (+ meta)
- `Assets/Game/Player/Runtime/KAVSCharacterMovementMath.cs` (+ meta)
- `Assets/Starter Assets/Runtime/Unity.StarterAssets.asmdef`
- `Assets/Starter Assets/Runtime/FirstPersonController/Scripts/FirstPersonController.cs`
- `Assets/Game/World/Grass/Runtime/KavsGrass.cs`
- `Assets/Game/World/Terrain/Runtime/InfiniteTerrain.cs`
- `Assets/Game/World/Water/Runtime/KAVSWaterInteractor.cs`
- `Assets/Starter Assets/Runtime/FirstPersonController/Prefabs/PlayerCapsule.prefab`
- `Harness/Stubs/UnityEngine.cs`
- `Harness/Tests/CharacterMovementMathTest.cs`
- `.github/workflows/kavs-validation.yml`

No world-generation algorithms, Terrain rendering/materials, water shaders, camera rig or input bindings were changed. Runtime chunk-refresh scheduling and grass-tile cleanup were changed to spread their Unity-side work across frames.

## 6. Commits

1. `0b394fa9e99667f9bc923c8394b268353fc9fd30` — Motor Stage 1: add tested character movement math
2. `9c851f8867d2faa16746c9e1a5696eea20148da2` — Motor Stage 2: unify CharacterController movement and support detection
3. `6d4555077d705bb415f9389fbda7fb9b7c6473c9` — Motor Stage 2.1: remove obsolete movement parameters
4. `4385c5d7d3cd079fb43c362f7c93451ad4ab2a99` — Motor Stage 3: separate walkability from collision slope handling
5. `c59096174646aeb1b0b763be442ccc38951f26c2` — Motor Stage 3.1: preserve ground momentum with surface friction
6. `ead5594b86ed23d084fd336e089d5c86066e97ce` — Motor Stage 3.2: improve steep-slope support sampling
7. `95b5126d5866a6fd8e744b1ea3494a6f1ff11781` — Motor Stage 3.3: detect support separation along surface normal
8. `e4eec94cb0454aef0ba06bb86e75cc6612926e1f` — Motor Stage 3.4: keep support-relative movement events consistent
9. `1c796bf106026cd14bc243e1f73d37933260c7a6` — Motor Stage 3.5: balance horizontal and vertical air resistance
10. `58aa4929ca7dec2d0cbf7e39d9130be5eebc9b07` — Motor Stage 3.6: remove duplicate serialized movement settings
11. `057af8fa37f553e3eb9a991bcc59c17a7073f5b5` — Motor Stage 3.7: correct quadratic drag coefficient units
12. `80c81463d02438bc1c0542ea47643f1ed63c8116` — Motor Stage 3.8: apply kinetic friction after breakaway
13. `2034b4de6585a5d4e4aef48a252cbb2bed9bdacd` — Motor Stage 3.9: enable light Rigidbody prop pushing
14. `32c2923d4582bc93b9a993f90ebee9af30c5c2b9` — Motor Stage 3.10: resolve character math assembly dependency
15. `479a76aa6eb7a7d46219241979d6de0c1864b2f7` — Motor Stage 3.11: use one surface kinetic-friction profile
16. `c838074eb4e2e3c385b3c57a6de9042077efd7a9` — Motor Stage 3.12: remove idle input drift and bound friction and grass cleanup
17. `2c2cfe5ac564d516b83431548beebe0876135fcc` — Motor Stage 3.13: budget chunk-boundary refresh work
18. `0e848405267b99758cdc42152530891e01c0168f` — Motor Stage 3.14: instrument movement costs and verify low-speed friction
19. `de95b63b0adcc5bf596553e36625617ae6b96bb9` — Motor Stage 3.15: keep tangent normalization compatible with Harness
20. `07f56bc2bef69233ca4bad3e737cc76f04c31447` — Motor Stage 3.16: preallocate refresh work and profile movement subsystems
21. `a630964687fc96c3ce5bea5b965b5416d647ed4f` — Motor Stage 3.17: avoid profiler local name collision in water interactor

## 7. Automated test coverage and current validation state

A new deterministic Harness suite covers:
- 30° walkable vs. 60° non-walkable surface classification;
- 85° steep support vs. 90° wall rejection;
- tangent uphill/downhill velocity vs. separation along support normal;
- static breakaway and kinetic friction acceleration;
- ground friction scaling with normal gravity load;
- quadratic drag direction and speed-squared scaling;
- vertical falling equilibrium without a hard clamp;
- horizontal air-sprint drag equilibrium.

The Unity stubs were extended only for the vector/math methods required by these pure calculations. A first follow-up run exposed that the stub lacks `Vector3 / float`; the production code now normalizes by multiplying by the reciprocal, which is equivalent and keeps the Harness compatible. A regression case now verifies that kinetic friction can bring a near-zero downhill velocity to rest without reversing it in one integration step.

The player motor now exposes Unity Profiler markers `KAVS.Player.GroundCheck`, `KAVS.Player.JumpAndGravity`, `KAVS.Player.Move`, and nested `KAVS.Player.CharacterControllerMove` so support sampling, jump integration, managed movement, and the native controller solve can be separated in a real capture. Additional markers isolate `KAVS.Grass.UpdateTrail`, `KAVS.Grass.UpdateMaterial`, `KAVS.Grass.Draw`, `KAVS.Water.MovementAcceleration`, and `KAVS.Water.Interactor.LateUpdate`.

`InfiniteTerrain.Setup` preallocates the active/recycle snapshots and terrain/prop queues based on the configured preload/unload radius. `ClearAll` resets the incremental refresh indices and pending state, preventing stale work from surviving disable/rebuild cycles. The water interactor's LateUpdate profiler scope uses a distinct local name from its surface-sample buffer; this was caught by static review and corrected before the current validation run.

**CI status at this audit revision:** run #219 for the earlier HEAD `479a76aa6eb7a7d46219241979d6de0c1864b2f7` completed successfully. Run #220 for `c838074eb4e2e3c385b3c57a6de9042077efd7a9` completed with a Harness compile failure: Unity Player build and core terrain Harness passed, but the character-movement Harness stopped at `Vector3 / float` because the repository's test stub does not define that operator. The code now uses equivalent multiplication by the reciprocal in commit `de95b63`; the failure was not a Unity Player compile failure. Run #221 was cancelled after a newer push. Run #222 for the pre-fix instrumentation commit `0e848405267b99758cdc42152530891e01c0168f` completed with the same Harness stub operator failure. Run #223 for `de95b63b0adcc5bf596553e36625617ae6b96bb9` completed successfully: Unity Player build, Core Terrain Harness, Character Movement Math Harness, Terrain Streaming Integration Harness, ShoreLine water noise Harness, and water-stamp CPU parity Harness all passed. This run predates Stage 3.16/3.17 changes, so it does not validate the current HEAD. Run #224 for `07f56bc2bef69233ca4bad3e737cc76f04c31447` was cancelled after the subsequent profiler-name correction; run #225 for the current HEAD `a630964687fc96c3ce5bea5b965b5416d647ed4f` was pending.

- Run #219: https://github.com/popkakill325-collab/KAVS/actions/runs/51971694338
- Run #220: https://github.com/popkakill325-collab/KAVS/actions/runs/51975900232
- Run #221: https://github.com/popkakill325-collab/KAVS/actions/runs/51976000994
- Run #222: https://github.com/popkakill325-collab/KAVS/actions/runs/51976306709
- Run #223: https://github.com/popkakill325-collab/KAVS/actions/runs/51976388774
- Run #224: https://github.com/popkakill325-collab/KAVS/actions/runs/51976869899
- Run #225: https://github.com/popkakill325-collab/KAVS/actions/runs/51977147477

The Unity 6000.7.0f1 Linux x86_64 Player build passed. The core terrain algorithm Harness, character movement math Harness, terrain streaming integration Harness, ShoreLine water noise Harness, and water stamp CPU parity Harness all completed successfully. The job summary records every outcome as `success`.

The Harness build emitted two non-fatal CS0109 warnings in `Harness/Stubs/UnityEngine.cs` (unnecessary `new` on `Renderer.enabled` and `Collider.enabled`). Unity also emitted a non-fatal warning that the KAVS water material could not be found in the Harness context; this did not fail the run.

This confirms compilation/player build and the listed deterministic Harness checks only. It does not replace Unity Editor PlayMode, real CharacterController contact testing, terrain/physics interaction, Burst, or GPU validation.

No Unity Editor PlayMode session, real in-game movement test, Physics Profiler capture, terrain-seam high-speed test, or user acceptance test has been performed by this audit. A passing Player build/Harness will not prove those behaviors.

## 8. Outstanding runtime risks / required tests

1. **High-speed Terrain movement:** test running, slope launch, jump, long fall, chunk boundaries and fast travel together. The motor does not solve streaming latency.
2. **Steep support geometry:** test 55°, 70°, 85°, 88°, 89° and 90° slopes using real Terrain and mesh colliders. Twelve vertical probes are a better sample than the old sphere overlap but have not yet been validated against every steep orientation.
3. **Contact bias:** `GroundStickSpeed = 2 m/s` is currently applied as a movement bias along the support normal, not stored velocity. Verify it does not cause artificial motion on steep slopes or at Terrain seams.
4. **Frame-hitch integration:** `MaxPhysicsDeltaTime = 0.05 s` limits the integration interval after a long frame. It is not a speed cap, but time beyond the cap is not integrated. Compare this with the previous movement response under controlled frame hitches.
5. **Surface friction:** TerrainLayer-specific friction is not resolved. Ordinary ground braking now uses a firmer fallback, but any explicit TerrainCollider Physics Material still overrides it.
6. **Streaming budget validation:** the new incremental refresh and one-tile unload limits have not yet been measured in Unity Profiler. Check `KAVS.Terrain.RefreshWanted`, `KAVS.Grass.Unload`, and `KAVS.Grass.ReleaseTile` under continuous walking, sprinting, and repeated jumps. Terrain without a collider Physics Material uses the fallback kinetic/static coefficients.
7. **Water transition timing:** the water movement provider updates its swimming state while its acceleration is queried during `Move`; verify entering/exiting water and surface impulses do not create a one-frame state transition artifact.
8. **Air tuning:** horizontal/vertical drag, air-sprint acceleration and slope resistance values are mathematical starting points. Tune them by in-game scenarios rather than changing them from intuition alone.
9. **Physics Material behavior:** verify the chosen static/dynamic friction values and combination settings on the actual colliders. Current code reads the support collider's material values directly.
10. **Push interaction:** verify Default-layer dynamic props receive a small impulse and the player remains fully kinematic. Non-Default layers are intentionally excluded.

## 9. Official Unity references

- CharacterController overview: https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/charactercontroller
- CharacterController.Move (the method moves by a supplied displacement and does not apply gravity): https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/charactercontroller/move
- Physics.Raycast (used for support normals): https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/raycast
- PhysicsMaterial API: https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physicsmaterial
- PhysicsMaterial API (static/dynamic friction values): https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physicsmaterial
- How Unity combines friction values from a collider pair: https://docs.unity.com/en-us/engine/6000.7/manual/physics-section/physics-overview/collision-section/collider-surfaces/combine
- OnControllerColliderHit (kinematic character can push Rigidbody props): https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/monobehaviour/oncontrollercolliderhit

## 10. Acceptance gate

Do not merge this branch or treat the work as accepted until:
- latest Unity 6000.7.0f1 Linux Player build passes;
- the new Character Movement Math Harness and existing Harness suites pass;
- Unity Editor PlayMode validation confirms the walk/slide boundary, 85–88° support behavior, uphill movement, jump momentum, sprint air acceleration, fall drag, water transitions and prop pushes;
- the user has tested the branch in KAVS and accepted the feel;
- high-speed traversal has been checked against the existing Terrain streaming work.

The working branch is experimental. `main` is unchanged since the approved checkpoint merge.
