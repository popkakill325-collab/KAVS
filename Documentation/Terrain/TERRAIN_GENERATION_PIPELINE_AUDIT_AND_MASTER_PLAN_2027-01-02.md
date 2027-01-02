# KAVS — Terrain Generation Pipeline: аудит и мастер-план

**Дата аудита:** 2 января 2027 года  
**Статус:** SOURCE + HARNESS HARDENING; baseline Player build passed before latest shader cleanup; latest source commit has Fast Harness PASS; new Player build, local Editor/Play Mode and Profiler captures remain open  
**Repository:** `popkakill325-collab/KAVS`  
**Audited base:** `main` @ `d3807c7fa1ce9c1dd8a97e2a89b4eb65f53d325f`  
**Unity:** `6000.7.0f1` · **URP:** `17.7.0`  
**Пакеты Jobs/Native containers:** Burst `2.0.0`, Collections `6.7.0`, Mathematics `1.4.0`.

> Это аудит исходников и документации. Он не является Unity Editor/Play Mode проверкой, не доказывает runtime отсутствие утечек и не содержит нового FPS benchmark. Код генератора, разрешения heightmap/alphamap, качество рельефа и игровые настройки в рамках аудита не изменялись.

## 1. Краткое решение

**Не выносить очереди в отдельные классы по одной.** Текущий Terrain Generation — единый staged transaction: два зависимых Jobs, перенос владения NativeArray, создание скрытого Terrain, пакетное применение alphamap, SyncHeightmap и только затем публикация чанка в resident registry.

Следующий технический этап должен сначала укрепить контракт владения и покрытие отказных сценариев. Отдельный `TerrainGenerationPipeline` допустим только после проектирования границы, которая действительно забирает полный lifecycle временного чанка и его буферов. Иначе получится новый класс, который лишь держит List/HashSet, но продолжает зависеть от `InfiniteTerrain` на каждом переходе.

Рекомендованный порядок:
1. Исправить обнаруженный drift проектной документации.
2. Добавить измеримость полного lifecycle и очередей.
3. Закрыть тестовые пробелы по ошибкам, отмене и очистке на промежуточных стадиях.
4. Зафиксировать ownership/state contract.
5. Только затем принять решение о выделении Pipeline и выполнять небольшими коммитами.

## 2. Baseline и проверенные источники

Проверены:
- `Assets/Game/World/Terrain/Runtime/InfiniteTerrain.cs` — `LateUpdate`, scheduling, job completion, alphamap apply, heightmap sync, pool, recycle, `ClearAll`.
- `Assets/Game/World/Terrain/Runtime/ChunkJobs.cs` — `BuildTerrainHeightmapJob`, `BuildTerrainAlphamapJob`, `TerrainJobBuffers` и NativeArray allocation/disposal.
- `Assets/Game/World/Terrain/Runtime/TerrainChunkRegistry.cs` — active chunk dictionary, pooled chunks и защита многокадрового обхода.
- `Harness/Tests/IntegrationTest.cs` и `Harness/README.md` — существующий streaming coverage и границы stub Harness.
- `README.md`, `Documentation/README.md`, `KAVS_PROJECT_OVERVIEW.md`, `PROJECT_STRUCTURE.md`, `UNIFIED_WORLD.md`, `TERRAIN_MATERIALS.md`, `OPTIMIZATION_PLAN.md` и исторические аудиты.
- `.github/workflows/kavs-validation.yml`, `Packages/manifest.json`, `Packages/packages-lock.json`, `ProjectSettings/ProjectVersion.txt`.

