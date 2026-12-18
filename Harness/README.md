# Harness

The Harness is a standalone .NET test harness for selected parts of the LowPolyLand runtime. It is outside `Assets` and is not imported by Unity.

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
EXCL='InfiniteLowPolyTerrain|TerrainPresets' ./build.sh ../Assets/Game/World/LowPolyLand/Runtime Tests/CoreTest.cs out/core.dll
dotnet out/core.dll
```

The focused world-geometry checks are in `CoreTest.cs`, including deterministic Terrain heightmap normalization and shared-edge samples; the streaming, LOD and stale-job integration checks are in `IntegrationTest.cs`. Each test is passed explicitly as the second argument to `build.sh`.

The script targets .NET 8 and expects a Linux environment with the .NET SDK and reference packs installed.

## Scope and limitations

Harness uses Unity stubs. It can exercise selected deterministic world algorithms, but it does not run the Unity Editor, real Unity Physics, Burst compilation, URP rendering, GPU work, or device performance tests. A passing Harness test is not a substitute for opening the project and validating it in Unity.
