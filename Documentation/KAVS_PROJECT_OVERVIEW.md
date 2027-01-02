# KAVS — обзор проекта

**Срез состояния:** 2 января 2027 года  
**Unity:** `6000.7.0f1`, URP `17.7.0`.

Этот документ разделяет подтверждённую реализацию и будущий игровой дизайн. Он описывает интегрированное состояние проекта в `main`; имена рабочих веток не являются частью архитектуры. Исторические отчёты сохраняют состояние на дату соответствующей проверки.

## 1. Игровое направление

KAVS — спокойная survival/build/farm игра об исследовании острова и постепенном устройстве лагеря. Основной цикл должен строиться вокруг изучения мира, сбора ресурсов, работы с физическими предметами, строительства и ухода за окружением. Технические решения должны поддерживать выразительный мир и отзывчивые взаимодействия, а не превращать проект в демонстрацию отдельных технологий.

## 2. Что подтверждено в текущем дереве

### Меню и запуск мира

- `Assets/Game/Scenes/MainMenu.unity` и `Assets/Game/Scenes/GameWorld.unity` — основные сцены в Build Settings.
- `KavsMenu.cs` реализует главное меню и пользовательские настройки.
- `KavsMenuWorldPreview.cs` ищет подходящую прибрежную точку на том же поле высот и управляет предпросмотром.
- Выбранные параметры мира сохраняются как JSON через `PlayerPrefs`. Это не полноценное сохранение игрового прогресса.
- `KavsGameWorldBootstrap.cs` восстанавливает seed-based spawn, ждёт готовый TerrainCollider, создаёт KCC FPS capsule и назначает player root целью Terrain streaming.

### Character subsystem — first-person KCC runtime hookup

- Starter Assets player stack удалён; старые PlayerCapsule/PlayerFollowCamera prefabs и legacy FirstPersonController не возвращались.
- Восстановлен штатный `ExampleCharacterController` из KCC 3.4.4. Он реализует `ICharacterController`; проект не пишет второй motor/controller с нуля.
- `KAVSKCCFirstPersonInput` использует существующий `Player` action map из импортированного InputActionAsset для WASD, mouse/gamepad look, jump и sprint. Он не содержит locomotion physics.
- При загрузке GameWorld bootstrap создаёт runtime `Player (KCC FPS)`: CapsuleCollider, KCC motor, готовый sample controller и input bridge. Rigidbody и Unity CharacterController на игроке отсутствуют.
- Main Camera становится дочерней точкой `First Person View`. У локального игрока сейчас нет видимой third-person модели.
- Spawn не переопределяется в gameplay: `KavsMenuWorldPreview` выбирает позицию по seed, а `WorldSettings` сохраняет seed, XYZ и yaw. Bootstrap ждёт готовый TerrainCollider в этой точке и только после этого включает игрока.

GameWorld содержит камеру, Terrain/world generator, свет, volume и runtime-created FPS player. MainMenu содержит отдельный пустой `Menu Gameplay Target` для предпросмотра мира. Разработческая F2 free-flight камера в `TerrainRuntimePanel` — только инструмент осмотра Terrain, не gameplay locomotion.

### Процедурный мир

Ключевые файлы находятся в `Assets/Game/World/Terrain/`:

- `InfiniteTerrain.cs` — стриминг Unity Terrain, управление жизненным циклом чанков, коллайдеров и объектов окружения.
- `TerrainOceanRuntime.cs` — владение ShoreLine `WaterSurface`, runtime-экземпляром материала воды и детерминированным профилем волн от seed.
- `TerrainChunkRegistry.cs` — активный реестр чанков, пул повторного использования и защищённый многофреймовый обход active dictionary.
- `TerrainMaterialRuntime.cs` — создание, повторное использование и освобождение пяти runtime `TerrainLayer`, fallback diffuse-текстур, PBR mask maps и runtime-материала Terrain.
- `WorldField.cs` и `WorldNoise.cs` — единое поле высот и шумовая модель.
- `ChunkJobs.cs` — Jobs/Burst для heightmap, alphamap и геометрии окружения.
- `TerrainPalette.cs` — палитра и фиксированный порядок пяти runtime слоёв.
- `TerrainPresets.cs` — профили формы мира.
- `TerrainRuntimePanel.cs` — development-only F1 panel и F2 free camera.

Runtime использует Unity Terrain как backend поверхности, с чанками 64 × 64 м и heightmap 65 × 65. Соседние тайлы связываются через `Terrain.SetNeighbors`. Деревья, кусты и камни остаются отдельной mesh-системой окружения; море — самостоятельная поверхность. Старый mesh backend поверхности и ручной stitching не входят в текущую архитектуру.

**Ограничение:** генератор строит бесконечное процедурное поле высот/чанков. Он пока не гарантирует конечный остров с заранее заданной композицией и береговой линией.

### Grass, water и audio

