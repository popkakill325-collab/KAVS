# KAVS — full project audit (current development line)

**Status:** in progress  
**Audit branch:** `audit/full-project-current-2026-12`  
**Audit base:** `feature/player-physics` at `4d7e3c4d4ecda76bcb1366f526f6777b1cb39ec9`  
**Started:** 2026-12-26

## Branch selection

The current development line is `feature/player-physics`, which is 14 commits ahead of `main`. Those commits contain the active CharacterController/water-physics integration. The separate `audit/full-project-2026-12` branch remains a preliminary audit of the older `main` baseline; it is not the final audit target.

This branch was created from the exact current feature HEAD. Neither `main` nor `feature/player-physics` is modified by this audit.

## Repository inventory

The complete Git tree at the audit base contains 998 entries (874 blobs), including 63 C# files, 23 shader/HLSL files, 10 Harness files, two Unity scenes, and the Unity package/project configuration. The tree response is complete (`truncated=false`).

## Validation scope

- Unity editor version: 6000.7.0f1.
- URP: 17.7.0.
- The CI workflow builds a Linux x86_64 Player and runs the standalone .NET Harness.
- Harness tests use Unity API stubs. They do not prove PlayMode physics, Burst job behavior, GPU rendering, audio playback, or visual correctness.
- Every change will be isolated in a focused commit and recorded below with its verification scope.

## Audit work plan

1. Repository integrity, LFS, Unity GUIDs, package/project settings, and scene/prefab references.
2. Player locomotion, CharacterController contact state, slopes, jumping, impulses, and water coupling.
3. Water interactor, buoyancy math, wake/splash effects, CPU/GPU parity, and underwater rendering.
4. Terrain generation, chunk streaming, jobs, mesh capacity, memory ownership, and prop generation.
5. Grass generation, native memory lifecycle, culling, wind, trails, and GPU draw behavior.
6. Audio runtime, surface mapping, clip library, mixer routing, and import settings.
7. UI, world preview, settings persistence, runtime bootstrap, recovery, and developer tools.
8. URP assets, shaders, materials, scene configuration, quality/performance settings.
9. Editor tooling, Harness design, CI coverage, documentation accuracy, and repository hygiene.
10. Final verification matrix with confirmed fixes, remaining risks, and checks not available outside Unity Editor.

### AUD-C-003 — Non-finite water kinematics could propagate NaN into player velocity

**Severity:** medium / runtime robustness  
**Evidence:** `KAVSWaterPhysicsMath.CalculateAcceleration` used `playerVelocity` and `waterVelocity` directly. If either vector contained NaN/Infinity, `relativeSpeed` could bypass the drag branch while component multiplication by zero still propagated NaN into the returned acceleration. The invalid-mass fallback was also `1 kg`, unlike the controller impulse API's 60 kg fallback, creating extreme buoyancy for an invalid player mass. Swimming thresholds were not validated.

**Disposition:** fixed on the audit branch. Non-finite vector components are sanitized, non-finite magnitude is neutralized, invalid player mass falls back to 60 kg, and invalid swimming thresholds preserve the previous mode. Added Harness regression cases for each condition. Included in the successful Unity Player build and Harness run #172. PlayMode behavior remains unverified.

### AUD-C-004 — Player prefab uses unnamed Unity layer 8

**Severity:** low / configuration consistency  
**Evidence:** both the `PlayerCapsule` root and its capsule-geometry child are serialized on layer index 8, while `ProjectSettings/TagManager.asset` left that slot unnamed. No other scene or prefab in the project uses layer 8. The player tag is already assigned, and the layer index is clearly reserved for the player.

**Disposition:** named layer 8 `Player` without changing its numeric index or collision matrix. This preserves runtime layer masks while making the project configuration explicit.

### AUD-C-005 — Fall recovery did not synchronize the relocated CharacterController

**Severity:** medium / collision-state correctness  
**Evidence:** initial spawn explicitly calls `Physics.SyncTransforms()` after moving the player and before enabling the CharacterController. The fall-recovery path disabled the controller, changed the player transform, re-enabled it, and immediately resumed movement without synchronizing physics transforms.

**Disposition:** added `Physics.SyncTransforms()` after restoring the controller's enabled state and before resetting movement state. This aligns recovery with the spawn path. Verification is static/code-review only; the recovery scenario still needs an in-Editor PlayMode test.

### AUD-C-006 — Steep-slope collision could mark a rising character as sliding

**Severity:** medium / movement-state correctness  
**Evidence:** `OnControllerColliderHit` could set `_isSliding` for a steep support contact even when vertical velocity was upward. The next `GetSlopeAcceleration` call would enter the previous-slide deceleration path before considering the upward velocity, potentially carrying slide state through a jump or upward impulse.

**Disposition:** the collision callback now retains the ground-contact latch but does not start a slide while vertical velocity is upward. The slide integrator also clears slide state during upward motion. Unity PlayMode verification is still required for jump/impulse-on-steep-slope scenarios.

### AUD-C-007 — Quadratic drag applied full-body area at shallow immersion

**Severity:** medium / water movement feel  
**Evidence:** the water-force helper scaled buoyancy by `submergedFraction`, but used the full `dragArea` for every positive immersion. A 10 cm foot-level immersion therefore applied the same horizontal drag area as a fully submerged character, despite only a small fraction of the body being in water.

