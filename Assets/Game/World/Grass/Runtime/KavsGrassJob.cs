using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using MicahW.PointGrass;

namespace KAVS.World
{
    /// <summary>
    /// Builds Micah Wilder Point Grass Renderer MeshPoint records for one streamed Terrain chunk.
    /// The output layout is the vendor's 56-byte MeshPoint contract consumed by its Shader Graph.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    struct BuildPointGrassTileJob : IJob
    {
        [ReadOnly, DeallocateOnJobCompletion] public NativeArray<float> heights;
        [ReadOnly, DeallocateOnJobCompletion] public NativeArray<float> grassWeights;
        // Shared persistent sample owned by KavsGrass. It stays cached between Terrain chunks.
        [ReadOnly] public NativeArray<float4> groundTexturePixels;
        public int groundTextureSize;
        public float2 groundTextureTileSize;
        public float2 groundTextureTileOffset;

        public NativeArray<PointGrassCommon.MeshPoint> points;
        public NativeArray<int> outputCount;

        public int heightResolution;
        public int alphaResolution;
        public int candidateCount;
        public float3 terrainSize;
        public float densityCutoff;
        public float minimumUpDot;
        public float2 lengthMapping;
        public uint seed;

        public void Execute()
        {
            var random = new Unity.Mathematics.Random(seed == 0u ? 1u : seed);
            float2 start = random.NextFloat2();
            int accepted = 0;

            for (int i = 0; i < candidateCount; i++)
            {
                // A deterministic R2 sequence avoids visible rows while keeping each tile reproducible.
                float2 uv = math.frac(start + (i + 1) * new float2(0.7548776662f, 0.5698402910f));
                uv = math.saturate(uv + (random.NextFloat2() - 0.5f) * 0.012f);

                if (!TrySample(uv, out float3 position, out float3 normal, out float cover, out float4 ground))
                    continue;

                if (normal.y < minimumUpDot || cover <= densityCutoff)
                    continue;

                // The vendor distributes points against actual surface area. Candidates are
                // pre-sized by 1/minimumUpDot, so this bounded probability restores that area ratio.
                float bladeMask = math.saturate((cover - densityCutoff) / math.max(1f - densityCutoff, 0.001f));
                float density = bladeMask * minimumUpDot / math.max(normal.y, minimumUpDot);
                if (random.NextFloat() > density)
                    continue;

                // Match the vendor Terrain path: blade length uses the cutoff-normalized grass mask.
                float bladeLength = math.lerp(lengthMapping.x, lengthMapping.y, bladeMask);
                var point = new PointGrassCommon.MeshPoint(
                    new UnityEngine.Vector3(position.x, position.y, position.z),
                    new UnityEngine.Vector3(normal.x, normal.y, normal.z),
                    new UnityEngine.Color(ground.x, ground.y, ground.z, ground.w),
                    new UnityEngine.Vector4(position.x, position.z, bladeLength, random.NextFloat()));

                points[accepted++] = point;
            }

            outputCount[0] = accepted;
        }

        bool TrySample(float2 uv, out float3 position, out float3 normal, out float cover, out float4 ground)
        {
            float hx = uv.x * (heightResolution - 1);
            float hz = uv.y * (heightResolution - 1);
            int x0 = math.min((int)hx, heightResolution - 2);
            int z0 = math.min((int)hz, heightResolution - 2);
            float fx = hx - x0;
            float fz = hz - z0;

            float h00 = heights[z0 * heightResolution + x0] * terrainSize.y;
            float h10 = heights[z0 * heightResolution + x0 + 1] * terrainSize.y;
            float h01 = heights[(z0 + 1) * heightResolution + x0] * terrainSize.y;
            float h11 = heights[(z0 + 1) * heightResolution + x0 + 1] * terrainSize.y;

            float h = math.lerp(math.lerp(h00, h10, fx), math.lerp(h01, h11, fx), fz);
            float dx = math.lerp(h10 - h00, h11 - h01, fz) / (terrainSize.x / (heightResolution - 1));
            float dz = math.lerp(h01 - h00, h11 - h10, fx) / (terrainSize.z / (heightResolution - 1));
            normal = math.normalize(new float3(-dx, 1f, -dz));

            float ax = uv.x * (alphaResolution - 1);
            float az = uv.y * (alphaResolution - 1);
            int ax0 = math.min((int)ax, alphaResolution - 2);
            int az0 = math.min((int)az, alphaResolution - 2);
            float afx = ax - ax0;
            float afz = az - az0;
            float a00 = grassWeights[az0 * alphaResolution + ax0];
            float a10 = grassWeights[az0 * alphaResolution + ax0 + 1];
            float a01 = grassWeights[(az0 + 1) * alphaResolution + ax0];
            float a11 = grassWeights[(az0 + 1) * alphaResolution + ax0 + 1];
            cover = math.saturate(math.lerp(math.lerp(a00, a10, afx), math.lerp(a01, a11, afx), afz));

            float2 localXZ = new float2(uv.x * terrainSize.x, uv.y * terrainSize.z);
            float2 groundUv = localXZ / math.max(groundTextureTileSize, new float2(0.001f)) +
                              groundTextureTileOffset;
            ground = SampleGroundTexture(groundUv);

            position = new float3(localXZ.x, h, localXZ.y);
            return math.all(math.isfinite(position)) && math.all(math.isfinite(normal)) && math.isfinite(cover);
        }

        float4 SampleGroundTexture(float2 uv)
        {
            int size = math.max(1, groundTextureSize);
            if (size == 1)
                return groundTexturePixels[0];

            // Match repeat-wrapped TerrainLayer diffuse sampling, including bilinear filtering.
            float2 pixel = math.frac(uv) * size - 0.5f;
            int x0 = (int)math.floor(pixel.x);
            int y0 = (int)math.floor(pixel.y);
            float2 blend = math.frac(pixel);
            int x1 = WrapIndex(x0 + 1, size);
            int y1 = WrapIndex(y0 + 1, size);
            x0 = WrapIndex(x0, size);
            y0 = WrapIndex(y0, size);

            float4 c00 = groundTexturePixels[y0 * size + x0];
            float4 c10 = groundTexturePixels[y0 * size + x1];
            float4 c01 = groundTexturePixels[y1 * size + x0];
            float4 c11 = groundTexturePixels[y1 * size + x1];
            return math.lerp(math.lerp(c00, c10, blend.x),
                             math.lerp(c01, c11, blend.x), blend.y);
        }

        static int WrapIndex(int value, int size)
        {
            int wrapped = value % size;
            return wrapped < 0 ? wrapped + size : wrapped;
        }
    }
}
