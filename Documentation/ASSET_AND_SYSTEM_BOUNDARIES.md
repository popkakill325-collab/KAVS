# Границы ассетов и систем

Документ описывает фактическую структуру KAVS и правила владения содержимым.

## Основной принцип

**Одна область ответственности — одно понятное место в репозитории.** Проектный код, vendor-контент, дизайн-референсы, лицензионные уведомления и настройки Unity не должны смешиваться.

## Проектный код KAVS

- `Assets/Game/World/LowPolyLand/Runtime/` — Unity Terrain, поле высот, шумы, потоковая загрузка, коллайдеры и генерация деталей окружения.
- `Assets/Game/World/LowPolyLand/Editor/` — инструменты настройки генератора.
- `Assets/Game/World/LowPolyLand/Materials/` и `Shaders/` — материалы и шейдеры поверхности/воды.
- `Assets/Game/World/KavsGameWorldBootstrap.cs` — подготовка игрового мира по параметрам, выбранным в меню.
- `Assets/Game/Input/` — input actions и переключение режима камеры.
- `Assets/Game/UI/` — меню, world preview и UI Toolkit style.
- `Assets/Game/Scenes/` — игровые сцены.
- `Assets/Settings/` — URP assets, renderer data и общий volume profile.

## Vendor-контент

`Assets/Starter Assets/` содержит оставшуюся часть исходных Starter Assets:

- `Runtime/ThirdPersonController/` — используемая основа игрового персонажа.
- `Runtime/Common/` и `Runtime/InputSystem/` — общие компоненты и обработка ввода, используемые Third Person.
- `Editor/` — инструменты поставщика для Third Person.
- `Sample/` — сторонняя демонстрация Third Person и общие environment-ассеты. Демонстрация First Person удалена вместе со старым контроллером.

Старая ветка `Runtime/FirstPersonController/` удалена: игровая первая перспектива реализована отдельным KAVS camera rig и не использует этот контроллер. Не удаляйте общие runtime input-компоненты и Third Person controller без проверки ссылок.

Папка `Assets/ThirdParty/` в текущем дереве отсутствует. Документация не должна утверждать обратное.

Бинарные модели, изображения и аудио внутри Unity-проекта хранятся через Git LFS. При проверке локальной копии убедитесь, что Git LFS получил сами объекты, а не только pointer-файлы.

## Дизайн, документация и тесты

- `Design/Stitch/` — UI-макеты и дизайн-система.
- `Documentation/` — описание концепции, текущей реализации и контрактов.
- `Harness/` — внешний .NET harness для отдельных алгоритмов мира; он не является Unity Test Framework и не заменяет проверку в Editor.

## Unity project files

- `Packages/manifest.json` — прямые package dependencies.
- `Packages/packages-lock.json` — зафиксированный граф зависимостей.
- `ProjectSettings/` — настройки проекта и сборки.
- `Assets/Settings/` — сериализованные Unity assets для рендеринга и постобработки.

## Правила удаления и перемещения

1. Перед удалением компонента из сцены проверьте его script GUID и все сериализованные ссылки.
2. Удаляя систему, проверяйте код, сцены, префабы, ScriptableObject, тесты и зависимости пакетов.
3. Сохраняйте `.meta` рядом с Unity-ассетом. При переименовании сохраняйте GUID.
4. Не удаляйте vendor-примеры, пока не проверены ссылки из используемых префабов и сцен.
5. Не удаляйте встроенные Unity modules лишь потому, что они не используются в одном C#-файле.
6. Делайте изменения узкими, проверяемыми и обратимыми.
