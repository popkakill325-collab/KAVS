# Аудит KAVS — player removal и KCC baseline

**Дата:** 27 Dec 2026  
**Рабочая ветка:** `active/KCC-WORK`  
**Контрольная точка:** `checkpoint/kcc-work-clean-2026-12-27`  
**Базовый commit:** `05c92c1aaa459322f9eb3041fb70272129ababb6`  
**Исходный main на момент создания:** `47e74dbb48cb9ebc43094d1095e47266afd88850`.

## 1. Цель аудита

Проверить, что после удаления прежнего player stack в ветке не осталось прямых ссылок на Starter Assets player/input, не потерялись независимые Audio/Water/World системы, а KCC Core документирован как основа будущей реализации, но не как уже готовый персонаж.

## 2. Что изменено

В контрольном commit `05c92c1`:
- удалён весь `Assets/Starter Assets/`, включая `FirstPersonController`, `StarterAssetsInputs`, PlayerCapsule и PlayerFollowCamera;
- удалены KCC ExampleCharacter, Examples и Walkthrough, сохранён Core;
- из GameWorld удалены player prefab instance и Cinemachine follow rig;
- GameWorld bootstrap больше не создаёт/замораживает/перемещает игрока, не делает fall recovery и настраивает Terrain target по Main Camera;
- из KavsMenu удалены spawn-point поля и настройки чувствительности/инверсии/режима бега.

В последующем code-fix commit `e8242b3`:
- из `TerrainRuntimePanel` удалены ссылки на удалённые `StarterAssetsInputs` и `FirstPersonController`;
- удалена настройка MoveSpeed/SprintSpeed отладочной панели;
- сохранены F1 Terrain controls и F2 free-flight camera;
- F1 UI теперь самостоятельно управляет cursor state, без вызова удалённого player input component.

## 3. Что намеренно не тронуто

Audio и Water исходники не менялись:
- tree `Assets/Game/Audio` совпадает с исходным на контрольной точке;
- tree `Assets/Game/World/Water` совпадает с исходным на контрольной точке;
- `KAVSPlayerAudio.cs` и `KAVSWaterInteractor.cs` сохранены.

Это сохраняет текущие системы, но не означает, что они уже подключены к KCC. Ограничения интеграции явно указаны в [KCC architecture](Character/KCC_ARCHITECTURE.md).

## 4. Проверки дерева и конфигурации

Статически проверено:
- Starter Assets folder отсутствует в дереве после cleanup;
- KCC ExampleCharacter/Examples/Walkthrough отсутствуют, Core остаётся;
- GameWorld содержит Main Camera, World Generator, Global Volume, Light и world bootstrap; PlayerCapsule/PlayerFollowCamera references удалены;
- MainMenu `Menu Gameplay Target` — отдельный пустой Transform для предпросмотра мира, не character prefab;
- MainMenu сохраняет Cinemachine Brain; package не удалён;
- Input System package оставлен, поскольку используется development FlyCamera/Terrain tools;
- `Player` layer в TagManager оставлен зарезервированным; номера слоёв и collision matrix не менялись;
- изменённые package/project settings не требовались;
- в текущей очистке Audio/Water code не изменялся.

Общий inventory на базовом дереве: 1003 tree entries и 70 C# files; 39 файлов относились к Game/Editor/Harness областям. Это repository inventory, а не заявление о построчном ревью всего vendor source. Отдельно проверялись project-owned boundaries, scene/package references, character coupling и ключевые lifecycle/streaming systems.

## 5. Найденные остатки и риски

### AUD-KCC-001 — Transitional compatibility bridge

`Assets/Game/KAVSCharacterContract.cs` сохраняет `StarterAssets.FirstPersonController` abstract type, потому что неизменённые Audio/Water modules ссылаются на него. Это compile-time bridge, а не живой компонент и не готовый KCC adapter.

**Severity:** medium / architecture debt.  
**Disposition:** оставлен намеренно, ограничения задокументированы. Удалять только вместе с decoupling Audio/Water consumers.

### AUD-KCC-002 — Audio/Water consumers не готовы к KCC

`KAVSPlayerAudio` требует Unity `CharacterController`; `KAVSWaterInteractor` также сохраняет legacy CharacterController/StarterAssets-facing state. KCC motor использует `CapsuleCollider` + собственный motor.

**Severity:** high before player integration, not a current scene compile blocker.  
**Disposition:** не менял эти модули из-за заданной границы работ. До добавления персонажа нужен отдельный интерфейсный refactor и регрессионные тесты.

### AUD-KCC-003 — KCC provenance не зафиксирован

В `Packages/manifest.json` нет KCC package pin; локальный Core лежит непосредственно в Assets. Официальный Asset Store listing указывает v3.4.4 и релиз 7 June 2022, но текущая копия не была побайтно сравнена с исходным asset archive.

**Severity:** medium / vendor maintenance and license provenance.  
**Disposition:** version/hash/license record требуется перед командным распространением или обновлением. Не обновлять source автоматически.

### AUD-KCC-004 — Сложность крупных систем

Крупные owner classes сохраняют несколько обязанностей:
- `InfiniteTerrain.cs` — streaming, jobs application, props и water surface setup;
- `KavsMenuWorldPreview.cs` — поиск preview anchor, camera/scene lifecycle и меню orchestration;
- `KavsGrass.cs` — jobs, native ownership, GPU buffers и tile publication.

