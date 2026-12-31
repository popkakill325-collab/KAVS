# Terrain Runtime Harness

The Harness compiles and runs focused Terrain runtime checks outside the Unity Editor. It is an auxiliary algorithm/integration test tool, not a Unity build or a replacement for Editor validation.

## Requirements

- Linux with Bash 4 or newer.
- .NET SDK 8, including the .NET 8 runtime and reference assemblies.
- The exact Unity.Mathematics package version resolved by this project.

## Unity.Mathematics dependency

The script reads the expected `com.unity.mathematics` version from `Packages/packages-lock.json` (falling back to `Packages/manifest.json`).

For local runs, it looks for the package under:

**Library/PackageCache/com.unity.mathematics@*/**

Open this KAVS project in Unity once and let Package Manager resolve the packages. The script locates the generated `float3` implementation inside the exact cached package and checks its `package.json` version before compiling it.

Unity 6 CI builds the Player first and references `UnityEngine.MathematicsModule.dll` from that exact Player output. In Unity 6 the `Unity.Mathematics.dll` player assembly forwards these vector types to that engine module; compiling the forwarding-only package files by themselves does not define `float2`, `float3`, or `int2`. CI also copies the matching Player-managed Unity assemblies beside the Harness executable so its runtime dependencies can resolve.

## Build and run

Run from the repository root:

```bash
# Core algorithm tests
./Harness/build.sh
dotnet Harness/out/core.dll

# Terrain streaming integration tests
./Harness/build.sh Assets/Game/World/Terrain/Runtime Harness/Tests/IntegrationTest.cs Harness/out/integration.dll
dotnet Harness/out/integration.dll

# Tree skeleton hierarchy and deterministic generation
./Harness/build.sh Assets/Game/World/Trees/Runtime/Core Harness/Tests/TreeShapeHierarchyTest.cs Harness/out/tree-shape.dll
dotnet Harness/out/tree-shape.dll

# Standing-tree bark mesh topology and LOD-budget regression (all species and three LODs)
./Harness/build.sh Assets/Game/World/Trees/Runtime/Core Harness/Tests/TreeBarkMeshTest.cs Harness/out/tree-bark.dll
dotnet Harness/out/tree-bark.dll

# Water stamp CPU/GPU formula parity (Unity API stubs; no Editor/URP render test)
EXCL='(KAVSWaterFx|KAVSWaterInteractor|KAVSCalmWaterBody|KAVSBuoyancyBody|KAVSUnderwaterController)' \
  ./Harness/build.sh Assets/Game/World/Water/Runtime Harness/Tests/WaterStampParityTest.cs Harness/out/water-stamps.dll
dotnet Harness/out/water-stamps.dll
```

Arguments are:

```text
build.sh [RUNTIME_SOURCE_DIR] [TEST_SOURCE_FILE] [OUTPUT_DLL]
```

Relative arguments are resolved from the directory where the command is run. Generated binaries and runtime configuration files are written under Harness/out, which is ignored by Git.

## Test coverage

- CoreTest.cs: world-grid alignment, Terrain heightmap edge continuity and normalization, five-layer palette weights, material blending, all six user presets, and near/far tree render-mode generation.
- IntegrationTest.cs: PC Terrain streaming, generated heightmaps, incremental 32-row/five-layer alphamap uploads, budgeted per-tile LOD and neighbor refresh, preload radius, radius cap, and job cleanup.
- TreeShapeHierarchyTest.cs: compiles the actual pure-CPU tree skeleton generator sources and checks parent links, attachment positions, hierarchy levels, and deterministic output across all seven species and twelve seeds. It does not test bark mesh topology or Unity rendering.
- TreeBarkMeshTest.cs: compiles the actual BarkMesher and checks vertex-channel lengths, finite attributes, triangle indices, face degeneracy, normalized normals, welded-by-position edge incidence/orientation, and per-case bark triangle limits across all seven species, twelve seeds, and three LODs (252 mesh cases). The latest run reports all cases passing. This does not replace geometric self-intersection checks, chopping Play Mode validation, or Unity visual validation.

## Scope and limitations

Harness uses Unity API stubs. `KavsGrass` and `KAVSTreeChunk`/`TreeKit`/`TreeSpecies` stubs satisfy Terrain's external scheduling, placement and rendering-visibility interfaces; they do not execute grass or tree runtime behavior. Grass mesh generation, tree pooling/chopping/PhysX, wind, rendering, cutting, regrowth, real Unity Physics, Burst compilation, URP rendering, GPU work, and device performance are not tested here.

Passing these tests validates only the code paths represented by the Harness. A passing result is not proof that every Unity system works in Play Mode; Unity Editor/Play Mode and Profiler validation are still required.
