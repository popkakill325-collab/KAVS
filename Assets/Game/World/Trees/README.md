# KAVS Trees — процедурная система деревьев (Unity 6 / URP)

Этот пакет — runtime-система деревьев KAVS. Он не размещает отдельный демонстрационный лес поверх острова: `InfiniteTerrain` получает детерминированные точки размещения из Burst job и создаёт деревья в соответствующих Terrain-чанках.

## Правильный workflow: сначала preview, затем runtime Kit

### 1. Проверка генератора без bake

После импорта изменений дождитесь окончания компиляции скриптов и шейдеров, затем откройте **Tools → KAVS → Trees → Tree Studio**.

1. Выберите **Compare → All Species**, **Representation → LOD0** — проверьте все породы на ближнем уровне.
2. Нажмите **Under canopy** и осмотрите крону снизу; кнопкой можно также выставить точный **Camera elevation**.
3. Проверьте внешний силуэт и боковую проекцию, затем переключите **Compare → All LODs** и оцените переходы.
4. При необходимости отдельно выберите породу и меняйте Seed/параметры, чтобы проверить устойчивость формы.

**Tree Studio не запекает и не сохраняет Kit.** Окно напрямую вызывает `ShapeBuilder.Build` и `GameTreeGenerator.Build`, создаёт временные Mesh/Material для `PreviewRenderUtility` и удаляет их при закрытии. Это первый шаг визуальной итерации; он не изменяет игровые префабы или файлы в `Resources`.

### 2. Пересборка игровых ресурсов — только после принятия preview

Когда геометрия и шейдинг прошли визуальную проверку, откройте **Active Set** в Tree Studio и нажмите **BAKE & APPLY ACTIVE SET**.

Сборка создаёт отдельную версию в `Assets/Game/World/Trees/Generated/TreeKits/Build_*`: восемь prefab-вариантов, три mesh-LOD, LOD4 impostor, общие материалы/атласы и данные рубки. Стабильный runtime-ресурс остаётся в:

`Assets/Game/World/Trees/Resources/KAVSTreeKit/ForestKit/Kit.asset`

Важные последствия:

- Runtime не строит дерево из C# на каждом запуске. `InfiniteTerrain.Setup()` один раз загружает `TreeKit.LoadDefault()`, который читает `Resources/KAVSTreeKit/ForestKit/Kit.asset`; чанки затем инстанцируют prefab из этого Kit.
- Поэтому изменения генератора видны в Tree Studio сразу после компиляции, но в игровом мире появятся только после пересборки Kit и повторной загрузки мира/перезапуска Play Mode.
- Новый набор сначала собирается и проверяется в отдельной версии. Только после успешной проверки стабильный `Kit.asset` переключается на новую генерацию; прежняя генерация остаётся для проверки и безопасной очистки.
- Старый 14-entry Kit остаётся читаемым до первой сборки нового 8-entry Active Set: обычные породы разрешаются через прежний первый вариант, обе пальмы сохраняются. После bake runtime использует компактную схему напрямую.
- **Не запускайте Chopping profile/material bake для каждой итерации кроны.** Команды `Chopping → 1. Create Profile Assets` и `Chopping → 4. Bake PBR Materials` относятся к отдельному pipeline профилей рубки/древесины. Они нужны только при изменениях самих chopping profiles или их PBR-материалов.

**Add Test Forest To Scene** — отдельный тестовый лес для сцены, не источник деревьев в `InfiniteTerrain`. **Save this tree as prefab** в Tree Studio сохраняет одиночный вариант в отдельной папке и тоже не заменяет основной runtime Kit.

## Генератор и геометрия

- 7 пород: дуб, берёза, сосна, ель, акация, сакура и пальма.
- Генератор строит ветвящийся ствол, корневое основание, кроны, листву, хвою, лепестки и пальмовые вайи.
- Seed и параметры дерева определяют стабильную форму и цветовые вариации.
- Runtime Kit содержит восемь слотов: по одному каноническому варианту Oak, Birch, Pine, Spruce, Acacia и Sakura; два варианта оставлены только для Palm.
- Кора и листва используют общие материалы/атласы, чтобы не плодить отдельный материал на каждый экземпляр.
- Для непальмовых пород крона строится из крупных camera-facing foliage-карточек (базовый размер 1,85 м), распределённых по внешней поверхности и по всему объёму лиственных масс. Отдельного сплошного ядра нет: бюджет тратится на карточки. Подробности: [CANOPY_DESIGN.md](CANOPY_DESIGN.md).

## LOD

В Kit запекаются четыре уровня с cross-fade:

| Уровень | Целевой бюджет всего дерева | Диапазон высоты на экране |
|---|---:|---:|
| LOD0 | 5 600 tris | 55–100% |
| LOD1 | 2 500 tris | 22–55% |
| LOD2 | 700 tris | 6.5–22% |
| LOD4 (impostor) | 2 tris | 1.2–6.5% |