**Disposition:** scale effective drag area linearly by submerged fraction. Added a Harness regression asserting 10 cm immersion produces the corresponding fractional drag rather than full-body drag. The simplified linear area model remains an approximation; final tuning still requires in-Editor movement tests.

### AUD-C-008 — ShoreLine wave vector edits were not explicitly marked dirty

**Severity:** low / Editor workflow persistence  
**Evidence:** `WaterInspectorMath.ApplyVectorComponent` and `ApplyDirection` modify material vectors after recording Undo, but unlike the adjacent fade-edit methods they did not call `EditorUtility.SetDirty`. These methods are used by the ShoreLine material inspector for wave direction, steepness, wavelength, and vector components.

**Disposition:** explicitly mark each edited material dirty after writing its vector. This makes persistence behavior consistent with the neighboring inspector operations. Editor GUI save/undo behavior still needs a Unity Editor verification pass.

### AUD-C-009 — F2 free-flight forced a locked cursor in generator-only scenes

**Severity:** low / developer-tool usability  
**Evidence:** when no active `StarterAssetsInputs` existed (notably the menu preview, whose gameplay root is inactive), free flight locked and hid the cursor. On exit it unconditionally restored to Locked/hidden whenever the F1 panel was closed, rather than restoring the cursor state from before F2 was enabled.

**Disposition:** capture the cursor lock/visibility before entering free flight and restore it on exit. If the F1 panel is open at exit, keep the cursor visible for the panel. Runtime verification in the MainMenu scene is still required.

### AUD-C-010 — Infinite submersion depth could be clamped to full immersion

**Severity:** medium / water-state robustness  
**Evidence:** the interactor divided `submergedDepth` by body height and immediately called `Mathf.Clamp01`. A positive infinite depth could therefore become a full submerged fraction even though `UpdateSwimmingState` rejected non-finite depth. The controller could receive full buoyancy/drag from invalid water-surface data.

**Disposition:** centralized submersion-fraction calculation in `KAVSWaterPhysicsMath`; invalid/non-positive depth or invalid body height now yields zero fraction and clears swimming. Added Harness regression cases for NaN/Infinity and partial immersion.

### AUD-C-011 — Fall recovery stored the temporary lift as the next safe anchor

**Severity:** low / recovery consistency  
**Evidence:** recovery teleported to `lastSafePosition + 0.25 m` to avoid immediate CharacterController overlap, then stored that lifted position back into `lastSafePosition`. Repeated recoveries before a grounded update could ratchet the saved anchor upward.

**Disposition:** retain the actual recovery destination/rotation as the safe anchor; the temporary lift is now only a spawn separation offset.

### AUD-C-012 — TerrainNoise.ToParams did not enforce its own inspector constraints

**Severity:** medium / generator robustness  
**Evidence:** several serialized fields declare minimum/range constraints that the parameter conversion did not honor: e.g. `continentSize` (Min 200) was clamped only to 100, `oceanDepth` (Min 10) to 2, `terrainScale` (Min 20) to 10, and `bumpSize` (Min 2) to 1. More critically, `octaves` was passed through unbounded; zero/negative values make `Fbm` normalize by zero and can propagate NaN into terrain heightmaps. Several other range-constrained values were also passed through without sanitization.

**Disposition:** `ToParams` now finite-sanitizes values and enforces the declared minimum/range constraints. Added a Harness regression using NaN, Infinity, and out-of-range values and verifies the resulting world-height sample is finite.

### AUD-C-013 — Zero sand width could create a degenerate smoothstep transition

**Severity:** medium / terrain alphamap correctness  
**Evidence:** `TerrainPalette.sandWidth` had no minimum constraint. `TerrainColor.Blend` uses it to form both edges of a smoothstep; zero width makes the edges equal, and negative width reverses them. `TerrainPalette.ToParams` also passed non-finite palette heights/slopes and colors into the Burst alphamap path without sanitization.

**Disposition:** enforce a 0.1 m minimum sand width, sanitize non-finite palette channels and scalar parameters, and preserve ordered forest/rock/snow thresholds. Added Harness coverage verifying finite, normalized five-layer weights for malformed palette input.

### AUD-C-014 — Terrain vertical bounds bypassed sanitized noise parameters

**Severity:** high / terrain generation robustness  
**Evidence:** `TerrainNoise.ToParams` feeds the height jobs, but `InfiniteTerrain.SetupUnityTerrain` independently read raw `shape.*` values to calculate the shared TerrainData vertical range. A malformed `NaN`/Infinity field could therefore be sanitized for height sampling yet still make `terrainMinHeight` or `terrainHeightRange` invalid. `Setup` also assumed non-null shape and palette objects.

**Disposition:** ensure fallback shape/palette instances exist and derive the TerrainData bounds exclusively from the sanitized `noiseParams` passed to the jobs. This keeps normalization and sampled heights on the same parameter set. Requires Unity terrain-generation verification.

### AUD-C-016 — Water interactor retained stale state when disabled independently

**Severity:** low / component lifecycle correctness  
**Evidence:** `KAVSWaterInteractor` reset `inWater` and `swimming` in `OnEnable`, but had no `OnDisable`. Disabling only this component could leave the movement controller in swimming mode and audio consumers believing the player remained in water.

