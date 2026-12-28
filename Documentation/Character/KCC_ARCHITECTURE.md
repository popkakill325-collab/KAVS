# KCC — архитектура и интеграция KAVS

**Статус на 27 Dec 2026:** KCC Core и штатный ExampleCharacterController подключены к runtime-потоку GameWorld. Локальный игрок создаётся как first-person capsule; третьего лица и видимой модели локального игрока сейчас нет.

## 1. Разделение ответственности

- **KinematicCharacterMotor** — кинематическая капсула, collide-and-slide, grounding, stepping, platform attachment и взаимодействие с dynamic Rigidbody.
- **ExampleCharacterController** — штатная реализация KCC `ICharacterController`: рассчитывает rotation/velocity, ground/air movement, gravity и jump. Второй пользовательский motor/controller не создавался.
- **KAVSKCCFirstPersonInput** — получает сериализованный Unity `InputActionAsset` из `InputSystem_Actions.inputactions`, создаёт отдельную runtime-копию, читает Player action map и передаёт `PlayerCharacterInputs` в готовый контроллер.
- **KavsGameWorldBootstrap** — восстанавливает seed/spawn из `WorldSettings`, ожидает готовность TerrainCollider, создаёт runtime player root и назначает его Terrain streaming target.
- **First Person View** — точка камеры на высоте 1.65 м. Main Camera и AudioListener становятся её дочерними объектами.
- **Dynamic props** — обычные Rigidbody; у локального персонажа Rigidbody не добавляется.

## 2. Runtime player и seed-based spawn

Игрок создаётся непосредственно в `GameWorld` при загрузке сцены. Отдельный player prefab не нужен для текущего одиночного FPS-сценария; bootstrap создаёт один объект `Player (KCC FPS)` с `CapsuleCollider`, `KinematicCharacterMotor`, штатным `ExampleCharacterController` и Input System bridge. У capsule нет MeshRenderer: сейчас это collision body, а не модель от третьего лица.

Точка появления выбирается **не в GameWorld**:
1. `KavsMenuWorldPreview` ищет подходящую прибрежную позицию для конкретного seed, оценивая высоту, уклон и вид на океан.
2. При входе в игру меню сохраняет `seed`, `spawnX/Y/Z` и `spawnYaw` в `WorldSettings`.
3. При Continue сохранённая позиция восстанавливается без нового поиска. Для старых сохранений без spawn fields меню повторно выбирает точку для прежнего seed и сохраняет расширенные данные.
4. Bootstrap использует именно эти координаты, временно направляет Terrain target на Main Camera и ждёт, пока `InfiniteTerrain.IsColliderReadyAt` подтвердит публикацию готового TerrainCollider.
5. После готовности фактическая высота считывается через `InfiniteTerrain.SampleHeight`; только затем создаются и активируются KCC motor и input.

Если collider не готов в пределах timeout, игрок не активируется. Генератор не поднимает камеру через `liftTargetAboveGround`; Terrain target после спавна — корень игрока.

## 3. Восстановленный KCC controller

Путь: `Assets/KinematicCharacterController/ExampleCharacter/Scripts/ExampleCharacterController.cs`.

Исходник и его GUID восстановлены из KCC 3.4.4 package content. Не возвращались ExamplePlayer, ExampleCharacterCamera, demo prefabs, demo scenes, Examples или Walkthrough.

Минимальные изменения относительно vendor sample:
- motor автоматически разрешается через `GetComponent<KinematicCharacterMotor>()`, если ссылка не задана;
- добавлен `MaxSprintMoveSpeed` и вход `SprintDown`;
- sprint multiplier применяется только к grounded target speed. В воздухе он не пере-применяется; уже накопленная горизонтальная скорость остаётся в velocity;
- горизонтальное ускорение от обычного air input ограничено `MaxAirMoveSpeed`, но существующий импульс скорости от takeoff не обрезается;
- `JumpScalableForwardSpeed = 0`: прыжок добавляет вертикальный импульс, не подставляя искусственную горизонтальную скорость;
- tuning defaults KAVS: walk 5 m/s, sprint 8 m/s, air cap/acceleration 7 m/s. Это исходные значения и требуют Play Mode проверки на реальном Terrain.

## 4. Input System и first-person view