CI:
- Run [53301742144](https://github.com/popkakill325-collab/KAVS/actions/runs/53301742144), head `eba76447fc47d914b220391ef5f4e38489afa815`, завершился: Fast Harness = **success**; Full Unity Linux Player = **skipped**.
- Git tree SHA проверенного commit `eba7644` и текущего merge `d3807c7` совпадают: `4e192f162a869e87896c18fb54a134bb2a7c5299`. Следовательно, Harness проверял тот же tracked source/config tree, что находится в текущем `main`.
- Full Player job имеет условие `github.event_name == 'workflow_dispatch'`; обычный push его не запускает. Успешный Harness нельзя выдавать за успешную Unity Player build.
- Root `README.md` и `Harness/README.md` корректно оговаривают, что stubs не подтверждают настоящий TerrainData, Play Mode, Physics, Burst, URP/GPU и производительность.
- GitHub branches API на момент аудита сообщает `main.protected == false`; обязательные status checks не enforced. В рамках аудита настройки GitHub не менялись.

### Последний полный CI baseline — Run #1160

- [Run #1160](https://github.com/popkakill325-collab/KAVS/actions/runs/53314043017), commit `2daa62bf8b0ebab040a80a977d93e99783d38904`, branch `audit/terrain-generation-pipeline-2027-01-02`: **overall success**.
- Unity `6000.7.0f1` Linux x86_64 Player: **Build succeeded**, duration `00:41:42.1885410`, `Warnings: 37`, `Errors: 0`, Player size 383,391,075 bytes.
- Core Terrain Harness: **ALL OK**; Terrain streaming Integration Harness: **ALL OK**; ShoreLine water noise: **ALL PASS**; water-stamp CPU parity: **ALL PASS**.
- Сохранён Unity `Library` cache: `unity-library-Linux-6000.7.0f1-c9c006ff3561aa58d44c7f9d3c130cde2430489e9857330c12cf4d0365f7a46c` (~1.22 GB). Следующий запуск с совместимым ключом должен восстановить cache; точное время повторной сборки не гарантируется.
- Загружен artifact `kavs-unity-harness-validation` (214,779,872 bytes; artifact ID `18473708754`; expiry 2027-01-16): [download](https://github.com/popkakill325-collab/KAVS/actions/runs/53314043017/artifacts/18473708754).
- Build warnings требуют отдельной классификации: устаревшие `DEVELOPMENT_BUILD` директивы в `InfiniteTerrain.cs`, obsolete Android symbols API внутри embedded GameCI Editor code и shader compiler warnings для `KAVS/Terrain Lit Triplanar`, `KAVS/World/Trees/Cards`, `KAVS/World/Trees/Impostor`. Предупреждения XKB/xkbcomp в Linux окружении идут отдельно от Unity Player build summary.
- Сообщение `[KAVS Water] Не найден материал воды` в Integration Harness было ложным: Harness `Resources.Load<T>` всегда возвращал `null`, в то время как `Assets/Game/World/Water/Resources/KAVS_Water_Desktop.mat` присутствует в проекте. Test stub теперь моделирует этот реальный Resource path; production water runtime не меняется.
- **Граница доказательств:** Run #1160 доказывает компиляцию/линковку Player и прохождение этих CPU Harness checks. Он не выполняет настоящий Editor Play Mode, не проверяет визуальную воду/деревья и не является Unity Profiler Timeline capture.

### Follow-up cleanup — commit 5b258497f44440a25f26646638941e2df522ca4f

- В `InfiniteTerrain.cs` profiler-only guards и Conditional logging переведены с deprecated `DEVELOPMENT_BUILD` на `UNITY_INCLUDE_INSTRUMENTATION`. Unity 6000.7 рекомендует этот symbol для instrumentation; `UNITY_ENABLE_CHECKS` остаётся отдельным symbol для safety/assertion paths. Источники: [upgrade guide](https://docs.unity.com/en-us/engine/6000.7/manual/upgrade-guides/upgrade-guide-unity66), [scripting symbol reference](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/conditional-compilation/scripting-symbol-reference).
- В трёх shader-путях устранены неинициализированные output/local paths без изменения текстурных формул, cut thresholds, цветов или ветвления выбора оси. Это правка по compiler warnings Run #1160; их исчезновение должно быть подтверждено повторной Unity Player-компиляцией.
- Harness Resources stub теперь возвращает material для реальных KAVS desktop-water Resource names; добавлен отдельный regression assertion. Production water runtime/asset references не менялись.
- Fast Harness [Run #1161](https://github.com/popkakill325-collab/KAVS/actions/runs/53322117485) на commit `5b258497f44440a25f26646638941e2df522ca4f`: **success**. Новая проверка `Harness resolves the packaged KAVS desktop water material` — PASS; Terrain/Props integration — **ALL OK**; оба Water Harness — **ALL PASS**. Ложное сообщение о ненайденном материале воды больше не появляется в Harness.
- Full Unity job в Run #1161 был **skipped** по штатному workflow condition `workflow_dispatch` на push. Следовательно, latest shader cleanup пока не подтверждён повторной Player-компиляцией. До приёмки нужен ручной Full Unity Validation dispatch на текущем HEAD; затем отдельный Editor Play Mode и четыре Timeline captures.



## 3. Фактический жизненный цикл Terrain chunk

### 3.1 Scheduling и Jobs

1. `PumpJobs` берёт координату из nearest-first `queue`, проверяет resident/pending state и лимиты.
2. `Schedule` получает `TerrainJobBuffers` из пула или создаёт новые `NativeArray` с `Allocator.Persistent`.
3. `BuildTerrainHeightmapJob` пишет нормализованную heightmap.
4. `BuildTerrainAlphamapJob` читает heightmap как `[ReadOnly]` и записывает два массива `float4` для пяти слоёв.
5. Alphamap Job планируется с dependency на `heightHandle`; `PendingJob.handle` хранит конечный `alphaHandle`. Зависимости Job System обеспечивают порядок producer/consumer.
6. Если постановка второй задачи завершается исключением после постановки первой, catch завершает уже поставленную задачу перед возвратом буферов.

### 3.2 Подготовка и передача владения

1. `PumpJobs` проверяет `JobHandle.IsCompleted`; только после этого вызывает `Complete` и `FinishTerrain`.
2. `FinishTerrain` проверяет, что координата всё ещё внутри preload radius и не опубликована.
3. `RentChunk` получает скрытый новый/переиспользованный chunk.
4. Native heightmap копируется в reusable managed `heightsScratch`; вызывается `TerrainData.SetHeightsDelayLOD`.
5. Запись `PendingTerrainApply` добавляется в alphamap queue. С этого момента буферы переданы из `PendingJob` в queued apply record; это отмечено флагом `buffersTransferred`.

### 3.3 Alphamap и синхронизация

1. `PumpTerrainAlphamapApply` применяет карту блоками по `TerrainAlphamapRowsPerBatch = 32` строк.
2. `ApplyTerrainAlphamapBatch` проверяет размер буферов и индекс строки, собирает пять каналов `GRAS/SOIL/LIMESTONE/SAND/SNOW` и вызывает `TerrainData.SetAlphamaps`.
3. После последней строки буферы возвращаются в pool; чанк и координата переводятся в `terrainHeightmapSyncQueue` / `terrainHeightmapSyncSet`.
4. `PumpTerrainHeightmapSync` ограничивает число синхронизаций `maxTerrainHeightmapSyncsPerFrame` (по умолчанию 1).
5. Только после `TerrainData.SyncHeightmap` чанк активируется по текущей видимости, публикуется через `TerrainChunkRegistry.Publish`, получает collider policy и ставится на обновление соседей/Props.

### 3.4 Повторное использование и очистка

- Успешно опубликованный чанк принадлежит `TerrainChunkRegistry`.
- При recycle он удаляется из active и передаётся в registry pool.
- На невалидных/stale путях staging chunk выключается и возвращается в pool либо уничтожается, если GameObject недоступен.
- Ошибки подготовки, alphamap upload и SyncHeightmap приводят к очистке staging chunk/буферов, задержке и постановке координаты на retry.
- `ClearAll` сначала отменяет active scan, завершает pending Terrain/Props jobs, очищает остатки двух staging queues, уничтожает непубликованные/active/pooled chunks и освобождает pools при полном disable.
- При rebuild `ClearAll(false)` сохраняет Terrain buffer pool для повторного использования; при `OnDisable` `ClearAll(true)` освобождает его.

## 4. Инварианты, которые нельзя нарушить

1. **Один владелец буфера.** NativeArray не освобождается, пока его Job/зависимая Job цепочка не завершена; один набор буферов не может одновременно принадлежать двум стадиям.
2. **Один владелец staging chunk.** До публикации временный chunk принадлежит staging transaction; после `Publish` — resident registry; после recycle — chunk pool.
3. **Публикация последняя.** Ни visibility, ни collider, ни внешний читатель не должны считать чанк готовым до height upload, полного alphamap и SyncHeightmap.
4. **Старое поколение не публикуется.** Координата, вышедшая из preload radius или утратившая актуальность при rebuild, должна быть безопасно очищена без повторной публикации.
5. **Backpressure сохраняется.** Staging jobs, alphamap applies, heightmap sync, Props jobs и Grass jobs учитываются общим `TotalPendingJobs`, чтобы производство не обгоняло main-thread application без ограничения.
6. **Unity Terrain API остаётся на основном потоке.** Burst Jobs считают данные; они не должны получать доступ к `TerrainData`, GameObject или компонентам Unity.
7. **Active dictionary не меняется во время сохранённого enumerator.** Правило централизовано в `TerrainChunkRegistry`.
8. **Визуальная и физическая политика не теряется.** Collider включается отдельно от render visibility; preloaded hidden chunk должен быть готов до появления в видимом кольце.

## 5. Подтверждённые сильные стороны текущего кода

### F-01 — Dependency между heightmap и alphamap корректна на уровне scheduling

Alphamap Job принимает heightmap как `[ReadOnly]` и ставится с dependency на `heightHandle`. Это избегает параллельного чтения ещё не готового массива. В normal completion path вызывается `Complete` конечного handle после `IsCompleted`.

### F-02 — Lifetime NativeArray согласован с многофреймовым staging

Буферы выделяются `Allocator.Persistent`, потому что Job и main-thread apply могут жить дольше четырёх кадров: alphamap применяется по частям, heightmap sync отдельная стадия. Не заменять на `Temp`/ `TempJob` без пересмотра lifetime. Unity документирует, что TempJob предназначен для короткого срока и выдаёт предупреждение, если allocation живёт более четырёх кадров; Persistent не имеет такого временного ограничения и должен быть явно освобождён.

### F-03 — Есть backpressure на весь pipeline

`TotalPendingJobs` включает:
- `pending.Count`;
- `propPending.Count`;
- оставшиеся записи alphamap apply queue;
- оставшиеся записи heightmap sync queue;
- pending grass jobs.

Это полезная гарантия: готовые результаты, которые ждут main thread, продолжают занимать общий concurrency budget. Не удалять эти стадии из счётчика при выносе Pipeline.

### F-04 — Ownership transfer частично выражен явно

`FinishTerrain` использует `buffersTransferred` и возвращает буферы в `finally`, если они не переданы в alphamap queue. Каждая стадия содержит собственную обработку stale/error result. Это разумная база, но ownership пока не выражен единой моделью состояния и не покрыт проверками всех исключений.

### F-05 — Unity Terrain API отделён от worker calculations

Height/alphamap calculations выполняются Jobs. `SetHeightsDelayLOD`, `SetAlphamaps`, `SyncHeightmap`, создание Terrain GameObject, collider toggles и `SetNeighbors` вызываются из main-thread pumps/setup. Это разделение нужно сохранить.

## 6. Риски и пробелы — статические наблюдения, не объявленные runtime-баги

### R-01 — Неполное fault-injection покрытие staging transaction (приоритет высокий)

Текущий Integration Harness проверяет нормальный streaming settle, preload, подготовку скрытого чанка, 32-row alphamap upload, синхронизацию до активации, reuse staging buffers, общий apply budget и shutdown cleanup. Отдельный Registry test покрывает mutation guard и pool identity.

Но Harness не воспроизводит управляемый отказ каждой промежуточной стадии. Не хватает проверок:
- **точка между двумя Schedule:** `heightJob.Schedule()` успешно вернул `heightHandle`, флаг `heightScheduled` уже установлен, но `alphaJob.Schedule(..., heightHandle)` ещё не вызван или завершился исключением;
- Terrain chunk выходит из preload radius после завершения Job, но до Finish/apply;
- ошибка/исключение посередине alphamap batches;
- очистка мира после 1–3 успешных batches, но до полного alphamap;
- исключение `SyncHeightmap` и подтверждение retry;
- disable/rebuild, когда записи находятся отдельно в PendingJob, alphamap queue и heightmap sync queue;
- exactly-once return/dispose для каждого набора NativeArray и каждого staging chunk;
- отсутствие duplicate resident coordinates / duplicate pool entries после повторных rebuild.

**Отдельная проверка Schedule failure и completion barrier:** после успешного `heightJob.Schedule()` локальный `heightHandle` уже владеет доступом к буферам; `PendingJob` ещё не создан, а его итоговый `alphaHandle` ещё не установлен. Если `alphaJob.Schedule()` не состоялся, завершать нужно `heightHandle`; если dependent alphamap Job уже успешно запланирован — конечный `alphaHandle`, включающий зависимость height job. Буферы можно вернуть в pool или Dispose только после успешного `Complete(handle)`.

**Не создавать shadow cleanup pool/очередь.** Для P2/P3 достаточно одного явного состояния на существующую запись координаты/буферов — например, `PendingCompletionCleanup` (или эквивалентного `Faulted`) — и небольшого счётчика recovery attempts в этой же записи. Сохранять в ней owning handle, coord и ссылку на buffers. Если немедленный `Complete()` в Schedule-failure path выбросил исключение, запись остаётся в существующем ownership/pending registry с этим состоянием; она не удаляется, не переходит в pool и не ставится на обычный retry. Не добавлять отдельный теневой список, повторный пул, универсальный lease manager или бесконечный retry loop.

Тот же инвариант требуется проверить во всех путях завершения Terrain Jobs, а не только в `Schedule`: текущий `PumpJobs` при исключении из `job.handle.Complete()` возвращает буферы и ставит координату на retry; `ClearAll` также вызывает `ReturnTerrainJobBuffers` из `finally` после попытки Complete. Оба пути должны учитывать fault state и не освобождать/переиспользовать backing NativeArrays, пока completion не подтверждён.

`ClearAll` / `OnDisable` должны обходить те же записи до очистки существующего pending registry: выполнить recovery `Complete()`, учесть число попыток и затем ровно один раз Dispose при полном освобождении (`ClearAll(true)` / disable) либо вернуть в штатный pool при rebuild, который сохраняет pool. Если после ограниченных recovery attempts handle так и не удаётся безопасно разрешить, не вызывать Dispose вслепую: в Development/Editor выдать явную error-диагностику с координатой и состоянием потенциальной утечки. Это аварийный отчёт о неразрешённом lifetime, а не механизм хранения/переиспользования ресурсов. Не терять запись до завершения этой cleanup-попытки.

Harness fault seam должен проверять порядок `Complete(handle) → Return/Dispose(buffers)`, exactly-once release, отсутствие pool insertion/Dispose до успешного completion, отсутствие обычного retry при unresolved fault state и прохождение того же owner record через `ClearAll` / `OnDisable`. Unity API/Jobs stubs не моделируют реальное выполнение worker thread, поэтому critical lifetime cases дополнительно нужны в Unity Editor/Play Mode с реальным Job System и NativeContainer safety checks.

Это test gap, а не доказательство существующей утечки. Следующий кодовый этап не должен начинаться до того, как критичные ветви будут воспроизводимы в Harness и критический job-lifetime сценарий подтверждён в Unity Play Mode.

### R-02 — Синхронный shutdown может создать spike

`ClearAll` вызывает `Complete()` у всех ещё pending Terrain/Props handles в цикле, а затем очищает staging queues. Это правильная safety barrier перед освобождением NativeArray, но при rebuild/disable она может ждать ещё работающие задачи. У `ClearAll` нет отдельного ProfilerMarker; по текущему коду нельзя оценить фактическую задержку. Не делать jobs fire-and-forget и не освобождать память без Complete. Сначала добавить `KAVS.Terrain.ClearAll` / `ClearAll.CompleteJobs` markers и измерить повторный rebuild при активной генерации.

### R-03 — Alphamap batching использует soft time budget, но не общий application counter

`PumpTerrainAlphamapApply` ограничивает работу общим `HasMainThreadWorkBudget()` и блоком 32 строки. Однако его вызовы `SetAlphamaps` не инкрементируют `applicationsThisFrame`, в отличие от completion/apply квот `PumpJobs` и `PumpProps`. Сейчас это не обязательно дефект: общий временной бюджет ограничивает число вызовов по времени, но каждый native API call неделим и может превысить бюджет сам по себе.

На P1 учитывать `applicationsThisFrame` как наблюдаемую telemetry-величину, не меняя её семантику и не используя как новый gate. Отдельно записывать фактическое число `SetAlphamaps` batches и `SyncHeightmap` вызовов за кадр, а также их длительность. **Не увеличивать существующий `applicationsThisFrame` из новых мест и не добавлять count cap на P1**: это изменит распределение работы по кадрам. Решение о квотах принимать только после Timeline, где видны длительность вызовов, количество batches/syncs и их вклад в худшие кадры.

### R-04 — Нет отдельной метрики глубины и возраста стадийных очередей

В коде есть ProfilerMarker для FinishTerrain, SetHeightsDelayLOD, SetAlphamaps, SyncHeightmap и job scheduling/completion. Но статический аудит не нашёл единую картину максимальной длины очередей, возраста старейшего элемента, размера пула и причины stale drop/retry. Это усложняет поиск backpressure bottlenecks. Добавить marker/counters до архитектурной перестройки.

### R-05 — Нет явной защиты владения от двойного возврата буфера

Текущая модель опирается на конкретный owner record и `buffersTransferred`, stage HashSet и последовательность вызовов. Это читаемо при текущем orchestration, но нет общего lease/token/state guard, который отлавливал бы double-return одного `TerrainJobBuffers` или duplicate pool insertion. Не внедрять сложный generic resource manager; сначала добавить лёгкую проверку ownership в debug/test path или сформулировать transfer contract и fault tests. Проверить, требуется ли guard на практике.

### R-06 — Временной бюджет является мягким

`HasMainThreadWorkBudget` проверяется до операций, но не может прервать уже начавшийся `SetAlphamaps`, `SyncHeightmap`, `SetHeightsDelayLOD` или создание Unity Terrain surface. Поэтому 1.5 ms — soft budget, а не жёсткий потолок. Нельзя обещать frame-time <= configured value. Нужен замер отдельных неделимых native calls и худшего frame.

### R-07 — Документальная граница LOD/neighbor queues была неточной

`UNIFIED_WORLD.md` говорил, что очереди перестройки LOD отсутствуют. Реально mesh-LOD geometry/stitching отсутствуют, но в `InfiniteTerrain` есть `terrainLodRefreshQueue` и `terrainNeighborRefreshQueue`, которые откладывают запись Unity Terrain pixel error и `SetNeighbors`. Формулировка исправлена в этом audit commit.

### R-08 — Main branch не защищена на уровне GitHub settings

Branches API на момент аудита вернул `protected: false`; required status checks не enforced. Это governance risk, не source defect. Не менялось в этой задаче; защита и ruleset — отдельное явное действие с соответствующими GitHub permissions.

## 7. Модель памяти и очередей

Размер Terrain staging allocations при текущих параметрах:
- heights: 65 × 65 × 4 bytes = 16,900 bytes;
- alpha0 + alpha1: 2 × 128 × 128 × 16 bytes = 524,288 bytes;
- всего примерно 541,188 bytes ≈ 0.516 MiB на `TerrainJobBuffers`.

При стандартном `maxTotalJobsInFlight = 12` активные pending/staging allocations ограничиваются этим общим job budget; отдельно pool Terrain buffers ограничивается тем же числом записей. Верхняя грубая оценка только для этих трёх NativeArray на активных + pooled buffers — около 24 × 0.516 MiB = 12.4 MiB. Это расчёт по размерам контейнеров и configured caps, не измерение фактической резидентной памяти Unity; он не включает TerrainData, managed scratch, Props/Grass allocations, allocator metadata и внутренние native allocations Unity.

Важное следствие: нельзя считать только число running Jobs. Записи в alphamap apply и heightmap sync всё ещё удерживают staged chunk и/или занимают место в общем pending budget; именно это предотвращает бесконтрольное производство новых результатов.

## 8. Рекомендуемая граница будущего Pipeline

**Candidate, не утверждённая реализация:** `TerrainGenerationPipeline`.

Потенциальный владелец:
- schedule/completion handles Terrain heightmap + alphamap jobs;
- `PendingJob`, `PendingTerrainApply`, stage sets/queues/heads;
- `TerrainJobBuffers` pool и правила Dispose/Return;
- row-batched alphamap apply и heightmap sync;
- stale/failure/retry handling до публикации чанка;
- staged chunks до момента успешной публикации либо явной передачи владельцу.

Остаётся в `InfiniteTerrain`:
- target/world center/collision anchor;
- выбор desired coordinates и refresh/visibility policy;
- global WorldField parameters/seed/palette setup;
- общий per-frame coordinator и budget arbitration с Props/Grass, если это нужно текущей архитектуре;
- решение, когда chunk должен быть visible/collider enabled;
- active resident ownership через `TerrainChunkRegistry`.

**Ключевая открытая граница:** `RentChunk`, `CreateUnityTerrainSurface`, `DestroyChunk` и `TerrainChunkRegistry` сейчас используют вложенный `InfiniteTerrain.Chunk`. Если Pipeline будет владеть staged chunk lifecycle, ему нужен маленький, явно определённый контракт фабрики/cleanup/publication. Не создавать набор callback-делегатов на каждый метод и не переносить resident registry в Pipeline только ради того, чтобы убрать ссылку на вложенный Chunk. Если для чистой границы требуется чрезмерная инфраструктура, лучше оставить orchestration в `InfiniteTerrain` и улучшить state tests/ownership contract без выделения класса.

**Не переносить в Pipeline:** Props Jobs/props buffers, Grass scheduling, tree spawn, LOD/neighbor queues, TreeKit, Ocean/Materials runtime. Они имеют собственные lifecycle и не являются частью Terrain height/alphamap preparation transaction.

## 9. Поэтапный мастер-план

### P0 — Документация и исходная точка (этот audit)

- [x] Сверить текущий main SHA и Git tree.
- [x] Сверить Unity/URP/Jobs package baseline.
- [x] Прочитать актуальные Terrain/world/performance docs и Harness README.
- [x] Проследить Schedule → Job dependency → FinishTerrain → alphamap → SyncHeightmap → Publish → Recycle/ClearAll.
- [x] Сверить утверждения с Unity 6000.7 scripting/manual documentation.
- [x] Исправить stale HEAD/CI note в project overview, LOD queue text, alphamap method name и Documentation index.
- [x] Зафиксировать scope и acceptance gates до runtime edits.

### P1 — Диагностика, без изменения алгоритма

- [x] Добавлены Profiler scopes для `ClearAll`, completion Terrain/Props Jobs в ClearAll, staged chunk release, Terrain buffer pool release/return/dispose и трёх Terrain queue pump stages.
- [x] Добавлены Editor/Development Profiler counters: schedule backlog, pending Terrain Jobs, alphamap queue, heightmap sync queue, staged chunks, Terrain buffer pool, total pending work, pending Props Jobs, `applicationsThisFrame`, per-frame `SetAlphamaps` / `SyncHeightmap` calls, retry/stale-drop totals и age старейшей staging-записи.
- [x] `applicationsThisFrame` сохранён с прежней семантикой: каждая фактическая completion-barrier попытка расходует application slot независимо от успеха; исчерпавший recovery limit owner пропускается без повторного `Complete()` и без расхода quota. Количество точек инкремента и условия бюджетирования сохранены. Новые counters независимы от квот и scheduling.
- [ ] Unity Editor smoke test on the project's Unity `6000.7.0f1` baseline (Unity 6.7 LTS): verify the `UNITY_EDITOR` path compiles; inspect ProfilerCounterValue/ProfilerMarker registration, confirm all counters appear after a short recording, and check that `SampleTerrainPipelineCounters` (scoped as `KAVS.Terrain.SamplePipelineCounters`) plus the oldest-staging-age scan do not allocate managed memory per frame after one-time type/counter initialization. Подготовлен runbook: `Documentation/Terrain/TERRAIN_EDITOR_ACCEPTANCE_CAPTURE_RUNBOOK_2027-01-02.md`.
- [ ] Capture all four scenarios below using one fixed capture protocol. Keep seed, view distance, graphics preset, build type, camera path/speed, capture target (Editor or Development Player), resolution and graphics API identical across runs.
- [ ] Export/record CPU frame time and the duration distribution for `KAVS.Terrain.SetAlphamaps`, `KAVS.Terrain.SyncHeightmap` and `KAVS.Terrain.ClearAll.CompleteJobs`; report median, p95 and max. Also record queue-depth peaks, per-frame batch/sync counts and per-scenario deltas for cumulative retry/stale-drop and buffer lifecycle counters.
- [ ] Make no `SetAlphamaps` / `SyncHeightmap` count-cap or quota changes until the captures have been compared. A single slow-looking call is not enough evidence for a new cap.

**P1 capture protocol — four scenarios, same baseline:**

1. **Cold start → full settle.** Start from a clean world/domain state. Capture from the first Terrain schedule until schedule, pending Jobs, alphamap apply and heightmap sync queues all reach zero and remain settled. Record peak queue depths, peak `SetAlphamaps` batches/frame, peak `SyncHeightmap` calls/frame, oldest staging age and the median/p95/max duration of both native Terrain API calls.
2. **Cross chunk boundaries + sharp turn.** Follow the fixed camera route across several chunk boundaries, then reverse direction sharply while generation is in flight. Record the per-scenario increase (end minus start) in cumulative stale-drop and retry counters, plus queue peaks and frame-time distribution. A stale drop is telemetry, not automatically a failure; correlate retries with logs and the route.
3. **Rebuild during active generation.** Trigger `Rebuild` only after Profiler counters show live Pending Jobs or staged alphamap work. Measure `KAVS.Terrain.ClearAll`, aggregate `KAVS.Terrain.ClearAll.CompleteJobs` and its nested Terrain/Props completion samples. Record buffer pool depth before/after, plus deltas for pool reuse, fresh buffer allocations and buffer Dispose. Confirm the new generation reaches full settle.
4. **OnDisable with live work.** Disable the `InfiniteTerrain` component while a PendingJob and/or alphamap batch are demonstrably live. Capture `ClearAll.CompleteJobs`, staged release, buffer-pool release, Return/Dispose markers and the final profiler frames. Inspect Console/Jobs safety output for invalid NativeArray access, unresolved handles or leak warnings; after re-enable/reload, confirm clean generation and no stale pending state.

For cumulative counters (`Retry Count`, `Stale Drop Count`, `Buffer Pool Reuse Count`, `Buffer Allocation Count`, `Buffer Dispose Count`), record the value at scenario start and end and report the delta, not the lifetime total. Keep the raw `.data` captures and note the exact tested commit SHA.

**Instrumentation notes:** Counters and lifetime timestamps are compiled only in Editor/Development builds and are published under the Scripts profiler category. Per-frame batch/sync counters reset at the start of `LateUpdate`; queue-depth and lifetime gauges are sampled after the pumps. The oldest staging age begins at Terrain job scheduling and follows the chunk through alphamap apply and heightmap sync. The first type initialization may register static profiler counters; judge recurring GC.Alloc only after this one-time initialization has passed. No queue, budget, quota, scheduling order or `applicationsThisFrame` semantics are changed. Select these counters from the Profiler Module Editor's User counter list after recording a Development capture.

### P2 — Укрепить тесты отказных переходов

- [x] Для deterministic fault injection добавлены только test hooks в Harness JobHandle/Schedule stubs; production runtime не получил DI callbacks или универсальный framework.
- [x] Harness injects JobHandle.Complete failures into Terrain Schedule rollback, PumpJobs, ClearAll and OnDisable, and Props PumpProps, ClearAll and OnDisable.
- [x] Harness инжектирует отказ после успешного `heightJob.Schedule()` и до зависимого `alphaJob.Schedule()`; проверен выбор `heightHandle` как completion barrier.
- [x] В существующих `PendingJob` и `PendingProps` добавлены общий state `PendingCompletionCleanup`, счётчик recovery attempts и disposition-флаги. Отдельная cleanup queue, shadow pool и resource manager не добавлялись; при ошибке Complete исходная запись остаётся в `pending` / `pendingSet` либо `propPending` / `propPendingSet`, а её NativeArrays не возвращаются в pool и не Dispose-ятся.
- [x] Harness инжектирует исключения из `Complete()` в Schedule rollback, normal `PumpJobs`, `ClearAll(false)` и `OnDisable`; проверяется удержание владельца и recovery.
- [x] Harness verifies bounded recovery, no Return/Dispose before successful Complete, and exactly-once Props buffer disposition. Terrain rebuild returns safe buffers to its pool; Props ClearAll retains its existing dispose-on-clear policy. The three-attempt limit applies per explicit cleanup pass; exhausted records stop per-frame Complete polling and do not consume application quota; a later explicit ClearAll opens a new bounded pass. OnDisable disposal intent cannot be downgraded by ClearAll(false). **Still open:** repeat all fault-injection cases in Unity Play Mode with real Jobs/NativeArray safety checks.
- [x] Проверить backing NativeArrays после recovery: переиспользование возможно только после успешного completion; при unresolved failure запись остаётся в pending owner и блокирует повторную аренду/обычный retry.
- [x] Harness: stale coordinate как после Job completion (до создания Terrain), так и во время alphamap staging не публикуется и корректно возвращает staging.
- [x] Harness: исключение после одного успешного alphamap batch освобождает буферы один раз и ставит coordinate на retry.
- [x] Harness: ClearAll после 0/1/3 alphamap batches очищает staging sets/queues/chunks и возвращает один комплект буферов.
- [x] Harness: ClearAll между alphamap completion и SyncHeightmap удаляет неготовый chunk и очищает sync queue/set.
- [x] Harness: SyncHeightmap failure уничтожает неготовый chunk и ставит retry.
- [ ] Повторить Terrain и Props critical cases в Unity Play Mode с реальными TerrainData, Job System и NativeArray safety checks. Проверка должна выполняться в Editor с `Enable Jobs Debugger` ON и Leak Detection `Enabled`; Harness stubs не подтверждают lifetime worker-thread jobs.
- [x] Harness: ClearAll/OnDisable при pending Job, partial alphamap apply и pending SyncHeightmap drains every owner/set/queue/head; buffers are disposed or returned once with no duplicate pool references.
- [x] Harness: ClearAll during an active registry scan cancels the enumerator before resident dictionary mutation.
- [x] Harness: after each abort/cleanup scenario all Terrain queue heads/sets/owners return to the expected empty state; a full subsequent stream also settles with resident chunks and no pending/staging work.

### P3 — Контракт владения и проектирование

- [x] Составить и зафиксировать owner matrix для Terrain Jobs, PendingCompletionCleanup, alphamap apply, heightmap sync staging, resident registry, chunk pool, Terrain buffer pool, Props Jobs, published props/tree representation и Props buffer pool (таблица ниже).
- [x] Не создавать отдельный shadow pool/cleanup queue: fault state и recovery counter живут в исходных `PendingJob` / `PendingProps`; обе системы используют свои существующие pending list/set и те же Pump/ClearAll lifecycle paths.
- [x] Зафиксировать transfer rules: каждый Job record владеет своим набором NativeArrays до успешного Complete; затем buffers переходят в apply record / FinishProps / pool / Dispose ровно один раз. Alphamap apply владеет TerrainJobBuffers и staging chunk до окончания всех строк; sync queue владеет chunk после alpha upload; resident registry — единственный владелец опубликованного chunk.
- [x] Для unresolved completion задан конечный путь: три попытки на один явный Pump/ClearAll pass, после exhaustion автоматический повтор прекращается; Dev/Editor error содержит coord, stage, attempts и факт retained buffers. Следующий явный ClearAll открывает новый ограниченный pass. Неуспешный handle не помещается в pool и не приводит к Dispose.
- [x] Решение по coordinator/API: не добавлять новый Pipeline/coordinator class на текущем доказательном этапе. `InfiniteTerrain` сейчас совместно владеет world parameters, scheduling quotas, Terrain/Props queues, chunk registry, material setup, TreeKit/props publication and retries. Экстракция потребовала бы широкого mutable state/delegate API и добавила coupling вместо isolation. Сохранить `TerrainChunkRegistry` единственным отдельным владельцем resident dictionary/pool; вернуться к extraction только если P1/P5 Timeline/PlayMode покажут реально изолируемую границу.
- [x] Зафиксировано сохранение высот, палитры, seed determinism, 64 m chunks, heightmap 65², alphamap 128², density, LOD, culling and collider radius: изменений этих параметров/алгоритмов в P1/P2 patch set не было.
- [x] Решение о классе: пока оставить Pipeline в `InfiniteTerrain`; не дробить по queue/set/head и не вводить класс ради размера файла.

| Состояние | Единственный владелец | Transfer / release rule |
|---|---|---|
| Terrain scheduled / unresolved Job | `pending` + `pendingSet` via `PendingJob` | Handle must Complete before buffer transfer. On failure retain same record in `PendingCompletionCleanup`. |
| Terrain alphamap staging | `terrainAlphamapApplyQueue` + set via `PendingTerrainApply` | Owns chunk + TerrainJobBuffers until all rows uploaded or abort/cancel; then buffers return once and chunk is destroyed or moves to heightmap sync. |
| Terrain heightmap sync | `terrainHeightmapSyncQueue` + set | Owns fully height/alpha prepared but unpublished chunk until SyncHeightmap success or destroy/retry. |
| Resident Terrain chunk | `TerrainChunkRegistry.active` | Single authoritative owner after publish; removed before transfer to chunk pool/destroy. |
| Reusable Terrain chunk | `TerrainChunkRegistry.pool` | Reused only after hidden/deactivated and neighbour links detached; disposed/destroyed on ClearAll. |
| Reusable Terrain buffers | `terrainBufferPool` | Accepts buffers only after Job completion and CPU alpha copy has finished; disposed on ClearAll(true)/capacity mismatch. |
| Props scheduled / unresolved Job | `propPending` + `propPendingSet` via `PendingProps` | Handle must Complete before FinishProps/Return/Dispose. On failure retain same owner record in `PendingCompletionCleanup`. |
| Published props / trees | chunk-owned `propMesh` / `treeChunk` under `TerrainChunkRegistry.active` | Finished job copies CPU NativeArray output to mesh/tree staging; Props buffers release only after successful Complete. |
| Pending tree instance application | `KAVSTreeChunk` owned by its resident parent chunk; `treeSpawnQueue` / `treeSpawnQueued` are scheduling indexes | `PumpTreeSpawnQueue` applies bounded work; ClearAll destroys parent chunks and empties both queue and set before rebuild. |
| Reusable Props buffers | `propBufferPool` | Receives only completed job buffers; pool entries disposed during every ClearAll under current policy. |
| Unresolved completion | original Terrain/Props Pending record | Retained and counted; never placed in pool or disposed while handle completion is unconfirmed. |

**Ограничение проверки:** owner rules сейчас подтверждены static review и deterministic Harness faults. Unity Job System/NativeArray safety-check validation остаётся P2/P5 gate; Harness stubs do not model worker lifetime.



### P4 — Возможная реализация (только после P1–P3)

- [ ] Реализовывать по одному transfer boundary за commit, начиная с owner-safe extraction; не делать big-bang rewrite.
- [ ] Не дробить по одному class/file на queue/set/head.
- [ ] Сохранять `TerrainChunkRegistry` единственным владельцем active chunks и pool.
- [ ] Не переносить Unity Terrain API в Burst Jobs.
- [ ] После каждого коммита запускать Fast Harness; для source changes запускать full Unity workflow через `workflow_dispatch` перед приёмкой.
- [ ] Каждое промежуточное состояние оставлять компилируемым и безопасным для ClearAll.

### P5 — Unity acceptance и производительность

- [ ] Unity Editor/Play Mode: холодный запуск, дождаться settle, перемещение на 1+ chunk, быстрый разворот через несколько границ, повторный rebuild, disable/enable.
- [ ] Проверить стыки heightmap, 5-layer alphamap, preloaded hidden chunk, видимость и collider радиус, Terrain.SetNeighbors, tree/props continuity.
- [ ] Проверить Console на exception, Native leak warning, Jobs safety warning, Terrain holes/seam/pop-in.
- [ ] Профилировать отдельные `SetHeightsDelayLOD`, `SetAlphamaps`, `SyncHeightmap`, `ClearAll.CompleteJobs` и общий main thread; сравнить median/p95/max frame time.
- [ ] Не менять count caps для `SetAlphamaps` / `SyncHeightmap` по одиночному тяжёлому sample; решение принимается только по воспроизводимым Timeline captures, распределению median/p95/max, очередям и игровому результату.
- [ ] Сравнить baseline и изменения на одном seed, preset, camera path, Player/Editor mode. Не считать Harness доказательством производительности.
- [ ] Не принимать изменение, если оно улучшает цифры за счёт снижения визуального качества, плотности или расстояния видимости.
- [ ] Порядок запуска и именование четырёх `.data` capture описаны в `Documentation/Terrain/TERRAIN_EDITOR_ACCEPTANCE_CAPTURE_RUNBOOK_2027-01-02.md`; не подменять отсутствие Timeline данными Linux Player build.

## 10. Критерии готовности к merge

Изменение Pipeline можно передавать на merge только когда:
- у каждого NativeArray и staged chunk во всех штатных/error/cancel paths ровно один владелец;
- никаких двойных Dispose/Return, потерянных объектов и duplicate resident coordinates;
- каждое незавершённое Job handle завершено до Dispose backing arrays; unresolved completion остаётся явно учтённым fault state с ограниченным числом recovery attempts и диагностикой, а не теряется в скрытой очереди;
- нет shadow cleanup pool/queue и бесконечного retry для буферов с unresolved handle;
- общий backpressure сохраняется или становится строже, но не исчезает;
- chunk не публикуется до полного применения height + alpha и SyncHeightmap;
- все новые failure-injection Harness/Unity tests проходят;
- full Unity Player build проходит для exact commit SHA;
- Play Mode проверки подтверждают collider/neighbor/visual behavior;
- Profiler показывает отсутствие регрессии худших frame spikes, либо изменение имеет доказанную игровую пользу без снижения качества;
- документация и фактические API/имена файлов синхронизированы.

## 11. Unity documentation references (version 6000.7)

- [TerrainData.SetHeightsDelayLOD](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/terraindata/setheightsdelaylod) — пакетная установка высот без немедленного обновления LOD; после серии delayed updates требуется синхронизация.
- [TerrainData.SyncHeightmap](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/terraindata/syncheightmap) — API синхронизации высотной карты.
- [JobHandle.IsCompleted](https://docs.unity.com/en-us/engine/6000.7/script-reference/unity/jobs/jobhandle/iscompleted) и [JobHandle.Complete](https://docs.unity.com/en-us/engine/6000.7/script-reference/unity/jobs/jobhandle/complete) — проверка completion и завершение handle/dependencies перед безопасным обращением к результатам.
- [Job dependencies](https://docs.unity.com/en-us/engine/6000.7/manual/scripting/programming-distribute-work-threads/job-system/job-dependencies) и [NativeContainer safety](https://docs.unity.com/en-us/engine/6000.7/manual/scripting/programming-distribute-work-threads/job-system/thread-safe-types/native-container) — зависимость producer/consumer jobs и ограничения доступа к NativeContainers.
- [Allocator overview](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/performance-memory/collections/allocation/allocator-overview) — отличие TempJob/Persistent и временные ограничения allocator.
- [ProfilerMarker](https://docs.unity.com/en-us/engine/6000.7/script-reference/unity/profiling/profilermarker) — named CPU samples and scoped profiling markers.
- [Adding profiling information to your code](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/customizing/adding-information-code/intro) and [visualizing custom profiler counters](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/customizing/adding-information-code/creating-custom-counters) — development counters and the Profiler Module Editor's User counter list; custom counters support int, long, float and double, and are not compiled into non-development players.
- [ProfilerCounterOptions.FlushOnEndOfFrame](https://docs.unity.com/en-us/engine/6000.7/script-reference/unity/profiling/profilercounteroptions/flushonendofframe) — reports the current counter value to the Profiler every frame.

Эти ссылки относятся к Unity 6000.7. Фактический package lock KAVS указан в разделе 2; не обновлять пакеты в рамках этого audit-документа.
