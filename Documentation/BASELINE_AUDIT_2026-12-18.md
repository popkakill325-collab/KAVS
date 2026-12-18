# Аудит базовой ветки KAVS — 18 декабря 2026

**Проверенная ветка:** `main`  
**Исходный commit:** `e335b370417cc4639cbef3927671b9fdd45b9f72`  
**Тип проверки:** статическая ревизия Git-дерева, JSON-манифеста, Unity YAML и документации. Unity Editor в этой среде не запускался.

## Обнаружено и исправлено

1. В `MainMenu.unity` находился выключенный объект `Developer Testing - Dig Tool` со ссылкой на удалённый script GUID. Удалены сам объект, его Transform, MonoBehaviour и запись в SceneRoots.
2. В `Packages/manifest.json` присутствовал `com.unity.collab-proxy`. Он не использовался игровым кодом; пакет удалён из manifest и lock.
3. Код непосредственно использует `Unity.Mathematics`, но пакет был только транзитивной зависимостью. `com.unity.mathematics 1.4.0` объявлен прямой зависимостью.
4. Unity volume profile назывался `SampleSceneProfile`, хотя использовался обеими игровыми сценами. Файл переименован в `KAVS_GlobalVolumeProfile.asset`; GUID сохранён, ссылки сцен не менялись.
5. Удалена папка `Assets/Starter Assets/TutorialInfo/` с приветственным Readme и tutorial scripts поставщика. Runtime, Editor utilities и Sample контент Starter Assets сохранены.
6. В Player Settings вместо названия проекта использовалось `My project`, `DefaultCompany` и идентификаторы шаблона URP Blank. Установлено имя KAVS и временный development identifier `com.kavs.game`.
7. В `.gitignore` добавлены локальные директории загружаемых Unity.Mathematics sources и output для standalone Harness.
8. README и технические документы обновлены в соответствии с фактическим деревом и текущим состоянием реализации. Старый документ с названием Editor Baseline заменён на `KAVS_PROJECT_OVERVIEW.md`.

## Что сохранено намеренно

- `Assets/Game/World/LowPolyLand/`, включая поле высот, mesh generation, Jobs/Burst, LOD, сшивку границ, воду и детали окружения.
- Сцены MainMenu и GameWorld, player/camera foundation, KayKit assets, Input System actions и URP настройки.
- `Assets/Starter Assets/Runtime/`, `Assets/Starter Assets/Editor/` и `Assets/Starter Assets/Sample/`. Sample content не удалялся без полного аудита GUID-ссылок и зависимостей.
- `Design/Stitch/` и `Harness/`.
- Стандартные Unity modules и инструменты IDE: их удаление без полного графа зависимостей создаёт ненужный риск.

## Дополнительная очистка корня репозитория

После первоначальной ревизии из `main` удалены корневой `295.png` и весь каталог `ASSETS FROM ITCH IO/` (287 файлов, включая исходные FBX/GLB/изображения и URL-файлы). Эти пути находились вне `Assets/`, поэтому не участвовали в ссылках Unity-сцен и не влияли на GUID ассетов.

Используемые игровые KayKit-ресурсы в `Assets/Game/Characters/KayKit/` сохранены. Два уведомления CC0 1.0 вынесены в `Documentation/ThirdPartyLicenses/`, чтобы не потерять лицензионную информацию.

Файлы удалены из актуального дерева `main`; история Git/LFS не переписывалась, поэтому их прежние версии могут оставаться доступными в старых коммитах.

## Важные ограничения

- `com.kavs.game` — временный development application identifier. Перед публикацией его нужно заменить на идентификатор, принадлежащий издателю/разработчику и зарегистрированный для целевых платформ.
- После удаления tutorial scripts сохранены vendor runtime/sample files; не считать весь Starter Assets package удалённым.
- Текущий генератор мира всё ещё бесконечный. Конечный остров — целевое состояние, не реализованная функция.
- Полноценные переносимые предметы, брёвна, верёвки, строительство, фермерство, животные и сохранение игрового прогресса остаются незавершёнными игровыми системами.

## Проверки после изменений

В рамках данной ревизии проверяются:
- синтаксис JSON для manifest и lock;
- наличие прямой Mathematics dependency и отсутствие Collab Proxy;
- сохранение GUID volume profile;
- отсутствие dig-tool object/script GUID из MainMenu;
- отсутствие старой ссылки на несуществующий Assets/ThirdParty path в обновлённых документах;
- сохранение двух build scenes и нетронутой рабочей генерации мира.

Реальная повторная генерация packages-lock Unity Package Manager, компиляция C#, сериализация сцен в Unity Editor, Play Mode и аппаратные тесты здесь не выполнялись.


## Дополнение: Unity Terrain backend