- `Assets/Game/World/Grass/Runtime/` содержит отдельную GPU grass систему с Jobs, NativeList и GraphicsBuffer lifecycle.
- `Assets/Game/World/Water/Runtime/` содержит KAVS water integration: ocean queries/effects, underwater camera effects, buoyancy и water interactor.
- `Assets/HardArtcore/ShoreLine/` поставляет базовую WaterSurface/render feature/wave infrastructure.
- `Assets/Game/Audio/` содержит runtime audio library и spatial emitters. Bootstrap создаёт `KAVSPlayerAudio` на KCC player; наземные walk/run footsteps, jump и landing используют KCC grounding/events и существующую Terrain alphamap-разметку. Unity `CharacterController` не добавляется.
- Bootstrap устанавливает `KAVSWaterInteractor` на KCC player. KCC интегрирует его buoyancy/drag acceleration в `UpdateVelocity`; WaterInteractor обслуживает wading, shallow-water footsteps, splashes и wake stamps. Отдельный swim input/locomotion (включая вертикальное управление) пока не реализован. Runtime-поведение воды и аудио требует Play Mode проверки.

Main Camera получает локальный pitch, а yaw принадлежит KCC player root. Это исключает конкурирующую запись world rotation дочерней камеры во время KCC interpolation.

### Инструменты и проверка

- `Assets/Game/World/Terrain/Editor/` — редакторские инструменты.
- `Assets/Editor/` — Play Mode bootstrap и ShoreLine package installer.
- `Harness/` — отдельный .NET harness с Unity stubs для выбранных алгоритмов.
- `Packages/` и `ProjectSettings/` — зависимости и конфигурация Unity.

Harness не является Unity Test Framework и не подтверждает сценовую сериализацию, MonoBehaviour lifecycle, физику, Burst/Jobs в Player или GPU визуализацию.

## 3. Чего пока нет как готовых игровых систем

- third-person model/representation других игроков и визуальная модель локального игрока;
- отдельное управление плаванием и вертикальное движение в глубокой воде;
- сбор, переноска и бросание отдельных предметов;
- проверка полного цикла рубки дерева в Play Mode и интеграция древесины с переноской/инвентарём;
- строительство и сохранение размещённых конструкций;
- фермерство и животные;
- постоянные идентификаторы ресурсов и сохранение изменений мира;
- конечный генератор острова.

Текущая генерация окружения не означает, что каждая дальняя деталь является отдельным интерактивным физическим объектом.

## 4. Принципы технического развития

1. Сохранять единый источник высоты `WorldField.Height`.
2. Не вводить вторую независимую формулу рельефа для preview/builder.
3. Сохранять Unity Terrain, Jobs/Burst и проверенный жизненный цикл буферов.
4. Использовать восстановленный KCC ExampleCharacterController как единственную locomotion authority; не вводить второй motor/physics authority.
5. `KAVSPlayerAudio` и `KAVSWaterInteractor` используют KCC motor напрямую; не возвращать legacy CharacterController/StarterAssets compatibility layer.
6. Не разбивать крупные классы только по размеру: сначала фиксировать конкретную причину, границу ответственности и проверяемую пользу.
7. Подтверждать производительность CPU/GPU профилированием на сопоставимом seed, camera path и graphics preset.

## 5. Проверка состояния

Текущий HEAD `main` на 2 января 2027 года: `d3807c7fa1ce9c1dd8a97e2a89b4eb65f53d325f` (merge PR #44). После предыдущего общего аудита `main` изменился: PR #43 выделил `TerrainOceanRuntime` и `TerrainMaterialRuntime`; PR #44 выделил `TerrainChunkRegistry`. Эти изменения отражены в текущем дереве и в разделе процедурного мира выше.

Последняя проверка Unity source tree — [GitHub Actions run 53301742144](https://github.com/popkakill325-collab/KAVS/actions/runs/53301742144) для коммита `eba76447fc47d914b220391ef5f4e38489afa815`. Его Git tree SHA совпадает с деревом текущего `main` после merge PR #44 (`4e192f162a869e87896c18fb54a134bb2a7c5299`). Fast CPU Harness завершился успешно. Полная Unity 6000.7.0f1 Linux Player build в этом запуске была **пропущена**: workflow запускает её только по `workflow_dispatch`, а не по обычному push.

Harness использует Unity API stubs и не заменяет Unity Editor/Play Mode, реальный MonoBehaviour lifecycle, Physics, Burst execution, URP/GPU или Profiler. Для Terrain Generation Pipeline нужен отдельный fault-path audit и Play Mode/Profiler gate; текущие результаты не доказывают отсутствие hitch при `ClearAll`, частичных загрузках alphamap или ошибках `SyncHeightmap`. Подробный актуальный разбор и мастер-план: [Terrain Generation Pipeline audit, 2 Jan 2027](Terrain/TERRAIN_GENERATION_PIPELINE_AUDIT_AND_MASTER_PLAN_2027-01-02.md).
