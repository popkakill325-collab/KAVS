# Asset and System Boundaries

This document describes the actual repository layout and ownership rules for future work.

## Core rule

**One domain = one clearly bounded location.** World generation, character/controller code, gameplay, UI, audio, effects, and third-party packages must not be mixed. Create a domain folder only when it contains real content; do not add empty folders for appearance.

## Current asset layout

- `Assets/Game/World/LowPolyLand/` — project-owned procedural world system:
  - `Runtime/` — world generation, terrain, volume, geology, streaming, digging, and runtime detail.
  - `Editor/` — Unity Editor setup and tuning tools.
  - `Materials/` — world surface and water materials.
  - `Shaders/` — world shaders and shared HLSL.
- `Assets/Game/Scenes/` — project scenes.
- `Assets/Game/Input/` — project Input System action assets.
- `Assets/Settings/` — URP Pipeline Assets, Renderer Data, and Volume Profiles.
- `Assets/ThirdParty/KinematicCharacterController/` — vendor controller source, examples, and vendor documentation. Keep this isolated from project-owned code.

Future content belongs in the appropriate domain when it exists:

- `Assets/Game/Characters/` — character models, rigs, animations, and character-specific assets.
- `Assets/Game/Gameplay/` — gameplay assets not owned by World, Characters, or UI.
- `Assets/Game/UI/` — UI artwork, fonts, sprites, and UI-specific resources.
- `Assets/Game/Audio/` — music and sound effects.
- `Assets/Game/VFX/` — particles and visual effects.

## Code boundaries

- World generation, terrain, and environment logic belong to World.
- Character/controller implementation and character assets belong to Characters.
- UI presentation and UI logic stay outside world and character implementations.
- Shared code is allowed only when it is genuinely shared; keep it small and explicit.
- Vendor source stays inside ThirdParty. Project-specific adapters, configuration, and integration code belong in the relevant Game domain.

## Unity project files

- `Packages/manifest.json` declares direct package dependencies.
- `Packages/packages-lock.json` records resolved versions, including transitive dependencies.
- `ProjectSettings/` stores project-wide Unity settings.
- `Assets/Settings/` stores Unity assets such as URP Pipeline Assets and Volume Profiles. These are different layers and both may be required.

## Import and integration rules

- Keep vendor examples and documentation isolated under ThirdParty; do not treat them as production game content.
- Copying a package into Assets is not completed gameplay integration.
- Do not modify vendor files for project-specific behavior unless there is a clear, documented reason.
- Keep asset naming, folder ownership, and references predictable. Avoid duplicate copies of the same asset.
- Preserve every Unity `.meta` file when moving assets. GUIDs are part of the serialized reference graph.

## Change discipline

Before adding or moving assets, identify their owner domain and destination. Before deleting a system, inspect code references, scene and prefab references, serialized assets, and tests. Do not reorganize unrelated content as part of a narrow feature change.