После очистки базовой версии в `main` добавлен альтернативный backend поверхности:
- `BuildTerrainHeightmapJob` заполняет 65 × 65 отсчётов через существующий `WorldField.Height`, не создавая вторую формулу рельефа.
- Все Terrain-тайлы используют общий вертикальный диапазон высот; соседние тайлы связываются через `Terrain.SetNeighbors`.
- В `InfiniteLowPolyTerrain` по умолчанию включён `useUnityTerrain`. Старый mesh backend с пятью LOD сохранён за переключателем `useUnityTerrain = false`.
- Вода и геометрия деревьев/камней остаются отдельными mesh-системами. Для Terrain пока подключён один базовый слой травы; перенос полной палитры через alphamap ещё не завершён.

Это реализация первого технического прохода, а не подтверждённая готовность. Unity Editor, компиляция, Play Mode, стыки, TerrainCollider, память и FPS на целевых устройствах после добавления backend здесь не проверялись. При текущем `viewRadius = 22` круг стриминга содержит до 1517 координат чанков, поэтому нагрузку от большого количества Terrain-компонентов и TerrainData нужно отдельно измерить в Unity до принятия этого backend как окончательного.


## Дополнение: удаление старого mesh backend — 18 декабря 2026

В коммите `aa2c872afc1f5668b25ae2f813b83e05bee7cf23` старый mesh-рендерер поверхности окончательно удалён из runtime:
- удалены `BuildChunkJob`, `ChunkBuffers`, ручные LOD 0–4, relod-очередь и stitching;
- удалены переключатель `useUnityTerrain`, устаревшие поля `quadSize` и `lodRadius0–3`, а также их сериализованные значения в игровых сценах;
- оставлен единственный backend поверхности — Unity Terrain с общим `WorldField`, heightmap, alphamap, `Terrain.SetNeighbors` и TerrainCollider;
- сохранены отдельные mesh-системы деревьев, кустов, камней и моря: они не являются старым рендерером поверхности;
- сохранены все шесть пользовательских профилей генерации: Майнкрафт, Равнины, Горы, Острова, Каньоны и Пустыня. Их параметры и доступность в F1/окне настройки Terrain не удалялись.

Harness обновлён под единственный Terrain backend и проверяет высотную сетку, палитру, пресеты и потоковую загрузку. Тесты Harness и Unity Editor после этой очистки ещё не запускались; статическая проверка исходников и diff не заменяет компиляцию и Play Mode.


## Дополнение: удаление неиспользуемых систем и демо-контента — 18 декабря 2026

После исходного аудита выполнена дополнительная очистка `main`:
- удалён редакторский `KavsMenuLocationScoutWindow`: поиск подходящей прибрежной точки остаётся в едином runtime-предпросмотре `KavsMenuWorldPreview`;
- удалён весь `Assets/Game/Characters/KayKit/`, включая модели, анимации, экипировку, каталог и runtime-драйверы; вместе с ним удалены генератор KayKit из `Assets/Editor/`, относящиеся к нему документы и отдельные CC0-уведомления;
- удалён vendor `Assets/Starter Assets/Runtime/FirstPersonController/` и отдельный `Assets/Starter Assets/Sample/FirstPersonController/`, который ссылался на удалённые First Person prefabs;
- сохранены `ThirdPersonController`, его общие runtime input-компоненты, KAVS-камера первого лица, Third Person sample, общие environment-ассеты и две игровые сцены.

Удаление не переписывает старую Git/LFS-историю. Unity Editor и Play Mode после этой очистки не запускались.


## Дополнение: удаление оставшихся Starter Assets Editor и Sample — 18 декабря 2026

В коммите, следующем за `01d4a63f376a36a09d0af89f9b867de3036996d8`, удалены оставшиеся `Assets/Starter Assets/Editor/` и `Assets/Starter Assets/Sample/`:
- удалены `StarterAssetsDeployMenu` и `ThirdPersonStarterAssetsDeployMenu` — редакторские команды поставщика для установки/сброса контроллера и камер;
- удалён `URPWizard` с отдельной Editor assembly — автоматический помощник настройки URP больше не нужен, поскольку проект использует собственные PC/Mobile pipeline assets;
- удалена демонстрационная сцена `ThirdPersonController/Playground.unity`, её baked lighting и Reflection Probes;
- удалены sample Environment: демонстрационные prefabs, модели, текстуры, материалы, Built-in/ShaderGraph shaders и sample-only URP/HDRP profiles;
- сохранены `Assets/Starter Assets/Runtime/ThirdPersonController/`, `Runtime/Common/`, `Runtime/InputSystem/` и `Runtime/Mobile/`, а также обе игровые сцены и собственные камеры KAVS.

Всего удалено 122 tracked blob entries, включая `.meta`: 110 из Sample и 12 из Editor. История Git/LFS не переписывалась. Проверены игровые сцены, KAVS camera prefabs, PlayerArmature prefab и используемые PC/Mobile render pipeline references: ссылки на удалённый Sample-контент в этих активных точках не обнаружены. Unity Editor, компиляция и Play Mode после удаления не запускались.
