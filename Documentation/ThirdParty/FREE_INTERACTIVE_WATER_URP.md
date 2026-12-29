# Free Interactive Water - URP — сторонний пакет

## Расположение

Пакет хранится изолированно от игрового runtime:

`Assets/ThirdParty/Vefects/FreeInteractiveWater/`

Поставщик: Vefects. Asset Store Product ID: `453944`. Package version: `1.0.2026.12.27` (27 Dec 2026).

Отдельный продукт того же поставщика — Wind VFX - URP (Product ID `398182`) — хранится отдельно в `Assets/ThirdParty/Vefects/WindVFX/`. Его материалы и эффекты не входят в этот пакет.

Содержимое vendor-папки:

- `VFX/` — runtime-код воды, prefab, материалы, меши, шейдеры и текстуры.
- `Demo/` — демонстрационные сцены, окружение, настройки света/post-processing и demo scripts.
- `_ Extra/` — дополнительные ресурсы, сцена и материалы, поставленные внутри того же Asset Store продукта.
- `Free Interactive Water VFX URP - Documentation.pdf` и `_ READ ME - Water.txt` — документация поставщика.

Папки Demo и _ Extra намеренно сохранены вместе с основным runtime: сцены и материалы используют GUID-ссылки на ресурсы пакета. Они не добавлены в Build Settings и не являются игровым контентом KAVS.

## Отношение к текущей системе KAVS

Это сохранённый third-party пакет для изолированной оценки. Он **не заменяет и сейчас не обслуживает** воду KAVS.

- Активная система KAVS остаётся в `Assets/Game/World/Water/`.
- Базовый water surface/rendering backend текущей игры остаётся в `Assets/HardArtcore/ShoreLine/`.
- `KAVSWaterInteractor`, `KAVSWaterFx`, `KAVSUnderwaterController`, buoyancy и KCC bridge не переключены на Vefects API.
- Игровые сцены, bootstrap, материалы, Renderer Data, Build Settings и Project Settings не переключались.
- `Packages/manifest.json` и `Packages/packages-lock.json` не изменялись: отдельная зависимость Package Manager этому Asset Store пакету не добавлялась.

Не переносить исходники Vefects в `Assets/Game/World/Water/` и не смешивать их с ShoreLine. Сравнение или замена активной воды — отдельная задача с отдельным runtime/visual/performance review.

## Требования и настройка URP

Файл поставщика `_ READ ME - Water.txt` заявляет следующие требования:

- Unity `6000.0.23f1` или новее.
- URP 17.
- Render Graph должен быть включён; Compatibility Mode должен быть выключен.
- В URP Asset должны быть включены **Depth Texture** и **Opaque Texture**.
- В сцене нужен baked Reflection Probe с `Blend Distance = 0` и ambient light.
- Добавлять отдельный Renderer Feature вручную не требуется: компонент воды сам ставит свои render passes через URP renderer.

Текущая конфигурация проекта — Unity `6000.7.0f1`, URP `17.7.0`, то есть версии соответствуют заявленному минимуму. Это ещё не заменяет проверку импорта, компиляции шейдеров и sample scene в Unity Editor.

## Runtime entry points и функции

Основной компонент: `VFX/Scripts/Vefects_Water.cs`.

Основной prefab: `VFX/Prefabs/Vefects_Water.prefab`. Поставщик рекомендует разместить prefab в сцене и настроить:

- `Water_Size` — размеры поверхности в метрах.
- `Water_Depth` — глубина water volume в метрах.
- `Intensity` — состояние от 0 до 5: Still, Calm, Hazy, Rough, Dark, Storm; промежуточные значения смешивают соседние пресеты.
- `Wave_Height`, `Wave_Scale`, `Time_Scale`, `Ripple_Strength`, `Foam` — форма и интенсивность поверхности.
- `Show_Lens`, `Show_Above`, `Show_Caustics`, `Show_Bubbles`, `Screen_Reflections` — дополнительные эффекты и стоимость рендеринга.

Основные публичные API, подтверждённые в source:

- `Vefects_Water.Instance.Set_Intensity(level, instant)` — переключение интенсивности и переход между пресетами.
- `Vefects_Water.Instance.Add_Ripple(position, size)` — ripple в точке; система держит до 8 одновременных ripple entries.
- `Vefects_Water.Instance.Get_Water_Height(position)` — высота волновой поверхности с ripple.
- `Vefects_Water.Instance.Is_Underwater(position, out depth)` — проверка подводного положения и глубины.
- `Vefects_Water.At(position)` — поиск водной поверхности, покрывающей точку.

Дополнительные компоненты:

- `Vefects_Water_Mask` — рисуемая calm-area mask: в Scene view можно сглаживать волны локально.
- `Vefects_Water_Buoyancy` — ripple/wake и плавучесть объектов. Для физического движения требуются Rigidbody и Collider. Без Rigidbody компонент может визуально следовать поверхности через Transform; это не физическая замена buoyancy.
- `Water_Pass` — URP RenderGraph passes для lens/caustics/above-depth эффектов. Они создаются и ставятся самим runtime.

По README поставщика входные/выходные звуки не включены: поля Enter Sound и Exit Sound пусты. Amplify Shader Editor нужен только для редактирования исходных shader graphs, не для использования пакета.

## Unity metadata и Git LFS

Пакет перенесён целиком. Внутренние файлы и `.meta` не пересоздавались; GUID vendor-ассетов и GUID корневой папки сохранены. Для нового контейнера `Assets/ThirdParty/Vefects/` использован перемещённый `.meta` исходной папки `Assets/Vefects/`, поэтому GUID также сохранён.

Модели, текстуры, шрифты, HDR/lightmaps и PDF поставляются через Git LFS. После clone/pull выполните:

```bash
git lfs install
git lfs pull
```

Не открывайте Demo scene, пока LFS-объекты не загружены полностью: Git LFS pointer-файл не является рабочей текстурой, моделью или PDF.

## Статус проверки

- [x] Импорт выявлен как отдельный commit `WATER`.
- [x] Все ресурсы одного продукта `453944 / Free Interactive Water - URP`; в этом импорте не обнаружен отдельный Wind VFX пакет.
- [x] Пакет перемещён в `Assets/ThirdParty/Vefects/FreeInteractiveWater/`.
- [x] Demo и _ Extra сохранены вместе с runtime-ресурсами.
- [x] Исходные folder metadata, package subtree и внутренние GUID сохранены.
- [x] Собственная KAVS Water, ShoreLine и Grass packages не изменены.
- [x] Package Manager manifest/lock не изменены.
- [ ] Проверить Unity Editor import и отсутствие shader/compiler errors.
- [ ] Открыть Demo scenes и проверить surface/underwater transitions, lens, caustics, ripple и buoyancy.
- [ ] Измерить GPU/CPU cost на целевом KAVS renderer и сравнить с текущим ShoreLine path перед любым решением об интеграции.

Репозиторная проверка не выполняет Unity Editor, Play Mode, GPU capture или Profiler. До завершения этих проверок пакет считается изолированным vendor source, а не утверждённой runtime-системой.
