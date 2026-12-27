# KCC — архитектура и план интеграции KAVS

**Статус на 27 Dec 2026:** KCC Core сохранён; игрового персонажа и game-specific KCC adapter в ветке нет.

## 1. Роль KCC

Kinematic Character Controller (KCC) — низкоуровневый kinematic capsule motor. Это не готовый player prefab и не законченный игровой контроллер. Поставщик ожидает, что проект создаст собственную реализацию `ICharacterController`, подаст в motor velocity/rotation и обработает game-specific input, camera, animation и состояния.

В сохранённом коде KAVS:
- `KinematicCharacterMotor` — собственно capsule motor и решение collide/slide;
- `ICharacterController` — callbacks, которыми проект задаёт velocity/rotation и получает hit/grounding события;
- `KinematicCharacterSystem` — orchestration/simulation для зарегистрированных motors и PhysicsMovers;
- `PhysicsMover` — отдельный механизм движения кинематических платформ.

Локальные исходники находятся в `Assets/KinematicCharacterController/Core/`. Локальное руководство — `Assets/KinematicCharacterController/UserGuide.pdf`.

## 2. Важные физические различия

KCC — **kinematic**, а не динамический Rigidbody персонаж и не Unity `CharacterController`. В исходнике motor требует `CapsuleCollider`; его перемещение/коллизии решаются собственным capsule collide-and-slide алгоритмом.

При этом KCC имеет отдельную настраиваемую обработку взаимодействий с dynamic Rigidbody через `InteractiveRigidbodyHandling`, `RigidbodyInteractionType` и `SimulatedCharacterMass`. Это не делает сам character motor динамическим Rigidbody и не означает, что к его transform нужно добавлять параллельный Rigidbody movement loop.

Практические следствия:
- не добавлять второй физический motor;
- не перемещать character root через `transform.position` параллельно KCC;
- не копировать целиком пример персонажа из vendor package в игровой runtime;
- оставить dynamic Rigidbody на тех предметах окружения, которым действительно нужна динамическая физика;
- не менять параметры motor/слоёв/коллизий без сценарного теста на реальном Terrain.

KCC поддерживает стабильное ground probing, шаги, slope handling, moving-platform attachment и настраиваемые Rigidbody interactions. Точные значения slope/step/mass должны быть выбраны под KAVS, а не скопированы вслепую из демонстрации.

## 3. Целевая граница кода KAVS

Будущая реализация должна быть проектной и компактной:

1. **KAVS character adapter** — один компонент, реализующий `KinematicCharacterController.ICharacterController` и назначенный в `KinematicCharacterMotor.CharacterController`. Здесь живут игровая velocity policy, rotation policy, jump state и contact state.
2. **Input source** — KAVS-owned Input System actions/state. Starter Assets input component в проекте удалён.
3. **Camera** — независимый camera rig, который читает character target/rotation, но не двигает motor и не владеет locomotion.
4. **World target** — в GameWorld `InfiniteTerrain.target` должен указывать на authoritative character root/motor после его появления. Пока player отсутствует, target — Main Camera.
5. **Dynamic props** — продолжают использовать Rigidbody; их water buoyancy остаётся в `KAVSBuoyancyBody`.

Не создавать отдельные InputManager, CameraManager и MovementManager заранее. Добавлять класс только при появлении чёткой границы ответственности.

## 4. Вода: текущий интеграционный долг

`KAVSWaterInteractor` предоставляет interface `ICharacterWaterMovement` и вычисляет водное ускорение. Для KCC будущий adapter сможет получить это ускорение в callback `ICharacterController.UpdateVelocity` и применить его к текущей velocity как `velocity += acceleration * deltaTime` — ровно один раз за motor update.

Но текущий контракт **не готов к прямому подключению KCC**:
- `KAVSWaterInteractor` использует legacy `CharacterController`/StarterAssets-facing state;
- `KAVSPlayerAudio` содержит `RequireComponent(typeof(CharacterController))` и тоже ожидает legacy movement state;
- KCC использует `CapsuleCollider` + `KinematicCharacterMotor`, а не Unity `CharacterController`.

Поэтому нельзя просто добавить KCC prefab и оставить эти зависимости как есть. Сначала нужно отдельно согласовать decoupling Audio/Water consumers к body/movement interfaces. Их исходники в player-removal cleanup не менялись.

`Assets/Game/KAVSCharacterContract.cs` — временный compile-time bridge для существующих ссылок. Абстрактный `StarterAssets.FirstPersonController` не является рабочим контроллером, не должен добавляться на GameObject и не является целевой базой для KCC adapter. Удалить bridge можно после decoupling существующих consumers.

## 5. Обязательные сценарии проверки перед принятием character adapter

- Ground start/stop на ровной поверхности и на склонах около walkable-slope limit.
- Подъём/спуск по склонам, переход между Terrain chunks и у кромки коллайдера.
- Step up/down, узкие проходы, острые углы и concave collision.
- Jump takeoff с сохранением уже накопленного горизонтального momentum; air steering не должен превращаться в повторный ground sprint.
- Приземление после импульса, knockback и движения по движущейся платформе.
- Взаимодействие с dynamic Rigidbody: push, удар сбоку, масса, сохранение momentum при сходе с platform.
- Water enter/exit hysteresis, drag/buoyancy acceleration и wake/footstep events без двойного интегрирования.
- Audio surface mapping для пяти Terrain layers.
- Long-frame hitch во время перехода Terrain chunk boundary.
- Проверка camera interpolation/jitter отдельно от motor state.

Каждый сценарий должен быть воспроизводимым с фиксированным seed, известным input sequence и замерами. Сначала static review и compile, затем PlayMode; Profiler нужен для performance assertions.

## 6. Версия и лицензия

Официальная [Unity Asset Store listing KCC](https://assetstore.unity.com/packages/tools/physics/kinematic-character-controller-99131) на дату этой документации показывает версию 3.4.4, исходную версию Unity 2020.3.30 и дату релиза 7 June 2022. Listing указывает Standard Unity Asset Store EULA / Extension Asset. Смотри также [Unity Asset Store Terms](https://unity.com/legal/as-terms).

В KAVS локальный Core не имеет закреплённого upstream commit/package version в `Packages/manifest.json`; точное соответствие исходному архиву 3.4.4 этим аудитом не подтверждено. До командной поставки нужно сохранить provenance (исходный archive/version/checksum) и проверить условия лицензии для всех разработчиков. Не обновлять vendor Core автоматически.

## 7. Текущее содержимое

Оставлено:
- `Core/KinematicCharacterMotor.cs`
- `Core/KinematicCharacterSystem.cs`
- `Core/ICharacterController.cs`
- `Core/IMoverController.cs`
- `Core/PhysicsMover.cs`
- `Core/KCCSettings.cs`
- core editor helpers, read-only attribute и локальные руководства.

Удалено:
- Starter Assets player and input scripts/prefabs;
- KCC ExampleCharacter;
- KCC Examples;
- KCC Walkthrough source/scenes/assets.

Ветка не содержит готового персонажа. Это осознанная чистая точка для отдельной game-specific реализации, а не незаконченная интеграция, которую следует считать рабочей.
