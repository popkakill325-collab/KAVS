# Point Grass Renderer — миграция травы KAVS

**Дата:** 2027-01-02  
**Рабочая ветка:** `work/point-grass-renderer-integration-2027-01-02`  
**База:** `main` на `23bcca2a1d68854c5d9270dba0af338e8fe77245`  
**Статус:** текущая художественно-производительная итерация внесена в код; Unity Editor/Play Mode и GPU-профиль ещё не проверены. Ветка содержит source-level изменения, но не считается визуально принятой.

## Цель

Заменить прежнюю KAVS-геометрию кустов и шейдер на визуальную систему Point Grass Renderer (Micah Wilder, Asset Store ID 207854, v1.1.0). Используются оригинальные меши травинок, материалы, Shader Graph, процедурный ветер и displacement. Не создаётся второй независимый world streamer: жизненный цикл остаётся привязан к активным Terrain chunks из `InfiniteTerrain`.

## Runtime ownership

**KAVS владеет:**
- выбором активного Terrain chunk и порядком загрузки по расстоянию до камеры;
- детерминированным seed для каждого chunk;
- чтением Terrain heightmap и alphamap;
- маской слоя GRAS и фильтрацией по уклону;
- записью vendor `MeshPoint` data; цвет точки остаётся белым, а выборку GRAS albedo выполняет исходный Shader Graph на GPU;
- созданием/удалением renderer children при streaming, смене мира и graphics preset;
- подключением общей KAVS ground texture и player target.

**Point Grass Renderer владеет:**
- blade meshes и их пропорциями;
- материалами и Shader Graph shading;
- процедурным GPU instancing через ComputeBuffer;
- vertex deformation и wind;
- объектным displacement через `PointGrassDisplacementManager` / `PointGrassDisplacer`.

KAVS job пишет исходную раскладку vendor `PointGrassCommon.MeshPoint`: position, normal, color и extraData. Stride контракта — 56 байт. `extraData.xy` содержит GRAS TerrainLayer UV: `localXZ / tileSize + tileOffset`. Vendor `PG_VertexCommon.Mesh_UV` передаёт их в `PG_SampleAlbedo.Ground_UV`; `color` оставлен белым, поскольку активный Brightened material использует Ground Colour, а не Blade Colour. Масштаб и смещение совпадают с Unity TerrainLayer. Вендорный Shader Graph не переписывается. Vendor integration также устраняет per-frame LINQ/ToArray allocation в displacement manager и временный массив восьми углов в каждом renderer LateUpdate.

## Активные ресурсы профиля

Профиль: `Assets/Game/World/Grass/Resources/KAVSPointGrassProfile.asset`.

Активен один основной mesh из `PointGrass_EXAMPLE_Models.fbx` и исходный `PGDemo_MeshBlades_Brightened.mat`. У этого sample material включён `Use Ground Colour`; KAVS назначает в `_GroundTex` diffuse texture именно GRAS TerrainLayer, поэтому цвет берётся в оригинальном vendor Shader Graph на GPU. Второй mesh/material variant исключён из runtime profile: пользователь отметил нежелательные цветочные силуэты; точное имя и силуэт submesh необходимо подтвердить в Unity после импорта LFS asset. Это также снижает количество draw submissions с двух до одного на Terrain renderer.

Профиль текущей итерации:
- целевая плотность 16 точек/м² на полностью покрытой горизонтальной поверхности (graphics multipliers: 0.5 / 0.7 / 1.0 / 1.15);
- candidate buffer рассчитывается с запасом `1 / minimumUpDot`, а вероятность приёма компенсирует уклон;
- density cutoff 0.18;
- минимальный dot нормали к Up 0.70;
- length mapping 0.3104456–1.0;
- KAVS root/tip/subsurface colors и `_TopBright` задаются на runtime-копии материала; текущий brightened material использует GPU ground-colour path, а его реальный цветовой отклик требуется проверить в GameWorld;
- профиль wind: scale 0.25, noise range (-0.45, 1), direction (0.35, -0.1, 0.75), scroll (0.75, -0.1, 0.25).

Это экспериментальная стартовая арт-настройка для сравнения в GameWorld, а не подтверждённый финальный preset.

## Streaming и LOD

Один активный Terrain chunk (64 × 64 м по текущей конфигурации мира) получает свой PointGrassRenderer child. Job строит точки в локальных координатах chunk и публикует только готовый результат, если TerrainData всё ещё соответствует тому же chunk. Текущий profile имеет один mesh variant и создаёт один instanced draw submission на активный grass chunk; фактическое количество в кадре зависит от видимых/загруженных чанков.

Graphics preset задаёт радиус 28 / 40 / 55 / 75 м и density multiplier 0.5 / 0.7 / 1.0 / 1.15. Полная плотность удерживается до 78% текущего радиуса; затем `pointLODFactor` плавно снижается до нуля к границе unload hysteresis (+16 м). Ширина оставшихся инстансов постепенно повышается максимум до 1.14 через material property block.

**Важно:** это coverage/density LOD, а не геометрические LOD-меши. Дальний mesh с меньшим triangle count ещё не создан. Текущий профиль использует один mesh variant, поэтому на один активный Terrain renderer приходится один instanced draw submission. Рендерер по-прежнему не делает per-instance frustum culling внутри 64-метрового чанка. Draw calls, GPU time и triangle count нужно измерить в Frame Debugger / Profiler.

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


## Итерация 2 — плотность, цвет и streaming hitch reduction

В этой итерации устранены известные source-level причины слабого визуального результата и лишней нагрузки на main thread:

