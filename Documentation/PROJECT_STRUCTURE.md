# Структура проекта KAVS

Корень репозитория одновременно является корнем проекта Unity. Добавляйте новые папки только для реально существующего содержимого.

## Дерево

```text
KAVS/
├── Assets/
│   ├── Game/
│   │   ├── Input/                   # Input System actions и управление камерой
│   │   ├── Scenes/                  # MainMenu и GameWorld
│   │   ├── UI/                      # Главное меню, предпросмотр мира, стили
│   │   └── World/
│   │       ├── KavsGameWorldBootstrap.cs
│   │       └── Terrain/
│   │           ├── Runtime/         # WorldField/WorldNoise, Unity Terrain streaming, Jobs/Burst, детали
│   │           ├── Editor/          # Утилиты настройки генератора
│   │           ├── Materials/
│   │           └── Shaders/
│   ├── Editor/                      # Стартовая сцена Play Mode
│   ├── Settings/                    # URP assets, renderers, volume profiles
│   └── Starter Assets/Runtime/     # Third Person, общие input и mobile-компоненты
├── Design/Stitch/                   # UI-макеты и Design System
├── Documentation/                   # Видение, техдокументация и лицензии ассетов
├── Harness/                         # Внешний .NET harness для выборочных тестов
├── Packages/                        # manifest.json и packages-lock.json
├── ProjectSettings/                 # Настройки Unity
└── README.md
```

## Владение содержимым

- `Assets/Game/**` — код и ресурсы, специфичные для KAVS.
- `Assets/Game/World/Terrain/Runtime/**` — единый backend поверхности на Unity Terrain: тайлы, heightmap/alphamap, Jobs/Burst и коллайдеры. Собственный mesh-рендерер поверхности, ручные LOD-сетки и stitching удалены; отдельные mesh-системы окружения и моря остаются самостоятельными.
- `Assets/Starter Assets/Runtime/**` — оставшаяся vendor runtime-основа: Third Person controller, общие input-компоненты, мобильный ввод и ресурсы персонажа. Папки поставщика `Editor/` и `Sample/`, а также старый FirstPersonController удалены. Игровая первая перспектива KAVS работает через собственную систему камер.
- `Assets/Settings/**` — Unity assets, используемые для рендеринга. Это не то же самое, что `ProjectSettings/**`.
- `Design/Stitch/**` — визуальные референсы и UI-макеты, а не runtime UI.
- `Harness/**` — отдельный .NET проект проверки некоторых алгоритмов мира. Unity его не импортирует.
- `Documentation/**` — сопровождаемая документация и технические заметки проекта.

В текущем репозитории нет папки `Assets/ThirdParty/`. Не создавайте ссылки на неё в документации или коде, пока vendor-пакеты фактически не будут перемещены туда.

## Unity metadata и GUID

Каждый ассет и каталог внутри `Assets` должен сохранять парный `.meta` файл. GUID используются сценами, префабами, материалами и другими сериализованными ресурсами. При переносе или переименовании перемещайте файл вместе с его `.meta`; не создавайте новый GUID без необходимости.

## Зависимости

- `Packages/manifest.json` — прямые зависимости проекта.
- `Packages/packages-lock.json` — разрешённые версии и транзитивные зависимости.
- Не удаляйте встроенные Unity-модули только по названию. Перед удалением пакета проверяйте код, сцены, префабы и зависимости других пакетов.
- `Unity.Mathematics` используется непосредственно кодом KAVS и поэтому должна быть объявлена прямой зависимостью.

## Локальные и генерируемые данные

Не коммитьте:
- `Library/`, `Temp/`, `Obj/`, `Logs/`, `UserSettings/`;
- сгенерированные IDE solution/project files и локальные кеши;
- `Harness/UM/` (загружаемые исходники Unity.Mathematics);
- `Harness/out/`, `Harness/bin/`, `Harness/obj/`.

## Правила изменений

1. Перед удалением проверяйте ссылки из сцен, префабов, материалов, кода и тестов.
2. Сохраняйте GUID при переименовании или перемещении.
3. Не редактируйте vendor-файлы для проектного поведения, если можно добавить проектный адаптер.
4. Не смешивайте узкий функциональный коммит с несвязанной реорганизацией.
5. Проверяйте результат и статически, и в Unity Editor. Успешный Harness не доказывает корректность рендеринга или Play Mode.
