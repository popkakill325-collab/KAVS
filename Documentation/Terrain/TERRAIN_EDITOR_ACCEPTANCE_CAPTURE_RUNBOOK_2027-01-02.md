# KAVS Terrain — Unity Editor acceptance и Profiler capture

**Project Editor:** Unity 6000.7.0f1 (Unity 6.7 LTS)  
**Рабочая ветка:** audit/terrain-generation-pipeline-2027-01-02  
**Полный CI baseline до этой правки:** Run #1160, commit 2daa62bf8b0ebab040a80a977d93e99783d38904.

Этот runbook предназначен для настоящего Unity Editor. Linux Player build и .NET Harness не заменяют эти проверки. Не меняй seed, размеры чанков, плотность деревьев, LOD, дальность видимости и качество материалов ради прохождения тестов.

## 1. Перед запуском

1. Открой проект в Unity 6000.7.0f1. Дождись завершения импорта и компиляции.
2. Открой Edit → Preferences → Jobs.
3. Проверь:
   - **Use Job Threads: ON** — оставляем реальные worker threads.
   - **Enable Jobs Debugger: ON** — нужны safety checks Job System.
   - **Leak Detection Level: Enabled**. При расследовании конкретной утечки можно временно включить Enabled With Stack Trace, затем вернуть обычный Enabled.
4. Не отключай Jobs Debugger и NativeContainer safety checks между сценариями.
5. Открой Window → Analysis → Profiler, выбери CPU Usage и вид Timeline. Включи запись до входа в GameWorld.
6. В Profiler Module Editor добавь пользовательские counters категории Scripts:
   - KAVS Terrain Schedule Queue
   - KAVS Terrain Pending Jobs
   - KAVS Terrain Alphamap Queue
   - KAVS Terrain Heightmap Sync Queue
   - KAVS Terrain Staged Chunks
   - KAVS Terrain Buffer Pool
   - KAVS Pipeline Total Pending Work
   - KAVS Pipeline Pending Props Jobs
   - KAVS Pipeline Applications This Frame
   - KAVS Terrain Alphamap Batches / Frame
   - KAVS Terrain Heightmap Syncs / Frame
   - KAVS Terrain Oldest Staging Age (ns)
   - cumulative: KAVS Terrain Retry Count, KAVS Terrain Stale Drop Count, KAVS Terrain Buffer Pool Reuse Count, KAVS Terrain Buffer Allocation Count, KAVS Terrain Buffer Dispose Count.
7. Запиши baseline: commit SHA, seed, view radius, graphics preset, resolution, Editor/Player, graphics API, состояние Jobs Preferences. Для сравнимых capture эти параметры должны оставаться одинаковыми.

## 2. Четыре обязательных capture

Все capture сохранять отдельно в формате Unity Profiler .data.

| № | Имя | Действие | Когда закончить |
|---|---|---|---|
| 1 | terrain-01-cold-start-settle.data | Из Main Menu войти в выбранный мир с фиксированным seed. Писать от первого Terrain schedule. | Все schedule/pending/alphamap/sync queues равны нулю и остаются нулевыми не менее 2 секунд. |
| 2 | terrain-02-chunk-crossing-turn.data | Идти/двигаться по одному воспроизводимому маршруту через несколько границ 64 m chunks, затем резко развернуться, пока стриминг активен. | После разворота очередь снова полностью settle. |
| 3 | terrain-03-rebuild-live-jobs.data | В Inspector/Profiler убедиться, что есть Pending Terrain/Props Jobs или alphamap staging. На компоненте InfiniteTerrain вызвать Rebuild. | Новый мир полностью settle; сохранить участок вокруг KAVS.Terrain.ClearAll. |
| 4 | terrain-04-disable-live-work.data | Дождаться ненулевого Pending Jobs или Alphamap Queue; выключить компонент InfiniteTerrain в Inspector, затем включить обратно. | ClearAll завершился, мир повторно построен и queues settle. Сохранить Console/Jobs output вместе с capture. |

Для сценария 3 не нажимай Rebuild после того, как все очереди уже пусты: цель — измерить барьер завершения активной работы. Для сценария 4 не оставляй компонент выключенным; после capture включи его обратно и дождись повторной генерации мира.

## 3. Что извлечь из Timeline

Для каждого сценария отдельно зафиксировать:

- frame time: median, p95, max за capture и за худший интервал;
- длительность каждого sample KAVS.Terrain.SetAlphamaps и KAVS.Terrain.SyncHeightmap: median, p95, max;
- длительность KAVS.Terrain.ClearAll, KAVS.Terrain.ClearAll.CompleteJobs, вложенных Terrain/Props completion samples;
- peak значений Schedule Queue, Pending Jobs, Alphamap Queue, Heightmap Sync Queue, Staged Chunks;
- максимум alphamap batches/frame и heightmap syncs/frame;
- Oldest Staging Age;
- для cumulative counters — только delta (end minus start), не общий lifetime total;
- наличие GC.Alloc после первого one-time profiler/counter initialization;
- Console: исключения, NativeArray safety errors, Jobs safety errors, native leak warnings.

В Timeline включить main thread и job worker threads. Для каждого тяжёлого кадра смотреть не только общий PlayerLoop, но и соседние worker samples: длинный Complete может означать ожидание worker job, а не только дорогую функцию на main thread.

## 4. Формат результата

Заполнить эту таблицу по четырём файлам:

| Capture | Frame median / p95 / max (ms) | SetAlphamaps median / p95 / max (ms) | SyncHeightmap median / p95 / max (ms) | ClearAll.CompleteJobs max (ms) | Peak pending / staging | Safety / Console |
|---|---:|---:|---:|---:|---|---|
| 01 cold start | — | — | — | n/a | — | — |
| 02 crossing + turn | — | — | — | n/a | — | — |
| 03 rebuild live | — | — | — | — | — | — |
| 04 disable live | — | — | — | — | — | — |

Приложить четыре исходных .data файла и точный SHA tested commit. Не пересказывать цифры по памяти и не заменять отсутствующие samples оценками.

## 5. Acceptance rules

- Ни одного Jobs/NativeArray safety exception, double dispose, invalid access или native leak warning.
- После каждого scenario schedule/pending/apply/sync queues полностью сходятся к нулю.
- После Rebuild и OnDisable/OnEnable мир повторно приходит к settle; нет stale resident coordinate, неготового collider или потерянного owner.
- Никаких изменений quota/count cap для SetAlphamaps и SyncHeightmap до сравнения всех четырёх captures.
- P4 extraction не начинать, пока Timeline не покажет реальную границу, которая заслуживает выделения. Визуальное качество и плотность окружения не снижать ради цифр.

## Unity 6000.7 references

- [Jobs preferences — Enable Jobs Debugger и Leak Detection](https://docs.unity.com/en-us/engine/6000.7/manual/unity-editor/editor-settings-reference/preferences/jobs)
- [CPU Usage Timeline — samples across threads](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/visualizing-data/cpu/cpu/timeline)
- [Profiler window — save capture to .data](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/window)
