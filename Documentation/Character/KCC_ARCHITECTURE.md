# KCC — архитектура и интеграция KAVS

**Статус на 27 Dec 2026:** KCC Core сохранён. Штатный ExampleCharacterController восстановлен как основа движения; добавлен отдельный адаптер Input System + first-person view. Игровой prefab и включение в GameWorld пока не выполнены.

## 1. Разделение ответственности

- **KinematicCharacterMotor** — кинематическая капсула, collide-and-slide, grounding, stepping, platform attachment и взаимодействие с dynamic Rigidbody.
- **ExampleCharacterController** — штатная реализация KCC ICharacterController: рассчитывает rotation/velocity, ground/air movement, gravity и jump.
- **KAVSKCCFirstPersonInput** — читает существующий Player action map из InputSystem_Actions.inputactions, обновляет first-person camera rotation и передаёт PlayerCharacterInputs в готовый контроллер.
- **Camera transform** — отдельный first-person view; орбитальная камера KCC sample не используется.
- **Dynamic props** — обычные Rigidbody; у персонажа Rigidbody не добавляется.

## 2. Восстановленный KCC controller

Путь: Assets/KinematicCharacterController/ExampleCharacter/Scripts/ExampleCharacterController.cs.

Исходник и его GUID восстановлены из исходного KCC 3.4.4 package content. Не возвращались ExamplePlayer, ExampleCharacterCamera, demo prefabs, demo scenes, Examples или Walkthrough.

Минимальные изменения относительно vendor sample:
- motor автоматически разрешается через GetComponent<KinematicCharacterMotor>(), если ссылка не задана;
- добавлен MaxSprintMoveSpeed и вход SprintDown;
- sprint multiplier применяется только к grounded target speed. В воздухе он не пере-применяется; уже накопленная горизонтальная скорость остаётся в текущей velocity и не обнуляется при прыжке;
- tuning defaults для KAVS: walk 5 m/s, sprint 8 m/s, air cap/acceleration 7 m/s. Это исходные значения для KAVS, они требуют Play Mode проверки на реальном островном Terrain.

## 3. Input System и first-person view

KAVSKCCFirstPersonInput использует существующие actions:
- Player/Move — Vector2;
- Player/Look — Vector2 (Mouse delta и Gamepad right stick);
- Player/Jump — one-frame press;
- Player/Sprint — held state.

Input map включается при enable компонента и отключается при disable. Поиск action references выполняется один раз в Awake, а не каждый кадр. Mouse delta масштабируется как delta-per-frame; gamepad stick — как скорость в секунду.

Камера получает world rotation из накопленных yaw/pitch. Сам controller использует эту rotation для расчёта planar movement и постепенно разворачивает персонажа через штатный KCC OrientationSharpness.

## 4. Что ещё не подключено

На этом коммите компоненты подготовлены, но не прикреплены к GameWorld и не создают player instance. В текущем GameWorld нет player prefab/mesh и утверждённого spawn point. Автоматически ставить игрока в случайную высоту/координату было бы ненадёжно: Terrain генерируется и стримится асинхронно.

Audio/Water остаются вне этого изменения, согласно границе предыдущей задачи:
- KAVSPlayerAudio по-прежнему требует Unity CharacterController;
- KAVSWaterInteractor по-прежнему использует legacy CharacterController/StarterAssets-facing contract;
- KCC использует CapsuleCollider + KinematicCharacterMotor, поэтому эти consumers пока не интегрированы с KCC player.

Не добавлять Unity CharacterController или Rigidbody ради обхода этого долга. Отдельно согласовать decoupling Audio/Water к общему movement/body contract перед полноценным player prefab.

## 5. Проверка и статус

Статически проверяются:
- наличие существующих Input System actions и их control types;
- action map lifecycle и API usage;
- сохранение vendor ICharacterController implementation и GUID;
- отсутствие Rigidbody/Unity CharacterController в KCC player movement design;
- sprint only affects stable-ground target speed; air movement path does not use sprint multiplier.

Не запускались: Unity compilation, Play Mode, scene load, profiler. Это code integration foundation, а не runtime-verified player. Перед созданием prefab и включением в GameWorld обязательны compile + fixed-seed tests: ground/slope, jump momentum, sprint takeoff/landing, chunk boundaries, Rigidbody box push, water and audio integration.

## 6. Version provenance

Локальный KCC Core не закреплён через package manifest. Восстановленный controller script использует KCC Asset Store source provenance: product 99131, package version 3.4.4. Не обновлять vendor Core автоматически. См. https://assetstore.unity.com/packages/tools/physics/kinematic-character-controller-99131 и https://unity.com/legal/as-terms.
