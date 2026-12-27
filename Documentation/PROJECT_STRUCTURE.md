# Структура проекта KAVS

Корень репозитория — корень Unity-проекта. Новые каталоги создаются только под реально существующие области ответственности.

```text
KAVS/
├── Assets/
│   ├── Editor/                         # Play Mode bootstrap и импорт ShoreLine
│   ├── Game/
│   │   ├── Audio/                      # Audio library, runtime emitters и editor builder
│   │   ├── Scenes/                     # MainMenu и GameWorld
│   │   ├── UI/                         # UI Toolkit меню и предпросмотр мира
│   │   ├── KAVSCharacterContract.cs    # временный compile-time bridge для Audio/Water
│   │   └── World/
│   │       ├── KavsGameWorldBootstrap.cs
│   │       ├── KavsGraphicsSettings.cs
│   │       ├── Grass/                  # GPU grass generation, buffers и cuts
│   │       ├── Terrain/
│   │       │   ├── Runtime/            # Unity Terrain streaming, WorldField, Jobs
│   │       │   ├── Editor/             # Terrain setup и tools
│   │       │   ├── Materials/
│   │       │   └── Shaders/
│   │       └── Water/                  # KAVS water, buoyancy и underwater integration
│   ├── KinematicCharacterController/
│   │   └── Core/                       # retained vendor KCC runtime + editor core
│   ├── HardArtcore/ShoreLine/          # integrated vendor water package
│   └── Settings/                       # URP assets, renderer data и volume profiles
├── Design/Stitch/                      # UI references, HTML mockups, design system
├── Documentation/
│   ├── Character/                      # character-controller architecture
│   ├── Performance/                    # optimization plan and historical audits
│   ├── Terrain/
│   └── World/
├── Harness/                            # standalone .NET algorithm tests + Unity stubs
├── Packages/                           # manifest.json и packages-lock.json
├── ProjectSettings/                    # Unity project configuration
├── Tools/
│   ├── MaterialGeneration/
│   ├── MaterialMaker/KAVS_Terrain_PBR/
│   └── Packages/ShoreLine/             # source .unitypackage used by editor installer
└── (root)                              # Unity project files and configuration
```

## Границы ответственности

- `Assets/Game/World/Terrain/Runtime/` — backend поверхности на Unity Terrain: высоты, alphamap, стриминг чанков, Jobs/Burst и процедурные props. Собственный mesh-renderer поверхности и ручной LOD не являются активным backend. Mesh остаётся у props и воды.
- `Assets/Game/World/Grass/Runtime/` — отдельная система GPU-растительности и её буферов.
- `Assets/Game/World/Water/Runtime/` — KAVS underwater controller, water FX/interactor, buoyancy и calm-water body. Базовые water surface/render feature/wave компоненты находятся в ShoreLine.
- `Assets/Game/Audio/` — runtime audio library, выбор звуков по поверхности и пространственные emitters. Интеграция footsteps зависит от будущего character/body contract.
- `Assets/Game/World/KavsGameWorldBootstrap.cs` — применение параметров мира и настройка камеры/стриминга. В текущей ветке не создаёт и не управляет персонажем.
- `Assets/KinematicCharacterController/Core/` — сохранённое ядро KCC. Ветку нельзя считать содержащей готового персонажа: game-specific adapter, input, character prefab и locomotion ещё не реализованы.
- `Assets/Game/KAVSCharacterContract.cs` — временный compile-time bridge для неизменённых Audio/Water consumers. Это не реализация персонажа; подробности и ограничения — в [KCC architecture](Character/KCC_ARCHITECTURE.md).
- `Assets/HardArtcore/ShoreLine/` — vendor-код. Не удалять Demo, Editor, документацию или ресурсы только по названию: сначала проверить ссылки, пакетные зависимости и условия лицензии.
- `Assets/Settings/` — сериализованные Unity assets для рендеринга; это не то же самое, что `ProjectSettings/`.
- `Design/Stitch/` — дизайн-референсы, не runtime UI.
- `Documentation/` — поддерживаемая документация. Датированные аудиты сохраняют исторический снимок и не заменяют проверку текущего кода.
- `Harness/` — внешний .NET harness со stubs. Он покрывает только явно написанные алгоритмические проверки и не является Unity Editor/Play Mode тестированием.
- `Tools/MaterialGeneration/` — инструментарий генерации кандидатов. Workflow выдаёт artifacts и не изменяет Unity assets автоматически.
- `Tools/MaterialMaker/KAVS_Terrain_PBR/` — поддерживаемые исходные Material Maker graphs.

## Input и camera dependencies

- Starter Assets player/input implementation в этой ветке отсутствует.
- Unity Input System package остаётся нужен development camera/tools, которые читают клавиатуру напрямую.
- Cinemachine остаётся в manifest, поскольку MainMenu scene сериализует Cinemachine Brain для menu camera.
- MainMenu использует отдельный пустой `Menu Gameplay Target` для world preview; это не player prefab.
- `Player` layer в TagManager оставлен как зарезервированный слой. Его индекс и collision matrix не менялись при удалении персонажа.

## Unity metadata и GUID

Каждый ассет и каталог внутри Assets должен сохранять парный `.meta`. При перемещении Unity-ассета переносите его вместе с `.meta`; не генерируйте новый GUID без необходимости. Сцены, префабы, Terrain layers и материалы используют GUID-ссылки.

## Проверка перед удалением

Перед удалением или перемещением проверяйте GUID-ссылки из сцен, префабов, материалов, Terrain layers и ScriptableObjects; загрузку через Resources, AssetDatabase и package installer; build settings и package manifest. Unity assets перемещайте вместе с `.meta`, сохраняя GUID. Не удаляйте vendor- или экспериментальные файлы только потому, что они не входят в runtime-сборку.
