# Материалы Terrain KAVS

**Статус:** спецификация текущего утверждённого набора исходных Albedo и соответствия runtime palette. Проверено по TerrainPalette.cs, InfiniteTerrain.cs и текущему дереву Assets/Game/Art/Terrain.

## Исходный Albedo набор

| Назначение | Файл | Seed |
|---|---|---:|
| Прибрежный песок | CoastalSand_Albedo_Seed22009.png | 22009 |
| Сухой грунт | DrySoil_Albedo_Seed21010.png | 21010 |
| Яркая трава | GrassBright_Albedo_Seed25011.png | 25011 |
| Тёмная трава (локальные теневые/лесные пятна) | GrassDark_Albedo_Seed25015.png | 25015 |
| Известняк | Limestone_Albedo_Seed23016.png | 23016 |
| Влажный грунт низин | Soil_Albedo_Seed1007.png | 1007 |
| Подводный песок / seabed | UnderwaterSand_Albedo_Seed28017.png | 28017 |

Исходники находятся в Assets/Game/Art/Terrain/Island/ и Assets/Game/Art/Terrain/Library/. Текстуры хранятся через Git LFS: размер 131–132 байта в Git tree — это LFS pointer, а не размер реальной картинки. Для Unity обязательно выполнить git lfs pull.

## Runtime Terrain layers

TerrainColor.LayerCount задаёт восемь слотов:

1. Bright grass.
2. Dark grass.
3. Limestone.
4. Dry soil.
5. Coastal sand.
6. Seabed / underwater sand.
7. Lowland soil.
8. Snow.

Runtime palette и веса находятся в Assets/Game/World/Terrain/Runtime/TerrainPalette.cs. Код использует один limestone layer для открытой породы; отдельного granite splat layer нет. Восьмой слот зарезервирован под снег. Не возвращать Granite в runtime palette только потому, что старые эксперименты или библиотечная текстура ещё присутствуют.

Dark grass — локальная маска затемнения травы, а не основной повсеместный слой. Lowland soil ограничен низкими и относительно пологими участками. Подводный sand/seabed связан с высотой относительно уровня воды; его нельзя назначать обычной сухой поверхности как основной песок.

## Unity material assets

Runtime InfiniteTerrain имеет отдельные ссылки на bright/dark grass, limestone, dry soil, coastal sand, ocean sand и lowland soil materials. Материалы и карты лежат в Assets/Game/World/Terrain/Materials/.

В проекте присутствуют две отдельные папки с Grass_Bright.mat — GRAS WHITE и GRAS WHYTE 1. Обе имеют разные GUID и обе GUID встречаются в GameWorld.unity; поэтому это не безопасные дубликаты для удаления без переназначения scene references.

## Material Maker

Поддерживаемые графы находятся в Tools/MaterialMaker/KAVS_Terrain_PBR/:

- Grass_Bright.ptex
- Limestone.ptex
- Sand_Coastal.ptex
- Sand_Underwater.ptex
- Soil_Dry.ptex
- Soil_Moist_Lowland.ptex

Корневые KAVS_PBR_*.ptex — отдельные сохранённые graph experiments. Они не являются runtime Terrain assets; сохранять их, пока не подтверждено, какие исходники владелец проекта хочет архивировать или удалить.

## Import / validation

- Для исходного Albedo принят RGB 1024×1024; Albedo импортируется как sRGB.
- Mipmaps включены; UV wrap — Repeat; filtering — Trilinear; Aniso Level — 4, если конкретная Texture Import Settings не задаёт иное.
- Не генерировать Normal из цветового рисунка автоматически: цветовые мазки не являются height data.
- Проверять визуальные переходы и повторяемость в Unity Scene/Game view. Документ описывает назначение карт, но не подтверждает качество рендера в текущем Editor.

## Не удалять автоматически

- Granite_Albedo_Seed23015.png и старые Rock_Albedo/grass variants в Library: они не входят в текущий runtime layer order, но могут оставаться исходниками/вариантами для будущей работы.
- Unity material folders и их .meta: scene GUID references должны быть проверены и переназначены до удаления.
- Root .ptex graph files: это source data, не build cache.
