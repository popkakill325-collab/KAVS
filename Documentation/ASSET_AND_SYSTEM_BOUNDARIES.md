# Границы ассетов и систем

Документ описывает ownership и runtime-связи интегрированного состояния проекта. Имена рабочих веток не являются частью архитектуры; перед изменением сверяйте описание с кодом и commit SHA.

## Игровой runtime

- `Assets/Game/World/KavsGameWorldBootstrap.cs` восстанавливает seed/spawn, ждёт готовый TerrainCollider и создаёт runtime KCC FPS player.
- `Assets/KinematicCharacterController/` содержит KCC Core и используемый `ExampleCharacterController`; `Assets/Game/Input/KAVSKCCFirstPersonInput.cs` передаёт ему Player action map.
- Локальный игрок использует `CapsuleCollider` + `KinematicCharacterMotor`. Rigidbody и Unity CharacterController на игроке нет.
- `Assets/Game/World/Terrain/Runtime/` владеет Unity Terrain, WorldField/WorldNoise, heightmap/alphamap, Jobs/Burst, стримингом, Terrain colliders и размещением окружения.
- `Assets/Game/World/Grass/Runtime/` — KAVS streaming adapter и Burst point generation; vendor `PointGrassRenderer` владеет blade meshes, Shader Graph, GPU instancing, wind и displacement.
- `Assets/Game/World/Trees/Runtime/` содержит генератор, данные, kit и LOD-подготовку деревьев. `Trees/Chopping/Runtime/` содержит рубку, распад на брёвна/пень, debris и пул экземпляров. `InfiniteTerrain` передаёт деревьям deterministic spawn records и управляет жизненным циклом чанков.
- `Assets/Game/World/Water/Runtime/` содержит KAVS water interaction, underwater camera effects, stamps, buoyancy и calm-water body. Базовые WaterSurface, Render Feature и wave infrastructure находятся в ShoreLine.
- `Assets/Game/Audio/` содержит runtime audio library, пространственные emitters и Editor builder. Наземные шаги используют KCC grounding и Terrain alphamap; WaterInteractor передаёт шаги, wading и splash события в ту же библиотеку.
- `Assets/Game/UI/` содержит UI Toolkit menu и world preview; `Assets/Editor/` — Play Mode bootstrap и ShoreLine package installer.

## Персонаж, вода и звук

KCC — единственный владелец движения персонажа. `ExampleCharacterController.UpdateVelocity` получает рассчитанное `KAVSWaterInteractor.GetMovementAcceleration` и интегрирует ускорение один раз в velocity callback. WaterInteractor не двигает игрока самостоятельно и не добавляет Rigidbody/Unity CharacterController.

`KavsGameWorldBootstrap` устанавливает WaterInteractor и PlayerAudio на runtime player. WaterInteractor также обслуживает визуальные stamps для движущихся Rigidbody и buoyancy objects; их физическая плавучесть остаётся в `KAVSBuoyancyBody`.

Отдельное управление плаванием (вертикальный input и специализированная swim locomotion) пока не реализовано. Физические параметры воды, wading, шаги и splash требуют Play Mode проверки; наличие исходного кода само по себе не подтверждает игровое ощущение.

## Vendor assets и восстановление

### Kinematic Character Controller

`Assets/KinematicCharacterController/Core/` — стороннее ядро KCC. Оно предоставляет motor и callback interfaces, но не игровое управление. Локальный controller использует сохранённый исходник KCC; vendor Core не обновлять автоматически. Точная версия исходной копии не закреплена в Package Manager manifest.

### ShoreLine

`Assets/HardArtcore/ShoreLine/` — интегрированная сторонняя система воды. Сохранять её Runtime, Editor, Materials, Textures, Props, Demo и документацию, пока не проверены зависимости и лицензия.

Архив `Tools/Packages/ShoreLine/ShoreLine_Stylized_Water_URP_6000.0.84f1.unitypackage` используется `Assets/Editor/KavsShoreLinePackageInstaller.cs` для восстановления пакета, если интегрированная папка Runtime отсутствует. Это не мусорный архив.

### Point Grass Renderer

