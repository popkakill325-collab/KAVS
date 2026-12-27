# KAVS — обзор проекта

**Рабочая ветка:** `active/KCC-WORK`  
**Контрольная точка characterless baseline:** `checkpoint/kcc-work-clean-2026-12-27`  
**Commit контрольной точки:** `05c92c1aaa459322f9eb3041fb70272129ababb6`  
**Unity:** `6000.7.0f1`, URP `17.7.0`.

Этот документ разделяет подтверждённую реализацию и будущий игровой дизайн. Он описывает текущее состояние ветки после восстановления штатного KCC movement controller и добавления Input System bridge; исторические отчёты по другим веткам не являются описанием этого состояния.

## 1. Игровое направление

KAVS — спокойная survival/build/farm игра об исследовании острова и постепенном устройстве лагеря. Основной цикл должен строиться вокруг изучения мира, сбора ресурсов, работы с физическими предметами, строительства и ухода за окружением. Технические решения должны поддерживать выразительный мир и отзывчивые взаимодействия, а не превращать проект в демонстрацию отдельных технологий.

## 2. Что подтверждено в текущем дереве

### Меню и запуск мира

- `Assets/Game/Scenes/MainMenu.unity` и `Assets/Game/Scenes/GameWorld.unity` — основные сцены в Build Settings.
- `KavsMenu.cs` реализует главное меню и пользовательские настройки.
- `KavsMenuWorldPreview.cs` ищет подходящую прибрежную точку на том же поле высот и управляет предпросмотром.
- Выбранные параметры мира сохраняются как JSON через `PlayerPrefs`. Это не полноценное сохранение игрового прогресса.
- `KavsGameWorldBootstrap.cs` применяет seed/настройки и назначает Main Camera целью Terrain streaming.

### Character subsystem — KCC foundation restored, scene hookup pending

- Starter Assets player stack удалён; старые PlayerCapsule/PlayerFollowCamera prefabs и legacy FirstPersonController не возвращались.
- Восстановлен штатный `ExampleCharacterController` из KCC 3.4.4. Он реализует `ICharacterController`; проект не пишет второй motor/controller с нуля.
- Добавлен `KAVSKCCFirstPersonInput`: использует уже существующий `Player` action map для WASD, mouse/gamepad look, jump и sprint. Он не содержит locomotion physics.
- KCC sample camera/player scripts и demo prefabs не восстанавливались; first-person camera должна быть назначена отдельно.
- GameWorld пока не содержит KCC motor/player prefab instance; bootstrap пока продолжает назначать Main Camera целью Terrain streaming.

GameWorld сейчас содержит камеру, Terrain/world generator, свет и volume; MainMenu содержит отдельный пустой `Menu Gameplay Target` для предпросмотра, а не персонажа. Разработческая F2 free-flight камера в `TerrainRuntimePanel` — только инструмент осмотра Terrain, не gameplay locomotion.

### Процедурный мир

Ключевые файлы находятся в `Assets/Game/World/Terrain/`:

- `InfiniteTerrain.cs` — стриминг Unity Terrain, чанки, коллайдеры и окружение.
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
- `Assets/Game/Audio/` содержит runtime audio library и spatial emitters. `KAVSPlayerAudio` сохранён как часть аудиосистемы, но в текущей сцене нет персонажа, который бы его создавал/вызывал.

Water и Audio исходники в очистке не менялись. Их существующая actor-facing compatibility поверхность ещё не адаптирована к KCC; это отмечено как следующий integration task, а не скрывается под временным player prefab.

### Инструменты и проверка

- `Assets/Game/World/Terrain/Editor/` — редакторские инструменты.
- `Assets/Editor/` — Play Mode bootstrap и ShoreLine package installer.
- `Harness/` — отдельный .NET harness с Unity stubs для выбранных алгоритмов.
- `Packages/` и `ProjectSettings/` — зависимости и конфигурация Unity.

Harness не является Unity Test Framework и не подтверждает сценовую сериализацию, MonoBehaviour lifecycle, физику, Burst/Jobs в Player или GPU визуализацию.

## 3. Чего пока нет как готовых игровых систем

- player prefab/model, KCC motor instance и утверждённый spawn point;
- scene hookup first-person camera rig и KCC input bridge;
- runtime Audio/Water integration with KCC body contract;
- сбор, переноска и бросание отдельных предметов;
- отдельные физические брёвна и полный цикл рубки дерева;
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
5. Не соединять KCC напрямую с legacy Audio/Water API до декомпозиции контрактов.
6. Не разбивать крупные классы только по размеру: сначала фиксировать конкретную причину, границу ответственности и проверяемую пользу.
7. Подтверждать производительность CPU/GPU профилированием на сопоставимом seed, camera path и graphics preset.

## 5. Проверка состояния

Контрольная точка `05c92c1` была создана от `main` и не изменяет `main`. Ветка `active/KCC-WORK` содержит последующие cleanup/audit commits.

Текущий аудит статический: Git tree, сцены, package manifest/lock, исходные зависимости и документация проверены; Unity Editor compile, Player build, PlayMode и Profiler capture не запускались в рамках этого изменения. См. [аудит 27 Dec 2026](AUDIT_PLAYER_REMOVAL_KCC_2026-12-27.md).