**Disposition:** clear water/swimming flags, wake/footstep distance accumulators, last-position tracking, and cached surface on disable. Because `FirstPersonController` caches the interface provider and can still invoke it while the component is disabled, `GetMovementAcceleration` also now returns zero unless `isActiveAndEnabled`. This prevents a disabled interactor from reasserting swimming or applying water forces.

**Audit correction:** the first implementation referenced a nonexistent `hasBodyBounds` member. CI caught it; those invalid assignments were removed in `65b81d12`. The current implementation also guards the cached interface call described above. The current code is included in the successful Unity Player build and Harness run #172. Component disable/re-enable behavior still needs an in-Editor PlayMode test.

### AUD-C-017 — Resolution and window mode were not persisted

**Severity:** medium / settings correctness  
**Evidence:** the graphics page used transient `Choice` controls for resolution and fullscreen mode. Unlike the other settings, neither wrote to PlayerPrefs, so reopening the menu or restarting the game reverted to the runtime/default display state. Resolution choices also preserved the platform's unsorted enumeration order.

**Disposition:** persist width/height and window mode, restore them when the settings page is built, and sort available resolutions deterministically. If a previously saved resolution is unavailable, fall back to the current supported resolution.

### AUD-C-018 — Menu world search repeatedly converted the palette and read unsanitized sea level

**Severity:** medium / preview determinism and search cost  
**Evidence:** `EvaluateSample` read raw `terrain.palette.waterLevel` for coast tests, then called `TerrainPalette.ToParams()` for each candidate sample. The fallback search also read the raw water level. This bypassed the newly added palette sanitization and repeated color-space conversion thousands of times during menu world selection.

**Disposition:** compute one sanitized `PaletteParams` per search pass, pass it into `EvaluateSample`, and use its sanitized water level for coast/fallback calculations. This removes repeated palette conversion from the inner sample loop and keeps preview scoring aligned with runtime generation.

### AUD-C-019 — Menu preview dereferenced a nullable terrain-noise configuration before terrain setup

**Severity:** medium / menu startup robustness  
**Evidence:** the menu preview disables `InfiniteTerrain` in `Awake` and runs its seed search before the terrain's normal `Setup` path. Although `InfiniteTerrain.Setup` now creates a fallback `TerrainNoise` when its serialized reference is null, `KavsMenuWorldPreview.ChooseRandomWorld` and its fallback search directly called `terrain.shape.ToParams`. A missing/null inspector reference could therefore abort the menu coroutine before the runtime terrain fallback was reached.

**Disposition:** resolve one non-null `TerrainNoise` instance at the start of the preview search and pass it to the fallback search. Both candidate evaluation and fallback now use the same shape instance for that search. Static review only; the MainMenu scene still needs a Unity runtime check with a null shape reference.

### AUD-C-020 — Procedural props mesh bounds were too small for generated tree crowns

**Severity:** medium / renderer culling correctness  
**Evidence:** `FinishProps` assigned a fixed 5 m horizontal padding around each chunk mesh. The actual generated geometry can extend farther: an oak crown's second blob can reach about 5.93 m from its trunk at maximum scale, and an acacia canopy can reach about 6.9 m. A tree placed near a chunk boundary could therefore lie outside the renderer's local bounds and be culled prematurely by frustum/occlusion culling.

**Disposition:** increase horizontal mesh-bounds padding to 8 m. This covers the measured worst-case tree canopy and boulder-cluster extents without changing generated geometry or density. Requires visual verification at chunk edges in Unity.

### AUD-C-021 — Missing visual water FX suppressed water audio

**Severity:** medium / audio-system isolation  
**Evidence:** after detecting water contact, `KAVSWaterInteractor.LateUpdate` returned immediately when `KAVSWaterFx.Instance` was null. All subsequent wading footsteps, water footsteps, and splash audio were dispatched below that return, so disabling or failing to initialize the visual-effects singleton also muted the audio system.

**Disposition:** remove the early return and guard each visual wake/ripple/splash/footprint call independently. Audio dispatch remains active even when the visual-effects component is unavailable. Static review only; verify in Unity by disabling the visual FX owner while testing water footsteps and splashes.

### AUD-C-022 — Disabled water-FX singleton could re-register itself

**Severity:** medium / component lifecycle correctness  
**Evidence:** `KAVSWaterFx.OnDisable` unregisters the source, but the static `Instance` getter returned the disabled component as long as its Unity object still existed. A later interactor call reached `Add`, which registered the disabled component again through `WaterEffects.Register`. The source could therefore continue participating in rendering/CPU surface queries after being disabled.

**Disposition:** the singleton getter now returns null while the stored component is not active and enabled, and returns null once application quitting begins. `Add` and droplet emission also reject calls while disabled, and `OnDisable` clears active particles. This prevents a cached reference from re-registering the disabled source or leaving droplets visible. Static review only; verify disable/re-enable behavior in Unity.

### AUD-C-023 — Calm-water graphics preset could overwrite a later custom material assignment

**Severity:** low / material ownership  
**Evidence:** `KAVSCalmWaterBody.OnEnable` cached `stillMaterial == null` in `usesGraphicsPreset`. If a custom material was assigned later while the component remained enabled, `OnValidate` applied it to the renderer but the cached flag stayed true; the next graphics-preset change replaced the user's material with a preset material.

**Disposition:** remove the stale cached flag and check the current `stillMaterial` reference when applying a preset. A non-null custom material is now always respected; clearing it restores preset-driven selection. Static review only; verify in the Inspector and by changing the graphics preset in Play Mode.

