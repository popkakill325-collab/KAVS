# KAVS

KAVS is a **PC-only Unity 6 island sandbox** in active technical development. The intended game focuses on exploring a composed tropical island, gathering and carrying physical objects, building, farming and interacting with the environment. It is not a finished game yet.

## Target platform

- Desktop PC builds through Unity's Standalone target.

## Current implementation

- Unity 6000.7.0f1 and URP 17.7.0.
- Two enabled scenes: MainMenu and GameWorld.
- WorldField / WorldNoise generate the surface; InfiniteTerrain streams it as Unity Terrain tiles.
- Terrain chunks default to 64 m and use 65×65 heightmaps. PC alphamaps use 128×128.
- Terrain generation uses Jobs/Burst, pooled native staging buffers and a shared main-thread work budget. Unity Terrain API calls remain on the supported Unity thread.
- Terrain runtime uses exactly five layers in a fixed order: GRAS, SOIL, LIMESTONE, SAND and SNOW. Former bright/dark grass weights are combined in GRAS; dry/lowland soil in SOIL; coastal/underwater sand in SAND. Granite is not a runtime Terrain layer.
- Vegetation uses the Point Grass Renderer vendor meshes, sample materials, Shader Graph, procedural GPU instancing, wind and player displacement. KAVS retains deterministic Burst point generation and streaming by active 64 m Terrain chunks.
- Water combines KAVS runtime components/shaders under Assets/Game/World/Water with the integrated ShoreLine package under Assets/HardArtcore/ShoreLine.
- The local first-person player is created at runtime by KavsGameWorldBootstrap. KinematicCharacterMotor + CapsuleCollider own movement/collision; KAVSKCCFirstPersonInput bridges the project's Player action map. The player does not use Rigidbody or Unity CharacterController.
- KAVSWaterInteractor is attached by the bootstrap. It calculates buoyancy/drag acceleration; the KCC velocity callback integrates that acceleration once per movement step. Dedicated swim locomotion still needs in-game tuning/validation.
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
- `Assets/ThirdParty/PointGrassRenderer/` — active Point Grass Renderer backend (original vendor meshes, Shader Graph, wind and displacement). KAVS adapter/profile and migration status: `Documentation/ThirdParty/POINT_GRASS_RENDERER.md` and `Documentation/World/KAVS_POINT_GRASS_MIGRATION_2027-01-02.md`.
- `Assets/ThirdParty/Vefects/FreeInteractiveWater/` — isolated Free Interactive Water - URP vendor package; not wired into KAVS Water runtime. See `Documentation/ThirdParty/FREE_INTERACTIVE_WATER_URP.md`.
- `Assets/ThirdParty/Vefects/WindVFX/` — isolated Wind VFX - URP vendor package (particles, flow/debris effects, Demo and SFX); it is not the KAVS global wind/foliage system. See `Documentation/ThirdParty/WIND_VFX_URP.md`.
- `Assets/KinematicCharacterController/` — KCC Core and the KAVS-customized ExampleCharacterController used by the runtime player.
- `Assets/Game/Input/` — KAVSKCCFirstPersonInput and the project Input System action asset.
- `Assets/Game/World/KavsGameWorldBootstrap.cs` — restores the selected spawn, waits for Terrain collision, then creates the local player.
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

The `KAVS Unity and Harness Validation` GitHub Actions workflow builds the Unity 6000.7.0f1 Linux Player and then runs core Terrain, streaming-integration and ShoreLine-noise Harness checks. Harness uses Unity API stubs; it does not validate real TerrainData behavior, scene deserialization, Play Mode, physics, Burst execution, URP rendering, GPU work or PC performance. Check the CI result for the exact commit. Real Editor/Play Mode and Profiler validation remain separate requirements.

Preserve every Unity .meta file and GUID when moving or renaming assets. Scene, prefab and material references depend on them.
