Тестовый стенд (вне Unity). Нужны: dotnet SDK 8 и исходники Unity.Mathematics
(git clone https://github.com/Unity-Technologies/Unity.Mathematics, папка src/Unity.Mathematics -> Harness/UM).
Сборка: ./build.sh <путь к Assets/LowPolyLand/Runtime> Tests/CoreTest.cs out/h.dll   (для CoreTest/RiverRibbonTest
добавь EXCL='InfiniteLowPolyTerrain|TerrainPresets'), затем dotnet out/h.dll (рядом нужен h.runtimeconfig.json).
Тесты: CoreTest, RiverRibbonTest, IntegrationTest.
