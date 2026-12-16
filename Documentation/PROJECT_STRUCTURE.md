# KAVS project structure

This repository is a Unity 6 project. Open the repository root in Unity Hub; it contains `Assets`, `Packages`, and `ProjectSettings`.

## Source layout

```text
KAVS/
├── Assets/
│   ├── Game/
│   │   ├── Input/                  # Game-owned Input System actions
│   │   ├── Scenes/                 # Game scenes
│   │   └── World/
│   │       └── LowPolyLand/
│   │           ├── Runtime/        # World generation and runtime systems
│   │           ├── Editor/         # Unity Editor tools
│   │           ├── Materials/      # World materials
│   │           └── Shaders/        # World shaders and shared HLSL
│   ├── ThirdParty/
│   │   └── KinematicCharacterController/
│   │       ├── Core/               # Vendor controller implementation
│   │       └── ...                 # Vendor examples and documentation
│   └── Settings/                   # URP assets, renderer data, volume profiles
├── Packages/
│   ├── manifest.json               # Direct package dependencies
│   └── packages-lock.json          # Resolved dependency versions
├── ProjectSettings/                # Unity project-wide settings
├── Harness/                        # Headless tests for selected world code
├── Documentation/                  # Human-maintained project documentation
└── README.md
```

Create a domain folder only when it contains real content. Do not add empty Gameplay, UI, Audio, Characters, or VFX folders just to match a template.

## Ownership

- `Assets/Game/**` is project-owned content. Project-specific code and integration belong here.
- `Assets/ThirdParty/**` contains vendor code and vendor examples. Keep it isolated; do not put project-specific modifications inside vendor packages.
- `Assets/Settings/**` contains Unity assets used for rendering and presentation. It is not the same as `ProjectSettings/**`.
- `Packages/**` declares Unity package dependencies. Do not copy package source into Game folders.
- `ProjectSettings/**` stores project-wide editor, build, input, physics, quality, and graphics settings.
- `Harness/**` is an external test harness. It is not imported by Unity and does not replace Editor, Play Mode, Burst, URP, or device testing.
- `Documentation/**` is not imported as Unity content.

## Unity metadata

Every asset and folder inside `Assets` must keep its matching `.meta` file. Those files carry GUIDs used by scenes, prefabs, materials, and other serialized assets. When moving assets, move the `.meta` file with them. Never regenerate metadata casually.

## Generated local data

Do not commit Unity-generated or machine-local folders:

- `Library/`, `Temp/`, `Obj/`, `Logs/`, `UserSettings/`
- local IDE caches and generated solution/project files
- local build output unless a specific release artifact is intentionally published

Unity recreates its import cache (especially `Library/`) when the project is opened. These folders are not source content.

## Change rules

1. Make narrow changes inside the owning domain.
2. Keep vendor code isolated and unmodified unless an explicit vendor patch is required.
3. When replacing a system, inspect scene, prefab, asset, and code references before removing it.
4. Preserve GUID metadata for moved Unity assets.
5. Validate both the code and the real Unity project. Harness success alone does not prove Editor or runtime correctness.
