# Структура проекта KAVS

Корень репозитория — корень Unity-проекта. Новые каталоги создаются только под реально существующие области ответственности.

```text
KAVS/
├── Assets/
│   ├── Editor/                         # Play Mode bootstrap и импорт ShoreLine
│   ├── Game/
│   │   ├── Art/Terrain/                # Исходные Albedo и библиотека текстур
│   │   ├── Input/                      # Input System actions
│   │   ├── Scenes/                     # MainMenu и GameWorld
│   │   ├── UI/                         # Меню, preview, UI Toolkit styles
│   │   └── World/
│   │       ├── KavsGameWorldBootstrap.cs
│   │       ├── KavsGraphicsSettings.cs
│   │       ├── Terrain/
│   │       │   ├── Runtime/            # Unity Terrain streaming, WorldField/Noise, Jobs
│   │       │   ├── Editor/             # Terrain setup и tools
│   │       │   ├── Materials/
│   │       │   └── Shaders/
│   │       └── Water/
│   │           ├── Runtime/            # KAVS water, buoyancy, underwater interactions
│   │           ├── Editor/
│   │           ├── Resources/
│   │           └── Shaders/
│   ├── HardArtcore/ShoreLine/          # Интегрированный vendor water package
│   ├── Settings/                       # URP assets, renderer data, volume profile
│   └── Starter Assets/Runtime/         # Player controllers, input, character assets
├── Design/Stitch/                      # UI references, HTML mockups, design system
├── Documentation/
│   ├── Performance/                    # Optimization plan and dated audits
│   ├── Terrain/                        # Terrain material specification
│   └── World/                          # World and water architecture notes
├── Harness/                            # Standalone .NET algorithm tests + Unity stubs
├── Packages/                           # manifest.json and packages-lock.json
├── ProjectSettings/                    # Unity project configuration
├── Tools/
│   ├── MaterialGeneration/             # Python generator, curated candidates, workflow
│   └── MaterialMaker/KAVS_Terrain_PBR/ # Maintained .ptex source graphs
└── *.ptex                              # Historical/root-level graph experiments
```

## Границы ответственности

- Assets/Game/World/Terrain/Runtime/ — единственный backend поверхности: Unity Terrain. Здесь находятся высотное поле, шумы, генерация alphamap, стриминг чанков, Jobs/Burst и процедурные props. Собственный mesh-renderer поверхности, ручной LOD и stitching не используются. Mesh остаётся у отдельных props и водной поверхности.
- Assets/Game/World/Water/Runtime/ — KAVS-интеграция: underwater controller, water FX/interactor, buoyancy и calm-water body. Базовые water surface/render feature/wave компоненты находятся в Assets/HardArtcore/ShoreLine/.
- Assets/HardArtcore/ShoreLine/ — vendor-код. Не удалять Demo, Editor, документацию или ресурсы только по названию: сначала проверить ссылки, пакетные зависимости и условия лицензии.
- Assets/Starter Assets/Runtime/ — сохранённые player/input/character компоненты. Не считать все vendor assets лишними: сцены и bootstrap ссылаются на контроллеры и ресурсы.
- Assets/Settings/ — сериализованные Unity assets для рендеринга; это не то же самое, что ProjectSettings/.
- Design/Stitch/ — дизайн-референсы, не runtime UI.
- Documentation/ — поддерживаемая документация. Датированные аудиты сохраняют исторический снимок и не заменяют проверку текущего кода.
- Harness/ — отдельный .NET проект с заглушками Unity. Он покрывает только явно написанные алгоритмические проверки и не является Unity Editor/Play Mode тестированием.
- Tools/MaterialGeneration/ — инструментарий генерации кандидатов. Workflow выдаёт artifacts и не изменяет Unity assets автоматически.
- Tools/MaterialMaker/KAVS_Terrain_PBR/ — актуальные исходные графы Material Maker. Корневые .ptex — отдельные сохранённые эксперименты; не удалять без проверки их авторского назначения.

## Unity metadata и GUID

Каждый ассет и каталог внутри Assets должен сохранять парный .meta. При перемещении Unity-ассета переносите его вместе с .meta; не генерируйте новый GUID без необходимости. Сцены, префабы, Terrain layers и материалы используют GUID-ссылки.

## Зависимости и локальные данные

- Packages/manifest.json — прямые зависимости.
- Packages/packages-lock.json — разрешённый граф.
- Не удаляйте Unity modules/packages только по названию: проверяйте код, сцены, префабы и зависимости.
- Не коммитьте Library/, Temp/, Obj/, Logs/, UserSettings/, IDE cache/solution files и Harness/out, Harness/bin, Harness/obj, Harness/UM.

## Проверка перед удалением

Перед удалением или перемещением проверяйте GUID-ссылки из сцен, префабов, материалов, Terrain layers и ScriptableObjects; загрузку через Resources, AssetDatabase и package installer; build settings и package manifest. Unity assets перемещайте вместе с .meta, сохраняя GUID. Не удаляйте vendor- или экспериментальные файлы только потому, что они не входят в runtime-сборку.
