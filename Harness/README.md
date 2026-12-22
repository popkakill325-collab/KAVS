# Harness

The Harness is a standalone .NET test harness for selected parts of the Terrain runtime. It is outside `Assets` and is not imported by Unity.

## Requirements

- .NET SDK 8
- Unity Mathematics runtime sources in `Harness/UM` (without the package tests)

From the repository root:

```bash
rm -rf /tmp/um Harness/UM
git clone --depth 1 https://github.com/Unity-Technologies/Unity.Mathematics /tmp/um
mkdir -p Harness/UM
cp -r /tmp/um/src/Unity.Mathematics/. Harness/UM/
```

The build script includes C# source under `Harness/UM` and `Harness/Stubs`.

## Build

Run commands from any working directory; the script resolves paths relative to itself.

```bash
cd Harness
./build.sh ../Assets/Game/World/Terrain/Runtime Tests/CoreTest.cs out/core.dll
dotnet out/core.dll
./build.sh ../Assets/Game/World/Terrain/Runtime Tests/IntegrationTest.cs out/integration.dll
dotnet out/integration.dll
```

The focused algorithm checks are in `CoreTest.cs`, including Terrain heightmap normalization and shared-edge samples, 8-layer palette weights, and all six user presets. `IntegrationTest.cs` covers PC Terrain streaming, generated heightmaps, incremental 32-row/eight-layer alphamap uploads, budgeted per-tile LOD and neighbor refresh, the preload ring, the radius cap, and job cleanup. Each test is passed explicitly as the second argument to `build.sh`.

The script targets .NET 8 and expects a Linux environment with the .NET SDK and reference packs installed.

## Scope and limitations

Harness uses Unity stubs. It can exercise selected deterministic world algorithms, but it does not run the Unity Editor, real Unity Physics, Burst compilation, URP rendering, GPU work, or device performance tests. A passing Harness test is not a substitute for opening the project and validating it in Unity.
