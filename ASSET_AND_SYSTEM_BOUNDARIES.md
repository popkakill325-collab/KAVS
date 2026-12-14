# Asset and System Boundaries

This project keeps assets and gameplay systems separated by responsibility. Do not mix unrelated domains into one folder or make one system own another domain's content.

## Core rule

**One domain = one clearly bounded location.** World content, character/controller code, UI, audio, effects, and third-party packages are separate. A dependency between domains must be explicit; physical co-location is not a substitute for integration.

## Asset domains

Keep project-owned content organized by domain, for example:

- `Assets/Game/World/` — terrain, environment, vegetation, world props, world materials.
- `Assets/Game/Characters/` — character models, rigs, animations, and character-specific assets.
- `Assets/Game/Gameplay/` — gameplay-specific assets that do not belong to the world, character, or UI domains.
- `Assets/Game/UI/` — UI artwork, fonts, sprites, and UI-specific resources.
- `Assets/Game/Audio/` — music and sound effects.
- `Assets/Game/VFX/` — particles, shaders, and visual effects.
- `Assets/ThirdParty/<PackageName>/` — imported third-party packages, kept intact and isolated from project-owned content.

These are organizational boundaries, not a request to create empty folders or move existing assets immediately. Create folders when there is actual content to put in them.

## Code boundaries

- Character/controller implementation belongs to the character domain.
- World generation, terrain, and environment logic belong to the world domain.
- UI presentation and UI logic stay outside world and character implementations.
- Shared code is allowed only when it is genuinely shared; keep it small and explicit.
- A third-party package stays unmodified and isolated where practical. Project-specific adapters, configuration, and integration code belong in the relevant project-owned domain, not inside the vendor package.

## Import and integration rules

- Import only the package content the project actually needs when selective import is supported.
- Do not treat copying a package into `Assets` as completed gameplay integration.
- Do not mix sample scenes, demos, documentation archives, or vendor examples with production game content. Keep them isolated or exclude them when they are not required.
- Do not modify vendor files to implement project-specific behavior unless there is a clear, documented reason.
- Keep asset naming, folder ownership, and references predictable. Avoid duplicate copies of the same asset across domains.

## Change discipline

Before adding or moving assets, identify their owner domain and destination. Before connecting two systems, make the dependency explicit and keep each system responsible for its own behavior. Do not reorganize unrelated content as part of an otherwise narrow change.