### AUD-C-024 — Underwater camera reconfiguration restored only the depth-texture request

**Severity:** medium / camera lifecycle correctness  
**Evidence:** when `KAVSUnderwaterController.Configure` switched to a different camera, it restored the old camera's `depthTextureMode` but left its underwater `clearFlags` and `backgroundColor` in place. If a camera switch occurred while submerged, the previous camera could remain tinted/cleared after the controller moved to the new camera. The global underwater fog and overlay state also needed a clean handoff.

**Disposition:** restore the full dry environment on the old camera before transferring ownership, restore its depth-texture mode, reset blend/submersion and disable the old underwater visuals, then capture/reparent against the new camera. Static review only; verify camera switching while submerged in Unity.

### AUD-C-025 — StartWorld callback exceptions could strand the menu on its loading overlay

**Severity:** medium / startup failure recovery  
**Evidence:** `KavsMenu.Load` set `busy = true` and showed the loading overlay, then invoked the `StartWorld` event inside a scheduled callback without exception handling. If a bootstrap/scene-transition subscriber threw, the callback aborted before hiding the menu or clearing `busy`, leaving the user stuck on the loading screen with no retry path.

**Disposition:** catch subscriber exceptions, log them against the menu component, restore overlay visibility, and clear the busy state. Successful dispatch still hides the menu as before. Static review only; verify a deliberately failing StartWorld subscriber in Unity Play Mode.

### AUD-C-026 — Surface-effects buffer used the first enabled water surface as its height reference

**Severity:** medium / multi-water rendering correctness  
**Evidence:** `ShoreLineFeature.BufferCenter` used `WaterSurface.Active[0]` to choose the water plane for the camera's view-ray intersection. The active list is populated by component enable order, not by camera proximity. With the ocean and one or more elevated calm-water bodies, the first surface could be at a different height from the water nearest the camera; orthographic cameras could then shift the effects buffer away from the visible water.

**Disposition:** select the active water surface whose height is nearest to the camera instead of relying on list order. The view-ray buffer center is now deterministic with respect to the camera and current water levels. Static review only; verify shoreline wakes/ripples in the ocean and an elevated pond with an orthographic camera.

### AUD-C-027 — Terrain Tools preview dereferenced nullable generator settings

**Severity:** low / Editor tooling robustness  
**Evidence:** runtime terrain setup and the menu preview now tolerate missing serialized `TerrainNoise`/`TerrainPalette` references, but `TerrainToolsWindow.BuildPreview` still called `gen.shape.ToParams` and `gen.palette.ToParams` directly. Opening the editor preview for a generator with either reference unset caused an Inspector/EditorWindow exception instead of showing the fallback world.

**Disposition:** resolve local fallback noise and palette objects before building the preview. The editor tool now uses the same sanitization path as runtime generation without mutating the generator asset. Static review only; verify the Terrain Tools window with null settings in Unity Editor.

### AUD-C-028 — Slope-slide deceleration continued after the character left the ground

**Severity:** medium / locomotion physics  
**Evidence:** `GetSlopeAcceleration` applied the previous slide's tangent deceleration whenever `_isSliding` remained true, even when the current frame had no ground contact. Walking off a steep ledge therefore applied an artificial horizontal braking force in mid-air until the residual slide speed reached zero.

**Disposition:** gate the slide integrator on `_hasCurrentGroundContact`. When ground contact is lost, clear the slide state and preserve airborne horizontal momentum. Hysteresis deceleration remains active while the character is still supported by a lower-angle slope/ground. Static review only; verify walking and sliding off slope edges in Unity Play Mode.

### AUD-C-029 — Grass tile bounds did not fully include maximum wind-bent blade extent

**Severity:** low / vegetation culling  
**Evidence:** each grass tile used a horizontal bounds margin of 0.5 m per side (`tileSize + 1`). The shader clamps combined wind/trail bend length to 1.2 and can displace the tip by roughly 0.56 m at the maximum serialized blade height, before accounting for blade width. Edge blades could therefore extend slightly outside the renderer bounds and be culled at grazing frustum edges.

**Disposition:** increase total horizontal padding to 1.5 m (0.75 m per side). The vertical bounds already include a 1.5 m height allowance and remain unchanged. Static review only; verify tile-edge vegetation at grazing camera angles in Unity.

### AUD-C-030 — Grass cleanup could leak native allocations after a failed job

**Severity:** medium / native-memory lifecycle  
**Evidence:** `KavsGrass.Clear` called `JobHandle.Complete()` and then disposed the two output NativeLists without exception isolation. If a scheduled grass job failed during completion, cleanup aborted before disposing its output buffers, clearing the dictionaries, disposing tiles, or destroying runtime meshes/materials in `OnDisable`.

**Disposition:** isolate job completion and each output-list disposal, log failed jobs, and continue releasing the remaining pending jobs and tiles. This keeps cleanup progressing even when one Burst job reports an exception. Static review only; exercise a forced job failure and component disable in Unity Editor to confirm native allocations are released.

### AUD-C-031 — Grass flower output NativeList was under-allocated for every tile

**Severity:** low / job allocation performance  
**Evidence:** each grass job reserved only 64 `GrassInstance` slots for flowers, while the same job could emit up to `area * 1.2 * flowerAmount` candidates (about 184 at the current 16 m tile and default amount). NativeList therefore had to grow/reallocate its persistent backing storage from inside the scheduled job for typical tiles.

