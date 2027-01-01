# KAVS Rendering / Streaming Spike Audit
**Date:** 2026-12-29  
**Branch:** `work/tree-lods-2026-12-29`  
**Source baseline:** `97c2c763ec16760e3a1f925292c1f075966ba53b` plus the current branch's tree LOD and chopping fixes.  
**Status:** Historical source audit and one allocation fix committed; Unity capture was still required for final root-cause attribution. The grass backend was later replaced by Point Grass Renderer in `work/point-grass-renderer-integration-2027-01-02`; its counts and costs below describe the previous KAVS grass renderer, not the current branch.

## User-observed baseline

The reported Game view behaviour is:

- Looking into a dense forest while stationary: roughly 600 draw calls, 4.5M triangles, 6M vertices, 105–120 FPS (sometimes lower).
- While moving and streaming chunks: a short rise to roughly 2,000 draw calls accompanied by a severe micro-freeze.
- After the stream settles: roughly 700 draw calls.
- Reported draw breakdowns: SRP Batcher ~90, Non-SRP Compatible ~260, Standard Instanced ~130, BRG/GRD ~50–80.
- GPU Resident Drawer foldout: Unique Materials = 2, Unique Meshes = 16–18, Single-Instance Batches = 4–6.

These are user measurements, not independently captured by this audit.

## Key finding: the unique mesh count is not the suspicious number

The Active Tree Kit has **8 entries**: Oak, Birch, Pine, Spruce, Acacia, Sakura, and two Palm variants. Each entry has its own LOD0, LOD1, LOD2 and LOD4 meshes. All entries share the Tree Cards material and the tree Impostor material.

Therefore:
- Two unique materials match the intended shared Tree Kit material layout.
- Sixteen unique meshes are entirely plausible when approximately two LOD levels are represented across eight variants. Cross-fade can intentionally make adjacent LODs overlap.
- Four to six single-instance batches is a small count; it does not point to a broad material/mesh fragmentation problem.
- Unity counts Unique Meshes and Unique Materials only across the GPU Resident Drawer batches drawn in that frame, after CPU culling and before GPU occlusion culling. It is not a count of all project mesh assets.

Do **not** merge the eight species meshes merely to force this counter down. The species have intentionally different silhouettes.

Unity references:
- Rendering Statistics: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/profiling/rendering-statistics
- Rendering Profiler / GRD counters: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/profile-rendering/profiler-rendering

## PC render path audit

The source-controlled PC configuration was inspected:

- PC Quality uses `PC_RPAsset.asset`.
- PC URP Asset has SRP Batcher enabled and `m_GPUResidentDrawerMode = 1` (Instanced Drawing).
- PC Renderer is configured for Forward+.
- Project Graphics settings keep BatchRendererGroup shader variants.
- LOD cross-fade is enabled both in Quality and the active URP Asset.
- Screen Space Ambient Occlusion renderer feature is active.
- SSAO uses the Depth Normals source in the serialized renderer feature settings.
- Main-light shadows are enabled, with four cascades and a 120 m shadow distance in the PC quality profile; the runtime graphics preset may override this.

The KAVS Tree Cards and Tree Impostor shaders have Forward, ShadowCaster, DepthOnly and DepthNormals passes, and include instancing / DOTS shader variants. The Tree Kit builder enables shadow casting for LOD0, LOD1 and LOD2; only the impostor LOD is configured not to cast shadows.

Consequences:
- The 4.5M triangles / 6M vertices statistics should not be assumed to represent only the camera's colour pass. Unity's counters report geometry processed during the frame; a tree can also be processed in depth-normals and shadow passes.
- In Forward+, Depth Normals SSAO causes a depth-normals prepass. The tree shaders have the required pass, so tree foliage can be processed again for that pass.
- Tree card LOD0–LOD2 also cast shadows within the shadow distance. Four cascades can submit foliage into more than one shadow view, subject to cascade culling.
- This is a credible GPU/vertex cost to measure, but it does not explain the transient 2,000 draw-call spike by itself.

Official URP SSAO details:
https://docs.unity.com/en-us/engine/6000.7/manual/lighting-overview/lighting/shadows-in-urp/post-processing-ssao/ssao

## Likely source of the transient draw-call / CPU spike

### 1. Streaming creates and reconfigures many individual tree GameObjects

The current architecture uses a 64 m Terrain chunk and a 5.5 m tree spacing. `WorldNoise.PropCellsPerChunk` produces 12 × 12 = 144 candidate placement cells per Terrain chunk. This is a placement-grid upper bound, not a count of actual trees: height, slope, moisture, density and felled-ID filters reduce it.

Individual tree prefabs are kept in chunks within an AABB-aware radius of 2.9 Terrain chunks, nominally 185.6 m. A chunk outside this radius uses the combined far-impostor representation. The transition is performed at whole Terrain-chunk granularity.

