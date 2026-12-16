# KAVS

KAVS is a Unity 6 project centered on the LowPolyLand procedural world system.

## Open the project

1. Clone this repository.
2. In Unity Hub, choose **Add project from disk** and select the repository root.
3. Use the editor version recorded in `ProjectSettings/ProjectVersion.txt`.
4. Let Unity resolve packages and import assets before opening scenes.

The repository currently targets **Unity 6000.7.0f1** and **URP 17.7.0**.

## Where things live

- `Assets/Game/World/LowPolyLand/` — project-owned procedural world code and assets.
- `Assets/Game/Scenes/` — project scenes.
- `Assets/Game/Input/` — Input System action assets.
- `Assets/ThirdParty/` — isolated vendor packages and their examples.
- `Assets/Settings/` — URP assets, renderer data, and volume profiles.
- `Packages/` — Unity package dependencies.
- `ProjectSettings/` — project-wide Unity configuration.
- `Harness/` — headless tests for selected world code.
- `Documentation/` — architecture and maintenance documentation.

See [Project Structure](Documentation/PROJECT_STRUCTURE.md) before moving or replacing project systems.

## Important

- Preserve Unity `.meta` files when moving assets. Their GUIDs maintain references from scenes, prefabs, and materials.
- Do not commit generated `Library`, `Temp`, `Obj`, `Logs`, or `UserSettings` folders.
- The Harness does not replace validation in the actual Unity Editor, Play Mode, Burst, URP, or on target devices.
