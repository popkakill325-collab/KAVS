# KAVS

KAVS is a Unity 6 project for a calm, hands-on tropical-island sandbox. The intended experience combines exploration, gathering, physical object interaction, building, farming and animals. The project is being developed around a compact world and a small set of coherent systems rather than a large survival grind.

## Current project status

The current repository is a technical foundation, not a finished game. It already contains a main menu, a playable third-person character foundation, first-/third-person camera switching, a world-preview tool and a procedural surface-world renderer. The runtime streams Unity Terrain tiles generated from the existing `WorldField`. Terrain tiles use a shared height range, an eight-layer alphamap and Unity's internal screen-space tessellation LOD; the active radius is capped by `terrainViewRadiusLimit`. The former project-owned mesh surface renderer, manual LOD rings and stitching path have been removed. Mesh geometry remains only for separate environment props and the sea surface.

The current world renderer streams an **infinite procedural landscape**. The intended final experience is a **finite, composed island surrounded by ocean**. The finite-island boundary and the core gathering, carrying, building, farming and animal gameplay are still future work. The current generator is the base to adapt; it should not be replaced by an unrelated second height formula.

## Open the project

1. Install Git LFS, then clone the repository.
2. Run `git lfs install` once on the machine and `git lfs pull` in the repository. Model, texture, audio and other binary files are stored through Git LFS.
3. In Unity Hub, add the repository root as an existing project.
4. Open it with **Unity 6000.7.0f1**. The version is recorded in `ProjectSettings/ProjectVersion.txt`.
5. Allow Unity Package Manager to resolve the packages and let the asset import finish before testing scenes.

The project uses **URP 17.7.0**. Keep the Editor version and built-in package versions aligned.

## Build scenes

`ProjectSettings/EditorBuildSettings.asset` currently contains two enabled scenes, in this order:

1. `Assets/Game/Scenes/MainMenu.unity`
2. `Assets/Game/Scenes/GameWorld.unity`

The menu stores the selected world configuration locally and launches the gameplay scene. This is not yet a complete long-term save-game implementation.

## Repository layout

- `Assets/Game/World/LowPolyLand/` — project-owned procedural Unity Terrain streaming, environment details, materials and shaders.
- `Assets/Game/Characters/KayKit/` — KayKit character assets, animation data and project-side animation/equipment helpers.
- `Assets/Game/Input/` — the game Input System actions and camera-mode controller.
- `Assets/Game/UI/` — main menu, world preview and UI Toolkit styling.
- `Assets/Game/Scenes/` — the two game scenes.
- `Assets/Settings/` — project URP assets, renderer data and the shared volume profile.
- `Assets/Starter Assets/Runtime/` and `Assets/Starter Assets/Editor/` — retained Starter Assets controller foundation and its editor utilities.
- `Assets/Starter Assets/Sample/` — upstream sample content retained separately from the game scenes.
- `Design/Stitch/` — UI design references and HTML mockups.
- `Documentation/` — current project vision, architecture, maintenance notes and third-party license notices.
- `Harness/` — standalone tests for selected deterministic world algorithms.
- `Packages/` and `ProjectSettings/` — Unity package declarations and project configuration.

There is no `Assets/ThirdParty/` directory in the current repository. Vendor Starter Assets remain under their existing `Assets/Starter Assets/` location; do not assume they have been moved.

## Dependencies

Direct dependencies are declared in `Packages/manifest.json`; `packages-lock.json` records the resolved graph. The project keeps Burst, Collections, Mathematics, Cinemachine, Input System, URP, uGUI and the current Splines pin. `com.unity.collab-proxy` was removed because the project uses Git/GitHub and no project code depends on that package.

Cinemachine, Collections, Input System and URP are Unity 6.7 core packages: Unity distributes core packages with the Editor and fixes their version to the Editor version. Their `6.7.0` entries are expected for this Editor, not an outdated dependency that should be downgraded independently.

## Third-party asset notices

The KayKit Adventurers Character Pack 2.0 and KayKit Character Animations 1.1 assets used by the project are distributed under **CC0 1.0**. The original license notices are preserved in `Documentation/ThirdPartyLicenses/`; the source-package archives are not part of the active repository tree.

## Validation

The Harness exercises selected Terrain heightmap, palette, preset and streaming logic with stubs. It does **not** validate real Unity Terrain creation, TerrainData behavior, SetNeighbors, Unity scene deserialization, Editor compilation, Burst, URP rendering, physics, or device performance. A final verification still requires opening the project in Unity 6000.7.0f1 and entering Play Mode.

Preserve every Unity `.meta` file and its GUID when moving or renaming assets. Scene and prefab references depend on those GUIDs.