At a player position near the centre of a chunk, the 2.9-chunk AABB test can include approximately 37 chunk squares. That gives a theoretical ceiling of 5,328 placement candidate cells before the actual placement masks/probability are applied. This is not a measured live tree count, but it demonstrates the scale of the near-prefab working set.

For every new individual tree slot, `KAVSTreeChunk.CreateSlot`:
- Instantiates the complete tree prefab GameObject hierarchy.
- Collects child Renderer and Collider arrays.
- Adds the runtime `ChoppableTree` component.
- Configures identity, transform and the LODGroup before the new layout is published.

`PumpTreeSpawnQueue` limits this to 24 tree records per frame, but this still means up to 24 prefab creations/configurations per frame while streaming continues. Unity documents that GPU Resident Drawer updates when GameObjects are created or changed. A burst of streamed renderer registration can therefore cause GRD data collection / batch building / instance upload work even though the settled scene batches efficiently.

This is the strongest source-level explanation for a transient spike, but it must be confirmed by the GRD Pipeline and GRD Coverage charts during the actual hitch.

Unity reference:
https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer

### 2. The tree-chunk handoff is a large unit of work

When a chunk changes from individual prefab trees to far impostors, `FinishProps` stages a new representation. The near representation creates individual prefabs over multiple frames. The far representation accumulates per-tree impostor quads and later calls `Mesh.CombineMeshes`, updates per-tree pivot UV data and publishes one combined MeshRenderer.

This avoids thousands of far GameObjects once settled, but the transition itself includes CPU-side list creation, combining and VBO/IBO upload. A completed far batch can therefore cause a one-frame upload/build spike.

### 3. Physics can be a second CPU bottleneck

The scene has `colliderRadius = 2`. Collision residency is chunk-based, not based on each tree's exact distance. With the current chunk-centre circle test, up to 13 Terrain chunk coordinates are inside that radius.

Each enabled generated tree can receive up to four capsule segments from `KAVSTreeInfo.SyncColliders`. For scale only, 13 chunks × 144 candidate cells × 4 capsule segments is a theoretical ceiling of 7,488 capsules before tree placement masks and density are applied. This is not the actual collider count, but it is high enough that Physics / broadphase should be measured rather than assumed cheap.

Do not simply shrink `colliderRadius`: that can break trunk collision and interaction. First measure active tree instances and active trunk colliders.

## Grass draw-call interpretation

Grass uses 16 m tiles (a 64 m Terrain chunk split into 4 × 4). Each visible grass tile may submit:
- One GPU-instanced blade draw.
- One GPU-instanced flower draw.

The current graphics presets use grass radii 28 / 40 / 55 / 75 m. A 75 m circle covers roughly 69 tile-areas before boundary tiles, so two submissions per tile can approach ~138 Standard Instanced submissions. A 55 m radius covers roughly 37 tile-areas, or ~74 submissions.

This makes the reported **~130 Standard Instanced** value consistent with the highest grass radius or an equivalent number of resident boundary tiles. It is a useful clue, not definitive proof: other instanced renderers can contribute too.

The default graphics preset is 2, but the active preset is stored in PlayerPrefs. Preset 3 applies render scale 1.10, shadow distance 150 m, four cascades and a 4096 main shadow map; preset 2 uses render scale 1.0, shadow distance 120 m, four cascades and a 2048 map. The actual current preset must be read from `KavsGraphicsSettings.CurrentPreset` in the running session before attributing the grass count.

Grass source path:
- `Assets/Game/World/Grass/Runtime/KavsGrass.cs`
- `Assets/Game/World/Grass/Runtime/KavsGrassJob.cs`
- `Assets/Game/World/Grass/Resources/KAVSGrass.shader`

No grass density, geometry or radius was changed in this audit.

## Allocation inefficiency found and fixed

The old streamed-tree startup path copied the tree's full trunk spine twice:

1. `ChoppableTree.Start` called `TreeLink.Read(gameObject)`, which allocated a `TreeLink` plus a new `TrunkRing[]` and copied every `KAVSTreeData.spine` ring.
2. If `profile` was null (the normal streamed-prefab path), `ChopProfiles.ForTree` called `TreeLink.Read(gameObject)` a second time just to read the species string, allocating and copying the same spine again.

This data is only needed for tree chopping/felling, not for rendering or ordinary standing-tree behaviour.

The fix:
- `ChopProfiles.ForTree` and `Recognises` now read the species directly from immutable `KAVSTreeInfo.data`, without constructing a TreeLink.
- `ChoppableTree.Start` now resolves profile and baked colours directly from `KAVSTreeInfo.data`.
- `TreeLink.Read` is deferred until the first hit, when the actual trunk spine is needed for chopping / log generation.
- The resulting trunk/link data remains cached on that tree instance, so repeated hits do not copy it repeatedly.

