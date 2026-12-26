# Performance Regression Review — 2026-12-26

## Scope and comparison points

- Review branch: `audit/full-project-current-2026-12`
- Review HEAD: `63b41e79e4e78b92c71c83292111922a5aa625ac`
- Exact pre-audit base: `feature/player-physics` at `4d7e3c4d4ecda76bcb1366f526f6777b1cb39ec9`
- Difference: 62 commits ahead, 37 changed files.
- `main` is older than the pre-audit base and is not the correct A/B baseline for attributing this audit's changes.
- The remote repository currently exposes four branches: `main`, `feature/player-physics`, `audit/full-project-2026-12`, and `audit/full-project-current-2026-12`. No separate Claude tree-system branch is present in this remote branch list.

This is a static comparative review. It does not claim a Unity Profiler capture, a local PlayMode run, or an A/B runtime performance result.

## Findings relevant to the reported hitches

### 1. Terrain chunk scheduler was not materially changed by this audit

The current `InfiniteTerrain` implementation still uses the existing scheduling/pump structure for terrain jobs, props jobs, alphamap upload, heightmap synchronization, LOD refresh, neighbor refresh, and grass work. The audit did not rewrite the chunk queue, job quotas, per-frame application limits, or main-thread work-budget mechanism.

The `InfiniteTerrain.cs` changes relative to the exact base are:
- Sanitize missing `TerrainNoise` / `TerrainPalette` references during setup.
- Derive Terrain vertical bounds from the sanitized `NoiseParams` instead of raw inspector values.
- Expand procedural props mesh horizontal bounds from 5 m to 8 m.

Therefore, the static diff does not support a claim that the audit rewrote or inherently made the Terrain streaming scheduler more expensive. Runtime hitches still need attribution from Profiler data.

### 2. Props bounds expansion is a plausible visibility-cost regression

Commit `edc8ca36ac` changes each combined props mesh bounds from a 5 m horizontal margin to 8 m. This was intended to prevent large tree crowns and boulder clusters from being culled at chunk edges.

Trade-off: larger bounds can keep a chunk renderer considered visible when more of its actual geometry is outside the camera frustum, and can affect shadow-caster culling as well. This can increase rendered props work without increasing object count or necessarily producing an obvious draw-call increase.

Status: plausible GPU/render-culling cost; not proven to cause the reported streaming hitches. Must be profiled against the 5 m baseline before retaining.

### 3. High-quality SMAA adds a per-frame rendering pass

Both MainMenu and GameWorld cameras changed from no post-process antialiasing to High-quality SMAA.

Trade-off: this improves edge quality but adds a full-screen post-processing cost. It is a steady rendering cost rather than an obvious explanation for repeated CPU-side chunk streaming stalls.

Status: runtime GPU cost not measured. It should be included in the A/B isolation, not assumed free.

### 4. Terrain shader keyword changes increase variant count

The runtime-created Terrain shader and basemap shader changed selected local keywords from `shader_feature_local` to `multi_compile_local` to prevent required runtime combinations being stripped from player builds.

Trade-off: more shader variants are retained/compiled. This is principally a build size, memory, and possible first-use shader compilation consideration; it is not evidence of recurring per-chunk CPU work. No shader warmup or runtime compilation profile was captured.

Status: retain only after verifying actual player-build rendering and first-use behavior. Do not attribute recurring hitches to this change without a capture.

### 5. Grass changes are mostly allocation/lifecycle corrections

Relative to the exact base:
- Grass job cleanup now isolates completion/disposal failures.
- Flower output NativeList capacity is sized to the job's maximum candidate count instead of 64; this removes avoidable growth/reallocation in the job.
- Grass tile horizontal bounds increase from `tileSize + 1` to `tileSize + 1.5`.
- CPU cut/trail timestamps now use `Time.time` to match URP shader `_Time.y`.

The preallocation is intended to reduce job allocation overhead. The slightly larger tile bounds can increase culling conservatism, but the change is small. No evidence currently shows these changes causing the reported hitch pattern.

### 6. Forced TerrainCollider enable is a no-op in the current serialized GameWorld scene

The bootstrap now forces `terrain.colliders = true` if disabled, because player spawning waits for a TerrainCollider. However, the current GameWorld scene already serializes `colliders: 1` at the pre-audit base. This guard therefore does not change the default scene's collider setting during an ordinary run.

The audit also adds `Physics.SyncTransforms()` during fall recovery; that is an exceptional recovery path, not a per-frame streaming operation.

### 7. Player physics delta cap changes hitch response, not the source of the hitch

The audit added `MaxPhysicsDeltaTime = 0.05f` and uses the capped value for acceleration integration and the single `CharacterController.Move` displacement.

This bounds movement after a long frame but discards the portion of elapsed frame time above 50 ms for locomotion integration. It can change displacement and momentum recovery during a hitch. It does not reduce the CPU/GPU work that caused the hitch.

Status: needs PlayMode verification; do not describe it as a performance fix. Compare movement with the exact base under controlled frame hitches.

### 8. Airborne sprint is still present in the exact base and remains unresolved

The sprint target-speed selection remains based on `_input.sprint` without a grounded-state condition in both the pre-audit base and current HEAD. This audit did not introduce that behavior, but it also did not fix it.

Status: pre-existing locomotion defect, still open. Air-control magnitude should be reviewed separately from the streaming regression.

## Configuration clarification

The GameWorld scene serializes `viewRadius: 22`, but `KavsGameWorldBootstrap.ApplyGraphicsSettings` overwrites it before rebuilding Terrain using the saved `kavs.viewDistance` preference. With the default preference index 1, the runtime value is 4 chunks; the available preset values are 2, 4, 6, 8, and 10. This behavior is present at the pre-audit base.

A previous preliminary note saying the scene's 22-chunk value was effectively clamped to 10 was inaccurate. The runtime bootstrap override is the relevant behavior.

The PC URP asset's serialized defaults at both base and HEAD are identical: render scale 1.0, shadow distance 120 m, 4 cascades, and 2048 main-light shadow map. These match the High graphics preset. The Ultra preset would request render scale 1.10, shadow distance 150 m, and 4096 shadow map, so the selected PlayerPrefs preset matters when testing.

## Validation state

- GitHub Actions run #180 passed for HEAD `63b41e79e4e78b92c71c83292111922a5aa625ac`.
- That run validates the configured Unity Player build and Harness steps; it does not establish a stable frame time, prove absence of streaming hitches, or validate the character in PlayMode.
- No Unity Profiler capture or A/B runtime result is available in this review.

## Required next steps before accepting the branch

1. Capture the long-frame CPU Timeline and GPU frame time with the current HEAD. Existing markers include terrain scheduling/completion, props completion, alphamap upload, heightmap sync, and grass work.
2. Isolate the audit-only rendering changes: props bounds 8 m vs 5 m, SMAA on vs off, and selected graphics preset. Change one variable at a time.
3. Compare the exact base `4d7e3c4d4ecda76bcb1366f526f6777b1cb39ec9` against current HEAD under the same seed, view distance, graphics preset, camera route, and build configuration.
4. Verify physics separately: sprint must not accelerate in air unless explicitly intended; air steering must have a deliberate, bounded control model; compare hitch behavior with and without the 50 ms integration cap.
5. Do not merge this branch until the recurring hitch source is identified, the relevant regression is removed or justified with measurements, and the gameplay checks pass.

## Current disposition

**NOT READY FOR ACCEPTANCE.** The current evidence identifies plausible rendering-cost changes and an unresolved airborne sprint defect, but it does not yet prove the source of the reported streaming hitches. No code change is made in this report commit.