**Disposition:** calculate the flower candidate count before scheduling and allocate the output NativeList to that capacity. This removes avoidable per-tile reallocation from the Burst job without changing flower density or placement. Static review only; profile grass tile generation in Unity to quantify the allocation reduction.

### AUD-C-032 — Ground footsteps accumulated an unbounded stride backlog after long frame hitches

**Severity:** low / audio timing  
**Evidence:** the ground-footstep loop capped playback at two events per frame but retained all remaining whole-step distance. After a sufficiently long frame hitch (for example, 1 second at sprint speed), subsequent frames emitted delayed footsteps at the same position until the backlog was consumed. The water stride scheduler already discards excess whole steps while preserving fractional stride phase.

**Disposition:** after the two-event cap, discard any remaining whole steps with modulo while preserving the fractional distance remainder. This prevents delayed audio bursts without changing normal cadence. Static review only; verify with a simulated long frame hitch in Unity.

### AUD-C-033 — AO/height-only Terrain mask maps erased scalar metallic and smoothness

**Severity:** medium / terrain material correctness  
**Evidence:** `CreateTerrainMaskMap` creates a packed mask whenever any of metallic-smoothness, occlusion, or height textures exists. But `TerrainMaskPack.shader` multiplied metallic and smoothness by `_HasMetallicSmoothness`; when a layer had only AO/height textures, the generated mask wrote metallic=0 and smoothness=0, overriding the scalar `_Metallic`/`_Smoothness` values assigned to the TerrainLayer.

**Disposition:** when no metallic-smoothness texture exists, pack the material's scalar metallic and smoothness values. When the texture exists, continue multiplying its R/A channels by the corresponding scalar. This preserves the source material's intended values for partially mapped layers. Static review only; verify with a TerrainLayer that has AO but no metallic-smoothness texture in Unity.

### AUD-C-034 — Player movement integrated a full hitch delta despite water-drag safety limits

**Severity:** high / character physics stability  
**Evidence:** `FirstPersonController.Move` used an unbounded `Time.deltaTime` for gravity, water acceleration, swim propulsion, friction, and final `CharacterController.Move` displacement. Water drag's anti-reversal limit was based on that same delta, so it prevented drag overshoot but did not bound the overall movement integration. A long frame (up to Unity's configured maximum delta) could apply a large gravity/propulsion step and move the capsule a large distance in one call.

**Disposition:** cap the movement integration delta to 50 ms and use that same capped value for acceleration integration, slope-slide deceleration limits, and the single `CharacterController.Move` displacement. Coyote/fall/jump timers continue using real elapsed `Time.deltaTime`, so their timing does not slow down after a hitch. Static review only; verify jump height, swimming drag, slope response, and frame-hitch recovery in Unity Play Mode.

### AUD-C-035 — Disabled terrain colliders could leave the player spawn coroutine waiting forever

**Severity:** high / gameplay startup  
**Evidence:** `KavsGameWorldBootstrap` waits until `InfiniteTerrain.IsColliderReadyAt` returns true before re-enabling the CharacterController. That method deliberately returns false when `InfiniteTerrain.colliders` is disabled. A gameplay scene accidentally configured with colliders off therefore remained in the spawn wait indefinitely, even though the terrain height jobs could finish.

**Disposition:** enforce TerrainCollider generation in the gameplay bootstrap before enabling/rebuilding terrain. The setting remains available for non-gameplay preview scenes, but the playable world now restores the collision invariant required by CharacterController movement. Static review only; verify startup with `colliders` deliberately disabled in the GameWorld scene.

### AUD-C-036 — Grass cut/regrowth and trail timestamps used a different clock from the URP shader

**Severity:** high / vegetation gameplay feedback  
**Evidence:** `KavsGrass.Cut` and `UpdateTrail` stamped events with `Time.timeSinceLevelLoad`, while `KAVSGrass.shader` ages cuts and trail points using `_Time.y`. Unity 6 URP documents shader `_Time` as matching `Time.time` (application time), not `Time.timeSinceLevelLoad`. After the MainMenu-to-GameWorld scene load, the shader clock therefore included the time spent in the menu while the CPU timestamps reset to zero: fresh cuts could appear already regrown and fresh trails could appear expired.

**Disposition:** use `Time.time` for both CPU cut timestamps and trail timestamps, matching URP's `_Time.y`. Update the job data comment to document the correct clock. Source: Unity 6 shader variable reference — https://docs.unity.com/en-us/engine/6000.0/manual/materials-and-shaders/shaders/reference/sl-unity-shader-variables. Static review only; verify cut persistence/regrowth and player trails after loading gameplay from the menu.

### AUD-C-037 — Display resolution choices discarded refresh-rate variants

**Severity:** medium / PC display settings  
**Evidence:** the menu collapsed `Screen.resolutions` to unique width/height pairs and called the three-argument `Screen.SetResolution`. This discarded the refresh-rate variants exposed by Unity and did not let players explicitly select or persist the monitor's refresh rate. On high-refresh PC displays, the selected mode could therefore fall back to the platform's default refresh rate.

