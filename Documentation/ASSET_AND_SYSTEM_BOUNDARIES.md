# Границы ассетов и систем

Документ фиксирует фактическое владение содержимым в текущем дереве KAVS.

## Проектный код

- Assets/Game/World/Terrain/Runtime/ — Unity Terrain, WorldField/WorldNoise, высоты и alphamap, стриминг чанков, Jobs/Burst, Terrain colliders и процедурные props.
- Assets/Game/World/Terrain/Editor/ — настройка Terrain и редакторские инструменты.
- Assets/Game/World/Terrain/Materials/ и Shaders/ — проектные материалы и шейдеры Terrain/props.
- Assets/Game/World/KavsGameWorldBootstrap.cs — применение настроек мира из меню, подготовка игрока и запуск стриминга.
- Assets/Game/World/KavsGraphicsSettings.cs — графические пресеты и применение runtime-настроек.
- Assets/Game/World/Water/Runtime/ — KAVS underwater controller, water FX/interactor, buoyancy и calm-water body.
- Assets/Game/World/Water/Shaders/ — KAVS caustics, droplets и water stamps.
- Assets/Game/Input/, Assets/Game/UI/, Assets/Game/Scenes/ — input actions, UI Toolkit меню/preview и игровые сцены.

## Vendor assets

### ShoreLine

Assets/HardArtcore/ShoreLine/ — интегрированная сторонняя система воды. В дереве присутствуют Runtime, Editor, Materials, Textures, Props, Demo и документация поставщика. KAVS использует её water surface/render feature/wave infrastructure, поверх которой работают собственные компоненты и настройки.

Root-файл ShoreLine .unitypackage используется Assets/Editor/KavsShoreLinePackageInstaller.cs, если папка Assets/HardArtcore/ShoreLine/Runtime отсутствует. Это не случайный архив. Удалять его или vendor Demo можно только после изменения и проверки import/recovery workflow.

### Starter Assets

Assets/Starter Assets/Runtime/ содержит используемые player controllers, общие компоненты ввода для клавиатуры, мыши и геймпада, а также ресурсы персонажа. Проверяйте сцены и сериализованные ссылки до удаления vendor assets.

## Art и материалы

- Assets/Game/Art/Terrain/Island/ — исходные Terrain Albedo.
- Assets/Game/Art/Terrain/Library/ — библиотека дополнительных/вариантных исходников.
- Assets/Game/World/Terrain/Materials/ — импортированные Unity material assets и их карты.
- Tools/MaterialMaker/KAVS_Terrain_PBR/ — поддерживаемые Material Maker graphs.
- Tools/MaterialGeneration/ — генератор и curated candidate set; его PNG artifacts не автоматически интегрируются в игру.
- Корневые .ptex — сохранённые графы/эксперименты, не runtime assets. Их назначение следует выяснить до удаления.

В текущем runtime Terrain palette имеет пять слоёв в фиксированном порядке: GRAS, SOIL, LIMESTONE, SAND и SNOW. Bright/dark grass объединены в GRAS; dry/lowland soil — в SOIL; coastal/underwater sand — в SAND. Granite не является отдельным runtime Terrain layer. См. Terrain/TERRAIN_MATERIALS.md.

## Дизайн, документация и тесты

- Design/Stitch/ — UI-макеты и дизайн-система; это не runtime UI.
- Documentation/ — актуальная архитектура, спецификации, reference notes и датированные аудиты.
- Harness/ — внешний .NET harness со stubs. Он тестирует только выбранные алгоритмы и не заменяет Unity Test Framework, Editor compile или Play Mode.
- Packages/ и ProjectSettings/ — Unity dependencies и конфигурация проекта.

## Правила удаления

1. Проверьте GUID-ссылки в сценах, префабах, материалах, Terrain layers и ScriptableObjects.
2. Проверьте динамическую загрузку через Resources, AssetDatabase, package installer и код.
3. Проверьте vendor dependencies, build settings и редакторские workflows.
4. Перемещайте Unity asset вместе с .meta, сохраняя GUID.
5. Не удаляйте файлы поставщика без проверки лицензии и условий повторного импорта.
6. Не смешивайте удаление runtime-системы с чисткой документации или tools в одном необратимом шаге.
