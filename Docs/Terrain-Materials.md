# KAVS — библиотека материалов рельефа

## Структура

- `Assets/Game/Art/Terrain/Island/Grass` — 14 травяных и грунтово-растительных вариантов: Dry01–03, FrozenGrass, Grass01–06, GrassLeafs01–02, SoilMoss, SoilWeeds.
- `Assets/Game/Art/Terrain/Island/Sand` — 12 песчаных вариантов Sand01–Sand12.
- `Assets/Game/Art/Terrain/Library/Soil` — 8 резервных материалов: Clay, Ground01–02, SandySoil, SoilGravel01–04.
- `Assets/Game/Art/Terrain/Library/Rocks` — 3 резервных покрытия: GroundStones01–02, MossStones.
- `Assets/Game/Art/Terrain/Library/Special` — 5 специальных материалов: Burnt, Lava, Mars, Salt, Snow.

Сохранены все 42 исходных материала и 121 относящаяся к ним TGA-карта. Текстуры и материалы перемещаются вместе с исходными .meta: GUID остаются прежними, ссылки между материалами и картами сохраняются.

## Что реально использует игровой мир сейчас

- `InfiniteTerrain.SetupUnityTerrain()` создаёт восемь временных однотонных TerrainLayer из цветов `TerrainPalette`. Импортированные материалы Yughues пока не назначены на Terrain и не участвуют в рендеринге острова.
- Вес слоёв задаёт `BuildTerrainAlphamapJob`; это логика переходов по высоте, влажности и уклону, а не ссылки на импортированные материалы.
- Камни, стволы и кроны строятся процедурно из меша и цветов вершин. Шейдер `KAVS/Props` не использует карты из библиотеки Yughues; detail noise для него генерируется в памяти.
- Вода использует отдельные ресурсы ShoreLine. Их текстуры не тронуты.

## Правило использования

Папки Island/Grass и Island/Sand — выбранные кандидаты для островного набора, но пока это библиотека, а не подключённые игровые слои. Исходные Yughues .mat сделаны под старый Built-in Standard shader; перед использованием в URP следует подключать их albedo к отдельным URP TerrainLayer, а normal/specular не включать автоматически. Остальные материалы оставлены в Library для последующих биомов и вариантов острова.