**Disposition:** retain valid width/height/refresh-rate modes, show the refresh rate in the option label, persist the `RefreshRate` numerator/denominator, and use Unity's refresh-aware `Screen.SetResolution` overload. Add exclusive fullscreen alongside borderless/windowed so players can actually request a specific refresh rate; borderless/windowed remain available. When loading preferences from older builds, fall back to the saved width/height before falling back to the current mode. If the saved refresh rate is no longer available, retain the saved resolution and choose its highest available refresh rate. The Unity Player build passed in run #172; actual Windows monitor-mode behavior still requires a PC runtime check.

### AUD-C-038 — Both PC cameras rendered without anti-aliasing

**Severity:** medium / image quality  
**Evidence:** both MainMenu and GameWorld cameras had post-processing enabled but `m_Antialiasing: 0`. The PC URP renderer is Deferred, so MSAA is not the applicable path; the renderer already has the post-process data needed for SMAA. The animated grass and prop shaders do not provide motion-vector passes, making temporal AA more likely to produce ghosting around moving foliage.

**Disposition:** enable High-quality SMAA (`m_Antialiasing: 2`, quality already set to High) on both PC cameras. This improves geometric edge coverage without relying on temporal history or changing render scale/texture quality. Static review only; compare edge stability and GPU frame time in Unity at the target QHD resolution.

### AUD-C-039 — Runtime-created Terrain material depended on shader-feature variants that could be stripped

**Severity:** high / player-build rendering robustness  
**Evidence:** `InfiniteTerrain.SetupUnityTerrain` constructs the custom Terrain material at runtime with `new Material(terrainLitShader)`. The shader's normal-map, mask-map, height-blend, and per-pixel-normal keywords were declared with `shader_feature_local`. No material asset or ShaderVariantCollection references those runtime keyword combinations, so a player build could strip variants that the Terrain system enables dynamically. The same issue applied to the custom basemap-generation shader.

**Disposition:** change Terrain runtime feature keywords to `multi_compile_local` (fragment variants where appropriate) so the required combinations remain available in player builds. Keep the editor-only visualization keyword as a shader feature. This modestly increases build-time variant count but avoids missing Terrain normal/mask/basemap variants at runtime. CI Player Build will validate shader compilation; actual Windows rendering still requires a runtime check.

### AUD-C-040 — Saved PC settings were displayed but not restored on a fresh launch

**Severity:** high / persistent settings correctness  
**Evidence:** `KavsMenu.BuildSettings` read PlayerPrefs to select the displayed resolution, fullscreen mode, graphics preset, VSync and master-volume options. The apply callbacks only ran after the user changed a control. No startup path called `KavsGraphicsSettings.Apply(CurrentPreset)`, restored the saved display mode/resolution, or applied saved VSync/master volume. The menu could therefore show a saved option while the running game still used startup defaults. The graphics preset's directional-light filtering also needed to be reapplied after each scene loaded.

**Disposition:** restore saved resolution/refresh/fullscreen mode and global VSync/master volume when the menu is enabled. Register the graphics preset application for every loaded scene so the active URP asset and that scene's directional lights receive the saved preset. Hardened the fallback so a monitor that no longer exposes the saved refresh rate keeps the saved resolution and selects its highest available refresh rate. The Unity Player build passed in run #172; persistence across a full process restart and actual Windows monitor-mode behavior still require a PC runtime check.

### AUD-C-041 — ShoreLine effects buffer could follow an elevated pond outside the camera's footprint

**Severity:** medium / multi-water rendering correctness  
**Evidence:** AUD-C-026 replaced enable-order selection with the globally closest water height, but `ShoreLineFeature.BufferCenter` still compared every active surface without checking its XZ footprint. If an elevated finite pond was vertically closer to the camera than the ocean while located elsewhere, its height was used to intersect the camera view ray. The ocean's shoreline-effects buffer could then be centered at the wrong water plane.

**Disposition:** resolve the surface at the camera's actual world position through `WaterSurface.Find`. That method checks finite-surface XZ bounds and falls back to the nearest ocean surface, so buffer centering now uses the water that covers the camera. Static review only; verify shoreline wakes/ripples while the camera is over the ocean with a separate elevated pond elsewhere, and while the camera is inside that pond.

### AUD-C-042 — Current architecture documentation contradicted the five-layer Terrain runtime

**Severity:** low / documentation accuracy  
**Evidence:** `Documentation/ASSET_AND_SYSTEM_BOUNDARIES.md` still described an eight-layer runtime palette (separate bright/dark grass, dry/lowland soil, and coastal/underwater sand), while `TerrainColor.LayerCount`, `TerrainPalette`, the runtime TerrainLayer setup, `README.md`, and `TERRAIN_MATERIALS.md` all define five layers: GRAS, SOIL, LIMESTONE, SAND, SNOW. The project structure document also claimed historical `.ptex` files existed at repository root, but all six maintained graphs are under `Tools/MaterialMaker/KAVS_Terrain_PBR/`. The project overview still identified `main` and 24 December as its current snapshot.

**Disposition:** align the asset-boundary document with the five-layer runtime, remove the nonexistent root-level graph entry, and update the overview to the current `feature/player-physics` development line and 26 December snapshot. Historical dated audit reports remain unchanged.

### AUD-C-043 — Water stride scheduler had no regression coverage

**Severity:** low / test coverage  
**Evidence:** `KAVSWaterStrideMath` is compiled into the water runtime and controls walking/running footstep spacing, per-frame contact positions, hitch event caps, and fractional stride phase. The existing water Harness covered buoyancy/drag and stamp CPU/GPU parity, but did not call the stride scheduler.

