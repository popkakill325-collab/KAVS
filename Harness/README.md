# Terrain Runtime Harness

The Harness compiles and runs focused Terrain runtime checks outside the Unity Editor. It is an auxiliary algorithm/integration test tool, not a Unity build or a replacement for Editor validation.

## Requirements

- Linux with Bash 4 or newer.
- .NET SDK 8, including the .NET 8 runtime and reference assemblies.
- The exact Unity.Mathematics package version resolved by this project.

## Unity.Mathematics dependency

The script reads the expected com.unity.mathematics version from Packages/packages-lock.json (falling back to Packages/manifest.json) and looks for that exact package under:

**Library/PackageCache/com.unity.mathematics@<version>/**

Open this KAVS project in Unity once and let Package Manager resolve the packages. The build script will then find the cached package automatically.

When the package is stored elsewhere, set UNITY_MATHEMATICS_DIR to the package root or its Unity.Mathematics source subfolder:

~~~bash
UNITY_MATHEMATICS_DIR="/absolute/path/to/com.unity.mathematics@1.4.0" ./Harness/build.sh
~~~

The script checks the package.json version against the version locked by KAVS. A mismatch fails before compilation. Do not copy the current upstream master source into Harness/UM as a substitute: its package version may not match the project.

## Build and run

Run from the repository root:

~~~bash
# Core algorithm tests
./Harness/build.sh
dotnet Harness/out/core.dll

# Terrain streaming integration tests
./Harness/build.sh Assets/Game/World/Terrain/Runtime Harness/Tests/IntegrationTest.cs Harness/out/integration.dll
dotnet Harness/out/integration.dll
~~~

Arguments are:

~~~text
build.sh [RUNTIME_SOURCE_DIR] [TEST_SOURCE_FILE] [OUTPUT_DLL]
~~~

Relative arguments are resolved from the directory where the command is run. Generated binaries and runtime configuration files are written under Harness/out, which is ignored by Git.

## Test coverage

- CoreTest.cs: world-grid alignment, Terrain heightmap edge continuity and normalization, eight-layer palette weights, material blending, and all six user presets.
- IntegrationTest.cs: PC Terrain streaming, generated heightmaps, incremental 32-row/eight-layer alphamap uploads, budgeted per-tile LOD and neighbor refresh, preload radius, radius cap, and job cleanup.

## Scope and limitations

Harness uses Unity API stubs. It does not run Unity Editor, real Unity Physics, Burst compilation, URP rendering, GPU work, or device performance tests. Passing these tests validates only the code paths represented by the harness. A passing result is not proof that the Unity project compiles or that streaming performance is correct in Play Mode; those still require the real Unity Editor and Profiler.
