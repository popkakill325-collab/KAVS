# Материалы Terrain KAVS

**Runtime-набор:** ровно пять PBR-материалов и ровно пять Unity Terrain layers. Порядок индексов фиксирован и совпадает с TerrainColor, InfiniteTerrain, Alphamap и KAVSTerrainLit:

| Index | Layer | Материал | Назначение |
|---:|---|---|---|
| 0 | GRAS | GRAS | Вся трава. Отдельного тёмного/лесного grass layer больше нет. |
| 1 | SOIL | SOIL | Единая почва вместо Dry Soil и Lowland Soil. |
| 2 | LIMESTONE | LIMESTONE | Открытая порода, склоны и горные поверхности. |
| 3 | SAND | SAND | Пляж и подводное песчаное дно. |
| 4 | SNOW | SNOW | Снег на высоких участках гор. |

Старые веса объединяются, а не теряются:
- GRAS получает сумму прежних Bright Grass и Dark Grass весов.
- SOIL получает сумму Dry Soil и Lowland Soil весов.
- SAND объединяет Coastal Sand и Seabed / Underwater Sand; граница берега и подводный переход по высоте сохраняются.
- LIMESTONE и SNOW остаются самостоятельными слоями.

Тёмная трава удалена из runtime целиком. В Terrain нет повторяющихся слоёв, зарезервированных индексов или скрытых шестого-восьмого слоёв.

## Unity assets

Все пять material sets находятся в `Assets/Game/World/Terrain/Materials/KAVS/`:
- `GRAS/GRAS.mat` с BaseColor, Normal и Metal/Smoothness.
- `SOIL/SOIL.mat` с BaseColor, Normal и Metal/Smoothness.
- `LIMESTONE/LIMESTONE.mat` с BaseColor, Normal и Metal/Smoothness.
- `SAND/SAND.mat` с BaseColor, Normal и Metal/Smoothness.
- `SNOW/SNOW.mat` с BaseColor, DirectX Normal, AO, Height и Glossiness.

Снег использует DirectX normal map. OpenGL-вариант сохранён как исходная карта, но в материале не назначен. Roughness, Metallic и обе версии normal остаются рядом как исходники пакета. Glossiness импортируется как линейная grayscale-карта с Alpha From Grayscale, чтобы Terrain Mask Packer мог использовать alpha-канал как smoothness.

## Runtime wiring

- `TerrainPalette.LayerCount` — 5. Индексы: GRAS 0, SOIL 1, LIMESTONE 2, SAND 3, SNOW 4.
- `TerrainMaterialRuntime` владеет runtime `TerrainLayer`, fallback diffuse-текстурами, packed mask maps и экземпляром Terrain material. `InfiniteTerrain` передаёт ему пять source materials в каноническом порядке и назначает полученные layers каждому chunk `TerrainData`; streaming и расчёт общего вертикального диапазона остаются в `InfiniteTerrain`.
- `ChunkJobs.BuildTerrainAlphamapJob` пишет первые четыре веса в alpha0 и только SNOW в alpha1.x.
- `InfiniteTerrain.ApplyTerrainAlphamapBatch` передаёт в Unity ровно пять каналов Alphamap.
- `GameWorld.unity` и `MainMenu.unity` ссылаются на те же пять material GUID.
- PBR mask packing берёт Metallic/Smoothness, AO и Height из карт материалов. Отдельные AO/Height карты не создают дополнительных Terrain layers.

## Import settings

- BaseColor / Albedo: sRGB включён.
- Normal: Texture Type = Normal Map, sRGB выключен; для Snow назначена DirectX normal.
- Metal/Smoothness, AO, Height, Glossiness, Roughness и Metallic: линейные data textures (sRGB выключен).
- Mipmaps включены; повторяемость UV — Repeat; для новых Snow-карт задан trilinear filtering и Aniso 8.
- Не использовать AO как искусственное затемнение поверхности. AO остаётся компонентом mask packing.

## Legacy source data

Исходный Albedo-набор в `Assets/Game/Art/Terrain/Island/` и `Assets/Game/Art/Terrain/Library/` остаётся библиотекой исходников и не определяет runtime layer order. Старые Terrain material folders заменены единым каталогом выше. Material Maker graph files в `Tools/MaterialMaker/KAVS_Terrain_PBR/` остаются редактируемыми исходниками, а не runtime-материалами.

## Validation boundary

Статические проверки подтверждают ссылки GUID, сериализацию, структуру слоёв и расчёт весов. Финальную визуальную проверку Normal, tile size, mask packing, скальных переходов и снега нужно выполнить в Unity Game/Scene view; статический аудит не является Unity Editor test.