Commits:
- `26493ea0a9779002951bebc5e4d29b9c295bec21` — `perf(chopping): resolve tree species without copying spine`.
- `327a74a943f46c9eae4d034c7fabbadfe7a6945e` — `perf(chopping): load tree spine only on first chop`.

This preserves the same tree data, profile colours, generated crown, meshes, LODs, colliders and chopping geometry. The optimisation removes two startup spine copies per streamed tree and defers the remaining copy to the first actual chop. Runtime impact is not yet measured.

## What the counters mean in this capture

- **Unique Materials = 2:** expected and desirable for the shared Tree Cards / Impostor material layout.
- **Unique Meshes = 16–18:** not automatically waste. Eight species/variants with multiple active LOD meshes can produce this number. Use the GRD Batches chart to see which meshes are active at each moment.
- **Single-Instance Batches = 4–6:** a small count; not the first optimisation target.
- **SRP Batcher ~90:** reduces CPU state setup, but does not mean 90 draw calls were merged into one.
- **Non-SRP Compatible ~260:** likely includes non-GRD-compatible renderer classes such as Unity Terrain and other renderers, but only Frame Debugger can attribute these calls.
- **Standard Instanced ~130:** plausibly dominated by grass tile submissions, especially at the 75 m preset, as described above.
- **BRG/GRD ~50–80:** suggests a meaningful portion of compatible tree renderers is already using the GPU Resident Drawer.

Do not sum these values blindly if the Stats foldout is displaying draw calls and instance counts separately.

## Exact capture needed to identify the 2,000-call spike

Use the Unity 6.7 Rendering Profiler and record a stationary forest frame, the movement/streaming hitch, and the settled frame in one capture. Use the same camera and seed.

1. **Rendering**: compare Draw Calls Count, SetPass Calls Count, Triangles Count and Vertices Count across the three moments.
2. **GRD Pipeline**: compare Data Collection, Batch Building, CPU to GPU Upload and Culling Schedule. A spike here coinciding with the draw-call jump points to streamed renderer registration / rebatching.
3. **GRD Coverage**: compare GRD Renderers, Excluded Renderers and Coverage %. If coverage drops at the hitch, inspect the exclusion reasons; if coverage remains stable, the spike is likely from another renderer/pass or additional draw submission.
4. **GRD Instances**: watch visible instances and LOD Group Culled. This shows whether the new chunk causes a large number of tree instances to enter the view.
5. **GRD Batches**: watch Batch Count, Unique Meshes and Single-Instance Batches during the same frames.
6. **Frame Debugger at the hitch**: inspect Hybrid Batch Group events and count the event families for Terrain, KAVS Tree Cards, Tree Impostor, DepthNormals, ShadowCaster, KAVS Grass and KAVS Props.
7. **VBO / IBO uploads**: correlate vertex/index buffer uploads with the hitch to determine whether Props meshes or far-impostor chunk meshes are being rebuilt/uploaded at that moment.
8. **CPU Profiler**: compare Main Thread, Render Thread, Physics and GC.Alloc. A 2,000-call spike with stable GPU time but a Main Thread / GRD Pipeline spike is a CPU submission problem, not a triangle-budget problem.

Unity references:
- Rendering Profiler chart modes and GRD pipeline / coverage / instances / batches: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/profile-rendering/profiler-rendering
- GRD batching type and exclusion analysis: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-analyze
- GRD exclusion reasons: https://docs.unity.com/en-us/engine/6000.7/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-exclusion-reasons-reference

## Recommended implementation order after the capture

1. **If GRD Pipeline Batch Building / Data Collection spikes:** replace the medium-distance individual tree GameObjects with per-sector batches of the existing LOD1 and LOD2 meshes. Preserve the same mesh data, transforms, vertex colours, UV channels, wind deformation and shared materials. Keep real GameObjects only near the player where chopping and collision are needed. Do not jump directly to a flat impostor.
2. **If Physics dominates:** move trunk collision residency from whole 64 m chunks to a smaller, prewarmed player-near sector / individual-tree distance policy. Preserve collision before interaction begins.
3. **If DepthNormals / ShadowCaster dominates:** A/B the SSAO Depth source against Depth Normals and profile shadow-caster cost separately. Keep the current visual setup unless the comparison proves the quality tradeoff acceptable.
4. **If Props / far-impostor VBO uploads dominate:** split combined meshes into smaller sectors and publish bounded staging batches rather than rebuilding an entire Terrain chunk mesh at once.
5. **If the spike is GC.Alloc:** continue removing per-tree allocation and array creation in the spawn/LOD setup path.

## Validation status

- Source audit completed.
- The duplicate / eager tree-spine copy has been removed in code.
- No tree meshes, foliage cards, colours, densities, grass settings, shadows, render scale, LOD distances or scene settings were changed in this audit.
- Unity Editor, Play Mode, Rendering Profiler, Frame Debugger and CPU Profiler were not available during this work. No FPS improvement or successful Unity compilation is claimed.