`Assets/ThirdParty/PointGrassRenderer/` — активный vendor rendering backend для травы. KAVS использует исходные meshes/materials/Shader Graph, PointGrassWind и displacement; `Assets/Game/World/Grass/Runtime/` содержит адаптер стриминга и Burst generation. Не переносить vendor code в KAVS namespace и не менять исходные GUID. Совместимость Unity 6 / URP 17.7, Play Mode и GPU performance требуют отдельной проверки. См. `Documentation/ThirdParty/POINT_GRASS_RENDERER.md`.

### Free Interactive Water - URP

`Assets/ThirdParty/Vefects/FreeInteractiveWater/` — изолированный vendor-пакет Vefects (Product ID 453944). Его VFX runtime, Demo и _ Extra сохранены отдельно от текущей системы. Он не подключён к KAVS bootstrap, KCC, `Assets/Game/World/Water/` или ShoreLine. Требует Unity 6000.0.23f1+, URP 17, включённый Render Graph, выключенный Compatibility Mode, Depth Texture и Opaque Texture; см. `Documentation/ThirdParty/FREE_INTERACTIVE_WATER_URP.md`. Не использовать как замену активной воды без отдельного интеграционного и performance review.

### Wind VFX - URP

`Assets/ThirdParty/Vefects/WindVFX/` — отдельный vendor-пакет Vefects (Product ID 398182; импортная метаинформация указывает packageVersion `1.0`). Внутри сохранены Demo, материалы, меши, particle prefabs, shaders, textures, шесть SFX WAV и дополнительные PDF. В импорте есть demo helper `Demo_TurningAround.cs`; это не контроллер глобального ветра и не готовая интеграция sway для KAVS Grass/Trees.

Wind VFX и Free Interactive Water имеют разные Product ID (`398182` и `453944`) и должны оставаться в отдельных папках, даже несмотря на общего поставщика. Пакет Wind VFX не подключён к KAVS runtime, не меняет `Assets/Game/World/Grass/`, `Assets/Game/World/Trees/`, `Assets/Game/World/Water/`, ShoreLine или Package Manager. См. `Documentation/ThirdParty/WIND_VFX_URP.md`.

## Art, материалы и инструменты

- `Assets/Game/Art/Terrain/Island/` — исходные Terrain Albedo.
- `Assets/Game/Art/Terrain/Library/` — библиотека дополнительных и вариантных исходников.
- `Assets/Game/World/Terrain/Materials/` — импортированные Unity materials и их карты.
- `Tools/MaterialMaker/KAVS_Terrain_PBR/` — поддерживаемые Material Maker graphs (`.ptex`).
- `Tools/MaterialGeneration/` — поддерживаемый скрипт и curated candidate set; его output не подключается в Unity автоматически.
- Runtime Terrain использует пять слоёв в фиксированном порядке: `GRAS`, `SOIL`, `LIMESTONE`, `SAND`, `SNOW`. Granite не является отдельным runtime layer.

## Документация и проверки

- `Documentation/` — актуальная архитектура, спецификации, reference notes и датированные аудиты. Датированные документы сохраняют исторические факты; актуальное состояние фиксируется follow-up.
- `Harness/` — внешний .NET harness со stubs. Он проверяет выбранные детерминированные алгоритмы, но не исполняет реальную логику Grass/Tree, Unity Physics, Burst, URP или GPU.
- `Packages/` и `ProjectSettings/` — зависимости и конфигурация Unity.
- `Design/Stitch/` — UI-макеты и дизайн-система; это не runtime UI.

## Правила удаления

1. Проверять GUID-ссылки из сцен, префабов, материалов, Terrain layers и ScriptableObjects.
2. Проверять динамическую загрузку через Resources, AssetDatabase, package installer и код.
3. Проверять asmdef references, build settings и package manifest/lock.
4. Unity assets перемещать вместе с `.meta`, сохраняя GUID.
5. Не удалять vendor-ассеты без проверки лицензии и условий повторного импорта.
6. Не удалять экспериментальные graphs и исходники, пока не доказано, что они не нужны для поддерживаемого authoring/recovery workflow.