**Disposition:** add deterministic Harness checks for walking/sprint spacing, linear interpolation, step-crossing position, hitch event cap with preserved fractional remainder, and invalid spacing recovery. These tests run in the existing water-stamp Harness target; they do not simulate actual CharacterController or audio playback.

### AUD-C-044 — Public water tuning API accepted non-finite wave and scroll values

**Severity:** medium / water simulation and renderer robustness  
**Evidence:** `WaterTuning.SetWaves` and `SetScrollSpeeds` wrote caller-provided floats/vectors directly into the shared material, then refreshed every matching `WaterSurface`. NaN/Infinity in a wave direction, wavelength, speed, phase, or scroll speed could poison CPU wave sampling, renderer bounds, and the matching shader properties. `SetWaves` also wrote material vectors during the loop, so an invalid later wave could leave a partially updated material.

**Disposition:** validate all new wave packets and existing phase/material values before any write. Require finite values and positive wavelengths for newly supplied waves; allow finite zero-direction packets as disabled waves. Validate all four scroll speeds and existing phase values before updating. Invalid state now throws before mutating the material. Exception parameter names distinguish wave speed, anchor XZ, and each individual scroll speed. Static review and Player build only; no dedicated WaterTuning Harness target exists.

### AUD-C-045 — Rigidbody buoyancy exposed stale submersion after buoyancy was disabled

**Severity:** low / runtime state consistency  
**Evidence:** `KAVSBuoyancyBody.Submersion` is a public read-only state used to report the average immersed fraction. `FixedUpdate` returned immediately when the Rigidbody became kinematic, gravity was disabled, or probe data was unavailable, without clearing the previous submersion value. Consumers could continue to read a non-zero immersion value after buoyancy had stopped.

**Disposition:** clear `submersion` on all early exits that disable buoyancy processing and in `OnDisable`, so a disabled component cannot expose stale immersion. Water lookup already clears it when no active surface covers the body. Static review and Player build only; verify a kinematic/gravity toggle in Unity Play Mode if this component is used by gameplay.

## Initial findings

### AUD-C-001 — Validation workflow lacks pull-request coverage and audit-branch trigger

**Severity:** process / validation coverage  
**Evidence:** the current feature-branch workflow triggers on pushes to `main`, `feature/reactive-water-surface-parity`, and `feature/player-physics`, plus manual dispatch. It has no `pull_request` trigger and does not include this audit branch.

**Disposition:** resolved on this audit branch in commit `c72a8a6b7208b56d635dfd3a0e47df910874d469`. Added `audit/full-project-current-2026-12` to push triggers and added `pull_request` validation targeting `main`. The current audit branch's Unity Player build and all Harness steps passed in Actions run #172.

### AUD-C-002 — Orphan Unity folder metadata under water footsteps

**Severity:** low / repository hygiene  
**Evidence:** `Assets/Game/Audio/Player/Footsteps/Water/Walk/Footsteps_Water_Walk.meta` is tracked, but the corresponding folder is absent from the tree. Its GUID must be checked for references before deletion.

**Disposition:** resolved on this audit branch in commit `08a077c8c4262c4bfed60cfcb13779be375e7a5d`. The GUID was not referenced in the current branch's changed files and the repository search on the base branch found no references; the orphan metadata was removed.

## Repository integrity checks

- Git tree: 874 blobs (complete recursive tree response): 63 C# files, 23 shader/HLSL/compute files, 2 scenes, 2 prefabs, 30 materials, 30 texture files and 166 audio files.
- Unity metadata: 428 tracked `.meta` files; no orphan metadata was found.
- Every non-`.meta`, non-`.gitkeep` asset under `Assets/` has a matching `.meta`.
- `.gitattributes` declares Git LFS for textures, audio, models and Unity packages; the validation workflow checks out with `lfs: true`.
- The audio library contains 166 unique AudioClip GUID references for 166 tracked audio files; no clip GUID is duplicated in the library. Snow arrays are intentionally empty and resolve to Rock recordings, as designed.
- The ShoreLine archive is intentionally an LFS pointer (1,753,233-byte payload) and remains required only as a recovery source when the integrated `Assets/HardArtcore/ShoreLine/Runtime` folder is absent.

## Open validation items

These are not treated as CI failures; they require the Unity Editor, a Windows PC build, actual playback, or a GPU profiler:

- Player PlayMode: jump height/coyote timing, 55° slope start/52° stop hysteresis, impulse behavior, frame-hitch recovery, and shallow/deep-water transition.
- Terrain runtime: spawn readiness with colliders deliberately disabled, chunk streaming while moving, and scene reload with saved world settings.
- Water visuals: finite-pond lookup, ShoreLine buffer selection over multiple water bodies, caustics under the player, and CPU/GPU wave parity in a rendered scene.
- Grass: the current shader has ForwardLit, DepthOnly and DepthNormals passes but no ShadowCaster pass; grass receives shadows but does not cast them. This is a visual/performance trade-off to assess on the target PC before adding a shadow pass.
- Audio: the library has populated Grass/Mud/Rock/Sand/Water sets and intentionally empty Snow arrays with Rock fallback; actual clip playback, mixer routing, and first-play loading behavior still need an Editor/Player listening test.
- Display: verify saved refresh rate, borderless/windowed/exclusive fullscreen behavior and recovery from an unsupported monitor mode on Windows.
- Visual/GPU: compare SMAA, Terrain shader variants, water effects and grass frame time in the actual target resolution. CI confirms compilation, not rendered image quality or performance.