- Второй mesh/material variant отключён из profile. Это осознанное решение против лишнего цветочного силуэта, а не утверждение о подтверждённом имени FBX submesh. После `git lfs pull` нужно проверить импортированные имена/preview обоих submesh и подтвердить, что основной оставшийся mesh — именно нужная трава.
- Плотность поднята с 10 до 16 точек/м²; cutoff опущен с 0.25 до 0.18. На High graphics preset ожидаемая плотность до 16 точек/м², на Ultra — до 18.4 точек/м² на полностью покрытой горизонтальной поверхности.
- `BuildPointGrassTileJob` больше не вычисляет ground colour на CPU. Он пишет `Color.white` в vendor `MeshPoint`; исходный Shader Graph выборочно считывает `_GroundTex` по своим `Ground UV` и `Ground Mask` прямо на GPU.
- Удалены per-chunk CPU color bake, `GetPixelBilinear`, `Texture2D.ReadPixels`, `AsyncGPUReadback` и persistent NativeArray texture cache. Это убирает лишнюю синхронизацию GPU→CPU и повторное вычисление цвета для каждого кандидата.
- Цветовой ответ задаётся runtime-копиями исходного vendor material через `_BottomCol`, `_TopCol`, `_TopBright` и subsurface properties. Исходные vendor materials и Shader Graph не меняются.
- `InfiniteTerrain.PumpGrass` выполняет не более одной тяжёлой grass main-thread операции за кадр: либо Terrain read/schedule нового чанка, либо GPU ComputeBuffer upload готового чанка. Эти действия не совмещаются в одном кадре. Общий миллисекундный бюджет не умеет прерывать отдельный Unity API call; это снижает суммарный пик и делает стриминг плавнее, ценой более постепенной первичной заливки.
- Добавлены отдельные Profiler markers для Terrain readback, managed-to-Native copy, внешнего ComputeBuffer upload и draw submission, чтобы отделить CPU hitch от GPU draw cost.
- Fade density начинается на 78% радиуса (вместо 55%) и использует умеренное расширение оставшихся blades. Это сохраняет визуальную массу дальше от камеры, но не заменяет геометрические LOD.

### Оставшиеся проверки

1. Убедиться в Unity Editor, что выбранный mesh не содержит нежелательных flower silhouettes; при необходимости выбрать правильный FBX submesh по реальному preview, а не по fileID.
2. Проверить, что vendor Shader Graph действительно считывает назначенный KAVS `_GroundTex` и что цвет соответствует GRAS TerrainLayer.
3. Подтвердить оттенок root/tip/subsurface под реальным directional light, SSAO и Bloom в GameWorld. Глобальные SSAO/Bloom параметры не менялись.
4. Создать и визуально сравнить настоящий far geometry LOD с меньшим triangle count. Текущий width/density fade не выдаётся за mesh LOD.
5. Снять Unity Profiler/Frame Debugger A/B на одном seed и camera path: `KAVS.PointGrass.ReadHeights`, `ReadAlphamaps`, `CopyTerrainInputs`, `PointGrassRenderer.ExternalBufferUpload`, `PointGrassRenderer.Draw`, Apply, Render Thread, GPU, triangles, vertices, draw submissions, allocations и ComputeBuffer memory.

Текущая итерация не заявляет подтверждённый FPS/микрофриз fix до реального Unity Play Mode и Profiler capture. `GetHeights` / `GetAlphamaps`, managed-to-Native копирование и `ComputeBuffer.SetData` всё ещё выполняются на main thread; ограничение в один schedule и один apply за кадр уменьшает burstiness, но не гарантирует, что каждый отдельный вызов укладывается в бюджет.


## Итерация 3 — процедурная трава PGDemo_Blade

Эта итерация заменяет предыдущий mesh-пучок на тот же procedural Flat blade path, который поставщик использует в своём preset:

- Активный режим — `BladeType.Flat`; геометрию создаёт `PointGrassCommon.GenerateGrassMeshes()`, а не FBX. Внешний KAVS API теперь передаёт один vendor `MeshPoint` buffer в `PointGrassRenderer` без mesh-splitting.
- Активный исходный материал — `PGDemo_Blade.mat` (GUID `f7bc96225726e0641a6653092cea035f`). Shader Graph и исходный material asset не изменены; runtime создаёт копию и задаёт KAVS root/tip/subsurface цвета от базовых значений оригинального материала.
- Плотность профиля увеличена с 16 до 64 кандидатов на м²; graphics multipliers остаются 0.5 / 0.7 / 1.0 / 1.15, то есть 32 / 44.8 / 64 / 73.6 точек/м² на полностью покрытой горизонтальной поверхности. Допустимый предел профиля — 96 точек/м².
- Ширина задаётся как множитель исходного `_Width` материала. Начальное значение — 1.15× от штатной ширины `PGDemo_Blade`; distance coverage multiplier остаётся максимум 1.14×.
- Исправлен слишком крупный positional jitter в Burst Job: прежние 0.012 UV означали смещение до ±0.384 м по каждой оси на 64-метровом Terrain chunk. Это превышало межточечное расстояние при целевой плотности и могло создавать скопления с оголёнными промежутками. Теперь perturbation уменьшена до 0.001 UV (до ±0.032 м по каждой оси).
- KAVS продолжает фильтровать точки по GRAS alphamap и допустимому уклону. Если в Terrain GRAS-слое нарисованы реальные пустые участки, система по-прежнему оставляет их пустыми.

**Не подтверждено:** Unity Editor compile, реальная плотность и перекрытие листьев под камерой GameWorld, поведение материала/ветра в URP 17.7, CPU/GPU время и память ComputeBuffer. Профиль 64/м² намеренно prioritizes сплошное покрытие; замеры и последующая оптимизация выполняются без снижения качества по умолчанию.
