# Структура проекта KAVS

Корень репозитория — корень Unity-проекта. Новые каталоги создаются только под реально существующие области ответственности.

```text
KAVS/
├── Assets/
│   ├── Editor/                         # Play Mode bootstrap и импорт ShoreLine
│   ├── Game/
│   │   ├── Audio/                      # Audio library, runtime emitters и editor builder
│   │   ├── Input/                      # Unity Input Actions и KCC first-person input bridge
│   │   ├── Scenes/                     # MainMenu и GameWorld
│   │   ├── UI/                         # UI Toolkit меню и предпросмотр мира
│   │   └── World/
│   │       ├── KavsGameWorldBootstrap.cs
│   │       ├── KavsGraphicsSettings.cs
│   │       ├── Grass/                  # KAVS Terrain streaming adapter + Point Grass Renderer profile
│   │       ├── Terrain/
│   │       │   ├── Runtime/            # Unity Terrain streaming, WorldField, Jobs
│   │       │   ├── Editor/             # Terrain setup и tools
│   │       │   ├── Materials/
│   │       │   └── Shaders/
│   │       ├── Trees/                  # tree kit, LOD, chopping, logs and stump
│   │       └── Water/                  # KAVS water, buoyancy and underwater integration
│   ├── KinematicCharacterController/
│   │   ├── Core/                       # retained vendor KCC runtime + editor core
│   │   └── ExampleCharacter/Scripts/   # restored KCC movement controller source
│   ├── HardArtcore/ShoreLine/          # integrated vendor water package
│   ├── ThirdParty/                     # изолированные сторонние Unity assets
│   │   ├── PointGrassRenderer/          # Point Grass Renderer; см. ThirdParty/POINT_GRASS_RENDERER.md
│   │   └── Vefects/
│   │       ├── FreeInteractiveWater/    # Free Interactive Water - URP; см. ThirdParty/FREE_INTERACTIVE_WATER_URP.md
│   │       └── WindVFX/                 # Wind VFX - URP; см. ThirdParty/WIND_VFX_URP.md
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
- `Assets/Game/World/Grass/Runtime/` — KAVS chunk streaming, deterministic Burst point generation и vendor rendering profile; сам GPU draw/shader/wind/displacement выполняет `Assets/ThirdParty/PointGrassRenderer/`.
- `Assets/Game/World/Water/Runtime/` — KAVS underwater controller, water FX/interactor, buoyancy и calm-water body. Bootstrap устанавливает WaterInteractor на KCC player; KCC интегрирует возвращаемое ускорение в своём velocity callback. Базовые water surface/render feature/wave компоненты находятся в ShoreLine.
- `Assets/Game/Audio/` — runtime audio library, выбор звуков по Terrain surface blend, наземные/water footsteps, jump/landing/splash и пространственные emitters. Audio использует KCC motor и WaterInteractor; отдельный CharacterController contract не нужен.
- `Assets/Game/World/KavsGameWorldBootstrap.cs` — восстановление сохранённого seed/spawn, ожидание готового TerrainCollider и создание runtime first-person KCC capsule; после активации player root становится Terrain streaming target.
- `Assets/KinematicCharacterController/Core/` — ядро KCC; `ExampleCharacter/Scripts/ExampleCharacterController.cs` — восстановленная штатная реализация `ICharacterController`, адаптированная по input/sprint policy и создаваемая bootstrap-ом в GameWorld.
- `Assets/Game/Input/KAVSKCCFirstPersonInput.cs` — bridge существующего Unity Input System `Player` action map из импортированного `InputActionAsset` к готовому KCC controller и first-person view. Самостоятельной реализации `ICharacterController` здесь нет.
- `Assets/Game/World/Trees/` — procedural tree kit, runtime data/LOD и chopping lifecycle; дерево остаётся активным до завершения падения, разделения и shrink/pool callback.
- `Assets/HardArtcore/ShoreLine/` — vendor-код. Не удалять Demo, Editor, документацию или ресурсы только по названию: сначала проверить ссылки, пакетные зависимости и условия лицензии.
- `Assets/ThirdParty/PointGrassRenderer/` — изолированный vendor-пакет Point Grass Renderer. Не смешивать с собственной системой `Assets/Game/World/Grass/`; runtime-интеграция не выполнена. См. `Documentation/ThirdParty/POINT_GRASS_RENDERER.md`.
- `Assets/ThirdParty/Vefects/FreeInteractiveWater/` — изолированный Free Interactive Water - URP package. Не смешивать с `Assets/Game/World/Water/` или ShoreLine; runtime-интеграция не выполнена. См. `Documentation/ThirdParty/FREE_INTERACTIVE_WATER_URP.md`.
- `Assets/Settings/` — сериализованные Unity assets для рендеринга; это не то же самое, что `ProjectSettings/`.
- `Design/Stitch/` — дизайн-референсы, не runtime UI.
- `Documentation/` — поддерживаемая документация. Датированные аудиты сохраняют исторический снимок и не заменяют проверку текущего кода.
- `Harness/` — внешний .NET harness со stubs. Он покрывает выбранные Terrain/Water алгоритмы; Tree/Grass stubs только удовлетворяют compile-time границам и не тестируют runtime lifecycle. Harness не заменяет Unity Editor/Play Mode тестирование.
- `Tools/MaterialGeneration/` — инструментарий генерации кандидатов. Workflow выдаёт artifacts и не изменяет Unity assets автоматически.
- `Tools/MaterialMaker/KAVS_Terrain_PBR/` — поддерживаемые исходные Material Maker graphs.

## Input и camera dependencies

- Starter Assets player/input implementation в этой ветке отсутствует.
- Unity Input System package и `InputSystem_Actions.inputactions` используются development tools и runtime KCC FPS bridge; bootstrap передаёт импортированный asset, а bridge создаёт отдельную runtime-копию.
- Локальный FPS player root создаётся bootstrap-ом при загрузке GameWorld; Main Camera становится дочерней точкой вида. Третьеличной модели локального игрока сейчас нет.
- `com.unity.cinemachine` отсутствует в текущем manifest: зависимость удалена как неиспользуемая в commit `ec97b3d`. Не возвращать её без конкретной ссылки из сцены или project-owned API.
- MainMenu использует отдельный пустой `Menu Gameplay Target` для world preview; это не player prefab.
- `Player` layer в TagManager оставлен как зарезервированный слой. Его индекс и collision matrix не менялись при удалении персонажа.

## Unity metadata и GUID

Каждый ассет и каталог внутри Assets должен сохранять парный `.meta`. При перемещении Unity-ассета переносите его вместе с `.meta`; не генерируйте новый GUID без необходимости. Сцены, префабы, Terrain layers и материалы используют GUID-ссылки.

## Проверка перед удалением

Перед удалением или перемещением проверяйте GUID-ссылки из сцен, префабов, материалов, Terrain layers и ScriptableObjects; загрузку через Resources, AssetDatabase и package installer; build settings и package manifest. Unity assets перемещайте вместе с `.meta`, сохраняя GUID. Не удаляйте vendor- или экспериментальные файлы только потому, что они не входят в runtime-сборку.
