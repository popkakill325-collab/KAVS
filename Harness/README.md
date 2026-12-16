# Harness

The Harness is a standalone .NET test harness for selected parts of the LowPolyLand runtime. It is outside `Assets` and is not imported by Unity.

## Requirements

- .NET SDK 8
- Unity Mathematics source checked out into `Harness/UM`

From the repository root:

```bash
git clone https://github.com/Unity-Technologies/Unity.Mathematics Harness/UM
```

The build script includes C# source under `Harness/UM` and `Harness/Stubs`.

## Build

Run commands from any working directory; the script resolves paths relative to itself.

```bash
cd Harness
EXCL='InfiniteLowPolyTerrain|TerrainPresets' ./build.sh ../Assets/Game/World/LowPolyLand/Runtime Tests/CoreTest.cs out/core.dll
dotnet out/core.dll
```

For `RiverRibbonTest.cs`, use that test file in the second argument and retain the exclusions required by its compile dependencies. `IntegrationTest.cs` has its own source requirements; do not assume one exclusion set fits every test.

The script targets .NET 8 and expects a Linux environment with the .NET SDK and reference packs installed.

## Scope and limitations

Harness uses Unity stubs. It can exercise selected deterministic world algorithms, but it does not run the Unity Editor, real Unity Physics, Burst compilation, URP rendering, GPU work, or device performance tests. A passing Harness test is not a substitute for opening the project and validating it in Unity.
