# Point Grass Renderer — миграция травы KAVS

**Дата:** 2027-01-02  
**Рабочая ветка:** `work/point-grass-renderer-integration-2027-01-02`  
**База:** `main` на `23bcca2a1d68854c5d9270dba0af338e8fe77245`  
**Статус:** интеграция исходного renderer path выполнена в коде; Unity Editor/Play Mode и GPU-профиль ещё не проверены.

## Цель

Заменить прежнюю KAVS-геометрию кустов и шейдер на визуальную систему Point Grass Renderer (Micah Wilder, Asset Store ID 207854, v1.1.0). Используются оригинальные меши травинок, материалы, Shader Graph, процедурный ветер и displacement. Не создаётся второй независимый world streamer: жизненный цикл остаётся привязан к активным Terrain chunks из `InfiniteTerrain`.

## Runtime ownership

**KAVS владеет:**
- выбором активного Terrain chunk и порядком загрузки по расстоянию до камеры;
- детерминированным seed для каждого chunk;
- чтением Terrain heightmap и alphamap;
- маской слоя GRAS и фильтрацией по уклону;
- преобразованием sampled terrain colours в vendor `MeshPoint` data;
- созданием/удалением renderer children при streaming, смене мира и graphics preset;
- подключением общей KAVS ground texture и player target.

**Point Grass Renderer владеет:**
- blade meshes и их пропорциями;
- материалами и Shader Graph shading;
- процедурным GPU instancing через ComputeBuffer;
- vertex deformation и wind;
- объектным displacement через `PointGrassDisplacementManager` / `PointGrassDisplacer`.

KAVS job пишет исходную раскладку vendor `PointGrassCommon.MeshPoint`: position, normal, color и extraData. Stride контракта — 56 байт. Вендорный shader graph не переписывается. Vendor integration также устраняет per-frame LINQ/ToArray allocation в displacement manager и восьмиугольный temporary bounds array из каждого renderer LateUpdate.

## Активные ресурсы профиля

Профиль: `Assets/Game/World/Grass/Resources/KAVSPointGrassProfile.asset`.

Используются две исходные модели из `PointGrass_EXAMPLE_Models.fbx`:
- основная модель: вес 1.0;
- редкая дополнительная модель: вес 0.025.

Используются исходные sample materials:
- `PGDemo_MeshBlades_Coloured.mat`;
- `PGDemo_MeshBlades.mat`.

Начальные параметры взяты из sample scene Point Grass Renderer:
- целевая плотность 10 точек/м² на полностью покрытой горизонтальной поверхности;
- candidate buffer рассчитывается с запасом `1 / minimumUpDot`, а вероятность приёма компенсирует уклон — это приближает распределение по реальной площади, как в Terrain path vendor-пака;
- density cutoff 0.25;
- минимальный dot нормали к Up 0.70;
- length mapping 0.3104456–1.0;
- профиль wind: scale 0.25, noise range (-0.45, 1), direction (0.35, -0.1, 0.75), scroll (0.75, -0.1, 0.25).

Это базовые значения для первого визуального сравнения, а не утверждённые финальные параметры арт-настройки.

## Streaming и LOD

Один активный Terrain chunk (64 × 64 м по текущей конфигурации мира) получает свой PointGrassRenderer child. Job строит точки в локальных координатах chunk и публикует только готовый результат, если TerrainData всё ещё соответствует тому же chunk. При двух mesh variants активный chunk обычно создаёт до двух instanced draw submissions — по одному на mesh buffer; это заметно меньше старой схемы с 16 отдельными 16-метровыми blade tiles на каждый Terrain chunk, но фактическое количество в кадре зависит от видимых/загруженных чанков.

Graphics preset задаёт радиус 28 / 40 / 55 / 75 м и density multiplier 0.5 / 0.7 / 1.0 / 1.15. По мере удаления KAVS снижает `pointLODFactor` renderer с 1.0 до 0.18, затем удаляет чанк за пределами unload hysteresis.