## Commit log

The entries below identify the focused commits made on this audit branch. Unity Player build and all Harness steps passed in Actions runs #172–#177. Run #176 includes WaterTuning validation; run #177 includes the buoyancy-state correction. The latest completed Player build and all Harness steps passed in run #177 at `43f55f18`; this includes the buoyancy-state correction. The current head refines WaterTuning validation diagnostics and is awaiting CI. Rigidbody buoyancy now also clears its public submersion value when the component itself is disabled. Static review and CI do not replace Unity PlayMode, Windows display, GPU, or audio verification.

- `e50e0f78` — establish the audit baseline from current `feature/player-physics` HEAD.
- `c72a8a6b` — add audit-branch push trigger and pull-request validation.
- `08a077c8` — remove unreferenced orphan Water/Walk folder metadata.
- `5dd909fb` — record initial audit baseline findings.
- `7eb61ccb` — sanitize non-finite water kinematics and invalid-mass fallback; add Harness regression cases.
- `37a3adcf` — name reserved layer 8 `Player`, preserving its numeric index.
- `2e0adcea` — synchronize physics transforms after fall recovery.
- `36bcf6b9` — prevent upward jumps/impulses from entering or retaining steep-slope slide state.
- `6db386ff` — scale quadratic water drag area with submerged fraction and add a regression test.
- `d0b1094a` — mark ShoreLine material vector edits dirty after Undo-backed changes.
- `e3a5a411` — restore cursor state after F2 free-flight inspection.
- `736635ec` — reject invalid submersion depth/body height before deriving buoyancy and drag fractions.
- `bf4ebbb9` — preserve the true recovery anchor instead of storing the temporary vertical lift.
- `e5891de7` — sanitize TerrainNoise values and enforce declared inspector ranges.
- `3662e025` — sanitize palette values and prevent degenerate sand-width transitions.
- `6181a3b8` — derive TerrainData vertical bounds from sanitized noise parameters.
- `89c7aafa` — clear stale water/swimming state when the interactor is disabled.
- `ed40e0d5` — persist display resolution and window mode across menu sessions.
- `e7c3f7e8` — reuse sanitized palette parameters during menu world search.
- `65b81d12` — remove an invalid water-interactor lifecycle field reference caught by CI.
- `30ff7d83` — prevent cached water-interface calls from applying forces while the interactor is disabled.
- `cf581faf` — guard menu preview against a missing terrain-noise configuration.
- `edc8ca36` — expand procedural props renderer bounds.
- `75446ae0` — decouple water audio from visual FX availability.
- `35ca705b` — prevent the singleton getter from returning a disabled water-FX source.
- `84ff3874` — stop particles and reject disabled water-FX calls.
- `4e6e65c3` — preserve custom calm-water material ownership.
- `2d709a50` — restore underwater camera state before camera handoff.
- `e51e15de` — recover the menu after StartWorld callback failure.
- `b465e12c` — prevent water-FX singleton access during application quit.
- `4f25fc47` — center ShoreLine effects on the nearest water level.
- `76c087aa` — guard Terrain Tools preview against null settings.
- `403c024c` — stop slope-slide friction after ground contact is lost.
- `13420d6a` — include wind-bent grass in tile culling bounds.
- `aab602b9` — make grass job cleanup resilient to failures.
- `cee7f1a7` — preallocate grass flower job output.
- `b8f19c4b` — discard excess ground-footstep backlog after hitches.
- `68eeffb4` — preserve scalar Terrain mask metallic and smoothness.
- `c15cb188` — cap player physics integration after frame hitches.
- `ce451728` — use bounded delta for slope-slide deceleration.
- `3d6de14d` — require Terrain colliders for gameplay spawn.
- `d4d0d6e3` — align grass CPU timestamps with URP shader time.
- `7adc6722` — expose and persist display refresh rates.
- `9b9fbb59` — preserve saved resolution when a refresh mode is unavailable.
- `6ceb3be3` — enable high-quality SMAA on PC cameras.
- `62c58dfd` — preserve runtime Terrain shader variants in builds.
- `4b3fa880` — add exclusive fullscreen mode for monitor refresh-rate control.
- `fa505fa1` — restore saved display, graphics, VSync and master-volume settings on startup.
- `d6929171` — fall back to the highest supported refresh rate for a saved resolution.
- `3ba765e6` — resolve the ShoreLine effects-buffer water level from the surface covering the camera.
- `6ddadde3` — reconcile five-layer Terrain documentation, development-branch metadata and repository structure.
- `e3c5c705` — add deterministic water stride scheduler regression tests and remove a stale root-level graph entry.
- `8932b0f8` — reject non-finite WaterTuning API values before material mutation.
- `43f55f18` — clear stale buoyancy state when Rigidbody buoyancy is inactive.
- `a273cdf6` — record successful water-stride Harness validation.
- `e81498c6` — record WaterTuning and buoyancy validation status.
- `386e40d7` — document completed CI validation, open PlayMode/GPU/audio checks, and grass shadow-casting limitation.
- `01c043d1` — refine WaterTuning validation diagnostics.
- This commit removes an unused opposite-direction water-noise sample from the Harness correlation test.
