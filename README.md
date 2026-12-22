# KAVS

KAVS is a **PC-only Unity 6 island sandbox** in active technical development. The intended game focuses on exploring a composed tropical island, gathering and carrying physical objects, building, farming and interacting with the environment. It is not a finished game yet.

## Target platform

- Desktop PC builds through Unity's Standalone target.
- Mobile build targets, touch controls and mobile-specific rendering assets are not part of the project.

## Current implementation

- Unity 6000.7.0f1 and URP 17.7.0.
- Two enabled scenes: MainMenu and GameWorld.
- WorldField / WorldNoise generate the surface; InfiniteTerrain streams it as Unity Terrain tiles.
- Terrain chunks default to 64 m and use 65×65 heightmaps. PC alphamaps use 128×128.
- Terrain generation uses Jobs/Burst, pooled native staging buffers and a shared main-thread work budget. Unity Terrain API calls remain on the supported Unity thread.
- Terrain has eight palette slots: bright grass, dark grass, limestone, dry soil, coastal sand, underwater sand, lowland soil and snow. Exposed rock uses limestone; Granite is not a separate runtime Terrain layer.
- Water combines KAVS runtime components/shaders under Assets/Game/World/Water with the integrated ShoreLine package under Assets/HardArtcore/ShoreLine.
- The current streamed world is still an effectively infinite procedural landscape. A finite, composed island boundary and core gathering/building/farming gameplay remain future work.

## Open the project

1. Install Git LFS and run `git lfs install`.
2. Clone the repository and run `git lfs pull` so Unity receives real model, texture, audio and package files rather than LFS pointer text.
3. Add the repository root in Unity Hub.
4. Open with Unity 6000.7.0f1 (see ProjectSettings/ProjectVersion.txt).
5. Wait for Package Manager resolution and asset import before opening scenes.

The ShoreLine source archive is stored under `Tools/Packages/ShoreLine/`. `Assets/Editor/KavsShoreLinePackageInstaller.cs` uses it if the integrated package folder is absent. Do not remove it as an unused archive.

## Scenes and entry points

Build settings enable MainMenu first and GameWorld second. The menu stores selected world settings locally; KavsGameWorldBootstrap applies them before terrain streaming. This is not a complete save-game system.

## Repository layout

- `Assets/Game/Art/Terrain/` — approved source Albedo textures and texture library.
- `Assets/Game/World/Terrain/` — KAVS Terrain runtime, editor tools, materials and shaders.
- `Assets/Game/World/Water/` — KAVS water interaction, underwater effects, buoyancy and related shaders.
- `Assets/HardArtcore/ShoreLine/` — integrated third-party water package. Preserve vendor code and its license/documentation.
- `Assets/Starter Assets/Runtime/` — retained player controllers, keyboard/mouse/gamepad input and character resources.
- `Assets/Game/UI/`, `Assets/Game/Input/`, `Assets/Game/Scenes/` — menu/preview, PC input actions and game scenes.
- `Assets/Settings/` and `ProjectSettings/` — URP assets versus Unity project configuration.
- `Design/Stitch/` — UI design references and HTML mockups; not runtime UI.
- `Documentation/` — maintained project documentation, architecture, reference notes and dated audits.
- `Harness/` — standalone .NET checks for selected deterministic world algorithms; not Unity Test Framework.
- `Tools/MaterialGeneration/` — Python material generator and its GitHub Actions workflow.
- `Tools/MaterialMaker/KAVS_Terrain_PBR/` — maintained Material Maker source graphs.
- `Tools/Packages/ShoreLine/` — source archive for restoring the integrated water package.

## Dependencies and validation

Direct dependencies are in Packages/manifest.json; packages-lock.json records the resolved graph. Keep Unity core package versions aligned with the selected Editor.

The Harness uses Unity stubs. It checks selected algorithms, but does not validate real TerrainData behavior, scene deserialization, Unity compilation, Burst, URP rendering, physics, Player builds or GPU performance. The repository's current GitHub Actions workflow generates material candidates; it is not a Unity compile/test pipeline. Real verification still requires Unity 6000.7.0f1 Editor/Play Mode and, for performance claims, a repeatable PC Player profiling run.

Preserve every Unity .meta file and GUID when moving or renaming assets. Scene, prefab and material references depend on them.