Используется существующий `Player` action map:
- `Move` — Vector2;
- `Look` — Vector2 (Mouse delta и Gamepad right stick);
- `Jump` — one-frame press;
- `Sprint` — held state.

В GameWorld bootstrap сериализован именно импортированный `InputActionAsset` (GUID `052faaac586de48259a63d0c4782560b`, main object fileID `-944628639613478452`). Bridge создаёт приватную runtime-копию через `InputActionAsset.FromJson(sourceActionsAsset.ToJson())`; исходный asset не включается и не мутируется. Action map включается при enable компонента и отключается при disable; runtime asset уничтожается вместе с bridge. Поиск action references выполняется один раз в Awake, а не каждый кадр. Mouse delta масштабируется как delta-per-frame; gamepad stick — как скорость в секунду.

Yaw передаётся в KCC controller, который вращает только корень игрока; камера получает только локальный pitch. Нельзя задавать мировой rotation дочерней камеры из `Update`: это конкурирует с KCC root pose и его интерполяцией. Для FPS-поворота используется высокий `OrientationSharpness`. Третьеличная камера, orbit rig и видимая модель локального игрока сейчас не создаются.

## 5. Audio и Water

- Bootstrap добавляет `KAVSPlayerAudio` к runtime KCC player.
- `KAVSPlayerAudio` использует `KinematicCharacterMotor`, его `CapsuleCollider` и `StableGroundLayers`; Unity `CharacterController` и Starter Assets movement contract для наземного звука больше не нужны.
- `ExampleCharacterController` сообщает о фактическом jump takeoff и переходе в stable ground. Audio воспроизводит существующие walk/run/jump/landing clips, выбирая поверхность по Terrain alphamap.
- Runtime библиотека хранится в `Assets/Game/Audio/Resources/KAVSAudioLibrary.asset` и загружается через `Resources`.
- `KavsGameWorldBootstrap` устанавливает `KAVSWaterInteractor` на KCC player. Компонент рассчитывает buoyancy/drag acceleration, но не перемещает объект. `ExampleCharacterController.UpdateVelocity` получает ускорение и интегрирует его один раз за movement tick.
- WaterInteractor читает KCC stable-ground state для shallow-water footsteps; splash, wading и water footsteps передаются в `KAVSPlayerAudio`. Legacy `StarterAssets.FirstPersonController` и Unity `CharacterController` больше не являются частью этого пути.
- Отдельный swim input/locomotion, включая вертикальное управление, пока не реализован; параметры физики и звука требуют Play Mode проверки.

## 6. Проверка и статус

Статически проверяются:
- наличие сохранённых seed/spawn members, используемых меню предпросмотра;
- ссылки сцены на импортированный InputActionAsset и bootstrap;
- ожидание готового TerrainCollider перед активацией motor;
- отсутствие Rigidbody/Unity CharacterController на локальном KCC player path;
- отсутствие второго пользовательского `ICharacterController`;
- отсутствие legacy Unity `CharacterController` в runtime KCC player/audio path;
- локальный pitch камеры и единственный yaw owner на KCC root;
- KCC jump/landing event path и ground-only footsteps;
- jump momentum policy и разделение ground/air sprint.

**CI status на 28 Dec 2026:** успешный завершённый run [52197546005](https://github.com/popkakill325-collab/KAVS/actions/runs/52197546005) проверил Unity 6000.7.0f1 Linux Player build и все Harness jobs на code commit `7ed83f6fd3df7db617c94299a48572f2c0058736`. Этот код вошёл в `main` через merge `3d8a332`; после `7ed83f6` до merge были только документальные изменения. Для самого merge-коммита выполняется отдельный run [52201872887](https://github.com/popkakill325-collab/KAVS/actions/runs/52201872887); не считать его успешным до завершения. Play Mode, scene load, физические сценарии и Profiler capture не выполнялись. GitHub source/tree review и CI Player build не заменяют runtime verification. Нужны MainMenu new/continue, collider readiness, ground/slope, jump momentum, sprint takeoff/landing, chunk boundaries, water entry/exit и dynamic Rigidbody interaction.

## 7. Version provenance

Локальный KCC Core не закреплён через package manifest. Восстановленный controller script использует KCC Asset Store source provenance: product 99131, package version 3.4.4. Не обновлять vendor Core автоматически. См. https://assetstore.unity.com/packages/tools/physics/kinematic-character-controller-99131 и https://unity.com/legal/as-terms.