**Severity:** medium / maintainability risk.  
**Disposition:** не дробить механически. Сначала выделить подтверждённый lifecycle/performance boundary и покрыть его тестами. Текущий аудит не доказывает, что разделение улучшит производительность или снизит риск.

### AUD-KCC-005 — Unity runtime verification отсутствует

В рамках этой работы не запускались Unity Editor compile, Player build, PlayMode, физические сценарии или Profiler capture. Git tree/scene/source checks являются статическими.

**Severity:** release gate.  
**Disposition:** compile + MainMenu/GameWorld smoke test обязательны перед принятием изменений в интегрированную ветку.

## 6. Что не считается костылём само по себе

- `FormerlySerializedAs` — сериализованный migration механизм; удалять его без проверки старых сцен/префабов нельзя.
- `Camera.main` fallback у InfiniteTerrain — fallback для сцен, где target явно не назначен; сейчас это согласовано с camera-only GameWorld.
- F1/F2 IMGUI — development-only Terrain inspection tool, не gameplay UI.
- `NativeArray`/`NativeList` ownership и deferred disposal в Grass/Terrain — явное управление lifetime, а не случайные заглушки.
- Cinemachine и Input System packages не удалялись, поскольку в MainMenu/developer camera остаются реальные references.
- Player layer оставлен, чтобы не менять существующую таблицу слоёв и потенциальные serialized masks без отдельного анализа.

## 7. Следующие работы

1. В Unity Editor проверить compile и отсутствие Missing Script после cleanup.
2. Открыть MainMenu: проверить world preview search, camera framing, UI settings и world start.
3. Открыть GameWorld: проверить Terrain bootstrap, target = Main Camera, chunk streaming, water surface и underwater camera effect.
4. Проверить F1/F2 tools: open/close cursor restoration, camera flight enable/disable, restoration of Terrain target and Cinemachine Brain.
5. Только затем начать отдельную KCC implementation task: motor + CapsuleCollider + KAVS ICharacterController adapter + Input System source + independent camera.
6. До player integration спроектировать neutral body/movement API для Audio/Water; не прикручивать KCC к legacy CharacterController API через второй disabled controller.
7. Провести KCC scenario tests: stable slopes, step/ledge, takeoff momentum, landing, moving platform, dynamic Rigidbody interaction, water acceleration, footstep layer selection, camera jitter и Terrain streaming hitches.
8. После подтверждения version provenance добавить KCC source version/checksum и лицензирование в vendor inventory.

## 8. Итоговый статус

**Player cleanup: статически выполнен.**  
**KCC gameplay integration: не начата.**  
**Audio/Water: сохранены без изменений, KCC-compatible integration не подтверждена.**  
**Unity runtime/build verification: не выполнялась.**

Контрольная точка `05c92c1` остаётся отдельной веткой и не меняется последующими audit commits.


## Follow-up после аудита

Следующий commit `7ef12248dbf90f69d0e265e73ab2e4cff737fa38` восстановил штатный KCC `ExampleCharacterController` и добавил `KAVSKCCFirstPersonInput`. Последующий commit `bec60cefc2cfc8bbb770d839d0912fc6149abe79` удалил из sample неиспользуемую crouch-ветку. На дату этого follow-up player prefab, KCC motor instance в GameWorld и runtime Audio/Water hookup всё ещё отсутствуют. Исходные выводы аудита остаются исторически верными на момент его создания.


## Follow-up: first-person KCC runtime hookup

После исторического cleanup-аудита текущая ветка получила runtime first-person hookup:
- `WorldSettings` содержит сохранённые `hasSpawnPoint`, `spawnX/Y/Z` и `spawnYaw`, которые использует `KavsMenuWorldPreview`;
- `KavsGameWorldBootstrap` восстанавливает сохранённый spawn для seed, ожидает `InfiniteTerrain.IsColliderReadyAt`, читает фактическую Terrain height и затем создаёт runtime capsule + KCC motor;
- Main Camera становится дочерним `First Person View`; третьеличная модель локального игрока сейчас отсутствует;
- сцена ссылается на импортированный `InputActionAsset`; bridge создаёт собственную runtime-копию через `ToJson/FromJson`;
- на локальном игроке нет Rigidbody и Unity CharacterController; movement authority остаётся у KCC;
- Audio/Water actor-facing исходники по-прежнему не менялись и с KCC не интегрированы.

Это статическое состояние исходников и сцены. Unity compile, Play Mode, scene load, физические сценарии и Profiler не запускались; runtime acceptance остаётся открытой проверкой.


## Follow-up — 2026-12-28: current KCC water integration

The historical statements above describe the state of the earlier cleanup checkpoint. They are superseded for the current branch `work/MAIN-2026-12-27` by commit `ea40504f630cc94872003c7ec5aa3628fb3e0f2d`.

- `KavsGameWorldBootstrap` now ensures that the runtime player receives `KAVSWaterInteractor`; the GameWorld scene itself still does not serialize this component.
- `KAVSWaterInteractor` accepts the active `KinematicCharacterMotor` as a supported movement owner. It no longer rejects KCC solely because there is no Unity `CharacterController`.
- The KCC `ExampleCharacterController.UpdateVelocity` calls the water provider once and integrates its returned acceleration in m/s². No Rigidbody or second movement component was introduced.
- KCC stable-ground state is now used by shallow-water footstep selection. Sprint state is suppressed while the interactor reports swimming.
- This is a code-level integration, not proof of correct water feel. Buoyancy balance, surface transitions, wading, jumping and swim control still require Unity Play Mode validation. Dedicated swimming locomotion is not implemented by this commit.
