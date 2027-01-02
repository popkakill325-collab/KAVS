# Point Grass Renderer — статус интеграции в KAVS

## Расположение и ownership

Vendor source находится в `Assets/ThirdParty/PointGrassRenderer/`. Поставщик: Micah Wilder. Asset Store ID 207854, версия 1.1.0.

Пакет теперь используется как **активный grass rendering backend**:
- оригинальные meshes, sample materials и Shader Graph остаются в vendor-папке;
- `PointGrassRenderer` по-прежнему отвечает за GPU procedural instancing, wind vertex deformation и vendor shading;
- `PointGrassWind`, `PointGrassDisplacementManager` и `PointGrassDisplacer` используются runtime;
- KAVS не переносит vendor code в игровой namespace.

Адаптер KAVS находится в `Assets/Game/World/Grass/Runtime/`:
- `KavsGrass.cs` — стриминг, lifecycle, профиль procedural Flat material и подключение player displacement;
- `KavsGrassJob.cs` — Burst generation vendor `MeshPoint` records;
- `KavsPointGrassProfile.cs` — ссылка на procedural Flat material и настройки плотности / ширины;
- `Resources/KAVSPointGrassProfile.asset` — ссылка на `PGDemo_Blade.mat`, плотность и художественные настройки.

## Как работает интеграция

`InfiniteTerrain.PumpGrass` продолжает управлять job/application budget. `KavsGrass` выбирает ближайшие полностью активные 64 м Terrain chunks, берёт heightmap + alphamap и строит deterministic point buffer через Burst. Результат загружается в vendor `PointGrassRenderer` в формате 56-byte `MeshPoint`. Для каждого Terrain chunk создаётся отдельный renderer child, который владеет GPU buffer этого chunk. Активный path — один procedural Flat blade и один draw submission на renderer.

Покрытие фильтруется по Terrain GRAS alphamap и уклону. Vendor Shader Graph, procedural Flat blade generation, wind path и исходный `PGDemo_Blade.mat` не переписаны. Runtime material — копия `PGDemo_Blade.mat` с KAVS root/tip/subsurface colors. `MeshPoint.extraData.z` задаёт длину травинки, `extraData.w` — random value; `MeshPoint.color` остаётся белым.

## Изменения vendor source

Небольшие интеграционные изменения остаются внутри vendor-папки:
- `PointGrassRenderer.cs` получил внешний `NativeArray<MeshPoint>` input: для текущего Flat path он создаёт один point buffer и использует vendor-generated `grassMeshFlat`; прежний external Mesh API сохранён;
- его оригинальная scene-driven Terrain/Mesh distribution остаётся доступной для sample scenes;
- `PointGrassDisplacementManager` обновляет reusable data array без per-frame LINQ/ToArray allocation;
- `PointGrassDisplacer` отписывается от отложенной инициализации при disable;
- `PointGrassRenderer.TransformBounds` преобразует AABB аналитически без временного массива восьми углов в каждом `LateUpdate`;
- внешняя загрузка ComputeBuffer записывает буфер в owned array до `SetData`, чтобы catch-path освобождал и буфер при исключении.

Не менять Shader Graph, subgraphs, исходные FBX, vendor materials и GUID без отдельного обоснования.

## Совместимость

Asset Store listing указывает Unity 2020.2.2 / URP 10.2.2+ и v1.1.0 (обновлено 27 декабря 2021 года). KAVS использует Unity 6000.7.0f1 / URP 17.7.0. Совместимость нельзя считать vendor-certified. Требуется Unity Editor compile, sample scene, GameWorld Play Mode и GPU profiling.

Runtime asmdef ссылается на `Unity.Collections`, потому что внешний API принимает `NativeArray<MeshPoint>`. Сборка Unity должна подтвердить корректность этого assembly reference.

## Git LFS

После clone обязательно выполнить `git lfs pull`: FBX-модели, текстуры и документация поставляются через LFS. Текстовый LFS pointer не является импортируемой моделью.

## Статус проверки

