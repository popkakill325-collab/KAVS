using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using KAVS.World;

public static class Program
{
    static InfiniteTerrain terrain;
    static int fails;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static void Check(string name, bool ok, string info)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  " + info);
        if (!ok) fails++;
    }

    static object Get(object instance, string name)
    {
        var field = instance.GetType().GetField(name, Flags);
        if (field == null) throw new Exception("Missing field: " + name);
        return field.GetValue(instance);
    }

    static object Call(string method, params object[] args)
    {
        var info = typeof(InfiniteTerrain).GetMethod(method, Flags);
        if (info == null) throw new Exception("Missing method: " + method);
        return info.Invoke(terrain, args);
    }

    static int Count(object value)
    {
        return (int)value.GetType().GetProperty("Count").GetValue(value);
    }

    static int Pending()
    {
        int syncQueueCount = Count(Get(terrain, "terrainHeightmapSyncQueue"));
        int syncHead = (int)Get(terrain, "terrainHeightmapSyncHead");
        int pendingSyncs = Math.Max(0, syncQueueCount - syncHead);
        int maintenanceCount = Count(Get(terrain, "activeMaintenanceQueue"));
        int maintenanceHead = (int)Get(terrain, "activeMaintenanceHead");
        int neighborCount = Count(Get(terrain, "terrainNeighborRefreshQueue"));
        int neighborHead = (int)Get(terrain, "terrainNeighborRefreshHead");
        return Count(Get(terrain, "pending")) + Count(Get(terrain, "propPending")) + pendingSyncs +
            Math.Max(0, maintenanceCount - maintenanceHead) + Math.Max(0, neighborCount - neighborHead);
    }

    static void Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Time.unscaledTime += 0.05f;
            Call("LateUpdate");
        }
    }

    static bool Settle(int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            Frames(1);
            bool surfaceQueued = (int)Get(terrain, "queueHead") < Count(Get(terrain, "queue"));
            bool propsQueued = (int)Get(terrain, "propQueueHead") < Count(Get(terrain, "propQueue"));
            if (Pending() == 0 && !surfaceQueued && !propsQueued)
            {
                Frames(6);
                if (Pending() == 0) return true;
            }
        }
        return false;
    }

    static void TerrainStreamingTest()
    {
        var worldObject = new GameObject("TerrainWorld");
        terrain = worldObject.AddComponent<InfiniteTerrain>();
        var target = new GameObject("TerrainPlayer");
        target.transform.position = new Vector3(40f, 60f, 40f);
        terrain.target = target.transform;
        terrain.viewRadius = 5;
        terrain.unloadMargin = 1;
        terrain.treeRadius = 1;
        terrain.maxJobsInFlight = 6;
        terrain.maxApplicationsPerSystemPerFrame = 4;
        terrain.terrainHeightmapPixelError = 12f;
        terrain.terrainHeightmapMaximumLOD = 1;

        Call("OnEnable");
        bool settled = Settle(900);
        Check("Terrain streaming settles with no queued work", settled, "pending jobs=" + Pending());

        var budgetStartField = typeof(InfiniteTerrain).GetField("mainThreadWorkStartTime", Flags);
        var budgetCheckMethod = typeof(InfiniteTerrain).GetMethod("HasMainThreadWorkBudget", Flags);
        float previousBudget = terrain.mainThreadWorkBudgetMilliseconds;
        terrain.mainThreadWorkBudgetMilliseconds = 1f;
        budgetStartField.SetValue(terrain, Time.realtimeSinceStartupAsDouble - 0.002);
        bool budgetStopsAdditionalApply = !(bool)budgetCheckMethod.Invoke(terrain, null);
        Check("Terrain apply budget blocks another operation after its time slice",
            budgetStopsAdditionalApply, "simulated elapsed time=2 ms, budget=1 ms");
        budgetStartField.SetValue(terrain, Time.realtimeSinceStartupAsDouble);
        terrain.mainThreadWorkBudgetMilliseconds = previousBudget;

        int allocationsAfterInitialStream = Unity.Collections.NativeArray<float>.TotalAllocations;
        int pooledTerrainBuffers = Count(Get(terrain, "terrainBufferPool"));
        Check("Terrain staging pool respects the in-flight job limit",
            pooledTerrainBuffers <= terrain.maxTotalJobsInFlight,
            "pooled=" + pooledTerrainBuffers + " max jobs=" + terrain.maxTotalJobsInFlight);
        target.transform.position = new Vector3(104f, 60f, 40f);
        Call("LateUpdate");
        int maintenanceCount = Count(Get(terrain, "activeMaintenanceQueue"));
        int maintenanceHead = (int)Get(terrain, "activeMaintenanceHead");
        int maintenanceLimit = (int)typeof(InfiniteTerrain).GetField(
            "MaxActiveChunkMaintenancePerFrame", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        Check("moving the player spreads active chunk maintenance across frames",
            maintenanceHead > 0 && maintenanceCount > maintenanceHead && maintenanceHead <= maintenanceLimit,
            "processed=" + maintenanceHead + " remaining=" + Math.Max(0, maintenanceCount - maintenanceHead) +
            " per-frame limit=" + maintenanceLimit);
        bool movedAndSettled = Settle(900);
        Check("active chunk and Terrain neighbor maintenance queues drain",
            Count(Get(terrain, "activeMaintenanceQueue")) == 0 &&
            Count(Get(terrain, "terrainNeighborRefreshQueue")) == 0 &&
            Count(Get(terrain, "terrainNeighborRefreshSet")) == 0,
            "maintenance and neighbor queues are empty after streaming settles");
        int allocationsAfterMove = Unity.Collections.NativeArray<float>.TotalAllocations;
        Check("Terrain staging buffers are reused while streaming to a new chunk origin",
            movedAndSettled && pooledTerrainBuffers > 0 &&
            allocationsAfterMove == allocationsAfterInitialStream,
            "pool before move=" + pooledTerrainBuffers +
            " height buffer allocations before=" + allocationsAfterInitialStream +
            " after=" + allocationsAfterMove);

        target.transform.position = new Vector3(40f, 60f, 40f);
        Settle(900);

        var active = (IDictionary)Get(terrain, "active");
        int expectedTiles = 0;
        for (int z = -terrain.viewRadius; z <= terrain.viewRadius; z++)
            for (int x = -terrain.viewRadius; x <= terrain.viewRadius; x++)
                if (x * x + z * z <= terrain.viewRadius * terrain.viewRadius)
                    expectedTiles++;

        int tileCount = 0, heightmaps = 0, alphamaps = 0, eightLayerMaps = 0, configuredRenderTiles = 0;
        int synchronizedHeightmaps = 0, delayedHeightmapUploads = 0;
        int nearLodTiles = 0, farLodTiles = 0;
        float worstWeightSum = 0f;
        foreach (DictionaryEntry entry in active)
        {
            tileCount++;
            int cx = (int)Get(entry.Key, "x");
            int cz = (int)Get(entry.Key, "y");
            bool distant = cx * cx + cz * cz > 9;
            float expectedPixelError = distant ? 24f : 12f;
            var terrainComponent = Get(entry.Value, "terrain") as Terrain;
            if (distant) farLodTiles++;
            else nearLodTiles++;
            if (terrainComponent != null &&
                Math.Abs(terrainComponent.heightmapPixelError - expectedPixelError) < 1e-4f &&
                terrainComponent.heightmapMaximumLOD == 1 &&
                Math.Abs(terrainComponent.basemapDistance - 128f) < 1e-4f &&
                terrainComponent.drawInstanced)
                configuredRenderTiles++;
            var data = Get(entry.Value, "terrainData") as TerrainData;
            if (data == null) continue;
            if (data.lastHeights != null && data.lastHeights.GetLength(0) == 65) heightmaps++;
            if (data.usedDelayedSetHeights) delayedHeightmapUploads++;
            if (data.heightmapSynchronized) synchronizedHeightmaps++;
            if (data.lastAlphamaps == null) continue;
            alphamaps++;
            if (data.alphamapLayers == 8 && data.lastAlphamaps.GetLength(2) == 8) eightLayerMaps++;
            for (int z = 0; z < 64; z += 9)
                for (int x = 0; x < 64; x += 7)
                {
                    float sum = 0f;
                    for (int layer = 0; layer < 8; layer++)
                        sum += data.lastAlphamaps[z, x, layer];
                    worstWeightSum = Math.Max(worstWeightSum, Math.Abs(sum - 1f));
                }
        }

        Check("asynchronous terrain streaming preserves every requested tile",
            tileCount == expectedTiles, "expected=" + expectedTiles + " actual=" + tileCount);

        var centerData = (TerrainData)Get(active[new Unity.Mathematics.int2(0, 0)], "terrainData");
        const float sampleX = 40.375f;
        const float sampleZ = 45.625f;
        float expectedTerrainSample = (float)Get(terrain, "terrainMinHeight") +
            centerData.GetInterpolatedHeight(sampleX / 64f, sampleZ / 64f);
        float actualTerrainSample = terrain.SampleHeight(sampleX, sampleZ);
        Check("active Terrain height queries use the synchronized heightmap",
            Math.Abs(actualTerrainSample - expectedTerrainSample) < 1e-4f,
            "sampled from chunk (0,0) TerrainData");

        float fallbackX = 100000.375f, fallbackZ = -100000.625f;
        float expectedFallback = KAVS.World.WorldField.Height(
            fallbackX, fallbackZ, (KAVS.World.NoiseParams)Get(terrain, "noiseParams"));
        float actualFallback = terrain.SampleHeight(fallbackX, fallbackZ);
        Check("height queries outside active chunks retain the canonical WorldField fallback",
            Math.Abs(actualFallback - expectedFallback) < 1e-4f,
            "sampled outside the streamed radius");
        Check("every active tile receives a 65x65 heightmap",
            tileCount > 0 && heightmaps == tileCount, "tiles=" + tileCount + " heightmaps=" + heightmaps);
        Check("every active heightmap uses delayed upload and completes LOD synchronization",
            synchronizedHeightmaps == tileCount && delayedHeightmapUploads == tileCount,
            "tiles=" + tileCount + " delayed uploads=" + delayedHeightmapUploads +
            " synchronized=" + synchronizedHeightmaps);
        Check("every active tile receives all eight palette layers",
            alphamaps == tileCount && eightLayerMaps == tileCount,
            "tiles=" + tileCount + " alphamaps=" + alphamaps);
        Check("Terrain alphamap weights are normalized",
            worstWeightSum < 1e-4f, "worst |sum-1|=" + worstWeightSum);
        Check("near Terrain keeps selected pixel error and distant Terrain uses 24 px",
            nearLodTiles > 0 && farLodTiles > 0 && configuredRenderTiles == tileCount,
            "tiles=" + tileCount + " near=" + nearLodTiles +
            " far=" + farLodTiles + " correctly configured=" + configuredRenderTiles);

        terrain.viewRadius = 22;
        Check("Terrain streaming radius respects its explicit safety cap",
            terrain.EffectiveViewRadius == terrain.terrainViewRadiusLimit && terrain.viewRadius == 22,
            "effective=" + terrain.EffectiveViewRadius + " limit=" + terrain.terrainViewRadiusLimit);

        int pooledBeforeShutdown = Count(Get(terrain, "terrainBufferPool"));
        Call("OnDisable");
        Check("shutdown completes and releases pending generation jobs",
            Pending() == 0, "pending jobs=" + Pending());
        Check("shutdown releases every pooled Terrain staging buffer",
            Count(Get(terrain, "terrainBufferPool")) == 0,
            "pooled before shutdown=" + pooledBeforeShutdown);

        // A mismatched top entry must not evict a compatible buffer deeper in the pool.
        terrain.maxJobsInFlight = 10;
        terrain.maxTotalJobsInFlight = 9;
        var reusable = new PropBuffers(96);
        var mismatched = new PropBuffers(192);
        Call("ReturnPropBuffers", reusable);
        Call("ReturnPropBuffers", mismatched);

        var rented = (PropBuffers)Call("RentPropBuffers", 96);
        Check("Props buffer pool finds matching capacity below a mismatched entry",
            ReferenceEquals(rented, reusable) && Count(Get(terrain, "propBufferPool")) == 1,
            "reused 96-capacity buffer; retained 192-capacity buffer");
        Call("ReturnPropBuffers", rented);

        int propsPoolLimit = Math.Min(terrain.maxTotalJobsInFlight, Math.Max(1, terrain.maxJobsInFlight / 2));
        for (int i = 0; i < 6; i++)
            Call("ReturnPropBuffers", new PropBuffers(300 + i));
        int propsPoolCount = Count(Get(terrain, "propBufferPool"));
        Check("Props buffer pool respects the props job concurrency ceiling",
            propsPoolCount <= propsPoolLimit,
            "pooled=" + propsPoolCount + " limit=" + propsPoolLimit);

        var propsPool = (IList)Get(terrain, "propBufferPool");
        for (int i = 0; i < propsPool.Count; i++)
            ((PropBuffers)propsPool[i]).Dispose();
        propsPool.Clear();
    }

    public static void Main()
    {
        TerrainStreamingTest();
        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }
}
