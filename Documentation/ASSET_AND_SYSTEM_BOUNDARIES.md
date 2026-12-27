# Границы ассетов и систем

Документ фиксирует ownership и runtime-состояние ветки `active/KCC-WORK` после удаления прежнего Starter Assets player stack.

## Проектный код

- `Assets/Game/World/Terrain/Runtime/` — Unity Terrain, WorldField/WorldNoise, heightmap/alphamap, стриминг чанков, Jobs/Burst, Terrain colliders и процедурные props.
- `Assets/Game/World/Terrain/Editor/` — настройка Terrain и редакторские инструменты.
- `Assets/Game/World/Grass/Runtime/` — генерация травы, NativeList/GraphicsBuffer ownership, culling и cuts.
- `Assets/Game/World/KavsGameWorldBootstrap.cs` — восстановление seed/spawn из сохранения, ожидание готового TerrainCollider, создание runtime KCC FPS capsule и назначение player root целью Terrain; underwater camera effect остаётся на Main Camera.
- `Assets/Game/World/KavsGraphicsSettings.cs` — графические пресеты и применение runtime-настроек.
- `Assets/Game/World/Water/Runtime/` — KAVS underwater controller, water FX/interactor, buoyancy и calm-water body.
- `Assets/Game/Audio/` — KAVS audio library, runtime playback и editor builder.
- `Assets/Game/UI/` — UI Toolkit меню и world preview.
- `Assets/Game/KAVSCharacterContract.cs` — временный bridge типов для текущих Audio/Water consumers, не gameplay controller.

## Character controller

### Kinematic Character Controller

`Assets/KinematicCharacterController/Core/` сохранён. Штатный `ExampleCharacterController` из KCC 3.4.4 восстановлен в `ExampleCharacter/Scripts/` и остаётся единственной реализацией `ICharacterController`; он не переписан с нуля. К нему подключён `KAVSKCCFirstPersonInput`.

Локальный FPS игрок создаётся в runtime bootstrap-ом: `CapsuleCollider` + `KinematicCharacterMotor` + штатный controller + Input System bridge. На нём нет Rigidbody и Unity CharacterController. Main Camera становится дочерней `First Person View`; third-person модели пока нет. Отдельный player prefab для текущего одиночного FPS-потока не требуется.

Точку появления выбирает `KavsMenuWorldPreview` для seed мира. `WorldSettings` сохраняет seed, XYZ и yaw. Bootstrap восстанавливает сохранённую позицию, ждёт готовый TerrainCollider и только затем активирует игрока; новую случайную позицию в GameWorld не выбирает.

`Examples`, `Walkthrough` и Starter Assets не восстанавливались. См. [KCC architecture](Character/KCC_ARCHITECTURE.md).

### Compatibility bridge

`KAVSCharacterContract.cs` временно объявляет legacy namespace/type contract, на который ссылаются неизменённые Audio/Water modules. Абстрактный `FirstPersonController` не является рабочим контроллером и не должен добавляться на GameObject. Он существует только для компиляции текущих связей.

Это временный долг, а не целевой дизайн: `KAVSPlayerAudio` по-прежнему требует Unity `CharacterController`, а `KAVSWaterInteractor` использует legacy movement contract. Для подключения этих consumers к уже существующему KCC player нужно отдельно согласовать и выполнить decoupling от `CharacterController`/StarterAssets-подобного API. Их код не менялся.

## Vendor assets

### KCC

`Assets/KinematicCharacterController/Core/` — стороннее ядро Kinematic Character Controller. Оно предоставляет capsule motor и интерфейс обратных вызовов, но не игровое управление. В текущем tree сохранены Core runtime/editor scripts и документация; демонстрационные контроллеры и сцены удалены.

Точная версия локального source copy не закреплена в `Packages/manifest.json` или отдельном lock-файле; не считать номер версии подтверждённым до сравнения с исходным asset archive.

### ShoreLine

`Assets/HardArtcore/ShoreLine/` — интегрированная сторонняя система воды. В дереве присутствуют Runtime, Editor, Materials, Textures, Props, Demo и документация поставщика. KAVS использует её water surface/render feature/wave infrastructure.

Root-файл ShoreLine .unitypackage используется `Assets/Editor/KavsShoreLinePackageInstaller.cs`, если папка `Assets/HardArtcore/ShoreLine/Runtime` отсутствует. Это не случайный архив. Удалять его или vendor Demo можно только после изменения и проверки import/recovery workflow.

## Art и материалы

- `Assets/Game/Art/Terrain/Island/` — исходные Terrain Albedo.
- `Assets/Game/Art/Terrain/Library/` — библиотека дополнительных/вариантных исходников.
- `Assets/Game/World/Terrain/Materials/` — импортированные Unity material assets и их карты.
- `Tools/MaterialMaker/KAVS_Terrain_PBR/` — поддерживаемые Material Maker graphs.
- `Tools/MaterialGeneration/` — генератор и curated candidate set; его PNG artifacts не автоматически интегрируются в игру.
- Корневые `.ptex` — сохранённые графы/эксперименты, не runtime assets. Их назначение следует выяснить до удаления.

Runtime Terrain использует пять слоёв в фиксированном порядке: `GRAS`, `SOIL`, `LIMESTONE`, `SAND`, `SNOW`. Bright/dark grass объединены в GRAS; dry/lowland soil — в SOIL; Granite не является отдельным runtime layer. См. `Terrain/TERRAIN_MATERIALS.md`.

## Дизайн, документация и тесты

- `Design/Stitch/` — UI-макеты и дизайн-система; это не runtime UI.
- `Documentation/` — актуальная архитектура, спецификации, reference notes и датированные аудиты.
- `Harness/` — внешний .NET harness со stubs. Он тестирует только выбранные алгоритмы и не заменяет Unity Test Framework, Editor compile или Play Mode.
- `Packages/` и `ProjectSettings/` — Unity dependencies и конфигурация проекта.

## Правила удаления

1. Проверьте GUID-ссылки в сценах, префабах, материалах, Terrain layers и ScriptableObjects.
2. Проверьте динамическую загрузку через Resources, AssetDatabase, package installer и код.
3. Проверьте vendor dependencies, build settings и package manifest.
4. Перемещайте Unity asset вместе с `.meta`, сохраняя GUID.
5. Не удаляйте vendor-ассеты без проверки лицензии и условий повторного импорта.
6. Не смешивайте удаление runtime-системы с чисткой документации или tools в одном необратимом шаге.