- [x] Сохранены vendor folder, GUIDs и исходный Shader Graph.
- [x] Создан KAVS runtime profile.
- [x] Добавлен KAVS Burst point-generation path.
- [x] KAVS streaming подключён к vendor renderer.
- [x] Vendor wind и player displacement подключены.
- [x] Старый KAVSGrass shader удалён.
- [ ] Unity Editor compile подтверждён.
- [ ] GameWorld visual acceptance подтверждён.
- [ ] LOD / chunk boundary streaming проверены в Play Mode.
- [ ] CPU/GPU Profiler и Frame Debugger A/B проведены.

Историю и ограничения миграции см. в `Documentation/World/KAVS_POINT_GRASS_MIGRATION_2027-01-02.md`.


## Историческая художественно-производительная итерация 2 (MeshBlades; заменена итерацией 3)

- Profile density: 16 точек/м²; multipliers пресетов 0.5 / 0.7 / 1.0 / 1.15; density cutoff 0.18.
- Второй mesh/material variant убран из profile до проверки submesh preview. Это предотвращает его появление в травяном поле, пока нежелательный силуэт не подтверждён как отдельный asset. Утверждать, что конкретный fileID точно является ромашкой, нельзя до импорта FBX в Unity.
- Активный runtime material — vendor `PGDemo_MeshBlades_Brightened.mat` с включённым `Use Ground Colour`; KAVS назначает GRAS diffuse texture в `_GroundTex`.
- Runtime material copy получает root/tip/subsurface colors и `TopBright` из `KAVSPointGrassProfile`. Vendor material/Shader Graph asset остаётся неизменённым.
- `KavsGrassJob` записывает белый цвет точки. CPU ground-texture cache, per-point texture sampling, `ReadPixels` и `AsyncGPUReadback` отсутствуют; ground colour формируется оригинальным Shader Graph на GPU.
- InfiniteTerrain.PumpGrass выполняет максимум одну тяжёлую grass main-thread операцию за кадр: Terrain read/schedule или GPU ComputeBuffer upload; они не объединяются в одном кадре.
- Profiler markers `KAVS.PointGrass.ReadHeights`, `ReadAlphamaps`, `CopyTerrainInputs`, `PointGrassRenderer.ExternalBufferUpload` и `PointGrassRenderer.Draw` позволяют локализовать main-thread / draw submission cost.
- Coverage fade начинается с 78% радиуса; оставшиеся blades слегка расширяются до 1.14. Это distance density/width LOD, не geometry LOD.

**Не подтверждено:** Unity 6000.7/URP 17.7 compile, actual mesh silhouette, visual color under GameWorld lighting, geometric LOD, frame time and GPU cost.


## Активная художественная итерация 3 — PGDemo_Blade / Flat

Предыдущие описания mesh-пучков выше относятся к итерации 1–2 и больше не описывают активный профиль. Текущий runtime использует:

- `BladeType.Flat` и procedural geometry, созданную оригинальным `PointGrassCommon.GenerateGrassMeshes()`;
- исходный vendor material `PGDemo_Blade.mat` (не MeshBlades и не Brightened);
- один `ComputeBuffer<MeshPoint>` на Terrain chunk, без FBX mesh array и разделения точек на варианты;
- базовую плотность 64 точки/м²; preset multipliers 0.5 / 0.7 / 1.0 / 1.15 дают 32 / 44.8 / 64 / 73.6 точки/м²;
- ширину 1.15× от исходного `PGDemo_Blade._Width`; distance width fade до 1.14× от этой базовой ширины;
- меньший deterministic jitter (0.001 UV), потому что прежний 0.012 UV сдвигал точки до 38.4 см на ось в 64-метровом chunk и мог формировать визуальные пустоты.

KAVS Burst job, streaming, GRAS alphamap filter, terrain slope filter, vendor wind and player displacement остаются подключёнными. Unity Editor visual/performance verification is still pending. Плотность повышена намеренно; оптимизировать следует после измерения реального кадра, не возвращая редкую геометрию как средство скрыть нагрузку.
