# Point Grass Renderer — сторонний пакет

## Расположение в KAVS

Пакет хранится отдельно от собственного игрового кода:

`Assets/ThirdParty/PointGrassRenderer/`

Основные части пакета:

- `Runtime/` — runtime-компоненты и ресурсы, включая `PointGrassRenderer.cs`, распределение точек, displacement/wind scripts и Shader Graph.
- `Editor/` — инспектор и редакторские инструменты Point Grass Renderer.
- `Runtime/Demo/` — демонстрационные материалы, terrain asset, prefab и sample scene.
- `Point Grass Renderer - Documentation.pdf` — документация поставщика.

Поставщик: Micah Wilder. Пакет: [Point Grass Renderer (Unity Asset Store, ID 207854)](https://assetstore.unity.com/packages/3d/vegetation/point-grass-renderer-207854).

## Роль относительно KAVS

Это изолированный vendor-пакет для оценки и возможного использования. Он **не заменяет** собственную систему KAVS:

- Собственная система остаётся в `Assets/Game/World/Grass/`.
- Point Grass Renderer не подключён к `InfiniteTerrain`, генерации Terrain, стримингу чанков или игровому bootstrap.
- Никакие игровые сцены и runtime-компоненты KAVS не переключены на этот renderer.
- Demo assets остаются внутри vendor-папки и не являются частью игровых сцен/Build Settings.

Не переносить исходники пакета в `Assets/Game/World/Grass/` и не смешивать vendor-код с KAVS runtime. Интеграцию выполнять отдельным изменением после проверки Unity Editor и реального профиля производительности.

## Состав и технические точки входа

- `Runtime/Scripts/PointGrassRenderer.cs` — основной renderer.
- `Runtime/Scripts/Common/` — распределение точек и общие данные.
- `Runtime/Scripts/Effects/PointGrassWind.cs` — управление параметрами ветра.
- `Runtime/Scripts/Effects/PointGrassDisplacementManager.cs` и `PointGrassDisplacer.cs` — displacement grass от объектов.
- `Runtime/Shaders/` — основной Shader Graph и subgraphs.
- `Editor/PointGrassRendererEditor.cs` — custom editor.

Исходники используют GPU buffers и процедурный/инстансный путь рендеринга. Это отдельная модель от текущего KAVS grass pipeline; её поведение, стоимость и масштабирование на плотных чанках KAVS не подтверждены.

## Совместимость и ограничения проверки

На момент импорта в Asset Store listing указывал URP 10.2.2+ и версию пакета 1.1.0 (обновление 27 декабря 2021 года). Репозиторий использует Unity 6000.7.0f1 и URP 17.7.0. Совместимость с этой конкретной версией Unity/URP **не считается подтверждённой**, пока пакет не импортирован и не проверен в Unity Editor.

Runtime asmdef не объявляет дополнительных assembly references. Editor asmdef содержит GUID-based assembly reference; его разрешение и успешная компиляция должны быть подтверждены в Unity Editor. Наличие Shader Graph assets и установленного URP/Shader Graph само по себе не доказывает, что все vendor scripts и графы корректно работают на текущем Editor.

## Unity metadata и Git LFS

Папка пакета перемещена вместе с исходным `.meta`; все внутренние файлы и их `.meta` сохранены без изменения. GUID исходной папки и asset metadata не регенерировались. Создан только новый `Assets/ThirdParty.meta` для каталога-контейнера.

Модели, текстуры и PDF поставляются через Git LFS. После clone нужно выполнить `git lfs pull` до открытия проекта в Unity, иначе часть бинарных ресурсов будет представлена LFS pointer-файлами.

## Статус

- [x] Пакет отделён от каталога `Assets/Packages` и размещён в `Assets/ThirdParty/PointGrassRenderer/`.
- [x] Сохранены исходное содержимое и Unity GUID пакета.
- [x] Добавлена документация о расположении и ownership.
- [x] Изменения Package Manager, возникшие при импорте, возвращены к состоянию до импорта: отдельная зависимость для этого asset не добавлялась.
- [ ] Проверить разрешение Editor asmdef reference и compile в Unity 6000.7.0f1.
- [ ] Открыть sample scene и проверить renderer, wind и displacement.
- [ ] Снять GPU/CPU профили на representative KAVS terrain chunks до решения об интеграции.

Репозиторная проверка не заменяет Unity Editor/Play Mode и GPU profiling. До завершения этих проверок пакет считается сохранённым third-party source, а не утверждённой частью runtime KAVS.