Ниже 1.2% высоты на экране дерево отключается. Значения — целевые бюджеты генератора; фактическое число зависит от коры, породы и foliageDensity.

Пороги заданы в `Editor/TreeKitBuilder.cs`. Последний уровень (LOD4) использует восьмиракурсный impostor. LOD включается Unity через `LODGroup`; на этапе рубки дерево временно фиксируется на ближнем уровне, после чего при повторном использовании возвращается в автоматический LOD.

## Размещение на острове

`InfiniteTerrain` и `BuildPropsJob` сохраняют прежнюю логику кандидатов и биомного отбора:

- размер Terrain-чанка — 64 м;
- детерминированная сетка с джиттером от world seed и глобальных координат ячеек;
- фильтры по высоте, уклону и влажности;
- основа старой высотно-влажностной таблицы пород и их вероятностей сохранена;
- пальмы добавлены как редкий вид во влажной прибрежной полосе, сакура — как редкий акцент влажных низин;
- устойчивый 64-битный ID каждой позиции.

Каждый Terrain-чанк владеет отдельным `KAVSTreeChunk`. В интерактивном радиусе 1,5 чанка он использует prefab из Tree Kit с рубкой и коллизиями. За этим радиусом тот же набор размещений собирается в один mesh из запечённых двухтреугольных восьмиракурсных impostor-ов LOD4 — без отдельного GameObject на каждый дальний ствол. У каждого impostor сохраняется собственный pivot для корректного выбора ракурса при объединении. Низкий подлесок и камни по-прежнему остаются в общем Props Mesh.

Старый дальний генератор `BuildMergedTree` (конусы, призмы и многогранные Blob-кроны) удалён. Теперь ближняя и дальняя растительность берётся из одного и того же запечённого Tree Kit; Tree Studio и runtime различаются только способом представления деревьев на дистанции.

## Ветер и материалы

- `KAVSTreeWind` управляет направлением и силой ветра.
- Основной материал деревьев: `KAVS/World/Trees/Cards`.
- Дальний impostor: `KAVS/World/Trees/Impostor`.
- Кора разных пород размещена в Texture2DArray; атлас листвы общий.

## Проверка

- Статическая проверка исходников генератора, связки vertex attributes (UV0–UV2) и shader semantics.
- GitHub Actions выполняет Unity 6000.7.0f1 Linux Player build и KAVS Harness. Harness не проверяет визуальный рендер деревьев.
- Сначала проверить временные генерации через **Tree Studio**: Compare All Species, LOD0, Under canopy и All LODs. На этом этапе bake не нужен.
- После принятия preview открыть Active Set, нажать **BAKE & APPLY ACTIVE SET**, затем перезапустить Play Mode/мир, чтобы `InfiniteTerrain` загрузил новый `Kit.asset`.
- После пересборки runtime Kit проверить игровые префабы, тени, ветер, LOD cross-fade и профайлер.
- Пока эти Editor/visual checks не выполнены, нельзя считать внешний вид, отсутствие шейдерных артефактов и итоговую производительность подтверждёнными.


## Far impostor cache lifecycle (2026-12-29)

The Active Set keeps the stable `ForestKit/Kit.asset` GUID and updates the existing `TreeKit` ScriptableObject with `EditorUtility.CopySerialized`. A successful bake changes `TreeKit.BuildId`, but it does **not** change the runtime object's identity. A cache keyed only by the `TreeKit` reference can therefore retain LOD4 meshes and the impostor material/atlases from an earlier generated folder.

`KAVSTreeChunk` now records the `BuildId` used to populate its far-asset cache. When the same `TreeKit` object is re-baked, the next layout apply invalidates that cache and resolves the LOD4 assets from the new generation before building the replacement far batch.

This matters for vertical alignment: the r13 baker changed impostor capture to a level, upright view (`ImpostorBaker.Elevation = 0`). A chunk that retains an earlier tilted-bake LOD4 mesh/atlas can show a vertically distorted or apparently raised silhouette next to the 700-triangle LOD2 mesh. Both representations receive the same terrain-sampled tree pivot, so an old cached LOD4 asset is a separate failure mode from terrain placement. Increasing renderer bounds cannot correct it because bounds affect culling, not vertex position.

**Validation status:** source-level lifecycle and cache-key paths were checked against `TreeKitBuilder.BuildActiveSet`, `TreeKit.BuildId`, and `KAVSTreeChunk`. Unity compilation, asset import, Play Mode, and the screenshot A/B have not been run in this environment. After pulling this branch, enter Play Mode with the active Kit loaded (or refresh the affected tree chunks) and verify that the far impostor base meets the terrain and no longer floats above LOD2. Do not treat this static fix as visual validation.