**Важно:** `pointLODFactor` — это уменьшение числа инстансов по детерминированному префиксу буфера, а не отдельная цепочка геометрических LOD-мешей. Вызовы отрисовки также не являются глобально единым draw call: пакет выдаёт renderer draw по каждому mesh buffer каждого активного Terrain chunk. Draw calls, GPU time и triangle count нужно измерить в Frame Debugger / Profiler.

## Player displacement и ветер

KAVS использует `PointGrassWind` с параметрами из профиля. `PointGrassDisplacementManager` хранит один общий buffer до 32 объектов. KAVS добавляет grounded player displacer с радиусом 0.8 м и силой 0.9; при подъёме игрока выше 2.6 м над землёй сила обнуляется.

Вендорный displacement manager оптимизирован так, чтобы обновлять reusable ObjectData array вместо LINQ/ToArray allocation каждый кадр. `PointGrassDisplacer` теперь отписывается от pending initialization callback, если отключён до появления менеджера.

## Удалённая реализация

Удалён старый `Assets/Game/World/Grass/Resources/KAVSGrass.shader` и его .meta. `KavsGrassJob.cs` больше не создаёт KAVS `GrassInstance` кусты; теперь он выдаёт vendor `MeshPoint`.

`InfiniteTerrain.PumpGrass` сохраняет прежний контракт планирования: `PendingJobCount`, `TryScheduleNext`, `TryApplyNext`. Система не обходит общие лимиты job/application budget Terrain.

## Функции, не перенесённые в этой итерации

Старая KAVS реализация содержала собственные flowers, ручной mow/cut, regrowth timestamps и footprints trail. Вендорный renderer сам по себе этих gameplay систем не предоставляет; в этой первой замене они отключены и **не считаются реализованными**. Поиск по репозиторию не выявил внешних runtime вызовов `KavsGrass.Cut`; debug mow был локальным тестовым вводом. Возвращать покос, цветы или следы следует отдельным слоем поверх нового vendor renderer, не модифицируя его Shader Graph без необходимости.

## Проверка и ограничения

На момент этого изменения выполнены GitHub source inspections и статические проверки структуры кода. Это **не подтверждает**:
- успешную компиляцию исходников в Unity 6000.7.0f1;
- успешную генерацию Shader Graph на URP 17.7.0;
- корректное чтение импортированных FBX/LFS assets;
- отсутствие ошибок в Play Mode;
- фактический visual parity с vendor sample scene;
- число треугольников, draw calls, CPU/GPU time или FPS.

Asset Store listing указывает Point Grass Renderer 1.1.0 (последнее обновление 27 Dec 2021) и URP 10.2.2+; поддержка текущего Unity 6 / URP 17.7.0 не считается подтверждённой до Unity Editor compile/run. После clone нужно выполнить `git lfs pull`, иначе меши, текстуры и PDF могут оставаться LFS pointer-файлами.

## Приёмка в Unity

1. Выполнить `git lfs pull`, открыть проект Unity 6000.7.0f1 и дождаться полной перекомпиляции/import.
2. Убедиться, что нет shader graph, asmdef, Missing Script или GraphicsBuffer ошибок.
3. Открыть GameWorld на стабильном seed и проверить плотность, форму пучков, цвет, освещение и нижние участки рельефа.
4. Проверить ветер в покое и порывах, а также displacement от стоящего/движущегося игрока и отсутствие деформации в воздухе.
5. Пересечь Terrain chunk boundaries в обоих направлениях; проверить создание/удаление child renderers, отсутствие чёрных/пустых чанков и утечек буферов.
6. Повторить на graphics presets 0–3 и проверить плавное разрежение без жёсткого кольца.
7. Снять одинаковый camera path в Profiler/Frame Debugger: triangles, vertices, draw calls, SetPass, CPU main/render thread, GPU time, allocations и ComputeBuffer memory. Сравнить с прежней системой на том же seed и preset.

До выполнения этой приёмки интеграция считается code-complete candidate, но не визуально/производительно принятой.
