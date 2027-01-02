// Заглушки Unity Terrain: только API, который использует InfiniteTerrain,
// чтобы Terrain backend компилировался и проверялся в Harness вне Unity.
using System;

namespace UnityEngine
{
    public enum TerrainLayerSmoothnessSource
    {
        ConstantMultipliedByDiffuseAlpha,
        DiffuseAlphaChannel,
        ConstantOnly
    }

    public class TerrainLayer : Object
    {
        public Texture2D diffuseTexture;
        public Texture2D normalMapTexture;
        public Texture2D maskMapTexture;
        public Vector2 tileSize, tileOffset;
        public Vector4 maskMapRemapMin, maskMapRemapMax;
        public float metallic, smoothness, normalScale;
        public TerrainLayerSmoothnessSource smoothnessSource;
    }

    public class TerrainData : Object
    {
        public int heightmapResolution = 33, alphamapResolution = 512, baseMapResolution = 1024;
        public Vector3 size = new Vector3(1000f, 600f, 1000f);
        public TerrainLayer[] terrainLayers = new TerrainLayer[0];
        public int alphamapLayers => terrainLayers.Length;
        public float[,] lastHeights;
        public float[,,] lastAlphamaps;
        public int alphamapUploadCalls;
        public int alphamapRowsUploaded;
        public int alphamapUploadAttempts;
        public int failAlphamapOnAttempt = -1;
        public int syncHeightmapAttempts;
        public int syncHeightmapFailuresRemaining;
        public static float SetAlphamapsTimeAdvanceSeconds;
        public bool usedDelayedSetHeights;
        public bool heightmapSynchronized;

        public float GetInterpolatedHeight(float x, float y)
        {
            if (lastHeights == null)
                throw new InvalidOperationException("Terrain heightmap has not been populated.");

            float fx = Math.Max(0f, Math.Min(1f, x)) * (lastHeights.GetLength(1) - 1);
            float fy = Math.Max(0f, Math.Min(1f, y)) * (lastHeights.GetLength(0) - 1);
            int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
            int x1 = Math.Min(x0 + 1, lastHeights.GetLength(1) - 1);
            int y1 = Math.Min(y0 + 1, lastHeights.GetLength(0) - 1);
            float tx = fx - x0, ty = fy - y0;
            float a = lastHeights[y0, x0] + (lastHeights[y0, x1] - lastHeights[y0, x0]) * tx;
            float b = lastHeights[y1, x0] + (lastHeights[y1, x1] - lastHeights[y1, x0]) * tx;
            return (a + (b - a) * ty) * size.y;
        }

        public void SetHeights(int xBase, int yBase, float[,] heights)
        {
            lastHeights = (float[,])heights.Clone();
            heightmapSynchronized = true;
        }

        public void SetHeightsDelayLOD(int xBase, int yBase, float[,] heights)
        {
            lastHeights = (float[,])heights.Clone();
            usedDelayedSetHeights = true;
            heightmapSynchronized = false;
        }

        public void SyncHeightmap()
        {
            syncHeightmapAttempts++;
            if (syncHeightmapFailuresRemaining > 0)
            {
                syncHeightmapFailuresRemaining--;
                throw new InvalidOperationException("Injected TerrainData.SyncHeightmap failure for Terrain lifecycle tests.");
            }
            if (!usedDelayedSetHeights)
                throw new InvalidOperationException("SyncHeightmap requires SetHeightsDelayLOD in this harness.");
            heightmapSynchronized = true;
        }

        public void SetAlphamaps(int x, int y, float[,,] map)
        {
            alphamapUploadAttempts++;
            if (failAlphamapOnAttempt > 0 && alphamapUploadAttempts == failAlphamapOnAttempt)
                throw new InvalidOperationException("Injected TerrainData.SetAlphamaps failure for Terrain lifecycle tests.");
            if (map == null)
                throw new ArgumentNullException(nameof(map));
            if (map.GetLength(2) != alphamapLayers)
                throw new ArgumentException("Alphamap layer count " + map.GetLength(2) + " != terrainLayers " + alphamapLayers);

            int rows = map.GetLength(0);
            int columns = map.GetLength(1);
            if (x < 0 || y < 0 || x + columns > alphamapResolution || y + rows > alphamapResolution)
                throw new ArgumentOutOfRangeException(nameof(map), "Alphamap region exceeds alphamapResolution");

            if (lastAlphamaps == null ||
                lastAlphamaps.GetLength(0) != alphamapResolution ||
                lastAlphamaps.GetLength(1) != alphamapResolution ||
                lastAlphamaps.GetLength(2) != alphamapLayers)
                lastAlphamaps = new float[alphamapResolution, alphamapResolution, alphamapLayers];

            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                    for (int layer = 0; layer < alphamapLayers; layer++)
                        lastAlphamaps[y + row, x + column, layer] = map[row, column, layer];

            alphamapUploadCalls++;
            alphamapRowsUploaded += rows;
            Time.unscaledTime += SetAlphamapsTimeAdvanceSeconds;
        }
    }

    public class Terrain : Behaviour
    {
        public float heightmapPixelError, basemapDistance;
        public int heightmapMaximumLOD;
        public bool drawInstanced, drawTreesAndFoliage;
        public bool drawHeightmap = true;
        public Rendering.ShadowCastingMode shadowCastingMode;
        public Material materialTemplate;
        public TerrainData terrainData;

        public void SetNeighbors(Terrain left, Terrain top, Terrain right, Terrain bottom) { }

        public static GameObject CreateTerrainGameObject(TerrainData data)
        {
            var go = new GameObject("Terrain");
            go.AddComponent<Terrain>().terrainData = data;
            go.AddComponent<TerrainCollider>().terrainData = data;
            return go;
        }
    }

    public class TerrainCollider : Collider
    {
        public TerrainData terrainData;
    }
}


namespace HardArtcore.ShoreLine
{
    public enum WaveDistance { Auto, Medium, LongCompact }
    public enum MeshSource { Generated }

    public sealed class WaterSurface : UnityEngine.MonoBehaviour
    {
        public bool OceanMode { get; set; }
        public UnityEngine.Camera FollowCamera { get; set; }
        public WaveDistance WaveDistance { get; set; }
        public MeshSource MeshSource { get; set; }
        public void RefreshWaveCache() { }
    }
}
